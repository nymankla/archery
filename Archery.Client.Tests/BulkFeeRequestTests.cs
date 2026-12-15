using System.Text.Json;

namespace Archery.Client.Tests;

public class BulkFeeRequestTests
{
    private static BulkFeeRequest Request(int? minAge, string? op) => new() { Year = 2026, MinAge = minAge, AgeOp = op };

    [Fact]
    public void NoMinAge_HasNoLimit() => Assert.Null(Request(null, BulkFeeRequest.OlderThan).LatestBirthYear);

    [Fact]
    public void AtLeast_IncludesTheBirthYearThatTurnsMinAge() =>
        Assert.Equal(2008, Request(18, BulkFeeRequest.AtLeast).LatestBirthYear);

    [Fact]
    public void OlderThan_StopsOneYearEarlier() =>
        Assert.Equal(2007, Request(18, BulkFeeRequest.OlderThan).LatestBirthYear);

    [Theory]
    [InlineData(null)]
    [InlineData("<")]
    [InlineData("")]
    public void AnyOtherOperator_MeansAtLeast(string? op) => Assert.Equal(2008, Request(18, op).LatestBirthYear);

    [Fact]
    public void LatestBirthYear_IsNotSent()
    {
        var json = JsonSerializer.Serialize(Request(18, BulkFeeRequest.OlderThan), ArcheryJsonContext.Default.BulkFeeRequest);

        Assert.DoesNotContain("latestBirthYear", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"ageOp\":\">\"", json.Replace("\\u003E", ">", StringComparison.Ordinal), StringComparison.Ordinal);
    }
}
