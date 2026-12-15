using Dapper;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Tenants;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>
/// Add Company and the company record on a real SQL Server: the migration, what creating a company
/// writes (record, phone setting, security policies), and that changing one company's record leaves
/// every other company's rows as they were. Runs on the throwaway database of
/// <see cref="TravelNexusLiveDbFixture"/>; without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// Every test makes its own companies.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class TenantCompanyRecordLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private sealed class StoredRecord
    {
        public string? LegalName { get; set; }
        public string? TradeLicenseNumber { get; set; }
        public string? InternalNotes { get; set; }
        public string? Phone { get; set; }
        public int BillingRows { get; set; }
        public int PhoneRows { get; set; }
    }

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    /// <summary>What is in the tables for one company, read without the code under test.</summary>
    private async Task<StoredRecord> StoredAsync(int tenantId)
    {
        await using var db = fixture.OpenDb();
        return await db.QuerySingleAsync<StoredRecord>("""
            SELECT
                (SELECT tb.LegalName FROM TenantBilling tb WHERE tb.TenantId = @TenantId) AS LegalName,
                (SELECT tb.TradeLicenseNumber FROM TenantBilling tb WHERE tb.TenantId = @TenantId) AS TradeLicenseNumber,
                (SELECT t.InternalNotes FROM Tenants t WHERE t.Id = @TenantId) AS InternalNotes,
                (SELECT ps.Value FROM PlatformSettings ps
                 WHERE ps.TenantId = @TenantId AND ps.Category = N'General' AND ps.[Key] = N'Phone') AS Phone,
                (SELECT COUNT(*) FROM TenantBilling tb WHERE tb.TenantId = @TenantId) AS BillingRows,
                (SELECT COUNT(*) FROM PlatformSettings ps
                 WHERE ps.TenantId = @TenantId AND ps.Category = N'General' AND ps.[Key] = N'Phone') AS PhoneRows;
            """, new { TenantId = tenantId });
    }

    private ProvisionTenantCommand NewCompany(string slug) => new()
    {
        Name = $"Live {slug}",
        Slug = slug,
        PlanName = "Starter",
        MaxGpsDevices = 5,
        AdminFullName = "Live Admin",
        AdminEmail = $"{slug}@live-sql.example",
        AdminPassword = "Live-Sql-Pass-1!",
        Country = "Pakistan",
        CurrencyCode = "PKR",
        TimeZone = "Asia/Karachi"
    };

    private async Task<int> CreateAsync(ProvisionTenantCommand command)
    {
        using var session = fixture.Open(fixture.A);
        var result = await session.Ok(command);
        result.AdminInvitation.Should().Be(ProvisionTenantResult.InvitationNotRequested);
        return result.TenantId;
    }

    private async Task UpdateAsync(int tenantId, string? legalName, string? licence, string? phone, string? notes)
    {
        using var session = fixture.Open(fixture.A);
        (await session.Ok(new UpdateTenantCompanyRecordCommand(tenantId, legalName, licence, phone, notes)))
            .Should().BeTrue();
    }

    [TravelLiveSqlFact]
    public async Task The_migration_added_three_empty_columns_and_running_it_again_changes_nothing()
    {
        var company = await fixture.CreateTenantAsync(Unique("rec-mig"), enableTravel: false);
        await UpdateAsync(company.TenantId, "Kept Legal Name", "KEPT-1", "03001112223", "Kept notes");

        await using (var db = fixture.OpenDb())
        {
            (await db.ExecuteScalarAsync<int?>("SELECT COL_LENGTH('dbo.TenantBilling', 'LegalName')")).Should().Be(400);
            (await db.ExecuteScalarAsync<int?>("SELECT COL_LENGTH('dbo.TenantBilling', 'TradeLicenseNumber')")).Should().Be(200);
            (await db.ExecuteScalarAsync<int?>("SELECT COL_LENGTH('dbo.Tenants', 'InternalNotes')")).Should().Be(4000);
            (await db.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM sys.columns
                WHERE is_nullable = 0
                  AND ((object_id = OBJECT_ID('dbo.TenantBilling') AND name IN (N'LegalName', N'TradeLicenseNumber'))
                    OR (object_id = OBJECT_ID('dbo.Tenants') AND name = N'InternalNotes'));
                """)).Should().Be(0, "an existing company must not need a value");
        }

        await TenantCompanyRecordMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        await TenantCompanyRecordMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);

        var stored = await StoredAsync(company.TenantId);
        stored.LegalName.Should().Be("Kept Legal Name");
        stored.TradeLicenseNumber.Should().Be("KEPT-1");
        stored.InternalNotes.Should().Be("Kept notes");
        stored.Phone.Should().Be("03001112223");
    }

    [TravelLiveSqlFact]
    public async Task A_company_made_before_the_migration_reads_as_an_empty_record()
    {
        var company = await fixture.CreateTenantAsync(Unique("rec-old"), enableTravel: false);

        using var session = fixture.Open(fixture.A);
        var detail = await session.Ok(new GetTenantByIdQuery(company.TenantId));

        detail.LegalName.Should().BeNull();
        detail.TradeLicenseNumber.Should().BeNull();
        detail.CompanyPhone.Should().BeNull();
        detail.InternalNotes.Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task Creating_a_company_saves_its_record_and_the_platform_detail_reads_it_back()
    {
        var slug = Unique("rec-new");
        var tenantId = await CreateAsync(NewCompany(slug) with
        {
            LegalName = "  Live Record (Pvt) Ltd  ",
            TradeLicenseNumber = "TL-55012",
            CompanyPhone = "03004445556",
            InternalNotes = "Referred by a partner. Invoice quarterly."
        });

        var stored = await StoredAsync(tenantId);
        stored.LegalName.Should().Be("Live Record (Pvt) Ltd");
        stored.TradeLicenseNumber.Should().Be("TL-55012");
        stored.InternalNotes.Should().Be("Referred by a partner. Invoice quarterly.");
        stored.Phone.Should().Be("03004445556");
        stored.BillingRows.Should().Be(1);
        stored.PhoneRows.Should().Be(1);

        using var session = fixture.Open(fixture.A);
        var detail = await session.Ok(new GetTenantByIdQuery(tenantId));
        detail.Slug.Should().Be(slug);
        detail.LegalName.Should().Be("Live Record (Pvt) Ltd");
        detail.TradeLicenseNumber.Should().Be("TL-55012");
        detail.CompanyPhone.Should().Be("03004445556");
        detail.InternalNotes.Should().Be("Referred by a partner. Invoice quarterly.");
    }

    [TravelLiveSqlFact]
    public async Task Creating_a_company_without_a_record_writes_no_billing_row_and_no_phone_setting()
    {
        var tenantId = await CreateAsync(NewCompany(Unique("rec-none")));

        var stored = await StoredAsync(tenantId);
        stored.BillingRows.Should().Be(0);
        stored.PhoneRows.Should().Be(0);
        stored.InternalNotes.Should().BeNull();
    }

    /// <summary>Before this change the billing row was written only for a contact, an email or a tax number.</summary>
    [TravelLiveSqlFact]
    public async Task A_billing_address_on_its_own_is_no_longer_dropped()
    {
        var tenantId = await CreateAsync(NewCompany(Unique("rec-addr")) with { BillingAddress = "12 Canal Road, Lahore" });

        await using var db = fixture.OpenDb();
        (await db.ExecuteScalarAsync<string?>(
            "SELECT BillingAddress FROM TenantBilling WHERE TenantId = @TenantId", new { TenantId = tenantId }))
            .Should().Be("12 Canal Road, Lahore");
    }

    /// <summary>
    /// The security choices of the form reach the table that sign-in and the audit engine read.
    /// Before this change they were written only to the legacy TenantSecuritySettings row.
    /// </summary>
    [TravelLiveSqlFact]
    public async Task Creating_a_company_writes_its_security_choices_as_policies()
    {
        var tenantId = await CreateAsync(NewCompany(Unique("rec-sec")) with
        {
            PasswordExpiryDays = 60,
            SessionTimeoutMinutes = 45,
            IsMfaRequired = false,
            // The form no longer offers this; the server keeps audit on whatever is sent.
            IsAuditLoggingEnabled = false
        });

        await using var db = fixture.OpenDb();
        var policies = (await db.QueryAsync<(string PolicyKey, string PolicyValue)>(
                "SELECT PolicyKey, PolicyValue FROM TenantSecurityPolicies WHERE TenantId = @TenantId",
                new { TenantId = tenantId }))
            .ToDictionary(p => p.PolicyKey, p => p.PolicyValue, StringComparer.OrdinalIgnoreCase);

        policies[SecurityPolicyKeys.PasswordMaxAgeDays].Should().Be("60");
        policies[SecurityPolicyKeys.SessionIdleTimeoutMinutes].Should().Be("45");
        policies[SecurityPolicyKeys.ComplianceMfaRequired].Should().Be("false");
        policies[SecurityPolicyKeys.AuditLevel].Should().Be("Always");
    }

    [TravelLiveSqlFact]
    public async Task Changing_one_company_record_leaves_every_other_company_as_it_was()
    {
        var first = await fixture.CreateTenantAsync(Unique("rec-one"), enableTravel: false);
        var second = await fixture.CreateTenantAsync(Unique("rec-two"), enableTravel: false);
        await UpdateAsync(first.TenantId, "First Legal", "TL-FIRST", "03001110001", "Notes about the first");
        await UpdateAsync(second.TenantId, "Second Legal", "TL-SECOND", "03002220002", "Notes about the second");

        await UpdateAsync(first.TenantId, "First Legal Renamed", null, "03009990009", "  ");

        var changed = await StoredAsync(first.TenantId);
        changed.LegalName.Should().Be("First Legal Renamed");
        changed.TradeLicenseNumber.Should().BeNull();
        changed.Phone.Should().Be("03009990009");
        changed.InternalNotes.Should().BeNull();
        changed.BillingRows.Should().Be(1);
        changed.PhoneRows.Should().Be(1, "the phone setting is changed in place, never added twice");

        var untouched = await StoredAsync(second.TenantId);
        untouched.LegalName.Should().Be("Second Legal");
        untouched.TradeLicenseNumber.Should().Be("TL-SECOND");
        untouched.Phone.Should().Be("03002220002");
        untouched.InternalNotes.Should().Be("Notes about the second");
    }

    /// <summary>The repository reads by company id and returns that company's values only.</summary>
    [TravelLiveSqlFact]
    public async Task Reading_a_record_returns_only_that_company_and_nothing_for_an_unknown_id()
    {
        var first = await fixture.CreateTenantAsync(Unique("rec-rda"), enableTravel: false);
        var second = await fixture.CreateTenantAsync(Unique("rec-rdb"), enableTravel: false);
        await UpdateAsync(first.TenantId, "Reader One", "TL-R1", "03001230001", "Only about one");

        using var session = fixture.Open(fixture.A);
        var repository = session.Get<IPlatformRepository>();

        var one = await repository.GetTenantCompanyRecordAsync(first.TenantId);
        one.LegalName.Should().Be("Reader One");
        one.InternalNotes.Should().Be("Only about one");

        var two = await repository.GetTenantCompanyRecordAsync(second.TenantId);
        two.LegalName.Should().BeNull();
        two.TradeLicenseNumber.Should().BeNull();
        two.CompanyPhone.Should().BeNull();
        two.InternalNotes.Should().BeNull();

        var nobody = await repository.GetTenantCompanyRecordAsync(int.MaxValue);
        nobody.LegalName.Should().BeNull();
        nobody.InternalNotes.Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task Clearing_a_record_that_was_never_filled_adds_no_rows()
    {
        var company = await fixture.CreateTenantAsync(Unique("rec-clr"), enableTravel: false);

        await UpdateAsync(company.TenantId, null, null, null, null);

        var stored = await StoredAsync(company.TenantId);
        stored.BillingRows.Should().Be(0);
        stored.PhoneRows.Should().Be(0);
    }

    [TravelLiveSqlFact]
    public async Task A_change_is_audited_against_the_company_without_the_text_of_the_notes()
    {
        var company = await fixture.CreateTenantAsync(Unique("rec-aud"), enableTravel: false);
        const string notes = "Audit-marker-7Q2 dispute about the March invoice";

        await UpdateAsync(company.TenantId, "Audited Ltd", "TL-AUD", "03007770007", notes);

        await using var db = fixture.OpenDb();
        (await db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM AuditEvents
            WHERE EntityType = N'TenantCompanyRecord' AND EntityId = @TenantId AND Action = N'Update' AND Success = 1
            """, new { company.TenantId })).Should().Be(1);
        (await db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM AuditEvents
            WHERE OldValues LIKE N'%Audit-marker-7Q2%' OR NewValues LIKE N'%Audit-marker-7Q2%' OR Message LIKE N'%Audit-marker-7Q2%'
            """)).Should().Be(0, "the audit trail of a company can be opened by people who must not read staff notes");
    }

    /// <summary>The existing billing details of a company survive a change of its record.</summary>
    [TravelLiveSqlFact]
    public async Task Changing_the_record_keeps_the_billing_contact_and_tax_number()
    {
        var tenantId = await CreateAsync(NewCompany(Unique("rec-bill")) with
        {
            BillingContactName = "Accounts Desk",
            BillingEmail = "accounts@live-sql.example",
            CompanyTRN = "NTN-778899"
        });

        await UpdateAsync(tenantId, "Billing Kept Ltd", "TL-BK", null, null);

        await using var db = fixture.OpenDb();
        var row = await db.QuerySingleAsync<(string? BillingContactName, string? BillingEmail, string? CompanyTRN, string? LegalName)>(
            "SELECT BillingContactName, BillingEmail, CompanyTRN, LegalName FROM TenantBilling WHERE TenantId = @TenantId",
            new { TenantId = tenantId });
        row.BillingContactName.Should().Be("Accounts Desk");
        row.BillingEmail.Should().Be("accounts@live-sql.example");
        row.CompanyTRN.Should().Be("NTN-778899");
        row.LegalName.Should().Be("Billing Kept Ltd");
    }

    [TravelLiveSqlFact]
    public async Task A_company_that_does_not_exist_is_not_found_and_nothing_is_written()
    {
        using var session = fixture.Open(fixture.A);

        var act = () => session.Send(new UpdateTenantCompanyRecordCommand(int.MaxValue, "Ghost Ltd", "TL-0", "03000000000", "ghost"));

        await act.Should().ThrowAsync<NotFoundException>();
        var stored = await StoredAsync(int.MaxValue);
        stored.BillingRows.Should().Be(0);
        stored.PhoneRows.Should().Be(0);
    }

    [TravelLiveSqlFact]
    public async Task A_slug_in_use_is_taken_and_a_new_one_is_available()
    {
        var company = await fixture.CreateTenantAsync(Unique("rec-slug"), enableTravel: false);
        using var session = fixture.Open(fixture.A);

        (await session.Ok(new GetTenantSlugAvailabilityQuery(company.Slug.ToUpperInvariant())))
            .Should().Be(new TenantSlugAvailabilityDto(company.Slug, Available: false));

        var free = Unique("rec-free");
        (await session.Ok(new GetTenantSlugAvailabilityQuery(free)))
            .Should().Be(new TenantSlugAvailabilityDto(free, Available: true));
    }
}
