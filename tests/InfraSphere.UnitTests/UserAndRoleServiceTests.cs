using FluentAssertions;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Roles;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Xunit;

namespace InfraSphere.UnitTests;

/// <summary>
/// The two guards that keep an estate administrable, and the rest of user management.
/// </summary>
public sealed class UserServiceTests
{
    private const string Password = "Harbour-Kestrel-7!";

    [Fact]
    public async Task An_administrator_cannot_change_their_own_status()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        harness.ActingAs(admin);

        var result = await harness.Users.UpdateStatusAsync(admin.Id, new UpdateUserStatusRequest { Status = UserStatus.Suspended });

        result.Code.Should().Be(ErrorCodes.CannotModifySelf);
        admin.Status.Should().Be(UserStatus.Active);
    }

    [Fact]
    public async Task An_administrator_cannot_change_their_own_roles()
    {
        // Privilege changes go through a second person. Self-service escalation and
        // self-service demotion are both mistakes waiting to happen.
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        harness.ActingAs(admin);

        var result = await harness.Users.AssignRolesAsync(admin.Id, new AssignRolesRequest { Roles = new[] { SystemRoles.Technician } });

        result.Code.Should().Be(ErrorCodes.CannotModifySelf);
    }

    [Fact]
    public async Task The_last_account_able_to_assign_roles_cannot_be_demoted()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var technician = harness.GivenUser("tech@infrasphere.io", Password, SystemRoles.Technician);
        harness.ActingAs(technician);

        var result = await harness.Users.AssignRolesAsync(admin.Id, new AssignRolesRequest { Roles = new[] { SystemRoles.Technician } });

        result.Code.Should().Be(ErrorCodes.LastAdministrator);
    }

    [Fact]
    public async Task The_last_account_able_to_assign_roles_cannot_be_deactivated()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var technician = harness.GivenUser("tech@infrasphere.io", Password, SystemRoles.Technician);
        harness.ActingAs(technician);

        var result = await harness.Users.UpdateStatusAsync(admin.Id, new UpdateUserStatusRequest { Status = UserStatus.Deactivated });

        result.Code.Should().Be(ErrorCodes.LastAdministrator);
    }

    [Fact]
    public async Task An_administrator_can_be_demoted_while_another_one_remains()
    {
        var harness = new TestHarness();
        var first = harness.GivenUser("first@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var second = harness.GivenUser("second@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        harness.ActingAs(second);

        var result = await harness.Users.AssignRolesAsync(first.Id, new AssignRolesRequest { Roles = new[] { SystemRoles.Technician } });

        result.Succeeded.Should().BeTrue();
        result.Value!.Roles.Should().ContainSingle().Which.Should().Be(SystemRoles.Technician);
    }

    [Fact]
    public async Task Changing_a_users_roles_rotates_their_security_stamp()
    {
        // Otherwise the user keeps their old permissions until their access token expires.
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var technician = harness.GivenUser("tech@infrasphere.io", Password, SystemRoles.Technician);
        harness.ActingAs(admin);
        var stampBefore = technician.SecurityStamp;

        await harness.Users.AssignRolesAsync(technician.Id, new AssignRolesRequest { Roles = new[] { SystemRoles.HelpdeskAgent } });

        technician.SecurityStamp.Should().NotBe(stampBefore);
        harness.Audited(AuditEvents.UserRolesChanged).Should().BeTrue();
    }

    [Fact]
    public async Task Suspending_a_user_rotates_their_security_stamp()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var technician = harness.GivenUser("tech@infrasphere.io", Password, SystemRoles.Technician);
        harness.ActingAs(admin);
        var stampBefore = technician.SecurityStamp;

        await harness.Users.UpdateStatusAsync(technician.Id, new UpdateUserStatusRequest { Status = UserStatus.Suspended, Reason = "Left the company" });

        technician.SecurityStamp.Should().NotBe(stampBefore, "losing access must take effect now, not in 15 minutes");
    }

    [Fact]
    public async Task Reactivating_a_user_clears_a_stale_lockout()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var technician = harness.GivenUser("tech@infrasphere.io", Password, SystemRoles.Technician);
        technician.Status = UserStatus.Suspended;
        technician.AccessFailedCount = 5;
        technician.LockoutEndUtc = harness.Clock.UtcNow.AddHours(1);
        harness.ActingAs(admin);

        await harness.Users.UpdateStatusAsync(technician.Id, new UpdateUserStatusRequest { Status = UserStatus.Active });

        technician.LockoutEndUtc.Should().BeNull();
        technician.AccessFailedCount.Should().Be(0);
    }

    [Fact]
    public async Task Assigning_an_unknown_role_is_refused()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var technician = harness.GivenUser("tech@infrasphere.io", Password, SystemRoles.Technician);
        harness.ActingAs(admin);

        var result = await harness.Users.AssignRolesAsync(technician.Id, new AssignRolesRequest { Roles = new[] { "Sorcerer" } });

        result.Code.Should().Be(ErrorCodes.RoleNotFound);
        result.Message.Should().Contain("Sorcerer");
    }

    [Fact]
    public async Task Assigning_roles_replaces_the_set_rather_than_adding_to_it()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var user = harness.GivenUser("multi@infrasphere.io", Password, SystemRoles.Technician, SystemRoles.HelpdeskAgent);
        harness.ActingAs(admin);

        var result = await harness.Users.AssignRolesAsync(user.Id, new AssignRolesRequest { Roles = new[] { SystemRoles.Requester } });

        result.Value!.Roles.Should().ContainSingle().Which.Should().Be(SystemRoles.Requester);
    }

    [Fact]
    public async Task Creating_a_user_without_a_password_leaves_the_account_unusable_until_they_set_one()
    {
        // The administrator never handles the user's credentials; the user sets their own
        // through forgot-password.
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        harness.ActingAs(admin);

        var result = await harness.Users.CreateAsync(new CreateUserRequest
        {
            Email = "newhire@infrasphere.io",
            FirstName = "New",
            LastName = "Hire",
            Roles = new[] { SystemRoles.Technician }
        });

        result.Succeeded.Should().BeTrue();
        var created = harness.Store.Users.Single(u => u.Email == "newhire@infrasphere.io");
        created.PasswordHash.Should().NotBeNullOrEmpty("an empty hash would be easier to match by accident than a random one");

        var login = await harness.Auth.LoginAsync(new Application.DTOs.Auth.LoginRequest
        {
            Email = "newhire@infrasphere.io",
            Password = Password
        });
        login.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Creating_a_user_with_a_duplicate_email_is_refused()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        harness.ActingAs(admin);

        var result = await harness.Users.CreateAsync(new CreateUserRequest
        {
            Email = "ADMIN@infrasphere.io",
            FirstName = "Duplicate",
            LastName = "Admin"
        });

        result.Code.Should().Be(ErrorCodes.EmailAlreadyInUse);
    }

    [Fact]
    public async Task Getting_a_user_that_does_not_exist_is_a_not_found()
    {
        var harness = new TestHarness();

        var result = await harness.Users.GetByIdAsync(Guid.NewGuid());

        result.Status.Should().Be(ResultStatus.NotFound);
        result.Code.Should().Be(ErrorCodes.UserNotFound);
    }

    [Fact]
    public async Task Editing_a_profile_replaces_the_site_scope_without_duplicating_what_is_kept()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var user = harness.GivenUser("dana@infrasphere.io", Password, SystemRoles.Technician);
        harness.ActingAs(admin);

        var kept = GivenSite(harness, "PHX-01");
        var dropped = GivenSite(harness, "DAL-01");
        var added = GivenSite(harness, "AUS-01");

        var assignedAt = harness.Clock.UtcNow.AddDays(-30);
        user.UserSites.Add(new UserSite { UserId = user.Id, SiteId = kept.Id, AssignedAtUtc = assignedAt });
        user.UserSites.Add(new UserSite { UserId = user.Id, SiteId = dropped.Id, AssignedAtUtc = assignedAt });

        var result = await harness.Users.UpdateAsync(user.Id, new UpdateUserRequest
        {
            FirstName = " Dana ",
            LastName = "Reyes",
            JobTitle = "  ",
            SiteIds = new[] { kept.Id, added.Id }
        });

        result.Succeeded.Should().BeTrue();
        user.FirstName.Should().Be("Dana");
        user.JobTitle.Should().BeNull();
        user.UserSites.Select(us => us.SiteId).Should().BeEquivalentTo(new[] { kept.Id, added.Id });

        // The assignment that was kept is the original row, not a re-inserted copy.
        user.UserSites.Single(us => us.SiteId == kept.Id).AssignedAtUtc.Should().Be(assignedAt);
        harness.Audited(AuditEvents.UserUpdated).Should().BeTrue();
    }

    [Fact]
    public async Task The_primary_site_is_always_in_scope_even_when_not_listed()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var user = harness.GivenUser("dana@infrasphere.io", Password, SystemRoles.Technician);
        harness.ActingAs(admin);
        var primary = GivenSite(harness, "PHX-01");

        var result = await harness.Users.UpdateAsync(user.Id, new UpdateUserRequest
        {
            FirstName = "Dana",
            LastName = "Reyes",
            PrimarySiteId = primary.Id
        });

        result.Succeeded.Should().BeTrue();
        user.PrimarySiteId.Should().Be(primary.Id);
        user.UserSites.Select(us => us.SiteId).Should().Equal(primary.Id);
    }

    [Fact]
    public async Task Editing_a_profile_with_an_unknown_site_changes_nothing()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        var user = harness.GivenUser("dana@infrasphere.io", Password, SystemRoles.Technician);
        harness.ActingAs(admin);

        var result = await harness.Users.UpdateAsync(user.Id, new UpdateUserRequest
        {
            FirstName = "Changed",
            LastName = "Name",
            SiteIds = new[] { Guid.NewGuid() }
        });

        result.Code.Should().Be(ErrorCodes.SiteNotFound);
        user.FirstName.Should().Be("Test");
    }

    private static Site GivenSite(TestHarness harness, string code)
    {
        var site = new Site { Id = Guid.NewGuid(), Code = code, Name = code };
        harness.Store.Sites.Add(site);
        return site;
    }
}

public sealed class RoleServiceTests
{
    private const string Password = "Harbour-Kestrel-7!";

    private static TestHarness AdminHarness()
    {
        var harness = new TestHarness();
        var admin = harness.GivenUser("admin@infrasphere.io", Password, SystemRoles.SystemAdministrator);
        harness.ActingAs(admin);
        return harness;
    }

    [Fact]
    public async Task A_custom_role_can_be_created_with_permissions()
    {
        var harness = AdminHarness();

        var result = await harness.Roles.CreateAsync(new CreateRoleRequest
        {
            Name = "Regional Facility Manager",
            Description = "Facility manager across a region",
            Permissions = new[] { Permissions.Assets.Read, Permissions.Maintenance.Approve }
        });

        result.Succeeded.Should().BeTrue();
        result.Value!.IsSystemRole.Should().BeFalse();
        result.Value.Permissions.Should().BeEquivalentTo(new[] { Permissions.Assets.Read, Permissions.Maintenance.Approve });
    }

    [Fact]
    public async Task Role_names_are_unique_regardless_of_casing()
    {
        var harness = AdminHarness();
        await harness.Roles.CreateAsync(new CreateRoleRequest { Name = "Regional Manager" });

        var duplicate = await harness.Roles.CreateAsync(new CreateRoleRequest { Name = "regional manager" });

        duplicate.Code.Should().Be(ErrorCodes.RoleNameAlreadyInUse);
    }

    [Fact]
    public async Task A_mistyped_permission_is_rejected_rather_than_stored()
    {
        var harness = AdminHarness();

        var result = await harness.Roles.CreateAsync(new CreateRoleRequest
        {
            Name = "Typo Role",
            Permissions = new[] { "assets.reed" }
        });

        result.Code.Should().Be(ErrorCodes.UnknownPermission);
        result.Message.Should().Contain("assets.reed");
    }

    [Fact]
    public async Task A_built_in_role_cannot_be_renamed_or_deleted()
    {
        var harness = AdminHarness();
        var technician = harness.Store.Roles.Single(r => r.Name == SystemRoles.Technician);

        var rename = await harness.Roles.UpdateAsync(technician.Id, new UpdateRoleRequest { Name = "Field Engineer" });
        var delete = await harness.Roles.DeleteAsync(technician.Id);

        rename.Code.Should().Be(ErrorCodes.SystemRoleImmutable);
        delete.Code.Should().Be(ErrorCodes.SystemRoleImmutable);
    }

    [Fact]
    public async Task A_built_in_role_can_be_re_permissioned()
    {
        // What a role may do is configuration an administrator owns. Its name and
        // existence are not.
        var harness = AdminHarness();
        var technician = harness.Store.Roles.Single(r => r.Name == SystemRoles.Technician);

        var result = await harness.Roles.UpdatePermissionsAsync(technician.Id, new UpdateRolePermissionsRequest
        {
            Permissions = new[] { Permissions.Assets.Read, Permissions.Maintenance.Read, Permissions.Helpdesk.Create }
        });

        result.Succeeded.Should().BeTrue();
        result.Value!.Permissions.Should().Contain(Permissions.Helpdesk.Create);
        result.Value.Permissions.Should().NotContain(Permissions.Assets.Update, "a permission left out of the request is revoked");
    }

    [Fact]
    public async Task A_role_still_assigned_to_someone_cannot_be_deleted()
    {
        var harness = AdminHarness();
        var created = await harness.Roles.CreateAsync(new CreateRoleRequest { Name = "Regional Manager" });
        harness.GivenUser("regional@infrasphere.io", Password, "Regional Manager");

        var result = await harness.Roles.DeleteAsync(created.Value!.Id);

        result.Code.Should().Be(ErrorCodes.RoleInUse);
    }

    [Fact]
    public async Task An_unused_custom_role_can_be_deleted()
    {
        var harness = AdminHarness();
        var created = await harness.Roles.CreateAsync(new CreateRoleRequest { Name = "Temporary Role" });

        var result = await harness.Roles.DeleteAsync(created.Value!.Id);

        result.Succeeded.Should().BeTrue();
        harness.Audited(AuditEvents.RoleDeleted).Should().BeTrue();
    }

    [Fact]
    public async Task The_permission_picker_is_grouped_by_module_with_platform_first()
    {
        var harness = AdminHarness();

        var result = await harness.Roles.ListPermissionsAsync();

        result.Value![0].Module.Should().Be("Platform");
        result.Value.Sum(m => m.Permissions.Count).Should().Be(Permissions.All.Count);
        result.Value.SelectMany(m => m.Permissions).Select(p => p.Name).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task The_role_list_reports_how_many_users_hold_each_role()
    {
        var harness = AdminHarness();
        harness.GivenUser("t1@infrasphere.io", Password, SystemRoles.Technician);
        harness.GivenUser("t2@infrasphere.io", Password, SystemRoles.Technician);

        var result = await harness.Roles.ListAsync();

        var roles = result.Value!;
        roles.Single(r => r.Name == SystemRoles.Technician).UserCount.Should().Be(2);
        roles.Single(r => r.Name == SystemRoles.SystemAdministrator).UserCount.Should().Be(1);
    }

    [Fact]
    public async Task The_only_role_granting_role_assignment_cannot_lose_it()
    {
        // The guard on users stops the last administrator being demoted. This is the
        // same hole from the other side: leave the user alone and gut their role.
        var harness = AdminHarness();
        var administrator = harness.Store.Roles.Single(r => r.Name == SystemRoles.SystemAdministrator);

        var result = await harness.Roles.UpdatePermissionsAsync(administrator.Id, new UpdateRolePermissionsRequest
        {
            Permissions = Permissions.AllNames.Where(p => p != Permissions.Users.AssignRoles).ToArray()
        });

        result.Status.Should().Be(ResultStatus.Forbidden);
        result.Code.Should().Be(ErrorCodes.LastAdministrator);
        administrator.RolePermissions.Should().Contain(rp => rp.Permission.Name == Permissions.Users.AssignRoles);
    }

    [Fact]
    public async Task A_role_can_lose_role_assignment_when_someone_holds_it_through_another_role()
    {
        var harness = AdminHarness();
        var administrator = harness.Store.Roles.Single(r => r.Name == SystemRoles.SystemAdministrator);

        var delegated = await harness.Roles.CreateAsync(new CreateRoleRequest
        {
            Name = "Access Administrator",
            Permissions = new[] { Permissions.Users.Read, Permissions.Users.AssignRoles }
        });
        delegated.Succeeded.Should().BeTrue();
        harness.GivenUser("access.admin@infrasphere.io", Password, "Access Administrator");

        var result = await harness.Roles.UpdatePermissionsAsync(administrator.Id, new UpdateRolePermissionsRequest
        {
            Permissions = Permissions.AllNames.Where(p => p != Permissions.Users.AssignRoles).ToArray()
        });

        result.Succeeded.Should().BeTrue();
        result.Value!.Permissions.Should().NotContain(Permissions.Users.AssignRoles);
    }

    [Fact]
    public async Task A_suspended_holder_of_another_role_does_not_count_towards_the_guard()
    {
        var harness = AdminHarness();
        var administrator = harness.Store.Roles.Single(r => r.Name == SystemRoles.SystemAdministrator);

        await harness.Roles.CreateAsync(new CreateRoleRequest
        {
            Name = "Access Administrator",
            Permissions = new[] { Permissions.Users.AssignRoles }
        });
        var suspended = harness.GivenUser("access.admin@infrasphere.io", Password, "Access Administrator");
        suspended.Status = UserStatus.Suspended;

        var result = await harness.Roles.UpdatePermissionsAsync(administrator.Id, new UpdateRolePermissionsRequest
        {
            Permissions = new[] { Permissions.Users.Read }
        });

        result.Code.Should().Be(ErrorCodes.LastAdministrator);
    }

    [Fact]
    public async Task Repermissioning_a_role_that_never_granted_role_assignment_is_not_guarded()
    {
        var harness = AdminHarness();
        var technician = harness.Store.Roles.Single(r => r.Name == SystemRoles.Technician);

        var result = await harness.Roles.UpdatePermissionsAsync(technician.Id, new UpdateRolePermissionsRequest
        {
            Permissions = new[] { Permissions.Assets.Read }
        });

        result.Succeeded.Should().BeTrue();
        result.Value!.Permissions.Should().Equal(Permissions.Assets.Read);
    }
}

/// <summary>
/// Guards the permission catalogue itself. These catch the mistakes that would otherwise
/// only show up as a role silently missing an ability in production.
/// </summary>
public sealed class PermissionCatalogueTests
{
    [Fact]
    public void Every_permission_name_is_unique()
    {
        Permissions.All.Select(p => p.Name).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Every_permission_is_named_module_dot_action()
    {
        Permissions.All.Should().OnlyContain(p =>
            p.Name.Contains('.') &&
            p.Name == p.Name.ToLowerInvariant() &&
            !p.Name.StartsWith('.') &&
            !p.Name.EndsWith('.'));
    }

    [Fact]
    public void Every_permission_has_a_module_and_a_description()
    {
        Permissions.All.Should().OnlyContain(p =>
            !string.IsNullOrWhiteSpace(p.Module) && !string.IsNullOrWhiteSpace(p.Description));
    }

    [Fact]
    public void Every_permission_a_system_role_grants_exists_in_the_catalogue()
    {
        // A typo here would leave the role quietly missing that ability, with no error
        // anywhere — the seeder logs a warning and moves on.
        var granted = SystemRoles.All.SelectMany(r => r.Permissions).Distinct();

        granted.Should().OnlyContain(name => Permissions.IsKnown(name));
    }

    [Fact]
    public void The_system_administrator_holds_every_permission()
    {
        var administrator = SystemRoles.All.Single(r => r.Name == SystemRoles.SystemAdministrator);

        administrator.Permissions.Should().BeEquivalentTo(Permissions.All.Select(p => p.Name));
    }

    [Fact]
    public void The_default_self_registration_role_exists()
    {
        SystemRoles.All.Select(r => r.Name).Should().Contain(SystemRoles.DefaultSelfRegistrationRole);
    }

    [Fact]
    public void The_read_only_auditor_can_only_read()
    {
        var auditor = SystemRoles.All.Single(r => r.Name == SystemRoles.ReadOnlyAuditor);

        auditor.Permissions.Should().OnlyContain(name => name.EndsWith(".read", StringComparison.Ordinal));
    }

    [Fact]
    public void A_requester_cannot_reach_any_administrative_permission()
    {
        var requester = SystemRoles.All.Single(r => r.Name == SystemRoles.Requester);

        requester.Permissions.Should().NotContain(Permissions.Users.Create);
        requester.Permissions.Should().NotContain(Permissions.Roles.Manage);
        requester.Permissions.Should().NotContain(Permissions.Platform.GlobalScope);
    }

    [Fact]
    public void A_vendor_user_cannot_see_the_user_directory()
    {
        // External contacts share the platform with staff; nothing about the estate's
        // people should be reachable from a vendor account.
        var vendor = SystemRoles.All.Single(r => r.Name == SystemRoles.VendorUser);

        vendor.Permissions.Should().NotContain(Permissions.Users.Read);
        vendor.Permissions.Should().NotContain(Permissions.Audit.Read);
        vendor.Permissions.Should().NotContain(Permissions.Sites.Read);
    }

    [Fact]
    public void Every_role_name_is_unique()
    {
        SystemRoles.All.Select(r => r.Name).Should().OnlyHaveUniqueItems();
    }
}
