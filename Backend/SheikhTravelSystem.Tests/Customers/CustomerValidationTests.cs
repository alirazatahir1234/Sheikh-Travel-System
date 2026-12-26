using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Customers;
using SheikhTravelSystem.Application.Features.Customers.Commands;
using SheikhTravelSystem.Application.Features.Customers.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.Customers;

/// <summary>
/// QA R4-SEC-02 / R4-SEC-03 / R4-SEC-06: the customer API accepted "12345" as a CNIC, letters as
/// a phone number, and over-long values that then failed in SQL Server as a 500.
/// </summary>
public class CustomerValidationTests
{
    private static CreateCustomerDto Customer(
        string fullName = "Ahmed Khan",
        string phone = "03001234567",
        string? email = null,
        string? address = null,
        string? cnic = null,
        string? father = null,
        string? gender = null,
        string? nationality = null) =>
        new(fullName, phone, email, address, cnic, father, gender, null, nationality);

    private static UpdateCustomerDto AsUpdate(CreateCustomerDto c) =>
        new(c.FullName, c.Phone, c.Email, c.Address, c.CNIC, c.FatherOrHusbandName, c.Gender, c.DateOfBirth, c.Nationality);

    /// <summary>Create and update must refuse the same values: both write the same row.</summary>
    private static (bool CreateOk, bool UpdateOk, string Messages) Validate(CreateCustomerDto dto)
    {
        var create = new CreateCustomerCommandValidator().Validate(new CreateCustomerCommand(dto));
        var update = new UpdateCustomerCommandValidator().Validate(new UpdateCustomerCommand(9, AsUpdate(dto)));
        return (create.IsValid, update.IsValid, string.Join("; ", create.Errors.Select(e => e.ErrorMessage)));
    }

    // ---------------------------------------------------------------- identity number (CNIC)

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("35201-1234567-1")]      // what the OCR path writes
    [InlineData("3520112345671")]        // typed without dashes (the seeded rows look like this)
    [InlineData("35201 1234567 1")]
    [InlineData("AB1234567")]            // passport
    [InlineData("A-12345")]
    [InlineData("123456789")]            // a number-only passport (UK, US)
    [InlineData("784-1985-1234567-1")]   // Emirates ID, 18 characters
    [InlineData("1400-0100-12345")]      // 13 digits that are not a CNIC
    public void Identity_number_accepts_a_cnic_and_foreign_documents(string? value)
    {
        CustomerIdentityNumber.IsValid(value).Should().BeTrue();

        var (createOk, updateOk, messages) = Validate(Customer(cnic: value));
        createOk.Should().BeTrue(messages);
        updateOk.Should().BeTrue(messages);
    }

    [Theory]
    [InlineData("12345")]                    // the value QA saved
    [InlineData("123456")]
    [InlineData("1234")]
    [InlineData("AB12")]
    [InlineData("abcde")]                    // no digit at all
    [InlineData("-----")]
    [InlineData("35201-1234567-1-99999999")] // longer than the column
    [InlineData("35201/1234567/1")]
    [InlineData("<script>1</script>")]
    public void Identity_number_refuses_what_is_not_a_document_number(string value)
    {
        CustomerIdentityNumber.IsValid(value).Should().BeFalse();

        var (createOk, updateOk, messages) = Validate(Customer(cnic: value));
        createOk.Should().BeFalse();
        updateOk.Should().BeFalse();
        messages.Should().Be(CustomerIdentityNumber.InvalidMessage);
    }

    [Theory]
    [InlineData("3520112345671", "35201-1234567-1")]
    [InlineData("35201 1234567 1", "35201-1234567-1")]
    [InlineData("  35201-1234567-1 ", "35201-1234567-1")]
    [InlineData("AB1234567", "AB1234567")]
    [InlineData("  AB  1234567 ", "AB 1234567")]
    [InlineData("1400-0100-12345", "1400-0100-12345")]
    [InlineData("784-1985-1234567-1", "784-1985-1234567-1")]
    public void Identity_number_is_stored_in_one_format(string typed, string stored)
    {
        CustomerIdentityNumber.Normalize(typed).Should().Be(stored);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Empty_identity_number_is_stored_as_null(string? typed)
    {
        CustomerIdentityNumber.Normalize(typed).Should().BeNull();
    }

    [Fact]
    public void Every_accepted_identity_number_still_fits_the_column_after_normalising()
    {
        foreach (var value in new[] { "3520112345671", "784-1985-1234567-1", "12345678901234567890", "AB-1234567" })
        {
            CustomerIdentityNumber.IsValid(value).Should().BeTrue(value);
            CustomerIdentityNumber.Normalize(value)!.Length.Should().BeLessThanOrEqualTo(CustomerIdentityNumber.MaxLength);
        }
    }

    [Fact]
    public async Task Create_and_update_hand_the_normalised_cnic_to_the_repository()
    {
        var repo = new Mock<ICustomerRepository>();
        repo.Setup(r => r.CreateAsync(It.IsAny<CreateCustomerDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CustomerMutationResult<int>.Ok(41));
        repo.Setup(r => r.UpdateAsync(It.IsAny<int>(), It.IsAny<UpdateCustomerDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CustomerMutationResult<bool>.Ok(true));

        var dto = Customer(cnic: "3520112345671");
        await new CreateCustomerCommandHandler(repo.Object).Handle(new CreateCustomerCommand(dto), CancellationToken.None);
        await new UpdateCustomerCommandHandler(repo.Object).Handle(new UpdateCustomerCommand(41, AsUpdate(dto)), CancellationToken.None);

        repo.Verify(r => r.CreateAsync(
            It.Is<CreateCustomerDto>(c => c.CNIC == "35201-1234567-1" && c.FullName == "Ahmed Khan"),
            It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.UpdateAsync(
            41, It.Is<UpdateCustomerDto>(c => c.CNIC == "35201-1234567-1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Duplicate_check_and_search_compare_the_cnic_without_separators()
    {
        // 35201-1234567-1 and 3520112345671 are one person: the old exact-match check let both in.
        CustomerIdentityNumber.ComparisonKey("35201-1234567-1").Should().Be("3520112345671");
        CustomerIdentityNumber.ComparisonKey("35201 1234567 1").Should().Be("3520112345671");

        var (where, parameters) = CustomerQueryFilters.Build("35201-1234567-1", null, null, tenantId: 5);
        where.Should().Contain($"{CustomerQueryFilters.CnicKeySql} LIKE @SearchCnicKeyPattern");
        where.Should().Contain("TenantId = @TenantId");
        parameters.Get<string>("SearchCnicKeyPattern").Should().Be("%3520112345671%");
        parameters.Get<string>("SearchPattern").Should().Be("%35201-1234567-1%");

        var (nameWhere, nameParameters) = CustomerQueryFilters.Build("ahmed", null, null, tenantId: 5);
        nameWhere.Should().NotContain("@SearchCnicKeyPattern");
        nameParameters.ParameterNames.Should().NotContain("SearchCnicKeyPattern");

        var (dashWhere, _) = CustomerQueryFilters.Build("-", null, null, tenantId: 5);
        dashWhere.Should().NotContain("@SearchCnicKeyPattern", because: "an empty key would match every customer");
    }

    // ---------------------------------------------------------------- phone

    [Theory]
    [InlineData("03001234567")]
    [InlineData("+923001234567")]       // WhatsApp and OCR write this form
    [InlineData("923001234567")]
    [InlineData("0300-1234567")]
    [InlineData("+92 (300) 123 4567")]
    [InlineData("051-1234567")]         // landline
    [InlineData("1234567")]
    public void Phone_accepts_numbers_as_people_write_them(string phone)
    {
        var (createOk, updateOk, messages) = Validate(Customer(phone: phone));
        createOk.Should().BeTrue(messages);
        updateOk.Should().BeTrue(messages);
    }

    [Theory]
    [InlineData("abcdefgh")]            // the value QA saved
    [InlineData("0300-CALL-NOW")]
    [InlineData("123456")]              // too few digits
    [InlineData("1234567890123456")]    // more than E.164 allows
    [InlineData("0300+1234567")]        // + only at the start
    [InlineData("0300.1234567")]
    [InlineData("03001234567 ext 2")]
    public void Phone_refuses_text_and_impossible_numbers(string phone)
    {
        var (createOk, updateOk, messages) = Validate(Customer(phone: phone));
        createOk.Should().BeFalse();
        updateOk.Should().BeFalse();
        messages.Should().Be(CustomerFieldRules.PhoneMessage);
    }

    [Fact]
    public void Missing_phone_gets_one_message_not_two()
    {
        var result = new CreateCustomerCommandValidator().Validate(new CreateCustomerCommand(Customer(phone: "")));
        result.Errors.Should().ContainSingle();
    }

    // ---------------------------------------------------------------- lengths = column sizes

    [Fact]
    public void Values_up_to_the_column_size_are_accepted()
    {
        var dto = Customer(
            fullName: new string('a', CustomerFieldRules.FullNameMaxLength),
            phone: "+92 300 123 4567 (0)",   // 20 characters
            email: new string('a', 190) + "@gmail.com",
            address: new string('a', CustomerFieldRules.AddressMaxLength),
            cnic: "12345678901234567890",
            father: new string('a', CustomerFieldRules.FatherOrHusbandNameMaxLength),
            gender: new string('a', CustomerFieldRules.GenderMaxLength),
            nationality: new string('a', CustomerFieldRules.NationalityMaxLength));

        dto.Phone.Length.Should().Be(CustomerFieldRules.PhoneMaxLength);
        dto.Email!.Length.Should().Be(CustomerFieldRules.EmailMaxLength);

        var (createOk, updateOk, messages) = Validate(dto);
        createOk.Should().BeTrue(messages);
        updateOk.Should().BeTrue(messages);
    }

    public static IEnumerable<object[]> OverLongValues() =>
    [
        [Customer(fullName: new string('a', 101))],
        [Customer(phone: "+92 300 123 4567 (00)")],                     // 21 characters, 14 digits
        [Customer(email: new string('a', 191) + "@gmail.com")],        // 201
        [Customer(address: new string('a', 501))],
        [Customer(cnic: "AB1234567890123456789")],                     // 21
        [Customer(father: new string('a', 201))],
        [Customer(gender: new string('a', 21))],
        [Customer(nationality: new string('a', 121))]
    ];

    [Theory]
    [MemberData(nameof(OverLongValues))]
    public void A_value_longer_than_its_column_is_refused_instead_of_failing_in_sql(CreateCustomerDto dto)
    {
        var (createOk, updateOk, _) = Validate(dto);
        createOk.Should().BeFalse();
        updateOk.Should().BeFalse();
    }

    // ---------------------------------------------------------------- markup and control characters

    public static IEnumerable<object[]> MarkupInNameFields() =>
    [
        [Customer(fullName: "<script>alert(1)</script>")],
        [Customer(fullName: "Ahmed <b>Khan")],
        [Customer(fullName: "Ahmed\tKhan")],
        [Customer(fullName: "Ahmed\nKhan")],
        [Customer(father: "<img src=x onerror=alert(1)>")],
        [Customer(nationality: "Pakistani>")],
        [Customer(nationality: "Paki\u0000stani")]
    ];

    [Theory]
    [MemberData(nameof(MarkupInNameFields))]
    public void Names_and_nationality_refuse_angle_brackets_and_control_characters(CreateCustomerDto dto)
    {
        var (createOk, updateOk, messages) = Validate(dto);
        createOk.Should().BeFalse();
        updateOk.Should().BeFalse();
        messages.Should().EndWith("cannot contain < or > or control characters.");
    }

    [Theory]
    [InlineData("Muhammad Ali O'Brien-Khan Jr.")]
    [InlineData("محمد علی")]
    [InlineData("José Ángel & Sons (Pvt.) Ltd")]
    [InlineData("می‌خواهم")]            // zero-width non-joiner, part of ordinary Persian / Urdu spelling
    public void Real_names_are_accepted(string name)
    {
        var (createOk, updateOk, messages) = Validate(Customer(fullName: name, father: name));
        createOk.Should().BeTrue(messages);
        updateOk.Should().BeTrue(messages);
    }

    [Fact]
    public void Address_keeps_line_breaks_and_brackets_but_refuses_other_control_characters()
    {
        Validate(Customer(address: "House 12 <near> Park\r\nF-7/2, Islamabad")).CreateOk.Should().BeTrue();

        var (createOk, updateOk, messages) = Validate(Customer(address: "House 12\u0000, F-7"));
        createOk.Should().BeFalse();
        updateOk.Should().BeFalse();
        messages.Should().Be("Address cannot contain control characters.");
    }

    // ---------------------------------------------------------------- rows saved before these rules

    /// <summary>
    /// A row another writer saved before these rules: WhatsApp keeps the raw profile name, old
    /// forms took any phone and any CNIC. Editing an unrelated field must still save.
    /// </summary>
    private static CustomerDto LegacyRow(int id = 9) =>
        new(id, "Ali <3", "N/A", null, "Old\u0001address", "12345", true, DateTime.UtcNow,
            FatherOrHusbandName: "Khan <Sr>", Nationality: "PK\tPakistan");

    private static async Task<FluentValidation.Results.ValidationResult> ValidateUpdateAgainst(
        CustomerDto stored, UpdateCustomerDto incoming)
    {
        var repo = new Mock<ICustomerRepository>();
        repo.Setup(r => r.GetByIdAsync(stored.Id, It.IsAny<CancellationToken>())).ReturnsAsync(stored);
        // The request pipeline (ValidationBehavior) calls ValidateAsync.
        return await new UpdateCustomerCommandValidator(repo.Object).ValidateAsync(new UpdateCustomerCommand(stored.Id, incoming));
    }

    private static UpdateCustomerDto SameAs(CustomerDto c, string? address = null) =>
        new(c.FullName, c.Phone, c.Email, address ?? c.Address, c.CNIC, c.FatherOrHusbandName, c.Gender, c.DateOfBirth, c.Nationality);

    [Fact]
    public async Task Update_lets_through_stored_values_the_user_did_not_change()
    {
        var stored = LegacyRow();

        var result = await ValidateUpdateAgainst(stored, SameAs(stored, address: stored.Address));

        result.IsValid.Should().BeTrue(string.Join("; ", result.Errors.Select(e => e.ErrorMessage)));
    }

    [Fact]
    public async Task Update_compares_the_stored_value_trimmed_and_the_cnic_without_separators()
    {
        var stored = LegacyRow() with { CNIC = "3520112345671" };
        var incoming = SameAs(stored) with { FullName = " Ali <3 ", CNIC = "35201-1234567-1" };

        (await ValidateUpdateAgainst(stored, incoming)).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Update_still_judges_every_value_the_user_changed()
    {
        var stored = LegacyRow();
        var incoming = new UpdateCustomerDto(
            "Bob <b>", "call me", null, "New\u0002address", "1234", "Raza <x>", null, null, "<i>PK</i>");

        var result = await ValidateUpdateAgainst(stored, incoming);

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(new[]
        {
            "Customer.FullName", "Customer.Phone", "Customer.Address", "Customer.CNIC",
            "Customer.FatherOrHusbandName", "Customer.Nationality"
        });
    }

    [Fact]
    public async Task Update_of_an_unknown_id_judges_every_value()
    {
        var repo = new Mock<ICustomerRepository>();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SheikhTravelSystem.Application.Common.Exceptions.NotFoundException("Customer", 9));
        var stored = LegacyRow();

        var result = await new UpdateCustomerCommandValidator(repo.Object)
            .ValidateAsync(new UpdateCustomerCommand(9, SameAs(stored)));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Create_never_exempts_a_value()
    {
        var (createOk, _, _) = Validate(Customer(fullName: "Ali <3", phone: "N/A", cnic: "12345"));
        createOk.Should().BeFalse();
    }

    [Theory]
    // Same CNIC spelled another way: keep the stored text, old exact-match check only.
    [InlineData("3520112345671", "35201-1234567-1", "3520112345671", true)]
    [InlineData("35201-1234567-1", "35201-1234567-1", "35201-1234567-1", true)]
    [InlineData("12345", "12345", "12345", true)]
    // New or changed number: the separator-blind check, normalised value written.
    [InlineData(null, "35201-1234567-1", "35201-1234567-1", false)]
    [InlineData("3520112345671", "35201-7654321-1", "35201-7654321-1", false)]
    [InlineData("AB1234567", "ab1234567", "ab1234567", false)]
    [InlineData("3520112345671", null, null, false)]
    [InlineData("3520112345671", "  ", null, false)]
    public void Update_keeps_an_unchanged_cnic_as_stored(string? stored, string? incoming, string? expectedValue, bool exactOnly)
    {
        var (value, exact) = CustomerRepository.ResolveCnicForUpdate(stored, incoming);

        value.Should().Be(expectedValue);
        exact.Should().Be(exactOnly);
    }
}
