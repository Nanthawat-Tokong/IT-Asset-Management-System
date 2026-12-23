using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Modules.MasterData.Contracts;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;

namespace ItAsset.Api.Tests.MasterData;

[Collection(ApiCollection.Name)]
public class ContractAttachmentsTests(ApiFactory factory) : IAsyncLifetime
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Pdf = "%PDF-1.7\n%test\n"u8.ToArray();

    private HttpClient _staff = null!;
    private Contract _contract = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _staff = await factory.CreateClientAsAsync(UserRole.Staff);
        var vendor = await factory.Data.CreateVendorAsync();
        _contract = await factory.Data.CreateContractAsync(vendor.Id);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static string Url(Guid contractId) => $"/api/v1/contracts/{contractId}/attachments";

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid contractId, byte[] bytes, string fileName)
    {
        using var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(part, "file", fileName);
        return await client.PostAsync(Url(contractId), content);
    }

    private static async Task<JsonObject> CreatedAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
    }

    [Fact]
    public async Task Staff_attach_the_signed_contract_list_it_and_download_the_same_bytes()
    {
        var created = await CreatedAsync(await UploadAsync(_staff, _contract.Id, Pdf, "สัญญาเช่า 038-2568.pdf"));
        ((string)created["fileName"]!).Should().Be("สัญญาเช่า 038-2568.pdf");
        ((string)created["contentType"]!).Should().Be("application/pdf");
        var id = (string)created["id"]!;

        var list = JsonNode.Parse(await _staff.GetStringAsync(Url(_contract.Id)))!.AsArray();
        list.Select(a => (string)a!["id"]!).Should().Equal(id);

        var download = await _staff.GetAsync($"{Url(_contract.Id)}/{id}");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        download.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        download.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
        (await download.Content.ReadAsByteArrayAsync()).Should().Equal(Pdf);

        (await factory.QueryAsync(db => db.AuditLogs.Count(a => a.EntityType == nameof(ContractAttachment) && a.Action == AuditAction.Create)))
            .Should().Be(1);
    }

    [Fact]
    public async Task A_scanned_page_as_a_photo_is_accepted()
    {
        var created = await CreatedAsync(await UploadAsync(_staff, _contract.Id, Png, "หน้า1.png"));
        ((string)created["contentType"]!).Should().Be("image/png");
    }

    [Fact]
    public async Task Other_file_types_are_refused()
    {
        var response = await UploadAsync(_staff, _contract.Id, "MZ not a document"u8.ToArray(), "setup.pdf");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_file_of_another_contract_is_not_found_and_delete_removes_it()
    {
        var other = await factory.Data.CreateContractAsync(_contract.VendorId, "C-002/2568");
        var id = (string)(await CreatedAsync(await UploadAsync(_staff, _contract.Id, Pdf, "a.pdf")))["id"]!;

        (await _staff.GetAsync($"{Url(other.Id)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _staff.DeleteAsync($"{Url(other.Id)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await _staff.DeleteAsync($"{Url(_contract.Id)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        JsonNode.Parse(await _staff.GetStringAsync(Url(_contract.Id)))!.AsArray().Should().BeEmpty();
        (await factory.QueryAsync(db => db.ContractAttachmentContents.Count())).Should().Be(0);
    }

    [Fact]
    public async Task Deleting_a_contract_also_deletes_its_files()
    {
        await CreatedAsync(await UploadAsync(_staff, _contract.Id, Pdf, "a.pdf"));

        (await _staff.DeleteAsync($"/api/v1/contracts/{_contract.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await factory.QueryAsync(db => db.ContractAttachments.Count())).Should().Be(0);
        (await factory.QueryAsync(db => db.ContractAttachmentContents.Count())).Should().Be(0);
    }

    [Fact]
    public async Task An_unknown_contract_is_not_found()
    {
        (await _staff.GetAsync(Url(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await UploadAsync(_staff, Guid.NewGuid(), Pdf, "a.pdf")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_general_user_cannot_see_or_attach_contract_files()
    {
        var client = await factory.CreateClientAsAsync(UserRole.User);

        (await client.GetAsync(Url(_contract.Id))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await UploadAsync(client, _contract.Id, Pdf, "a.pdf")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
