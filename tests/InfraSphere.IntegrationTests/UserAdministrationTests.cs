using System.Net.Http.Json;
using System.Text.Json;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Constants;
using InfraSphere.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// The user directory and account administration, through the real EF Core provider —
/// which is where the queries, projections and collection updates the fakes cannot
/// exercise actually run.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class UserAdministrationTests
{
    private readonly InfraSphereApiFactory _api;

    public UserAdministrationTests(InfraSphereApiFactory api) => _api = api;

    [Fact]
    public async Task Creating_a_user_returns_201_with_a_location_that_resolves()
    {
        using var admin = await _api.AdminClientAsync();
        var email = InfraSphereApiFactory.UniqueEmail();

        var response = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = email,
            Password = InfraSphereApiFactory.DefaultPassword,
            FirstName = "  Priya ",
            LastName = "Nair",
            JobTitle = "Technician",
            EmployeeNumber = $"E-{Guid.NewGuid():N}"[..20],
            Roles = new[] { SystemRoles.Technician, SystemRoles.HelpdeskAgent }
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/json");

        var created = await response.ReadAsync<UserDetailResponse>();
        created.Email.Should().Be(email);
        created.FirstName.Should().Be("Priya");
        created.FullName.Should().Be("Priya Nair");
        created.Status.Should().Be("Active");
        created.EmailConfirmed.Should().BeTrue();
        created.Roles.Should().Equal(SystemRoles.HelpdeskAgent, SystemRoles.Technician);
        created.Permissions.Should().Contain(Permissions.Assets.Update).And.Contain(Permissions.Helpdesk.Resolve);
        created.Permissions.Should().OnlyHaveUniqueItems();
        created.CreatedAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        response.Headers.Location.Should().NotBeNull();
        var fetched = await admin.GetAsync(response.Headers.Location);
        fetched.StatusCode.Should().Be(HttpStatusCode.OK);
        (await fetched.ReadAsync<UserDetailResponse>()).Id.Should().Be(created.Id);

        await _api.WithDbAsync(async db =>
        {
            var audit = await db.AuditLogs.AsNoTracking()
                .SingleAsync(a => a.EventType == AuditEvents.UserCreated && a.EntityId == created.Id.ToString());

            audit.ActorEmail.Should().Be(InfraSphereApiFactory.AdminEmail);
            audit.Succeeded.Should().BeTrue();
            audit.Details.Should().Contain(email);
        });
    }

    [Fact]
    public async Task An_account_created_without_a_password_cannot_be_signed_into_until_one_is_set()
    {
        using var admin = await _api.AdminClientAsync();
        var email = InfraSphereApiFactory.UniqueEmail();

        var response = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = email,
            FirstName = "Invited",
            LastName = "User",
            Roles = new[] { SystemRoles.Requester }
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        using var anonymous = _api.Anonymous();
        var login = await anonymous.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest { Email = email, Password = InfraSphereApiFactory.DefaultPassword });
        login.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // The user sets their own through the reset flow, so the administrator never knows it.
        await anonymous.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest { Email = email });
        var reset = await anonymous.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest
        {
            Token = _api.Email.ResetTokenFor(email),
            NewPassword = InfraSphereApiFactory.DefaultPassword,
            ConfirmPassword = InfraSphereApiFactory.DefaultPassword
        });
        reset.StatusCode.Should().Be(HttpStatusCode.OK);

        (await _api.LoginAsync(email, InfraSphereApiFactory.DefaultPassword)).User.Email.Should().Be(email);
    }

    [Fact]
    public async Task Duplicate_addresses_and_employee_numbers_are_conflicts()
    {
        using var admin = await _api.AdminClientAsync();
        var email = InfraSphereApiFactory.UniqueEmail();
        var employeeNumber = $"E-{Guid.NewGuid():N}"[..20];

        var first = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = email,
            FirstName = "First",
            LastName = "Holder",
            EmployeeNumber = employeeNumber
        });
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var sameEmail = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = email.ToUpperInvariant(),
            FirstName = "Second",
            LastName = "Claimant"
        });
        await sameEmail.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.EmailAlreadyInUse);

        var sameNumber = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = InfraSphereApiFactory.UniqueEmail(),
            FirstName = "Second",
            LastName = "Claimant",
            EmployeeNumber = employeeNumber
        });
        await sameNumber.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.EmployeeNumberAlreadyInUse);
    }

    [Fact]
    public async Task Unknown_roles_sites_and_users_are_reported_by_name()
    {
        using var admin = await _api.AdminClientAsync();

        var unknownRole = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = InfraSphereApiFactory.UniqueEmail(),
            FirstName = "No",
            LastName = "Role",
            Roles = new[] { "Chief Imaginary Officer" }
        });
        var roleProblem = await unknownRole.ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.RoleNotFound);
        roleProblem.Detail.Should().Contain("Chief Imaginary Officer");

        var missingSite = Guid.NewGuid();
        var unknownSite = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = InfraSphereApiFactory.UniqueEmail(),
            FirstName = "No",
            LastName = "Site",
            SiteIds = new[] { missingSite }
        });
        var siteProblem = await unknownSite.ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.SiteNotFound);
        siteProblem.Detail.Should().Contain(missingSite.ToString());

        await (await admin.GetAsync($"/api/v1/users/{Guid.NewGuid()}"))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.UserNotFound);
    }

    // -----------------------------------------------------------------
    // The directory
    // -----------------------------------------------------------------

    [Fact]
    public async Task The_directory_filters_sorts_and_pages()
    {
        using var admin = await _api.AdminClientAsync();
        var marker = $"zq{Guid.NewGuid():N}"[..14];

        foreach (var (first, role) in new[] { ("Alpha", SystemRoles.Technician), ("Bravo", SystemRoles.Technician), ("Charlie", SystemRoles.HelpdeskAgent) })
        {
            var created = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
            {
                Email = $"{first.ToLowerInvariant()}.{marker}@integration.test",
                FirstName = first,
                LastName = marker,
                Roles = new[] { role }
            });
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        // Search is case-insensitive and matches the surname.
        var pageOne = await ReadPageAsync(admin, $"/api/v1/users?search={marker.ToUpperInvariant()}&pageSize=2&sortBy=name");
        pageOne.GetProperty("totalCount").GetInt32().Should().Be(3);
        pageOne.GetProperty("totalPages").GetInt32().Should().Be(2);
        pageOne.GetProperty("page").GetInt32().Should().Be(1);
        pageOne.GetProperty("hasNext").GetBoolean().Should().BeTrue();
        pageOne.GetProperty("hasPrevious").GetBoolean().Should().BeFalse();
        Names(pageOne).Should().Equal($"Alpha {marker}", $"Bravo {marker}");

        var pageTwo = await ReadPageAsync(admin, $"/api/v1/users?search={marker}&pageSize=2&page=2&sortBy=name");
        pageTwo.GetProperty("hasNext").GetBoolean().Should().BeFalse();
        Names(pageTwo).Should().Equal($"Charlie {marker}");

        var descending = await ReadPageAsync(admin, $"/api/v1/users?search={marker}&sortBy=email&sortDescending=true");
        Names(descending).Should().Equal($"Charlie {marker}", $"Bravo {marker}", $"Alpha {marker}");

        var byRole = await ReadPageAsync(admin, $"/api/v1/users?search={marker}&role={Uri.EscapeDataString(SystemRoles.Technician)}");
        Names(byRole).Should().BeEquivalentTo($"Alpha {marker}", $"Bravo {marker}");
        byRole.GetProperty("items")[0].GetProperty("roles")[0].GetString().Should().Be(SystemRoles.Technician);

        var byStatus = await ReadPageAsync(admin, $"/api/v1/users?search={marker}&status=Suspended");
        byStatus.GetProperty("totalCount").GetInt32().Should().Be(0);
        byStatus.GetProperty("items").GetArrayLength().Should().Be(0);

        var neverSignedIn = await ReadPageAsync(admin, $"/api/v1/users?search={marker}&sortBy=lastLogin");
        neverSignedIn.GetProperty("totalCount").GetInt32().Should().Be(3);
    }

    [Theory]
    [InlineData("pageSize=500", "pageSize")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("page=0", "page")]
    [InlineData("sortBy=favouriteColour", "sortBy")]
    [InlineData("status=Vanished", "status")]
    [InlineData("siteId=not-a-guid", "siteId")]
    public async Task A_bad_query_parameter_is_a_400_that_names_the_parameter(string query, string field)
    {
        using var admin = await _api.AdminClientAsync();

        var response = await admin.GetAsync($"/api/v1/users?{query}");

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        problem.Errors.Should().ContainKey(field);
    }

    // -----------------------------------------------------------------
    // Editing
    // -----------------------------------------------------------------

    [Fact]
    public async Task Editing_a_profile_replaces_the_site_scope_with_exactly_what_was_sent()
    {
        using var admin = await _api.AdminClientAsync();
        var siteA = await _api.GivenSiteAsync();
        var siteB = await _api.GivenSiteAsync();
        var siteC = await _api.GivenSiteAsync();

        var create = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest
        {
            Email = InfraSphereApiFactory.UniqueEmail(),
            FirstName = "Site",
            LastName = "Scoped",
            SiteIds = new[] { siteA.Id }
        });
        var user = await create.ReadAsync<UserDetailResponse>();
        user.Sites.Select(s => s.Id).Should().Equal(siteA.Id);

        // Keep A, add B. Re-sending a site the user already holds used to fail on a
        // duplicate key, because the existing assignments were never loaded.
        var widen = await admin.PutJsonAsync($"/api/v1/users/{user.Id}", new UpdateUserRequest
        {
            FirstName = "Site",
            LastName = "Scoped",
            JobTitle = "Area Supervisor",
            SiteIds = new[] { siteA.Id, siteB.Id }
        });
        widen.StatusCode.Should().Be(HttpStatusCode.OK);
        var widened = await widen.ReadAsync<UserDetailResponse>();
        widened.Sites.Select(s => s.Id).Should().BeEquivalentTo(new[] { siteA.Id, siteB.Id });
        widened.JobTitle.Should().Be("Area Supervisor");
        widened.UpdatedAtUtc.Should().NotBeNull();

        // Drop A. A site left out of the request is removed, not kept.
        var narrow = await admin.PutJsonAsync($"/api/v1/users/{user.Id}", new UpdateUserRequest
        {
            FirstName = "Site",
            LastName = "Scoped",
            SiteIds = new[] { siteB.Id }
        });
        (await narrow.ReadAsync<UserDetailResponse>()).Sites.Select(s => s.Id).Should().Equal(siteB.Id);

        // The primary site is always in scope, listed or not.
        var primary = await admin.PutJsonAsync($"/api/v1/users/{user.Id}", new UpdateUserRequest
        {
            FirstName = "Site",
            LastName = "Scoped",
            PrimarySiteId = siteC.Id,
            SiteIds = Array.Empty<Guid>()
        });
        var withPrimary = await primary.ReadAsync<UserDetailResponse>();
        withPrimary.PrimarySiteId.Should().Be(siteC.Id);
        withPrimary.PrimarySiteName.Should().Be(siteC.Name);
        withPrimary.Sites.Select(s => s.Id).Should().Equal(siteC.Id);

        var bySite = await ReadPageAsync(admin, $"/api/v1/users?siteId={siteC.Id}");
        bySite.GetProperty("totalCount").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task An_administrator_cannot_change_their_own_roles_or_status()
    {
        var session = await _api.LoginAsync(InfraSphereApiFactory.AdminEmail, InfraSphereApiFactory.AdminPassword);
        using var admin = _api.Authenticated(session.AccessToken);

        var roles = await admin.PutJsonAsync($"/api/v1/users/{session.User.Id}/roles",
            new AssignRolesRequest { Roles = new[] { SystemRoles.Technician } });
        await roles.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.CannotModifySelf);

        var status = await admin.PutJsonAsync($"/api/v1/users/{session.User.Id}/status",
            new UpdateUserStatusRequest { Status = UserStatus.Suspended });
        await status.ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.CannotModifySelf);

        // Still an administrator, and the token still works.
        (await admin.GetAsync("/api/v1/users")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("""{ "status": "Vanished" }""")]
    [InlineData("""{ "status": 99 }""")]
    public async Task A_status_that_does_not_exist_is_refused(string body)
    {
        var user = await _api.CreateUserAsync(SystemRoles.Technician);
        using var admin = await _api.AdminClientAsync();

        var response = await admin.PutAsync($"/api/v1/users/{user.Id}/status", HttpHelpers.RawJson(body));

        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Theory]
    [InlineData("""{ "roles": null }""")]
    [InlineData("""{ "roles": ["Technician", "  "] }""")]
    [InlineData("""{ }""")]
    public async Task A_role_list_that_is_missing_or_contains_blanks_is_refused(string body)
    {
        var user = await _api.CreateUserAsync(SystemRoles.Technician);
        using var admin = await _api.AdminClientAsync();

        var response = await admin.PutAsync($"/api/v1/users/{user.Id}/roles", HttpHelpers.RawJson(body));

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        problem.Errors.Should().ContainKey("roles");
    }

    [Fact]
    public async Task Assigning_no_roles_leaves_the_user_with_no_permissions()
    {
        var user = await _api.CreateUserAsync(SystemRoles.Technician);
        using var admin = await _api.AdminClientAsync();

        var response = await admin.PutJsonAsync($"/api/v1/users/{user.Id}/roles",
            new AssignRolesRequest { Roles = Array.Empty<string>() });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await response.ReadAsync<UserDetailResponse>();
        detail.Roles.Should().BeEmpty();
        detail.Permissions.Should().BeEmpty();
    }

    private static async Task<JsonElement> ReadPageAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<JsonElement>();
    }

    private static IEnumerable<string?> Names(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("fullName").GetString());
}
