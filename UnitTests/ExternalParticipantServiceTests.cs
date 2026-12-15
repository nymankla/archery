using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using aspire.ApiService.Services;
using Microsoft.EntityFrameworkCore;

namespace UnitTests;

public class ExternalParticipantServiceTests
{
    private const string Header = "FirstName,LastName,Email,Phone,ClubAffiliation\n";

    private static ExternalParticipant Guest(string first = "Bo", string last = "Berg", string? email = "bo@example.se") => new()
    {
        FirstName = first,
        LastName = last,
        Email = email
    };

    [Fact]
    public async Task CreateAsync_AssignsANewId()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var postedId = Guid.NewGuid();
        var guest = Guest();
        guest.Id = postedId;

        var created = await new ExternalParticipantService(db).CreateAsync(guest, ct);

        Assert.NotEqual(postedId, created.Id);
    }

    [Fact]
    public async Task GetAllAsync_OrdersByLastNameThenFirstName()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);
        await svc.CreateAsync(Guest("Cia", "Berg"), ct);
        await svc.CreateAsync(Guest("Bo", "Berg"), ct);
        await svc.CreateAsync(Guest("Ada", "Dahl"), ct);

        var all = await svc.GetAllAsync(ct);

        Assert.Equal(["Bo", "Cia", "Ada"], all.Select(p => p.FirstName));
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsTheGuestOrNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);
        var created = await svc.CreateAsync(Guest(), ct);

        Assert.Equal("Bo", (await svc.GetByIdAsync(created.Id, ct))?.FirstName);
        Assert.Null(await svc.GetByIdAsync(Guid.NewGuid(), ct));
    }

    [Fact]
    public async Task UpdateAsync_CopiesEveryField()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);
        var created = await svc.CreateAsync(Guest(), ct);

        var updated = await svc.UpdateAsync(created.Id, new ExternalParticipant
        {
            FirstName = "Ny",
            LastName = "Namn",
            Phone = "070",
            Email = "ny@example.se",
            ClubAffiliation = "Lunds BK"
        }, ct);

        Assert.NotNull(updated);
        Assert.Equal(created.Id, updated.Id);
        Assert.Equal("Ny", updated.FirstName);
        Assert.Equal("Namn", updated.LastName);
        Assert.Equal("070", updated.Phone);
        Assert.Equal("ny@example.se", updated.Email);
        Assert.Equal("Lunds BK", updated.ClubAffiliation);
    }

    [Fact]
    public async Task UpdateAsync_ReturnsNullWhenMissing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        Assert.Null(await new ExternalParticipantService(db).UpdateAsync(Guid.NewGuid(), Guest(), ct));
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheGuest()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);
        var created = await svc.CreateAsync(Guest(), ct);

        Assert.True(await svc.DeleteAsync(created.Id, ct));
        Assert.False(await svc.DeleteAsync(created.Id, ct));
        Assert.False(await db.ExternalParticipants.AnyAsync(ct));
    }

    [Fact]
    public async Task ImportAsync_CreatesNewGuests()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new ExternalParticipantService(db).ImportAsync(
            TestDb.Csv(Header + "Bo,Berg,bo@example.se,070,Lunds BK\n"), ct);

        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Updated);
        Assert.Empty(result.Errors);
        var saved = await db.ExternalParticipants.SingleAsync(ct);
        Assert.NotEqual(Guid.Empty, saved.Id);
        Assert.Equal("Bo", saved.FirstName);
        Assert.Equal("Berg", saved.LastName);
        Assert.Equal("bo@example.se", saved.Email);
        Assert.Equal("070", saved.Phone);
        Assert.Equal("Lunds BK", saved.ClubAffiliation);
    }

    [Fact]
    public async Task ImportAsync_UpdatesTheGuestWithTheSameEmail()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);
        var existing = await svc.CreateAsync(Guest(), ct);

        var result = await svc.ImportAsync(TestDb.Csv(Header + "Ny,Namn,bo@example.se,070,Lunds BK\n"), ct);

        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Updated);
        var saved = await db.ExternalParticipants.SingleAsync(ct);
        Assert.Equal(existing.Id, saved.Id);
        Assert.Equal("Ny", saved.FirstName);
        Assert.Equal("Namn", saved.LastName);
        Assert.Equal("070", saved.Phone);
        Assert.Equal("Lunds BK", saved.ClubAffiliation);
    }

    [Fact]
    public async Task ImportAsync_BlankOptionalColumnsClearTheExistingGuest()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);
        var existing = Guest();
        existing.Phone = "070";
        existing.ClubAffiliation = "Lunds BK";
        await svc.CreateAsync(existing, ct);

        await svc.ImportAsync(TestDb.Csv(Header + "Bo,Berg,bo@example.se,,\n"), ct);

        var saved = await db.ExternalParticipants.SingleAsync(ct);
        Assert.Null(saved.Phone);
        Assert.Null(saved.ClubAffiliation);
    }

    [Fact]
    public async Task ImportAsync_KeepsTheValidRowsAroundAnInvalidOne()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new ExternalParticipantService(db).ImportAsync(
            TestDb.Csv(Header + "Bo,Berg,,,\n,Ek,,,\nCia,Dahl,,,\n"), ct);

        Assert.Equal(2, result.Imported);
        Assert.Equal("Row 3: FirstName is required.", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task ImportAsync_RowsWithoutEmailAreAlwaysNew()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new ExternalParticipantService(db).ImportAsync(
            TestDb.Csv(Header + "Bo,Berg,,,\nBo,Berg,,,\n"), ct);

        Assert.Equal(2, result.Imported);
        Assert.All(await db.ExternalParticipants.ToListAsync(ct), p => Assert.Null(p.Email));
    }

    [Theory]
    [InlineData(",Berg,,,", "Row 2: FirstName is required.")]
    [InlineData("Bo,,,,", "Row 2: LastName is required.")]
    [InlineData(",,bo@example.se,,", "Row 2: FirstName is required.")]
    public async Task ImportAsync_ReportsAnInvalidRow(string row, string expectedError)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new ExternalParticipantService(db).ImportAsync(TestDb.Csv(Header + row + "\n"), ct);

        Assert.Equal(expectedError, Assert.Single(result.Errors));
        Assert.False(await db.ExternalParticipants.AnyAsync(ct));
    }

    [Fact]
    public async Task ImportAsync_ReportsARowMatchingSeveralGuestsAndLeavesThemAlone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);
        await svc.CreateAsync(Guest("Bo", "Berg", "family@example.se"), ct);
        await svc.CreateAsync(Guest("Cia", "Berg", "family@example.se"), ct);

        var result = await svc.ImportAsync(TestDb.Csv(
            Header +
            "Ny,Namn,family@example.se,,\n" +
            "Ada,Dahl,ada@example.se,,\n"), ct);

        Assert.Equal("Row 2: matches 2 existing guests.", Assert.Single(result.Errors));
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Updated);
        Assert.Equal(2, await db.ExternalParticipants.CountAsync(p => p.LastName == "Berg", ct));
    }

    [Fact]
    public async Task ImportAsync_ARowRepeatedInTheFileUpdatesTheFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);

        var result = await svc.ImportAsync(TestDb.Csv(
            Header +
            "Bo,Berg,bo@example.se,,\n" +
            "Bosse,Berg,bo@example.se,,\n"), ct);

        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Updated);
        Assert.Equal("Bosse", (await db.ExternalParticipants.SingleAsync(ct)).FirstName);

        var again = await svc.ImportAsync(TestDb.Csv(Header + "Bo,Berg,bo@example.se,,\n"), ct);

        Assert.Equal(1, again.Updated);
    }

    [Fact]
    public async Task ImportAsync_SurvivesTwoGuestsSharingAnEmail()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new ExternalParticipantService(db);
        await svc.CreateAsync(Guest("Bo", "Berg", "family@example.se"), ct);
        await svc.CreateAsync(Guest("Cia", "Berg", "family@example.se"), ct);

        var result = await svc.ImportAsync(TestDb.Csv(Header + "Ada,Dahl,ada@example.se,,\n"), ct);

        Assert.Equal(1, result.Imported);
    }

    [Fact]
    public async Task ImportAsync_UnreadableFileIsAFormatError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        await Assert.ThrowsAsync<SpreadsheetFormatException>(
            () => new ExternalParticipantService(db).ImportAsync(TestDb.Csv(string.Empty), ct));
    }
}
