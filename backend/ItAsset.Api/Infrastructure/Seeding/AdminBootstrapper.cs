using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Users;
using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Infrastructure.Seeding;

/// <summary>Creates the first administrator on an empty system, from Bootstrap:AdminUsername/AdminPassword.</summary>
public static class AdminBootstrapper
{
    public static async Task RunAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var configuration = provider.GetRequiredService<IConfiguration>();
        var username = configuration["Bootstrap:AdminUsername"];
        var password = configuration["Bootstrap:AdminPassword"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var db = provider.GetRequiredService<AppDbContext>();
        if (await db.Users.AnyAsync(ct))
        {
            return;
        }

        db.Users.Add(new User
        {
            Username = User.NormalizeUsername(username),
            PasswordHash = provider.GetRequiredService<IPasswordHasher>().Hash(password),
            FullName = "ผู้ดูแลระบบ",
            Role = UserRole.Admin,
            MustChangePassword = true,
        });
        await db.SaveChangesAsync(ct);
        provider.GetRequiredService<ILoggerFactory>()
            .CreateLogger(nameof(AdminBootstrapper))
            .LogInformation("Created the first administrator account");
    }
}
