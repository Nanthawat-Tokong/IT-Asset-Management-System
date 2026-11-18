using System.Net;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Me;

/// <summary>What a person gets when they scan the system QR label on an asset.</summary>
[Collection(ApiCollection.Name)]
public class MyAssetByCodeTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/me/assets/by-code";

    private static readonly string[] AllowedFields =
    [
        "assetCode", "govAssetNo", "categoryName", "brand", "model", "serialNumber",
        "status", "locationName", "departmentName", "warrantyEnd", "serviceDeskPhone",
    ];

    private User _holder = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _holder = await factory.CreateUserAsync(UserRole.User);
        _client = await factory.CreateClientForAsync(_holder);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<Asset> MyAssetAsync(Action<Asset>? customize = null) =>
        factory.Data.CreateAssetAsync(a =>
        {
            a.HolderUserId = _holder.Id;
            a.Status = AssetStatus.InUse;
            customize?.Invoke(a);
        });

    private static async Task<(HttpStatusCode Status, string? Detail, string? Title)> NotFoundShapeAsync(HttpResponseMessage response)
    {
        var problem = await response.ReadProblemAsync();
        return (response.StatusCode, problem.Detail, problem.Title);
    }

    [Fact]
    public async Task Holder_sees_their_asset_with_the_service_desk_number()
    {
        var vendor = await factory.Data.CreateVendorAsync(serviceDeskPhone: "02-202-1133");
        var asset = await MyAssetAsync(a => a.VendorId = vendor.Id);

        var response = await _client.GetAsync($"{Url}/{asset.AssetCode}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        body["assetCode"]!.GetValue<string>().Should().Be(asset.AssetCode);
        body["brand"]!.GetValue<string>().Should().Be("HP");
        body["status"]!.GetValue<string>().Should().Be("IN_USE");
        body["serviceDeskPhone"]!.GetValue<string>().Should().Be("02-202-1133");
    }

    [Fact]
    public async Task Code_is_matched_like_on_the_label()
    {
        var asset = await MyAssetAsync();

        (await _client.GetAsync($"{Url}/{asset.AssetCode.ToLowerInvariant()}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_the_allowed_fields_are_returned_and_no_secret_leaves()
    {
        var asset = await MyAssetAsync(a =>
        {
            a.LicenseKey = "PLAIN-SECRET";
            a.LicenseKeyEncrypted = "v1.1.ENCRYPTED.SECRET.VALUE";
            a.QrRaw = "RAW-SECRET";
            a.Notes = "NOTE-SECRET";
            a.Spec = "SPEC-SECRET";
            a.PurchasePrice = 12345.67m;
        });

        var text = await (await _client.GetAsync($"{Url}/{asset.AssetCode}")).Content.ReadAsStringAsync();

        JsonNode.Parse(text)!.AsObject().Select(p => p.Key).Should().BeEquivalentTo(AllowedFields);
        text.Should().NotContain("SECRET").And.NotContain("12345");
    }

    [Fact]
    public async Task Someone_elses_asset_a_missing_code_and_a_disposed_asset_look_exactly_the_same()
    {
        var other = await factory.CreateUserAsync(UserRole.User);
        var othersAsset = await factory.Data.CreateAssetAsync(a =>
        {
            a.HolderUserId = other.Id;
            a.Status = AssetStatus.InUse;
        });
        var unassigned = await factory.Data.CreateAssetAsync();
        var disposed = await MyAssetAsync(a => a.Status = AssetStatus.Disposed);

        var answers = new List<(HttpStatusCode Status, string? Detail, string? Title)>();
        foreach (var code in new[] { othersAsset.AssetCode, unassigned.AssetCode, disposed.AssetCode, "IT-999999" })
        {
            answers.Add(await NotFoundShapeAsync(await _client.GetAsync($"{Url}/{code}")));
        }

        answers.Should().AllBeEquivalentTo(answers[0]);
        answers[0].Status.Should().Be(HttpStatusCode.NotFound);
        answers[0].Detail.Should().Be(Messages.NotFound);
    }

    [Fact]
    public async Task Previous_holder_loses_access_when_the_asset_moves_on()
    {
        var asset = await MyAssetAsync();
        (await _client.GetAsync($"{Url}/{asset.AssetCode}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var next = await factory.CreateUserAsync(UserRole.User);
        await factory.ExecuteAsync(db => db.Assets.Where(a => a.Id == asset.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.HolderUserId, next.Id)));

        (await _client.GetAsync($"{Url}/{asset.AssetCode}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Staff_are_limited_to_their_own_assets_on_this_address_too()
    {
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var asset = await MyAssetAsync();

        (await staff.GetAsync($"{Url}/{asset.AssetCode}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task General_user_still_cannot_use_the_staff_address()
    {
        var asset = await MyAssetAsync();

        (await _client.GetAsync($"/api/v1/assets/by-code/{asset.AssetCode}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Sign_in_is_required()
    {
        var asset = await MyAssetAsync();

        (await factory.CreateApiClient().GetAsync($"{Url}/{asset.AssetCode}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Parallel_scans_each_get_the_answer_for_their_own_user()
    {
        var other = await factory.CreateUserAsync(UserRole.User);
        var otherClient = await factory.CreateClientForAsync(other);
        var asset = await MyAssetAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(async i =>
        {
            var isHolder = i % 2 == 0;
            var response = await (isHolder ? _client : otherClient).GetAsync($"{Url}/{asset.AssetCode}");
            return (isHolder, response.StatusCode);
        }));

        answers.Should().OnlyContain(a => a.StatusCode == (a.isHolder ? HttpStatusCode.OK : HttpStatusCode.NotFound));
    }
}
