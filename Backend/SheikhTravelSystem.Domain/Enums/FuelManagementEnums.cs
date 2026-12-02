namespace SheikhTravelSystem.Domain.Enums;

/// <summary>How the fuel sensor connects to the GPS tracker.</summary>
public enum FuelSensorType
{
    /// <summary>Capacitive/resistive sensor via ADC analog input (0–5V / 0–30V).</summary>
    Analog = 1,

    /// <summary>Digital sensor via RS232/TTL serial interface.</summary>
    DigitalRS232 = 2,

    /// <summary>Vehicle ECU fuel level via CAN bus / OBD-II adapter.</summary>
    CanObd = 3,

    /// <summary>No physical sensor — fuel tracked via manual entries only.</summary>
    ManualOnly = 4
}

/// <summary>Source of a fuel reading record.</summary>
public enum FuelReadingSource
{
    /// <summary>Telemetry from Traccar sync pipeline.</summary>
    Traccar = 1,

    /// <summary>Direct device API ingestion (future).</summary>
    DirectApi = 2,

    /// <summary>Manually entered calibration or test reading.</summary>
    Manual = 3
}

/// <summary>Verification status for fuel transactions and refill events.</summary>
public enum FuelVerificationStatus
{
    Pending = 1,
    Verified = 2,
    Disputed = 3,
    Rejected = 4
}

/// <summary>Severity of a fuel theft/anomaly alert.</summary>
public enum FuelAlertSeverity
{
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4
}

/// <summary>Resolution status of a fuel alert.</summary>
public enum FuelAlertStatus
{
    Open = 1,
    Investigating = 2,
    Resolved = 3,
    FalsePositive = 4
}
