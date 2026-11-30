namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>Looks up DNS TXT records (used to prove a company owns a custom domain).</summary>
public interface IDnsTxtResolver
{
    /// <summary>TXT strings published at <paramref name="name"/>; empty when none. Throws on transport failure.</summary>
    Task<IReadOnlyList<string>> GetTxtRecordsAsync(string name, CancellationToken cancellationToken = default);
}
