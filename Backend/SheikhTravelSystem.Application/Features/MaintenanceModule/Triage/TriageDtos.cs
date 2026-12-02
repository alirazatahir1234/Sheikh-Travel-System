namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Triage;

public sealed record ReportIssueDto(string Text, int? VehicleId = null, bool VehicleStopped = false, bool PassengersOnBoard = false, bool RoadsideHelp = false);

public sealed record ReportIssueResultDto(
    int RequestId,
    string RequestNumber,
    string Plate,
    string Severity,
    string AdviceTitle,
    string AdviceEnglish,
    string AdviceUrdu,
    IReadOnlyList<string> Facts,
    bool ManagerNotified);

/// <summary>The driver's vehicle for a report: chosen by id (must be one of theirs) or their current one.</summary>
public sealed record DriverVehicleLive(int VehicleId, string Plate, VehicleLiveFacts Live);
