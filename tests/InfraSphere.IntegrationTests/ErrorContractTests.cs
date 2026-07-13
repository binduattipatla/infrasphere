using System.Net.Http.Json;
using System.Text;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Auth;
using InfraSphere.Domain.Entities;

namespace InfraSphere.IntegrationTests;

/// <summary>
/// The contract in <c>docs/api-standards.md</c>: every failure, whichever part of the
/// pipeline produced it, is the same document with a stable code and a trace id.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ErrorContractTests
{
    private readonly InfraSphereApiFactory _api;

    public ErrorContractTests(InfraSphereApiFactory api) => _api = api;

    // -----------------------------------------------------------------
    // Failures the framework raises, which arrive with no body of their own
    // -----------------------------------------------------------------

    [Fact]
    public async Task An_unknown_route_is_a_404_with_the_standard_body()
    {
        using var client = _api.Anonymous();

        var response = await client.GetAsync("/api/v1/nothing-lives-here");

        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.RouteNotFound);
    }

    [Fact]
    public async Task An_id_that_is_not_a_guid_is_a_404_not_a_500()
    {
        using var admin = await _api.AdminClientAsync();

        var response = await admin.GetAsync("/api/v1/users/not-a-guid");

        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.RouteNotFound);
    }

    [Fact]
    public async Task The_wrong_method_is_a_405_with_the_standard_body()
    {
        using var client = _api.Anonymous();

        var response = await client.DeleteAsync("/api/v1/auth/login");

        await response.ShouldBeProblemAsync(HttpStatusCode.MethodNotAllowed, ErrorCodes.MethodNotAllowed);
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_a_415_with_the_standard_body()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsync("/api/v1/auth/login",
            new StringContent("email=a@b.c&password=x", Encoding.UTF8, "application/x-www-form-urlencoded"));

        await response.ShouldBeProblemAsync(HttpStatusCode.UnsupportedMediaType, ErrorCodes.UnsupportedMediaType);
    }

    // -----------------------------------------------------------------
    // Validation
    // -----------------------------------------------------------------

    [Fact]
    public async Task Field_errors_are_keyed_by_the_name_the_client_sent()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsync("/api/v1/auth/register", HttpHelpers.RawJson("""
            { "email": "not-an-address", "password": "short", "confirmPassword": "different", "firstName": "" }
            """));

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);

        // camelCase, as sent — not the C# property names the validator works with.
        problem.Errors.Should().ContainKeys("email", "password", "confirmPassword", "firstName", "lastName");
        problem.Errors!.Keys.Should().OnlyContain(key => char.IsLower(key[0]));
        problem.Errors["confirmPassword"].Should().Contain("The passwords do not match.");
    }

    [Theory]
    [InlineData("{ this is not json")]
    [InlineData("")]
    [InlineData("[]")]
    public async Task A_body_that_cannot_be_read_is_a_400_not_a_500(string body)
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsync("/api/v1/auth/login", HttpHelpers.RawJson(body));

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        problem.Errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_field_of_the_wrong_type_is_reported_against_that_field()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsync("/api/v1/auth/login",
            HttpHelpers.RawJson("""{ "email": 42, "password": "Whatever-It-Is-1!" }"""));

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        problem.Errors.Should().ContainKey("email");
    }

    [Fact]
    public async Task An_oversized_field_is_refused_before_it_reaches_a_service()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
        {
            Email = "someone@integration.test",
            Password = new string('x', 5000)
        });

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        problem.Errors.Should().ContainKey("password");
    }

    // -----------------------------------------------------------------
    // Faults
    // -----------------------------------------------------------------

    [Fact]
    public async Task An_unhandled_exception_is_a_500_that_gives_nothing_away()
    {
        using var client = _api.Anonymous();

        var response = await client.GetAsync("/api/v1/_faults/unhandled");
        var raw = await response.Content.ReadAsStringAsync();

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, ErrorCodes.UnexpectedError);

        raw.Should().NotContain(FaultController.SecretDetail);
        raw.Should().NotContain("hunter2");
        raw.Should().NotContain("InvalidOperationException");
        raw.Should().NotContain("   at ");
        problem.Detail.Should().Contain("trace id");
    }

    [Fact]
    public async Task A_database_unique_violation_that_slips_past_a_service_is_a_409()
    {
        using var client = _api.Anonymous();

        var response = await client.PostAsync("/api/v1/_faults/unique-violation", content: null);
        var raw = await response.Content.ReadAsStringAsync();

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.UniqueViolation);

        // The constraint and table names stay in the log.
        raw.Should().NotContain("ix_sites_code");
        raw.Should().NotContain("sites");
    }

    [Fact]
    public async Task A_broken_domain_rule_is_a_409_carrying_the_rules_own_code()
    {
        using var client = _api.Anonymous();

        var response = await client.GetAsync("/api/v1/_faults/domain-rule");

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, Asset.AlreadyRetiredCode);
        problem.Detail.Should().Be("This asset has already been retired.");
    }

    [Fact]
    public async Task A_dependency_timeout_is_a_504()
    {
        using var client = _api.Anonymous();

        var response = await client.GetAsync("/api/v1/_faults/timeout");
        var raw = await response.Content.ReadAsStringAsync();

        await response.ShouldBeProblemAsync(HttpStatusCode.GatewayTimeout, ErrorCodes.DependencyTimeout);
        raw.Should().NotContain(FaultController.SecretDetail);
    }

    // -----------------------------------------------------------------
    // Correlation
    // -----------------------------------------------------------------

    [Fact]
    public async Task A_supplied_correlation_id_is_echoed_in_the_header_and_the_error_body()
    {
        using var client = _api.Anonymous();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/_faults/unhandled");
        request.Headers.Add(HttpHelpers.CorrelationHeader, "checkout-7f3a.retry_2");

        var response = await client.SendAsync(request);

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, ErrorCodes.UnexpectedError);
        problem.TraceId.Should().Be("checkout-7f3a.retry_2");
    }

    [Fact]
    public async Task A_successful_response_carries_a_generated_correlation_id()
    {
        using var client = _api.Anonymous();

        var first = await client.GetAsync("/health/live");
        var second = await client.GetAsync("/health/live");

        var firstId = first.Headers.GetValues(HttpHelpers.CorrelationHeader).Single();
        var secondId = second.Headers.GetValues(HttpHelpers.CorrelationHeader).Single();

        firstId.Should().MatchRegex("^[0-9a-f]{32}$");
        secondId.Should().NotBe(firstId);
    }

    [Theory]
    [InlineData("has spaces in it")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789")]
    public async Task A_correlation_id_that_is_not_plain_and_short_is_replaced_rather_than_repeated(string supplied)
    {
        using var client = _api.Anonymous();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.TryAddWithoutValidation(HttpHelpers.CorrelationHeader, supplied);

        var response = await client.SendAsync(request);

        var echoed = response.Headers.GetValues(HttpHelpers.CorrelationHeader).Single();
        echoed.Should().NotBe(supplied);
        echoed.Should().MatchRegex("^[0-9a-f]{32}$");
    }

    // -----------------------------------------------------------------
    // Success responses and health
    // -----------------------------------------------------------------

    [Fact]
    public async Task A_success_is_plain_json_with_camel_case_names_and_no_envelope()
    {
        var user = await _api.RegisterAsync();
        using var client = _api.Authenticated(user.Session.AccessToken);

        var response = await client.GetAsync("/api/v1/auth/me");
        var raw = await response.Content.ReadAsStringAsync();

        response.Content.Headers.ContentType?.MediaType.Should().Be("application/json");
        raw.Should().Contain("\"fullName\":").And.Contain("\"status\":\"Active\"");

        // The resource is the body. No { success, data } wrapper to unwrap.
        raw.Should().StartWith("{\"id\":");

        // Nulls are omitted rather than sent.
        raw.Should().NotContain("\"jobTitle\":null");
    }

    [Fact]
    public async Task Liveness_and_readiness_both_report_healthy()
    {
        using var client = _api.Anonymous();

        var live = await client.GetAsync("/health/live");
        var ready = await client.GetAsync("/health/ready");

        live.StatusCode.Should().Be(HttpStatusCode.OK);
        ready.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ready.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }
}
