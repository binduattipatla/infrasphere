using FluentAssertions;
using InfraSphere.Domain.Common;
using InfraSphere.Domain.Entities;
using InfraSphere.Domain.Enums;
using Xunit;

namespace InfraSphere.UnitTests;

/// <summary>
/// The rules the asset master enforces on itself, independent of any database.
/// </summary>
public sealed class AssetTests
{
    private static readonly DateTime Now = new(2026, 9, 14, 10, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void Retiring_an_asset_records_when_and_why()
    {
        var asset = new Asset { Status = AssetStatus.InService };

        asset.Retire(Now, "  Replaced by PHX-CH-0007  ");

        asset.Status.Should().Be(AssetStatus.Retired);
        asset.RetiredAtUtc.Should().Be(Now);
        asset.RetirementReason.Should().Be("Replaced by PHX-CH-0007");
        asset.IsRetired.Should().BeTrue();
        asset.CanBeMaintained.Should().BeFalse();
        asset.DisposedAtUtc.Should().BeNull();
    }

    [Fact]
    public void A_blank_reason_is_stored_as_no_reason()
    {
        var asset = new Asset { Status = AssetStatus.InService };

        asset.Retire(Now, "   ");

        asset.RetirementReason.Should().BeNull();
    }

    [Theory]
    [InlineData(AssetStatus.Retired)]
    [InlineData(AssetStatus.Disposed)]
    public void An_asset_cannot_be_retired_twice(AssetStatus status)
    {
        var original = Now.AddYears(-1);
        var asset = new Asset { Status = status, RetiredAtUtc = original };

        var act = () => asset.Retire(Now, "again");

        act.Should().Throw<DomainException>().Which.Code.Should().Be(Asset.AlreadyRetiredCode);

        // The first retirement date is the true one and must survive the attempt.
        asset.RetiredAtUtc.Should().Be(original);
    }

    [Fact]
    public void Disposing_an_asset_still_in_service_retires_it_in_the_same_step()
    {
        var asset = new Asset { Status = AssetStatus.UnderMaintenance };

        asset.MarkDisposed(Now, "Beyond economic repair");

        asset.Status.Should().Be(AssetStatus.Disposed);
        asset.RetiredAtUtc.Should().Be(Now);
        asset.DisposedAtUtc.Should().Be(Now);
        asset.RetirementReason.Should().Be("Beyond economic repair");
    }

    [Fact]
    public void Disposing_a_retired_asset_keeps_its_retirement_date()
    {
        var retiredAt = Now.AddMonths(-6);
        var asset = new Asset { Status = AssetStatus.InService };
        asset.Retire(retiredAt, "End of life");

        asset.MarkDisposed(Now);

        asset.Status.Should().Be(AssetStatus.Disposed);
        asset.RetiredAtUtc.Should().Be(retiredAt);
        asset.RetirementReason.Should().Be("End of life");
        asset.DisposedAtUtc.Should().Be(Now);
    }

    [Fact]
    public void An_asset_cannot_be_disposed_of_twice()
    {
        var asset = new Asset { Status = AssetStatus.InService };
        asset.MarkDisposed(Now);

        var act = () => asset.MarkDisposed(Now.AddDays(1));

        act.Should().Throw<DomainException>().Which.Code.Should().Be(Asset.AlreadyDisposedCode);
        asset.DisposedAtUtc.Should().Be(Now);
    }

    [Theory]
    [InlineData(AssetStatus.Planned, true)]
    [InlineData(AssetStatus.InService, true)]
    [InlineData(AssetStatus.UnderMaintenance, true)]
    [InlineData(AssetStatus.OutOfService, true)]
    [InlineData(AssetStatus.Retired, false)]
    [InlineData(AssetStatus.Disposed, false)]
    public void Work_can_be_raised_against_an_asset_until_it_leaves_service(AssetStatus status, bool expected)
    {
        new Asset { Status = status }.CanBeMaintained.Should().Be(expected);
    }

    [Fact]
    public void A_new_asset_starts_planned_and_of_medium_criticality()
    {
        var asset = new Asset();

        asset.Status.Should().Be(AssetStatus.Planned);
        asset.Criticality.Should().Be(AssetCriticality.Medium);
    }

    [Fact]
    public void A_path_is_the_codes_from_the_root_down()
    {
        var hvac = new AssetCategory { Code = "HVAC", Path = AssetCategory.BuildPath(null, "HVAC") };
        var chiller = new AssetCategory { Code = "CHILLER", Path = AssetCategory.BuildPath(hvac, "CHILLER") };

        hvac.Path.Should().Be("HVAC");
        chiller.Path.Should().Be("HVAC/CHILLER");
        AssetCategory.BuildPath(chiller, "CENTRIFUGAL").Should().Be("HVAC/CHILLER/CENTRIFUGAL");

        var building = new Location { Code = "B1", Path = Location.BuildPath(null, "B1") };
        Location.BuildPath(building, "L02").Should().Be("B1/L02");
    }

    [Fact]
    public void The_numeric_values_of_the_persisted_enums_do_not_move()
    {
        // These are stored as smallint and mirrored by CHECK constraints. Renumbering one
        // would silently reinterpret every existing row.
        ((short)AssetStatus.Planned).Should().Be(0);
        ((short)AssetStatus.InService).Should().Be(1);
        ((short)AssetStatus.UnderMaintenance).Should().Be(2);
        ((short)AssetStatus.OutOfService).Should().Be(3);
        ((short)AssetStatus.Retired).Should().Be(4);
        ((short)AssetStatus.Disposed).Should().Be(5);

        Enum.GetValues<AssetCriticality>().Cast<short>().Should().Equal(0, 1, 2, 3);
        Enum.GetValues<LocationType>().Cast<short>().Should().Equal(0, 1, 2, 3, 4);
        Enum.GetValues<AssetLifecycleEventType>().Cast<short>().Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8);
        Enum.GetValues<AssetDocumentType>().Cast<short>().Should().Equal(0, 1, 2, 3, 4, 5);
        Enum.GetValues<MeterType>().Cast<short>().Should().Equal(0, 1);
        Enum.GetValues<MeterReadingSource>().Cast<short>().Should().Equal(0, 1, 2);
    }
}
