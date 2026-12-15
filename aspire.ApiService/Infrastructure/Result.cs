namespace aspire.ApiService.Infrastructure;

/// <summary>
/// What a service operation returns: its value, or why it failed. Endpoints turn the case into a status in one
/// place (<c>EndpointResults.ToHttpResult</c>). Each case converts to the union, so a service writes
/// <c>return new Invalid("...")</c>.
/// </summary>
public union Result<T>(Success<T>, Invalid, NotFound)
{
    public bool IsSuccess => this is Success<T>;

    /// <summary>Why the operation failed; empty when it succeeded.</summary>
    public IReadOnlyList<string> Errors => this switch
    {
        Invalid invalid => invalid.Errors,
        NotFound notFound => [notFound.Error],
        _ => []
    };
}

/// <summary>The operation succeeded.</summary>
public sealed record Success<T>(T Value);

/// <summary>The request was understood but breaks a rule (400).</summary>
public sealed record Invalid
{
    public Invalid(params IEnumerable<string> errors)
    {
        var list = errors.ToArray();
        Errors = list.Length == 0 ? ["Unknown error."] : list;
    }

    public IReadOnlyList<string> Errors { get; }
}

/// <summary>The addressed resource does not exist (404).</summary>
public sealed record NotFound(string Error);
