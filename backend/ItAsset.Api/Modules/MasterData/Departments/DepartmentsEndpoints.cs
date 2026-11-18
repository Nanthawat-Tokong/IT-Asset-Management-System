using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.MasterData.Departments;

public static class DepartmentsEndpoints
{
    private static readonly Expression<Func<Department, DepartmentDto>> ToDto =
        d => new DepartmentDto(d.Id, d.Code, d.Name, d.IsActive);

    public static void MapDepartments(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/departments").WithTags("Departments");

        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync).WithValidation<SaveDepartmentRequest>().RequireAuthorization(Policies.Staff);
        group.MapPut("/{id:guid}", UpdateAsync).WithValidation<SaveDepartmentRequest>().RequireAuthorization(Policies.Staff);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Policies.Staff);
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] MasterDataQuery filter,
        [AsParameters] PageQuery page,
        AppDbContext db,
        CancellationToken ct)
    {
        var query = db.Departments.AsNoTracking();
        if (filter.IncludeInactive != true)
        {
            query = query.Where(d => d.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var pattern = LikePattern.Contains(filter.Q);
            query = query.Where(d => EF.Functions.ILike(d.Code, pattern) || EF.Functions.ILike(d.Name, pattern));
        }

        return Results.Ok(await query.OrderBy(d => d.Code).Select(ToDto).ToPagedResultAsync(page, ct));
    }

    private static async Task<IResult> GetAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var department = await db.Departments.AsNoTracking().Where(d => d.Id == id).Select(ToDto).SingleOrDefaultAsync(ct);
        return department is null ? throw new NotFoundException() : Results.Ok(department);
    }

    private static async Task<IResult> CreateAsync(SaveDepartmentRequest request, AppDbContext db, CancellationToken ct)
    {
        var department = new Department();
        await ApplyAsync(department, request, db, ct);
        db.Departments.Add(department);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/departments/{department.Id}", ToDto.Compile()(department));
    }

    private static async Task<IResult> UpdateAsync(Guid id, SaveDepartmentRequest request, AppDbContext db, CancellationToken ct)
    {
        var department = await db.Departments.SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundException();
        await ApplyAsync(department, request, db, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto.Compile()(department));
    }

    private static async Task<IResult> DeleteAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var department = await db.Departments.SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundException();
        db.Departments.Remove(department);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task ApplyAsync(Department department, SaveDepartmentRequest request, AppDbContext db, CancellationToken ct)
    {
        var code = request.Code.Trim();
        if (await db.Departments.AnyAsync(d => d.Code == code && d.Id != department.Id, ct))
        {
            throw MasterDataRules.DuplicateCode(code);
        }

        department.Code = code;
        department.Name = request.Name.Trim();
        department.IsActive = request.IsActive;
    }
}
