using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.MasterData.Vendors;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.MasterData;

[Collection(ApiCollection.Name)]
public class VendorsTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/vendors";

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static SaveVendorRequest Vendor(string name, string? code = null) =>
        new(name, code, "02-202-1133", "support@example.com", "ติดต่อฝ่ายบริการ");

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, SaveVendorRequest request) =>
        client.PostAsJsonAsync(Url, request, ApiJson.Options);

    [Fact]
    public async Task Crud_and_duplicate_vendor_code_returns_409()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var created = await PostAsync(staff, Vendor("  บริษัท   มิชชั่น  จำกัด ", "SO-SM0168002"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var vendor = await created.ReadJsonAsync<VendorDto>();
        vendor.Name.Should().Be("บริษัท มิชชั่น จำกัด");

        var duplicate = await PostAsync(staff, Vendor("บริษัทอื่น", "SO-SM0168002"));
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await duplicate.ReadProblemAsync()).Detail.Should().Be("รหัสผู้ขาย 'SO-SM0168002' มีอยู่แล้ว");

        var updated = await staff.PutAsJsonAsync($"{Url}/{vendor.Id}", Vendor("บริษัทใหม่", "SO-SM0168002"), ApiJson.Options);
        updated.StatusCode.Should().Be(HttpStatusCode.OK);

        var page = await (await staff.GetAsync($"{Url}?q=SM0168")).ReadJsonAsync<PagedResult<VendorDto>>();
        page.Items.Should().ContainSingle().Which.Name.Should().Be("บริษัทใหม่");

        (await staff.DeleteAsync($"{Url}/{vendor.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await staff.GetAsync($"{Url}/{vendor.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Duplicate_name_returns_409()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        await factory.Data.CreateVendorAsync("บริษัท เอ จำกัด");

        var response = await PostAsync(staff, Vendor("บริษัท  เอ จำกัด"));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be("ผู้ขาย 'บริษัท เอ จำกัด' มีอยู่แล้ว");
    }

    [Fact]
    public async Task Vendor_code_is_optional_and_multiple_nulls_allowed()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        (await PostAsync(staff, Vendor("บริษัท หนึ่ง", "  "))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await PostAsync(staff, Vendor("บริษัท สอง"))).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Invalid_email_returns_400()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PostAsync(staff, new SaveVendorRequest("บริษัท", null, null, "not-an-email", null));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("email");
    }

    [Fact]
    public async Task General_user_cannot_read_or_change_vendors()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);
        var vendor = await factory.Data.CreateVendorAsync();

        (await user.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.GetAsync($"{Url}/{vendor.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(user, Vendor("บริษัท"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.PutAsJsonAsync($"{Url}/{vendor.Id}", Vendor("บริษัท"), ApiJson.Options)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.DeleteAsync($"{Url}/{vendor.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Staff)]
    public async Task Admin_and_staff_can_read_vendors(UserRole role)
    {
        var client = await factory.CreateClientAsAsync(role);
        var vendor = await factory.Data.CreateVendorAsync();

        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync($"{Url}/{vendor.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Parallel_requests_each_get_the_answer_for_their_own_role()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var user = await factory.CreateClientAsAsync(UserRole.User);

        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(async i =>
        {
            var isStaff = i % 2 == 0;
            var response = await (isStaff ? staff : user).GetAsync(Url);
            return (isStaff, response.StatusCode);
        }));

        answers.Should().OnlyContain(a => a.StatusCode == (a.isStaff ? HttpStatusCode.OK : HttpStatusCode.Forbidden));
    }

    [Fact]
    public async Task Deleting_vendor_with_contracts_returns_409()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var vendor = await factory.Data.CreateVendorAsync();
        await factory.Data.CreateContractAsync(vendor.Id);

        var response = await staff.DeleteAsync($"{Url}/{vendor.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(Messages.InUse);
    }
}
