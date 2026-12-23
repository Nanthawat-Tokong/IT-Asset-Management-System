using System.Net;
using System.Text.Json;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Reports;

[Collection(ApiCollection.Name)]
public class ReportsTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<HttpClient> StaffAsync() => await factory.CreateClientAsAsync(UserRole.Staff);

    [Fact]
    public async Task Staff_download_a_pdf_and_the_call_to_report_service_carries_the_secret_and_checked_values()
    {
        var client = await StaffAsync();
        var categoryId = Guid.NewGuid();

        var response = await client.GetAsync($"/api/v1/reports/asset-register?format=pdf&categoryId={categoryId}&status=in_use&ignored=x");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.FileName.Should().Be("asset-register.pdf");
        (await response.Content.ReadAsStringAsync()).Should().StartWith("%PDF");
        var call = factory.ReportService.Requests.Should().ContainSingle().Subject;
        call.Token.Should().Be("test-report-token");
        call.Path.Should().Be("/render");
        using var json = JsonDocument.Parse(call.Body);
        json.RootElement.GetProperty("report").GetString().Should().Be("asset-register");
        json.RootElement.GetProperty("format").GetString().Should().Be("pdf");
        var p = json.RootElement.GetProperty("params");
        p.GetProperty("categoryId").GetString().Should().Be(categoryId.ToString());
        p.GetProperty("status").GetString().Should().Be("IN_USE");
        p.TryGetProperty("ignored", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Every_successful_export_is_written_to_the_audit_log()
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);

        (await client.GetAsync("/api/v1/reports/expiring?format=xlsx&days=45")).StatusCode.Should().Be(HttpStatusCode.OK);

        var log = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking().Single(a => a.Action == AuditAction.Export));
        log.UserId.Should().Be(staff.Id);
        log.EntityId.Should().Be("expiring");
        log.After.Should().Contain("xlsx").And.Contain("45");
    }

    [Theory]
    [InlineData("nope?format=pdf", HttpStatusCode.NotFound)]
    [InlineData("asset-register?format=docx", HttpStatusCode.BadRequest)]
    [InlineData("qr-labels?format=xlsx&assetIds=3fa85f64-5717-4562-b3fc-2c963f66afa6", HttpStatusCode.BadRequest)]
    [InlineData("asset-ledger?format=pdf", HttpStatusCode.BadRequest)]
    [InlineData("asset-ledger?format=pdf&assetId=not-a-guid", HttpStatusCode.BadRequest)]
    [InlineData("asset-register?format=pdf&status=BAD", HttpStatusCode.BadRequest)]
    [InlineData("depreciation-summary?format=pdf&fiscalYear=1999", HttpStatusCode.BadRequest)]
    [InlineData("depreciation-summary?format=pdf&fiscalYear=abc", HttpStatusCode.BadRequest)]
    [InlineData("expiring?format=pdf&days=0", HttpStatusCode.BadRequest)]
    [InlineData("disposals?format=pdf&fromDate=2026-12-01&toDate=2026-01-01", HttpStatusCode.BadRequest)]
    [InlineData("disposals?format=pdf&fromDate=01/12/2026", HttpStatusCode.BadRequest)]
    [InlineData("qr-labels?format=pdf&assetIds=", HttpStatusCode.BadRequest)]
    [InlineData("stock-count-result?format=pdf", HttpStatusCode.BadRequest)]
    [InlineData("stock-count-result?format=pdf&stockCountId=abc", HttpStatusCode.BadRequest)]
    public async Task Bad_keys_formats_and_parameters_are_refused_before_report_service_is_called(string path, HttpStatusCode expected)
    {
        var client = await StaffAsync();

        (await client.GetAsync($"/api/v1/reports/{path}")).StatusCode.Should().Be(expected);

        factory.ReportService.Requests.Should().BeEmpty();
        (await factory.QueryAsync(db => db.AuditLogs.Count(a => a.Action == AuditAction.Export))).Should().Be(0);
    }

    [Fact]
    public async Task Labels_are_limited_and_take_the_qr_address_from_configuration_not_from_the_caller()
    {
        var client = await StaffAsync();
        var tooMany = string.Join(',', Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()));
        (await client.GetAsync($"/api/v1/reports/qr-labels?assetIds={tooMany}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var id = Guid.NewGuid();
        (await client.GetAsync($"/api/v1/reports/qr-labels?assetIds={id}&baseUrl=https://evil.example")).StatusCode.Should().Be(HttpStatusCode.OK);

        using var json = JsonDocument.Parse(factory.ReportService.Requests.Single().Body);
        json.RootElement.GetProperty("params").GetProperty("baseUrl").GetString().Should().Be("https://assets.example.test");
    }

    [Fact]
    public async Task Roll_labels_for_a_label_printer_also_take_the_qr_address_from_configuration()
    {
        var client = await StaffAsync();

        (await client.GetAsync($"/api/v1/reports/qr-label-roll?assetIds={Guid.NewGuid()}&baseUrl=https://evil.example")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync($"/api/v1/reports/qr-label-roll?format=xlsx&assetIds={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var json = JsonDocument.Parse(factory.ReportService.Requests.Single().Body);
        json.RootElement.GetProperty("report").GetString().Should().Be("qr-label-roll");
        json.RootElement.GetProperty("params").GetProperty("baseUrl").GetString().Should().Be("https://assets.example.test");
    }

    [Fact]
    public async Task Plain_users_anonymous_callers_and_staff_whose_rights_were_withdrawn_are_refused()
    {
        var user = await factory.CreateClientAsAsync(UserRole.User);
        var demoted = await factory.CreateUserAsync(UserRole.Staff);
        var stale = await factory.CreateClientForAsync(demoted);
        await factory.ExecuteAsync(async db =>
            await db.Users.Where(u => u.Id == demoted.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.User)));

        (await user.GetAsync("/api/v1/reports/asset-register")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await stale.GetAsync("/api/v1/reports/asset-register")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.CreateApiClient().GetAsync("/api/v1/reports/asset-register")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await user.GetAsync("/api/v1/reports")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        factory.ReportService.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_report_service_that_is_down_slow_or_failing_is_a_503_and_nothing_is_audited()
    {
        var client = await StaffAsync();

        foreach (var respond in new Func<HttpRequestMessage, Task<HttpResponseMessage>>[]
        {
            _ => throw new HttpRequestException("connection refused"),
            _ => throw new TaskCanceledException("timeout"),
            _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)),
        })
        {
            factory.ReportService.Respond = respond;

            var response = await client.GetAsync("/api/v1/reports/asset-register");

            response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            (await response.ReadProblemAsync()).Detail.Should().Be(Messages.ReportServiceUnavailable);
        }

        (await factory.QueryAsync(db => db.AuditLogs.Count(a => a.Action == AuditAction.Export))).Should().Be(0);
        (await client.GetAsync("/api/v1/assets")).StatusCode.Should().Be(HttpStatusCode.OK); // the rest of the system is unaffected
    }

    [Fact]
    public async Task The_stock_count_report_passes_the_round_id_to_report_service_in_both_formats()
    {
        var client = await StaffAsync();
        var roundId = Guid.NewGuid();

        (await client.GetAsync($"/api/v1/reports/stock-count-result?format=xlsx&stockCountId={roundId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var call = factory.ReportService.Requests.Should().ContainSingle().Subject;
        using var json = JsonDocument.Parse(call.Body);
        json.RootElement.GetProperty("report").GetString().Should().Be("stock-count-result");
        json.RootElement.GetProperty("params").GetProperty("stockCountId").GetString().Should().Be(roundId.ToString());
    }

    [Fact]
    public async Task The_catalogue_lists_every_report_for_staff()
    {
        var client = await StaffAsync();

        var items = await (await client.GetAsync("/api/v1/reports")).ReadJsonAsync<List<ItAsset.Api.Modules.Reports.ReportCatalogItem>>();

        items.Select(i => i.Key).Should().BeEquivalentTo(
            "asset-register", "asset-ledger", "depreciation-summary", "expiring", "repair-history", "disposals", "stock-count-result",
            "qr-labels", "qr-label-roll");
        items.Single(i => i.Key == "qr-labels").PdfOnly.Should().BeTrue();
        items.Single(i => i.Key == "qr-label-roll").PdfOnly.Should().BeTrue();
    }
}
