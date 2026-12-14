using Polly;

namespace aspire.Web;

/// <summary>
/// Turns the client's exception-based failures into a value a page can show.
/// </summary>
/// <remarks>
/// Every <see cref="ArcheryApiClient"/> call throws <see cref="ArcheryApiException"/> on a
/// non-success status, and something else when the API can't be reached. An unhandled exception
/// tears down the Blazor circuit, so every call from a page, loading included, goes through
/// <see cref="TryAsync(Task)"/> and the page renders the returned error instead.
/// </remarks>
public static class ApiCalls
{
    /// <summary>Awaits <paramref name="call"/>; returns null on success, else the server's error.</summary>
    public static async Task<ApiError?> TryAsync(this Task call)
    {
        try
        {
            await call;
            return null;
        }
        catch (Exception ex) when (ErrorFor(ex) is not null)
        {
            return ErrorFor(ex);
        }
    }

    /// <summary>As <see cref="TryAsync(Task)"/>, keeping the call's result on success.</summary>
    public static async Task<(T? Value, ApiError? Error)> TryAsync<T>(this Task<T> call)
    {
        try
        {
            return (await call, null);
        }
        catch (Exception ex) when (ErrorFor(ex) is not null)
        {
            return (default, ErrorFor(ex));
        }
    }

    /// <summary>The error to show, or null when the exception is a bug and must not be hidden.</summary>
    static ApiError? ErrorFor(Exception exception) => exception switch
    {
        ArcheryApiException api => api.Error,
        // No connection, HttpClient's timeout, and the resilience handler's timeout or open circuit.
        HttpRequestException or TaskCanceledException { InnerException: TimeoutException } or ExecutionRejectedException
            => new ApiError(StatusCodes.Status503ServiceUnavailable, ["The server did not answer."]),
        _ => null
    };
}
