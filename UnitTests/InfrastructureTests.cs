using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UnitTests;

public class PersistenceExceptionExtensionsTests
{
    static DbUpdateException Rejected(string sqlState, string? constraint = null)
        => new("Save rejected.", new PostgresException("Rejected.", "ERROR", "ERROR", sqlState, constraintName: constraint));

    [Fact]
    public void IsUniqueConstraintViolation_MatchesTheSqlState()
    {
        Assert.True(Rejected(PostgresErrorCodes.UniqueViolation).IsUniqueConstraintViolation());
        Assert.False(Rejected(PostgresErrorCodes.CheckViolation).IsUniqueConstraintViolation());
    }

    [Fact]
    public void IsCheckConstraintViolation_MatchesTheSqlState()
    {
        Assert.True(Rejected(PostgresErrorCodes.CheckViolation).IsCheckConstraintViolation());
        Assert.False(Rejected(PostgresErrorCodes.UniqueViolation).IsCheckConstraintViolation());
    }

    [Fact]
    public void ConstraintName_MustMatchExactlyWhenGiven()
    {
        var ex = Rejected(PostgresErrorCodes.CheckViolation, "CK_One");

        Assert.True(ex.IsCheckConstraintViolation("CK_One"));
        Assert.False(ex.IsCheckConstraintViolation("CK_Other"));
        Assert.False(ex.IsCheckConstraintViolation("ck_one"));
    }

    [Fact]
    public void AnExceptionWithoutAPostgresCauseMatchesNothing()
    {
        var ex = new DbUpdateException("Save rejected.", new InvalidOperationException());

        Assert.False(ex.IsUniqueConstraintViolation());
        Assert.False(ex.IsCheckConstraintViolation());
    }

    [Fact]
    public void AWrappedPostgresCauseIsFound()
    {
        var ex = new DbUpdateException("Save rejected.", new InvalidOperationException("Wrapper.", Rejected(PostgresErrorCodes.UniqueViolation).InnerException));

        Assert.True(ex.IsUniqueConstraintViolation());
    }
}

public class ResultTests
{
    [Fact]
    public void Success_CarriesTheValueAndNoErrors()
    {
        Result<int> result = new Success<int>(5);

        Assert.True(result.IsSuccess);
        Assert.Equal(5, result.Ok());
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Invalid_CarriesItsErrors()
    {
        Result<int> result = new Invalid("One", "Two");

        Assert.False(result.IsSuccess);
        Assert.IsType<Invalid>(result.Value);
        Assert.Equal(["One", "Two"], result.Errors);
    }

    [Fact]
    public void Invalid_AcceptsAnyEnumerable()
    {
        var invalid = new Invalid(Enumerable.Repeat("One", 2));

        Assert.Equal(["One", "One"], invalid.Errors);
    }

    [Fact]
    public void Invalid_NeverHasAnEmptyErrorList()
    {
        Assert.Equal(["Unknown error."], new Invalid().Errors);
        Assert.Equal(["Unknown error."], new Invalid(Enumerable.Empty<string>()).Errors);
    }

    [Fact]
    public void NotFound_ReportsItsMessageAsTheOnlyError()
    {
        Result<int> result = new NotFound("Missing.");

        Assert.False(result.IsSuccess);
        Assert.IsType<NotFound>(result.Value);
        Assert.Equal(["Missing."], result.Errors);
    }

    [Fact]
    public void Ok_FailsTheTestWithTheErrorsWhenTheResultIsNoSuccess()
    {
        Result<int> result = new Invalid("Name is required.");

        var ex = Assert.Throws<Xunit.Sdk.XunitException>(() => result.Ok());

        Assert.Contains("Invalid", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Name is required.", ex.Message, StringComparison.Ordinal);
    }
}

public class ParticipantsTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void HasExactlyOneParticipant(bool hasMember, bool hasExternal, bool expected)
    {
        var row = new CompetitionResult
        {
            MemberId = hasMember ? Guid.NewGuid() : null,
            ExternalParticipantId = hasExternal ? Guid.NewGuid() : null
        };

        Assert.Equal(expected, row.HasExactlyOneParticipant());
    }
}

public class PersonnummerParserTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_TreatsBlankAsNoPersonnummer(string? input)
    {
        var result = PersonnummerParser.Normalize(input);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Ok());
    }

    [Theory]
    [InlineData("121212-1212", "201212121212")]
    [InlineData("121212+1212", "191212121212")] // "+" marks someone over 100
    [InlineData("990101-0000", "199901010000")] // a two-digit year in the future means last century
    [InlineData(" 19900101-0017 ", "199001010017")]
    public void Normalize_WorksOutTheCentury(string input, string expected)
    {
        Assert.Equal(expected, PersonnummerParser.Normalize(input).Ok());
    }

    [Theory]
    [InlineData("19900230-0017")] // no such date
    [InlineData("199001010")]
    [InlineData("19900101_0017")]
    public void Normalize_RejectsMalformedValues(string input)
    {
        Assert.False(PersonnummerParser.Normalize(input).IsSuccess);
    }

    [Theory]
    [InlineData("199001010017", "199001010017")]
    [InlineData("9001010017", "199001010017")]
    [InlineData("19121212+1212", "191212121212")] // with a four-digit year the "+" adds nothing
    public void Normalize_AcceptsEveryWrittenForm(string input, string expected)
    {
        Assert.Equal(expected, PersonnummerParser.Normalize(input).Ok());
    }

    [Theory]
    [InlineData("9001010018")] // wrong check digit
    [InlineData("900101 -0017")]
    [InlineData("90-0101-0017")]
    [InlineData("+9001010017")]
    [InlineData("900101--0017")]
    [InlineData("199001010017x")]
    [InlineData("1990010100170")]
    public void Normalize_RejectsAnythingElse(string input)
    {
        var result = PersonnummerParser.Normalize(input);

        Assert.False(result.IsSuccess);
        Assert.Equal(["Personnummer is invalid."], result.Errors);
    }

    // Decided on 15 December 2026, so a two-digit year up to 26 is this century and from 27 the last one.
    [Theory]
    [InlineData("261215-0017", "202612150017")]
    [InlineData("270101-0015", "192701010015")]
    [InlineData("121212+1212", "191212121212")]
    [InlineData("270101+0015", "182701010015")] // "+" goes back a century from the latest possible year, 1927
    public void Normalize_PicksTheCenturyFromToday(string input, string expected)
    {
        Assert.Equal(expected, PersonnummerParser.Normalize(input, new DateOnly(2026, 12, 15)).Ok());
    }

    [Theory]
    [InlineData("000101-0016", "200001010016")]
    [InlineData("991231-0019", "199912310019")]
    public void Normalize_HandlesTheTurnOfTheCentury(string input, string expected)
    {
        Assert.Equal(expected, PersonnummerParser.Normalize(input, new DateOnly(2000, 1, 1)).Ok());
    }

    // \d matched these, and int.Parse then threw instead of the value being rejected.
    [Fact]
    public void Normalize_RejectsDigitsFromOtherScripts()
    {
        Assert.False(PersonnummerParser.Normalize("\u0661\u0669\u0669\u0660\u0660\u0661\u0660\u0661-\u0660\u0660\u0661\u0667").IsSuccess);
    }
}
