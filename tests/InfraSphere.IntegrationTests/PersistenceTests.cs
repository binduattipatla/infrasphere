using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using InfraSphere.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// Migrations, seeding and the identity mapping against the real provider.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PersistenceTests
{
    private readonly InfraSphereApiFactory _api;

    public PersistenceTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task Every_migration_applies_to_an_empty_database()
    {
        await _api.WithDbAsync(async db =>
        {
            var applied = await db.Database.GetAppliedMigrationsAsync();
            var pending = await db.Database.GetPendingMigrationsAsync();

            applied.Should().HaveCount(db.Database.GetMigrations().Count());
            applied.Should().Contain(m => m.EndsWith("_InitialCreate", StringComparison.Ordinal));
            applied.Should().Contain(m => m.EndsWith("_AddAssetMaster", StringComparison.Ordinal));
            pending.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task The_seeder_matches_the_catalogue_and_is_safe_to_run_again()
    {
        await using var scope = _api.Services.CreateAsyncScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();

        // The host already ran it once at startup. Twice more must change nothing.
        await seeder.SeedAsync();
        await seeder.SeedAsync();

        await _api.WithDbAsync(async db =>
        {
            var permissions = await db.Permissions.AsNoTracking().Select(p => p.Name).ToListAsync();
            permissions.Should().BeEquivalentTo(Permissions.AllNames);

            var systemRoles = await db.Roles.AsNoTracking().Where(r => r.IsSystemRole).Select(r => r.Name).ToListAsync();
            systemRoles.Should().BeEquivalentTo(SystemRoles.All.Select(r => r.Name));

            // Exactly one bootstrap administrator, however many times the seeder runs.
            var admins = await db.Users.AsNoTracking()
                .CountAsync(u => u.NormalizedEmail == InfraSphereApiFactory.AdminEmail.ToUpperInvariant());
            admins.Should().Be(1);
        });
    }

    [Fact]
    public async Task Each_seeded_role_holds_exactly_the_permissions_its_definition_lists()
    {
        await _api.WithDbAsync(async db =>
        {
            var roles = await db.Roles.AsNoTracking()
                .Where(r => r.IsSystemRole)
                .Select(r => new
                {
                    r.Name,
                    Permissions = r.RolePermissions.Select(rp => rp.Permission.Name).ToList()
                })
                .ToListAsync();

            foreach (var definition in SystemRoles.All)
            {
                roles.Single(r => r.Name == definition.Name).Permissions
                    .Should().BeEquivalentTo(definition.Permissions, $"{definition.Name} should match SystemRoles");
            }
        });
    }

    [Fact]
    public async Task A_value_equal_to_the_clr_default_is_stored_rather_than_replaced_by_the_column_default()
    {
        // status defaults to Active and is_active to true in the database, while the CLR
        // defaults are PendingActivation and false. Without a sentinel EF leaves those
        // values out of the INSERT and the database fills in the opposite.
        var userId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var email = InfraSphereApiFactory.UniqueEmail();

        await _api.WithDbAsync(async db =>
        {
            db.Users.Add(new User
            {
                Id = userId,
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                PasswordHash = "not-a-real-hash",
                FirstName = "Pending",
                LastName = "Person",
                Status = UserStatus.PendingActivation
            });

            db.Sites.Add(new Site { Id = siteId, Code = $"OFF-{Guid.NewGuid():N}"[..16], Name = "Closed site", IsActive = false });

            await db.SaveChangesAsync();
        });

        await _api.WithDbAsync(async db =>
        {
            (await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId)).Status.Should().Be(UserStatus.PendingActivation);
            (await db.Sites.AsNoTracking().SingleAsync(s => s.Id == siteId)).IsActive.Should().BeFalse();
        });
    }

    [Fact]
    public async Task Timestamps_are_stamped_on_save_and_creation_is_never_rewritten()
    {
        var site = await _api.GivenSiteAsync();

        site.CreatedAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        site.UpdatedAtUtc.Should().BeNull();

        await _api.WithDbAsync(async db =>
        {
            var tracked = await db.Sites.SingleAsync(s => s.Id == site.Id);
            tracked.Name = "Renamed";
            tracked.CreatedAtUtc = DateTime.UtcNow.AddYears(-10);
            await db.SaveChangesAsync();
        });

        await _api.WithDbAsync(async db =>
        {
            var reloaded = await db.Sites.AsNoTracking().SingleAsync(s => s.Id == site.Id);
            reloaded.Name.Should().Be("Renamed");
            reloaded.UpdatedAtUtc.Should().NotBeNull();
            reloaded.CreatedAtUtc.Should().BeCloseTo(site.CreatedAtUtc, TimeSpan.FromMilliseconds(1));
        });
    }

    [Fact]
    public async Task Employee_numbers_are_unique_when_present_and_unlimited_when_absent()
    {
        var number = $"E-{Guid.NewGuid():N}"[..20];

        // Any number of accounts may have no employee number.
        await _api.WithDbAsync(async db =>
        {
            db.Users.Add(NewUser(employeeNumber: null));
            db.Users.Add(NewUser(employeeNumber: null));
            db.Users.Add(NewUser(number));
            await db.SaveChangesAsync();
        });

        var duplicate = () => _api.WithDbAsync(async db =>
        {
            db.Users.Add(NewUser(number));
            await db.SaveChangesAsync();
        });

        (await duplicate.Should().ThrowAsync<DbUpdateException>())
            .WithInnerException<PostgresException>()
            .Which.ConstraintName.Should().Be("ix_users_employee_number");
    }

    [Fact]
    public async Task Deleting_a_user_keeps_the_audit_trail_readable()
    {
        var user = await _api.RegisterAsync();

        await _api.WithDbAsync(async db =>
        {
            db.Users.Remove(await db.Users.SingleAsync(u => u.Id == user.Id));
            await db.SaveChangesAsync();
        });

        await _api.WithDbAsync(async db =>
        {
            var entries = await db.AuditLogs.AsNoTracking()
                .Where(a => a.ActorEmail == user.Email)
                .ToListAsync();

            // The rows survive; the foreign key went null and the email still says who.
            entries.Should().NotBeEmpty();
            entries.Should().OnlyContain(a => a.UserId == null);

            (await db.RefreshTokens.AsNoTracking().AnyAsync(t => t.UserId == user.Id)).Should().BeFalse();
        });
    }

    private static User NewUser(string? employeeNumber)
    {
        var email = InfraSphereApiFactory.UniqueEmail();

        return new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            PasswordHash = "not-a-real-hash",
            FirstName = "Employee",
            LastName = "Number",
            EmployeeNumber = employeeNumber,
            Status = UserStatus.Active
        };
    }
}
