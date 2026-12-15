using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using aspire.ApiService.Services;
using Microsoft.EntityFrameworkCore;

namespace UnitTests;

public class CompetitionServiceTests
{
    private static readonly DateOnly Date = new(2025, 6, 1);

    private static Competition NewCompetition(string name = "Club Open") => new()
    {
        Name = name,
        Date = Date,
        Location = "Lund",
        RoundType = "WA720",
        Type = CompetitionType.Outdoor
    };

    [Fact]
    public async Task CreateAsync_AssignsANewId()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var postedId = Guid.NewGuid();

        var created = await new CompetitionService(db).CreateAsync(new Competition { Id = postedId, Name = "Club Open" }, ct);

        Assert.NotEqual(postedId, created.Id);
        Assert.NotEqual(Guid.Empty, created.Id);
    }

    [Fact]
    public async Task GetAllAsync_ReturnsEveryCompetition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        await svc.CreateAsync(NewCompetition("A"), ct);
        await svc.CreateAsync(NewCompetition("B"), ct);

        var all = await svc.GetAllAsync(ct);

        Assert.Equal(["A", "B"], all.Select(c => c.Name).Order());
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsTheCompetitionOrNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        var created = await svc.CreateAsync(NewCompetition(), ct);

        Assert.Equal("Club Open", (await svc.GetByIdAsync(created.Id, ct))?.Name);
        Assert.Null(await svc.GetByIdAsync(Guid.NewGuid(), ct));
    }

    [Fact]
    public async Task UpdateAsync_CopiesEveryField()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        var created = await svc.CreateAsync(NewCompetition(), ct);

        var updated = await svc.UpdateAsync(created.Id, new Competition
        {
            Name = "Renamed",
            Date = new DateOnly(2026, 1, 2),
            Location = "Malmö",
            RoundType = "WA18",
            Type = CompetitionType.Indoor,
            Description = "Moved indoors"
        }, ct);

        Assert.NotNull(updated);
        Assert.Equal(created.Id, updated.Id);
        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(new DateOnly(2026, 1, 2), updated.Date);
        Assert.Equal("Malmö", updated.Location);
        Assert.Equal("WA18", updated.RoundType);
        Assert.Equal(CompetitionType.Indoor, updated.Type);
        Assert.Equal("Moved indoors", updated.Description);
    }

    [Fact]
    public async Task UpdateAsync_ReturnsNullWhenMissing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        Assert.Null(await new CompetitionService(db).UpdateAsync(Guid.NewGuid(), NewCompetition(), ct));
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheCompetition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        var created = await svc.CreateAsync(NewCompetition(), ct);

        Assert.True(await svc.DeleteAsync(created.Id, ct));
        Assert.False(await db.Competitions.AnyAsync(ct));
    }

    [Fact]
    public async Task DeleteAsync_ReturnsFalseWhenMissing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        Assert.False(await new CompetitionService(db).DeleteAsync(Guid.NewGuid(), ct));
    }

    [Fact]
    public async Task ImportAsync_CreatesNewCompetitions()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new CompetitionService(db).ImportAsync(TestDb.Csv(
            "Name,Date,Location,RoundType,Type,Description\n" +
            "Club Open,2025-06-01,Lund,WA720,outdoor,Annual\n"), ct);

        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Updated);
        Assert.Empty(result.Errors);
        var saved = await db.Competitions.SingleAsync(ct);
        Assert.NotEqual(Guid.Empty, saved.Id);
        Assert.Equal("Club Open", saved.Name);
        Assert.Equal(Date, saved.Date);
        Assert.Equal("Lund", saved.Location);
        Assert.Equal("WA720", saved.RoundType);
        Assert.Equal(CompetitionType.Outdoor, saved.Type);
        Assert.Equal("Annual", saved.Description);
    }

    [Fact]
    public async Task ImportAsync_UpdatesTheCompetitionWithTheSameNameAndDate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        var existing = await svc.CreateAsync(NewCompetition(), ct);

        var result = await svc.ImportAsync(TestDb.Csv(
            "Name,Date,Location,RoundType,Type,Description\n" +
            "Club Open,2025-06-01,Malmö,WA18,Field,Moved\n"), ct);

        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Updated);
        var saved = await db.Competitions.SingleAsync(ct);
        Assert.Equal(existing.Id, saved.Id);
        Assert.Equal("Malmö", saved.Location);
        Assert.Equal("WA18", saved.RoundType);
        Assert.Equal(CompetitionType.Field, saved.Type);
        Assert.Equal("Moved", saved.Description);
    }

    [Fact]
    public async Task ImportAsync_BlankOptionalColumnsResetTheExistingCompetition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        var existing = NewCompetition();
        existing.Description = "Annual";
        await svc.CreateAsync(existing, ct);

        await svc.ImportAsync(TestDb.Csv(
            "Name,Date,Location,RoundType,Type,Description\nClub Open,2025-06-01,Lund,WA720,,\n"), ct);

        var saved = await db.Competitions.SingleAsync(ct);
        Assert.Null(saved.Description);
        Assert.Equal(CompetitionType.Indoor, saved.Type);
    }

    [Fact]
    public async Task ImportAsync_SameNameOnAnotherDateIsANewCompetition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        await svc.CreateAsync(NewCompetition(), ct);

        var result = await svc.ImportAsync(TestDb.Csv("Name,Date,Location,RoundType\nClub Open,2026-06-01,Lund,WA720\n"), ct);

        Assert.Equal(1, result.Imported);
        Assert.Equal(2, await db.Competitions.CountAsync(ct));
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("")]
    public async Task ImportAsync_UnknownTypeDefaultsToIndoor(string type)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        await new CompetitionService(db).ImportAsync(TestDb.Csv(
            $"Name,Date,Location,RoundType,Type\nClub Open,2025-06-01,Lund,WA720,{type}\n"), ct);

        Assert.Equal(CompetitionType.Indoor, (await db.Competitions.SingleAsync(ct)).Type);
    }

    [Theory]
    [InlineData(",2025-06-01,Lund,WA720", "Row 2: Name is required.")]
    [InlineData("Open,2025-06-01,,WA720", "Row 2: Location is required.")]
    [InlineData("Open,2025-06-01,Lund,", "Row 2: RoundType is required.")]
    [InlineData("Open,not-a-date,Lund,WA720", "Row 2: Date is required.")]
    [InlineData(",not-a-date,,", "Row 2: Name is required.")]
    public async Task ImportAsync_ReportsAnInvalidRowAndSavesNothingForIt(string row, string expectedError)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new CompetitionService(db).ImportAsync(TestDb.Csv($"Name,Date,Location,RoundType\n{row}\n"), ct);

        Assert.Equal(expectedError, Assert.Single(result.Errors));
        Assert.Equal(0, result.Imported);
        Assert.False(await db.Competitions.AnyAsync(ct));
    }

    [Fact]
    public async Task ImportAsync_KeepsTheValidRowsAroundAnInvalidOne()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new CompetitionService(db).ImportAsync(TestDb.Csv(
            "Name,Date,Location,RoundType\n" +
            "A,2025-06-01,Lund,WA720\n" +
            ",2025-06-02,Lund,WA720\n" +
            "C,2025-06-03,Lund,WA720\n"), ct);

        Assert.Equal(2, result.Imported);
        Assert.Equal("Row 3: Name is required.", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task ImportAsync_UnreadableFileIsAFormatError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        await Assert.ThrowsAsync<SpreadsheetFormatException>(
            () => new CompetitionService(db).ImportAsync(TestDb.Csv(string.Empty), ct));
    }

    [Fact]
    public async Task ImportAsync_ReportsARowMatchingSeveralCompetitionsAndLeavesThemAlone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        await svc.CreateAsync(NewCompetition(), ct);
        await svc.CreateAsync(NewCompetition(), ct);

        var result = await svc.ImportAsync(TestDb.Csv(
            "Name,Date,Location,RoundType\n" +
            "Club Open,2025-06-01,Malmö,WA18\n" +
            "Other,2025-07-01,Lund,WA720\n"), ct);

        Assert.Equal("Row 2: matches 2 existing competitions.", Assert.Single(result.Errors));
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Updated);
        Assert.Equal(2, await db.Competitions.CountAsync(c => c.Location == "Lund" && c.Name == "Club Open", ct));
    }

    [Fact]
    public async Task ImportAsync_ARowRepeatedInTheFileUpdatesTheFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);

        var result = await svc.ImportAsync(TestDb.Csv(
            "Name,Date,Location,RoundType\n" +
            "Club Open,2025-06-01,Lund,WA720\n" +
            "Club Open,2025-06-01,Malmö,WA18\n"), ct);

        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Updated);
        Assert.Equal("Malmö", (await db.Competitions.SingleAsync(ct)).Location);

        var again = await svc.ImportAsync(TestDb.Csv("Name,Date,Location,RoundType\nClub Open,2025-06-01,Ystad,WA18\n"), ct);

        Assert.Equal(1, again.Updated);
    }

    [Fact]
    public async Task ImportAsync_SurvivesTwoCompetitionsWithTheSameNameAndDate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new CompetitionService(db);
        await svc.CreateAsync(NewCompetition(), ct);
        await svc.CreateAsync(NewCompetition(), ct);

        var result = await svc.ImportAsync(TestDb.Csv("Name,Date,Location,RoundType\nOther,2025-07-01,Lund,WA720\n"), ct);

        Assert.Equal(1, result.Imported);
    }
}
