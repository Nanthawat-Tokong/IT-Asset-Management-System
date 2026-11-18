using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Assets.Qr;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.Assets;

[Collection(ApiCollection.Name)]
public class ParseQrEndpointTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/assets/parse-qr";
    private const string ContractNo = "จพ.(สบส.) 038/2568";
    private const string DepartmentName = "ฝ่ายพัฒนาระบบธุรกิจหลัก";

    private static readonly string Sample =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "Qr", "Fixtures", "mission-info-hp-prodesk.txt"));

    private HttpClient _staff = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _staff = await factory.CreateClientAsAsync(UserRole.Staff);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<ParseQrResponse> ParseAsync(string text)
    {
        var response = await _staff.PostAsJsonAsync(Url, new ParseQrRequest(text), ApiJson.Options);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync<ParseQrResponse>();
    }

    [Fact]
    public async Task Sample_matches_vendor_contract_department()
    {
        var vendor = await factory.Data.CreateVendorAsync("บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด", "SO-SM0168002");
        var contract = await factory.Data.CreateContractAsync(vendor.Id, ContractNo);
        var department = await factory.Data.CreateDepartmentAsync("CORE", DepartmentName);

        var result = await ParseAsync(Sample);

        result.VendorId.Should().Be(vendor.Id);
        result.ContractId.Should().Be(contract.Id);
        result.DepartmentId.Should().Be(department.Id);
        result.ExistingAsset.Should().BeNull();
    }

    [Fact]
    public async Task Unmatched_values_return_null_ids_but_keep_parsed()
    {
        var result = await ParseAsync(Sample);

        result.VendorId.Should().BeNull();
        result.ContractId.Should().BeNull();
        result.DepartmentId.Should().BeNull();
        result.Parsed.VendorCode.Should().Be("SO-SM0168002");
        result.Parsed.IsRecognized.Should().BeTrue();
    }

    [Fact]
    public async Task Vendor_code_match_ignores_letter_case()
    {
        var vendor = await factory.Data.CreateVendorAsync("ชื่ออื่น", "so-sm0168002");

        (await ParseAsync(Sample)).VendorId.Should().Be(vendor.Id);
    }

    [Fact]
    public async Task Vendor_name_is_used_when_code_does_not_match()
    {
        var vendor = await factory.Data.CreateVendorAsync("บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด");

        (await ParseAsync(Sample)).VendorId.Should().Be(vendor.Id);
    }

    [Fact]
    public async Task Contract_match_supplies_vendor_id()
    {
        var vendor = await factory.Data.CreateVendorAsync("ผู้ขายอื่น", "OTHER");
        var contract = await factory.Data.CreateContractAsync(vendor.Id, ContractNo);

        var result = await ParseAsync(Sample);

        result.ContractId.Should().Be(contract.Id);
        result.VendorId.Should().Be(vendor.Id);
    }

    [Fact]
    public async Task Inactive_department_is_not_matched()
    {
        await factory.Data.CreateDepartmentAsync("CORE", DepartmentName, isActive: false);

        (await ParseAsync(Sample)).DepartmentId.Should().BeNull();
    }

    [Fact]
    public async Task Existing_serial_returns_existing_asset()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.SerialNumber = "4CE509C1PX");

        var result = await ParseAsync(Sample);

        result.ExistingAsset.Should().Be(new ExistingAssetRef(asset.Id, "IT-000001"));
    }

    [Fact]
    public async Task System_url_returns_existing_asset_by_code()
    {
        var asset = await factory.Data.CreateAssetAsync();

        var result = await ParseAsync("https://itam.example.go.th/a/IT-000001");

        result.ExistingAsset!.Id.Should().Be(asset.Id);
    }

    [Fact]
    public async Task Unrecognized_text_is_reported_for_manual_matching()
    {
        var result = await ParseAsync("hello world");

        result.Parsed.IsRecognized.Should().BeFalse();
        result.ExistingAsset.Should().BeNull();
    }

    [Fact]
    public async Task Empty_text_returns_400()
    {
        var response = await _staff.PostAsJsonAsync(Url, new ParseQrRequest("  "), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("text");
    }

    [Fact]
    public async Task Text_over_the_limit_returns_400()
    {
        var response = await _staff.PostAsJsonAsync(Url, new ParseQrRequest(new string('ก', 4001)), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task User_role_gets_403()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);

        var response = await user.PostAsJsonAsync(Url, new ParseQrRequest(Sample), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
