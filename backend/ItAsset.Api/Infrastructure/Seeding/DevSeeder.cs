using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Infrastructure.Security;
using ItAsset.Api.Infrastructure.Time;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.MasterData.Contracts;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.MasterData.Vendors;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Infrastructure.Seeding;

/// <summary>Sample data for development only. Does nothing once any user exists.</summary>
public sealed class DevSeeder(
    AppDbContext db,
    IPasswordHasher passwordHasher,
    AssetCodeGenerator assetCodes,
    ILicenseKeyProtector licenseKeys,
    TimeProvider timeProvider)
{
    /// <summary>Shared by the sample accounts. Never used outside development.</summary>
    public const string Password = "P@ssw0rd!";

    private const int AssetCount = 50;
    private const int RandomSeed = 42;

    private const string SampleQrText = """
        บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด (SO-SM0168002)
        ติดต่อ แจ้งซ่อม Service Desk :
        Voice 1133/Tel.02-202-1133

        สัญญาบริการ : จพ.(สบส.) 038/2568
        วันเริ่ม-วันครบกำหนดการรับประกัน : 1 เมษายน 2568 ถึง 31 มีนาคม 2571

        ผลิตภัณฑ์ยี่ห้อ/รุ่น: HP ProDesk 400 G9 Small Form Factor
        ขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)
        หมายเลขเครื่อง : 4CE509C1PX

        ฝ่ายงาน/สาขา  : ฝ่ายพัฒนาระบบธุรกิจหลัก
        """;

    private static readonly Dictionary<string, (string Brand, string Model)[]> Products = new()
    {
        ["PC"] = [("HP", "ProDesk 400 G9"), ("Dell", "OptiPlex 7010"), ("Lenovo", "ThinkCentre M70s")],
        ["NB"] = [("Dell", "Latitude 5440"), ("Lenovo", "ThinkPad E14"), ("HP", "ProBook 440 G10")],
        ["MON"] = [("Dell", "P2422H"), ("LG", "24MP400"), ("Samsung", "S24C310")],
        ["PRN"] = [("Canon", "imageCLASS LBP226dw"), ("Epson", "EcoTank L6270"), ("Brother", "HL-L2375DW")],
        ["NET"] = [("Cisco", "Catalyst 1000"), ("Ubiquiti", "UniFi U6 Pro"), ("TP-Link", "TL-SG1024")],
        ["SW"] = [("Microsoft", "Microsoft 365 Business"), ("Adobe", "Acrobat Pro"), ("ESET", "Endpoint Security")],
    };

    public async Task SeedAsync(CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct))
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var departments = CreateDepartments();
        var locations = CreateLocations();
        var categories = CreateCategories();
        var vendor = new Vendor
        {
            Name = "บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด",
            VendorCode = "SO-SM0168002",
            ServiceDeskPhone = "Voice 1133/Tel.02-202-1133",
        };
        var contract = new Contract
        {
            ContractNo = "จพ.(สบส.) 038/2568",
            VendorId = vendor.Id,
            StartDate = new DateOnly(2025, 4, 1),
            EndDate = new DateOnly(2028, 3, 31),
            Description = "สัญญาเช่าเครื่องคอมพิวเตอร์พร้อมบริการบำรุงรักษา",
        };

        var departmentIt = departments[0];
        var departmentCore = departments[1];
        var admin = CreateUser("admin", "ผู้ดูแล ระบบ", UserRole.Admin, departmentIt);
        var staff = CreateUser("staff", "สมศรี เจ้าหน้าที่", UserRole.Staff, departmentIt);
        var user = CreateUser("user", "สมชาย ผู้ใช้งาน", UserRole.User, departmentCore);

        db.Departments.AddRange(departments);
        db.Locations.AddRange(locations);
        db.AssetCategories.AddRange(categories);
        db.Vendors.Add(vendor);
        db.Contracts.Add(contract);
        db.Users.AddRange(admin, staff, user);
        await db.SaveChangesAsync(ct);

        var runningNumbers = new Dictionary<(string Prefix, int FiscalYear), int>();
        var sample = new Asset
        {
            AssetCode = await assetCodes.NextAsync(ct),
            CategoryId = categories[0].Id,
            Brand = "HP",
            Model = "ProDesk 400 G9 Small Form Factor",
            Spec = "ขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)",
            SerialNumber = "4CE509C1PX",
            GovAssetNo = NextGovAssetNo(categories[0], new DateOnly(2025, 4, 1), runningNumbers),
            PurchaseDate = new DateOnly(2025, 4, 1),
            PurchasePrice = 28500m,
            VendorId = vendor.Id,
            ContractId = contract.Id,
            WarrantyStart = contract.StartDate,
            WarrantyEnd = contract.EndDate,
            LocationId = locations[0].Id,
            DepartmentId = departmentCore.Id,
            HolderUserId = user.Id,
            Status = AssetStatus.InUse,
            QrRaw = SampleQrText,
        };
        db.Assets.Add(sample);

        var random = new Random(RandomSeed);
        var today = BangkokTime.Today(timeProvider);
        User[] holders = [user, staff];
        for (var number = 2; number <= AssetCount; number++)
        {
            db.Assets.Add(await CreateRandomAssetAsync(number, random, today, categories, locations, departments, holders, vendor, runningNumbers, ct));
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<Asset> CreateRandomAssetAsync(
        int number,
        Random random,
        DateOnly today,
        AssetCategory[] categories,
        Location[] locations,
        Department[] departments,
        User[] holders,
        Vendor vendor,
        Dictionary<(string Prefix, int FiscalYear), int> runningNumbers,
        CancellationToken ct)
    {
        var category = categories[random.Next(categories.Length)];
        var products = Products[category.Code];
        var (brand, model) = products[random.Next(products.Length)];
        var isSoftware = category.Kind == CategoryKind.Software;

        // From already expired to three years ahead, so warranty alerts have something to show.
        var coverageEnd = today.AddDays(random.Next(-180, 3 * 365));
        var purchaseDate = coverageEnd.AddYears(-3);

        var status = (AssetStatus)random.Next((int)AssetStatus.InUse, (int)AssetStatus.Repair + 1);
        var assetId = Guid.CreateVersion7();
        var asset = new Asset
        {
            Id = assetId,
            AssetCode = await assetCodes.NextAsync(ct),
            CategoryId = category.Id,
            Brand = brand,
            Model = model,
            SerialNumber = isSoftware ? null : $"{category.Code}{number:D6}",
            GovAssetNo = NextGovAssetNo(category, purchaseDate, runningNumbers),
            PurchaseDate = purchaseDate,
            PurchasePrice = random.Next(50, 800) * 100m,
            VendorId = vendor.Id,
            WarrantyStart = isSoftware ? null : purchaseDate,
            WarrantyEnd = isSoftware ? null : coverageEnd,
            LicenseKeyEncrypted = isSoftware ? licenseKeys.Protect(assetId, $"DEMO-{number:D4}-{random.Next(1000, 9999)}") : null,
            LicenseExpiry = isSoftware ? coverageEnd : null,
            LocationId = locations[random.Next(locations.Length)].Id,
            Status = status,
        };

        switch (status)
        {
            case AssetStatus.InUse:
                var holder = holders[random.Next(holders.Length)];
                asset.HolderUserId = holder.Id;
                asset.DepartmentId = holder.DepartmentId;
                break;
            case AssetStatus.Repair:
                asset.StatusBeforeRepair = AssetStatus.Spare;
                asset.DepartmentId = departments[random.Next(departments.Length)].Id;
                break;
        }

        return asset;
    }

    private static string? NextGovAssetNo(
        AssetCategory category,
        DateOnly purchaseDate,
        Dictionary<(string Prefix, int FiscalYear), int> runningNumbers)
    {
        if (category.GovCodePrefix is not { } prefix)
        {
            return null;
        }

        var fiscalYear = GovAssetNumber.FiscalYearBe(purchaseDate);
        var running = runningNumbers.GetValueOrDefault((prefix, fiscalYear)) + 1;
        runningNumbers[(prefix, fiscalYear)] = running;
        return GovAssetNumber.Format(prefix, running, fiscalYear);
    }

    private User CreateUser(string username, string fullName, UserRole role, Department department) => new()
    {
        Username = username,
        PasswordHash = passwordHasher.Hash(Password),
        FullName = fullName,
        Email = $"{username}@example.go.th",
        Role = role,
        DepartmentId = department.Id,
    };

    private static Department[] CreateDepartments() =>
    [
        new() { Code = "IT", Name = "ฝ่ายเทคโนโลยีสารสนเทศ" },
        new() { Code = "CORE", Name = "ฝ่ายพัฒนาระบบธุรกิจหลัก" },
        new() { Code = "FIN", Name = "ฝ่ายการเงินและบัญชี" },
        new() { Code = "HR", Name = "ฝ่ายทรัพยากรบุคคล" },
    ];

    private static Location[] CreateLocations() =>
    [
        new() { Code = "A-301", Name = "ห้องปฏิบัติงานไอที", Building = "อาคาร A", Floor = "3", Room = "301" },
        new() { Code = "A-101", Name = "ห้องเซิร์ฟเวอร์", Building = "อาคาร A", Floor = "1", Room = "101" },
        new() { Code = "B-201", Name = "ห้องการเงิน", Building = "อาคาร B", Floor = "2", Room = "201" },
        new() { Code = "STORE", Name = "คลังพัสดุ", Building = "อาคาร B", Floor = "1", Room = "105" },
    ];

    private static AssetCategory[] CreateCategories() =>
    [
        Category("PC", "เครื่องคอมพิวเตอร์ตั้งโต๊ะ", CategoryKind.Hardware, "7440-001", 3, 12),
        Category("NB", "เครื่องคอมพิวเตอร์โน้ตบุ๊ก", CategoryKind.Hardware, "7440-002", 3, 12),
        Category("MON", "จอภาพ", CategoryKind.Hardware, "7440-003", 3, null),
        Category("PRN", "เครื่องพิมพ์", CategoryKind.Hardware, "7440-004", 3, 6),
        Category("NET", "อุปกรณ์เครือข่าย", CategoryKind.Hardware, "5820-001", 5, 12),
        Category("SW", "ซอฟต์แวร์ลิขสิทธิ์", CategoryKind.Software, null, 3, null),
    ];

    private static AssetCategory Category(string code, string name, CategoryKind kind, string? prefix, int years, int? months) => new()
    {
        Code = code,
        Name = name,
        Kind = kind,
        GovCodePrefix = prefix,
        UsefulLifeYears = years,
        MaintenanceIntervalMonths = months,
    };
}
