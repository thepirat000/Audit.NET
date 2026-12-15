using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

using ImmuDB;

namespace Audit.ImmuDB.Providers;

/// <summary>
/// Group commit for the non-verified, non-expiring writes of one ImmuDB connection.
/// Callers queue their key/value in a channel and await its commit. A fixed number of writer loops (one by default) take what is queued,
/// up to a maximum batch size, and write it with a single <c>SetAll</c> (one transaction), then complete every caller of that batch.
/// Nothing is acknowledged before it is committed, and the number of transactions in flight per connection stays at the number of writer loops,
/// however many requests are waiting.
/// </summary>
internal sealed class ImmuDbBatchWriter
{
    private readonly ImmuClient _client;
    private readonly int _maxBatchSize;
    private readonly Channel<PendingWrite> _channel;
    private readonly Task[] _writers;
    private readonly int? _boundedQueueCapacity;
    private volatile bool _stopped;

    public ImmuDbBatchWriter(ImmuClient client, int maxBatchSize, int concurrentBatches, int? boundedQueueCapacity = null)
    {
        _client = client;
        _maxBatchSize = Math.Max(1, maxBatchSize);
        _boundedQueueCapacity = boundedQueueCapacity;
        var writerCount = Math.Max(1, concurrentBatches);
        _channel = boundedQueueCapacity.HasValue
            ? Channel.CreateBounded<PendingWrite>(new BoundedChannelOptions(boundedQueueCapacity.Value)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = writerCount == 1,
                SingleWriter = false
            })
            : Channel.CreateUnbounded<PendingWrite>(new UnboundedChannelOptions
            {
                SingleReader = writerCount == 1,
                SingleWriter = false
            });
        _writers = Enumerable.Range(0, writerCount)
            .Select(_ => Task.Run(RunAsync))
            .ToArray();
    }

    /// <summary>
    /// Queues write and completes when it is committed, or faults with the error of write.
    /// Throws <see cref="InvalidOperationException"/> if the bounded queue is full, and <see cref="ObjectDisposedException"/>
    /// once <see cref="StopAsync"/> has been called.
    /// </summary>
    public Task WriteAsync(byte[] key, byte[] value, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var pending = new PendingWrite(key, value);

        // Reject immediately if the bounded queue is full; do not wait for capacity.
        if (!_channel.Writer.TryWrite(pending))
        {
            // _stopped is set before the channel is completed, so a write refused by a stopped writer always sees it
            if (_stopped)
            {
                throw new ObjectDisposedException(nameof(ImmuDbBatchWriter));
            }
            throw new InvalidOperationException($"The ImmuDB write queue is full (BoundedQueueCapacity = {_boundedQueueCapacity}).");
        }

        return pending.Completion.Task;
    }

    /// <summary>
    /// Stops accepting writes, lets the writer loops commit everything already queued, and waits for them.
    /// </summary>
    public Task StopAsync()
    {
        _stopped = true;
        _channel.Writer.TryComplete();

        return Task.WhenAll(_writers);
    }

    private async Task RunAsync()
    {
        var reader = _channel.Reader;
        var batch = new List<PendingWrite>(_maxBatchSize);

        // WaitToReadAsync returns false only when the channel is completed and empty
        while (await reader.WaitToReadAsync().ConfigureAwait(false))
        {
            batch.Clear();
            while (batch.Count < _maxBatchSize && reader.TryRead(out var pending))
            {
                batch.Add(pending);
            }

            if (batch.Count > 0)
            {
                await WriteBatchAsync(batch).ConfigureAwait(false);
            }
        }
    }

    private async Task WriteBatchAsync(List<PendingWrite> batch)
    {
        try
        {
            if (batch.Count == 1)
            {
                await ServerBusyRetry.RunAsync(() => _client.Set(batch[0].Key, batch[0].Value)).ConfigureAwait(false);
            }
            else
            {
                var kvs = batch.Select(p => new KVPair(p.Key, p.Value)).ToList();
                await ServerBusyRetry.RunAsync(() => _client.SetAll(kvs)).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            if (batch.Count == 1 || ServerBusyRetry.IsServerBusy(ex))
            {
                // A single write failed, or the server stayed at its concurrency limit through every retry: report it to every caller of the batch
                foreach (var pending in batch)
                {
                    pending.Completion.TrySetException(ex);
                }
                return;
            }

            // One entry can fail the whole transaction (for example, the same key twice in one batch, or a value over the server's size limit).
            // Write the entries one by one, so that each caller gets the result of its own write.
            foreach (var pending in batch)
            {
                try
                {
                    await ServerBusyRetry.RunAsync(() => _client.Set(pending.Key, pending.Value)).ConfigureAwait(false);
                    pending.Completion.TrySetResult(true);
                }
                catch (Exception itemEx)
                {
                    pending.Completion.TrySetException(itemEx);
                }
            }
            return;
        }

        foreach (var pending in batch)
        {
            pending.Completion.TrySetResult(true);
        }
    }

    private sealed class PendingWrite
    {
        public PendingWrite(byte[] key, byte[] value)
        {
            Key = key;
            Value = value;
        }

        public byte[] Key { get; }
        public byte[] Value { get; }
        public TaskCompletionSource<bool> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
