using System.Text;

namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>
/// Scoped, per-request answer preferences for one AI turn (answer language and the ERP
/// page the user is looking at). Set by the API from the request; read by the context
/// builder so every gateway (assistant query and chat) gets the same prompt block.
/// These are presentation hints only — they never select a tenant or widen data access.
/// </summary>
public interface IAiTurnPreferences
{
    /// <summary>Normalised: <c>en</c>, <c>ur</c> (Urdu script) or <c>roman-ur</c>.</summary>
    string AnswerLanguage { get; }

    /// <summary>Short, sanitised label such as "Vehicles · Live map", or null.</summary>
    string? PageContext { get; }

    /// <summary>Vehicle selected on the user's current page (e.g. GPS History), or null.</summary>
    int? PageVehicleId { get; }

    void Apply(string? language, string? pageContext, int? pageVehicleId = null);
}

/// <summary>Pure rules for <see cref="IAiTurnPreferences"/> — kept static so they are unit-testable.</summary>
public static class AiTurnPreferenceRules
{
    public const int MaxPageContextLength = 80;

    public static string NormalizeLanguage(string? language)
    {
        var l = (language ?? string.Empty).Trim().ToLowerInvariant();
        return l switch
        {
            "ur" or "urdu" or "ur-pk" => "ur",
            "roman-ur" or "roman_ur" or "roman" or "roman-urdu" => "roman-ur",
            _ => "en"
        };
    }

    /// <summary>
    /// Page labels come from the client, so treat them as untrusted text: keep letters, digits,
    /// spaces and a few separators, collapse whitespace and cap the length. Anything that looks
    /// like an instruction cannot survive because punctuation such as ":" "{" "<" is dropped.
    /// </summary>
    public static string? NormalizePageContext(string? pageContext)
    {
        if (string.IsNullOrWhiteSpace(pageContext))
            return null;

        var sb = new StringBuilder(pageContext.Length);
        foreach (var ch in pageContext)
        {
            if (char.IsLetterOrDigit(ch) || ch is ' ' or '-' or '·' or '/' or '&' or ',' or '.')
                sb.Append(ch);
            else if (char.IsWhiteSpace(ch))
                sb.Append(' ');
        }

        var cleaned = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length == 0)
            return null;
        return cleaned.Length > MaxPageContextLength ? cleaned[..MaxPageContextLength].TrimEnd() : cleaned;
    }

    /// <summary>Only a positive id is kept; anything else means "no vehicle selected".</summary>
    public static int? NormalizePageVehicleId(int? pageVehicleId)
        => pageVehicleId is > 0 ? pageVehicleId : null;

    /// <summary>System-prompt block, or empty when there is nothing to add.</summary>
    public static string BuildPromptBlock(string answerLanguage, string? pageContext, int? pageVehicleId = null)
    {
        var lines = new List<string>();
        switch (answerLanguage)
        {
            case "en":
                lines.Add("Reply in the same language AND the same alphabet as the user's latest message. " +
                          "If it is written in English letters (A–Z), answer in English letters only: Roman Urdu such as \"BWY 217 kahan hai\" gets a Roman Urdu answer like \"BWY 217 is waqt Pasrur mein khari hai\", English gets English. " +
                          "Use Urdu script (اردو) only when the user wrote in Urdu script. Keep vehicle plates, codes, numbers and units exactly as they appear in the data.");
                break;
            case "ur":
                lines.Add("Answer in Urdu written in Urdu script (Nastaliq). Keep vehicle plates, codes, numbers and units exactly as they appear in the data.");
                break;
            case "roman-ur":
                lines.Add("Answer in Roman Urdu (Urdu written with English letters). Keep vehicle plates, codes, numbers and units exactly as they appear in the data.");
                break;
        }

        if (!string.IsNullOrWhiteSpace(pageContext))
            lines.Add($"The user is currently on this ERP screen: {pageContext}. Use it only to resolve vague references such as \"these\" or \"this page\"; still fetch data through tools.");

        if (NormalizePageVehicleId(pageVehicleId) is { } vehicleId)
            lines.Add($"This screen has vehicle id {vehicleId} selected. When the question does not name a vehicle (\"gaari kahan hai\", \"this vehicle\", \"where is it\"), use vehicleId {vehicleId}. When the user names a vehicle, use that one instead.");

        return lines.Count == 0 ? string.Empty : "ANSWER PREFERENCES\n" + string.Join("\n", lines);
    }

    /// <summary>
    /// Tells the model today's local date/time so relative ranges ("last 7 days") end today and
    /// answers say local clock times. Tool timestamps are rewritten to the same zone.
    /// </summary>
    public static string BuildClockBlock(DateTime utcNow, TimeZoneInfo timeZone)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), timeZone);
        var offset = timeZone.GetUtcOffset(local);
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        return "CLOCK\n" +
               $"Now: {local:yyyy-MM-dd HH:mm} local time ({timeZone.Id}, UTC{sign}{offset:hh\\:mm}). Today is {local:dddd d MMMM yyyy}.\n" +
               "Timestamps in tool results are already in this local time. Say times the way the user reads a clock (e.g. 4:40 PM) and never label them UTC. " +
               "Relative periods such as \"last 7 days\" end today; never report a date after today.";
    }
}
