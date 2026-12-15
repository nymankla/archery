using Archery.Data.Models;
using aspire.ApiService.Infrastructure;
using BulkFeeRequest = Archery.Client.BulkFeeRequest;

namespace aspire.ApiService.Services;

public record MemberFeeOverviewItem(
    Guid MemberId, string FirstName, string LastName, string? Email,
    Guid? FeeId, FeeStatus? Status, decimal? Amount, DateOnly? DueDate, DateOnly? PaidDate,
    DateOnly DateOfBirth);

public interface IMembershipFeeService
{
    Task<IReadOnlyList<MembershipFee>> GetAllAsync(Guid? memberId = null, CancellationToken ct = default);
    Task<MembershipFee?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<MembershipFee>> GetByMemberAsync(Guid memberId, CancellationToken ct = default);
    Task<IReadOnlyList<MemberFeeOverviewItem>> GetOverviewAsync(int year, CancellationToken ct = default);
    Task<Result<MembershipFee>> CreateAsync(MembershipFee fee, CancellationToken ct = default);
    Task<Result<int>> BulkCreateAsync(BulkFeeRequest request, CancellationToken ct = default);
    Task<Result<MembershipFee>> UpdateAsync(Guid id, MembershipFee input, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);
}
