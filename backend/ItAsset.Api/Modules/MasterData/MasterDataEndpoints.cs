using System.Text.RegularExpressions;
using FluentValidation;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.MasterData.Contracts;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.MasterData.Vendors;

namespace ItAsset.Api.Modules.MasterData;

public static class MasterDataEndpoints
{
    /// <summary>Vendors and contracts are for Staff only. The other lists can be read by anyone signed in, and written by Staff.</summary>
    public static RouteGroupBuilder MapMasterDataEndpoints(this RouteGroupBuilder api)
    {
        api.MapDepartments();
        api.MapLocations();
        api.MapCategories();
        api.MapVendors();
        api.MapContracts();
        return api;
    }
}

/// <summary>Query string shared by the master data lists.</summary>
public sealed class MasterDataQuery
{
    public string? Q { get; set; }
    public bool? IncludeInactive { get; set; }
}

public static partial class MasterDataRules
{
    public const int MaxCodeLength = 20;
    public const int MaxNameLength = 200;

    public static DomainException DuplicateCode(string code) => new($"รหัส '{code}' มีอยู่แล้ว");

    /// <summary>Codes are checked in the form they will be stored in (trimmed).</summary>
    public static void ValidCode<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("กรุณาระบุรหัส")
            .Must(code => code.Trim().Length <= MaxCodeLength).WithMessage($"รหัสต้องไม่เกิน {MaxCodeLength} ตัวอักษร")
            .Must(code => CodePattern().IsMatch(code.Trim())).WithMessage("รหัสใช้ได้เฉพาะ A-Z, a-z, 0-9, จุด, ขีดกลาง และขีดล่าง");

    public static void ValidName<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.NotEmpty().WithMessage("กรุณาระบุชื่อ").MaximumLength(MaxNameLength);

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex CodePattern();
}
