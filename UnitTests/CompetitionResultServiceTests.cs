using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using aspire.ApiService.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UnitTests;

public class CompetitionResultServiceTests
{
    private const string DuplicateError = "A result already exists for this participant in the competition.";
    private const string CheckConstraint = "CK_CompetitionResult_SingleParticipant";

    private static CompetitionResult Result(Guid? competitionId = null, Guid? memberId = null, Guid? externalId = null, int? placement = null) => new()
    {
        CompetitionId = competitionId ?? Guid.NewGuid(),
        MemberId = memberId,
        ExternalParticipantId = externalId,
        TotalScore = 600,
        Placement = placement
    };

    private static CompetitionResult ForMember() => Result(memberId: Guid.NewGuid());

    [Fact]
    public async Task CreateAsync_SavesWithANewId()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var input = ForMember();
        var postedId = Guid.NewGuid();
        input.Id = postedId;

        var result = await new CompetitionResultService(db).CreateAsync(input, ct);

        Assert.Empty(result.Errors);
        Assert.NotEqual(postedId, result.Ok().Id);
        Assert.Equal(1, await db.CompetitionResults.CountAsync(ct));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task CreateAsync_RequiresExactlyOneParticipant(bool hasMember, bool hasExternal)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var input = Result(memberId: hasMember ? Guid.NewGuid() : null, externalId: hasExternal ? Guid.NewGuid() : null);

        var result = await new CompetitionResultService(db).CreateAsync(input, ct);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(Participants.InvalidSelectionError, result.Errors);
        Assert.False(await db.CompetitionResults.AnyAsync(ct));
    }

    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation, null, DuplicateError)]
    [InlineData(PostgresErrorCodes.CheckViolation, CheckConstraint, Participants.InvalidSelectionError)]
    public async Task CreateAsync_TurnsAConstraintViolationIntoAValidationError(string sqlState, string? constraint, string expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        db.FailWith = sqlState;
        db.ConstraintName = constraint;

        var result = await new CompetitionResultService(db).CreateAsync(ForMember(), ct);

        Assert.NotEmpty(result.Errors);
        Assert.IsType<Invalid>(result.Value);
        Assert.Contains(expected, result.Errors);
    }

    [Fact]
    public async Task CreateAsync_LetsOtherDatabaseErrorsThrough()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        db.FailWith = PostgresErrorCodes.ForeignKeyViolation;

        await Assert.ThrowsAsync<DbUpdateException>(() => new CompetitionResultService(db).CreateAsync(ForMember(), ct));
    }

    [Fact]
    public async Task GetByCompetitionAsync_FiltersOrdersAndIncludesTheParticipant()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var competitionId = Guid.NewGuid();
        var member = new Member { Id = Guid.NewGuid(), FirstName = "Anna", LastName = "Berg" };
        var guest = new ExternalParticipant { Id = Guid.NewGuid(), FirstName = "Bo", LastName = "Dahl" };
        db.Members.Add(member);
        db.ExternalParticipants.Add(guest);
        var svc = new CompetitionResultService(db);
        await svc.CreateAsync(Result(competitionId, memberId: member.Id, placement: 2), ct);
        await svc.CreateAsync(Result(competitionId, externalId: guest.Id, placement: 1), ct);
        await svc.CreateAsync(Result(memberId: member.Id), ct);
        db.ChangeTracker.Clear();

        var results = await svc.GetByCompetitionAsync(competitionId, ct);

        Assert.Equal([1, 2], results.Select(r => r.Placement));
        Assert.Equal("Bo", results[0].ExternalParticipant?.FirstName);
        Assert.Equal("Anna", results[1].Member?.FirstName);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsTheResultOrNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionResultService(db);
        var created = await svc.CreateAsync(ForMember(), ct);

        Assert.Equal(600, (await svc.GetByIdAsync(created.Ok().Id, ct))?.TotalScore);
        Assert.Null(await svc.GetByIdAsync(Guid.NewGuid(), ct));
    }

    [Fact]
    public async Task UpdateAsync_CopiesEveryFieldButKeepsTheCompetition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionResultService(db);
        var created = (await svc.CreateAsync(ForMember(), ct)).Ok();
        var competitionId = created.CompetitionId;
        var guestId = Guid.NewGuid();

        var result = await svc.UpdateAsync(created.Id, new CompetitionResult
        {
            CompetitionId = Guid.NewGuid(),
            ExternalParticipantId = guestId,
            BowClass = BowClass.Compound,
            AgeClass = AgeClass.Master,
            Gender = Gender.Female,
            TotalScore = 650,
            XCount = 12,
            Placement = 3,
            IsDisqualified = true,
            Notes = "Note"
        }, ct);

        Assert.Empty(result.Errors);
        var updated = result.Ok();
        Assert.Equal(competitionId, updated.CompetitionId);
        Assert.Null(updated.MemberId);
        Assert.Equal(guestId, updated.ExternalParticipantId);
        Assert.Equal(BowClass.Compound, updated.BowClass);
        Assert.Equal(AgeClass.Master, updated.AgeClass);
        Assert.Equal(Gender.Female, updated.Gender);
        Assert.Equal(650, updated.TotalScore);
        Assert.Equal(12, updated.XCount);
        Assert.Equal(3, updated.Placement);
        Assert.True(updated.IsDisqualified);
        Assert.Equal("Note", updated.Notes);
    }

    [Fact]
    public async Task UpdateAsync_ReportsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new CompetitionResultService(db).UpdateAsync(Guid.NewGuid(), ForMember(), ct);

        Assert.NotEmpty(result.Errors);
        Assert.IsType<NotFound>(result.Value);
    }

    [Fact]
    public async Task UpdateAsync_RequiresExactlyOneParticipant()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionResultService(db);
        var created = (await svc.CreateAsync(ForMember(), ct)).Ok();

        var result = await svc.UpdateAsync(created.Id, Result(), ct);

        Assert.NotEmpty(result.Errors);
        Assert.IsType<Invalid>(result.Value);
        Assert.Contains(Participants.InvalidSelectionError, result.Errors);
    }

    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation, null, DuplicateError)]
    [InlineData(PostgresErrorCodes.CheckViolation, CheckConstraint, Participants.InvalidSelectionError)]
    public async Task UpdateAsync_TurnsAConstraintViolationIntoAValidationError(string sqlState, string? constraint, string expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        var svc = new CompetitionResultService(db);
        var created = (await svc.CreateAsync(ForMember(), ct)).Ok();
        db.FailWith = sqlState;
        db.ConstraintName = constraint;

        var result = await svc.UpdateAsync(created.Id, ForMember(), ct);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(expected, result.Errors);
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheResult()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionResultService(db);
        var created = (await svc.CreateAsync(ForMember(), ct)).Ok();

        Assert.True(await svc.DeleteAsync(created.Id, ct));
        Assert.False(await svc.DeleteAsync(created.Id, ct));
    }
}

public class CompetitionParticipantServiceTests
{
    private const string DuplicateError = "This participant is already registered for the competition.";
    private const string CheckConstraint = "CK_CompetitionParticipant_SingleParticipant";

    private static CompetitionParticipant ForMember(Guid? competitionId = null, Guid? memberId = null) => new()
    {
        CompetitionId = competitionId ?? Guid.NewGuid(),
        MemberId = memberId ?? Guid.NewGuid()
    };

    [Fact]
    public async Task RegisterAsync_SavesWithANewId()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var input = ForMember();
        var postedId = Guid.NewGuid();
        input.Id = postedId;

        var result = await new CompetitionParticipantService(db).RegisterAsync(input, ct);

        Assert.Empty(result.Errors);
        Assert.NotEqual(postedId, result.Ok().Id);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task RegisterAsync_RequiresExactlyOneParticipant(bool hasMember, bool hasExternal)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new CompetitionParticipantService(db).RegisterAsync(new CompetitionParticipant
        {
            MemberId = hasMember ? Guid.NewGuid() : null,
            ExternalParticipantId = hasExternal ? Guid.NewGuid() : null
        }, ct);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(Participants.InvalidSelectionError, result.Errors);
    }

    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation, null, DuplicateError)]
    [InlineData(PostgresErrorCodes.CheckViolation, CheckConstraint, Participants.InvalidSelectionError)]
    public async Task RegisterAsync_TurnsAConstraintViolationIntoAValidationError(string sqlState, string? constraint, string expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        db.FailWith = sqlState;
        db.ConstraintName = constraint;

        var result = await new CompetitionParticipantService(db).RegisterAsync(ForMember(), ct);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(expected, result.Errors);
    }

    [Fact]
    public async Task GetByCompetitionAsync_FiltersAndIncludesTheParticipant()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var competitionId = Guid.NewGuid();
        var member = new Member { Id = Guid.NewGuid(), FirstName = "Anna", LastName = "Berg" };
        db.Members.Add(member);
        var svc = new CompetitionParticipantService(db);
        await svc.RegisterAsync(ForMember(competitionId, member.Id), ct);
        await svc.RegisterAsync(ForMember(), ct);
        db.ChangeTracker.Clear();

        var registered = await svc.GetByCompetitionAsync(competitionId, ct);

        Assert.Equal("Anna", Assert.Single(registered).Member?.FirstName);
    }

    [Fact]
    public async Task RemoveAsync_RemovesTheRegistration()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionParticipantService(db);
        var created = (await svc.RegisterAsync(ForMember(), ct)).Ok();

        Assert.True(await svc.RemoveAsync(created.Id, ct));
        Assert.False(await svc.RemoveAsync(created.Id, ct));
    }
}
