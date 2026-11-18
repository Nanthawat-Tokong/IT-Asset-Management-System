using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ItAsset.Api.Infrastructure.Auth;
using ItAsset.Api.Infrastructure.Persistence;
using ItAsset.Api.Modules.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ItAsset.Api.Tests.Infrastructure;

/// <summary>Stops one request at a chosen point, so a race happens in the same order on every run.</summary>
public sealed class RaceGate
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Reached => _entered.Task.WaitAsync(Limit);

    public void Open() => _released.TrySetResult();

    internal Task PassAsync()
    {
        _entered.TrySetResult();
        return _released.Task.WaitAsync(Limit);
    }
}

/// <summary>Holds the first SQL command that matches, until the test opens the gate.</summary>
public sealed class SqlGates : DbCommandInterceptor
{
    private (Func<string, bool> Match, RaceGate Gate)? _armed;
    private readonly Lock _lock = new();

    public RaceGate Arm(Func<string, bool> match)
    {
        var gate = new RaceGate();
        lock (_lock)
        {
            _armed = (match, gate);
        }

        return gate;
    }

    private Task PassAsync(DbCommand command)
    {
        lock (_lock)
        {
            if (_armed is not { } armed || !armed.Match(command.CommandText))
            {
                return Task.CompletedTask;
            }

            _armed = null;
            return armed.Gate.PassAsync();
        }
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await PassAsync(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await PassAsync(command);
        return result;
    }
}

/// <summary>A fast password hasher that can pause inside the slow step of a chosen password.</summary>
public sealed class GatedPasswordHasher : IPasswordHasher
{
    private const int FastWorkFactor = 4;

    private readonly PasswordHasher _inner = new(FastWorkFactor);
    private readonly ConcurrentDictionary<string, RaceGate> _hashGates = new();
    private readonly ConcurrentDictionary<string, RaceGate> _verifyGates = new();

    public RaceGate ArmHash(string password) => _hashGates[password] = new RaceGate();

    public RaceGate ArmVerify(string password) => _verifyGates[password] = new RaceGate();

    public string Hash(string password)
    {
        Pass(_hashGates, password);
        return _inner.Hash(password);
    }

    public bool Verify(string password, string hash)
    {
        Pass(_verifyGates, password);
        return _inner.Verify(password, hash);
    }

    public void VerifyAgainstDummy(string password) => _inner.VerifyAgainstDummy(password);

    private static void Pass(ConcurrentDictionary<string, RaceGate> gates, string password)
    {
        if (gates.TryRemove(password, out var gate))
        {
            gate.PassAsync().GetAwaiter().GetResult();
        }
    }
}

public sealed record SignIn(HttpStatusCode Status, string? RefreshToken, string? AccessToken);

/// <summary>The API with gates installed, for tests that need two requests to overlap in a fixed order.</summary>
public sealed class RaceHost : IAsyncDisposable
{
    private readonly ApiFactory _factory;
    private readonly WebApplicationFactory<Program> _host;

    public RaceHost(ApiFactory factory)
    {
        _factory = factory;
        _host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPasswordHasher>();
            services.AddSingleton<IPasswordHasher>(Hasher);
            services.ConfigureDbContext<AppDbContext>((_, options) => options.AddInterceptors(Sql));
        }));
        _ = _host.Services;
    }

    public SqlGates Sql { get; } = new();

    public GatedPasswordHasher Hasher { get; } = new();

    public IServiceProvider Services => _host.Services;

    public static bool UpdatesAsset(string sql) => sql.Contains("UPDATE assets", StringComparison.Ordinal);

    public static bool LocksUser(string sql) => sql.Contains("FROM users", StringComparison.Ordinal) && sql.Contains("FOR NO KEY UPDATE", StringComparison.Ordinal);

    public static bool UpdatesUser(string sql) => sql.Contains("UPDATE users", StringComparison.Ordinal);

    public static bool InsertsRefreshToken(string sql) => sql.Contains("INSERT INTO refresh_tokens", StringComparison.Ordinal);

    public static bool RevokesRefreshTokens(string sql) =>
        sql.Contains("UPDATE refresh_tokens", StringComparison.Ordinal) && sql.Contains("revoked_at", StringComparison.Ordinal);

    public HttpClient Client(string? accessToken = null)
    {
        var client = _host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });
        if (accessToken is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client;
    }

    public async Task<SignIn> LoginAsync(string username, string password = ApiFactory.DefaultPassword) =>
        await ToSignInAsync(await Client().PostAsJsonAsync("/api/v1/auth/login", new { username, password }));

    public Task<HttpResponseMessage> LoginRequestAsync(string username, string password = ApiFactory.DefaultPassword) =>
        Client().PostAsJsonAsync("/api/v1/auth/login", new { username, password });

    public static async Task<SignIn> ToSignInAsync(HttpResponseMessage response) =>
        response.IsSuccessStatusCode
            ? new SignIn(response.StatusCode, ApiFactory.RefreshCookieOf(response), (await response.ReadJsonAsync<AuthResponse>()).AccessToken)
            : new SignIn(response.StatusCode, null, null);

    public Task<HttpResponseMessage> RefreshAsync(string token) => PostWithCookieAsync("/api/v1/auth/refresh", token);

    public Task<HttpResponseMessage> LogoutAsync(string token) => PostWithCookieAsync("/api/v1/auth/logout", token);

    public Task<HttpResponseMessage> ChangePasswordAsync(string accessToken, string current, string next) =>
        Client(accessToken).PostAsJsonAsync("/api/v1/auth/change-password", new { currentPassword = current, newPassword = next });

    public Task<HttpResponseMessage> ResetPasswordAsync(string adminToken, Guid userId, string newPassword) =>
        Client(adminToken).PostAsJsonAsync($"/api/v1/users/{userId}/reset-password", new { newPassword });

    public Task<HttpResponseMessage> UpdateUserAsync(string adminToken, Guid userId, string fullName, string role, bool isActive) =>
        Client(adminToken).PutAsJsonAsync($"/api/v1/users/{userId}", new { fullName, email = (string?)null, role, departmentId = (Guid?)null, isActive });

    public Task<HttpResponseMessage> CreateUserAsync(string adminToken, string username, string role) =>
        Client(adminToken).PostAsJsonAsync("/api/v1/users", new
        {
            username,
            fullName = "ผู้ใช้ใหม่",
            email = (string?)null,
            role,
            departmentId = (Guid?)null,
            initialPassword = "Start-Pass1!",
        });

    public Task<int> LiveTokenCountAsync(Guid userId) =>
        _factory.QueryAsync(db => db.RefreshTokens.AsNoTracking().Count(t => t.UserId == userId && t.RevokedAt == null));

    /// <summary>Waits until some request is blocked by a database lock.</summary>
    public async Task WaitUntilBlockedAsync()
    {
        await using var connection = new NpgsqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND datname = current_database()";
        for (var attempt = 0; attempt < 400; attempt++)
        {
            if ((long)(await command.ExecuteScalarAsync())! > 0)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("No request became blocked by a database lock.");
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private Task<HttpResponseMessage> PostWithCookieAsync(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Cookie", $"{AuthService.RefreshCookieName}={token}");
        return Client().SendAsync(request);
    }
}
