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
    AppDbContext db, StaffGuard guard, TimeProvider timeProvider, NotificationService notifications)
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
        l.CreatedAt,
        l.HandoverTo != null ? l.HandoverTo.FullName : null);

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
        ClearHandover(loan);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<IReadOnlyList<HandoverCandidateDto>> HandoverCandidatesAsync(string? q, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        var query = db.Users.AsNoTracking().Where(u => u.IsActive && u.Id != user.Id);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = LikePattern.Contains(q.Trim());
            query = query.Where(u => EF.Functions.ILike(u.FullName, pattern));
        }

        return await query
            .OrderBy(u => u.FullName)
            .Take(20)
            .Select(u => new HandoverCandidateDto(u.Id, u.FullName, u.Department != null ? u.Department.Name : null))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<LoanHandoverOfferDto>> IncomingHandoversAsync(CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        return await db.LoanRequests.AsNoTracking()
            .Where(l => l.HandoverToId == user.Id && l.Status == LoanStatus.Approved && l.Asset != null)
            .OrderBy(l => l.HandoverOfferedAt)
            .Select(l => new LoanHandoverOfferDto(
                l.Id, l.Requester.FullName, l.Asset!.AssetCode, l.Category.Name, l.DueDate, l.HandoverNote, l.HandoverOfferedAt!.Value))
            .ToListAsync(ct);
    }

    /// <summary>The borrower offers the borrowed asset to another active user, who must accept it.</summary>
    public async Task<LoanRequestDto> OfferHandoverAsync(Guid id, StartHandoverRequest request, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        if (request.ToUserId == user.Id)
        {
            throw new ValidationFailedException("toUserId", "ส่งต่อให้ตัวเองไม่ได้");
        }

        if (!await db.Users.AnyAsync(u => u.Id == request.ToUserId && u.IsActive, ct))
        {
            throw new ValidationFailedException("toUserId", Messages.TargetNotFound);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var loan = await LockAsync(id, ct);
        if (loan.RequesterId != user.Id)
        {
            throw new NotFoundException();
        }

        if (loan.Status != LoanStatus.Approved || loan.AssetId is not { } assetId)
        {
            throw new DomainException(Messages.InvalidRequestState);
        }

        if (loan.HandoverToId is not null)
        {
            throw new DomainException("มีการส่งต่อที่รอผู้รับตอบอยู่แล้ว ยกเลิกก่อนจึงจะส่งต่อใหม่ได้");
        }

        var assetCode = await db.Assets.Where(a => a.Id == assetId).Select(a => a.AssetCode).SingleAsync(ct);
        loan.HandoverToId = request.ToUserId;
        loan.HandoverNote = TextNormalize.TrimToNull(request.Note);
        loan.HandoverOfferedAt = timeProvider.GetUtcNow();
        notifications.StageForUser(
            request.ToUserId, NotificationType.LoanHandover, assetId,
            $"{user.FullName} ขอส่งต่อ {assetCode} ที่ยืมอยู่ให้คุณ กดรับหรือไม่รับได้ที่หน้าของฉัน", "/me");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>The borrower withdraws an offer nobody has answered yet.</summary>
    public async Task<LoanRequestDto> CancelHandoverAsync(Guid id, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var loan = await LockAsync(id, ct);
        if (loan.RequesterId != user.Id)
        {
            throw new NotFoundException();
        }

        if (loan.HandoverToId is null)
        {
            throw new DomainException(Messages.InvalidRequestState);
        }

        ClearHandover(loan);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>The person offered the asset turns it down: the loan stays with the borrower.</summary>
    public async Task<LoanRequestDto> DeclineHandoverAsync(Guid id, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var loan = await LockOfferedToAsync(id, user.Id, ct);
        ClearHandover(loan);
        notifications.StageForUser(
            loan.RequesterId, NotificationType.LoanHandover, loan.AssetId, $"{user.FullName} ไม่รับการส่งต่อทรัพย์สินที่คุณยืมอยู่", "/me");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// The person offered the asset takes it: the old loan closes as handed over, a new approved loan with the same
    /// due date starts for them, and the asset's holder and history follow.
    /// </summary>
    public async Task<LoanRequestDto> AcceptHandoverAsync(Guid id, CancellationToken ct)
    {
        var user = await guard.RequireActiveUserAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var loan = await LockOfferedToAsync(id, user.Id, ct);
        var asset = await db.Assets.SingleAsync(a => a.Id == loan.AssetId, ct);
        // Changed outside the loan (moved, sent for repair): staff settle that first.
        if (asset.Status != AssetStatus.InUse || asset.HolderUserId != loan.RequesterId)
        {
            throw new DomainException(Messages.InvalidAssetState);
        }

        var now = timeProvider.GetUtcNow();
        var today = BangkokTime.Today(timeProvider);
        var fromName = await db.Users.Where(u => u.Id == loan.RequesterId).Select(u => u.FullName).SingleAsync(ct);
        var next = new LoanRequest
        {
            RequesterId = user.Id,
            CategoryId = loan.CategoryId,
            AssetId = asset.Id,
            Purpose = loan.Purpose,
            StartDate = today < loan.StartDate ? loan.StartDate : today > loan.DueDate ? loan.DueDate : today,
            DueDate = loan.DueDate,
            Status = LoanStatus.Approved,
            DecidedAt = now,
            DecisionNote = TextNormalize.TrimToNull($"รับช่วงต่อจาก {fromName}"),
            HandedOverFromId = loan.Id,
        };
        db.LoanRequests.Add(next);
        db.AssetMovements.Add(new AssetMovement
        {
            AssetId = asset.Id,
            Type = MovementType.LoanHandover,
            FromHolderId = loan.RequesterId,
            ToHolderId = user.Id,
            FromLocationId = asset.LocationId,
            ToLocationId = asset.LocationId,
            FromDepartmentId = asset.DepartmentId,
            ToDepartmentId = asset.DepartmentId,
            LoanRequestId = next.Id,
            PerformedBy = user.Id,
            PerformedAt = now,
            Note = loan.HandoverNote,
        });
        asset.HolderUserId = user.Id;
        loan.Status = LoanStatus.HandedOver;
        loan.ReturnedAt = now;
        loan.HandoverToId = null;
        loan.HandoverOfferedAt = null;

        var message = $"{fromName} ส่งต่อ {asset.AssetCode} ให้ {user.FullName} แล้ว";
        notifications.StageForUser(loan.RequesterId, NotificationType.LoanHandover, asset.Id, $"{user.FullName} รับ {asset.AssetCode} ต่อจากคุณแล้ว", "/me");
        await notifications.StageForStaffAsync(NotificationType.LoanHandover, asset.Id, message, "/loans", user.Id, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(next.Id, ct);
    }

    private static void ClearHandover(LoanRequest loan)
    {
        loan.HandoverToId = null;
        loan.HandoverNote = null;
        loan.HandoverOfferedAt = null;
    }

    private async Task<LoanRequest> LockAsync(Guid id, CancellationToken ct) =>
        await db.LoanRequests
            .FromSql($"SELECT * FROM loan_requests WHERE id = {id} FOR UPDATE")
            .AsTracking()
            .SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException();

    /// <summary>An offer the caller can answer. Not offered to them at all: 404; withdrawn or closed meanwhile: 409.</summary>
    private async Task<LoanRequest> LockOfferedToAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var loan = await LockAsync(id, ct);
        if (loan.HandoverToId == userId && loan.Status == LoanStatus.Approved && loan.AssetId is not null)
        {
            return loan;
        }

        // Someone who was offered it once may still have the link: tell them it is no longer open.
        var wasOffered = await db.Notifications.AnyAsync(
            n => n.UserId == userId && n.Type == NotificationType.LoanHandover && n.AssetId == loan.AssetId, ct);
        throw wasOffered ? new DomainException(Messages.InvalidRequestState) : new NotFoundException();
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
