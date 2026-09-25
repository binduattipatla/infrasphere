using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Entities;
using InfraSphere.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace InfraSphere.IntegrationTests.Infrastructure;

/// <summary>
/// Runs the real API in memory against a real PostgreSQL.
/// </summary>
/// <remarks>
/// One instance is shared by every test class (see <see cref="ApiCollection"/>): starting
/// a container and migrating a database takes seconds, and doing it per class would make
/// the suite too slow to run habitually. The price is that tests share a database, so each
/// one creates the users and roles it needs under names nothing else uses, and none of
/// them assumes the tables are otherwise empty.
/// <para>
/// The database is a throwaway container by default. Set
/// <c>INFRASPHERE_TEST_CONNECTION</c> to use an existing server instead — the named
/// database is dropped and recreated, so point it at one made for this purpose.
/// </para>
/// </remarks>
public sealed class InfraSphereApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ExternalConnectionVariable = "INFRASPHERE_TEST_CONNECTION";

    public const string AdminEmail = "admin@integration.test";
    public const string AdminPassword = "Integration-Admin-2026!";

    /// <summary>Meets the default password policy. Used for every account a test creates.</summary>
    public const string DefaultPassword = "Harbour-Kestrel-7!";

    private PostgreSqlContainer? _container;

    public CapturingEmailSender Email { get; } = new();

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        var external = Environment.GetEnvironmentVariable(ExternalConnectionVariable);

        if (string.IsNullOrWhiteSpace(external))
        {
            _container = new PostgreSqlBuilder()
                .WithImage("postgres:16-alpine")
                .WithDatabase("infrasphere_tests")
                .Build();

            await _container.StartAsync();
            ConnectionString = _container.GetConnectionString();
        }
        else
        {
            ConnectionString = external;
            await DropDatabaseAsync(external);
        }

        // Program.cs reads some settings while it is still building the host — the JWT
        // signing key, for one — which is before WebApplicationFactory's own configuration
        // hooks run. Environment variables are the one source visible that early.
        SetSetting("ConnectionStrings__InfraSphere", ConnectionString);
        SetSetting("Database__MigrateOnStartup", "true");
        SetSetting("Jwt__SigningKey", "integration-tests-only-signing-key-0123456789abcdef");
        SetSetting("Seed__AdministratorEmail", AdminEmail);
        SetSetting("Seed__AdministratorPassword", AdminPassword);
        // Tests raise planned work explicitly through the endpoint; a timer firing in the
        // middle of one would make counts depend on when it ran.
        SetSetting("Maintenance__SchedulerEnabled", "false");
        SetSetting("Helpdesk__SchedulerEnabled", "false");
        // The tests are a cookie-less client: they read the refresh token from the body.
        SetSetting("Auth__ReturnRefreshTokenInBody", "true");

        // Revocation is asserted on the very next request, so the stamp is never cached.
        SetSetting("Auth__SecurityStampCacheDuration", "00:00:00");

        // Forces the host to start, which applies the migrations and runs the seeder.
        _ = Services;
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not Development: the tests assert the production behaviour of the error
        // handler, which is to say nothing about a fault beyond its trace id.
        builder.UseEnvironment("Testing");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Email);

            // Endpoints that exist only to provoke the failure paths: an unhandled
            // exception, a constraint violation. See FaultController.
            services.AddControllers().AddApplicationPart(typeof(FaultController).Assembly);
        });
    }

    // -----------------------------------------------------------------
    // Clients
    // -----------------------------------------------------------------

    public HttpClient Anonymous() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    public HttpClient Authenticated(string accessToken)
    {
        var client = Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public async Task<AuthResponse> LoginAsync(string email, string password)
    {
        using var client = Anonymous();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest { Email = email, Password = password });
        response.IsSuccessStatusCode.Should().BeTrue($"signing in as {email} should succeed, but the API said {(int)response.StatusCode}");
        return await response.ReadAsync<AuthResponse>();
    }

    public async Task<HttpClient> AdminClientAsync()
    {
        var session = await LoginAsync(AdminEmail, AdminPassword);
        return Authenticated(session.AccessToken);
    }

    /// <summary>Registers a brand-new account through the public endpoint.</summary>
    public async Task<RegisteredUser> RegisterAsync(string? password = null)
    {
        var email = UniqueEmail();
        password ??= DefaultPassword;

        using var client = Anonymous();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest
        {
            Email = email,
            Password = password,
            ConfirmPassword = password,
            FirstName = "Dana",
            LastName = "Reyes"
        });

        response.IsSuccessStatusCode.Should().BeTrue($"registration should succeed, but the API said {(int)response.StatusCode}");
        var body = await response.ReadAsync<RegisterResponse>();

        return new RegisteredUser(body.UserId, email, password, body.Session!);
    }

    /// <summary>Has the bootstrap administrator create an account holding the given roles.</summary>
    public async Task<RegisteredUser> CreateUserAsync(params string[] roles)
    {
        using var admin = await AdminClientAsync();
        var email = UniqueEmail();

        var response = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = email,
            Password = DefaultPassword,
            FirstName = "Sam",
            LastName = "Okafor",
            Roles = roles
        });

        response.IsSuccessStatusCode.Should().BeTrue($"creating a user should succeed, but the API said {(int)response.StatusCode}");
        var created = await response.ReadAsync<UserDetailResponse>();
        var session = await LoginAsync(email, DefaultPassword);

        return new RegisteredUser(created.Id, email, DefaultPassword, session);
    }

    public static string UniqueEmail() => $"user-{Guid.NewGuid():N}@integration.test";

    // -----------------------------------------------------------------
    // Database
    // -----------------------------------------------------------------

    /// <summary>Runs <paramref name="work"/> against a fresh DbContext, as a request would get.</summary>
    public async Task<T> WithDbAsync<T>(Func<InfraSphereDbContext, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InfraSphereDbContext>();
        return await work(db);
    }

    public Task WithDbAsync(Func<InfraSphereDbContext, Task> work) =>
        WithDbAsync(async db =>
        {
            await work(db);
            return true;
        });

    public Task<Site> GivenSiteAsync() =>
        WithDbAsync(async db =>
        {
            var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            var site = new Site
            {
                Id = Guid.NewGuid(),
                Code = $"S-{suffix}",
                Name = $"Site {suffix}",
                TimezoneId = "America/Phoenix"
            };

            db.Sites.Add(site);
            await db.SaveChangesAsync();
            return site;
        });

    private static void SetSetting(string key, string value) =>
        Environment.SetEnvironmentVariable($"InfraSphere_{key}", value);

    private static async Task DropDatabaseAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<InfraSphereDbContext>().UseNpgsql(connectionString).Options;
        await using var db = new InfraSphereDbContext(options, new SystemClock());
        await db.Database.EnsureDeletedAsync();
        NpgsqlConnection.ClearAllPools();
    }

    private sealed class SystemClock : IDateTimeProvider
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }
}

/// <summary>An account a test created, with everything needed to act as it.</summary>
public sealed record RegisteredUser(Guid Id, string Email, string Password, AuthResponse Session);

/// <summary>
/// Stands in for the mail transport and remembers what it was asked to send, which is how
/// a test gets hold of a password reset link.
/// </summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentDictionary<string, string> _resetUrls = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _passwordChangedNotices = new(StringComparer.OrdinalIgnoreCase);

    public Task SendPasswordResetAsync(string toEmail, string displayName, string resetUrl, TimeSpan validFor, CancellationToken cancellationToken = default)
    {
        _resetUrls[toEmail] = resetUrl;
        return Task.CompletedTask;
    }

    public Task SendWelcomeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SendPasswordChangedNoticeAsync(string toEmail, string displayName, CancellationToken cancellationToken = default)
    {
        _passwordChangedNotices.AddOrUpdate(toEmail, 1, (_, count) => count + 1);
        return Task.CompletedTask;
    }

    public bool WasSentResetLink(string email) => _resetUrls.ContainsKey(email);

    public int PasswordChangedNoticesFor(string email) =>
        _passwordChangedNotices.TryGetValue(email, out var count) ? count : 0;

    /// <summary>The token from the most recent reset link sent to <paramref name="email"/>.</summary>
    public string ResetTokenFor(string email)
    {
        if (!_resetUrls.TryGetValue(email, out var url))
        {
            throw new InvalidOperationException($"No password reset email was sent to {email}.");
        }

        const string Marker = "token=";
        var index = url.IndexOf(Marker, StringComparison.Ordinal);
        return Uri.UnescapeDataString(url[(index + Marker.Length)..]);
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<InfraSphereApiFactory>
{
    public const string Name = "InfraSphere API";
}
