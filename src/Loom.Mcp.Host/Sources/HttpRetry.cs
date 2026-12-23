namespace Loom.Mcp.Host.Sources;

/// <summary>Retries network-level failures with a doubling delay. A 4xx/5xx status (HttpRequestException with a StatusCode) is final, as is an empty repo's 404.</summary>
public static class HttpRetry
{
    public static async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> send, int maxAttempts, int delayMilliseconds, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await send(cancellationToken);
            }
            catch (Exception ex) when (IsTransient(ex) && attempt < Math.Max(1, maxAttempts))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(delayMilliseconds * Math.Pow(2, attempt - 1)), cancellationToken);
            }
        }
    }

    private static bool IsTransient(Exception ex) =>
        ex is HttpRequestException { StatusCode: null } or IOException or TaskCanceledException { InnerException: TimeoutException };
}
