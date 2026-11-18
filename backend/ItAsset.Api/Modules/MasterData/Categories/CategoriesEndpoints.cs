using System.Linq.Expressions;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Errors;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Text;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Modules.MasterData.Categories;

public static class CategoriesEndpoints
{
    private static readonly Expression<Func<AssetCategory, CategoryDto>> ToDto = c => new CategoryDto(
        c.Id,
        c.Code,
        c.Name,
        c.Kind,
        c.GovCodePrefix,
        c.UsefulLifeYears,
        c.MaintenanceIntervalMonths,
        c.IsActive);

    public static void MapCategories(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/categories").WithTags("MasterData");

        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync).WithValidation<SaveCategoryRequest>().RequireAuthorization(Policies.Staff);
        group.MapPut("/{id:guid}", UpdateAsync).WithValidation<SaveCategoryRequest>().RequireAuthorization(Policies.Staff);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Policies.Staff);
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] MasterDataQuery filter,
        [AsParameters] PageQuery page,
        AppDbContext db,
        CancellationToken ct)
    {
        var query = db.AssetCategories.AsNoTracking();
        if (filter.IncludeInactive != true)
        {
            query = query.Where(c => c.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var pattern = LikePattern.Contains(filter.Q);
            query = query.Where(c => EF.Functions.ILike(c.Code, pattern) || EF.Functions.ILike(c.Name, pattern));
        }

        return Results.Ok(await query.OrderBy(c => c.Code).Select(ToDto).ToPagedResultAsync(page, ct));
    }

    private static async Task<IResult> GetAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var category = await db.AssetCategories.AsNoTracking().Where(c => c.Id == id).Select(ToDto).SingleOrDefaultAsync(ct);
        return category is null ? throw new NotFoundException() : Results.Ok(category);
    }

    private static async Task<IResult> CreateAsync(SaveCategoryRequest request, AppDbContext db, CancellationToken ct)
    {
        var category = new AssetCategory();
        await ApplyAsync(category, request, db, ct);
        db.AssetCategories.Add(category);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/categories/{category.Id}", ToDto.Compile()(category));
    }

    private static async Task<IResult> UpdateAsync(Guid id, SaveCategoryRequest request, AppDbContext db, CancellationToken ct)
    {
        var category = await db.AssetCategories.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException();
        await ApplyAsync(category, request, db, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto.Compile()(category));
    }

    private static async Task<IResult> DeleteAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var category = await db.AssetCategories.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException();
        db.AssetCategories.Remove(category);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task ApplyAsync(AssetCategory category, SaveCategoryRequest request, AppDbContext db, CancellationToken ct)
    {
        var code = request.Code.Trim();
        if (await db.AssetCategories.AnyAsync(c => c.Code == code && c.Id != category.Id, ct))
        {
            throw MasterDataRules.DuplicateCode(code);
        }

        category.Code = code;
        category.Name = request.Name.Trim();
        category.Kind = request.Kind;
        category.GovCodePrefix = TextNormalize.TrimToNull(request.GovCodePrefix);
        category.UsefulLifeYears = request.UsefulLifeYears;
        category.MaintenanceIntervalMonths = request.MaintenanceIntervalMonths;
        category.IsActive = request.IsActive;
    }
}
