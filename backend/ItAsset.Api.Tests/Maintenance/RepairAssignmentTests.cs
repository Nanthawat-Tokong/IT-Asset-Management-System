using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Modules.Maintenance;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.Users;
using ItAsset.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Tests.Maintenance;

/// <summary>
/// IT staff do the repairs; admins hand jobs out but never repair. A job can be given to a staff member,
/// handed to another, and the person who reported it hears when it is fixed.
/// </summary>
[Collection(ApiCollection.Name)]
public class RepairAssignmentTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<MaintenanceRecord> OpenJobAsync(User reporter, MaintenanceStatus status = MaintenanceStatus.Open)
    {
        var asset = await factory.Data.CreateAssetAsync(a => a.AssetCode = "IT-000777");
        var record = new MaintenanceRecord
        {
            AssetId = asset.Id,
            Kind = MaintenanceKind.Repair,
            Symptom = "จอไม่ติด",
            Status = status,
            ReportedBy = reporter.Id,
            ReportedAt = factory.Clock.GetUtcNow(),
        };
        await factory.ExecuteAsync(async db =>
        {
            db.MaintenanceRecords.Add(record);
            await db.SaveChangesAsync();
        });
        return record;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid id, string action, object? body = null) =>
        client.PostAsJsonAsync($"/api/v1/maintenance/{id}/{action}", body ?? new { }, ApiJson.Options);

    private Task<MaintenanceRecord> RecordAsync(Guid id) =>
        factory.QueryAsync(db => db.MaintenanceRecords.AsNoTracking().Single(m => m.Id == id));

    private Task<List<Notification>> NotificationsOfAsync(Guid userId) =>
        factory.QueryAsync(db => db.Notifications.AsNoTracking().Where(n => n.UserId == userId).ToList());

    [Fact]
    public async Task An_admin_assigns_a_job_to_a_staff_member_who_is_told_about_it()
    {
        var reporter = await factory.CreateUserAsync(UserRole.User);
        var job = await OpenJobAsync(reporter);
        var technician = await factory.CreateUserAsync(UserRole.Staff, fullName: "สมชาย ช่างไอที");
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await PostAsync(admin, job.Id, "assign", new { assigneeId = technician.Id });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        ((string)body["assignedToName"]!).Should().Be("สมชาย ช่างไอที");
        ((string)body["assignedToId"]!).Should().Be(technician.Id.ToString());
        var stored = await RecordAsync(job.Id);
        stored.AssignedTo.Should().Be(technician.Id);
        stored.Status.Should().Be(MaintenanceStatus.Open);
        var note = (await NotificationsOfAsync(technician.Id)).Should().ContainSingle().Subject;
        note.Type.Should().Be(NotificationType.RepairAssigned);
        note.Message.Should().Contain("IT-000777").And.Contain("จอไม่ติด");
        note.Link.Should().Be("/maintenance?mine=true");
    }

    [Fact]
    public async Task A_job_can_be_handed_to_another_staff_member_and_the_change_is_audited()
    {
        var reporter = await factory.CreateUserAsync(UserRole.Staff);
        var job = await OpenJobAsync(reporter, MaintenanceStatus.InProgress);
        var first = await factory.CreateUserAsync(UserRole.Staff);
        var second = await factory.CreateUserAsync(UserRole.Staff);
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        (await PostAsync(admin, job.Id, "assign", new { assigneeId = first.Id })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PostAsync(admin, job.Id, "assign", new { assigneeId = second.Id })).StatusCode.Should().Be(HttpStatusCode.OK);

        (await RecordAsync(job.Id)).AssignedTo.Should().Be(second.Id);
        var audits = await factory.QueryAsync(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == job.Id.ToString() && a.Action == AuditAction.Update).ToList());
        audits.Should().HaveCount(2);
        audits.Should().OnlyContain(a => a.After!.Contains("\"assignedTo\""));
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.User)]
    public async Task Only_an_active_staff_member_can_be_given_a_job(UserRole role)
    {
        var reporter = await factory.CreateUserAsync(UserRole.Staff);
        var job = await OpenJobAsync(reporter);
        var notStaff = await factory.CreateUserAsync(role);
        var inactive = await factory.CreateUserAsync(UserRole.Staff, isActive: false);
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        foreach (var id in new[] { notStaff.Id, inactive.Id, Guid.NewGuid() })
        {
            var response = await PostAsync(admin, job.Id, "assign", new { assigneeId = id });
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.ReadProblemAsync()).Errors.Should().ContainKey("assigneeId");
        }

        (await RecordAsync(job.Id)).AssignedTo.Should().BeNull();
    }

    [Theory]
    [InlineData(MaintenanceStatus.Resolved)]
    [InlineData(MaintenanceStatus.Cancelled)]
    public async Task A_closed_job_cannot_be_reassigned(MaintenanceStatus status)
    {
        var reporter = await factory.CreateUserAsync(UserRole.Staff);
        var job = await OpenJobAsync(reporter, status);
        var technician = await factory.CreateUserAsync(UserRole.Staff);
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        (await PostAsync(admin, job.Id, "assign", new { assigneeId = technician.Id })).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Staff_starting_an_unassigned_job_take_it_but_an_admin_starting_it_does_not()
    {
        var reporter = await factory.CreateUserAsync(UserRole.User);
        var byStaff = await OpenJobAsync(reporter);
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        (await PostAsync(await factory.CreateClientForAsync(staff), byStaff.Id, "start")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await RecordAsync(byStaff.Id)).AssignedTo.Should().Be(staff.Id);

        await factory.ResetDatabaseAsync();
        reporter = await factory.CreateUserAsync(UserRole.User);
        var byAdmin = await OpenJobAsync(reporter);
        (await PostAsync(await factory.CreateClientAsAsync(UserRole.Admin), byAdmin.Id, "start")).StatusCode.Should().Be(HttpStatusCode.OK);
        var stored = await RecordAsync(byAdmin.Id);
        stored.Status.Should().Be(MaintenanceStatus.InProgress);
        stored.AssignedTo.Should().BeNull();
    }

    [Fact]
    public async Task Starting_a_job_keeps_the_staff_member_it_was_assigned_to()
    {
        var reporter = await factory.CreateUserAsync(UserRole.User);
        var job = await OpenJobAsync(reporter);
        var technician = await factory.CreateUserAsync(UserRole.Staff);
        var colleague = await factory.CreateUserAsync(UserRole.Staff);
        await PostAsync(await factory.CreateClientAsAsync(UserRole.Admin), job.Id, "assign", new { assigneeId = technician.Id });

        (await PostAsync(await factory.CreateClientForAsync(colleague), job.Id, "start")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await RecordAsync(job.Id)).AssignedTo.Should().Be(technician.Id);
    }

    [Theory]
    [InlineData(UserRole.User, "/me")]
    [InlineData(UserRole.Staff, "/maintenance")]
    public async Task The_reporter_is_told_when_the_repair_is_done(UserRole reporterRole, string link)
    {
        var reporter = await factory.CreateUserAsync(reporterRole);
        var job = await OpenJobAsync(reporter, MaintenanceStatus.InProgress);
        var staff = await factory.CreateClientAsAsync(UserRole.Staff);

        (await PostAsync(staff, job.Id, "resolve", new { resolution = "เปลี่ยนสายจอ" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var note = (await NotificationsOfAsync(reporter.Id)).Should().ContainSingle().Subject;
        note.Type.Should().Be(NotificationType.RepairResolved);
        note.Message.Should().Contain("IT-000777").And.Contain("เปลี่ยนสายจอ");
        note.Link.Should().Be(link);
    }

    [Fact]
    public async Task No_one_is_told_about_what_they_did_themselves()
    {
        var staff = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(staff);
        var job = await OpenJobAsync(staff);

        await PostAsync(client, job.Id, "assign", new { assigneeId = staff.Id });
        await PostAsync(client, job.Id, "start");
        await PostAsync(client, job.Id, "resolve", new { resolution = "เปลี่ยนสายจอ" });

        (await NotificationsOfAsync(staff.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_queue_shows_only_my_jobs_when_asked()
    {
        var reporter = await factory.CreateUserAsync(UserRole.User);
        var mine = await OpenJobAsync(reporter);
        var technician = await factory.CreateUserAsync(UserRole.Staff);
        var client = await factory.CreateClientForAsync(technician);
        await PostAsync(client, mine.Id, "assign", new { assigneeId = technician.Id });
        var other = await factory.Data.CreateAssetAsync();
        await factory.ExecuteAsync(async db =>
        {
            db.MaintenanceRecords.Add(new MaintenanceRecord
            {
                AssetId = other.Id, Kind = MaintenanceKind.Repair, Symptom = "อื่น", Status = MaintenanceStatus.Open,
                ReportedBy = reporter.Id, ReportedAt = factory.Clock.GetUtcNow(),
            });
            await db.SaveChangesAsync();
        });

        var all = JsonNode.Parse(await (await client.GetAsync("/api/v1/maintenance")).Content.ReadAsStringAsync())!;
        var only = JsonNode.Parse(await (await client.GetAsync("/api/v1/maintenance?mine=true")).Content.ReadAsStringAsync())!;

        ((int)all["total"]!).Should().Be(2);
        ((int)only["total"]!).Should().Be(1);
        ((string)only["items"]![0]!["id"]!).Should().Be(mine.Id.ToString());
    }

    [Fact]
    public async Task The_assignee_list_has_active_staff_only_sorted_by_name()
    {
        await factory.CreateUserAsync(UserRole.Staff, fullName: "ข ช่างสอง");
        await factory.CreateUserAsync(UserRole.Staff, fullName: "ก ช่างหนึ่ง");
        await factory.CreateUserAsync(UserRole.Staff, fullName: "ค ลาออก", isActive: false);
        await factory.CreateUserAsync(UserRole.Admin, fullName: "ง ผู้ดูแล");
        await factory.CreateUserAsync(UserRole.User, fullName: "จ ผู้ใช้");
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var list = JsonNode.Parse(await (await admin.GetAsync("/api/v1/maintenance/assignees")).Content.ReadAsStringAsync())!.AsArray();

        list.Select(x => (string)x!["fullName"]!).Where(n => n.Contains(' ') && "กขคงจ".Contains(n[0]))
            .Should().Equal("ก ช่างหนึ่ง", "ข ช่างสอง");
        list.Should().OnlyContain(x => x!["id"] != null);
    }
}
