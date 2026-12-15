using System;
using System.Threading.Tasks;

namespace Audit.ImmuDB.Providers;

/// <summary>
/// Retries a write that ImmuDB rejected because the database is at its concurrent-commit limit (<c>max concurrency limit exceeded</c>).
/// The server refuses such a write before writing anything, so it is safe to send again. The delay grows exponentially with jitter,
/// so that the clients of all application instances spread their retries out instead of retrying in step.
/// </summary>
internal static class ServerBusyRetry
{
    private const int MaxAttempts = 10;
    private static readonly Random Jitter = new();
    private static readonly object JitterLock = new();

    public static bool IsServerBusy(Exception ex)
    {
        // https://github.com/codenotary/immudb/blob/9a2bc872fad75811b17de800470ea76e86211142/embedded/store/immustore.go#L68
        return ex.Message.IndexOf("max concurrency limit exceeded", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static async Task RunAsync(Func<Task> write)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await write().ConfigureAwait(false);
                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts && IsServerBusy(ex))
            {
                // 2, 4, 8 ... ms, at most 250 ms, times a random factor between 0.5 and 1.5
                double jitter;
                lock (JitterLock)
                {
                    jitter = Jitter.NextDouble();
                }
                var delayMs = Math.Min(250, 1 << attempt) * (0.5 + jitter);
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs)).ConfigureAwait(false);
            }
        }
    }
}
