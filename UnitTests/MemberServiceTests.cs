using System.Text;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using aspire.ApiService.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UnitTests;

public class MemberServiceTests
{
    private const string Personnummer = "199001010017";
    private const string OtherPersonnummer = "198112189876";
    private const string DuplicateError = "A member with this personnummer already exists.";
    private const string Header = "FirstName,LastName,DateOfBirth,Email,Personnummer,Phone,Address,JoinDate,IsActive,PreferredBowClass\n";

    private static readonly DateOnly BirthDate = new(1990, 1, 1);

    private static Member NewMember(string first = "Anna", string last = "Berg", string? email = "anna@example.se", string? personnummer = null) => new()
    {
        FirstName = first,
        LastName = last,
        Email = email,
        Personnummer = personnummer,
        DateOfBirth = BirthDate,
        JoinDate = new DateOnly(2020, 1, 1)
    };

    [Fact]
    public async Task GetAllAsync_OrdersByLastNameThenFirstName()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember("Cia", "Berg"), ct);
        await svc.CreateAsync(NewMember("Bo", "Berg"), ct);
        await svc.CreateAsync(NewMember("Ada", "Dahl"), ct);

        var all = await svc.GetAllAsync(ct);

        Assert.Equal(["Bo", "Cia", "Ada"], all.Select(m => m.FirstName));
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsTheMemberOrNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        var created = (await svc.CreateAsync(NewMember(), ct)).Ok();

        Assert.Equal("Anna", (await svc.GetByIdAsync(created.Id, ct))?.FirstName);
        Assert.Null(await svc.GetByIdAsync(Guid.NewGuid(), ct));
    }

    [Fact]
    public async Task CreateAsync_AssignsANewId()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var input = NewMember();
        var postedId = Guid.NewGuid();
        input.Id = postedId;

        var result = await new MemberService(db).CreateAsync(input, ct);

        Assert.NotEqual(postedId, result.Ok().Id);
    }

    [Fact]
    public async Task CreateAsync_RejectsAnInvalidPersonnummer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new MemberService(db).CreateAsync(NewMember(personnummer: "not-a-number"), ct);

        Assert.NotEmpty(result.Errors);
        Assert.Contains("Personnummer is invalid.", result.Errors);
        Assert.False(await db.Members.AnyAsync(ct));
    }

    [Fact]
    public async Task CreateAsync_TurnsARacingDuplicateIntoAValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        db.FailWith = PostgresErrorCodes.UniqueViolation;

        var result = await new MemberService(db).CreateAsync(NewMember(personnummer: Personnummer), ct);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(DuplicateError, result.Errors);
    }

    [Fact]
    public async Task UpdateAsync_CopiesEveryField()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        var created = (await svc.CreateAsync(NewMember(), ct)).Ok();

        var result = await svc.UpdateAsync(created.Id, new Member
        {
            FirstName = "Ny",
            LastName = "Namn",
            Address = "Storgatan 1",
            Phone = "070",
            Email = "ny@example.se",
            Personnummer = "19900101-0017",
            DateOfBirth = new DateOnly(1991, 2, 3),
            JoinDate = new DateOnly(2021, 4, 5),
            IsActive = false,
            PreferredBowClass = BowClass.Barebow
        }, ct);

        Assert.Empty(result.Errors);
        var updated = result.Ok();
        Assert.Equal(created.Id, updated.Id);
        Assert.Equal("Ny", updated.FirstName);
        Assert.Equal("Namn", updated.LastName);
        Assert.Equal("Storgatan 1", updated.Address);
        Assert.Equal("070", updated.Phone);
        Assert.Equal("ny@example.se", updated.Email);
        Assert.Equal(Personnummer, updated.Personnummer);
        Assert.Equal(new DateOnly(1991, 2, 3), updated.DateOfBirth);
        Assert.Equal(new DateOnly(2021, 4, 5), updated.JoinDate);
        Assert.False(updated.IsActive);
        Assert.Equal(BowClass.Barebow, updated.PreferredBowClass);
    }

    [Fact]
    public async Task UpdateAsync_ReportsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new MemberService(db).UpdateAsync(Guid.NewGuid(), NewMember(), ct);

        Assert.IsType<NotFound>(result.Value);
    }

    [Fact]
    public async Task UpdateAsync_RejectsAnInvalidPersonnummer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        var created = (await svc.CreateAsync(NewMember(), ct)).Ok();

        var result = await svc.UpdateAsync(created.Id, NewMember(personnummer: "not-a-number"), ct);

        Assert.IsType<Invalid>(result.Value);
        Assert.Contains("Personnummer is invalid.", result.Errors);
    }

    [Fact]
    public async Task UpdateAsync_RejectsAPersonnummerOwnedByAnotherMember()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember(personnummer: Personnummer), ct);
        var other = (await svc.CreateAsync(NewMember("Bo"), ct)).Ok();

        var result = await svc.UpdateAsync(other.Id, NewMember("Bo", personnummer: Personnummer), ct);

        Assert.Contains(DuplicateError, result.Errors);
    }

    [Fact]
    public async Task UpdateAsync_TurnsARacingDuplicateIntoAValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        var svc = new MemberService(db);
        var created = (await svc.CreateAsync(NewMember(), ct)).Ok();
        db.FailWith = PostgresErrorCodes.UniqueViolation;

        var result = await svc.UpdateAsync(created.Id, NewMember(personnummer: Personnummer), ct);

        Assert.Contains(DuplicateError, result.Errors);
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheMember()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        var created = (await svc.CreateAsync(NewMember(), ct)).Ok();

        Assert.True(await svc.DeleteAsync(created.Id, ct));
        Assert.False(await svc.DeleteAsync(created.Id, ct));
        Assert.False(await db.Members.AnyAsync(ct));
    }

    [Fact]
    public async Task ImportAsync_CreatesAMemberFromEveryColumn()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new MemberService(db).ImportAsync(TestDb.Csv(
            Header + "Anna,Berg,1990-01-01,anna@example.se,19900101-0017,070,Storgatan 1,2021-04-05,false,compound\n"), ct);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Errors);
        var saved = await db.Members.SingleAsync(ct);
        Assert.Equal("Anna", saved.FirstName);
        Assert.Equal("Berg", saved.LastName);
        Assert.Equal(BirthDate, saved.DateOfBirth);
        Assert.Equal("anna@example.se", saved.Email);
        Assert.Equal(Personnummer, saved.Personnummer);
        Assert.Equal("070", saved.Phone);
        Assert.Equal("Storgatan 1", saved.Address);
        Assert.Equal(new DateOnly(2021, 4, 5), saved.JoinDate);
        Assert.False(saved.IsActive);
        Assert.Equal(BowClass.Compound, saved.PreferredBowClass);
    }

    [Fact]
    public async Task ImportAsync_DefaultsTheOptionalColumns()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var before = DateOnly.FromDateTime(DateTime.Today);

        await new MemberService(db).ImportAsync(TestDb.Csv("FirstName,LastName,DateOfBirth\nAnna,Berg,1990-01-01\n"), ct);

        var saved = await db.Members.SingleAsync(ct);
        Assert.Null(saved.Email);
        Assert.Null(saved.Personnummer);
        Assert.True(saved.IsActive);
        Assert.Equal(BowClass.Recurve, saved.PreferredBowClass);
        Assert.InRange(saved.JoinDate, before, DateOnly.FromDateTime(DateTime.Today));
    }

    [Fact]
    public async Task ImportAsync_UpdatesTheMemberWithTheSameEmailAndBirthDate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        var existing = (await svc.CreateAsync(NewMember(), ct)).Ok();

        var result = await svc.ImportAsync(TestDb.Csv(
            Header + "Ny,Namn,1990-01-01,anna@example.se,19900101-0017,070,Storgatan 1,2021-04-05,false,barebow\n"), ct);

        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Updated);
        var saved = await db.Members.SingleAsync(ct);
        Assert.Equal(existing.Id, saved.Id);
        Assert.Equal("Ny", saved.FirstName);
        Assert.Equal("Namn", saved.LastName);
        Assert.Equal(Personnummer, saved.Personnummer);
        Assert.Equal("070", saved.Phone);
        Assert.Equal("Storgatan 1", saved.Address);
        Assert.Equal(new DateOnly(2021, 4, 5), saved.JoinDate);
        Assert.False(saved.IsActive);
        Assert.Equal(BowClass.Barebow, saved.PreferredBowClass);
    }

    [Fact]
    public async Task ImportAsync_SameEmailWithAnotherBirthDateIsANewMember()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember(), ct);

        var result = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email\nBo,Berg,2010-05-05,anna@example.se\n"), ct);

        Assert.Equal(1, result.Imported);
        Assert.Equal(2, await db.Members.CountAsync(ct));
    }

    [Theory]
    [InlineData(",Berg,1990-01-01,", "Row 2: FirstName is required.")]
    [InlineData("Anna,,1990-01-01,", "Row 2: LastName is required.")]
    [InlineData("Anna,Berg,not-a-date,", "Row 2: Invalid DateOfBirth 'not-a-date'.")]
    [InlineData("Anna,Berg,1990-01-01,not-a-number", "Row 2: Personnummer is invalid.")]
    public async Task ImportAsync_ReportsAnInvalidRow(string row, string expectedError)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new MemberService(db).ImportAsync(
            TestDb.Csv("FirstName,LastName,DateOfBirth,Personnummer\n" + row + "\n"), ct);

        Assert.Equal(expectedError, Assert.Single(result.Errors));
        Assert.False(await db.Members.AnyAsync(ct));
    }

    [Fact]
    public async Task ImportAsync_ReleasesAPersonnummerTheMemberMovesAwayFrom()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember(personnummer: Personnummer), ct);

        // Row 2 moves Anna to another number, which frees hers for the new member on row 3.
        var result = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email,Personnummer\n" +
            $"Anna,Berg,1990-01-01,anna@example.se,{OtherPersonnummer}\n" +
            $"Bo,Dahl,1985-05-05,bo@example.se,{Personnummer}\n"), ct);

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Updated);
        Assert.Equal(1, result.Imported);
        Assert.Equal(Personnummer, (await db.Members.SingleAsync(m => m.FirstName == "Bo", ct)).Personnummer);
    }

    [Fact]
    public async Task ImportAsync_RejectsAPersonnummerOwnedByAnotherMember()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember(personnummer: Personnummer), ct);

        var result = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email,Personnummer\n" +
            $"Bo,Dahl,1985-05-05,bo@example.se,{Personnummer}\n"), ct);

        Assert.Equal("Row 2: A member with this personnummer already exists.", Assert.Single(result.Errors));
        Assert.Equal(0, result.Imported);
        Assert.Equal("Anna", (await db.Members.SingleAsync(ct)).FirstName);
    }

    [Fact]
    public async Task ImportAsync_RejectsAPersonnummerUsedEarlierInTheFile()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        // The rejected row 3 must leave row 4 unaffected.
        var result = await new MemberService(db).ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email,Personnummer\n" +
            $"Anna,Berg,1990-01-01,anna@example.se,{Personnummer}\n" +
            $"Bo,Dahl,1985-05-05,bo@example.se,{Personnummer}\n" +
            $"Cia,Ek,1980-03-03,,{OtherPersonnummer}\n"), ct);

        Assert.Equal("Row 3: A member with this personnummer already exists.", Assert.Single(result.Errors));
        Assert.Equal(2, result.Imported);
        Assert.False(await db.Members.AnyAsync(m => m.FirstName == "Bo", ct));
    }

    [Fact]
    public async Task ImportAsync_ARejectedPersonnummerLeavesTheExistingMemberUnchanged()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember("Anna", email: "anna@example.se"), ct);
        await svc.CreateAsync(NewMember("Bo", email: "bo@example.se", personnummer: Personnummer), ct);

        var result = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email,Personnummer\n" +
            $"Ny,Namn,1990-01-01,anna@example.se,{Personnummer}\n"), ct);

        Assert.Single(result.Errors);
        Assert.Equal(0, result.Updated);
        Assert.Equal("Anna", (await db.Members.AsNoTracking().SingleAsync(m => m.Email == "anna@example.se", ct)).FirstName);
    }

    [Fact]
    public async Task ImportAsync_ReportsARowMatchingBothTwinsAndLeavesThemAlone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember("Anna", email: "family@example.se"), ct);
        await svc.CreateAsync(NewMember("Bo", email: "family@example.se"), ct);

        var result = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email\n" +
            "Ny,Namn,1990-01-01,family@example.se\n" +
            "Cia,Dahl,1985-05-05,cia@example.se\n"), ct);

        Assert.Equal("Row 2: matches 2 existing members.", Assert.Single(result.Errors));
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Updated);
        Assert.Equal(2, await db.Members.CountAsync(m => m.LastName == "Berg", ct));
    }

    [Fact]
    public async Task ImportAsync_ARowMatchingTwinsDoesNotClaimItsPersonnummer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember("Anna", email: "family@example.se"), ct);
        await svc.CreateAsync(NewMember("Bo", email: "family@example.se"), ct);

        // Row 2 is rejected, so its number stays free for row 3.
        var result = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email,Personnummer\n" +
            $"Ny,Namn,1990-01-01,family@example.se,{Personnummer}\n" +
            $"Cia,Dahl,1985-05-05,cia@example.se,{Personnummer}\n"), ct);

        Assert.Equal("Row 2: matches 2 existing members.", Assert.Single(result.Errors));
        Assert.Equal(Personnummer, (await db.Members.SingleAsync(m => m.FirstName == "Cia", ct)).Personnummer);
    }

    [Fact]
    public async Task ImportAsync_ARowRepeatedInTheFileUpdatesTheFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);

        var result = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email,Personnummer\n" +
            $"Anna,Berg,1990-01-01,anna@example.se,{Personnummer}\n" +
            $"Annika,Berg,1990-01-01,anna@example.se,{Personnummer}\n"), ct);

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Updated);
        Assert.Equal("Annika", (await db.Members.SingleAsync(ct)).FirstName);

        var again = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email\nAnna,Berg,1990-01-01,anna@example.se\n"), ct);

        Assert.Equal(1, again.Updated);
    }

    [Fact]
    public async Task ImportAsync_SurvivesTwinsSharingAnEmail()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember("Anna", email: "family@example.se"), ct);
        await svc.CreateAsync(NewMember("Bo", email: "family@example.se"), ct);

        var result = await svc.ImportAsync(TestDb.Csv(
            "FirstName,LastName,DateOfBirth,Email\nCia,Dahl,1985-05-05,cia@example.se\n"), ct);

        Assert.Equal(1, result.Imported);
    }

    [Fact]
    public async Task ExportAsync_WritesEveryMemberAsCsv()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        var input = NewMember(personnummer: Personnummer);
        input.Phone = "070";
        input.Address = "Storgatan 1";
        input.IsActive = false;
        input.PreferredBowClass = BowClass.Compound;
        await svc.CreateAsync(input, ct);

        var file = await svc.ExportAsync(ExportFormat.Csv, ct);

        Assert.Equal("members.csv", file.FileName);
        Assert.Equal(
            "First Name,Last Name,Personnummer,Date of Birth,Address,Phone,Email,Join Date,Bow Class,Status\n" +
            "Anna,Berg,199001010017,1990-01-01,Storgatan 1,070,anna@example.se,2020-01-01,Compound,Inactive\n",
            Encoding.UTF8.GetString(file.Content).ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task ExportAsync_WritesXlsxOnRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember(), ct);

        var file = await svc.ExportAsync(ExportFormat.Xlsx, ct);

        Assert.Equal("members.xlsx", file.FileName);
        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        var sheet = workbook.Worksheet("Members");
        Assert.Equal("Anna", sheet.Cell(2, 1).GetValue<string>());
        Assert.Equal("Active", sheet.Cell(2, 10).GetValue<string>());
    }
}
