using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.Gps;

namespace SheikhTravelSystem.Tests.AI;

/// <summary>
/// "Fleet anomaly: off route" arrived as "Vehicle is ~107.5 km off the trip corridor." with no plate,
/// so the operator could not tell which vehicle it was. The message now starts with the vehicle.
/// </summary>
public class FleetAnomalyNotificationTextTests
{
    [Fact]
    public void Message_names_the_vehicle()
        => FleetAnomalyEvaluator.NotificationMessage("LEB-8825", "~107.5 km off the trip corridor.")
            .Should().Be("Vehicle LEB-8825: ~107.5 km off the trip corridor.");

    [Theory]
    [InlineData(" LEB-8825 ", "Hiace", 42, "LEB-8825")]
    [InlineData(null, " Hiace ", 42, "Hiace")]
    [InlineData("  ", "", 42, "#42")]
    public void Label_prefers_plate_then_name_then_id(string? plate, string? name, int id, string expected)
        => FleetAnomalyEvaluator.VehicleLabel(plate, name, id).Should().Be(expected);
}
