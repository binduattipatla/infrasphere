using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using InfraSphere.Api.Common;
using InfraSphere.Api.Middleware;
using InfraSphere.Application.Common;
using InfraSphere.Application.DTOs.Roles;
using InfraSphere.Application.DTOs.Users;
using InfraSphere.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace InfraSphere.UnitTests;

/// <summary>
/// The pieces of the API contract that need no running host: how field errors are keyed,
/// what a correlation id may look like, and what the request DTOs accept.
/// </summary>
public sealed class ApiStandardsTests
{
    // -----------------------------------------------------------------
    // The error document
    // -----------------------------------------------------------------

    [Theory]
    [InlineData("Password", "password")]
    [InlineData("password", "password")]
    [InlineData("ConfirmPassword", "confirmPassword")]
    [InlineData("$.email", "email")]
    [InlineData("$.siteIds[0]", "siteIds[0]")]
    [InlineData("Roles[2]", "roles[2]")]
    [InlineData("Address.PostalCode", "address.postalCode")]
    [InlineData("$", "body")]
    [InlineData("", "body")]
    [InlineData("  ", "body")]
    public void A_field_error_key_becomes_the_name_the_client_sent(string key, string expected)
    {
        ApiProblem.NormalizeKey(key).Should().Be(expected);
    }

    [Fact]
    public void Two_keys_for_one_field_are_merged_rather_than_one_overwriting_the_other()
    {
        var errors = new Dictionary<string, string[]>
        {
            ["Email"] = new[] { "The Email field is required." },
            ["$.email"] = new[] { "The JSON value could not be converted." }
        };

        var normalized = ApiProblem.NormalizeErrors(errors);

        normalized.Should().ContainSingle().Which.Key.Should().Be("email");
        normalized["email"].Should().HaveCount(2);
    }

    [Fact]
    public void A_problem_carries_the_code_the_trace_id_and_the_path()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-123" };
        context.Request.Path = "/api/v1/users";

        var problem = ApiProblem.Create(
            context,
            StatusCodes.Status409Conflict,
            ErrorCodes.EmailAlreadyInUse,
            "An account already exists for that email address.");

        problem.Status.Should().Be(409);
        problem.Title.Should().Be("The request conflicts with the current state.");
        problem.Detail.Should().Be("An account already exists for that email address.");
        problem.Instance.Should().Be("/api/v1/users");
        problem.Extensions["code"].Should().Be(ErrorCodes.EmailAlreadyInUse);
        problem.Extensions["traceId"].Should().Be("trace-123");

        // No field errors, so no errors member at all.
        problem.Extensions.Should().NotContainKey("errors");
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(405)]
    [InlineData(409)]
    [InlineData(413)]
    [InlineData(415)]
    [InlineData(418)]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(504)]
    public void Every_status_has_a_title(int status)
    {
        ApiProblem.TitleFor(status).Should().NotBeNullOrWhiteSpace();
    }

    // -----------------------------------------------------------------
    // Correlation ids
    // -----------------------------------------------------------------

    [Theory]
    [InlineData("abc123")]
    [InlineData("checkout-7f3a.retry_2")]
    [InlineData("0HN7GK9J2M1PQ")]
    public void A_short_plain_correlation_id_is_kept(string supplied)
    {
        CorrelationIdMiddleware.Resolve(supplied).Should().Be(supplied);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has spaces")]
    [InlineData("line\nbreak")]
    [InlineData("0HN7GK9J2M1PQ:00000003")]
    [InlineData("<script>")]
    [InlineData("ünïcödé")]
    public void Anything_else_is_replaced_with_a_generated_one(string? supplied)
    {
        var resolved = CorrelationIdMiddleware.Resolve(supplied);

        resolved.Should().NotBe(supplied);
        resolved.Should().MatchRegex("^[0-9a-f]{32}$");
    }

    [Fact]
    public void A_correlation_id_longer_than_64_characters_is_replaced()
    {
        CorrelationIdMiddleware.Resolve(new string('a', 64)).Should().HaveLength(64);
        CorrelationIdMiddleware.Resolve(new string('a', 65)).Should().HaveLength(32);
    }

    // -----------------------------------------------------------------
    // Validation attributes
    // -----------------------------------------------------------------

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("name", true)]
    [InlineData("CREATEDAT", true)]
    [InlineData(" lastLogin ", true)]
    [InlineData("favouriteColour", false)]
    public void OneOf_accepts_only_the_listed_values_in_any_case(string? value, bool valid)
    {
        var query = new UserSearchQuery { SortBy = value };

        Validate(query).Any(r => r.MemberNames.Contains(nameof(UserSearchQuery.SortBy))).Should().Be(!valid);
    }

    [Fact]
    public void OneOf_names_the_allowed_values_in_its_message()
    {
        var failure = Validate(new UserSearchQuery { SortBy = "favouriteColour" }).Single();

        failure.ErrorMessage.Should().Contain("name, email, createdAt, lastLogin");
    }

    [Fact]
    public void A_list_of_names_may_not_contain_blanks()
    {
        var request = new AssignRolesRequest { Roles = new[] { "Technician", "   " } };

        Validate(request).Should().ContainSingle().Which.ErrorMessage.Should().Contain("blank");
    }

    [Fact]
    public void A_list_of_names_is_bounded_in_count_and_in_the_length_of_each_name()
    {
        var tooMany = new AssignRolesRequest { Roles = Enumerable.Range(0, 51).Select(i => $"Role {i}").ToArray() };
        var tooLong = new AssignRolesRequest { Roles = new[] { new string('x', 101) } };
        var atTheLimit = new AssignRolesRequest { Roles = Enumerable.Range(0, 50).Select(_ => new string('x', 100)).ToArray() };

        Validate(tooMany).Should().ContainSingle().Which.ErrorMessage.Should().Contain("at most 50");
        Validate(tooLong).Should().ContainSingle().Which.ErrorMessage.Should().Contain("100 characters");
        Validate(atTheLimit).Should().BeEmpty();
    }

    [Fact]
    public void Leaving_the_role_list_out_is_an_error_but_an_empty_list_is_a_valid_instruction()
    {
        // An omitted field must not be read as "remove every role".
        Validate(new AssignRolesRequest()).Should().ContainSingle()
            .Which.MemberNames.Should().Contain(nameof(AssignRolesRequest.Roles));
        Validate(new UpdateRolePermissionsRequest()).Should().ContainSingle()
            .Which.MemberNames.Should().Contain(nameof(UpdateRolePermissionsRequest.Permissions));

        Validate(new AssignRolesRequest { Roles = Array.Empty<string>() }).Should().BeEmpty();
        Validate(new UpdateRolePermissionsRequest { Permissions = Array.Empty<string>() }).Should().BeEmpty();
    }

    [Fact]
    public void A_status_outside_the_enum_is_refused()
    {
        Validate(new UpdateUserStatusRequest { Status = (UserStatus)99 }).Should().ContainSingle();
        Validate(new UpdateUserStatusRequest { Status = UserStatus.Suspended }).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, 25, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 201, false)]
    [InlineData(1, 200, true)]
    [InlineData(40, 1, true)]
    public void Paging_parameters_are_bounded(int page, int pageSize, bool valid)
    {
        Validate(new UserSearchQuery { Page = page, PageSize = pageSize }).Should().HaveCount(valid ? 0 : 1);
    }

    private static List<ValidationResult> Validate(object instance)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true);
        return results;
    }
}
