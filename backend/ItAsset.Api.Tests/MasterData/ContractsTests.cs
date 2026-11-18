using System.Net;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.MasterData.Contracts;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.MasterData;

[Collection(ApiCollection.Name)]
public class ContractsTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/contracts";
    private static readonly DateOnly Start = new(2025, 4, 1);
    private static readonly DateOnly End = new(2028, 3, 31);

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static SaveContractRequest Contract(Guid vendorId, string no = "C-001/2568", DateOnly? end = null) =>
        new(no, vendorId, Start, end ?? End, "สัญญาบำรุงรักษา");

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, SaveContractRequest request) =>
        client.PostAsJsonAsync(Url, request, ApiJson.Options);

    [Fact]
    public async Task Buddhist_years_in_contract_dates_return_400_field_errors()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var vendor = await factory.Data.CreateVendorAsync();

        var response = await PostAsync(staff, Contract(vendor.Id) with
        {
            StartDate = new DateOnly(2568, 4, 1),
            EndDate = new DateOnly(2571, 3, 31),
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await response.ReadProblemAsync()).Errors!;
        errors["startDate"].Should().Equal(Messages.ChristianYearRequired);
        errors["endDate"].Should().Equal(Messages.ChristianYearRequired);
    }

    [Fact]
    public async Task Crud_roundtrip_returns_vendor_name()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var vendor = await factory.Data.CreateVendorAsync("บริษัท เอ จำกัด");

        var created = await PostAsync(staff, Contract(vendor.Id));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var contract = await created.ReadJsonAsync<ContractDto>();
        contract.VendorName.Should().Be("บริษัท เอ จำกัด");
        contract.StartDate.Should().Be(Start);

        var updated = await staff.PutAsJsonAsync($"{Url}/{contract.Id}", Contract(vendor.Id, "C-002/2568"), ApiJson.Options);
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await updated.ReadJsonAsync<ContractDto>()).ContractNo.Should().Be("C-002/2568");

        (await staff.DeleteAsync($"{Url}/{contract.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Contract_requires_existing_vendor()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        var response = await PostAsync(staff, Contract(Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["vendorId"].Should().Equal("ไม่พบผู้ขายที่เลือก");
    }

    [Fact]
    public async Task End_before_start_returns_400()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var vendor = await factory.Data.CreateVendorAsync();

        var response = await PostAsync(staff, Contract(vendor.Id, end: Start.AddDays(-1)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors!["endDate"].Should().Equal("วันสิ้นสุดต้องไม่ก่อนวันเริ่ม");
    }

    [Fact]
    public async Task Contract_no_whitespace_is_normalized()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var vendor = await factory.Data.CreateVendorAsync();

        var response = await PostAsync(staff, Contract(vendor.Id, " จพ.(สบส.)  038/2568 "));

        (await response.ReadJsonAsync<ContractDto>()).ContractNo.Should().Be("จพ.(สบส.) 038/2568");
    }

    [Fact]
    public async Task Duplicate_contract_no_returns_409()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var vendor = await factory.Data.CreateVendorAsync();
        await factory.Data.CreateContractAsync(vendor.Id, "C-001/2568");

        var response = await PostAsync(staff, Contract(vendor.Id, "C-001/2568"));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be("เลขที่สัญญา 'C-001/2568' มีอยู่แล้ว");
    }

    [Fact]
    public async Task List_filters_by_vendor()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var first = await factory.Data.CreateVendorAsync("บริษัท หนึ่ง");
        var second = await factory.Data.CreateVendorAsync("บริษัท สอง");
        await factory.Data.CreateContractAsync(first.Id, "A-1");
        await factory.Data.CreateContractAsync(second.Id, "B-1");

        var page = await (await staff.GetAsync($"{Url}?vendorId={second.Id}")).ReadJsonAsync<PagedResult<ContractDto>>();

        page.Items.Select(c => c.ContractNo).Should().Equal("B-1");
    }

    [Fact]
    public async Task General_user_cannot_read_or_change_contracts()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);
        var vendor = await factory.Data.CreateVendorAsync();
        var contract = await factory.Data.CreateContractAsync(vendor.Id);

        (await user.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.GetAsync($"{Url}/{contract.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(user, Contract(vendor.Id, "C-002"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.PutAsJsonAsync($"{Url}/{contract.Id}", Contract(vendor.Id), ApiJson.Options)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await user.DeleteAsync($"{Url}/{contract.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Staff)]
    public async Task Admin_and_staff_can_read_contracts(UserRole role)
    {
        var client = await factory.CreateClientAsAsync(role);
        var vendor = await factory.Data.CreateVendorAsync();
        var contract = await factory.Data.CreateContractAsync(vendor.Id);

        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync($"{Url}/{contract.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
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
}
