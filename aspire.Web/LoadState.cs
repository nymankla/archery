namespace aspire.Web;

/// <summary>Where a page's data stands; start a field at <c>new Loading()</c>.</summary>
/// <remarks>
/// <see cref="Stale{T}"/> is the one state with both data and an error: a refresh failed after the data had loaded,
/// so the page keeps showing what it has, under the message (<see cref="After(ApiResult{T})"/> picks it).
/// </remarks>
public readonly union LoadState<T>(Loading, Loaded<T>, Stale<T>, ApiError)
{
    /// <summary>The data to show: what loaded, or what was shown before a refresh failed.</summary>
    public T? Data => this switch
    {
        Loaded<T>(var data) => data,
        Stale<T>(var data, _) => data,
        _ => default
    };

    /// <summary>Why the data is missing or out of date; null while loading or loaded.</summary>
    public readonly ApiError? Error => this switch
    {
        Stale<T>(_, var error) => error,
        ApiError error => error,
        _ => null
    };

    /// <summary>The state once <paramref name="answer"/> is in.</summary>
    public readonly LoadState<T> After(ApiResult<T> answer)
    {
        return After(answer, data => data);
    }

    /// <summary>As <see cref="After(ApiResult{T})"/>, converting the answer first (e.g. <c>m => m ?? []</c>).</summary>
    public readonly LoadState<T> After<TAnswer>(ApiResult<TAnswer> answer, Func<TAnswer, T> convert)
    {
        return answer switch
        {
            Fetched<TAnswer>(var data) => new Loaded<T>(convert(data)),
            ApiError error when this is Loaded<T>(var shown) => new Stale<T>(shown, error),
            ApiError error when this is Stale<T>(var shown, _) => new Stale<T>(shown, error),
            ApiError error => error,
            _ => throw new InvalidOperationException("An ApiResult holds neither a value nor an error (default struct).")
        };
    }
}

/// <summary>The data hasn't arrived yet.</summary>
public sealed record Loading;

/// <summary>The data arrived.</summary>
public sealed record Loaded<T>(T Data);

/// <summary>The data arrived earlier, but refreshing it failed; it may be out of date.</summary>
public sealed record Stale<T>(T Data, ApiError Error);
