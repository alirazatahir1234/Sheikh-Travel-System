using FluentAssertions;
using FluentValidation.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;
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

    private static readonly UpdateVehicleChangedValueValidator ChangedValueValidator = new();

    /// <summary>The row as the database holds it, with the values of <paramref name="v"/>.</summary>
    internal static VehicleDto RowOf(UpdateVehicleDto v) => new(
        Id: 7, Name: v.Name, RegistrationNumber: v.RegistrationNumber, VehicleCode: v.VehicleCode, VIN: v.VIN,
        Make: v.Make, Model: v.Model, Year: v.Year, Color: v.Color, VehicleType: v.VehicleType,
        SeatingCapacity: v.SeatingCapacity, FuelAverage: v.FuelAverage, FuelType: v.FuelType,
        EngineNo: v.EngineNo, ChassisNo: v.ChassisNo, CurrentMileage: v.CurrentMileage,
        InsuranceExpiryDate: v.InsuranceExpiryDate, GpsDeviceId: null, PurchaseDate: v.PurchaseDate,
        PurchasePrice: v.PurchasePrice, PurchaseCurrencyCode: v.PurchaseCurrencyCode, BranchId: v.BranchId,
        DepartmentId: v.DepartmentId, Status: v.Status, IsActive: true, CreatedAt: DateTime.UtcNow, UpdatedAt: null);

    private static ValidationResult Create(string field, string? value, bool draft = false)
        => CreateValidator.Validate(new CreateVehicleCommand(WithField(NewVehicle(), field, value), draft));

    /// <summary>An update as the API checks it: the request's own rules, then the rules on what it changes in the row.</summary>
    private static ValidationResult Update(UpdateVehicleDto vehicle, VehicleDto? stored)
        => new(UpdateValidator.Validate(new UpdateVehicleCommand(7, vehicle)).Errors
            .Concat(ChangedValueValidator.Validate(new UpdateVehicleChange(vehicle, stored)).Errors));

    /// <summary>An update that changes one field of the stored vehicle to <paramref name="value"/>.</summary>
    private static ValidationResult Update(string field, string? value)
        => Update(WithField(StoredVehicle(), field, value), RowOf(StoredVehicle()));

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
    [InlineData("abc 217")]
    [InlineData("ABC\t217")]
    [InlineData("  LEB-8825\n")]
    public void A_plate_is_checked_as_it_will_be_stored(string plate)
    {
        Create("RegistrationNumber", plate).IsValid.Should().BeTrue();
        Update("RegistrationNumber", plate).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("ABC<217>")]
    [InlineData("ABC\0217")]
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
        var update = Update(StoredVehicle() with { CurrentMileage = (decimal)km }, RowOf(StoredVehicle()));

        create.IsValid.Should().Be(accepted);
        draft.IsValid.Should().Be(accepted);
        update.IsValid.Should().Be(accepted);
        if (!accepted)
            update.Errors.Should().Contain(e => e.ErrorMessage == "Odometer must be between 0 and 9,999,999,999.99 km.");
    }

    // Review, pass 2: Move to group (FleetApi.moveToGroup) re-sends every stored field of each vehicle through
    // this update, one vehicle after another, and the Edit form sends back what it loaded. A value saved before
    // these rules existed must not stop either of them; the same value typed in as a change is still refused.
    [Theory]
    [InlineData("ChassisNo", "NZE141_123#45")]
    [InlineData("VIN", "JTD#0042")]
    [InlineData("EngineNo", "1NZ_FE*01")]
    [InlineData("Model", "Corolla\nAltis")]
    [InlineData("Make", "Toyota\tMotors")]
    [InlineData("Name", "Coach <01>")]
    [InlineData("Color", "White\u0000")]
    [InlineData("VehicleType", "MOTOR\tCAR")]
    [InlineData("VehicleCode", "<VC-1>")]
    [InlineData("RegistrationNumber", "ABC<217>")]
    public void A_stored_value_sent_back_unchanged_is_not_rechecked(string field, string storedValue)
    {
        var vehicle = WithField(StoredVehicle(), field, storedValue);

        Update(vehicle, RowOf(vehicle)).IsValid.Should().BeTrue("the row already holds this value");
        Refuses(Update(vehicle, RowOf(StoredVehicle())), field).Should().BeTrue("as a new value it is refused");
    }

    [Fact]
    public void The_Edit_form_trimming_a_stored_value_does_not_make_it_new()
    {
        var stored = StoredVehicle() with { Model = " Corolla\nAltis " };
        var sent = stored with { Model = "Corolla\nAltis" };

        Update(sent, RowOf(stored)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Nothing_can_be_added_to_a_stored_value_as_if_it_were_unchanged()
    {
        var stored = StoredVehicle() with { Model = "Corolla" };

        Refuses(Update(stored with { Model = "Corolla\t" }, RowOf(stored)), "Model").Should().BeTrue();
        Refuses(Update(stored with { Model = "Corolla <b>" }, RowOf(stored)), "Model").Should().BeTrue();
    }

    [Fact]
    public void A_stored_odd_value_does_not_let_a_new_odd_value_through_on_another_field()
    {
        var stored = StoredVehicle() with { ChassisNo = "NZE141_123#45" };
        var result = Update(stored with { Model = "<b>Hino</b>" }, RowOf(stored));

        Refuses(result, "Model").Should().BeTrue();
        Refuses(result, "ChassisNo").Should().BeFalse("the chassis number is the stored one");
    }

    [Fact]
    public void A_stored_negative_odometer_can_be_sent_back_but_not_entered()
    {
        var stored = StoredVehicle() with { CurrentMileage = -5m };

        Update(stored, RowOf(stored)).IsValid.Should().BeTrue();
        Update(stored with { CurrentMileage = -6m }, RowOf(stored)).IsValid.Should().BeFalse();
        Update(StoredVehicle() with { CurrentMileage = -5m }, RowOf(StoredVehicle())).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Without_a_stored_row_every_value_is_checked()
    {
        var vehicle = StoredVehicle() with { ChassisNo = "NZE141_123#45", CurrentMileage = -1m };
        var result = Update(vehicle, stored: null);

        Refuses(result, "ChassisNo").Should().BeTrue();
        Refuses(result, "CurrentMileage").Should().BeTrue();
    }

    // Review, pass 2: a draft's name and plate sizes are new on this branch and had FluentValidation's default
    // text ("The length of 'Vehicle Name' must be 100 characters or fewer. You entered 101 characters.").
    [Fact]
    public void A_too_long_name_or_plate_gets_the_same_message_on_a_draft_a_full_vehicle_and_an_update()
    {
        var name = new string('A', 101);
        var plate = new string('A', 21);
        const string nameMessage = "Vehicle name must be 100 characters or fewer.";
        const string plateMessage = "Registration number must be 20 characters or fewer.";

        Create("Name", name, draft: true).Errors.Select(e => e.ErrorMessage).Should().Contain(nameMessage);
        Create("Name", name).Errors.Select(e => e.ErrorMessage).Should().Contain(nameMessage);
        Update("Name", name).Errors.Select(e => e.ErrorMessage).Should().Contain(nameMessage);
        Create("RegistrationNumber", plate, draft: true).Errors.Select(e => e.ErrorMessage).Should().Contain(plateMessage);
        Create("RegistrationNumber", plate).Errors.Select(e => e.ErrorMessage).Should().Contain(plateMessage);
        Update("RegistrationNumber", plate).Errors.Select(e => e.ErrorMessage).Should().Contain(plateMessage);
    }
}

/// <summary>
/// Review, pass 2: the update handler applies the character rules to what the update changes, reading the stored
/// row only once tenant access is checked (so a refusal cannot be used to probe another company's vehicle).
/// </summary>
public class UpdateVehicleStoredValueHandlerTests
{
    private static UpdateVehicleDto Imported() => new(
        Name: "Coach 01", RegistrationNumber: "ABC-1234", Model: "Hiace\nGrand Cabin", Year: 2018,
        SeatingCapacity: 14, FuelAverage: 9m, FuelType: FuelType.Diesel, CurrentMileage: 120_000m,
        InsuranceExpiryDate: null, Status: VehicleStatus.Available, ChassisNo: "NZE141_123#45", DepartmentId: 4);

    private static (UpdateVehicleCommandHandler Handler, Mock<IVehicleRepository> Vehicles, Mock<IPlatformScope> Scope) Arrange(UpdateVehicleDto stored)
    {
        var vehicles = new Mock<IVehicleRepository>();
        var scope = new Mock<IPlatformScope>();
        vehicles.Setup(v => v.GetTenantIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(1);
        vehicles.Setup(v => v.GetByIdAsync(7, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VehicleFieldRulesValidatorTests.RowOf(stored));
        scope.SetupGet(s => s.TenantId).Returns(1);
        var handler = new UpdateVehicleCommandHandler(
            vehicles.Object, new Mock<IUserRepository>().Object, scope.Object,
            Mock.Of<IGpsSimAlertService>(), Mock.Of<ICurrentUserService>(), Mock.Of<IAuditService>(),
            NullLogger<UpdateVehicleCommandHandler>.Instance);
        return (handler, vehicles, scope);
    }

    [Fact]
    public async Task Move_to_group_saves_a_vehicle_whose_stored_values_predate_the_rules()
    {
        var stored = Imported();
        var (handler, vehicles, _) = Arrange(stored);
        var move = new UpdateVehicleCommand(7, stored with { DepartmentId = 9 });

        new UpdateVehicleCommandValidator().Validate(move).IsValid.Should().BeTrue("the request's own rules come first");
        var result = await handler.Handle(move, CancellationToken.None);

        result.Success.Should().BeTrue();
        vehicles.Verify(v => v.PersistVehicleAsync(7, 1, 1, It.Is<UpdateVehicleDto>(d => d.DepartmentId == 9), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_new_value_with_markup_is_refused_before_anything_is_saved()
    {
        var stored = Imported();
        var (handler, vehicles, _) = Arrange(stored);

        var act = () => handler.Handle(new UpdateVehicleCommand(7, stored with { Model = "<script>alert(1)</script>" }), CancellationToken.None);

        (await act.Should().ThrowAsync<FluentValidation.ValidationException>())
            .Which.Errors.Should().ContainSingle(e => e.ErrorMessage == "Model cannot contain < or > or control characters.");
        vehicles.Verify(v => v.PersistVehicleAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<UpdateVehicleDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task The_stored_row_is_not_read_for_a_company_the_user_cannot_reach()
    {
        var (handler, vehicles, scope) = Arrange(Imported());
        scope.Setup(s => s.EnsureTenantAccess(1)).Throws(new ForbiddenException("Cross-tenant access is not allowed."));

        var act = () => handler.Handle(new UpdateVehicleCommand(7, Imported() with { Model = "<b>x</b>" }), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        vehicles.Verify(v => v.GetByIdAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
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
    [InlineData("ABC-217\0")]
    public void A_device_name_with_markup_or_a_control_character_is_refused(string name)
    {
        var register = new RegisterTrackerCommandValidator().Validate(new RegisterTrackerCommand(NewTracker(name)));
        var update = new UpdateTrackerCommandValidator().Validate(new UpdateTrackerCommand(3, StoredTracker(name)));

        register.Errors.Should().Contain(e => e.ErrorMessage == "Device name cannot contain < or > or control characters.");
        update.Errors.Should().Contain(e => e.ErrorMessage == "Device name cannot contain < or > or control characters.");
    }

    [Theory]
    [InlineData("ABC-217")]
    [InlineData("Hiace (Staff) #2 — GT06N")]
    public void An_ordinary_device_name_is_accepted(string name)
    {
        new RegisterTrackerCommandValidator().Validate(new RegisterTrackerCommand(NewTracker(name))).IsValid.Should().BeTrue();
        new UpdateTrackerCommandValidator().Validate(new UpdateTrackerCommand(3, StoredTracker(name))).IsValid.Should().BeTrue();
    }
}
