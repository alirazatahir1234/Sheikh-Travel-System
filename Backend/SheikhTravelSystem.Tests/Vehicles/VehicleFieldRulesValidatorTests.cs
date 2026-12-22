using FluentAssertions;
using FluentValidation.Results;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers.Commands;
using SheikhTravelSystem.Application.Features.Vehicles;
using SheikhTravelSystem.Application.Features.Vehicles.Commands;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Tests.Vehicles;

/// <summary>
/// QA round (VEH-01..VEH-10, R5-SEC-01..04): vehicle text fields had no size rule on the API, so an
/// over-long Make / Model / Color / engine / chassis number — or any over-long value on a draft —
/// reached SQL Server and came back as a truncation error (HTTP 500). The same rules must hold on
/// create (also as a draft) and on update, and must never be tighter than a real value needs.
/// </summary>
public class VehicleFieldRulesValidatorTests
{
    private static readonly CreateVehicleCommandValidator CreateValidator = new();
    private static readonly UpdateVehicleCommandValidator UpdateValidator = new();

    private static CreateVehicleDto NewVehicle() => new(
        Name: "Coach 01",
        RegistrationNumber: "ABC-1234",
        Model: "Hino",
        Year: 2022,
        SeatingCapacity: 45,
        FuelAverage: 12.5m,
        FuelType: FuelType.Diesel,
        CurrentMileage: 0m,
        InsuranceExpiryDate: null);

    private static UpdateVehicleDto StoredVehicle() => new(
        Name: "Coach 01",
        RegistrationNumber: "ABC-1234",
        Model: "Hino",
        Year: 2022,
        SeatingCapacity: 45,
        FuelAverage: 12.5m,
        FuelType: FuelType.Diesel,
        CurrentMileage: 0m,
        InsuranceExpiryDate: null,
        Status: VehicleStatus.Available);

    private static CreateVehicleDto WithField(CreateVehicleDto v, string field, string? value) => field switch
    {
        "Name" => v with { Name = value! },
        "RegistrationNumber" => v with { RegistrationNumber = value! },
        "VehicleCode" => v with { VehicleCode = value },
        "VIN" => v with { VIN = value },
        "Make" => v with { Make = value },
        "Model" => v with { Model = value },
        "Color" => v with { Color = value },
        "VehicleType" => v with { VehicleType = value },
        "EngineNo" => v with { EngineNo = value },
        "ChassisNo" => v with { ChassisNo = value },
        "PurchaseCurrencyCode" => v with { PurchaseCurrencyCode = value },
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
    };

    private static UpdateVehicleDto WithField(UpdateVehicleDto v, string field, string? value) => field switch
    {
        "Name" => v with { Name = value! },
        "RegistrationNumber" => v with { RegistrationNumber = value! },
        "VehicleCode" => v with { VehicleCode = value },
        "VIN" => v with { VIN = value },
        "Make" => v with { Make = value },
        "Model" => v with { Model = value },
        "Color" => v with { Color = value },
        "VehicleType" => v with { VehicleType = value },
        "EngineNo" => v with { EngineNo = value },
        "ChassisNo" => v with { ChassisNo = value },
        "PurchaseCurrencyCode" => v with { PurchaseCurrencyCode = value },
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
    };

    private static ValidationResult Create(string field, string? value, bool draft = false)
        => CreateValidator.Validate(new CreateVehicleCommand(WithField(NewVehicle(), field, value), draft));

    private static ValidationResult Update(string field, string? value)
        => UpdateValidator.Validate(new UpdateVehicleCommand(7, WithField(StoredVehicle(), field, value)));

    private static bool Refuses(ValidationResult result, string field)
        => result.Errors.Any(e => e.PropertyName == "Vehicle." + field);

    // The Vehicles column sizes (FleetSchemaMigration / CreateDatabase.sql). Name and RegistrationNumber
    // are 200 / 50 in the table; the API has always held them to 100 / 20.
    public static TheoryData<string, int> Limits => new()
    {
        { "Name", 100 },
        { "RegistrationNumber", 20 },
        { "VehicleCode", 40 },
        { "VIN", 64 },
        { "Make", 100 },
        { "Model", 100 },
        { "Color", 40 },
        { "VehicleType", 60 },
        { "EngineNo", 80 },
        { "ChassisNo", 80 },
        { "PurchaseCurrencyCode", 10 },
    };

    [Theory]
    [MemberData(nameof(Limits))]
    public void A_value_one_longer_than_its_column_is_refused_on_create_draft_and_update(string field, int limit)
    {
        var tooLong = new string('A', limit + 1);

        Refuses(Create(field, tooLong), field).Should().BeTrue("create must refuse it");
        Refuses(Create(field, tooLong, draft: true), field).Should().BeTrue("a draft skips the required fields, not the sizes");
        Refuses(Update(field, tooLong), field).Should().BeTrue("update must refuse it");
    }

    [Theory]
    [MemberData(nameof(Limits))]
    public void A_value_exactly_at_the_limit_is_accepted(string field, int limit)
    {
        var atLimit = new string('A', limit);

        Create(field, atLimit).IsValid.Should().BeTrue();
        Create(field, atLimit, draft: true).IsValid.Should().BeTrue();
        Update(field, atLimit).IsValid.Should().BeTrue();
    }

    [Fact]
    public void The_limits_never_exceed_the_Vehicles_columns()
    {
        VehicleFieldLimits.Name.Should().BeLessThanOrEqualTo(200);
        VehicleFieldLimits.RegistrationNumber.Should().BeLessThanOrEqualTo(50);
        VehicleFieldLimits.VehicleCode.Should().Be(40);
        VehicleFieldLimits.Vin.Should().Be(64);
        VehicleFieldLimits.Make.Should().Be(100);
        VehicleFieldLimits.Model.Should().Be(100);
        VehicleFieldLimits.Color.Should().Be(40);
        VehicleFieldLimits.VehicleType.Should().Be(60);
        VehicleFieldLimits.EngineNo.Should().Be(80);
        VehicleFieldLimits.ChassisNo.Should().Be(80);
        VehicleFieldLimits.PurchaseCurrencyCode.Should().Be(10);
    }

    [Fact]
    public void An_over_long_value_gets_a_message_that_names_the_field()
    {
        Create("Make", new string('A', 101)).Errors
            .Should().Contain(e => e.ErrorMessage == "Make must be 100 characters or fewer.");
        Update("EngineNo", new string('A', 81)).Errors
            .Should().Contain(e => e.ErrorMessage == "Engine number must be 80 characters or fewer.");
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("RegistrationNumber")]
    [InlineData("VehicleCode")]
    [InlineData("Make")]
    [InlineData("Model")]
    [InlineData("Color")]
    [InlineData("VehicleType")]
    public void Angle_brackets_are_refused_in_free_text(string field)
    {
        const string markup = "<b>Toyota</b>";

        Refuses(Create(field, markup), field).Should().BeTrue();
        Refuses(Create(field, markup, draft: true), field).Should().BeTrue();
        Refuses(Update(field, markup), field).Should().BeTrue();
    }

    [Fact]
    public void The_reported_payloads_are_refused_with_a_clear_message()
    {
        Create("Make", "<script>alert(1)</script>").Errors
            .Should().Contain(e => e.ErrorMessage == "Make cannot contain < or > or control characters.");
        Update("Name", "<img src=x onerror=alert(1)>").Errors
            .Should().Contain(e => e.ErrorMessage == "Vehicle name cannot contain < or > or control characters.");
    }

    [Theory]
    [InlineData("Toyota\0")]
    [InlineData("Toyota\tCorolla")]
    [InlineData("Toyota\r\nCorolla")]
    [InlineData("Toyota\u001bCorolla")]
    public void Control_characters_are_refused_in_free_text(string value)
    {
        Refuses(Create("Make", value), "Make").Should().BeTrue();
        Refuses(Update("Make", value), "Make").Should().BeTrue();
    }

    // Quotes, ampersands and non-Latin letters are ordinary text. SQL is parameterised and every screen
    // encodes on output, so refusing them would only reject real names.
    [Theory]
    [InlineData("Make", "O'Brien & Sons")]
    [InlineData("Model", "' OR 1=1 --")]
    [InlineData("Model", "Corolla \"GLi\" 1.3")]
    [InlineData("Color", "سفید")]
    [InlineData("Name", "Hiace (Staff) #2")]
    [InlineData("VehicleType", "MOTOR CAR")]
    public void Ordinary_punctuation_and_other_scripts_are_accepted(string field, string value)
    {
        Create(field, value).IsValid.Should().BeTrue();
        Update(field, value).IsValid.Should().BeTrue();
    }

    // Older and locally registered vehicles do not carry a 17-character ISO VIN.
    [Theory]
    [InlineData("VIN", "MR053REH206012345")]
    [InlineData("VIN", "NZE170-4012345")]
    [InlineData("ChassisNo", "CH-1")]
    [InlineData("ChassisNo", "CD70 A/123456")]
    [InlineData("EngineNo", "2NZ.F123456")]
    [InlineData("EngineNo", "PK-CD70E-1234567")]
    [InlineData("EngineNo", "انجن 123")]
    public void Identity_numbers_accept_letters_digits_space_dash_slash_and_dot(string field, string value)
    {
        Create(field, value).IsValid.Should().BeTrue();
        Update(field, value).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("VIN", "<b>MR053</b>")]
    [InlineData("VIN", "MR053;DROP")]
    [InlineData("ChassisNo", "CH\t1")]
    [InlineData("EngineNo", "EN=1")]
    public void Identity_numbers_refuse_other_characters(string field, string value)
    {
        Refuses(Create(field, value), field).Should().BeTrue();
        Refuses(Create(field, value, draft: true), field).Should().BeTrue();
        Refuses(Update(field, value), field).Should().BeTrue();
    }

    [Fact]
    public void An_identity_number_with_other_characters_says_what_is_allowed()
    {
        Create("ChassisNo", "CH*1").Errors
            .Should().Contain(e => e.ErrorMessage == "Chassis number can only contain letters, digits, spaces and - / .");
    }

    // The handler stores PlateNumberNormalizer.Normalize(plate), which turns pasted spaces, tabs and
    // line breaks into one hyphen — so those are not a reason to refuse the plate.
    [Theory]
    [InlineData("bwy 217")]
    [InlineData("BWY\t217")]
    [InlineData("  LEB-8825\n")]
    public void A_plate_is_checked_as_it_will_be_stored(string plate)
    {
        Create("RegistrationNumber", plate).IsValid.Should().BeTrue();
        Update("RegistrationNumber", plate).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("BWY<217>")]
    [InlineData("BWY\0217")]
    public void A_plate_with_markup_or_a_control_character_is_refused(string plate)
    {
        Refuses(Create("RegistrationNumber", plate), "RegistrationNumber").Should().BeTrue();
        Refuses(Update("RegistrationNumber", plate), "RegistrationNumber").Should().BeTrue();
    }

    [Fact]
    public void A_draft_may_still_leave_name_and_plate_empty()
    {
        var draft = new CreateVehicleCommand(NewVehicle() with { Name = "", RegistrationNumber = "" }, SaveAsDraft: true);

        CreateValidator.Validate(draft).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Empty_optional_fields_are_accepted()
    {
        var create = new CreateVehicleCommand(NewVehicle() with { Make = null, Color = "", VIN = null, EngineNo = "", ChassisNo = null });
        var update = new UpdateVehicleCommand(7, StoredVehicle() with { Make = null, Color = "", VIN = null, EngineNo = "", ChassisNo = null });

        CreateValidator.Validate(create).IsValid.Should().BeTrue();
        UpdateValidator.Validate(update).IsValid.Should().BeTrue();
    }

    // CurrentMileage is DECIMAL(12,2): a negative reading was stored as is and a huge one overflowed (HTTP 500).
    [Theory]
    [InlineData(-1d, false)]
    [InlineData(0d, true)]
    [InlineData(254_300.5d, true)]
    [InlineData(9_999_999_999.99d, true)]
    [InlineData(10_000_000_000d, false)]
    public void Odometer_must_fit_the_column_and_cannot_be_negative(double km, bool accepted)
    {
        var create = CreateValidator.Validate(new CreateVehicleCommand(NewVehicle() with { CurrentMileage = (decimal)km }));
        var draft = CreateValidator.Validate(new CreateVehicleCommand(NewVehicle() with { CurrentMileage = (decimal)km }, SaveAsDraft: true));
        var update = UpdateValidator.Validate(new UpdateVehicleCommand(7, StoredVehicle() with { CurrentMileage = (decimal)km }));

        create.IsValid.Should().Be(accepted);
        draft.IsValid.Should().Be(accepted);
        update.IsValid.Should().Be(accepted);
        if (!accepted)
            update.Errors.Should().Contain(e => e.ErrorMessage == "Odometer must be between 0 and 9,999,999,999.99 km.");
    }
}

/// <summary>
/// QA R5-SEC-02 / VEH-10: the vehicle form's "Device name" is saved through tracker registration,
/// so the same plain-text rule sits on the tracker validators.
/// </summary>
public class TrackerDeviceNameRuleTests
{
    private static RegisterTrackerDto NewTracker(string name)
        => new(Name: name, UniqueId: "356000000000009", Category: "car", TrackerModelId: 1);

    private static UpdateTrackerDto StoredTracker(string name)
        => new(Name: name, Category: "car", TrackerModelId: 1);

    [Theory]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("BWY-217\0")]
    public void A_device_name_with_markup_or_a_control_character_is_refused(string name)
    {
        var register = new RegisterTrackerCommandValidator().Validate(new RegisterTrackerCommand(NewTracker(name)));
        var update = new UpdateTrackerCommandValidator().Validate(new UpdateTrackerCommand(3, StoredTracker(name)));

        register.Errors.Should().Contain(e => e.ErrorMessage == "Device name cannot contain < or > or control characters.");
        update.Errors.Should().Contain(e => e.ErrorMessage == "Device name cannot contain < or > or control characters.");
    }

    [Theory]
    [InlineData("BWY-217")]
    [InlineData("Hiace (Staff) #2 — GT06N")]
    public void An_ordinary_device_name_is_accepted(string name)
    {
        new RegisterTrackerCommandValidator().Validate(new RegisterTrackerCommand(NewTracker(name))).IsValid.Should().BeTrue();
        new UpdateTrackerCommandValidator().Validate(new UpdateTrackerCommand(3, StoredTracker(name))).IsValid.Should().BeTrue();
    }
}
