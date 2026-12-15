using Archery.Data;
using aspire.ApiService.Infrastructure;
using Archery.Data.Models;
using aspire.ApiService.Services;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace UnitTests;

public class MemberPersonnummerTests
{
    private static ArcheryDbContext CreateDb() => new(
        new DbContextOptionsBuilder<ArcheryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Member NewMember(string first, string last, string? personnummer = null) => new()
    {
        Id = Guid.NewGuid(),
        FirstName = first,
        LastName = last,
        Personnummer = personnummer,
        IsActive = true,
        DateOfBirth = new DateOnly(1990, 1, 1),
        JoinDate = new DateOnly(2020, 1, 1)
    };

    [Theory]
    [InlineData("19900101-0017", "199001010017")]
    [InlineData("9001010017", "199001010017")]
    [InlineData("900101-0017", "199001010017")]
    public void PersonnummerParser_NormalizesValidFormats(string input, string expected)
    {
        var result = PersonnummerParser.Normalize(input);

        Assert.Empty(result.Errors);
        Assert.Equal(expected, result.Ok());
    }

    [Theory]
    [InlineData("19900101-0018")]
    [InlineData("19901301-0017")]
    [InlineData("not-a-number")]
    public void PersonnummerParser_RejectsInvalidValues(string input)
    {
        var result = PersonnummerParser.Normalize(input);

        Assert.NotEmpty(result.Errors);
        Assert.Contains("Personnummer is invalid.", result.Errors);
    }

    [Fact]
    public async Task CreateAsync_AllowsMissingPersonnummer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var svc = new MemberService(db);

        var member = await svc.CreateAsync(NewMember("Anna", "Optional"), ct);

        Assert.Empty(member.Errors);
        Assert.Null(member.Ok().Personnummer);
    }

    [Fact]
    public async Task CreateAsync_NormalizesPersonnummerBeforeSaving()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var svc = new MemberService(db);

        var member = await svc.CreateAsync(NewMember("Anna", "Normalized", "900101-0017"), ct);

        Assert.Empty(member.Errors);
        Assert.Equal("199001010017", member.Ok().Personnummer);
    }

    [Fact]
    public async Task CreateAsync_ReturnsValidationError_ForDuplicatePersonnummer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var svc = new MemberService(db);
        await svc.CreateAsync(NewMember("Anna", "First", "900101-0017"), ct);

        var result = await svc.CreateAsync(NewMember("Bertil", "Second", "199001010017"), ct);

        Assert.NotEmpty(result.Errors);
        Assert.Contains("A member with this personnummer already exists.", result.Errors);
    }

    [Fact]
    public async Task UpdateAsync_AllowsExistingMemberToKeepSamePersonnummer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var svc = new MemberService(db);
        var created = await svc.CreateAsync(NewMember("Anna", "Keep", "900101-0017"), ct);

        var member = created.Ok();
        member.Phone = "123";
        member.Personnummer = "19900101-0017";

        var updated = await svc.UpdateAsync(member.Id, member, ct);

        Assert.Empty(updated.Errors);
        Assert.Equal("199001010017", updated.Ok().Personnummer);
        Assert.Equal("123", updated.Ok().Phone);
    }

    private static FormFile Csv(string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "members.csv");
    }

    [Fact]
    public async Task ImportAsync_RejectsAPersonnummerRepeatedWithinTheFile()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var svc = new MemberService(db);

        var result = await svc.ImportAsync(Csv("""
            FirstName,LastName,DateOfBirth,Email,Personnummer
            Anna,First,1990-01-01,anna@example.com,900101-0017
            Bertil,Second,1990-01-01,bertil@example.com,19900101-0017
            """), ct);

        Assert.Equal(1, result.Imported);
        Assert.Equal(["Row 3: A member with this personnummer already exists."], result.Errors);
        Assert.Equal(1, await db.Members.CountAsync(ct));
    }

    [Fact]
    public async Task ImportAsync_RejectsAPersonnummerOwnedByAnotherMember()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        db.Members.Add(NewMember("Existing", "Owner", "199001010017"));
        await db.SaveChangesAsync(ct);
        var svc = new MemberService(db);

        var result = await svc.ImportAsync(Csv("""
            FirstName,LastName,DateOfBirth,Email,Personnummer
            Anna,New,1985-05-05,anna@example.com,900101-0017
            """), ct);

        Assert.Equal(0, result.Imported);
        Assert.Equal(["Row 2: A member with this personnummer already exists."], result.Errors);
    }
}
