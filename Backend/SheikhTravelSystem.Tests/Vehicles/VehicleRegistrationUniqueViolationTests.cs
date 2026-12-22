using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.Vehicles;

/// <summary>
/// QA VEH-15: a plate is unique per company (EXISTS check + UX_Vehicles_Tenant_Registration). When two saves
/// of the same plate race past the check, SQL Server refuses the second one — and the repository only
/// recognised the old index name, so that request came back as HTTP 500 instead of the 409 "already exists".
/// </summary>
public class VehicleRegistrationUniqueViolationTests
{
    [Fact]
    public void The_per_company_plate_index_is_recognised()
    {
        const string message =
            "Cannot insert duplicate key row in object 'dbo.Vehicles' with unique index 'UX_Vehicles_Tenant_Registration'. " +
            "The duplicate key value is (3, QA-0001).";

        VehicleRepository.IsRegistrationUniqueViolation(2601, message).Should().BeTrue();
    }

    [Fact]
    public void The_original_plate_constraint_is_still_recognised()
    {
        const string message =
            "Violation of UNIQUE KEY constraint 'UQ_Vehicles_Registration'. Cannot insert duplicate key in object 'dbo.Vehicles'. " +
            "The duplicate key value is (QA-0001).";

        VehicleRepository.IsRegistrationUniqueViolation(2627, message).Should().BeTrue();
    }

    [Theory]
    // another unique index on the table is not a plate conflict
    [InlineData(2601, "Cannot insert duplicate key row in object 'dbo.Vehicles' with unique index 'UX_Vehicles_Tenant_VehicleCode'.")]
    // a plate index named in an error that is not a duplicate key (e.g. a deadlock) is not one either
    [InlineData(1205, "Transaction was deadlocked on lock resources (index 'UX_Vehicles_Tenant_Registration').")]
    public void Other_errors_are_not_reported_as_a_duplicate_plate(int number, string message)
    {
        VehicleRepository.IsRegistrationUniqueViolation(number, message).Should().BeFalse();
    }
}
