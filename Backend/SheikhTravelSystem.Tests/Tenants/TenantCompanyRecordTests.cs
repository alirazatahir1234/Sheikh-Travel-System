using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Tenants;
using TenantArchiveCheckRow = SheikhTravelSystem.Application.Features.Platform.TenantArchiveCheckRow;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>
/// The company record (legal name, trade licence, phone, internal notes) and the slug check:
/// who may change or ask, what is stored, and that the staff-only notes stay in platform code.
/// </summary>
public class TenantCompanyRecordTests
{
    private const int TenantId = 41;

    private readonly Mock<IPlatformRepository> _platform = new();
    private readonly Mock<ITenantRepository> _tenants = new();
    private readonly Mock<IPlatformScope> _scope = new();

    private TenantCompanyRecord? _saved;

    public TenantCompanyRecordTests()
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(true);
        _platform
            .Setup(p => p.UpdateTenantCompanyRecordAsync(
                It.IsAny<int>(), It.IsAny<TenantCompanyRecord>(), It.IsAny<CancellationToken>()))
            .Callback<int, TenantCompanyRecord, CancellationToken>((_, record, _) => _saved = record)
            .ReturnsAsync(true);
        // X1: the archive guard runs before the update; return a non-archived row by default.
        _platform.Setup(p => p.GetTenantArchiveCheckAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantArchiveCheckRow { DeletedAt = null });
    }

    private UpdateTenantCompanyRecordCommandHandler UpdateHandler() => new(_platform.Object, _scope.Object);
    private GetTenantSlugAvailabilityQueryHandler SlugHandler() => new(_tenants.Object, _scope.Object);

    private static UpdateTenantCompanyRecordCommand Update(
        string? legalName = "Test Travel (Pvt) Ltd",
        string? licence = "TL-2291",
        string? phone = "03001234567",
        string? notes = "Pays late. Call before suspending.") =>
        new(TenantId, legalName, licence, phone, notes);

    // ── Update ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_record_is_saved_for_the_company_named_in_the_request()
    {
        var result = await UpdateHandler().Handle(Update(), CancellationToken.None);

        result.Success.Should().BeTrue();
        _scope.Verify(s => s.EnsureTenantAccess(TenantId), Times.Once);
        _platform.Verify(p => p.UpdateTenantCompanyRecordAsync(
            TenantId, It.IsAny<TenantCompanyRecord>(), It.IsAny<CancellationToken>()), Times.Once);
        _saved!.LegalName.Should().Be("Test Travel (Pvt) Ltd");
        _saved.TradeLicenseNumber.Should().Be("TL-2291");
        _saved.CompanyPhone.Should().Be("03001234567");
        _saved.InternalNotes.Should().Be("Pays late. Call before suspending.");
    }

    [Fact]
    public async Task Values_are_trimmed_and_a_blank_field_is_stored_as_nothing()
    {
        await UpdateHandler().Handle(
            Update(legalName: "  Test Travel Ltd  ", licence: "   ", phone: "", notes: null), CancellationToken.None);

        _saved!.LegalName.Should().Be("Test Travel Ltd");
        _saved.TradeLicenseNumber.Should().BeNull();
        _saved.CompanyPhone.Should().BeNull();
        _saved.InternalNotes.Should().BeNull();
    }

    [Fact]
    public async Task Someone_without_the_platform_permission_changes_nothing()
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(false);

        var result = await UpdateHandler().Handle(Update(), CancellationToken.None);

        result.Success.Should().BeFalse();
        _platform.Verify(p => p.UpdateTenantCompanyRecordAsync(
            It.IsAny<int>(), It.IsAny<TenantCompanyRecord>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_company_the_caller_may_not_reach_is_refused_before_anything_is_written()
    {
        _scope.Setup(s => s.EnsureTenantAccess(TenantId)).Throws(new ForbiddenException());

        var act = () => UpdateHandler().Handle(Update(), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        _platform.Verify(p => p.UpdateTenantCompanyRecordAsync(
            It.IsAny<int>(), It.IsAny<TenantCompanyRecord>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_company_that_does_not_exist_is_reported_as_not_found()
    {
        _platform
            .Setup(p => p.UpdateTenantCompanyRecordAsync(
                It.IsAny<int>(), It.IsAny<TenantCompanyRecord>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var act = () => UpdateHandler().Handle(Update(), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public void A_change_of_the_record_is_audited_against_the_company_it_changed()
    {
        IAuditableCommand command = Update();

        command.AuditEntityId.Should().Be(TenantId);
        command.AuditEntityName.Should().Be("TenantCompanyRecord");
        command.AuditAction.Should().Be("Update");
        AuditEventRegistrySeed.ResolveEventKey(command.AuditEntityName, command.AuditAction)
            .Should().Be(AuditEventKeys.GenericUpdate);
    }

    [Fact]
    public void The_update_accepts_an_empty_record_and_the_longest_allowed_values()
    {
        var validator = new UpdateTenantCompanyRecordCommandValidator();

        validator.Validate(new UpdateTenantCompanyRecordCommand(TenantId, null, null, null, null))
            .IsValid.Should().BeTrue();
        validator.Validate(new UpdateTenantCompanyRecordCommand(
                TenantId,
                new string('a', TenantCompanyRecord.LegalNameMaxLength),
                new string('b', TenantCompanyRecord.TradeLicenseNumberMaxLength),
                new string('1', 20),
                new string('c', TenantCompanyRecord.InternalNotesMaxLength)))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void The_update_rejects_values_that_would_not_fit_the_columns()
    {
        var validator = new UpdateTenantCompanyRecordCommandValidator();

        var result = validator.Validate(new UpdateTenantCompanyRecordCommand(
            TenantId,
            new string('a', TenantCompanyRecord.LegalNameMaxLength + 1),
            new string('b', TenantCompanyRecord.TradeLicenseNumberMaxLength + 1),
            null,
            new string('c', TenantCompanyRecord.InternalNotesMaxLength + 1)));

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(
            nameof(UpdateTenantCompanyRecordCommand.LegalName),
            nameof(UpdateTenantCompanyRecordCommand.TradeLicenseNumber),
            nameof(UpdateTenantCompanyRecordCommand.InternalNotes));
    }

    [Fact]
    public void The_update_rejects_a_company_id_that_is_not_a_company()
    {
        new UpdateTenantCompanyRecordCommandValidator()
            .Validate(new UpdateTenantCompanyRecordCommand(0, null, null, null, null))
            .IsValid.Should().BeFalse();
    }

    // The company's own Settings → General page accepts only 7 to 20 digits for "Phone" and refuses
    // to save while the stored value has another shape, so the platform form must not store one.
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("03001234567", true)]
    [InlineData(" 03001234567 ", true)]
    [InlineData("1234567", true)]
    [InlineData("12345678901234567890", true)]
    [InlineData("123456", false)]
    [InlineData("123456789012345678901", false)]
    [InlineData("+923001234567", false)]
    [InlineData("0300 1234567", false)]
    [InlineData("0300-1234567", false)]
    public void The_company_phone_follows_the_rule_of_the_company_settings_page(string? phone, bool valid)
    {
        TenantCompanyRecord.IsValidCompanyPhone(phone).Should().Be(valid);

        new UpdateTenantCompanyRecordCommandValidator()
            .Validate(new UpdateTenantCompanyRecordCommand(TenantId, null, null, phone, null))
            .IsValid.Should().Be(valid);

        new ProvisionTenantCommandValidator()
            .Validate(ValidProvision() with { CompanyPhone = phone })
            .IsValid.Should().Be(valid);
    }

    // ── Create ──────────────────────────────────────────────────────────────

    private static ProvisionTenantCommand ValidProvision() => new()
    {
        Name = "Test Travel Co",
        Slug = "test-travel",
        AdminFullName = "Jane Admin",
        AdminEmail = "admin@test-travel.example",
        AdminPassword = "password123"
    };

    [Fact]
    public void A_new_company_may_leave_every_record_field_empty()
    {
        new ProvisionTenantCommandValidator().Validate(ValidProvision()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void A_new_company_is_rejected_when_a_record_field_would_not_fit_its_column()
    {
        var result = new ProvisionTenantCommandValidator().Validate(ValidProvision() with
        {
            LegalName = new string('a', TenantCompanyRecord.LegalNameMaxLength + 1),
            TradeLicenseNumber = new string('b', TenantCompanyRecord.TradeLicenseNumberMaxLength + 1),
            InternalNotes = new string('c', TenantCompanyRecord.InternalNotesMaxLength + 1)
        });

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(
            nameof(ProvisionTenantCommand.LegalName),
            nameof(ProvisionTenantCommand.TradeLicenseNumber),
            nameof(ProvisionTenantCommand.InternalNotes));
    }

    // ── Read ────────────────────────────────────────────────────────────────

    private void GivenACompanyWithARecord()
    {
        _platform
            .Setup(p => p.GetTenantDetailRowAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(DetailRow());
        _platform
            .Setup(p => p.GetTenantModuleCodesOrderedAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<string> { "GPS" });
        _platform
            .Setup(p => p.GetTenantCompanyRecordAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantCompanyRecord
            {
                LegalName = "Test Travel (Pvt) Ltd",
                TradeLicenseNumber = "TL-2291",
                CompanyPhone = "03001234567",
                InternalNotes = "Pays late."
            });
    }

    [Fact]
    public async Task The_platform_company_detail_carries_the_record()
    {
        GivenACompanyWithARecord();
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsView)).Returns(true);

        var result = await new GetTenantByIdQueryHandler(_platform.Object, _scope.Object)
            .Handle(new GetTenantByIdQuery(TenantId), CancellationToken.None);

        _scope.Verify(s => s.EnsureTenantAccess(TenantId), Times.Once);
        result.Data!.LegalName.Should().Be("Test Travel (Pvt) Ltd");
        result.Data.TradeLicenseNumber.Should().Be("TL-2291");
        result.Data.CompanyPhone.Should().Be("03001234567");
        result.Data.InternalNotes.Should().Be("Pays late.");
    }

    /// <summary>
    /// A company may read its own tenant id past the tenant-access check, so the record is held back
    /// from anyone who is not platform staff, whatever endpoint the query was sent from.
    /// </summary>
    [Fact]
    public async Task Without_the_platform_permission_the_detail_carries_no_record_and_no_notes()
    {
        GivenACompanyWithARecord();
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsView)).Returns(false);

        var result = await new GetTenantByIdQueryHandler(_platform.Object, _scope.Object)
            .Handle(new GetTenantByIdQuery(TenantId), CancellationToken.None);

        result.Data!.InternalNotes.Should().BeNull();
        result.Data.LegalName.Should().BeNull();
        result.Data.TradeLicenseNumber.Should().BeNull();
        result.Data.CompanyPhone.Should().BeNull();
        _platform.Verify(p => p.GetTenantCompanyRecordAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>A detail row with only what the handler needs; Dapper fills the rest in production.</summary>
    private static TenantDetailDto DetailRow() =>
        (TenantDetailDto)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(TenantDetailDto));

    // ── Slug ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_slug_another_company_has_is_reported_as_taken()
    {
        _tenants.Setup(t => t.SlugExistsAsync("acme", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await SlugHandler().Handle(new GetTenantSlugAvailabilityQuery("acme"), CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data.Should().Be(new TenantSlugAvailabilityDto("acme", Available: false));
    }

    [Fact]
    public async Task A_free_slug_is_reported_as_available()
    {
        _tenants.Setup(t => t.SlugExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await SlugHandler().Handle(new GetTenantSlugAvailabilityQuery("new-co"), CancellationToken.None);

        result.Data.Should().Be(new TenantSlugAvailabilityDto("new-co", Available: true));
    }

    [Fact]
    public async Task The_slug_is_checked_in_the_form_it_would_be_saved_in()
    {
        _tenants.Setup(t => t.SlugExistsAsync("acme", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await SlugHandler().Handle(new GetTenantSlugAvailabilityQuery("  ACME "), CancellationToken.None);

        result.Data.Should().Be(new TenantSlugAvailabilityDto("acme", Available: false));
    }

    [Fact]
    public async Task Someone_without_the_platform_permission_learns_nothing_about_slugs()
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(false);

        var result = await SlugHandler().Handle(new GetTenantSlugAvailabilityQuery("acme"), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Data.Should().BeNull();
        _tenants.Verify(t => t.SlugExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("acme", true)]
    [InlineData("acme-travel-2", true)]
    [InlineData(" Acme ", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("acme travel", false)]
    [InlineData("acme_travel", false)]
    [InlineData("acme/travel", false)]
    public void Only_a_slug_of_the_saved_shape_is_checked(string? slug, bool valid)
    {
        new GetTenantSlugAvailabilityQueryValidator()
            .Validate(new GetTenantSlugAvailabilityQuery(slug))
            .IsValid.Should().Be(valid);
    }

    // ── Staff-only notes stay in platform code ──────────────────────────────

    /// <summary>
    /// Internal notes are what platform staff write about a company. Nothing a company can call may
    /// read them, so the name may appear only in the platform's own files. A new file that mentions
    /// it fails here: check that it is platform-only (Platform.Tenants.* permission) before adding it.
    /// </summary>
    [Fact]
    public void Internal_notes_are_named_only_in_platform_files()
    {
        string[] allowed =
        [
            "SheikhTravelSystem.API/Controllers/TenantsController.cs",
            "SheikhTravelSystem.Application/Features/Platform/PlatformDtos.cs",
            "SheikhTravelSystem.Application/Features/Platform/PlatformHandlers.cs",
            "SheikhTravelSystem.Application/Features/Tenants/ProvisionTenantCommand.cs",
            "SheikhTravelSystem.Application/Features/Tenants/ProvisionTenantCommandValidator.cs",
            "SheikhTravelSystem.Application/Features/Tenants/UpdateTenantCompanyRecordCommand.cs",
            "SheikhTravelSystem.Infrastructure/Persistence/Migrations/TenantCompanyRecordMigration.cs",
            "SheikhTravelSystem.Infrastructure/Persistence/Repositories/PlatformRepository.Tenants.cs",
            "SheikhTravelSystem.Infrastructure/Persistence/TenantProvisioningService.cs",
            // X1: the purge tombstone clears InternalNotes — this is platform-only code.
            "SheikhTravelSystem.Infrastructure/Services/Tenants/TenantPurgeService.cs",
        ];

        var root = FindBackendRoot();
        var separators = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
        var mentioning = new[] { "SheikhTravelSystem.API", "SheikhTravelSystem.Application", "SheikhTravelSystem.Infrastructure", "SheikhTravelSystem.Domain" }
            .Select(project => Path.Combine(root, project))
            .Where(Directory.Exists)
            .SelectMany(project => Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories))
            .Where(path =>
            {
                var parts = Path.GetRelativePath(root, path).Split(separators);
                return !parts.Contains("bin") && !parts.Contains("obj");
            })
            .Where(path => File.ReadAllText(path).Contains("InternalNotes", StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

        mentioning.Should().BeEquivalentTo(allowed);
    }

    /// <summary>The detail DTO that carries the notes is returned by one endpoint, and it is platform-only.</summary>
    [Fact]
    public void The_endpoints_that_read_or_write_the_record_need_the_platform_permission()
    {
        var root = FindBackendRoot();
        var controller = File.ReadAllText(Path.Combine(root, "SheikhTravelSystem.API", "Controllers", "TenantsController.cs"));

        var routes = new (string Route, string Permission)[]
        {
            ("[HttpGet(\"{id:int}\")]", "[RequirePermission(PlatformPermissions.TenantsView)]"),
            ("[HttpPut(\"{id:int}/company-record\")]", "[RequirePermission(PlatformPermissions.TenantsManage)]"),
            ("[HttpGet(\"slug-availability\")]", "[RequirePermission(PlatformPermissions.TenantsManage)]"),
        };
        foreach (var (route, permission) in routes)
        {
            var at = controller.IndexOf(route, StringComparison.Ordinal);
            at.Should().BeGreaterThan(0, $"{route} should exist");
            var attributeAbove = controller[..at].TrimEnd().Split('\n')[^1].Trim();
            attributeAbove.Should().Be(permission, $"{route} is platform-only");
        }

        // Platform.Tenants.* is honoured only for a token of the platform's own tenant.
        PlatformPermissions.IsPlatformScopePermission(PlatformPermissions.TenantsView).Should().BeTrue();
        PlatformPermissions.IsPlatformScopePermission(PlatformPermissions.TenantsManage).Should().BeTrue();
    }

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(Path.Combine(backend, "SheikhTravelSystem.Infrastructure")))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend root.");
    }
}
