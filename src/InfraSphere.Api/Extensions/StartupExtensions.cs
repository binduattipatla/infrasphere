using InfraSphere.Infrastructure.Persistence;
using InfraSphere.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

namespace InfraSphere.Api.Extensions;

public static class CorsExtensions
{
    public const string PolicyName = "InfraSphereFrontend";

    /// <summary>
    /// Allows the configured frontend origins, with credentials.
    /// </summary>
    /// <remarks>
    /// Origins come from <c>Cors:AllowedOrigins</c> and are never wildcarded:
    /// <c>AllowAnyOrigin</c> cannot be combined with <c>AllowCredentials</c>, and a
    /// wildcard on an authenticated API is what lets any site on the internet make
    /// requests as your signed-in users.
    /// </remarks>
    public static IServiceCollection AddInfraSphereCors(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? new[] { "http://localhost:5173" };

        services.AddCors(options => options.AddPolicy(PolicyName, policy => policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

        return services;
    }
}

public static class SwaggerExtensions
{
    /// <summary>
    /// Registers the OpenAPI document with a bearer scheme, so the "Authorize" button in
    /// the UI actually attaches the token to try-it-out requests.
    /// </summary>
    public static IServiceCollection AddInfraSphereSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "InfraSphere API",
                Version = "v1",
                Description =
                    "Integrated Facilities Management platform. Sprint 1 covers identity, " +
                    "authentication and role-based access control."
            });

            var scheme = new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Paste the access token returned by /api/v1/auth/login. The 'Bearer ' prefix is added for you.",
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            };

            options.AddSecurityDefinition("Bearer", scheme);
            options.AddSecurityRequirement(new OpenApiSecurityRequirement { [scheme] = Array.Empty<string>() });

            // Include the XML doc comments on controllers and DTOs when the project is
            // built with GenerateDocumentationFile, so the UI carries the same
            // explanations as the source.
            var xmlPath = Path.Combine(AppContext.BaseDirectory, $"{typeof(Program).Assembly.GetName().Name}.xml");
            if (File.Exists(xmlPath))
            {
                options.IncludeXmlComments(xmlPath);
            }
        });

        return services;
    }
}

public static class DatabaseStartupExtensions
{
    /// <summary>
    /// Applies migrations and reconciles reference data at startup.
    /// </summary>
    /// <remarks>
    /// Migrating on startup is convenient for a single-instance dev or demo environment
    /// and wrong for a real one: several instances rolling out at once will race, and a
    /// failed migration takes the app down rather than failing a deployment step. So it
    /// is off unless <c>Database:MigrateOnStartup</c> says otherwise, and production
    /// should run <c>dotnet ef database update</c> as its own release step.
    /// <para>
    /// Seeding is different — it is idempotent and additive, so it runs every time and
    /// keeps the permission catalogue in step with the code.
    /// </para>
    /// </remarks>
    public static async Task InitialiseDatabaseAsync(this WebApplication app, bool forceMigrate = false)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<Program>>();

        try
        {
            if (forceMigrate || app.Configuration.GetValue("Database:MigrateOnStartup", defaultValue: false))
            {
                var db = services.GetRequiredService<InfraSphereDbContext>();
                logger.LogInformation("Applying database migrations…");
                await db.Database.MigrateAsync();
            }

            var seeder = services.GetRequiredService<DatabaseSeeder>();
            await seeder.SeedAsync();
        }
        catch (Exception ex)
        {
            // Starting with an out-of-date schema or no roles would produce confusing
            // failures on every request. Refuse to start instead.
            logger.LogCritical(ex, "Database initialisation failed. The application will not start.");
            throw;
        }
    }
}
