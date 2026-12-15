namespace aspire.Web;

/// <summary>What an API call returned, or the error to show instead (see <see cref="ApiCalls"/>).</summary>
public union ApiResult<T>(Fetched<T>, ApiError)
{
    /// <summary>Passes the value to <paramref name="use"/> on success; returns the error otherwise, else null.</summary>
    /// <remarks>Shaped for a page's error field: <c>loadError = result.OnSuccess(v => rows = v ?? []);</c></remarks>
    public ApiError? OnSuccess(Action<T> use)
    {
        if (this is ApiError error)
        {
            return error;
        }

        if (this is not Fetched<T>(var value))
        {
            throw new InvalidOperationException("An ApiResult holds neither a value nor an error (default struct).");
        }

        use(value);
        return null;
    }
}

/// <summary>The value an API call returned. It is null when the API answered with an empty body.</summary>
public sealed record Fetched<T>(T Value);
