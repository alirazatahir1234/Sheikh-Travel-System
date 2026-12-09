using FluentAssertions;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianWave4Tests
{
    [Fact]
    public void PublicSharedIncidentDto_OmitsImeiTenantAndInternalNames()
    {
        var props = typeof(PublicSharedIncidentDto).GetProperties().Select(p => p.Name).ToHashSet();

        props.Should().Contain("IncidentNumber");
        props.Should().Contain("VehicleName");
        props.Should().Contain("PlateNumber");
        props.Should().Contain("Status");
        props.Should().Contain("LastKnownLatitude");
        props.Should().Contain("LastKnownLongitude");

        props.Should().NotContain("DeviceImei");
        props.Should().NotContain("TenantId");
        props.Should().NotContain("ReportedByName");
        props.Should().NotContain("AssignedOperatorName");
        props.Should().NotContain("RecoveryNotes");
    }

    [Fact]
    public void IncidentReportFormatter_ToCsv_IncludesSummaryTimelineAndLocationsWithEscaping()
    {
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        var incident = new TheftIncidentDto(
            Id: 12,
            TenantId: 5,
            IncidentNumber: "SG-INC-20261208-100001",
            VehicleId: 44,
            VehicleName: "Toyota Hiace",
            PlateNumber: "LEA-909",
            ReportedByName: "Owner",
            DeviceImei: "865000000000001",
            LastKnownLatitude: 31.5204,
            LastKnownLongitude: 74.3587,
            LastKnownAddress: "Gulberg \"Main\" Blvd, Lahore",
            ReportedAt: now,
            Status: "Investigating",
            AssignedOperatorName: "SOC Lead",
            LiveShareToken: "abc123",
            LiveShareExpiresAt: now.AddHours(24),
            PoliceReportReference: "FIR-2026-88",
            RecoveryNotes: null,
            ClosedAt: null,
            CompanyName: "Sheikh Travels");

        var report = new TheftIncidentReportDto(
            incident,
            Timeline:
            [
                new SecurityAuditLogDto(1, 5, 44, 12, null, "VehicleReportedStolen", "owner@fleet.pk", "Opened incident", now)
            ],
            Locations:
            [
                new IncidentLocationDto(10, 12, 31.5204, 74.3587, 42.5m, 180m, true, now.AddMinutes(1))
            ],
            GeneratedAtUtc: now.AddMinutes(2));

        var csv = GuardianIncidentReportFormatter.ToCsv(report);

        csv.Should().Contain("Section,TimestampUtc,FieldOrAction,ValueOrActor,Details");
        csv.Should().Contain("SG-INC-20261208-100001");
        csv.Should().Contain("Gulberg \"\"Main\"\" Blvd, Lahore");
        csv.Should().Contain("VehicleReportedStolen");
        csv.Should().Contain("31.520400,74.358700");
        csv.Should().Contain("42.5 km/h");
    }

    [Fact]
    public void GuardianOverviewDto_CarriesServerSideOpenTheftIncidents()
    {
        var overview = new GuardianOverviewDto(
            TotalProtectedVehicles: 4,
            ArmedVehicles: 2,
            OnlineDevices: 3,
            OfflineDevices: 1,
            ActiveSecurityAlerts: 1,
            CriticalAlerts: 1,
            TamperEvents24h: 2,
            Vehicles: [],
            OpenTheftIncidents: 3);

        overview.OpenTheftIncidents.Should().Be(3);
    }
}
