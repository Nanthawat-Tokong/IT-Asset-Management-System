using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.MasterData.Contracts;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.MasterData.Vendors;
using Microsoft.Extensions.DependencyInjection;

namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>Inserts reference data straight through the DbContext, for tests about something else.</summary>
public sealed class TestData(ApiFactory factory)
{
    private async Task<T> InsertAsync<T>(T entity) where T : Entity
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    public Task<Department> CreateDepartmentAsync(string code = "D1", string name = "ฝ่ายทดสอบ", bool isActive = true) =>
        InsertAsync(new Department { Code = code, Name = name, IsActive = isActive });

    public Task<Location> CreateLocationAsync(string code = "L1", bool isActive = true) =>
        InsertAsync(new Location { Code = code, Name = $"สถานที่ {code}", IsActive = isActive });

    public Task<AssetCategory> CreateCategoryAsync(
        string code = "PC",
        CategoryKind kind = CategoryKind.Hardware,
        string? govCodePrefix = "7440-001",
        int usefulLifeYears = 3,
        bool isActive = true) =>
        InsertAsync(new AssetCategory
        {
            Code = code,
            Name = $"ประเภท {code}",
            Kind = kind,
            GovCodePrefix = govCodePrefix,
            UsefulLifeYears = usefulLifeYears,
            IsActive = isActive,
        });

    public Task<Vendor> CreateVendorAsync(
        string name = "บริษัท ทดสอบ จำกัด",
        string? vendorCode = null,
        string? serviceDeskPhone = null) =>
        InsertAsync(new Vendor { Name = name, VendorCode = vendorCode, ServiceDeskPhone = serviceDeskPhone });

    public Task<Contract> CreateContractAsync(
        Guid vendorId,
        string contractNo = "C-001/2568",
        DateOnly? start = null,
        DateOnly? end = null) =>
        InsertAsync(new Contract
        {
            ContractNo = contractNo,
            VendorId = vendorId,
            StartDate = start ?? new DateOnly(2025, 4, 1),
            EndDate = end ?? new DateOnly(2028, 3, 31),
        });
}
