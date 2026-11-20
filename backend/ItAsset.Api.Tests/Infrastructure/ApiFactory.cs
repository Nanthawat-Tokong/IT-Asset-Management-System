using System.Net.Http.Headers;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Http;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Auth;
using ItAsset.Api.Modules.Users;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Respawn;
using Testcontainers.PostgreSql;

namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>
/// Hosts the real API against a throw-away PostgreSQL container (one per test run, shared by the "api" collection).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string DefaultPassword = "Passw0rd!";

    private const int FastBcryptWorkFactor = 4;
    private const string LicenseEncryptionKey = "dGVzdC1saWNlbnNlLWtleS0wMTIzNDU2Nzg5YWJjZGU=";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:16-alpine").Build();

    private Respawner? _respawner;

    public TestClock Clock { get; } = new();

    public FakeReportHandler ReportService { get; } = new();

    public RecordingEmailSender Mail => Services.GetRequiredService<RecordingEmailSender>();

    public RecordingLineMessenger Line => Services.GetRequiredService<RecordingLineMessenger>();

    public TestData Data => new(this);

    public string ConnectionString => _database.GetConnectionString();

    /// <summary>Where uploaded attachments are written during the run; removed afterwards.</summary>
    public string AttachmentsRoot { get; } = Path.Combine(Path.GetTempPath(), $"itasset-attachments-{Guid.NewGuid():N}");

    public Task InitializeAsync() => _database.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
        if (Directory.Exists(AttachmentsRoot))
        {
            Directory.Delete(AttachmentsRoot, recursive: true);
        }
    }

    /// <summary>Empties every table and resets the clock. Each test class calls this before each test.</summary>
    public async Task ResetDatabaseAsync()
    {
        _ = Services; // Starting the host applies the migrations, which Respawn needs to see.

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner ??= await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],
            TablesToIgnore = ["__EFMigrationsHistory"],
        });
        await _respawner.ResetAsync(connection);

        await using var command = connection.CreateCommand();
        command.CommandText = "ALTER SEQUENCE IF EXISTS asset_code_seq RESTART WITH 1";
        await command.ExecuteNonQueryAsync();

        Clock.Reset();
        Mail.Reset();
        Line.Reset();
        ReportService.Reset();
    }

    /// <summary>Client on https://localhost so Secure cookies (refresh token) round-trip like in a browser.</summary>
    public HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false,
    });

    public async Task<User> CreateUserAsync(
        UserRole role,
        string? username = null,
        string password = DefaultPassword,
        bool mustChangePassword = false,
        bool isActive = true,
        string? fullName = null)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Username = username ?? $"{role.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}"[..20],
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(password),
            FullName = fullName ?? $"ผู้ทดสอบ {role}",
            Role = role,
            MustChangePassword = mustChangePassword,
            IsActive = isActive,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password = DefaultPassword) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(username, password), ApiJson.Options);

    /// <summary>A new user of this role, logged in. The client sends its access token and holds its refresh cookie.</summary>
    public async Task<HttpClient> CreateClientAsAsync(UserRole role)
    {
        var user = await CreateUserAsync(role);
        return await CreateClientForAsync(user);
    }

    public async Task<HttpClient> CreateClientForAsync(User user, string password = DefaultPassword)
    {
        var client = CreateApiClient();
        var response = await LoginAsync(client, user.Username, password);
        response.EnsureSuccessStatusCode();
        var session = await response.ReadJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    /// <summary>A client with no cookie jar, so a test decides exactly which refresh token is sent.</summary>
    public HttpClient CreateCookielessClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false,
        AllowAutoRedirect = false,
    });

    public static string RefreshCookieHeaderOf(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith($"{AuthService.RefreshCookieName}="));

    /// <summary>The refresh token value the response set.</summary>
    public static string RefreshCookieOf(HttpResponseMessage response)
    {
        var header = RefreshCookieHeaderOf(response);
        var start = AuthService.RefreshCookieName.Length + 1;
        return header[start..header.IndexOf(';')];
    }

    public Task<HttpResponseMessage> PostWithRefreshCookieAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Cookie", $"{AuthService.RefreshCookieName}={token}");
        return CreateCookielessClient().SendAsync(request);
    }

    public Task<HttpResponseMessage> RefreshAsync(string token) => PostWithRefreshCookieAsync("/api/v1/auth/refresh", token);

    public async Task ExecuteAsync(Func<AppDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task<T> QueryAsync<T>(Func<AppDbContext, T> query)
    {
        await using var scope = Services.CreateAsyncScope();
        return query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>Backs up the test database with pg_dump and restores it under another name, as a recovery would.</summary>
    public async Task<string> RestoreCopyAsync(string databaseName)
    {
        // Connections to an earlier copy would otherwise stay in the pool after it is dropped.
        NpgsqlConnection.ClearAllPools();

        var builder = new NpgsqlConnectionStringBuilder(ConnectionString);
        var script = $"""
            set -e
            psql -q -U {builder.Username} -d postgres -c 'DROP DATABASE IF EXISTS {databaseName} WITH (FORCE)'
            createdb -U {builder.Username} {databaseName}
            pg_dump -U {builder.Username} -Fc {builder.Database} | pg_restore -U {builder.Username} -d {databaseName} --no-owner
            """;
        // A Windows checkout (core.autocrlf) gives this file CRLF endings; the shell in the container reads "\r" as part of each command.
        var result = await _database.ExecAsync(["/bin/sh", "-c", script.ReplaceLineEndings("\n")]);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Backup and restore failed: {result.Stderr}");
        }

        builder.Database = databaseName;
        return builder.ConnectionString;
    }

    public async Task<User> FindUserAsync(Guid id)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Logging:LokiUrl", "");
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-that-is-long-enough-0123456789");
        builder.UseSetting("RateLimit:LoginPermitPerMinute", "1000");
        builder.UseSetting("Alerts:WorkerEnabled", "false");
        builder.UseSetting("ReportService:BaseUrl", "http://report.test");
        builder.UseSetting("ReportService:Token", "test-report-token");
        builder.UseSetting("ReportService:QrBaseUrl", "https://assets.example.test");
        builder.UseSetting("LicenseKeys:ActiveKeyId", "1");
        builder.UseSetting("LicenseKeys:Keys:1", LicenseEncryptionKey);
        builder.UseSetting("Attachments:Root", AttachmentsRoot);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ItAsset.Api.Modules.Alerts.IEmailSender>();
            services.AddSingleton<RecordingEmailSender>();
            services.AddSingleton<ItAsset.Api.Modules.Alerts.IEmailSender>(sp => sp.GetRequiredService<RecordingEmailSender>());
            services.RemoveAll<ItAsset.Api.Modules.Line.ILineMessenger>();
            services.AddSingleton<RecordingLineMessenger>();
            services.AddSingleton<ItAsset.Api.Modules.Line.ILineMessenger>(sp => sp.GetRequiredService<RecordingLineMessenger>());
            services.AddHttpClient(ItAsset.Api.Modules.Reports.ReportClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => ReportService);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            // BCrypt at the production cost would add seconds to every test that logs in.
            services.RemoveAll<IPasswordHasher>();
            services.AddSingleton<IPasswordHasher>(new PasswordHasher(FastBcryptWorkFactor));
        });
    }
}
