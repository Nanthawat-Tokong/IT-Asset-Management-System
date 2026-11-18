using System.Text.Json;
using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.Audit;

public static class AuditEndpoints
{
    public static RouteGroupBuilder MapAuditEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/audit-logs", ListAsync)
            .WithTags("Audit")
            .RequireAuthorization(Policies.Admin);

        return api;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] AuditLogQuery filter,
        [AsParameters] PageQuery page,
        AppDbContext db,
        CancellationToken ct)
    {
        var logs = Filter(db.AuditLogs.AsNoTracking(), filter);

        var rows = await (
                from log in logs
                join user in db.Users.AsNoTracking() on log.UserId equals user.Id into users
                from user in users.DefaultIfEmpty()
                orderby log.At descending, log.Id descending
                select new { Log = log, UserFullName = user != null ? user.FullName : null })
            .ToPagedResultAsync(page, ct);

        var items = rows.Items.Select(row => new AuditLogDto(
                row.Log.Id,
                row.Log.At,
                row.Log.UserId,
                row.UserFullName,
                row.Log.Action,
                row.Log.EntityType,
                row.Log.EntityId,
                ParseJson(row.Log.Before),
                ParseJson(row.Log.After),
                row.Log.Ip))
            .ToList();

        return Results.Ok(new PagedResult<AuditLogDto>(items, rows.Page, rows.PageSize, rows.Total));
    }

    private static IQueryable<AuditLog> Filter(IQueryable<AuditLog> logs, AuditLogQuery filter)
    {
        if (!string.IsNullOrWhiteSpace(filter.EntityType))
        {
            logs = logs.Where(a => a.EntityType == filter.EntityType);
        }

        if (!string.IsNullOrWhiteSpace(filter.EntityId))
        {
            logs = logs.Where(a => a.EntityId == filter.EntityId);
        }

        if (filter.UserId is { } userId)
        {
            logs = logs.Where(a => a.UserId == userId);
        }

        if (!string.IsNullOrWhiteSpace(filter.Action))
        {
            if (!UpperSnake.TryParse<AuditAction>(filter.Action, out var action))
            {
                throw new ValidationFailedException("action", "ประเภทการกระทำไม่ถูกต้อง");
            }

            logs = logs.Where(a => a.Action == action);
        }

        if (filter.From is { } from)
        {
            var start = from.ToUniversalTime();
            logs = logs.Where(a => a.At >= start);
        }

        if (filter.To is { } to)
        {
            var end = to.ToUniversalTime();
            logs = logs.Where(a => a.At < end);
        }

        return logs;
    }

    private static JsonElement? ParseJson(string? json)
    {
        if (json is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
