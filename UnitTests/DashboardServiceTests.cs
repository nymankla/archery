using Archery.Data;
using Archery.Data.Models;
using aspire.ApiService.Services;
using Microsoft.EntityFrameworkCore;

namespace UnitTests;

public class DashboardServiceTests
{
    private static ArcheryDbContext CreateDb() => new(
        new DbContextOptionsBuilder<ArcheryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Member ActiveMember(string first, string last, DateOnly? joinDate = null) => new()
    {
        Id = Guid.NewGuid(),
        FirstName = first,
        LastName = last,
        IsActive = true,
        DateOfBirth = new DateOnly(1990, 1, 1),
        JoinDate = joinDate ?? new DateOnly(2020, 1, 1)
    };

    private static MembershipFee MakeFee(Guid memberId, int year, FeeStatus status, decimal amount) => new()
    {
        Id = Guid.NewGuid(),
        MemberId = memberId,
        Year = year,
        Amount = amount,
        Status = status,
        DueDate = new DateOnly(year, 3, 31)
    };

    private static Competition MakeCompetition(string name, DateOnly date) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Date = date,
        Location = "Range",
        RoundType = "WA 18m",
        Type = CompetitionType.Indoor
    };

    // ── Member stats ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Dashboard_MemberStats_CountsActiveAndInactive()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var year = DateTime.Today.Year;

        db.Members.AddRange(
            ActiveMember("A", "B", new DateOnly(year, 1, 1)),
            ActiveMember("C", "D", new DateOnly(year - 1, 6, 1)),
            new Member
            {
                Id = Guid.NewGuid(),
                FirstName = "E",
                LastName = "F",
                IsActive = false,
                DateOfBirth = new DateOnly(1980, 1, 1),
                JoinDate = new DateOnly(2018, 1, 1)
            });
        await db.SaveChangesAsync(ct);

        var svc = new DashboardService(db);
        var stats = await svc.GetDashboardAsync(ct);

        Assert.Equal(2, stats.Members.TotalActive);
        Assert.Equal(1, stats.Members.TotalInactive);
        Assert.Equal(1, stats.Members.NewThisYear);
    }

    // ── Fee stats ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Dashboard_FeeStats_CountsByStatus()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var year = DateTime.Today.Year;

        var m1 = ActiveMember("A", "B");
        var m2 = ActiveMember("C", "D");
        var m3 = ActiveMember("E", "F");
        var m4 = ActiveMember("G", "H"); // no fee
        db.Members.AddRange(m1, m2, m3, m4);
        db.MembershipFees.AddRange(
            MakeFee(m1.Id, year, FeeStatus.Paid, 500),
            MakeFee(m2.Id, year, FeeStatus.Unpaid, 500),
            MakeFee(m3.Id, year, FeeStatus.Partial, 250));
        await db.SaveChangesAsync(ct);

        var svc = new DashboardService(db);
        var stats = await svc.GetDashboardAsync(ct);

        Assert.Equal(1, stats.Fees.Paid);
        Assert.Equal(1, stats.Fees.Unpaid);
        Assert.Equal(1, stats.Fees.Partial);
        Assert.Equal(1, stats.Fees.NoFee);
    }

    [Fact]
    public async Task Dashboard_FeeStats_SumsCollectedAndOutstanding()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var year = DateTime.Today.Year;

        var m1 = ActiveMember("A", "B");
        var m2 = ActiveMember("C", "D");
        var m3 = ActiveMember("E", "F");
        db.Members.AddRange(m1, m2, m3);
        db.MembershipFees.AddRange(
            MakeFee(m1.Id, year, FeeStatus.Paid, 500),
            MakeFee(m2.Id, year, FeeStatus.Paid, 500),
            MakeFee(m3.Id, year, FeeStatus.Unpaid, 500));
        await db.SaveChangesAsync(ct);

        var svc = new DashboardService(db);
        var stats = await svc.GetDashboardAsync(ct);

        Assert.Equal(1000m, stats.Fees.TotalCollected);
        Assert.Equal(500m, stats.Fees.TotalOutstanding);
    }

    [Fact]
    public async Task Dashboard_FeeStats_CollectionRateIsPercentOfActiveMembers()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var year = DateTime.Today.Year;

        var members = Enumerable.Range(1, 4).Select(i => ActiveMember($"M{i}", "X")).ToList();
        db.Members.AddRange(members);
        db.MembershipFees.AddRange(
            MakeFee(members[0].Id, year, FeeStatus.Paid, 500),
            MakeFee(members[1].Id, year, FeeStatus.Paid, 500),
            MakeFee(members[2].Id, year, FeeStatus.Paid, 500),
            MakeFee(members[3].Id, year, FeeStatus.Unpaid, 500));
        await db.SaveChangesAsync(ct);

        var svc = new DashboardService(db);
        var stats = await svc.GetDashboardAsync(ct);

        Assert.Equal(75, stats.Fees.CollectionRatePct);
    }

    // ── Competition stats ─────────────────────────────────────────────────────

    [Fact]
    public async Task Dashboard_CompetitionStats_SplitsPastAndUpcoming()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var year = today.Year;

        // Near New Year some of these fall in the neighbouring year, so count the ones that don't.
        DateOnly[] aroundToday = [today.AddDays(-10), today.AddDays(-3), today.AddDays(7), today.AddDays(30)];
        var expectedThisYear = aroundToday.Count(d => d.Year == year);

        db.Competitions.AddRange(aroundToday.Select(d => MakeCompetition($"On {d}", d)));
        db.Competitions.Add(MakeCompetition("Last Year", new DateOnly(year - 1, 6, 1)));
        await db.SaveChangesAsync(ct);

        var svc = new DashboardService(db);
        var stats = await svc.GetDashboardAsync(ct);

        Assert.Equal(expectedThisYear, stats.Competitions.TotalThisYear);
        Assert.Equal(2, stats.Competitions.UpcomingCount);
    }

    // ── Top scorers ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Dashboard_TopScorers_OrderedByScoreDescending()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var year = DateTime.Today.Year;

        var m1 = ActiveMember("High", "Scorer");
        var m2 = ActiveMember("Mid", "Scorer");
        var m3 = ActiveMember("Low", "Scorer");
        db.Members.AddRange(m1, m2, m3);

        var comp = MakeCompetition("Test Cup", new DateOnly(year, 5, 1));
        db.Competitions.Add(comp);

        db.CompetitionResults.AddRange(
            new CompetitionResult
            {
                Id = Guid.NewGuid(),
                CompetitionId = comp.Id,
                MemberId = m1.Id,
                TotalScore = 900,
                BowClass = BowClass.Recurve,
                AgeClass = AgeClass.Senior,
                Gender = Gender.Male
            },
            new CompetitionResult
            {
                Id = Guid.NewGuid(),
                CompetitionId = comp.Id,
                MemberId = m2.Id,
                TotalScore = 820,
                BowClass = BowClass.Compound,
                AgeClass = AgeClass.Senior,
                Gender = Gender.Female
            },
            new CompetitionResult
            {
                Id = Guid.NewGuid(),
                CompetitionId = comp.Id,
                MemberId = m3.Id,
                TotalScore = 750,
                BowClass = BowClass.Barebow,
                AgeClass = AgeClass.Junior,
                Gender = Gender.Male
            });
        await db.SaveChangesAsync(ct);

        var svc = new DashboardService(db);
        var stats = await svc.GetDashboardAsync(ct);

        Assert.Equal(3, stats.TopScorers.Count);
        Assert.Equal(900, stats.TopScorers[0].Score);
        Assert.Equal(820, stats.TopScorers[1].Score);
        Assert.Equal(750, stats.TopScorers[2].Score);
    }

    // ── Empty club, next and recent competitions ──────────────────────────────

    [Fact]
    public async Task EmptyClub_IsAllZeros()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();

        var stats = await new DashboardService(db).GetDashboardAsync(ct);

        Assert.Equal(new DashboardMemberStats(0, 0, 0), stats.Members);
        Assert.Equal(new DashboardFeeStats(0, 0, 0, 0, 0, 0, 0), stats.Fees);
        Assert.Equal(new DashboardCompetitionStats(0, 0, null), stats.Competitions);
        Assert.Empty(stats.TopScorers);
        Assert.Empty(stats.RecentCompetitions);
    }

    [Fact]
    public async Task ActiveMembersWithoutFees_AllCountAsNoFee()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        db.Members.AddRange(ActiveMember("Anna", "A"), ActiveMember("Bo", "B"));
        await db.SaveChangesAsync(ct);

        var stats = await new DashboardService(db).GetDashboardAsync(ct);

        Assert.Equal(new DashboardFeeStats(0, 0, 0, 2, 0, 0, 0), stats.Fees);
    }

    [Fact]
    public async Task NextCompetition_IsTheSoonestUpcomingOne()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var today = DateOnly.FromDateTime(DateTime.Today);
        db.Competitions.AddRange(
            MakeCompetition("Later", today.AddDays(20)),
            MakeCompetition("Soon", today.AddDays(5)),
            MakeCompetition("Today", today));
        await db.SaveChangesAsync(ct);

        var stats = await new DashboardService(db).GetDashboardAsync(ct);

        Assert.Equal(new DashboardNextCompetition("Soon", today.AddDays(5), "Range"), stats.Competitions.NextCompetition);
    }

    [Fact]
    public async Task RecentCompetitions_AreTheNewestThreeWithTheirParticipantCounts()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var member = ActiveMember("Anna", "A");
        db.Members.Add(member);
        var comps = Enumerable.Range(1, 4).Select(weeks => MakeCompetition($"{weeks} weeks ago", today.AddDays(-7 * weeks))).ToList();
        db.Competitions.AddRange(comps);
        db.Competitions.Add(MakeCompetition("Upcoming", today.AddDays(3)));
        db.CompetitionParticipants.Add(new CompetitionParticipant
        {
            Id = Guid.NewGuid(),
            CompetitionId = comps[1].Id,
            MemberId = member.Id,
            BowClass = BowClass.Recurve,
            AgeClass = AgeClass.Senior,
            Gender = Gender.Female
        });
        await db.SaveChangesAsync(ct);

        var stats = await new DashboardService(db).GetDashboardAsync(ct);

        Assert.Equal(
            [("1 weeks ago", 0), ("2 weeks ago", 1), ("3 weeks ago", 0)],
            stats.RecentCompetitions.Select(c => (c.Name, c.ParticipantCount)));
    }
}
