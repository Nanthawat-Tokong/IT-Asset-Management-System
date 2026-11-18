using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.MasterData.Categories;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Loans;

public sealed class LoansService(AppDbContext db, StaffGuard guard, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public static readonly Expression<Func<LoanRequest, LoanRequestDto>> ToDto = l => new LoanRequestDto(
        l.Id,
        l.Requester.FullName,
        l.CategoryId,
        l.Category.Name,
        l.Asset != null ? l.Asset.AssetCode : null,
        l.Purpose,
        l.StartDate,
        l.DueDate,
        l.Status,
        l.DecisionNote,
        l.DecidedAt,
        l.ReturnedAt,
        l.CreatedAt);

    public async Task<LoanRequestDto> CreateAsync(CreateLoanRequest request, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        if (request.StartDate < BangkokTime.Today(timeProvider))
        {
            throw new ValidationFailedException("startDate", "วันที่ยืมต้องไม่ก่อนวันนี้");
        }

        if (!await db.AssetCategories.AnyAsync(c => c.Id == request.CategoryId && c.IsActive && c.Kind == CategoryKind.Hardware, ct))
        {
            throw new ValidationFailedException("categoryId", Messages.TargetNotFound);
        }

        var loan = new LoanRequest
        {
            RequesterId = user.Id,
            CategoryId = request.CategoryId,
            Purpose = request.Purpose.Trim(),
            StartDate = request.StartDate,
            DueDate = request.DueDate,
            Status = LoanStatus.Pending,
        };
        db.LoanRequests.Add(loan);
        await db.SaveChangesAsync(ct);
        return await GetAsync(loan.Id, ct);
    }

    /// <summary>Only the owner can cancel, and only while pending. Anyone else gets the same 404 as for a missing request.</summary>
    public async Task<LoanRequestDto> CancelAsync(Guid id, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        var loan = await db.LoanRequests.SingleOrDefaultAsync(l => l.Id == id && l.RequesterId == user.Id, ct)
            ?? throw new NotFoundException();
        if (loan.Status != LoanStatus.Pending)
        {
            throw new DomainException(Messages.InvalidRequestState);
        }

        loan.Status = LoanStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PagedResult<LoanRequestDto>> ListMineAsync(PageQuery page, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        return await db.LoanRequests.AsNoTracking()
            .Where(l => l.RequesterId == user.Id)
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Select(ToDto)
            .ToPagedResultAsync(page, ct);
    }

    public async Task<LoanRequestDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.LoanRequests.AsNoTracking().Where(l => l.Id == id).Select(ToDto).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException();
}
