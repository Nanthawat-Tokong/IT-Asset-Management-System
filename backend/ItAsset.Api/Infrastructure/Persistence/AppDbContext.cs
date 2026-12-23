using ItAsset.Api.Infrastructure.Audit;
using ItAsset.Api.Modules.Alerts;
using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Depreciation;
using ItAsset.Api.Modules.Disposals;
using ItAsset.Api.Modules.Loans;
using ItAsset.Api.Modules.MasterData.Categories;
using ItAsset.Api.Modules.MasterData.Contracts;
using ItAsset.Api.Modules.MasterData.Departments;
using ItAsset.Api.Modules.MasterData.Locations;
using ItAsset.Api.Modules.MasterData.Vendors;
using ItAsset.Api.Modules.Maintenance;
using ItAsset.Api.Modules.Movements;
using ItAsset.Api.Modules.Notifications;
using ItAsset.Api.Modules.StockCounts;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    private const int EnumTextLength = 40;

    public DbSet<User> Users => Set<User>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<AssetCategory> AssetCategories => Set<AssetCategory>();
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<ItAsset.Api.Modules.Attachments.AssetAttachment> AssetAttachments => Set<ItAsset.Api.Modules.Attachments.AssetAttachment>();
    public DbSet<ItAsset.Api.Modules.Attachments.AttachmentContent> AttachmentContents => Set<ItAsset.Api.Modules.Attachments.AttachmentContent>();
    public DbSet<ContractAttachment> ContractAttachments => Set<ContractAttachment>();
    public DbSet<ContractAttachmentContent> ContractAttachmentContents => Set<ContractAttachmentContent>();
    public DbSet<AssetMovement> AssetMovements => Set<AssetMovement>();
    public DbSet<LoanRequest> LoanRequests => Set<LoanRequest>();
    public DbSet<MaintenanceRecord> MaintenanceRecords => Set<MaintenanceRecord>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Disposal> Disposals => Set<Disposal>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<StockCountItem> StockCountItems => Set<StockCountItem>();
    public DbSet<DepreciationRow> DepreciationRows => Set<DepreciationRow>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        StoreAsUpperSnake<UserRole>(configurationBuilder);
        StoreAsUpperSnake<AuditAction>(configurationBuilder);
        StoreAsUpperSnake<CategoryKind>(configurationBuilder);
        StoreAsUpperSnake<AssetStatus>(configurationBuilder);
        StoreAsUpperSnake<MovementType>(configurationBuilder);
        StoreAsUpperSnake<LoanStatus>(configurationBuilder);
        StoreAsUpperSnake<MaintenanceKind>(configurationBuilder);
        StoreAsUpperSnake<MaintenanceStatus>(configurationBuilder);
        StoreAsUpperSnake<DisposalMethod>(configurationBuilder);
        StoreAsUpperSnake<NotificationType>(configurationBuilder);
        StoreAsUpperSnake<StockCountStatus>(configurationBuilder);
        StoreAsUpperSnake<StockCountResult>(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>(AssetCodeGenerator.SequenceName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(Entity).IsAssignableFrom(entityType.ClrType))
            {
                // Ids are created in code (Guid v7), so a new entity reached through a navigation stays "Added".
                modelBuilder.Entity(entityType.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
            }

            foreach (var foreignKey in entityType.GetForeignKeys())
            {
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
            }
        }
    }

    private static void StoreAsUpperSnake<TEnum>(ModelConfigurationBuilder builder)
        where TEnum : struct, Enum =>
        builder.Properties<TEnum>()
            .HaveConversion<UpperSnakeEnumConverter<TEnum>>()
            .HaveMaxLength(EnumTextLength);
}
