using Archery.Data;
using aspire.ApiService.Infrastructure;
using Archery.Data.Models;
using BulkFeeRequest = Archery.Client.BulkFeeRequest;
using Microsoft.EntityFrameworkCore;

namespace aspire.ApiService.Services;

public class MembershipFeeService(ArcheryDbContext db) : IMembershipFeeService
{
    const string DuplicateFeeError = "A membership fee already exists for this member and year.";
    const string BulkDuplicateFeeError = "One or more selected members already have a membership fee for this year.";
    const string NotFoundError = "Membership fee not found.";

    public async Task<IReadOnlyList<MembershipFee>> GetAllAsync(Guid? memberId = null, CancellationToken ct = default)
    {
        var query = db.MembershipFees.AsNoTracking();
        if (memberId.HasValue) query = query.Where(f => f.MemberId == memberId.Value);
        return await query.ToListAsync(ct);
    }

    public async Task<MembershipFee?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await db.MembershipFees.FindAsync([id], ct);

    public async Task<IReadOnlyList<MembershipFee>> GetByMemberAsync(Guid memberId, CancellationToken ct = default)
        => await db.MembershipFees.AsNoTracking()
            .Where(f => f.MemberId == memberId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<MemberFeeOverviewItem>> GetOverviewAsync(int year, CancellationToken ct = default)
    {
        return await (
            from member in db.Members.AsNoTracking()
            where member.IsActive
            join fee in db.MembershipFees.AsNoTracking().Where(f => f.Year == year)
                on member.Id equals fee.MemberId into feeGroup
            from fee in feeGroup.DefaultIfEmpty()
            orderby member.LastName, member.FirstName
            select new MemberFeeOverviewItem(
                member.Id,
                member.FirstName,
                member.LastName,
                member.Email,
                fee != null ? fee.Id : null,
                fee != null ? fee.Status : null,
                fee != null ? fee.Amount : null,
                fee != null ? fee.DueDate : null,
                fee != null ? fee.PaidDate : null,
                member.DateOfBirth))
            .ToListAsync(ct);
    }

    public async Task<Result<MembershipFee>> CreateAsync(MembershipFee fee, CancellationToken ct = default)
    {
        if (await db.MembershipFees.AnyAsync(f => f.MemberId == fee.MemberId && f.Year == fee.Year, ct))
            return new Invalid(DuplicateFeeError);

        fee.Id = Guid.NewGuid();
        db.MembershipFees.Add(fee);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            return new Invalid(DuplicateFeeError);
        }

        return new Success<MembershipFee>(fee);
    }

    public async Task<Result<int>> BulkCreateAsync(BulkFeeRequest request, CancellationToken ct = default)
    {
        var year = request.Year;
        // NOT EXISTS in SQL, rather than loading every fee id for the year into memory first.
        var withoutFee = db.Members.Where(m => m.IsActive
            && !db.MembershipFees.Any(f => f.MemberId == m.Id && f.Year == year));
        var memberIds = await OfAge(withoutFee, request).Select(m => m.Id).ToListAsync(ct);

        db.MembershipFees.AddRange(memberIds.Select(memberId => NewFee(memberId, request)));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            return new Invalid(BulkDuplicateFeeError);
        }

        return new Success<int>(memberIds.Count);
    }

    /// <summary>
    /// Keeps the members of age: the club uses calendar-year age (fee year minus birth year). <c>AgeOp</c> ">" means
    /// older than <c>MinAge</c>, anything else at least <c>MinAge</c>; no <c>MinAge</c> keeps everyone.
    /// </summary>
    static IQueryable<Member> OfAge(IQueryable<Member> members, BulkFeeRequest request)
    {
        if (request.MinAge is not { } minAge)
            return members;

        var cutoff = request.Year - minAge;
        return request.AgeOp == ">"
            ? members.Where(m => m.DateOfBirth.Year < cutoff)
            : members.Where(m => m.DateOfBirth.Year <= cutoff);
    }

    static MembershipFee NewFee(Guid memberId, BulkFeeRequest request) => new()
    {
        Id = Guid.NewGuid(),
        MemberId = memberId,
        Year = request.Year,
        Amount = request.Amount,
        DueDate = request.DueDate,
        Status = FeeStatus.Unpaid
    };

    public async Task<Result<MembershipFee>> UpdateAsync(Guid id, MembershipFee input, CancellationToken ct = default)
    {
        var fee = await db.MembershipFees.FindAsync([id], ct);
        if (fee is null) return new NotFound(NotFoundError);
        if (await db.MembershipFees.AnyAsync(f => f.MemberId == fee.MemberId && f.Year == input.Year && f.Id != id, ct))
            return new Invalid(DuplicateFeeError);

        fee.Year = input.Year;
        fee.Amount = input.Amount;
        fee.DueDate = input.DueDate;
        fee.PaidDate = input.PaidDate;
        fee.Status = input.Status;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            return new Invalid(DuplicateFeeError);
        }

        return new Success<MembershipFee>(fee);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var fee = await db.MembershipFees.FindAsync([id], ct);
        if (fee is null) return false;
        db.MembershipFees.Remove(fee);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
