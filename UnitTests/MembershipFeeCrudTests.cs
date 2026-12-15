using Archery.Data;
using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using aspire.ApiService.Services;
using BulkFeeRequest = Archery.Client.BulkFeeRequest;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UnitTests;

public class MembershipFeeCrudTests
{
    private const string DuplicateError = "A membership fee already exists for this member and year.";
    private const int Year = 2025;

    private static readonly DateOnly DueDate = new(Year, 3, 31);

    private static MembershipFee Fee(Guid memberId, int year = Year) => new()
    {
        MemberId = memberId,
        Year = year,
        Amount = 500,
        DueDate = DueDate,
        Status = FeeStatus.Unpaid
    };

    private static async Task<Guid> AddMemberAsync(ArcheryDbContext db, int birthYear, CancellationToken ct)
    {
        var member = new Member { Id = Guid.NewGuid(), FirstName = "A", LastName = "B", IsActive = true, DateOfBirth = new DateOnly(birthYear, 6, 1) };
        db.Members.Add(member);
        await db.SaveChangesAsync(ct);
        return member.Id;
    }

    [Fact]
    public async Task GetAllAsync_FiltersByMemberOnRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MembershipFeeService(db);
        var memberId = Guid.NewGuid();
        await svc.CreateAsync(Fee(memberId), ct);
        await svc.CreateAsync(Fee(Guid.NewGuid()), ct);

        Assert.Equal(2, (await svc.GetAllAsync(ct: ct)).Count);
        Assert.Equal(memberId, Assert.Single(await svc.GetAllAsync(memberId, ct)).MemberId);
    }

    [Fact]
    public async Task GetByMemberAsync_ReturnsOnlyThatMembersFees()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MembershipFeeService(db);
        var memberId = Guid.NewGuid();
        await svc.CreateAsync(Fee(memberId, 2024), ct);
        await svc.CreateAsync(Fee(memberId, 2025), ct);
        await svc.CreateAsync(Fee(Guid.NewGuid()), ct);

        Assert.Equal(2, (await svc.GetByMemberAsync(memberId, ct)).Count);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsTheFeeOrNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MembershipFeeService(db);
        var created = (await svc.CreateAsync(Fee(Guid.NewGuid()), ct)).Ok();

        Assert.Equal(500, (await svc.GetByIdAsync(created.Id, ct))?.Amount);
        Assert.Null(await svc.GetByIdAsync(Guid.NewGuid(), ct));
    }

    [Fact]
    public async Task CreateAsync_AssignsANewId()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var input = Fee(Guid.NewGuid());
        var postedId = Guid.NewGuid();
        input.Id = postedId;

        var result = await new MembershipFeeService(db).CreateAsync(input, ct);

        Assert.Empty(result.Errors);
        Assert.NotEqual(postedId, result.Ok().Id);
    }

    [Fact]
    public async Task CreateAsync_TurnsARacingDuplicateIntoAValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        db.FailWith = PostgresErrorCodes.UniqueViolation;

        var result = await new MembershipFeeService(db).CreateAsync(Fee(Guid.NewGuid()), ct);

        Assert.Contains(DuplicateError, result.Errors);
    }

    [Fact]
    public async Task UpdateAsync_CopiesEveryFieldButKeepsTheMember()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MembershipFeeService(db);
        var memberId = Guid.NewGuid();
        var created = (await svc.CreateAsync(Fee(memberId), ct)).Ok();

        var result = await svc.UpdateAsync(created.Id, new MembershipFee
        {
            MemberId = Guid.NewGuid(),
            Year = 2026,
            Amount = 600,
            DueDate = new DateOnly(2026, 4, 30),
            PaidDate = new DateOnly(2026, 4, 1),
            Status = FeeStatus.Paid
        }, ct);

        Assert.Empty(result.Errors);
        var updated = result.Ok();
        Assert.Equal(memberId, updated.MemberId);
        Assert.Equal(2026, updated.Year);
        Assert.Equal(600, updated.Amount);
        Assert.Equal(new DateOnly(2026, 4, 30), updated.DueDate);
        Assert.Equal(new DateOnly(2026, 4, 1), updated.PaidDate);
        Assert.Equal(FeeStatus.Paid, updated.Status);
    }

    [Fact]
    public async Task UpdateAsync_ReportsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();

        var result = await new MembershipFeeService(db).UpdateAsync(Guid.NewGuid(), Fee(Guid.NewGuid()), ct);

        Assert.IsType<NotFound>(result.Value);
    }

    [Fact]
    public async Task UpdateAsync_RejectsMovingToAYearTheMemberAlreadyHas()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MembershipFeeService(db);
        var memberId = Guid.NewGuid();
        await svc.CreateAsync(Fee(memberId, 2024), ct);
        var fee = (await svc.CreateAsync(Fee(memberId, 2025), ct)).Ok();

        var result = await svc.UpdateAsync(fee.Id, Fee(memberId, 2024), ct);

        Assert.IsType<Invalid>(result.Value);
        Assert.Contains(DuplicateError, result.Errors);
    }

    [Fact]
    public async Task UpdateAsync_AllowsKeepingTheSameYear()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MembershipFeeService(db);
        var memberId = Guid.NewGuid();
        var fee = (await svc.CreateAsync(Fee(memberId), ct)).Ok();

        Assert.Empty((await svc.UpdateAsync(fee.Id, Fee(memberId), ct)).Errors);
    }

    [Fact]
    public async Task UpdateAsync_TurnsARacingDuplicateIntoAValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        var svc = new MembershipFeeService(db);
        var memberId = Guid.NewGuid();
        var fee = (await svc.CreateAsync(Fee(memberId), ct)).Ok();
        db.FailWith = PostgresErrorCodes.UniqueViolation;

        var result = await svc.UpdateAsync(fee.Id, Fee(memberId, 2026), ct);

        Assert.Contains(DuplicateError, result.Errors);
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheFee()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        var svc = new MembershipFeeService(db);
        var fee = (await svc.CreateAsync(Fee(Guid.NewGuid()), ct)).Ok();

        Assert.True(await svc.DeleteAsync(fee.Id, ct));
        Assert.False(await svc.DeleteAsync(fee.Id, ct));
    }

    // Age is calendar-year based: born 2007 is 18 throughout 2025.
    [Theory]
    [InlineData(">=", 2007, 1)]
    [InlineData(">=", 2008, 0)]
    [InlineData(">", 2006, 1)]
    [InlineData(">", 2007, 0)]
    [InlineData(null, 2007, 1)]
    public async Task BulkCreateAsync_AppliesTheAgeFilter(string? ageOp, int birthYear, int expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.Create();
        await AddMemberAsync(db, birthYear, ct);

        var result = await new MembershipFeeService(db).BulkCreateAsync(
            new BulkFeeRequest { Year = Year, Amount = 500, DueDate = DueDate, MinAge = 18, AgeOp = ageOp }, ct);

        Assert.Equal(expected, result.Ok());
        Assert.Equal(expected, await db.MembershipFees.CountAsync(ct));
    }

    [Fact]
    public async Task BulkCreateAsync_TurnsARacingDuplicateIntoAValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = TestDb.CreateFailing();
        await AddMemberAsync(db, 1990, ct);
        db.FailWith = PostgresErrorCodes.UniqueViolation;

        var result = await new MembershipFeeService(db).BulkCreateAsync(new BulkFeeRequest { Year = Year, Amount = 500, DueDate = DueDate }, ct);

        Assert.NotEmpty(result.Errors);
        Assert.Contains("One or more selected members already have a membership fee for this year.", result.Errors);
    }
}
