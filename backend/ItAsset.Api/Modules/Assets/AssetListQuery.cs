using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Assets;

/// <summary>Query string of GET /assets.</summary>
public sealed class AssetListQuery
{
    public const int MaxSearchWords = 10;
    public const int MaxSearchLength = 200;
    public const string SearchTooLong = "คำค้นยาวเกินไป ใช้ได้ไม่เกิน 10 คำ และ 200 ตัวอักษร";

    private const string DefaultSort = "-createdAt";

    public string? Q { get; set; }
    public string? Status { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? LocationId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? HolderUserId { get; set; }
    public DateOnly? WarrantyBefore { get; set; }
    public string? Sort { get; set; }

    public IQueryable<Asset> Apply(IQueryable<Asset> assets) => ApplySort(ApplyFilters(assets));

    private IQueryable<Asset> ApplyFilters(IQueryable<Asset> assets)
    {
        // Every word must match some field: the list shows "HP ProDesk" although brand and model are separate.
        foreach (var word in SearchWords())
        {
            var pattern = LikePattern.Contains(word);
            assets = assets.Where(a =>
                EF.Functions.ILike(a.AssetCode, pattern)
                || (a.GovAssetNo != null && EF.Functions.ILike(a.GovAssetNo, pattern))
                || (a.SerialNumber != null && EF.Functions.ILike(a.SerialNumber, pattern))
                || EF.Functions.ILike(a.Brand, pattern)
                || EF.Functions.ILike(a.Model, pattern));
        }

        if (!string.IsNullOrWhiteSpace(Status))
        {
            if (!UpperSnake.TryParse<AssetStatus>(Status, out var status))
            {
                throw new ValidationFailedException("status", "สถานะไม่ถูกต้อง");
            }

            assets = assets.Where(a => a.Status == status);
        }

        if (CategoryId is { } categoryId)
        {
            assets = assets.Where(a => a.CategoryId == categoryId);
        }

        if (LocationId is { } locationId)
        {
            assets = assets.Where(a => a.LocationId == locationId);
        }

        if (DepartmentId is { } departmentId)
        {
            assets = assets.Where(a => a.DepartmentId == departmentId);
        }

        if (HolderUserId is { } holderUserId)
        {
            assets = assets.Where(a => a.HolderUserId == holderUserId);
        }

        if (WarrantyBefore is { } warrantyBefore)
        {
            assets = assets.Where(a => a.WarrantyEnd != null && a.WarrantyEnd <= warrantyBefore);
        }

        return assets;
    }

    /// <summary>Each word nests the query one level deeper, so an unlimited count could overflow the stack.</summary>
    private string[] SearchWords()
    {
        var text = (Q ?? "").Trim();
        var words = text.Split((char[]?)null, MaxSearchWords + 1, StringSplitOptions.RemoveEmptyEntries);
        if (text.Length > MaxSearchLength || words.Length > MaxSearchWords)
        {
            throw new ValidationFailedException("q", SearchTooLong);
        }

        return words;
    }

    // Empty dates always sort last. The asset code breaks ties so paging stays stable.
    private IQueryable<Asset> ApplySort(IQueryable<Asset> assets)
    {
        var sort = string.IsNullOrWhiteSpace(Sort) ? DefaultSort : Sort.Trim();
        var descending = sort.StartsWith('-');
        var field = descending ? sort[1..] : sort;

        return (field, descending) switch
        {
            ("assetCode", false) => assets.OrderBy(a => a.AssetCode),
            ("assetCode", true) => assets.OrderByDescending(a => a.AssetCode),
            ("purchaseDate", false) => assets.OrderBy(a => a.PurchaseDate == null).ThenBy(a => a.PurchaseDate).ThenBy(a => a.AssetCode),
            ("purchaseDate", true) => assets.OrderBy(a => a.PurchaseDate == null).ThenByDescending(a => a.PurchaseDate).ThenByDescending(a => a.AssetCode),
            ("warrantyEnd", false) => assets.OrderBy(a => a.WarrantyEnd == null).ThenBy(a => a.WarrantyEnd).ThenBy(a => a.AssetCode),
            ("warrantyEnd", true) => assets.OrderBy(a => a.WarrantyEnd == null).ThenByDescending(a => a.WarrantyEnd).ThenByDescending(a => a.AssetCode),
            ("createdAt", false) => assets.OrderBy(a => a.CreatedAt).ThenBy(a => a.AssetCode),
            ("createdAt", true) => assets.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.AssetCode),
            _ => throw new ValidationFailedException("sort", "ค่าการเรียงลำดับไม่ถูกต้อง"),
        };
    }
}
