using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Security;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Assets;

[Collection(ApiCollection.Name)]
public class LicenseKeyTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/assets";
    private const string Secret = "AAAAA-BBBBB-CCCCC-DDDDD";
    private const string NewSecret = "EEEEE-FFFFF-GGGGG-HHHHH";

    private HttpClient _staff = null!;
    private AssetCategory _category = null!;
    private Location _location = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _staff = await factory.CreateClientAsAsync(UserRole.Staff);
        _category = await factory.Data.CreateCategoryAsync("SW", CategoryKind.Software, null);
        _location = await factory.Data.CreateLocationAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private CreateAssetRequest NewAsset(string? licenseKey = Secret) => new(
        _category.Id, "Microsoft", "Office", null, null, null, null, null, null, null, null, null,
        licenseKey, null, _location.Id, null, null, AssetStatus.Spare, null, null, null);

    private static async Task<JsonObject> ReadObjectAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();

    private async Task<JsonObject> CreateAsync(string? licenseKey = Secret)
    {
        var response = await _staff.PostAsJsonAsync(Url, NewAsset(licenseKey), ApiJson.Options);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await ReadObjectAsync(response);
    }

    private static Guid IdOf(JsonObject asset) => asset["id"]!.GetValue<Guid>();

    private static uint VersionOf(JsonObject asset) => asset["rowVersion"]!.GetValue<uint>();

    private Task<Asset> StoredAsync(Guid id) => factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == id));

    private static Task<HttpResponseMessage> RevealAsync(HttpClient client, Guid id) =>
        client.PostAsync($"{Url}/{id}/license-key/reveal", null);

    private static Task<HttpResponseMessage> PutKeyAsync(HttpClient client, Guid id, string? licenseKey, uint rowVersion) =>
        client.PutAsJsonAsync($"{Url}/{id}/license-key", new { licenseKey, rowVersion });

    private static async Task<string> RevealedKeyAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await ReadObjectAsync(response))["licenseKey"]!.GetValue<string>();
    }

    private string Decrypt(Asset asset)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ILicenseKeyProtector>().Unprotect(asset.Id, asset.LicenseKeyEncrypted!);
    }

    [Fact]
    public async Task New_key_is_stored_encrypted_and_never_returned()
    {
        var response = await _staff.PostAsJsonAsync(Url, NewAsset(), ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var text = await response.Content.ReadAsStringAsync();
        text.Should().NotContain(Secret);
        var created = JsonNode.Parse(text)!.AsObject();
        created["hasLicenseKey"]!.GetValue<bool>().Should().BeTrue();
        created.ContainsKey("licenseKey").Should().BeFalse();

        var stored = await StoredAsync(IdOf(created));
        stored.LicenseKeyEncrypted.Should().NotBeNullOrEmpty().And.NotContain(Secret);
        Decrypt(stored).Should().Be(Secret);
    }

    [Fact]
    public async Task During_the_move_new_keys_are_also_kept_in_the_old_column()
    {
        var created = await CreateAsync();

        (await StoredAsync(IdOf(created))).LicenseKey.Should().Be(Secret);
    }

    [Fact]
    public async Task After_the_move_new_keys_are_only_stored_encrypted()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("LicenseKeys:KeepPlaintextCopy", "false"));
        var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var token = (await (await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = (await factory.CreateUserAsync(UserRole.Staff)).Username, password = ApiFactory.DefaultPassword }))
            .ReadJsonAsync<ItAsset.Api.Modules.Auth.AuthResponse>()).AccessToken;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var created = await ReadObjectAsync(await client.PostAsJsonAsync(Url, NewAsset(), ApiJson.Options));
        var id = IdOf(created);
        var stored = await StoredAsync(id);
        stored.LicenseKey.Should().BeNull();
        Decrypt(stored).Should().Be(Secret);

        (await PutKeyAsync(client, id, NewSecret, VersionOf(created))).StatusCode.Should().Be(HttpStatusCode.OK);
        var changed = await StoredAsync(id);
        changed.LicenseKey.Should().BeNull();
        Decrypt(changed).Should().Be(NewSecret);
    }

    [Fact]
    public async Task Asset_without_a_key_reports_none()
    {
        var created = await CreateAsync(licenseKey: null);

        created["hasLicenseKey"]!.GetValue<bool>().Should().BeFalse();
        (await RevealAsync(_staff, IdOf(created))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Reading_an_asset_never_returns_the_key()
    {
        var created = await CreateAsync();
        var id = IdOf(created);
        var code = created["assetCode"]!.GetValue<string>();

        foreach (var path in new[] { $"{Url}/{id}", $"{Url}/by-code/{code}", Url })
        {
            var text = await (await _staff.GetAsync(path)).Content.ReadAsStringAsync();
            text.Should().NotContain(Secret).And.NotContain("licenseKeyEncrypted").And.NotContain("\"licenseKey\"");
        }
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Staff)]
    public async Task Admin_and_staff_can_reveal_the_key_and_it_is_audited(UserRole role)
    {
        var id = IdOf(await CreateAsync());
        var user = await factory.CreateUserAsync(role);
        var client = await factory.CreateClientForAsync(user);

        var response = await RevealAsync(client, id);

        (await RevealedKeyAsync(response)).Should().Be(Secret);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var entityId = id.ToString();
        var audit = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking()
            .Single(a => a.Action == AuditAction.LicenseKeyReveal && a.EntityId == entityId));
        audit.UserId.Should().Be(user.Id);
        audit.EntityType.Should().Be(nameof(Asset));
        (audit.Before + audit.After).Should().NotContain(Secret);
    }

    [Fact]
    public async Task General_user_cannot_reveal_or_change_the_key()
    {
        var created = await CreateAsync();
        var user = await factory.CreateClientAsAsync(UserRole.User);

        (await RevealAsync(user, IdOf(created))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PutKeyAsync(user, IdOf(created), NewSecret, VersionOf(created))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.QueryAsync(db => db.AuditLogs.Count(a => a.Action == AuditAction.LicenseKeyReveal))).Should().Be(0);
    }

    [Fact]
    public async Task Anonymous_caller_cannot_reveal_the_key()
    {
        var id = IdOf(await CreateAsync());

        (await RevealAsync(factory.CreateApiClient(), id)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Key_from_before_encryption_can_still_be_revealed()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.LicenseKey = Secret);

        var detail = await ReadObjectAsync(await _staff.GetAsync($"{Url}/{asset.Id}"));

        detail["hasLicenseKey"]!.GetValue<bool>().Should().BeTrue();
        (await RevealedKeyAsync(await RevealAsync(_staff, asset.Id))).Should().Be(Secret);
    }

    [Fact]
    public async Task Key_can_be_replaced_and_cleared_on_its_own()
    {
        var created = await CreateAsync();
        var id = IdOf(created);

        var replaced = await PutKeyAsync(_staff, id, $"  {NewSecret} ", VersionOf(created));
        replaced.StatusCode.Should().Be(HttpStatusCode.OK);
        (await replaced.Content.ReadAsStringAsync()).Should().NotContain(NewSecret);
        (await RevealedKeyAsync(await RevealAsync(_staff, id))).Should().Be(NewSecret);

        var cleared = await PutKeyAsync(_staff, id, null, VersionOf(await ReadObjectAsync(replaced)));
        cleared.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadObjectAsync(cleared))["hasLicenseKey"]!.GetValue<bool>().Should().BeFalse();
        var stored = await StoredAsync(id);
        stored.LicenseKey.Should().BeNull();
        stored.LicenseKeyEncrypted.Should().BeNull();
    }

    [Fact]
    public async Task Changing_the_key_writes_only_masked_values_to_the_audit_log()
    {
        var created = await CreateAsync();
        var id = IdOf(created);

        await PutKeyAsync(_staff, id, NewSecret, VersionOf(created));

        var entityId = id.ToString();
        var rows = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Where(a => a.EntityId == entityId).ToList());
        rows.Should().Contain(a => a.Action == AuditAction.Update);
        foreach (var row in rows)
        {
            var text = row.Before + row.After;
            text.Should().NotContain(Secret).And.NotContain(NewSecret).And.NotContain("v1.1.");
        }

        var update = rows.Single(a => a.Action == AuditAction.Update);
        JsonNode.Parse(update.After!)!["licenseKeyEncrypted"]!.GetValue<string>().Should().Be("***");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_key_is_refused_so_clearing_must_be_explicit(string blank)
    {
        var created = await CreateAsync();

        var response = await PutKeyAsync(_staff, IdOf(created), blank, VersionOf(created));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("licenseKey");
        (await RevealedKeyAsync(await RevealAsync(_staff, IdOf(created)))).Should().Be(Secret);
    }

    [Fact]
    public async Task Too_long_key_is_refused()
    {
        var created = await CreateAsync();

        var response = await PutKeyAsync(_staff, IdOf(created), new string('k', AssetRules.MaxLicenseKeyLength + 1), VersionOf(created));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Stale_version_cannot_change_the_key()
    {
        var created = await CreateAsync();
        var id = IdOf(created);
        (await PutKeyAsync(_staff, id, NewSecret, VersionOf(created))).StatusCode.Should().Be(HttpStatusCode.OK);

        (await PutKeyAsync(_staff, id, "ZZZZZ-ZZZZZ", VersionOf(created))).StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await RevealedKeyAsync(await RevealAsync(_staff, id))).Should().Be(NewSecret);
    }

    [Fact]
    public async Task Key_of_a_disposed_asset_cannot_be_changed()
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.Status = AssetStatus.Disposed);
        var version = await factory.QueryAsync(db => db.Assets.AsNoTracking().Single(a => a.Id == asset.Id).RowVersion);

        (await PutKeyAsync(_staff, asset.Id, NewSecret, version)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Editing_the_asset_cannot_change_the_key()
    {
        var created = await CreateAsync();
        var id = IdOf(created);
        created["licenseKey"] = NewSecret;
        created["brand"] = "Adobe";

        (await _staff.PutAsJsonAsync($"{Url}/{id}", created)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await RevealedKeyAsync(await RevealAsync(_staff, id))).Should().Be(Secret);
    }

    private async Task<JsonObject> CreateFromQrAsync(string qrText, string? licenseKey = null, string? spec = null)
    {
        var response = await _staff.PostAsJsonAsync(Url, NewAsset(licenseKey) with { QrRaw = qrText, Spec = spec }, ApiJson.Options);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await ReadObjectAsync(response);
    }

    private static string Sticker(string licenseKey) => $"ยี่ห้อ/รุ่น: Microsoft Office\nLicense Key: {licenseKey}\nหมายเลขเครื่อง : OFFICE-1";

    private async Task AuditShouldNotContainAsync(Guid id, params string[] secrets)
    {
        var entityId = id.ToString();
        var rows = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Where(a => a.EntityId == entityId).ToList());
        rows.Should().NotBeEmpty();
        foreach (var secret in secrets)
        {
            rows.Should().NotContain(a => (a.Before + a.After).Contains(secret));
        }
    }

    [Fact]
    public async Task Reading_a_sticker_never_returns_its_license_key()
    {
        var response = await _staff.PostAsJsonAsync($"{Url}/parse-qr", new { text = Sticker(Secret) });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync();
        text.Should().NotContain(Secret);
        var body = JsonNode.Parse(text)!;
        body["parsed"]!["hasLicenseKey"]!.GetValue<bool>().Should().BeTrue();
        body["parsed"]!["specExtras"].Should().BeNull();
        body["redactedText"]!.GetValue<string>().Should().Be(Sticker("***"));
    }

    [Fact]
    public async Task Sticker_without_a_key_is_returned_as_it_is()
    {
        const string sticker = "ยี่ห้อ/รุ่น: HP ProDesk\nหมายเลขเครื่อง : ABC";

        var body = JsonNode.Parse(await (await _staff.PostAsJsonAsync($"{Url}/parse-qr", new { text = sticker })).Content.ReadAsStringAsync())!;

        body["parsed"]!["hasLicenseKey"]!.GetValue<bool>().Should().BeFalse();
        body["redactedText"]!.GetValue<string>().Should().Be(sticker);
    }

    [Fact]
    public async Task Key_on_a_scanned_sticker_is_encrypted_and_masked_everywhere()
    {
        var created = await CreateFromQrAsync(Sticker(Secret));
        var id = IdOf(created);

        created["hasLicenseKey"]!.GetValue<bool>().Should().BeTrue();
        created.ToJsonString().Should().NotContain(Secret);
        var stored = await StoredAsync(id);
        stored.QrRaw.Should().Be(Sticker("***"));
        Decrypt(stored).Should().Be(Secret);
        await AuditShouldNotContainAsync(id, Secret);
        (await RevealedKeyAsync(await RevealAsync(_staff, id))).Should().Be(Secret);
    }

    [Fact]
    public async Task Typed_key_wins_and_the_sticker_key_is_still_masked()
    {
        var created = await CreateFromQrAsync(Sticker("STICKER-KEY-1"), licenseKey: Secret);
        var id = IdOf(created);

        (await RevealedKeyAsync(await RevealAsync(_staff, id))).Should().Be(Secret);
        (await StoredAsync(id)).QrRaw.Should().Be(Sticker("***"));
        await AuditShouldNotContainAsync(id, Secret, "STICKER-KEY-1");
    }

    [Fact]
    public async Task Key_written_into_the_specification_is_masked()
    {
        var created = await CreateFromQrAsync("หมายเลขเครื่อง : A1", licenseKey: Secret, spec: $"Product Key: OTHER-KEY-9\nติดตั้งแล้ว {Secret.ToLowerInvariant()}");
        var id = IdOf(created);

        (await StoredAsync(id)).Spec.Should().Be("Product Key: ***\nติดตั้งแล้ว ***");
        await AuditShouldNotContainAsync(id, "OTHER-KEY-9", Secret, Secret.ToLowerInvariant());
    }

    [Fact]
    public async Task Editing_the_asset_masks_keys_without_changing_the_stored_key()
    {
        var created = await CreateAsync();
        var id = IdOf(created);
        created["spec"] = $"เดิม {Secret}\nLicense: NEW-LICENSE-1";
        created["qrRaw"] = Sticker("NEW-LICENSE-2");

        var response = await _staff.PutAsJsonAsync($"{Url}/{id}", created);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var stored = await StoredAsync(id);
        stored.Spec.Should().Be("เดิม ***\nLicense: ***");
        stored.QrRaw.Should().Be(Sticker("***"));
        Decrypt(stored).Should().Be(Secret);
        await AuditShouldNotContainAsync(id, Secret, "NEW-LICENSE-1", "NEW-LICENSE-2");
    }

    [Fact]
    public async Task Too_long_key_on_a_sticker_is_refused()
    {
        var response = await _staff.PostAsJsonAsync(
            Url,
            NewAsset(null) with { QrRaw = $"License Key: {new string('k', AssetRules.MaxLicenseKeyLength + 1)}" },
            ApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("licenseKey");
    }

    [Fact]
    public async Task Parallel_sticker_reads_never_return_a_key()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(i => _staff.PostAsJsonAsync($"{Url}/parse-qr", new { text = Sticker($"PARALLEL-KEY-{i}") })));

        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            (await response.Content.ReadAsStringAsync()).Should().NotContain("PARALLEL-KEY");
        }
    }

    [Fact]
    public async Task Only_one_of_several_parallel_key_changes_wins()
    {
        var created = await CreateAsync();
        var id = IdOf(created);
        var version = VersionOf(created);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => PutKeyAsync(_staff, id, $"KEY-{i}-PARALLEL", version)));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        results.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(5);
        var winner = Array.FindIndex(results, r => r.StatusCode == HttpStatusCode.OK);
        (await RevealedKeyAsync(await RevealAsync(_staff, id))).Should().Be($"KEY-{winner}-PARALLEL");
    }

    [Fact]
    public async Task Every_parallel_reveal_is_audited()
    {
        var id = IdOf(await CreateAsync());

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RevealAsync(_staff, id)));

        foreach (var result in results)
        {
            (await RevealedKeyAsync(result)).Should().Be(Secret);
        }

        (await factory.QueryAsync(db => db.AuditLogs.Count(a => a.Action == AuditAction.LicenseKeyReveal))).Should().Be(8);
    }
}
