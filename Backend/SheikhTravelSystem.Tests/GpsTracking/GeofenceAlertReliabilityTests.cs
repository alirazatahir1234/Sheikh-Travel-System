using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.Commands;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Geofences;
using SheikhTravelSystem.Infrastructure.Authentication;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// Why "geofence entry/exit alerts never arrive" (Dec 2026), pinned: the ingest order that makes a failed alert
/// retry, assignments that limit who alerts, per-zone notification cooldown, default-on rules, and the tenant
/// that the engine-block path borrows inside the shared tracker-sync scope.
/// </summary>
public class GeofenceAlertReliabilityTests
{
    private static readonly string Backend = FindBackendRoot();

    [Fact]
    public void Alert_is_written_before_the_state_and_notifying_comes_last()
    {
        var body = MethodBody(
            "SheikhTravelSystem.Infrastructure/Persistence/Repositories/GpsTrackingRepository.Ingest.cs",
            "private async Task EvaluateZoneAsync(");

        var visit = body.IndexOf("TrackGeofenceVisitAsync", StringComparison.Ordinal);
        var alert = body.IndexOf("WriteGeofenceCrossingAlertAsync", StringComparison.Ordinal);
        var state = body.IndexOf("MERGE VehicleGeofenceState", StringComparison.Ordinal);
        var notify = body.IndexOf("geofenceNotifier.NotifyAsync", StringComparison.Ordinal);

        visit.Should().BeGreaterThan(0);
        alert.Should().BeGreaterThan(visit);
        state.Should().BeGreaterThan(alert, "a failed alert must leave the old state so the next fix retries");
        notify.Should().BeGreaterThan(state, "a failed notification cannot undo the crossing");
        body.Should().Contain("result.IsStale", "late fixes are ignored");
        body.Should().Contain("EffectiveBufferMeters", "small zones get a smaller band");
    }

    [Fact]
    public void One_zone_failing_does_not_stop_the_others_or_sos()
    {
        var crossings = MethodBody(
            "SheikhTravelSystem.Infrastructure/Persistence/Repositories/GpsTrackingRepository.Ingest.cs",
            "private async Task EvaluateGeofenceCrossingsAsync(");
        crossings.Should().Contain("catch (Exception ex) when (ex is not OperationCanceledException)");

        var ingest = File.ReadAllText(Path.Combine(Backend,
            "SheikhTravelSystem.Infrastructure/Persistence/Repositories/GpsTrackingRepository.cs"));
        var call = ingest.IndexOf("await EvaluateAlertsAsync(connection, ingestDto, recordedAt, ingestPlan.IsGpsValid", StringComparison.Ordinal);
        call.Should().BeGreaterThan(0);
        ingest.LastIndexOf("try", call, StringComparison.Ordinal).Should().BeGreaterThan(call - 80,
            "speed/geofence evaluation is wrapped so SOS and ignition still run");
    }

    [Fact]
    public void Zone_wide_rule_does_not_override_assignments_and_bad_fixes_are_skipped()
    {
        var text = File.ReadAllText(Path.Combine(Backend,
            "SheikhTravelSystem.Infrastructure/Persistence/Repositories/GpsTrackingRepository.Ingest.cs"));
        text.Should().Contain("g.Id IN @ZoneWideRuleZoneIds AND NOT EXISTS");
        text.Should().NotContain("OR g.Id IN @RuleZoneIds");
        text.Should().Contain("if (gpsValid)");
        text.Should().Contain("FROM AssignmentHistory ah", "driver zones work for tracker positions");
    }

    [Fact]
    public void Geofence_notifications_cool_down_per_zone()
    {
        var engine = File.ReadAllText(Path.Combine(Backend,
            "SheikhTravelSystem.Infrastructure/Services/Ai/NotificationDecisionEngine.cs"));
        engine.Should().Contain(":{request.CooldownScope}");
        engine.Should().Contain("string.IsNullOrWhiteSpace(request.CooldownScope) && await AlreadyDispatchedAsync(");

        var notifier = File.ReadAllText(Path.Combine(Backend,
            "SheikhTravelSystem.Infrastructure/Services/Gps/GeofenceAlertNotifier.cs"));
        notifier.Should().Contain("CooldownScope: $\"g{notice.GeofenceId}\"");
    }

    [Fact]
    public void Gate_drop_is_logged_not_silent()
    {
        var writer = File.ReadAllText(Path.Combine(Backend,
            "SheikhTravelSystem.Infrastructure/Services/Gps/GpsAlertWriter.cs"));
        writer.Should().Contain("WarnGateDrop(tenantId.Value, eventType);");
    }

    [Theory]
    [InlineData(null, null, true, true)]
    [InlineData(true, null, true, null)]
    [InlineData(false, false, false, false)]
    public async Task Legacy_create_turns_entry_and_exit_on_unless_told_otherwise(
        bool? sentEnter, bool? sentExit, bool? expectedEnter, bool? expectedExit)
    {
        var repo = new Mock<IGpsTrackingRepository>();
        repo.Setup(r => r.CreateGeofenceAsync(It.IsAny<CreateGeofenceCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<int>.SuccessResponse(42));

        var dto = new CreateGeofenceDto("Depot", AlertOnEnter: sentEnter, AlertOnExit: sentExit);
        await new CreateGeofenceCommandHandler(repo.Object).Handle(new CreateGeofenceCommand(dto), CancellationToken.None);

        repo.Verify(r => r.ApplyGeofenceMonitoringAsync(42, expectedEnter, expectedExit, null, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void Workspace_save_defaults_entry_and_exit_on()
    {
        var dto = new SaveGeofenceDto();
        dto.AlertOnEnter.Should().BeTrue();
        dto.AlertOnExit.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(74.615, 32.3776, true)]   // swapped but still in range: cannot be told apart, allowed
    [InlineData(95, 32, false)]
    [InlineData(32.3776, 74.615, true)]
    public void Circle_centre_must_be_a_real_point(double lat, double lng, bool valid)
    {
        var dto = new SaveGeofenceDto { Name = "Zone", AreaType = "circle", CenterLat = lat, CenterLng = lng, RadiusMeters = 300 };
        new SaveGeofenceDtoValidator().Validate(dto).Errors
            .Any(e => e.ErrorMessage.StartsWith("Pick the circle's centre", StringComparison.Ordinal))
            .Should().Be(!valid);
    }

    [Fact]
    public void Borrowed_tenant_is_put_back()
    {
        ITenantContext context = new TenantContext();
        context.SetTenant(7, "seven");
        var (id, slug) = (context.TenantId, context.TenantSlug);

        context.SetTenant(9);
        context.RestoreTenant(id, slug);
        context.TenantId.Should().Be(7);
        context.TenantSlug.Should().Be("seven");

        ITenantContext empty = new TenantContext();
        empty.SetTenant(9);
        empty.RestoreTenant(null, null);
        empty.TenantId.Should().BeNull("a background scope that had no company must not keep the borrowed one");
    }

    [Fact]
    public void Automated_commands_restore_the_tenant()
    {
        var text = File.ReadAllText(Path.Combine(Backend,
            "SheikhTravelSystem.Infrastructure/Services/Gps/GpsAutomatedCommandService.cs"));
        text.Split("tenantContext.RestoreTenant(previousTenant, previousSlug);").Length.Should().Be(3);
    }

    private static string MethodBody(string relativePath, string signatureFragment)
    {
        var text = File.ReadAllText(Path.Combine(Backend, relativePath));
        var start = text.IndexOf(signatureFragment, StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, $"{signatureFragment} must exist in {relativePath}");
        var open = text.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0)
                return text[open..(i + 1)];
        }

        throw new InvalidOperationException("Unbalanced braces.");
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

        throw new InvalidOperationException("Could not locate Backend/ root.");
    }
}
