using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Modules.Assets;

namespace ItAsset.Api.Modules.Movements;

/// <summary>Why an asset cannot take a movement right now.</summary>
public enum MovementProblem
{
    Disposed,
    InRepair,
    NotSpare,
    HasHolder,
    NoHolder,
    OnLoan,
    NothingChanged,
}

/// <summary>
/// The per-asset rules of assign, unassign and a place/department transfer, shared by the single-asset actions
/// (which turn a problem into the error they have always returned) and the bulk actions (which skip the asset
/// with a specific reason). Pure: the caller loads whatever the rule needs.
/// </summary>
public static class MovementChecks
{
    public static readonly IReadOnlyDictionary<AssetStatus, string> StatusNames = new Dictionary<AssetStatus, string>
    {
        [AssetStatus.InUse] = "ใช้งาน",
        [AssetStatus.Spare] = "สำรอง",
        [AssetStatus.Repair] = "ซ่อม",
        [AssetStatus.Disposed] = "จำหน่ายแล้ว",
    };

    public static MovementProblem? ForAssign(Asset asset) =>
        asset.Status == AssetStatus.Disposed ? MovementProblem.Disposed
        : asset.Status != AssetStatus.Spare ? MovementProblem.NotSpare
        : asset.HolderUserId is not null ? MovementProblem.HasHolder
        : null;

    public static MovementProblem? ForUnassign(Asset asset, bool onApprovedLoan) =>
        asset.Status == AssetStatus.Disposed ? MovementProblem.Disposed
        : asset.Status != AssetStatus.InUse || asset.HolderUserId is null ? MovementProblem.NoHolder
        : onApprovedLoan ? MovementProblem.OnLoan
        : null;

    /// <summary>A transfer that keeps the holder: only place and department may change.</summary>
    public static MovementProblem? ForPlaceTransfer(Asset asset, Guid newLocationId, Guid? newDepartmentId) =>
        asset.Status == AssetStatus.Disposed ? MovementProblem.Disposed
        : asset.Status == AssetStatus.Repair ? MovementProblem.InRepair
        : newLocationId == asset.LocationId && newDepartmentId == asset.DepartmentId ? MovementProblem.NothingChanged
        : null;

    public static string ToBulkReason(MovementProblem problem, AssetStatus current) => problem switch
    {
        MovementProblem.Disposed => Messages.AssetDisposedLocked,
        MovementProblem.InRepair => Messages.BulkInRepair,
        MovementProblem.NotSpare => string.Format(Messages.BulkNotSpare, StatusNames[current]),
        MovementProblem.HasHolder => Messages.BulkHasHolder,
        MovementProblem.NoHolder => Messages.BulkNoHolder,
        MovementProblem.OnLoan => Messages.BulkOnLoan,
        MovementProblem.NothingChanged => Messages.BulkAlreadyThere,
        _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, null),
    };
}
