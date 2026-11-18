using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Notifications;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Loans;

public sealed class LoansService(
    AppDbContext db, StaffGuard guard, ICurrentUser currentUser, TimeProvider timeProvider, NotificationService notifications)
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
        await notifications.StageForStaffAsync(
            NotificationType.LoanRequested, null, $"{user.FullName} ขอยืมทรัพย์สิน", "/loans", user.Id, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(loan.Id, ct);
    }

    /// <summary>Only the owner can cancel, and only while pending. Anyone else gets the same 404 as for a missing request.</summary>
    public async Task<LoanRequestDto> CancelAsync(Guid id, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        // Same row lock as approve and reject, so a cancel cannot overwrite a decision made a moment earlier.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var loan = await db.LoanRequests
            .FromSql($"SELECT * FROM loan_requests WHERE id = {id} AND requester_id = {user.Id} FOR UPDATE")
            .AsTracking()
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException();
        if (loan.Status != LoanStatus.Pending)
        {
            throw new DomainException(Messages.InvalidRequestState);
        }

        loan.Status = LoanStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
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

    public async Task<PagedResult<LoanRequestDto>> ListAsync(string? status, PageQuery page, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        var query = db.LoanRequests.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!UpperSnake.TryParse<LoanStatus>(status, out var parsed))
            {
                throw new ValidationFailedException("status", "สถานะไม่ถูกต้อง");
            }

            query = query.Where(l => l.Status == parsed);
        }

        return await query
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Select(ToDto)
            .ToPagedResultAsync(page, ct);
    }

    public async Task<LoanRequestDto> ApproveAsync(Guid id, ApproveLoanRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var loan = await LockPendingAsync(id, ct);

        var assetId = request.AssetId!.Value;
        var asset = await db.Assets.SingleOrDefaultAsync(a => a.Id == assetId, ct) ?? throw new NotFoundException();
        if (asset.Status == AssetStatus.Disposed)
        {
            throw new DomainException(Messages.AssetDisposedLocked);
        }

        if (asset.Status != AssetStatus.Spare || asset.HolderUserId is not null || asset.CategoryId != loan.CategoryId)
        {
            throw new DomainException(Messages.AssetNotAvailable);
        }

        if (!await db.Users.AnyAsync(u => u.Id == loan.RequesterId && u.IsActive, ct))
        {
            throw new DomainException(Messages.InvalidRequestState);
        }

        var now = timeProvider.GetUtcNow();
        db.AssetMovements.Add(new AssetMovement
        {
            AssetId = asset.Id,
            Type = MovementType.LoanOut,
            FromHolderId = null,
            ToHolderId = loan.RequesterId,
            FromLocationId = asset.LocationId,
            ToLocationId = asset.LocationId,
            FromDepartmentId = asset.DepartmentId,
            ToDepartmentId = asset.DepartmentId,
            LoanRequestId = loan.Id,
            PerformedBy = actor.Id,
            PerformedAt = now,
            Note = TextNormalize.TrimToNull(request.Note),
        });
        asset.HolderUserId = loan.RequesterId;
        asset.Status = AssetStatus.InUse;
        loan.AssetId = asset.Id;
        Decide(loan, LoanStatus.Approved, actor.Id, request.Note, now);
        notifications.StageForUser(
            loan.RequesterId, NotificationType.RequestDecided, asset.Id, $"คำขอยืมของคุณได้รับอนุมัติ ({asset.AssetCode})", "/me");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<LoanRequestDto> RejectAsync(Guid id, RejectLoanRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var loan = await LockPendingAsync(id, ct);
        Decide(loan, LoanStatus.Rejected, actor.Id, request.Note, timeProvider.GetUtcNow());
        notifications.StageForUser(loan.RequesterId, NotificationType.RequestDecided, null, "คำขอยืมของคุณไม่ได้รับอนุมัติ", "/me");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<LoanRequestDto> ReturnAsync(Guid id, ReturnLoanRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var loan = await db.LoanRequests
            .FromSql($"SELECT * FROM loan_requests WHERE id = {id} FOR UPDATE")
            .AsTracking()
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException();
        if (loan.Status != LoanStatus.Approved || loan.AssetId is not { } assetId)
        {
            throw new DomainException(Messages.InvalidRequestState);
        }

        var asset = await db.Assets.SingleAsync(a => a.Id == assetId, ct);
        // Changed outside the loan (moved, handed on, sent for repair): staff settle that first, nothing is overwritten.
        if (asset.Status != AssetStatus.InUse || asset.HolderUserId != loan.RequesterId)
        {
            throw new DomainException(Messages.InvalidAssetState);
        }

        var now = timeProvider.GetUtcNow();
        db.AssetMovements.Add(new AssetMovement
        {
            AssetId = asset.Id,
            Type = MovementType.LoanReturn,
            FromHolderId = asset.HolderUserId,
            ToHolderId = null,
            FromLocationId = asset.LocationId,
            ToLocationId = asset.LocationId,
            FromDepartmentId = asset.DepartmentId,
            ToDepartmentId = asset.DepartmentId,
            LoanRequestId = loan.Id,
            PerformedBy = actor.Id,
            PerformedAt = now,
            Note = TextNormalize.TrimToNull(request.Note),
        });
        asset.HolderUserId = null;
        asset.Status = AssetStatus.Spare;
        loan.Status = LoanStatus.Returned;
        loan.ReturnedAt = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    private static void Decide(LoanRequest loan, LoanStatus status, Guid decidedBy, string? note, DateTimeOffset now)
    {
        loan.Status = status;
        loan.DecidedBy = decidedBy;
        loan.DecidedAt = now;
        loan.DecisionNote = TextNormalize.TrimToNull(note);
    }

    /// <summary>Locks the request row so two decisions on it run one after the other, then requires it to be pending.</summary>
    private async Task<LoanRequest> LockPendingAsync(Guid id, CancellationToken ct)
    {
        var loan = await db.LoanRequests
            .FromSql($"SELECT * FROM loan_requests WHERE id = {id} FOR UPDATE")
            .AsTracking()
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException();
        return loan.Status == LoanStatus.Pending ? loan : throw new DomainException(Messages.InvalidRequestState);
    }

    public async Task<LoanRequestDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.LoanRequests.AsNoTracking().Where(l => l.Id == id).Select(ToDto).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException();
}
