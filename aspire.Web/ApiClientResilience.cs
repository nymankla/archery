using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace aspire.Web;

/// <summary>
/// How long a page waits for the API before showing that it couldn't load. Every page loads twice, once on the
/// server and once in the live session, so the standard limits (10 s an attempt, 30 s in all) kept a page on
/// "Loading..." for about a minute when the API didn't answer. Reads get short limits and quick retries; saves and
/// imports keep the standard ones, since they may take longer and aren't retried anyway.
/// </summary>
public sealed class ApiClientResilience
{
    public const string SectionName = "ApiClient";

    public TimeSpan ReadAttemptTimeout { get; set; } = TimeSpan.FromSeconds(3);

    public TimeSpan ReadTotalTimeout { get; set; } = TimeSpan.FromSeconds(7);

    public TimeSpan ReadRetryDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    public void ApplyTo(HttpStandardResilienceOptions options)
    {
        // As in AddServiceDefaults: a save that timed out after the API committed it must not be sent again.
        options.Retry.DisableForUnsafeHttpMethods();
        var attempt = options.AttemptTimeout.Timeout;
        var total = options.TotalRequestTimeout.Timeout;
        options.AttemptTimeout.TimeoutGenerator = args => ValueTask.FromResult(IsRead(args.Context) ? ReadAttemptTimeout : attempt);
        options.TotalRequestTimeout.TimeoutGenerator = args => ValueTask.FromResult(IsRead(args.Context) ? ReadTotalTimeout : total);
        // Only reads are retried, so this delay only applies to them.
        options.Retry.Delay = ReadRetryDelay;
    }

    private static bool IsRead(ResilienceContext context) => context.GetRequestMessage()?.Method == HttpMethod.Get;
}
