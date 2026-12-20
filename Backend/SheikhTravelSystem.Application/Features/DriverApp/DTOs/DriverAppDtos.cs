namespace SheikhTravelSystem.Application.Features.DriverApp.DTOs;

public record DriverLoginRequest(string Phone, string Password, string? CompanyCode = null);

public record DriverForgotPasswordRequest(string Phone, string? CompanyCode = null);

public record DriverResetPasswordRequest(string Token, string NewPassword);

public record DriverAuthResultDto(
    string AccessToken,
    string RefreshToken,
    int DriverId,
    string FullName,
    string Phone,
    string? PasswordChangeTicket = null);

public record DriverTripDto(
    int Id,
    string BookingNumber,
    string CustomerName,
    string RouteName,
    DateTime PickupTime,
    DateTime? DropoffTime,
    int Status,
    string StatusName,
    int? VehicleId,
    string? VehicleName,
    decimal TotalAmount,
    string? PickupAddress = null,
    double? PickupLatitude = null,
    double? PickupLongitude = null,
    string? DropoffAddress = null,
    double? DropLatitude = null,
    double? DropLongitude = null,
    string? GoogleMapsUrl = null,
    string? GoogleDirectionsUrl = null,
    /// <summary>Operational Trips.Id when source is Trip; otherwise null.</summary>
    int? TripId = null,
    int? BookingId = null,
    /// <summary>"Trip" or "Booking".</summary>
    string Source = "Booking",
    /// <summary>ERP TripStatus int (mapped for booking rows).</summary>
    int LifecycleStatus = 0,
    string LifecycleStatusName = "",
    IReadOnlyList<string>? NextActions = null,
    decimal PaidAmount = 0,
    decimal BalanceDue = 0,
    bool PaymentRequired = false,
    string PaymentStatus = "Pending");

public record DriverEarningsDto(
    decimal TripAllowances,
    decimal CompletedTripCount,
    DateTime FromDate,
    DateTime ToDate,
    decimal Today = 0,
    decimal ThisWeek = 0,
    decimal ThisMonth = 0,
    decimal Pending = 0,
    decimal Paid = 0,
    decimal FuelCost = 0,
    decimal DistanceKm = 0,
    decimal HoursWorked = 0,
    IReadOnlyList<DriverEarningsDayDto>? Daily = null);

public record DriverEarningsDayDto(DateTime Date, decimal Amount, int TripCount);

/// <summary>
/// One phone GPS fix. <see cref="RecordedAtUtc"/> is the device fix time so
/// points queued offline keep their real timeline (older apps omit it and the
/// server falls back to receive time).
/// </summary>
public record DriverLocationDto(
    int VehicleId,
    double Latitude,
    double Longitude,
    decimal Speed,
    int? BookingId,
    DateTime? RecordedAtUtc = null,
    double? Heading = null,
    double? Accuracy = null);

public record DriverLocationBatchDto(List<DriverLocationDto> Positions);

/// <summary>One position the server refused, by its index in the uploaded batch.</summary>
public record DriverLocationRejectionDto(int Index, string? Code, string Message);

/// <summary>
/// Batch upload result. Refused positions are permanent refusals (no trip at
/// that time, out-of-range fix time, wrong vehicle): the app drops them. A
/// server error fails the whole request instead, so the app keeps the batch.
/// </summary>
public record DriverLocationBatchResultDto(int Accepted, List<DriverLocationRejectionDto> Rejected);

public record DriverDashboardDto(
    int AssignedTripsToday,
    int CompletedToday,
    bool ClockedIn,
    string? CurrentVehicle,
    string? CurrentVehiclePlate,
    decimal EarningsThisWeek,
    int UnreadNotifications,
    string DriverStatus);

public record DriverStatusDto(int Status, string StatusName);

public record DriverProfileDto(
    int Id,
    string FullName,
    string Phone,
    string? Email,
    string? PhotoUrl,
    string DriverCode,
    string LicenseNumber,
    DateTime? LicenseExpiryDate,
    int Status,
    string StatusName,
    bool IsActive,
    string? CurrentVehicleName,
    string? CurrentVehiclePlate,
    string? BranchName,
    decimal? Rating,
    int? YearsExperience,
    string? VerificationStatus);

public record DriverAttendanceRecordDto(
    int Id,
    string AttendanceType,
    DateTime RecordedAt,
    double? Latitude,
    double? Longitude,
    string? Notes);

public record DriverCheckInRequest(double? Latitude, double? Longitude, DateTime? OccurredAtUtc = null);
public record DriverCheckOutRequest(double? Latitude, double? Longitude, DateTime? OccurredAtUtc = null);
public record DriverAttendanceCorrectionRequest(
    DateTime AttendanceDate,
    string Notes,
    string? RequestedStatus = null);

public record DriverSosRequest(double? Latitude, double? Longitude, string? Message);

public record DriverSosResultDto(
    int Id,
    DateTime CreatedAt,
    string Status,
    string? ConfirmationMessage,
    string? DispatchMode,
    string? AssignedTeamName,
    int? EtaMinutes,
    decimal? SpeedKmh,
    string? LastRouteSummary);

public record DriverVoiceCommandRequest(
    string Transcript,
    string LanguageCode,
    string? Intent,
    string? ClientOpId,
    double? Latitude,
    double? Longitude);

public record DriverVoiceCommandResultDto(
    int VoiceCommandId,
    string ResolvedIntent,
    int? SosAlertId,
    DateTime CreatedAt);

public record DriverSyncBatchRequest(IReadOnlyList<DriverSyncOperationRequest> Operations);

public record DriverSyncOperationRequest(
    string ClientOpId,
    string OpType,
    System.Text.Json.JsonElement Payload);

public record DriverSyncBatchResultDto(IReadOnlyList<DriverSyncOperationResultDto> Results);

public record DriverSyncOperationResultDto(
    string ClientOpId,
    string OpType,
    bool Processed,
    bool Success,
    string? Message,
    System.Text.Json.JsonElement? Data);

public record DriverTimelineEventDto(
    int Id,
    string EventType,
    string Title,
    DateTime EventTime,
    string? Description,
    string? Status,
    int? ReferenceId);

public record DriverFuelReceiptDto(
    int Id,
    int VehicleId,
    string? VehicleName,
    string? VehiclePlate,
    decimal Liters,
    decimal PricePerLiter,
    decimal TotalCost,
    decimal? OdometerReading,
    string FuelTypeName,
    DateTime FuelDate,
    string? Station,
    string? ReceiptUrl);

public record FuelReceiptOcrSuggestionDto(
    decimal? Liters,
    decimal? PricePerLiter,
    decimal? TotalCost,
    string? Station,
    string? FuelType,
    int Confidence,
    string? RawText);

public record RegisterDriverDeviceRequest(
    string DeviceId,
    string Platform,
    string? Model = null,
    string? OsVersion = null,
    string? AppVersion = null,
    string? PackageName = null,
    string? InstallerStore = null,
    string? FingerprintHash = null,
    bool IsEmulator = false,
    bool IsRooted = false,
    bool IsJailbroken = false,
    bool IsTampered = false,
    bool PinningConfigured = false);

public record DriverDeviceDto(
    int Id,
    string DeviceId,
    string Platform,
    string? Model,
    bool IsEmulator,
    bool IsCompromised,
    bool IsTampered,
    DateTime LastSeenAt);
