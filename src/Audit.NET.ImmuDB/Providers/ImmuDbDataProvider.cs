using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Audit.Core;

using Google.Protobuf.WellKnownTypes;

using ImmuDB;

using ImmudbProxy;

// ReSharper disable EmptyGeneralCatchClause

namespace Audit.ImmuDB.Providers;

/// <summary>
/// ImmuDB data provider
/// </summary>
/// <remarks>
/// Settings:
/// <list type="bullet">
/// <item><b>ClientBuilder</b>: <c>Action&lt;ImmuClientBuilder&gt;</c> to configure the ImmuDB client.</item>
/// <item><b>DatabaseName</b>: <c>Setting&lt;string&gt;</c> to specify the database name if not set by the client builder. Default is <c>"defaultdb"</c>.</item>
/// <item><b>Username</b>: <c>Setting&lt;string&gt;</c> to specify the username if not set by the client builder. Default is <c>"immudb"</c>.</item>
/// <item><b>Password</b>: <c>Setting&lt;string&gt;</c> to specify the password if not set by the client builder. Default is <c>"immudb"</c>.</item>
/// <item><b>KeySelector</b>: <c>Func&lt;AuditEvent, byte[]&gt;</c> to select the key for the event. Default is a new GUID converted to a byte array.</item>
/// <item><b>ValueSelector</b>: <c>Func&lt;AuditEvent, byte[]&gt;</c> to select the value for the event. Default is the event serialized to JSON and converted to a byte array.</item>
/// <item><b>UseVerifiedMethods</b>: <c>bool</c> indicating whether to use verified methods for setting values. Default is <c>false</c>.</item>
/// <item><b>ExpirationTimeout</b>: <c>TimeSpan</c> indicating the expiration timeout for the events stored in ImmuDB. If not set or set to NULL, events will not expire.</item>
/// <item><b>MaxBatchSize</b>: <c>int</c> maximum number of events written in one transaction by the batched (non-verified, non-expiring) writes. Default is 256.</item>
/// <item><b>ConcurrentBatches</b>: <c>int</c> number of batches in flight at once per ImmuDB connection. Default is 1.</item>
/// <item><b>BoundedQueueCapacity</b>: <c>int</c> capacity of the batch queue. When it is full, writes wait for room. If not set, the queue is unbounded.</item>
/// </list>
/// </remarks>
public class ImmuDbDataProvider : AuditDataProvider
{
    /// <summary>
    /// Default value for <see cref="MaxBatchSize"/>.
    /// </summary>
    public const int DefaultMaxBatchSize = 256;

    /// <summary>
    /// Default value for <see cref="ConcurrentBatches"/>.
    /// </summary>
    public const int DefaultConcurrentBatches = 1;

    // One client per server/database/credentials. Lazy ensures that concurrent first calls open a single client (and a single server session).
    private static readonly ConcurrentDictionary<uint, Lazy<Task<ImmuClient>>> ClientCache = new();
    // VerifiedSet reads and updates the client's local verified state, so verified writes on one client must not overlap.
    private static readonly ConcurrentDictionary<uint, SemaphoreSlim> VerifiedLocks = new();
    // Non-verified, non-expiring writes: group commit, ConcurrentBatches SetAll transactions in flight per connection (default 1).
    // ImmuDB limits concurrent commits per database (default 30) for all its clients together, so the per-connection count must stay small.
    private static readonly ConcurrentDictionary<uint, Lazy<ImmuDbBatchWriter>> BatchWriters = new();
    // ExpirableSet cannot be batched (SetAll does not carry the expiration metadata): bounded to ConcurrentBatches writes in flight per connection.
    private static readonly ConcurrentDictionary<uint, SemaphoreSlim> ExpirableSlots = new();
    
    /// <summary>
    /// Action to configure the ImmuDB client.
    /// </summary>
    public Action<ImmuClientBuilder> ClientBuilderAction { get; set; }

    /// <summary>
    /// The name of the database to use when connecting to the ImmuDB server. If not specified, the value defined in the client builder is used, which defaults to "defaultdb".
    /// </summary>
    public Setting<string> DatabaseName { get; set; }

    /// <summary>
    /// The username to use when connecting to the ImmuDB server. If not specified, the value defined in the client builder is used, which defaults to "immudb".
    /// </summary>
    public Setting<string> Username { get; set; }

    /// <summary>
    /// The password to use when connecting to the ImmuDB server. If not specified, the value defined in the client builder is used, which defaults to "immudb".
    /// </summary>
    public Setting<string> Password { internal get; set; }

    /// <summary>
    /// The expiration timeout for the events stored in ImmuDB. If not set or set to NULL, events will not expire.
    /// </summary>
    public Setting<TimeSpan?> ExpirationTimeout { get; set; }

    /// <summary>
    /// Function to select the key for the event. If not set, defaults to a new GUID converted to a byte array.
    /// </summary>
    public Func<AuditEvent, byte[]> KeySelector { get; set; }

    /// <summary>
    /// Function to select the value for the event. If not set, defaults to the event serialized to UTF-8 JSON.
    /// </summary>
    public Func<AuditEvent, byte[]> ValueSelector { get; set; }

    /// <summary>
    /// Indicates whether to use verified methods for setting values in ImmuDB. If true, uses `VerifiedSet`; otherwise, uses `Set`.
    /// </summary>
    public bool UseVerifiedMethods { get; set; }

    private int _maxBatchSize = DefaultMaxBatchSize;
    private int _concurrentBatches = DefaultConcurrentBatches;
    private int? _boundedQueueCapacity;

    /// <summary>
    /// Maximum number of events written in one transaction (<c>SetAll</c>) by the batched writes: those that are neither verified nor expiring.
    /// Concurrent audit events for the same connection (server, database and credentials) are queued and committed together; each caller waits for the commit of its own event.
    /// Must not exceed the database's maximum entries per transaction (1024 by default). Default is 256. Set to 1 to write every event in its own transaction.
    /// The value is shared by all the providers using the same connection, and is taken from the first one that writes to it.
    /// </summary>
    public int MaxBatchSize
    {
        get => _maxBatchSize;
        set => _maxBatchSize = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), "Must be greater than zero.");
    }

    /// <summary>
    /// Number of batches (or expiring writes) in flight at once per ImmuDB connection. Default is 1: a single writer already adapts, since the batch grows with the number of waiting events.
    /// ImmuDB limits the concurrent commits of a database for all of its clients together (30 by default), so with N application instances
    /// up to N x ConcurrentBatches transactions may be in flight. Verified writes are always executed one at a time per connection.
    /// The value is shared by all the providers using the same connection, and is taken from the first one that writes to it.
    /// </summary>
    public int ConcurrentBatches
    {
        get => _concurrentBatches;
        set => _concurrentBatches = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), "Must be greater than zero.");
    }

    /// <summary>
    /// Capacity of the non-verified, non-expiring write queue per connection. If set, a write waits for room when the queue is full
    /// (the cancellation token is honored while it waits).
    /// If null (the default), the queue is unbounded. The value is shared by providers using the same connection and is taken from the first provider that creates its batch writer.
    /// </summary>
    public int? BoundedQueueCapacity
    {
        get => _boundedQueueCapacity;
        set => _boundedQueueCapacity = value.HasValue && value.Value < 1 ? throw new ArgumentOutOfRangeException(nameof(value), "Must be greater than zero.") : value;
    }
    
    static ImmuDbDataProvider()
    {
        // Register the ImmuDB SDK resources release on process exit
        AppDomain.CurrentDomain.ProcessExit += (_, _) => HandleProcessExit();
    }

    internal static void HandleProcessExit()
    {
        // Commit what is already queued before the SDK resources are released
        IgnoreCleanupFailure(() => Task.WhenAll(BatchWriters.Values.Where(w => w.IsValueCreated).Select(w => w.Value.StopAsync())).Wait(TimeSpan.FromSeconds(5)));
        IgnoreCleanupFailure(() => ImmuClient.ReleaseSdkResources().GetAwaiter().GetResult());
    }

    internal static void IgnoreCleanupFailure(Action cleanup)
    {
        try
        {
            cleanup();
        }
        catch
        {
            // Ignore exceptions during process shutdown
        }
    }

    /// <summary>
    /// Default constructor for ImmuDbDataProvider.
    /// </summary>
    public ImmuDbDataProvider()
    {
    }

    /// <summary>
    /// Constructor for ImmuDbDataProvider that accepts a configuration action to set up the provider settings.
    /// </summary>
    /// <param name="config">The configuration action to set up the provider settings.</param>
    public ImmuDbDataProvider(Action<ConfigurationApi.IImmuDbProviderConfigurator> config)
    {
        if (config != null)
        {
            var immuConfig = new ConfigurationApi.ImmuDbProviderConfigurator();
            config.Invoke(immuConfig);

            ClientBuilderAction = immuConfig._clientBuilderAction;
            DatabaseName = immuConfig._databaseName;
            Username = immuConfig._username;
            Password = immuConfig._password;
            KeySelector = immuConfig._keySelector;
            ValueSelector = immuConfig._valueSelector;
            UseVerifiedMethods = immuConfig._useVerifiedMethods;
            ExpirationTimeout = immuConfig._timeout;
            if (immuConfig._maxBatchSize.HasValue)
            {
                MaxBatchSize = immuConfig._maxBatchSize.Value;
            }
            if (immuConfig._concurrentBatches.HasValue)
            {
                ConcurrentBatches = immuConfig._concurrentBatches.Value;
            }
            if (immuConfig._boundedQueueCapacity.HasValue)
            {
                BoundedQueueCapacity = immuConfig._boundedQueueCapacity.Value;
            }
        }
    }

    public override object InsertEvent(AuditEvent auditEvent)
    {
        return InsertEventAsync(auditEvent).ConfigureAwait(false).GetAwaiter().GetResult();
    }

    public override async Task<object> InsertEventAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        var key = KeySelector?.Invoke(auditEvent) ?? Utils.ToByteArray(Guid.NewGuid().ToString());

        await SafeSetValueAsync(auditEvent, key, cancellationToken);
        
        return key;
    }

    public override void ReplaceEvent(object eventId, AuditEvent auditEvent)
    {
        ReplaceEventAsync(eventId, auditEvent).ConfigureAwait(false).GetAwaiter().GetResult();
    }

    public override async Task ReplaceEventAsync(object eventId, AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        var key = (byte[])eventId;

        await SafeSetValueAsync(auditEvent, key, cancellationToken);
    }

    /// <summary>
    /// Gets or creates an ImmuClient instance based on the audit event's settings.
    /// </summary>
    public async Task<ImmuClient> GetClientAsync(AuditEvent auditEvent)
    {
        var (_, client) = await GetOrCreateClientAsync(auditEvent);

        return client;
    }

    private async Task SafeSetValueAsync(AuditEvent auditEvent, byte[] key, CancellationToken cancellationToken)
    {
        var (hash, client) = await GetOrCreateClientAsync(auditEvent);

        var value = ValueSelector?.Invoke(auditEvent) ?? Utils.ToByteArray(auditEvent.ToJson());
        var expiration = ExpirationTimeout.GetValue(auditEvent);

        if (!expiration.HasValue && !UseVerifiedMethods)
        {
            // Batched: queued, and committed together with the other events waiting on this connection.
            // The cancellation token is honored until the event is queued; once queued, it is written.
            cancellationToken.ThrowIfCancellationRequested();
            var writer = BatchWriters.GetOrAdd(hash, _ => new Lazy<ImmuDbBatchWriter>(() => new ImmuDbBatchWriter(client, MaxBatchSize, ConcurrentBatches, BoundedQueueCapacity))).Value;
            await writer.WriteAsync(key, value, cancellationToken);
            return;
        }

        // Expiring writes take one of ConcurrentBatches slots. Verified writes run one at a time:
        // VerifiedSet reads and then replaces the client's local verified state.
        var semaphore = expiration.HasValue
            ? ExpirableSlots.GetOrAdd(hash, _ => new SemaphoreSlim(ConcurrentBatches))
            : VerifiedLocks.GetOrAdd(hash, _ => new SemaphoreSlim(1, 1));

        await semaphore.WaitAsync(cancellationToken);

        try
        {
            if (expiration.HasValue)
            {
                await ServerBusyRetry.RunAsync(() => client.ExpirableSet(key, value, DateTime.Now.Add(expiration.Value)));
            }
            else
            {
                await ServerBusyRetry.RunAsync(() => client.VerifiedSet(key, value));
            }
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// Resets the client cache, closing all ImmuClient instances and clearing the cache.
    /// </summary>
    internal static async Task ResetClientCacheAsync()
    {
        foreach (var writer in BatchWriters.Values)
        {
            if (writer.IsValueCreated)
            {
                await writer.Value.StopAsync();
            }
        }
        BatchWriters.Clear();
        foreach (var lazyClient in ClientCache.Values)
        {
            if (lazyClient.IsValueCreated && lazyClient.Value.Status == TaskStatus.RanToCompletion)
            {
                await lazyClient.Value.Result.Close();
            }
        }
        ClientCache.Clear();
        VerifiedLocks.Clear();
        ExpirableSlots.Clear();
    }

    private async Task<(uint Hash, ImmuClient Client)> GetOrCreateClientAsync(AuditEvent auditEvent)
    {
        var builder = ImmuClient.NewBuilder();

        ClientBuilderAction?.Invoke(builder);

        var database = DatabaseName.GetValue(auditEvent) ?? builder.Database;
        var username = Username.GetValue(auditEvent) ?? builder.Username;
        var password = Password.GetValue(auditEvent) ?? builder.Password;

        // The server address is part of the key: providers pointing to different servers must not share a client
        var hash = Fnv1AHash($"{builder.ServerUrl}|{builder.ServerPort}|{database}|{username}|{password}");

        var lazyClient = ClientCache.GetOrAdd(hash, _ => new Lazy<Task<ImmuClient>>(() => OpenClientAsync(builder, username, password, database)));

        try
        {
            return (hash, await lazyClient.Value);
        }
        catch
        {
            // Do not cache a failed connection attempt, so the next call retries
            ((ICollection<KeyValuePair<uint, Lazy<Task<ImmuClient>>>>)ClientCache).Remove(new KeyValuePair<uint, Lazy<Task<ImmuClient>>>(hash, lazyClient));
            throw;
        }
    }

    private static async Task<ImmuClient> OpenClientAsync(ImmuClientBuilder builder, string username, string password, string database)
    {
        var client = builder.Build();

        await client.Open(username, password, database);

        return client;
    }

    /// <summary>
    /// Computes a Fowler-Noll-Vo 1a hash for the given input string.
    /// </summary>
    private static uint Fnv1AHash(string input)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in input)
            {
                hash ^= c;
                hash *= 16777619;
            }

            return hash;
        }
    }
}
