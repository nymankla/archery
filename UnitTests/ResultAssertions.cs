using aspire.ApiService.Infrastructure;
using Xunit.Sdk;

namespace UnitTests;

internal static class ResultAssertions
{
    /// <summary>The success value, or a test failure that names the errors.</summary>
    public static T Ok<T>(this Result<T> result) => result is Success<T>(var value)
        ? value
        : throw new XunitException($"Expected success, got {result.Value?.GetType().Name}: {string.Join(" ", result.Errors)}");
}
