using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Infrastructure.Security;
using ItAsset.Api.Modules.Assets.Qr;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Maintenance;

public sealed class MaintenanceService(
    AppDbContext db,
    StaffGuard guard,
    TimeProvider timeProvider,
    NotificationService notifications,
    ILicenseKeyProtector licenseKeys)
{
    /// <summary>Free text is stored, audited, notified and printed, so a license key must never stay in it.</summary>
    private string? Clean(string? text, Asset asset)
    {
        var known = asset.LicenseKeyEncrypted is { } encrypted ? licenseKeys.Unprotect(asset.Id, encrypted) : asset.LicenseKey;
        return LicenseKeyText.Redact(text, known);
    }

    private static readonly MaintenanceStatus[] Active =
        [MaintenanceStatus.Open, MaintenanceStatus.InProgress, MaintenanceStatus.SentToVendor];

    public Expression<Func<MaintenanceRecord, MaintenanceDto>> ToDto => m => new MaintenanceDto(
        m.Id,
        m.AssetId,
        m.Asset.AssetCode,
        m.Asset.Brand + " " + m.Asset.Model,
        m.Kind,
        m.Symptom,
        m.Status,
        db.Users.Where(u => u.Id == m.ReportedBy).Select(u => u.FullName).FirstOrDefault() ?? "",
        m.AssignedTo,
        db.Users.Where(u => u.Id == m.AssignedTo).Select(u => u.FullName).FirstOrDefault(),
        m.VendorTicketNo,
        m.Cost,
        m.Resolution,
        m.ReportedAt,
        m.ResolvedAt,
        m.Asset.WarrantyEnd,
        m.Asset.Vendor != null ? m.Asset.Vendor.ServiceDeskPhone : null,
        m.Asset.Contract != null ? m.Asset.Contract.ContractNo : null);

    /// <summary>
    /// A user reports only what they hold, staff anything. A user gets the same 404 for an asset that is not
    /// theirs and one that does not exist.
    /// </summary>
    public async Task<object> ReportAsync(ReportRepairRequest request, CancellationToken ct)
    {
        var caller = await guard.RequireActiveUserAsync(ct);
        var isStaff = caller.Role is UserRole.Admin or UserRole.Staff;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // The asset row is locked, so two reports for it run one after the other and the duplicate check holds.
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM assets WHERE id = {request.AssetId} FOR NO KEY UPDATE", ct);
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AssetId, ct);
        if (asset is null || (!isStaff && (asset.HolderUserId != caller.Id || asset.Status == AssetStatus.Disposed)))
        {
            throw new NotFoundException();
        }

        if (asset.Status == AssetStatus.Disposed)
        {
            throw new DomainException(Messages.AssetDisposedLocked);
        }

        if (await db.MaintenanceRecords.AnyAsync(
                m => m.AssetId == asset.Id && m.Kind == MaintenanceKind.Repair && Active.Contains(m.Status), ct))
        {
            throw new DomainException(Messages.Duplicate);
        }

        var record = new MaintenanceRecord
        {
            AssetId = asset.Id,
            Kind = MaintenanceKind.Repair,
            Symptom = Clean(request.Symptom.Trim(), asset)!,
            Status = MaintenanceStatus.Open,
            ReportedBy = caller.Id,
            ReportedAt = timeProvider.GetUtcNow(),
        };
        db.MaintenanceRecords.Add(record);
        await notifications.StageForStaffAsync(
            NotificationType.RepairReported, asset.Id, $"แจ้งซ่อม {asset.AssetCode}: {record.Symptom}", "/maintenance", caller.Id, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (isStaff)
        {
            return await GetAsync(record.Id, ct);
        }

        // A general user gets the same limited view as their own list: no cost, ticket or contract.
        return new MyMaintenanceDto(record.Id, asset.AssetCode, asset.Brand + " " + asset.Model, record.Symptom, record.Status,
            record.Resolution, record.ReportedAt, record.ResolvedAt);
    }

    /// <summary>A job already done: recorded as resolved, and the asset's next due date is moved on.</summary>
    public async Task<MaintenanceDto> RecordPreventiveAsync(RecordPreventiveRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireAsync(ct);
        if (request.PerformedOn > BangkokTime.Today(timeProvider))
        {
            throw new ValidationFailedException("performedOn", "วันที่ดำเนินการต้องไม่อยู่ในอนาคต");
        }

        var asset = await db.Assets.SingleOrDefaultAsync(a => a.Id == request.AssetId, ct) ?? throw new NotFoundException();
        if (asset.Status == AssetStatus.Disposed)
        {
            throw new DomainException(Messages.AssetDisposedLocked);
        }

        // The record carries the day the job was done, not the day it was typed in. A past day is stored at noon
        // Bangkok time, so it shows as that day wherever it is read.
        var now = timeProvider.GetUtcNow();
        var performedAt = request.PerformedOn == BangkokTime.Today(timeProvider)
            ? now
            : new DateTimeOffset(request.PerformedOn.ToDateTime(new TimeOnly(12, 0)), BangkokTime.Offset).ToUniversalTime();

        // Only the most recent job sets the schedule: an older one entered late must not move it backwards.
        var latestDone = await db.MaintenanceRecords.AsNoTracking()
            .Where(r => r.AssetId == asset.Id && r.Kind == MaintenanceKind.Preventive && r.Status == MaintenanceStatus.Resolved)
            .MaxAsync(r => r.ResolvedAt, ct);
        var intervalMonths = await db.AssetCategories.AsNoTracking()
            .Where(c => c.Id == asset.CategoryId)
            .Select(c => c.MaintenanceIntervalMonths)
            .SingleAsync(ct);
        if (intervalMonths is > 0 && (latestDone is null || performedAt >= latestDone))
        {
            asset.NextMaintenanceDate = request.PerformedOn.AddMonths(intervalMonths.Value);
        }

        var record = new MaintenanceRecord
        {
            AssetId = asset.Id,
            Kind = MaintenanceKind.Preventive,
            Symptom = Clean(TextNormalize.TrimToNull(request.Note), asset) ?? "บำรุงรักษาเชิงป้องกัน",
            Status = MaintenanceStatus.Resolved,
            ReportedBy = actor.Id,
            AssignedTo = actor.Id,
            Cost = request.Cost,
            ReportedAt = performedAt,
            ResolvedAt = performedAt,
        };
        db.MaintenanceRecords.Add(record);
        await db.SaveChangesAsync(ct);
        return await GetAsync(record.Id, ct);
    }

    public Task<MaintenanceDto> StartAsync(Guid id, CancellationToken ct) =>
        ChangeAsync(id, ct, (record, asset, actor) =>
        {
            Require(record, MaintenanceStatus.Open);
            if (asset.Status is not (AssetStatus.Spare or AssetStatus.InUse))
            {
                throw new DomainException(Messages.InvalidAssetState);
            }

            record.Status = MaintenanceStatus.InProgress;
            // Staff who start a job nobody was given take it. Admins hand jobs out but do not repair.
            if (record.AssignedTo is null && actor.Role == UserRole.Staff)
            {
                record.AssignedTo = actor.Id;
            }

            asset.StatusBeforeRepair = asset.Status;
            asset.Status = AssetStatus.Repair;
        });

    public Task<MaintenanceDto> SendToVendorAsync(Guid id, SendToVendorRequest request, CancellationToken ct) =>
        ChangeAsync(id, ct, (record, asset, _) =>
        {
            Require(record, MaintenanceStatus.InProgress);
            var today = BangkokTime.Today(timeProvider);
            if (asset.WarrantyEnd is not { } end || end < today || (asset.WarrantyStart is { } start && start > today))
            {
                throw new DomainException(Messages.NotInWarranty);
            }

            record.Status = MaintenanceStatus.SentToVendor;
            record.VendorTicketNo = request.VendorTicketNo!.Trim();
        });

    public Task<MaintenanceDto> ResolveAsync(Guid id, ResolveRepairRequest request, CancellationToken ct) =>
        ChangeAsync(id, ct, async (record, asset, actor) =>
        {
            Require(record, MaintenanceStatus.InProgress, MaintenanceStatus.SentToVendor);
            record.Status = MaintenanceStatus.Resolved;
            record.Resolution = Clean(request.Resolution!.Trim(), asset);
            record.Cost = request.Cost;
            record.ResolvedAt = timeProvider.GetUtcNow();
            RestoreAsset(asset);

            if (record.ReportedBy != actor.Id)
            {
                var reporterRole = await db.Users.Where(u => u.Id == record.ReportedBy).Select(u => (UserRole?)u.Role).SingleOrDefaultAsync(ct);
                // A general user follows their repairs on their own page; staff on the queue.
                var link = reporterRole == UserRole.User ? "/me" : "/maintenance";
                notifications.StageForUser(record.ReportedBy, NotificationType.RepairResolved, asset.Id,
                    $"ซ่อม {asset.AssetCode} เสร็จแล้ว: {record.Resolution}", link);
            }
        });

    /// <summary>Gives the job to an active staff member (or hands it to another) and tells them.</summary>
    public async Task<MaintenanceDto> AssignAsync(Guid id, AssignRepairRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        var assignee = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == request.AssigneeId && u.IsActive && u.Role == UserRole.Staff, ct)
            ?? throw new ValidationFailedException("assigneeId", "เลือกเจ้าหน้าที่ที่ยังใช้งานอยู่");

        return await ChangeAsync(id, ct, (record, asset, actor) =>
        {
            Require(record, Active);
            if (record.AssignedTo == assignee.Id)
            {
                return Task.CompletedTask;
            }

            record.AssignedTo = assignee.Id;
            if (assignee.Id != actor.Id)
            {
                notifications.StageForUser(assignee.Id, NotificationType.RepairAssigned, asset.Id,
                    $"มอบหมายงานซ่อม {asset.AssetCode}: {record.Symptom}", "/maintenance?mine=true");
            }

            return Task.CompletedTask;
        });
    }

    /// <summary>Active staff, by name: the people a repair can be given to. Admins hand jobs out but do not repair.</summary>
    public async Task<IReadOnlyList<AssigneeDto>> ListAssigneesAsync(CancellationToken ct)
    {
        await guard.RequireAsync(ct);
        return await db.Users.AsNoTracking()
            .Where(u => u.IsActive && u.Role == UserRole.Staff)
            .OrderBy(u => u.FullName).ThenBy(u => u.Username)
            .Select(u => new AssigneeDto(u.Id, u.FullName))
            .ToListAsync(ct);
    }

    public Task<MaintenanceDto> CancelAsync(Guid id, CancelMaintenanceRequest request, CancellationToken ct) =>
        ChangeAsync(id, ct, (record, asset, _) =>
        {
            Require(record, MaintenanceStatus.Open, MaintenanceStatus.InProgress, MaintenanceStatus.SentToVendor);
            var started = record.Status != MaintenanceStatus.Open;
            record.Status = MaintenanceStatus.Cancelled;
            record.Resolution = Clean(TextNormalize.TrimToNull(request.Note), asset);
            if (started)
            {
                RestoreAsset(asset);
            }
        });

    private static void Require(MaintenanceRecord record, params MaintenanceStatus[] allowed)
    {
        if (!allowed.Contains(record.Status))
        {
            throw new DomainException(Messages.InvalidRequestState);
        }
    }

    private static void RestoreAsset(Asset asset)
    {
        if (asset.Status != AssetStatus.Repair)
        {
            return;
        }

        asset.Status = asset.StatusBeforeRepair is AssetStatus.InUse or AssetStatus.Spare
            ? asset.StatusBeforeRepair.Value
            : asset.HolderUserId is null ? AssetStatus.Spare : AssetStatus.InUse;
        asset.StatusBeforeRepair = null;
    }

    /// <summary>
    /// Locks the job so two changes to it run one after the other, loads its asset (guarded by the row version),
    /// applies the change and saves both in one transaction.
    /// </summary>
    private Task<MaintenanceDto> ChangeAsync(
        Guid id, CancellationToken ct, Action<MaintenanceRecord, Asset, User> change) =>
        ChangeAsync(id, ct, (record, asset, actor) =>
        {
            change(record, asset, actor);
            return Task.CompletedTask;
        });

    private async Task<MaintenanceDto> ChangeAsync(
        Guid id, CancellationToken ct, Func<MaintenanceRecord, Asset, User, Task> change)
    {
        var actor = await guard.RequireAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var record = await db.MaintenanceRecords
            .FromSql($"SELECT * FROM maintenance_records WHERE id = {id} FOR UPDATE")
            .AsTracking()
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException();
        var asset = await db.Assets.SingleAsync(a => a.Id == record.AssetId, ct);
        if (asset.Status == AssetStatus.Disposed)
        {
            throw new DomainException(Messages.AssetDisposedLocked);
        }

        await change(record, asset, actor);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<PagedResult<MaintenanceDto>> ListAsync(
        string? status, Guid? assetId, PageQuery page, CancellationToken ct, bool mine = false)
    {
        var caller = await guard.RequireAsync(ct);
        var query = db.MaintenanceRecords.AsNoTracking();
        if (mine)
        {
            query = query.Where(m => m.AssignedTo == caller.Id);
        }

        if (assetId is { } id)
        {
            if (!await db.Assets.AnyAsync(a => a.Id == id, ct))
            {
                throw new NotFoundException();
            }

            query = query.Where(m => m.AssetId == id);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!UpperSnake.TryParse<MaintenanceStatus>(status, out var parsed))
            {
                throw new ValidationFailedException("status", "สถานะไม่ถูกต้อง");
            }

            query = query.Where(m => m.Status == parsed);
        }

        return await query
            .OrderByDescending(m => m.ReportedAt).ThenByDescending(m => m.Id)
            .Select(ToDto)
            .ToPagedResultAsync(page, ct);
    }

    public async Task<PagedResult<MyMaintenanceDto>> ListMineAsync(PageQuery page, CancellationToken ct)
    {
        var caller = await guard.RequireActiveUserAsync(ct);
        return await db.MaintenanceRecords.AsNoTracking()
            // Repairs I reported, and repairs anyone opened on an asset I hold now.
            .Where(m => m.ReportedBy == caller.Id || m.Asset.HolderUserId == caller.Id)
            .OrderByDescending(m => m.ReportedAt).ThenByDescending(m => m.Id)
            .Select(m => new MyMaintenanceDto(
                m.Id, m.Asset.AssetCode, m.Asset.Brand + " " + m.Asset.Model, m.Symptom, m.Status, m.Resolution, m.ReportedAt, m.ResolvedAt))
            .ToPagedResultAsync(page, ct);
    }

    public async Task<MaintenanceDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.MaintenanceRecords.AsNoTracking().Where(m => m.Id == id).Select(ToDto).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException();
}
