using Archery.Data;
using Archery.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

public class DashboardService(ArcheryDbContext db) : IDashboardService
{
    public async Task<DashboardStats> GetDashboardAsync(CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var members = await MemberStatsAsync(today.Year, ct);
        var fees = await FeeStatsAsync(today.Year, members.TotalActive, ct);
        var competitions = await CompetitionStatsAsync(today, ct);
        var recent = await RecentCompetitionsAsync(today, ct);
        var topScorers = await TopScorersAsync(today.Year, ct);
        return new DashboardStats(members, fees, competitions, topScorers, recent);
    }

    private async Task<DashboardMemberStats> MemberStatsAsync(int year, CancellationToken ct)
    {
        var stats = await db.Members
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Active = g.Count(m => m.IsActive),
                Inactive = g.Count(m => !m.IsActive),
                NewThisYear = g.Count(m => m.IsActive && m.JoinDate.Year == year)
            })
            .SingleOrDefaultAsync(ct);

        return stats is null ? new(0, 0, 0) : new(stats.Active, stats.Inactive, stats.NewThisYear);
    }

    /// <summary>This year's fees; an active member without one counts as "no fee", and the rate is paid over active.</summary>
    private async Task<DashboardFeeStats> FeeStatsAsync(int year, int totalActive, CancellationToken ct)
    {
        var stats = await db.MembershipFees
            .AsNoTracking()
            .Where(f => f.Year == year)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Paid = g.Count(f => f.Status == FeeStatus.Paid),
                Unpaid = g.Count(f => f.Status == FeeStatus.Unpaid),
                Partial = g.Count(f => f.Status == FeeStatus.Partial),
                TotalCollected = g.Where(f => f.Status == FeeStatus.Paid).Sum(f => f.Amount),
                TotalOutstanding = g.Where(f => f.Status != FeeStatus.Paid).Sum(f => f.Amount)
            })
            .SingleOrDefaultAsync(ct);

        if (stats is null)
        {
            return new(0, 0, 0, totalActive, 0, 0, 0);
        }

        var collectionRatePct = totalActive > 0 ? (int)Math.Round(stats.Paid * 100.0 / totalActive) : 0;
        return new(stats.Paid, stats.Unpaid, stats.Partial, Math.Max(totalActive - stats.Total, 0),
            stats.TotalCollected, stats.TotalOutstanding, collectionRatePct);
    }

    private async Task<DashboardCompetitionStats> CompetitionStatsAsync(DateOnly today, CancellationToken ct)
    {
        var year = today.Year;
        var stats = await db.Competitions
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                ThisYear = g.Count(c => c.Date.Year == year),
                Upcoming = g.Count(c => c.Date > today)
            })
            .SingleOrDefaultAsync(ct);

        // Only the next one is shown, so fetch one row rather than every future competition.
        var next = await db.Competitions
            .AsNoTracking()
            .Where(c => c.Date > today)
            .OrderBy(c => c.Date)
            .Select(c => new { c.Name, c.Date, c.Location })
            .FirstOrDefaultAsync(ct);

        return new(stats?.ThisYear ?? 0, stats?.Upcoming ?? 0,
            next is null ? null : new DashboardNextCompetition(next.Name, next.Date, next.Location));
    }

    private async Task<List<DashboardRecentCompetition>> RecentCompetitionsAsync(DateOnly today, CancellationToken ct)
    {
        var recent = await db.Competitions
            .AsNoTracking()
            .Where(c => c.Date <= today)
            .OrderByDescending(c => c.Date)
            .Take(3)
            .Select(c => new { c.Id, c.Name, c.Date, c.Location, c.Type })
            .ToListAsync(ct);
        if (recent.Count == 0)
        {
            return [];
        }

        var counts = await ParticipantCountsAsync(recent.Select(c => c.Id).ToList(), ct);
        return recent.Select(c => new DashboardRecentCompetition(
            c.Name, c.Date, c.Location, c.Type, counts.GetValueOrDefault(c.Id, 0))).ToList();
    }

    private Task<Dictionary<Guid, int>> ParticipantCountsAsync(List<Guid> competitionIds, CancellationToken ct)
        => db.CompetitionParticipants
            .AsNoTracking()
            .Where(p => competitionIds.Contains(p.CompetitionId))
            .GroupBy(p => p.CompetitionId)
            .Select(g => new { CompId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CompId, x => x.Count, ct);

    private Task<List<DashboardTopScorer>> TopScorersAsync(int year, CancellationToken ct)
        => db.CompetitionResults
            .AsNoTracking()
            .Where(r => r.MemberId != null
                     && !r.IsDisqualified
                     && r.Competition.Date.Year == year)
            .OrderByDescending(r => r.TotalScore)
            .Take(5)
            .Select(r => new DashboardTopScorer(
                r.Member!.FirstName + " " + r.Member.LastName,
                r.BowClass,
                r.TotalScore,
                r.Competition.Name))
            .ToListAsync(ct);
}
