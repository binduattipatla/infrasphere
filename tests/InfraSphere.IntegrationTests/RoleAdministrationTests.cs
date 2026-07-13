using System.Net.Http.Json;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Roles;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;

namespace InfraSphere.IntegrationTests;

/// <summary>Role administration and the permission catalogue.</summary>
[Collection(ApiCollection.Name)]
public sealed class RoleAdministrationTests
{
    private readonly InfraSphereApiFactory _api;

    public RoleAdministrationTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task The_seeded_roles_are_listed_with_their_counts()
    {
        using var admin = await _api.AdminClientAsync();

        var response = await admin.GetAsync("/api/v1/roles");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var roles = await response.ReadAsync<List<RoleSummaryResponse>>();

        roles.Where(r => r.IsSystemRole).Select(r => r.Name)
            .Should().BeEquivalentTo(SystemRoles.All.Select(r => r.Name));

        var administrator = roles.Single(r => r.Name == SystemRoles.SystemAdministrator);
        administrator.PermissionCount.Should().Be(Permissions.All.Count);
        administrator.UserCount.Should().BeGreaterOrEqualTo(1);

        roles.Single(r => r.Name == SystemRoles.Requester).PermissionCount.Should().Be(2);
    }

    [Fact]
    public async Task The_catalogue_is_grouped_by_module_in_declared_order()
    {
        using var admin = await _api.AdminClientAsync();

        var response = await admin.GetAsync("/api/v1/roles/permissions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var modules = await response.ReadAsync<List<PermissionModuleResponse>>();

        modules.Select(m => m.Module).Should().Equal(
            Permissions.Modules.Platform,
            Permissions.Modules.Assets,
            Permissions.Modules.Maintenance,
            Permissions.Modules.Vendors,
            Permissions.Modules.Helpdesk,
            Permissions.Modules.Compliance,
            Permissions.Modules.Space);

        modules.SelectMany(m => m.Permissions).Select(p => p.Name)
            .Should().BeEquivalentTo(Permissions.AllNames);
    }

    [Fact]
    public async Task A_custom_role_can_be_created_renamed_repermissioned_and_deleted()
    {
        using var admin = await _api.AdminClientAsync();
        var name = $"Night Shift {Guid.NewGuid():N}"[..30];

        var create = await admin.PostAsJsonAsync("/api/v1/roles", new CreateRoleRequest
        {
            Name = name,
            Description = "Out-of-hours cover",
            Permissions = new[] { Permissions.Assets.Read, Permissions.Maintenance.Read }
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);

        var role = await create.ReadAsync<RoleDetailResponse>();
        role.IsSystemRole.Should().BeFalse();
        role.Permissions.Should().Equal(Permissions.Assets.Read, Permissions.Maintenance.Read);

        var fetched = await admin.GetAsync(create.Headers.Location);
        fetched.StatusCode.Should().Be(HttpStatusCode.OK);

        var rename = await admin.PutJsonAsync($"/api/v1/roles/{role.Id}", new UpdateRoleRequest { Name = name + " B", Description = null });
        rename.StatusCode.Should().Be(HttpStatusCode.OK);
        var renamed = await rename.ReadAsync<RoleDetailResponse>();
        renamed.Name.Should().Be(name + " B");
        renamed.Description.Should().BeNull();

        // The set is replaced: assets.read goes, helpdesk.read arrives, maintenance.read stays.
        var permissions = await admin.PutJsonAsync($"/api/v1/roles/{role.Id}/permissions", new UpdateRolePermissionsRequest
        {
            Permissions = new[] { Permissions.Maintenance.Read, Permissions.Helpdesk.Read }
        });
        permissions.StatusCode.Should().Be(HttpStatusCode.OK);
        (await permissions.ReadAsync<RoleDetailResponse>()).Permissions
            .Should().Equal(Permissions.Helpdesk.Read, Permissions.Maintenance.Read);

        var delete = await admin.DeleteAsync($"/api/v1/roles/{role.Id}");
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);

        await (await admin.GetAsync($"/api/v1/roles/{role.Id}"))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.RoleNotFound);
    }

    [Fact]
    public async Task A_role_name_is_unique_whatever_its_case()
    {
        using var admin = await _api.AdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/roles", new CreateRoleRequest { Name = "TECHNICIAN" });

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.RoleNameAlreadyInUse);
    }

    [Fact]
    public async Task A_permission_that_is_not_in_the_catalogue_is_refused_by_name()
    {
        using var admin = await _api.AdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/roles", new CreateRoleRequest
        {
            Name = $"Typo {Guid.NewGuid():N}"[..20],
            Permissions = new[] { Permissions.Assets.Read, "assets.raed" }
        });

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.UnknownPermission);
        problem.Errors.Should().ContainKey("permissions").WhoseValue.Should().Equal("assets.raed");
    }

    [Fact]
    public async Task A_built_in_role_can_be_repermissioned_but_not_renamed_or_deleted()
    {
        using var admin = await _api.AdminClientAsync();
        var roles = await (await admin.GetAsync("/api/v1/roles")).ReadAsync<List<RoleSummaryResponse>>();
        var auditor = roles.Single(r => r.Name == SystemRoles.ReadOnlyAuditor);

        var rename = await admin.PutJsonAsync($"/api/v1/roles/{auditor.Id}", new UpdateRoleRequest { Name = "External Auditor" });
        await rename.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.SystemRoleImmutable);

        var delete = await admin.DeleteAsync($"/api/v1/roles/{auditor.Id}");
        await delete.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.SystemRoleImmutable);

        // Same name, new description: allowed.
        var describe = await admin.PutJsonAsync($"/api/v1/roles/{auditor.Id}",
            new UpdateRoleRequest { Name = SystemRoles.ReadOnlyAuditor, Description = "Read-only access for audit" });
        describe.StatusCode.Should().Be(HttpStatusCode.OK);

        var before = await (await admin.GetAsync($"/api/v1/roles/{auditor.Id}")).ReadAsync<RoleDetailResponse>();
        var widened = before.Permissions.Append(Permissions.Users.Read).Distinct().ToArray();

        var repermission = await admin.PutJsonAsync($"/api/v1/roles/{auditor.Id}/permissions",
            new UpdateRolePermissionsRequest { Permissions = widened });
        repermission.StatusCode.Should().Be(HttpStatusCode.OK);
        (await repermission.ReadAsync<RoleDetailResponse>()).Permissions.Should().Contain(Permissions.Users.Read);

        // Put it back, so the role matches its definition for every other test.
        var restore = await admin.PutJsonAsync($"/api/v1/roles/{auditor.Id}/permissions",
            new UpdateRolePermissionsRequest { Permissions = before.Permissions });
        restore.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_role_someone_still_holds_cannot_be_deleted()
    {
        using var admin = await _api.AdminClientAsync();
        var name = $"In Use {Guid.NewGuid():N}"[..24];

        var create = await admin.PostAsJsonAsync("/api/v1/roles", new CreateRoleRequest { Name = name });
        var role = await create.ReadAsync<RoleDetailResponse>();

        var holder = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = InfraSphereApiFactory.UniqueEmail(),
            FirstName = "Role",
            LastName = "Holder",
            Roles = new[] { name }
        });
        var user = await holder.ReadAsync<UserDetailResponse>();

        var refused = await admin.DeleteAsync($"/api/v1/roles/{role.Id}");
        var problem = await refused.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.RoleInUse);
        problem.Detail.Should().Contain("1 user");

        // Reassign the holder and the delete goes through.
        await admin.PutJsonAsync($"/api/v1/users/{user.Id}/roles", new AssignRolesRequest { Roles = Array.Empty<string>() });
        (await admin.DeleteAsync($"/api/v1/roles/{role.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_only_role_that_can_assign_roles_cannot_have_that_ability_removed()
    {
        using var admin = await _api.AdminClientAsync();
        var roles = await (await admin.GetAsync("/api/v1/roles")).ReadAsync<List<RoleSummaryResponse>>();
        var administrator = roles.Single(r => r.Name == SystemRoles.SystemAdministrator);

        var response = await admin.PutJsonAsync($"/api/v1/roles/{administrator.Id}/permissions", new UpdateRolePermissionsRequest
        {
            Permissions = Permissions.AllNames.Where(p => p != Permissions.Users.AssignRoles).ToArray()
        });

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.LastAdministrator);

        var after = await (await admin.GetAsync($"/api/v1/roles/{administrator.Id}")).ReadAsync<RoleDetailResponse>();
        after.Permissions.Should().Contain(Permissions.Users.AssignRoles);
    }
}
