using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GpsTracking.Geofences;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>The company's own geofence templates.</summary>
public sealed partial class GeofenceWorkspaceRepository
{
    public const int MaxTemplatesPerCompany = 50;

    private static readonly JsonSerializerOptions TemplateJson = new(JsonSerializerDefaults.Web);

    private sealed record TemplateRow(int Id, string Name, string SettingsJson);

    public async Task<IReadOnlyList<GeofenceTemplateDto>> GetTemplatesAsync(CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<TemplateRow>(new CommandDefinition(
            """
            SELECT Id, Name, SettingsJson FROM GeofenceTemplates
            WHERE TenantId = @TenantId AND IsDeleted = 0
            ORDER BY Name
            """,
            new { TenantId },
            cancellationToken: cancellationToken));

        var templates = new List<GeofenceTemplateDto>();
        foreach (var row in rows)
        {
            try
            {
                if (JsonSerializer.Deserialize<GeofenceTemplateSettingsDto>(row.SettingsJson, TemplateJson) is { } settings)
                    templates.Add(new GeofenceTemplateDto(row.Id, row.Name, settings));
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "Geofence template {TemplateId} has unreadable settings and is left out", row.Id);
            }
        }

        return templates;
    }

    public async Task<ApiResponse<int>> CreateTemplateAsync(SaveGeofenceTemplateDto template, CancellationToken cancellationToken = default)
    {
        var tenantId = TenantId;
        var name = template.Name.Trim();
        using var connection = dbFactory.CreateConnection();
        var (total, sameName) = await connection.QuerySingleAsync<(int, int)>(new CommandDefinition(
            """
            SELECT COUNT(1), ISNULL(SUM(CASE WHEN LOWER(Name) = LOWER(@Name) THEN 1 ELSE 0 END), 0)
            FROM GeofenceTemplates WHERE TenantId = @TenantId AND IsDeleted = 0
            """,
            new { TenantId = tenantId, Name = name },
            cancellationToken: cancellationToken));
        if (sameName > 0)
            return ApiResponse<int>.FailResponse("A template with this name already exists.");
        if (total >= MaxTemplatesPerCompany)
            return ApiResponse<int>.FailResponse($"You can keep up to {MaxTemplatesPerCompany} templates. Delete one first.");

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            INSERT INTO GeofenceTemplates (TenantId, Name, SettingsJson, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @Name, @SettingsJson, @By)
            """,
            new
            {
                TenantId = tenantId,
                Name = name,
                SettingsJson = JsonSerializer.Serialize(template.Settings, TemplateJson),
                By = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));
        return ApiResponse<int>.SuccessResponse(id, "Template saved.");
    }

    public async Task<ApiResponse<bool>> DeleteTemplateAsync(int id, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GeofenceTemplates SET IsDeleted = 1, UpdatedAt = GETUTCDATE(), UpdatedBy = @By
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """,
            new { Id = id, TenantId, By = currentUser.UserId?.ToString() },
            cancellationToken: cancellationToken));
        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Template deleted.")
            : ApiResponse<bool>.FailResponse("Template not found.");
    }
}
