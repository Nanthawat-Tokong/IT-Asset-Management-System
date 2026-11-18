namespace ItAsset.Api.Modules.MasterData.Categories;

public sealed record CategoryDto(
    Guid Id,
    string Code,
    string Name,
    CategoryKind Kind,
    string? GovCodePrefix,
    int UsefulLifeYears,
    int? MaintenanceIntervalMonths,
    bool IsActive);

public sealed record SaveCategoryRequest(
    string Code,
    string Name,
    CategoryKind Kind,
    string? GovCodePrefix,
    int UsefulLifeYears,
    int? MaintenanceIntervalMonths,
    bool IsActive);
