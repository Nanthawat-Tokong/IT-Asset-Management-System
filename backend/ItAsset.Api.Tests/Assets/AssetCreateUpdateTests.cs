using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Assets;

[Collection(ApiCollection.Name)]
public class AssetCreateUpdateTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/assets";

    private HttpClient _staff = null!;
    private AssetCategory _category = null!;
    private Location _location = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _staff = await factory.CreateClientAsAsync(UserRole.Staff);
        _category = await factory.Data.CreateCategoryAsync();
        _location = await factory.Data.CreateLocationAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private CreateAssetRequest NewAsset(string? serial = null) => new(
        _category.Id,
        "HP",
        "ProDesk 400 G9",
        null,
        serial,
        null,
        new DateOnly(2025, 4, 1),
        25000.50m,
        null,
        null,
        new DateOnly(2025, 4, 1),
        new DateOnly(2028, 3, 31),
        null,
        null,
        _location.Id,
        null,
        null,
        AssetStatus.Spare,
        null,
        null,
        null);

    private static UpdateAssetRequest UpdateOf(AssetDetailDto asset) => new(
        asset.CategoryId,
        asset.Brand,
        asset.Model,
        asset.Spec,
        asset.SerialNumber,
        asset.GovAssetNo,
        asset.PurchaseDate,
        asset.PurchasePrice,
        asset.VendorId,
        asset.ContractId,
        asset.WarrantyStart,
        asset.WarrantyEnd,
        asset.LicenseExpiry,
        asset.NextMaintenanceDate,
        asset.QrRaw,
        asset.Notes,
        asset.RowVersion);

    private Task<HttpResponseMessage> PostAsync(CreateAssetRequest request) =>
        _staff.PostAsJsonAsync(Url, request, ApiJson.Options);

    [Fact]
    public async Task Buddhist_years_in_date_fields_return_400_field_errors()
    {
        var typedInBuddhistEra = new DateOnly(2568, 4, 1);

        var response = await PostAsync(NewAsset() with
        {
            PurchaseDate = typedInBuddhistEra,
            WarrantyStart = typedInBuddhistEra,
            WarrantyEnd = new DateOnly(2571, 3, 31),
            LicenseExpiry = typedInBuddhistEra,
            NextMaintenanceDate = typedInBuddhistEra,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await response.ReadProblemAsync()).Errors!;
        foreach (var field in new[] { "purchaseDate", "warrantyStart", "warrantyEnd", "licenseExpiry", "nextMaintenanceDate" })
        {
            errors[field].Should().Equal(Messages.ChristianYearRequired);
        }
    }

    [Fact]
    public async Task Create_asset_with_missing_required_status_returns_400_and_creates_nothing()
    {
        var body = JsonSerializer.SerializeToNode(NewAsset(), ApiJson.Options)!.AsObject();
        body.Remove("status");

        var response = await _staff.PostAsJsonAsync(Url, body, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await factory.QueryAsync(db => db.Assets.Count())).Should().Be(0);
    }

    private async Task<AssetDetailDto> CreateAsync(CreateAssetRequest request)
    {
        var response = await PostAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await response.ReadJsonAsync<AssetDetailDto>();
    }

    private async Task<AssetDetailDto> GetAsync(Guid id) =>
        await (await _staff.GetAsync($"{Url}/{id}")).ReadJsonAsync<AssetDetailDto>();

    private static async Task ShouldHaveFieldErrorAsync(HttpResponseMessage response, string field)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task Create_generates_sequential_codes()
    {
        (await CreateAsync(NewAsset())).AssetCode.Should().Be("IT-000001");
        (await CreateAsync(NewAsset())).AssetCode.Should().Be("IT-000002");
    }

    [Fact]
    public async Task Create_returns_detail_with_reference_names()
    {
        var vendor = await factory.Data.CreateVendorAsync("บริษัท เอ จำกัด", serviceDeskPhone: "02-111-2222");
        var contract = await factory.Data.CreateContractAsync(vendor.Id, "C-9");
        var department = await factory.Data.CreateDepartmentAsync();
        var holder = await factory.CreateUserAsync(UserRole.User, fullName: "สมชาย ใจดี");

        var asset = await CreateAsync(NewAsset() with
        {
            ContractId = contract.Id,
            DepartmentId = department.Id,
            HolderUserId = holder.Id,
            Status = AssetStatus.InUse,
        });

        asset.CategoryName.Should().Be(_category.Name);
        asset.CategoryKind.Should().Be(CategoryKind.Hardware);
        asset.LocationName.Should().Be(_location.Name);
        asset.DepartmentName.Should().Be(department.Name);
        asset.HolderName.Should().Be("สมชาย ใจดี");
        asset.VendorServiceDeskPhone.Should().Be("02-111-2222");
        asset.ContractNo.Should().Be("C-9");
        asset.PurchasePrice.Should().Be(25000.50m);
        asset.RowVersion.Should().NotBe(0);
    }

    [Fact]
    public async Task An_asset_created_with_a_holder_starts_its_history_with_that_assignment()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);

        var withHolder = await CreateAsync(NewAsset() with { HolderUserId = holder.Id, Status = AssetStatus.InUse });
        var spare = await CreateAsync(NewAsset("SN-SPARE"));

        var movements = await factory.QueryAsync(db => db.AssetMovements.AsNoTracking().ToList());
        var first = movements.Should().ContainSingle().Subject;
        first.AssetId.Should().Be(withHolder.Id);
        first.Type.Should().Be(ItAsset.Api.Modules.Movements.MovementType.Assign);
        first.FromHolderId.Should().BeNull();
        first.ToHolderId.Should().Be(holder.Id);
        first.ToLocationId.Should().Be(_location.Id);
        movements.Should().NotContain(m => m.AssetId == spare.Id);
    }

    [Fact]
    public async Task Serial_is_normalized_and_duplicates_detected()
    {
        var first = await CreateAsync(NewAsset("4CE509C1PX"));
        first.SerialNumber.Should().Be("4CE509C1PX");

        var duplicate = await PostAsync(NewAsset(" 4ce509c1px "));

        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await duplicate.ReadProblemAsync()).Detail.Should().Be("Serial Number นี้มีอยู่ในระบบแล้ว (IT-000001)");
    }

    [Fact]
    public async Task Blank_serial_is_stored_as_null_and_may_repeat()
    {
        (await CreateAsync(NewAsset("   "))).SerialNumber.Should().BeNull();
        (await CreateAsync(NewAsset(""))).SerialNumber.Should().BeNull();
    }

    [Fact]
    public async Task Duplicate_gov_asset_no_returns_409()
    {
        await CreateAsync(NewAsset() with { GovAssetNo = "7440-001-0001/68" });

        var duplicate = await PostAsync(NewAsset() with { GovAssetNo = " 7440-001-0001/68 " });

        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await duplicate.ReadProblemAsync()).Detail.Should().Be("เลขครุภัณฑ์นี้มีอยู่ในระบบแล้ว (IT-000001)");
    }

    [Fact]
    public async Task Create_with_status_REPAIR_returns_400()
    {
        var response = await PostAsync(NewAsset() with { Status = AssetStatus.Repair });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["status"].Should().Equal("สถานะเริ่มต้นต้องเป็น ใช้งาน หรือ สำรอง");
    }

    [Fact]
    public async Task Spare_with_holder_returns_400()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);

        var response = await PostAsync(NewAsset() with { HolderUserId = holder.Id, Status = AssetStatus.Spare });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["holderUserId"].Should().Equal("ทรัพย์สินสำรองต้องไม่มีผู้ถือ");
    }

    [Fact]
    public async Task Inactive_location_returns_400()
    {
        var inactive = await factory.Data.CreateLocationAsync("OFF", isActive: false);

        await ShouldHaveFieldErrorAsync(await PostAsync(NewAsset() with { LocationId = inactive.Id }), "locationId");
    }

    [Fact]
    public async Task Missing_references_return_400()
    {
        await ShouldHaveFieldErrorAsync(await PostAsync(NewAsset() with { CategoryId = Guid.NewGuid() }), "categoryId");
        await ShouldHaveFieldErrorAsync(await PostAsync(NewAsset() with { DepartmentId = Guid.NewGuid() }), "departmentId");
        await ShouldHaveFieldErrorAsync(await PostAsync(NewAsset() with { VendorId = Guid.NewGuid() }), "vendorId");
        await ShouldHaveFieldErrorAsync(await PostAsync(NewAsset() with { ContractId = Guid.NewGuid() }), "contractId");
        await ShouldHaveFieldErrorAsync(
            await PostAsync(NewAsset() with { HolderUserId = Guid.NewGuid(), Status = AssetStatus.InUse }),
            "holderUserId");
    }

    [Fact]
    public async Task Invalid_values_return_400()
    {
        await ShouldHaveFieldErrorAsync(await PostAsync(NewAsset() with { Brand = " " }), "brand");
        await ShouldHaveFieldErrorAsync(await PostAsync(NewAsset() with { PurchasePrice = -1 }), "purchasePrice");
        await ShouldHaveFieldErrorAsync(await PostAsync(NewAsset() with { PurchasePrice = 1_000_000_000_000m }), "purchasePrice");
        await ShouldHaveFieldErrorAsync(
            await PostAsync(NewAsset() with { WarrantyStart = new DateOnly(2025, 4, 2), WarrantyEnd = new DateOnly(2025, 4, 1) }),
            "warrantyEnd");
    }

    [Fact]
    public async Task Contract_fills_vendor_and_mismatch_returns_400()
    {
        var vendor = await factory.Data.CreateVendorAsync("บริษัท หนึ่ง");
        var other = await factory.Data.CreateVendorAsync("บริษัท สอง");
        var contract = await factory.Data.CreateContractAsync(vendor.Id);

        (await CreateAsync(NewAsset() with { ContractId = contract.Id })).VendorId.Should().Be(vendor.Id);

        var mismatch = await PostAsync(NewAsset() with { ContractId = contract.Id, VendorId = other.Id });
        mismatch.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await mismatch.ReadProblemAsync()).Errors!["contractId"].Should().Equal("สัญญาไม่ตรงกับผู้ขายที่เลือก");
    }

    [Fact]
    public async Task Update_changes_editable_fields_and_ignores_status_and_location()
    {
        var asset = await CreateAsync(NewAsset());
        var otherLocation = await factory.Data.CreateLocationAsync("L2");
        var body = JsonSerializer.SerializeToNode(UpdateOf(asset) with { Model = "รุ่นใหม่" }, ApiJson.Options)!.AsObject();
        body["status"] = "DISPOSED";
        body["locationId"] = otherLocation.Id.ToString();

        var response = await _staff.PutAsJsonAsync($"{Url}/{asset.Id}", body);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await response.ReadJsonAsync<AssetDetailDto>();
        updated.Model.Should().Be("รุ่นใหม่");
        updated.Status.Should().Be(AssetStatus.Spare);
        updated.LocationId.Should().Be(_location.Id);
        updated.RowVersion.Should().NotBe(asset.RowVersion);
    }

    [Fact]
    public async Task Update_may_keep_its_own_serial()
    {
        var asset = await CreateAsync(NewAsset("ABC"));

        var response = await _staff.PutAsJsonAsync($"{Url}/{asset.Id}", UpdateOf(asset) with { Notes = "ok" }, ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Update_with_stale_row_version_returns_409()
    {
        var created = await CreateAsync(NewAsset());
        var first = await GetAsync(created.Id);
        var second = await GetAsync(created.Id);

        (await _staff.PutAsJsonAsync($"{Url}/{created.Id}", UpdateOf(first) with { Notes = "หนึ่ง" }, ApiJson.Options))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var stale = await _staff.PutAsJsonAsync($"{Url}/{created.Id}", UpdateOf(second) with { Notes = "สอง" }, ApiJson.Options);

        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await stale.ReadProblemAsync()).Detail.Should().Be(Messages.ConcurrencyConflict);
    }

    [Fact]
    public async Task Update_disposed_asset_returns_409()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Disposed);
        var detail = await GetAsync(asset.Id);

        var response = await _staff.PutAsJsonAsync($"{Url}/{asset.Id}", UpdateOf(detail), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.AssetDisposedLocked);
    }

    [Fact]
    public async Task Get_by_code_returns_asset_or_404()
    {
        var asset = await CreateAsync(NewAsset());

        (await (await _staff.GetAsync($"{Url}/by-code/{asset.AssetCode}")).ReadJsonAsync<AssetDetailDto>()).Id.Should().Be(asset.Id);
        (await _staff.GetAsync($"{Url}/by-code/IT-999999")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task User_role_gets_403_on_asset_endpoints()
    {
        var asset = await factory.Data.CreateAssetAsync();
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await user.GetAsync($"{Url}/{asset.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.GetAsync($"{Url}/by-code/{asset.AssetCode}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.PostAsJsonAsync(Url, NewAsset(), ApiJson.Options)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Deleting_category_used_by_asset_returns_409()
    {
        await CreateAsync(NewAsset());

        var response = await _staff.DeleteAsync($"/api/v1/categories/{_category.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InUse);
    }

    [Fact]
    public async Task Update_audit_masks_license_key()
    {
        var asset = await CreateAsync(NewAsset() with { LicenseKey = "SECRET-1" });

        await _staff.PutAsJsonAsync($"{Url}/{asset.Id}/license-key", new { licenseKey = "SECRET-2", rowVersion = asset.RowVersion }, ApiJson.Options);

        var id = asset.Id.ToString();
        var audit = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking()
            .Single(a => a.EntityId == id && a.Action == AuditAction.Update));
        JsonNode.Parse(audit.Before!)!["licenseKey"]!.GetValue<string>().Should().Be("***");
        JsonNode.Parse(audit.After!)!["licenseKey"]!.GetValue<string>().Should().Be("***");
        audit.After.Should().NotContain("SECRET");
    }
}
