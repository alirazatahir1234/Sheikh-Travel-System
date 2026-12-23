namespace SheikhTravelSystem.Domain.Enums;

public enum UserRole
{
    Admin = 1,
    Dispatcher = 2,
    Driver = 3,
    Accountant = 4
}

public enum VehicleStatus
{
    Available = 1,
    OnTrip = 2,
    Maintenance = 3,
    Retired = 4,
    Draft = 5
}

public enum BookingStatus
{
    Pending = 1,
    Confirmed = 2,
    Started = 3,
    Completed = 4,
    Cancelled = 5
}

/// <summary>Operational trip lifecycle (dispatch hub).</summary>
public enum TripStatus
{
    Draft = 1,
    Scheduled = 2,
    DriverAssigned = 3,
    VehicleAssigned = 4,
    Started = 5,
    AtPickup = 6,
    Enroute = 7,
    Delayed = 8,
    Completed = 9,
    Cancelled = 10,
    Failed = 11
}

public enum TripType
{
    Rental = 1,
    Transfer = 2,
    Tour = 3,
    Shuttle = 4,
    EmployeeTransport = 5,
    SchoolTransport = 6
}

public enum TripPriority
{
    Low = 1,
    Normal = 2,
    High = 3,
    Urgent = 4
}

public enum PaymentStatus
{
    Pending = 1,
    PartiallyPaid = 2,
    Paid = 3,
    Refunded = 4
}

public enum DriverStatus
{
    Available = 1,
    OnTrip = 2,
    OffDuty = 3,
    Suspended = 4,
    OnLeave = 5
}

public enum NotificationType
{
    BookingCreated = 1,
    TripDelayed = 2,
    VehicleOffline = 3,
    PaymentReceived = 4,
    EngineCommandSent = 5,
    Sos = 6,
    TripDriverAssigned = 7,
    TripStarted = 8,
    TripCompleted = 9,
    TripCancelled = 10,
    TripUpdated = 11,
    TripDriverArriving = 12,
    TripCreated = 13,
    DriverFatigue = 14,
    TravelReminder = 15,
    CargoNotification = 16,
    DrivingAnomaly = 17,
    MaintenanceScheduled = 18,
    MaintenanceDue = 19,
    VehicleDocumentExpiring = 20,
    DriverLicenceExpiring = 21,
    AccidentRisk = 22,
    PowerCut = 23,
    LowBattery = 24
}

public enum MaintenanceStatus
{
    Scheduled = 1,
    InProgress = 2,
    Completed = 3
}

public enum FuelType
{
    Petrol = 1,
    Diesel = 2,
    CNG = 3,
    Electric = 4
}

/// <summary>
/// Strategy used when computing a driver allowance from business rules.
/// New strategies are additive — controllers, validators, and the evaluator
/// must switch on every defined value.
/// </summary>
public enum AllowanceCalculationType
{
    /// <summary>Flat amount regardless of distance/time/profit.</summary>
    FixedAmount = 1,

    /// <summary>`Rate × Distance (km)`.</summary>
    PerKm = 2,

    /// <summary>`Rate × Trip Days` (defaults to 1 if no explicit trip length).</summary>
    PerDay = 3,

    /// <summary>`(Percent/100) × Profit`, where profit is supplied by the caller.</summary>
    ProfitPercent = 4
}

public enum BranchStatus
{
    Active = 1,
    Inactive = 2,
    Maintenance = 3,
    Closed = 4
}

public enum InvoiceStatus
{
    Draft = 1,
    /// <summary>Open invoice awaiting payment (stored as Pending; legacy Issued migrated).</summary>
    Pending = 2,
    Paid = 3,
    Void = 4,
    Overdue = 5
}

public enum SettlementStatus
{
    Draft = 1,
    Approved = 2,
    Paid = 3
}

