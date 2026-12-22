using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Attachments;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Attachments;

[Collection(ApiCollection.Name)]
public class AttachmentsTests(ApiFactory factory) : IAsyncLifetime
{
    // The smallest valid PNG and PDF headers are enough: the type is decided by the first bytes.
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Pdf = "%PDF-1.7\n%test\n"u8.ToArray();

    private HttpClient _staff = null!;
    private Asset _asset = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _staff = await factory.CreateClientAsAsync(UserRole.Staff);
        _asset = await factory.Data.CreateAssetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static string Url(Guid assetId) => $"/api/v1/assets/{assetId}/attachments";

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid assetId, byte[] bytes, string fileName, string contentType = "application/octet-stream")
    {
        using var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(part, "file", fileName);
        return await client.PostAsync(Url(assetId), content);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
    }

    [Fact]
    public async Task Staff_upload_a_photo_list_it_and_download_the_same_bytes()
    {
        var created = await JsonAsync(await UploadAsync(_staff, _asset.Id, Png, "front.png", "image/png"), HttpStatusCode.Created);

        ((string)created["fileName"]!).Should().Be("front.png");
        ((string)created["contentType"]!).Should().Be("image/png");
        ((long)created["sizeBytes"]!).Should().Be(Png.Length);
        var id = (string)created["id"]!;

        var list = JsonNode.Parse(await _staff.GetStringAsync(Url(_asset.Id)))!.AsArray();
        list.Select(a => (string)a!["id"]!).Should().Equal(id);

        var download = await _staff.GetAsync($"{Url(_asset.Id)}/{id}");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        download.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
        (await download.Content.ReadAsByteArrayAsync()).Should().Equal(Png);

        (await factory.QueryAsync(db => db.AuditLogs.Count(a => a.EntityType == nameof(AssetAttachment) && a.Action == AuditAction.Create)))
            .Should().Be(1);
    }

    [Fact]
    public async Task A_pdf_document_is_accepted_and_offered_as_a_download()
    {
        var created = await JsonAsync(await UploadAsync(_staff, _asset.Id, Pdf, "ใบรับประกัน.pdf"), HttpStatusCode.Created);

        var download = await _staff.GetAsync($"{Url(_asset.Id)}/{(string)created["id"]!}");

        download.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        download.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
    }

    [Fact]
    public async Task A_file_is_judged_by_its_content_not_its_name()
    {
        var response = await UploadAsync(_staff, _asset.Id, "<html><script>alert(1)</script></html>"u8.ToArray(), "photo.png", "image/png");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("file");
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_refused()
    {
        var big = new byte[AttachmentsService.MaxFileBytes + 1];
        Png.CopyTo(big, 0);

        var response = await UploadAsync(_staff, _asset.Id, big, "big.png");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Errors.Should().ContainKey("file");
    }

    [Fact]
    public async Task The_name_a_client_sends_never_becomes_a_path()
    {
        var created = await JsonAsync(await UploadAsync(_staff, _asset.Id, Png, "../../../etc/evil.png"), HttpStatusCode.Created);

        ((string)created["fileName"]!).Should().Be("evil.png");
    }

    [Fact]
    public async Task Staff_delete_an_attachment_and_its_file()
    {
        var id = (string)(await JsonAsync(await UploadAsync(_staff, _asset.Id, Png, "a.png"), HttpStatusCode.Created))["id"]!;
        (await factory.QueryAsync(db => db.AttachmentContents.Count())).Should().Be(1);

        (await _staff.DeleteAsync($"{Url(_asset.Id)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        JsonNode.Parse(await _staff.GetStringAsync(Url(_asset.Id)))!.AsArray().Should().BeEmpty();
        (await _staff.GetAsync($"{Url(_asset.Id)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await factory.QueryAsync(db => db.AttachmentContents.Count())).Should().Be(0);
        (await factory.QueryAsync(db => db.AuditLogs.Count(a => a.EntityType == nameof(AssetAttachment) && a.Action == AuditAction.Delete)))
            .Should().Be(1);
    }

    [Fact]
    public async Task An_attachment_is_only_found_under_its_own_asset()
    {
        var other = await factory.Data.CreateAssetAsync(a => a.SerialNumber = "OTHER-1");
        var id = (string)(await JsonAsync(await UploadAsync(_staff, _asset.Id, Png, "a.png"), HttpStatusCode.Created))["id"]!;

        (await _staff.GetAsync($"{Url(other.Id)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _staff.DeleteAsync($"{Url(other.Id)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_holder_can_see_and_download_but_not_upload_and_others_see_nothing()
    {
        var holder = await factory.CreateUserAsync(UserRole.User);
        await factory.ExecuteAsync(db => db.Assets.Where(a => a.Id == _asset.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.HolderUserId, holder.Id).SetProperty(a => a.Status, AssetStatus.InUse)));
        var id = (string)(await JsonAsync(await UploadAsync(_staff, _asset.Id, Pdf, "manual.pdf"), HttpStatusCode.Created))["id"]!;
        var holderClient = await factory.CreateClientForAsync(holder);
        var stranger = await factory.CreateClientAsAsync(UserRole.User);
        var mine = $"/api/v1/me/assets/by-code/{_asset.AssetCode}/attachments";

        JsonNode.Parse(await holderClient.GetStringAsync(mine))!.AsArray().Should().HaveCount(1);
        (await (await holderClient.GetAsync($"{mine}/{id}")).Content.ReadAsByteArrayAsync()).Should().Equal(Pdf);
        (await UploadAsync(holderClient, _asset.Id, Png, "x.png")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await stranger.GetAsync(mine)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.GetAsync($"{mine}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_bytes_are_kept_in_the_database_and_never_in_the_audit_log()
    {
        var id = Guid.Parse((string)(await JsonAsync(await UploadAsync(_staff, _asset.Id, Png, "a.png"), HttpStatusCode.Created))["id"]!);

        (await factory.QueryAsync(db => db.AttachmentContents.Single(c => c.AttachmentId == id).Data)).Should().Equal(Png);
        (await factory.QueryAsync(db => db.AuditLogs.Any(a => a.EntityType == nameof(AttachmentContent)))).Should().BeFalse();
    }

    [Fact]
    public async Task Files_from_the_old_folder_move_into_the_database_once()
    {
        var found = new AssetAttachment { AssetId = _asset.Id, FileName = "old.png", ContentType = "image/png", SizeBytes = Png.Length };
        found.StorageKey = $"ab/{found.Id:N}";
        var missing = new AssetAttachment { AssetId = _asset.Id, FileName = "lost.png", ContentType = "image/png", SizeBytes = 9, StorageKey = "ab/lost" };
        var path = Path.Combine(factory.AttachmentsRoot, "ab", $"{found.Id:N}");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, Png);
        await factory.ExecuteAsync(async db =>
        {
            db.AddRange(found, missing);
            await db.SaveChangesAsync();
        });

        await ImportAsync();
        await ImportAsync();

        (await (await _staff.GetAsync($"{Url(_asset.Id)}/{found.Id}")).Content.ReadAsByteArrayAsync()).Should().Equal(Png);
        (await _staff.GetAsync($"{Url(_asset.Id)}/{missing.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await factory.QueryAsync(db => db.AssetAttachments.Where(a => a.StorageKey != null).Select(a => a.Id).ToList()))
            .Should().Equal(missing.Id);
        File.Exists(path).Should().BeTrue("the old folder is left as it was");
    }

    private async Task ImportAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LegacyAttachmentImporter>().RunAsync();
    }

    [Fact]
    public async Task A_disposed_asset_takes_no_new_attachments()
    {
        await factory.ExecuteAsync(db => db.Assets.Where(a => a.Id == _asset.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AssetStatus.Disposed)));

        (await UploadAsync(_staff, _asset.Id, Png, "a.png")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
