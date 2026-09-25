using System.Text;
using System.Text.Json.Serialization;
using InfraSphere.Api.Authorization;
using InfraSphere.Api.Common;
using InfraSphere.Api.Extensions;
using InfraSphere.Api.Middleware;
using InfraSphere.Application.Abstractions;
using InfraSphere.Application.Common;
using InfraSphere.Infrastructure.Extensions;
using InfraSphere.Infrastructure.Persistence;
using InfraSphere.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Environment variables win over appsettings, and __ is the nesting separator, so the JWT
// signing key can be supplied as InfraSphere_Jwt__SigningKey without a config file.
builder.Configuration.AddEnvironmentVariables(prefix: "InfraSphere_");

builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// ---------------------------------------------------------------------
// Services
// ---------------------------------------------------------------------

builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());

builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IRequestContext, RequestContext>();

// Raises planned maintenance on a timer. Idempotent, so safe however many instances run it.
builder.Services.AddHostedService<InfraSphere.Api.BackgroundJobs.PpmScheduler>();
builder.Services.AddHostedService<InfraSphere.Api.BackgroundJobs.HelpdeskScheduler>();

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        // Enums cross the wire as names, not integers: "Suspended" survives a renumbering
        // and is readable in a log, where 2 is neither.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

// Model-binding failures are shaped like every other error the API returns, so a client
// has one error format to handle rather than two.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    // Without this, MVC turns a bare 404 or 415 from a controller into its own problem
    // document, which has no `code`. Left bare, the status-code handler below writes ours.
    options.SuppressMapClientErrors = true;

    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .ToDictionary(
                entry => entry.Key,
                entry => entry.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

        return new ApiProblemResult(ApiProblem.Create(
            context.HttpContext,
            StatusCodes.Status400BadRequest,
            ErrorCodes.InvalidRequest,
            "One or more fields are invalid.",
            errors));
    };
});

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Off by default, .NET rewrites short claim names into long schemas.xmlsoap.org
        // URIs. Turning it off keeps "sub" as "sub" and matches what the token actually says.
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            // Default is five minutes, which quietly extends every token's life. Ours is
            // seconds: enough for clock drift, not enough to matter.
            ClockSkew = jwtOptions.ClockSkew,
            NameClaimType = InfraSphereClaims.Name,
            RoleClaimType = InfraSphereClaims.Role
        };

        options.Events = new JwtBearerEvents
        {
            // Runs after signature and lifetime checks pass. This is where a token whose
            // user has since been deactivated or re-permissioned is rejected.
            OnTokenValidated = SecurityStampValidator.ValidateAsync
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

builder.Services.AddInfraSphereCors(builder.Configuration);
builder.Services.AddInfraSphereSwagger();

builder.Services
    .AddHealthChecks()
    .AddDbContextCheck<InfraSphereDbContext>("database", tags: new[] { "ready" });

// Behind a reverse proxy or load balancer the connection's address is the proxy's. With
// this on, X-Forwarded-For and -Proto from the configured proxies are trusted, so audit
// entries record the real client and HTTPS redirection sees the real scheme.
var forwarded = builder.Configuration.GetSection("ForwardedHeaders");
var forwardedHeadersEnabled = forwarded.GetValue("Enabled", defaultValue: false);
if (forwardedHeadersEnabled)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = forwarded.GetValue("ForwardLimit", defaultValue: 1);

        foreach (var proxy in forwarded.GetSection("KnownProxies").Get<string[]>() ?? Array.Empty<string>())
        {
            options.KnownProxies.Add(System.Net.IPAddress.Parse(proxy));
        }

        foreach (var network in forwarded.GetSection("KnownNetworks").Get<string[]>() ?? Array.Empty<string>())
        {
            var parts = network.Split('/');
            options.KnownNetworks.Add(new IPNetwork(System.Net.IPAddress.Parse(parts[0]), int.Parse(parts[1])));
        }
    });
}

var app = builder.Build();

// `dotnet InfraSphere.Api.dll --migrate-only` applies migrations and seeds, then exits:
// the release step that lets Database:MigrateOnStartup stay off in production.
if (args.Contains("--migrate-only"))
{
    await app.InitialiseDatabaseAsync(forceMigrate: true);
    return;
}

if (forwardedHeadersEnabled)
{
    // First of all, so everything after it sees the client's address and scheme.
    app.UseForwardedHeaders();
}

// ---------------------------------------------------------------------
// Pipeline
// ---------------------------------------------------------------------

// First, so the correlation id is on every log line the request produces — including the
// ones written by the two middlewares below.
app.UseCorrelationId();

// One summary line per request. Outside the exception handler, so a fault is logged with
// the 500 it became rather than as a request that never completed.
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = RequestLogging.Enrich;
    options.GetLevel = RequestLogging.LevelFor;
});

// Catches faults from everything after it.
app.UseInfraSphereExceptionHandling();

// A 401 from the bearer handler, a 403 from a policy, a 404 for an unknown route: the
// framework sends these with no body. This gives them the same error document as every
// other failure, so a client never has to handle an empty response.
app.UseStatusCodePages(RequestLogging.WriteStatusCodeProblemAsync);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "InfraSphere API v1");
        options.DocumentTitle = "InfraSphere API";
    });
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Before authentication: a browser's preflight is unauthenticated by definition, and a
// CORS rejection should not look like an auth failure.
app.UseCors(CorsExtensions.PolicyName);

app.UseAuthentication();
app.UseUserLogContext();
app.UseAuthorization();

app.MapControllers();

// Liveness: is the process up? Deliberately does not touch the database — a failing
// dependency should not get the container killed and restarted into the same failure.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

// Readiness: should this instance receive traffic? Includes the database check.
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

await app.InitialiseDatabaseAsync();

app.Run();

/// <summary>
/// Exposed so the integration test project can drive the app through
/// <c>WebApplicationFactory&lt;Program&gt;</c>. A top-level-statements Program class is
/// internal by default, which the factory cannot reach.
/// </summary>
public partial class Program
{
    protected Program()
    {
    }
}
