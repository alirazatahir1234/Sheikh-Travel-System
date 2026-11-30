namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>What one vehicle document's alert should say today, or nothing.</summary>
public sealed record ComplianceAlert(string Title, string Severity);

/// <summary>
/// One open alert per document: "expires within 30/15/7 days" while it approaches, "expired" once past.
/// A renewed document (expiry beyond 30 days) has no alert; the job closes the old one.
/// </summary>
public static class MaintenanceAlertRules
{
    public static ComplianceAlert? ForDocument(string documentType, DateTime expiryUtc, DateTime todayUtc)
    {
        var days = (expiryUtc.Date - todayUtc.Date).Days;
        if (days < 0) return new ComplianceAlert($"{documentType} expired", "Critical");
        if (days <= 7) return new ComplianceAlert($"{documentType} expires within 7 days", "Critical");
        if (days <= 15) return new ComplianceAlert($"{documentType} expires within 15 days", "Warning");
        if (days <= 30) return new ComplianceAlert($"{documentType} expires within 30 days", "Warning");
        return null;
    }
}
