using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Application.Services;
using InfraSphere.Infrastructure.Identity;
using InfraSphere.Infrastructure.Persistence;
using InfraSphere.Infrastructure.Persistence.Repositories;
using InfraSphere.Infrastructure.Persistence.Seed;
using InfraSphere.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace InfraSphere.Infrastructure.Extensions;

/// <summary>
/// The composition root for everything outside the API layer.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence, security primitives and application services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="isDevelopment">
    /// Relaxes a few rules for local work: detailed EF errors, and the console email
    /// sender. Passed in as a flag rather than taken from <c>IHostEnvironment</c> so this
    /// project need not reference the hosting stack.
    /// </param>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        services.AddOptionsAndSettings(configuration, isDevelopment);
        services.AddPersistence(configuration, isDevelopment);
        services.AddSecurityServices();
        services.AddApplicationServices();

        return services;
    }

    private static IServiceCollection AddOptionsAndSettings(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        services.Configure<AuthOptions>(configuration.GetSection(AuthOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName));
        services.Configure<MaintenanceOptions>(configuration.GetSection(MaintenanceOptions.SectionName));

        // The Application layer takes its settings as plain objects — it has no reference
        // to Microsoft.Extensions.Options and should not need one. These
        // registrations are the adapter.
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<AuthOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<JwtOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<SeedOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<MaintenanceOptions>>().Value);

        var signingKey = configuration[$"{JwtOptions.SectionName}:{nameof(JwtOptions.SigningKey)}"];
        if (string.IsNullOrWhiteSpace(signingKey) && !isDevelopment)
        {
            // Fail at startup rather than issue tokens signed with a default or empty key.
            throw new InvalidOperationException(
                "Jwt:SigningKey is not configured. Supply it from a secret store or the " +
                "InfraSphere_Jwt__SigningKey environment variable. Generate one with: openssl rand -base64 48");
        }

        return services;
    }

    private static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        var connectionString = configuration.GetConnectionString("InfraSphere")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:InfraSphere is not configured. See README.md for the expected format.");

        services.AddDbContext<InfraSphereDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(InfraSphereDbContext).Assembly.FullName);

                // Transient network faults are common against managed PostgreSQL. Retry
                // the handful of error codes Npgsql classifies as transient rather than
                // surfacing them as request failures.
                npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
            });

            if (isDevelopment)
            {
                // Parameter values in exception messages. Useful locally, and exactly the
                // kind of thing that must not be on in production.
                options.EnableDetailedErrors();
                options.EnableSensitiveDataLogging();
            }
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IPermissionRepository, PermissionRepository>();
        services.AddScoped<ISiteRepository, SiteRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<IAssetCategoryRepository, AssetCategoryRepository>();
        services.AddScoped<ILocationRepository, LocationRepository>();
        services.AddScoped<IAssetRepository, AssetRepository>();
        services.AddScoped<IWorkOrderRepository, WorkOrderRepository>();
        services.AddScoped<IMaintenancePlanRepository, MaintenancePlanRepository>();
        services.AddScoped<IAssigneeDirectory, AssigneeDirectory>();
        services.AddScoped<IVendorRepository, VendorRepository>();
        services.AddScoped<DatabaseSeeder>();

        return services;
    }

    private static IServiceCollection AddSecurityServices(this IServiceCollection services)
    {
        // Stateless and thread-safe, so one instance each.
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ISecureTokenGenerator, SecureTokenGenerator>();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<IAccessTokenService, JwtAccessTokenService>();

        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<IEmailSender, ConsoleEmailSender>();

        return services;
    }

    private static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IRoleService, RoleService>();

        // Scoped so the caller's site assignments are read once per request and shared by
        // every service that request touches.
        services.AddScoped<ISiteScopeProvider, SiteScopeProvider>();
        services.AddScoped<ISiteService, SiteService>();
        services.AddScoped<IAssetCategoryService, AssetCategoryService>();
        services.AddScoped<ILocationService, LocationService>();
        services.AddScoped<IAssetService, AssetService>();
        services.AddScoped<IWorkOrderService, WorkOrderService>();
        services.AddScoped<IMaintenancePlanService, MaintenancePlanService>();
        services.AddScoped<IPpmGenerator, PpmGenerator>();

        // Scoped, like the site scope: which vendor the caller works for is looked up once
        // per request.
        services.AddScoped<IVendorAccess, VendorAccess>();
        services.AddScoped<IVendorService, VendorService>();

        return services;
    }
}
