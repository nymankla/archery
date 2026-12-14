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
        var result = Result<int>.Success(5);

        Assert.True(result.IsSuccess);
        Assert.Equal(5, result.Value);
        Assert.Empty(result.Errors);
        Assert.Null(result.Kind);
    }

    [Fact]
    public void Failure_IsAValidationError()
    {
        var result = Result<int>.Failure("One", "Two");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(["One", "Two"], result.Errors);
    }

    [Fact]
    public void Failure_AcceptsAnyEnumerable()
    {
        var result = Result<int>.Failure(Enumerable.Repeat("One", 2));

        Assert.Equal(["One", "One"], result.Errors);
    }

    [Fact]
    public void Failure_NeverHasAnEmptyErrorList()
    {
        Assert.Equal(["Unknown error."], Result<int>.Failure().Errors);
        Assert.Equal(["Unknown error."], Result<int>.Failure(Enumerable.Empty<string>()).Errors);
    }

    [Fact]
    public void NotFound_HasItsOwnKind()
    {
        var result = Result<int>.NotFound("Missing.");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.NotFound, result.Kind);
        Assert.Equal(["Missing."], result.Errors);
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
        Assert.Null(result.Value);
    }

    [Theory]
    [InlineData("121212-1212", "201212121212")]
    [InlineData("121212+1212", "191212121212")] // "+" marks someone over 100
    [InlineData("990101-0000", "199901010000")] // a two-digit year in the future means last century
    [InlineData(" 19900101-0017 ", "199001010017")]
    public void Normalize_WorksOutTheCentury(string input, string expected)
    {
        Assert.Equal(expected, PersonnummerParser.Normalize(input).Value);
    }

    [Theory]
    [InlineData("19900230-0017")] // no such date
    [InlineData("199001010")]
    [InlineData("19900101_0017")]
    public void Normalize_RejectsMalformedValues(string input)
    {
        Assert.False(PersonnummerParser.Normalize(input).IsSuccess);
    }
}
