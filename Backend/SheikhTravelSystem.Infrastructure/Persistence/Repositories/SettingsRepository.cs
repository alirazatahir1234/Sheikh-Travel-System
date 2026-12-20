using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Settings;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed class SettingsRepository(IDbConnectionFactory dbFactory) : ISettingsRepository
{
    /// <summary>
    /// Legacy security keys that belonged to TenantSecuritySettings. After SEC2 these are
    /// managed exclusively by the Security Center (TenantSecurityPolicies). The Settings page
    /// must never read or write them.
    /// </summary>
    private static readonly HashSet<string> LegacySecurityKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "IsMfaRequired", "PasswordExpiryDays", "SessionTimeoutMinutes",
        "IsGdprEnabled", "IsAuditLoggingEnabled", "IsVatEnabled"
    };

    private static readonly HashSet<string> BrandingKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Website", "SupportEmail", "Country", "CurrencyCode", "TimeZone"
    };

    public async Task<Dictionary<string, string?>> GetByCategoryAsync(
        int tenantId,
        string category,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var values = await LoadGenericAsync(connection, tenantId, category, cancellationToken);

        // SEC2: security settings are now managed exclusively by Security Center — no overlay.
        if (string.Equals(category, SettingsCategories.Branding, StringComparison.OrdinalIgnoreCase))
            await OverlayBrandingAsync(connection, tenantId, values, cancellationToken);
        else if (string.Equals(category, SettingsCategories.General, StringComparison.OrdinalIgnoreCase)
                 || string.Equals(category, SettingsCategories.Localization, StringComparison.OrdinalIgnoreCase))
            await OverlayCompanyTimeZoneAsync(connection, tenantId, values, cancellationToken);

        return values;
    }

    public async Task SaveByCategoryAsync(
        int tenantId,
        string category,
        IReadOnlyDictionary<string, string?> values,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var isBranding = string.Equals(category, SettingsCategories.Branding, StringComparison.OrdinalIgnoreCase);
        var isSecurity = string.Equals(category, SettingsCategories.Security, StringComparison.OrdinalIgnoreCase);

        // SEC2: legacy security keys are now managed by Security Center. Strip them so they
        // are neither written to PlatformSettings nor to TenantSecuritySettings.
        var keysToStrip = isSecurity
            ? LegacySecurityKeys
            : isBranding
                ? BrandingKeys
                : null;

        var genericValues = keysToStrip is null
            ? values
            : values.Where(kv => !keysToStrip.Contains(kv.Key))
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        await SaveGenericAsync(connection, tenantId, category, genericValues, cancellationToken);

        // SEC2: SaveSecurityAsync removed — TenantSecuritySettings is read-only after backfill.
        if (isBranding)
            await SaveBrandingAsync(connection, tenantId, values, cancellationToken);
        else if (string.Equals(category, SettingsCategories.General, StringComparison.OrdinalIgnoreCase)
                 || string.Equals(category, SettingsCategories.Localization, StringComparison.OrdinalIgnoreCase))
            await SaveCompanyTimeZoneFromSettingsAsync(connection, tenantId, values, cancellationToken);
    }

    private static async Task<Dictionary<string, string?>> LoadGenericAsync(
        System.Data.IDbConnection connection, int tenantId, string category, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<(string Key, string? Value)>(new CommandDefinition("""
            SELECT [Key], Value FROM PlatformSettings
            WHERE TenantId = @TenantId AND Category = @Category AND IsActive = 1
            """, new { TenantId = tenantId, Category = category }, cancellationToken: ct));

        return rows.ToDictionary(r => r.Key, r => r.Value, StringComparer.OrdinalIgnoreCase);
    }

    private static async Task SaveGenericAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        string category,
        IReadOnlyDictionary<string, string?> values,
        CancellationToken ct)
    {
        foreach (var (key, value) in values)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF EXISTS (SELECT 1 FROM PlatformSettings WHERE TenantId = @TenantId AND Category = @Category AND [Key] = @Key)
                    UPDATE PlatformSettings SET Value = @Value, UpdatedAt = GETUTCDATE()
                    WHERE TenantId = @TenantId AND Category = @Category AND [Key] = @Key;
                ELSE
                    INSERT INTO PlatformSettings (TenantId, Category, [Key], Value)
                    VALUES (@TenantId, @Category, @Key, @Value);
                """, new { TenantId = tenantId, Category = category, Key = key, Value = value },
                cancellationToken: ct));
        }
    }

    private static async Task OverlayBrandingAsync(
        System.Data.IDbConnection connection, int tenantId, Dictionary<string, string?> target, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<(string? Website,
            string? SupportEmail, string? Country, string? CurrencyCode, string? TimeZone)?>(
            new CommandDefinition("""
                SELECT Website, SupportEmail, Country, CurrencyCode, TimeZone
                FROM TenantBranding WHERE TenantId = @TenantId
                """, new { TenantId = tenantId }, cancellationToken: ct));

        if (row is null) return;
        var b = row.Value;

        target["Website"] = b.Website;
        target["SupportEmail"] = b.SupportEmail;
        target["Country"] = b.Country;
        target["CurrencyCode"] = b.CurrencyCode;
        target["TimeZone"] = b.TimeZone;
    }

    /// <summary>
    /// Company timezone lives on TenantBranding; General/Localization schemas use key "Timezone".
    /// Prefer the branding column so Settings UI and branding stay aligned.
    /// </summary>
    private static async Task OverlayCompanyTimeZoneAsync(
        System.Data.IDbConnection connection, int tenantId, Dictionary<string, string?> target, CancellationToken ct)
    {
        var tz = await connection.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT TOP 1 TimeZone FROM TenantBranding WHERE TenantId = @TenantId
            """, new { TenantId = tenantId }, cancellationToken: ct));

        if (!string.IsNullOrWhiteSpace(tz))
            target["Timezone"] = tz;
    }

    private static async Task SaveCompanyTimeZoneFromSettingsAsync(
        System.Data.IDbConnection connection, int tenantId,
        IReadOnlyDictionary<string, string?> values, CancellationToken ct)
    {
        var tz = Get(values, "Timezone") ?? Get(values, "TimeZone");
        if (tz is null) return;

        await connection.ExecuteAsync(new CommandDefinition("""
            IF EXISTS (SELECT 1 FROM TenantBranding WHERE TenantId = @TenantId)
                UPDATE TenantBranding SET TimeZone = @TimeZone WHERE TenantId = @TenantId;
            ELSE
                INSERT INTO TenantBranding (TenantId, TimeZone)
                VALUES (@TenantId, @TimeZone);
            """, new { TenantId = tenantId, TimeZone = tz }, cancellationToken: ct));
    }

    private static async Task SaveBrandingAsync(
        System.Data.IDbConnection connection, int tenantId,
        IReadOnlyDictionary<string, string?> values, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            IF EXISTS (SELECT 1 FROM TenantBranding WHERE TenantId = @TenantId)
                UPDATE TenantBranding SET
                    Website = @Website,
                    SupportEmail = @SupportEmail,
                    Country = @Country,
                    CurrencyCode = @CurrencyCode,
                    TimeZone = @TimeZone
                WHERE TenantId = @TenantId;
            ELSE
                INSERT INTO TenantBranding (TenantId, Website, SupportEmail, Country, CurrencyCode, TimeZone)
                VALUES (@TenantId, @Website, @SupportEmail, @Country, @CurrencyCode, @TimeZone);
            """, new
        {
            TenantId = tenantId,
            Website = Get(values, "Website"),
            SupportEmail = Get(values, "SupportEmail"),
            Country = Get(values, "Country"),
            CurrencyCode = Get(values, "CurrencyCode"),
            TimeZone = Get(values, "TimeZone"),
        }, cancellationToken: ct));
    }

    private static string? Get(IReadOnlyDictionary<string, string?> values, string key) =>
        values.TryGetValue(key, out var v) ? v : null;
}
