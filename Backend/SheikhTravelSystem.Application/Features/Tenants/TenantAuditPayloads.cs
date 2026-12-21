using System.Text.Json;

namespace SheikhTravelSystem.Application.Features.Tenants;

/// <summary>
/// Builds audit row payloads for company management. Never includes passwords, billing details,
/// staff notes or trade numbers. This file must not reference the internal-notes field.
/// </summary>
public static class TenantAuditPayloads
{
    /// <summary>Provision row: what was created, never passwords or sensitive billing fields.</summary>
    public static (string OldValues, string NewValues) Provision(
        string name,
        string slug,
        string? code,
        string? planName,
        IReadOnlyList<string>? moduleCodes,
        string? country,
        string? currencyCode,
        string? timeZone,
        string adminEmail,
        string adminAccess)
    {
        var payload = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["slug"] = slug,
            ["code"] = code,
            ["plan"] = planName,
            ["modules"] = moduleCodes,
            ["country"] = country,
            ["currency"] = currencyCode,
            ["timeZone"] = timeZone,
            ["adminEmail"] = adminEmail,
            ["adminAccess"] = adminAccess
        };
        return ("{}", JsonSerializer.Serialize(payload));
    }

    /// <summary>Update (rename / plan label) row with only the changed fields.</summary>
    public static (string OldValues, string NewValues)? Update(
        string? oldName, string? newName,
        string? oldPlan, string? newPlan,
        bool subscriptionCreated)
    {
        var oldDict = new Dictionary<string, object?>();
        var newDict = new Dictionary<string, object?>();

        if (!string.Equals(oldName, newName, StringComparison.Ordinal))
        {
            oldDict["name"] = oldName;
            newDict["name"] = newName;
        }
        if (!string.Equals(oldPlan, newPlan, StringComparison.Ordinal))
        {
            oldDict["plan"] = oldPlan;
            newDict["plan"] = newPlan;
        }
        if (subscriptionCreated)
        {
            newDict["subscriptionCreated"] = true;
        }

        if (newDict.Count == 0) return null;

        return (JsonSerializer.Serialize(oldDict), JsonSerializer.Serialize(newDict));
    }

    /// <summary>Branding (contact &amp; locale) row with only the changed fields.</summary>
    public static (string OldValues, string NewValues)? Branding(
        string? oldWebsite, string? newWebsite,
        string? oldSupportEmail, string? newSupportEmail,
        string? oldCountry, string? newCountry,
        string? oldCurrency, string? newCurrency,
        string? oldTimeZone, string? newTimeZone)
    {
        var oldDict = new Dictionary<string, object?>();
        var newDict = new Dictionary<string, object?>();

        void Diff(string key, string? oldVal, string? newVal)
        {
            if (!string.Equals(oldVal, newVal, StringComparison.Ordinal))
            {
                oldDict[key] = oldVal;
                newDict[key] = newVal;
            }
        }

        Diff("website", oldWebsite, newWebsite);
        Diff("supportEmail", oldSupportEmail, newSupportEmail);
        Diff("country", oldCountry, newCountry);
        Diff("currency", oldCurrency, newCurrency);
        Diff("timeZone", oldTimeZone, newTimeZone);

        if (newDict.Count == 0) return null;

        return (JsonSerializer.Serialize(oldDict), JsonSerializer.Serialize(newDict));
    }
}
