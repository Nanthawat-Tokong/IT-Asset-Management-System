using System.Text.Json.Nodes;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Infrastructure;

[Collection(ApiCollection.Name)]
public class AuditInterceptorTests(ApiFactory factory) : IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task InScopeAsync(Func<AppDbContext, Task> action)
    {
        using var scope = factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<List<AuditLog>> AuditRowsAsync()
    {
        List<AuditLog> rows = [];
        await InScopeAsync(async db => rows = await db.AuditLogs.AsNoTracking().OrderBy(a => a.Id).ToListAsync());
        return rows;
    }

    private async Task<Department> CreateDepartmentAsync()
    {
        var department = new Department { Code = "IT", Name = "ฝ่ายไอที" };
        await InScopeAsync(async db =>
        {
            db.Departments.Add(department);
            await db.SaveChangesAsync();
        });
        return department;
    }

    private async Task<User> CreateUserAsync()
    {
        var user = new User { Username = "somchai", PasswordHash = "old-hash", FullName = "สมชาย", Role = UserRole.User };
        await InScopeAsync(async db =>
        {
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });
        return user;
    }

    private static void JsonShouldEqual(string? actual, string expected) =>
        JsonNode.DeepEquals(JsonNode.Parse(actual!), JsonNode.Parse(expected)).Should().BeTrue($"actual JSON was {actual}");

    [Fact]
    public async Task Creating_entity_writes_CREATE_audit_with_after_values()
    {
        var department = await CreateDepartmentAsync();

        var audit = (await AuditRowsAsync()).Should().ContainSingle().Subject;
        audit.Action.Should().Be(AuditAction.Create);
        audit.EntityType.Should().Be("Department");
        audit.EntityId.Should().Be(department.Id.ToString());
        audit.Before.Should().BeNull();
        var after = JsonNode.Parse(audit.After!)!;
        after["code"]!.GetValue<string>().Should().Be("IT");
        after["name"]!.GetValue<string>().Should().Be("ฝ่ายไอที");
        audit.At.Should().Be(factory.Clock.Now);
    }

    [Fact]
    public async Task Updating_entity_writes_only_changed_properties()
    {
        var department = await CreateDepartmentAsync();
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        await InScopeAsync(async db =>
        {
            var row = await db.Departments.SingleAsync(d => d.Id == department.Id);
            row.Name = "ฝ่ายเทคโนโลยีสารสนเทศ";
            await db.SaveChangesAsync();
        });

        var audit = (await AuditRowsAsync())[^1];
        audit.Action.Should().Be(AuditAction.Update);
        JsonShouldEqual(audit.Before, """{"name":"ฝ่ายไอที"}""");
        JsonShouldEqual(audit.After, """{"name":"ฝ่ายเทคโนโลยีสารสนเทศ"}""");
    }

    [Fact]
    public async Task Masked_property_is_written_as_stars()
    {
        var user = await CreateUserAsync();

        await InScopeAsync(async db =>
        {
            var row = await db.Users.SingleAsync(u => u.Id == user.Id);
            row.PasswordHash = "new-hash";
            await db.SaveChangesAsync();
        });

        var rows = await AuditRowsAsync();
        JsonNode.Parse(rows[0].After!)!["passwordHash"]!.GetValue<string>().Should().Be("***");
        JsonShouldEqual(rows[^1].Before, """{"passwordHash":"***"}""");
        JsonShouldEqual(rows[^1].After, """{"passwordHash":"***"}""");
    }

    [Fact]
    public async Task Enum_values_are_written_in_upper_snake_case()
    {
        await CreateUserAsync();

        var after = JsonNode.Parse((await AuditRowsAsync())[0].After!)!;

        after["role"]!.GetValue<string>().Should().Be("USER");
    }

    [Fact]
    public async Task Update_touching_only_ignored_properties_writes_no_audit()
    {
        var user = await CreateUserAsync();
        var before = (await AuditRowsAsync()).Count;

        await InScopeAsync(async db =>
        {
            var row = await db.Users.SingleAsync(u => u.Id == user.Id);
            row.FailedLoginCount = 3;
            await db.SaveChangesAsync();
        });

        (await AuditRowsAsync()).Should().HaveCount(before);
    }

    [Fact]
    public async Task Deleting_entity_writes_DELETE_audit_with_before_values()
    {
        var department = await CreateDepartmentAsync();

        await InScopeAsync(async db =>
        {
            db.Departments.Remove(await db.Departments.SingleAsync(d => d.Id == department.Id));
            await db.SaveChangesAsync();
        });

        var audit = (await AuditRowsAsync())[^1];
        audit.Action.Should().Be(AuditAction.Delete);
        audit.After.Should().BeNull();
        JsonNode.Parse(audit.Before!)!["code"]!.GetValue<string>().Should().Be("IT");
    }

    [Fact]
    public async Task Audit_writer_adds_a_row_saved_by_the_caller()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var writer = scope.ServiceProvider.GetRequiredService<IAuditWriter>();

        writer.Add(AuditAction.LoginFailed, "User", "abc", after: new { username = "somchai" });
        (await AuditRowsAsync()).Should().BeEmpty();
        await db.SaveChangesAsync();

        var audit = (await AuditRowsAsync()).Should().ContainSingle().Subject;
        audit.Action.Should().Be(AuditAction.LoginFailed);
        audit.EntityId.Should().Be("abc");
        JsonShouldEqual(audit.After, """{"username":"somchai"}""");
    }

    [Fact]
    public async Task Stamp_interceptor_sets_created_and_updated_times_from_clock()
    {
        var department = await CreateDepartmentAsync();
        var createdAt = factory.Clock.Now;

        Department stored = null!;
        await InScopeAsync(async db => stored = await db.Departments.AsNoTracking().SingleAsync(d => d.Id == department.Id));
        stored.CreatedAt.Should().Be(createdAt);
        stored.UpdatedAt.Should().Be(createdAt);

        factory.Clock.Advance(TimeSpan.FromHours(1));
        await InScopeAsync(async db =>
        {
            var row = await db.Departments.SingleAsync(d => d.Id == department.Id);
            row.Name = "ใหม่";
            await db.SaveChangesAsync();
        });

        await InScopeAsync(async db => stored = await db.Departments.AsNoTracking().SingleAsync(d => d.Id == department.Id));
        stored.CreatedAt.Should().Be(createdAt);
        stored.UpdatedAt.Should().Be(createdAt.AddHours(1));
    }
}
