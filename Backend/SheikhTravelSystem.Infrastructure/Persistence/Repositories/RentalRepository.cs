using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Rentals;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed class RentalRepository(IDbConnectionFactory dbFactory) : IRentalRepository
{
    private const string RateSelect = """
        SELECT r.Id, r.VehicleId, v.Name AS VehicleName, v.RegistrationNumber,
               r.RateType, r.Amount, r.DepositAmount, r.Currency, r.IsActive, r.Notes
        FROM RentalRates r
        LEFT JOIN Vehicles v ON v.Id = r.VehicleId AND v.TenantId = r.TenantId AND v.IsDeleted = 0
        """;

    private const string BookingListSelect = """
        SELECT b.Id, b.RentalNumber, b.CustomerId, c.FullName AS CustomerName,
               b.VehicleId, v.Name AS VehicleName, v.RegistrationNumber,
               b.RateType, b.StartAt, b.EndAt, b.TotalAmount, b.DepositAmount,
               b.Status, b.DepositStatus, b.PaymentStatus
        FROM RentalBookings b
        LEFT JOIN Customers c ON c.Id = b.CustomerId AND c.TenantId = b.TenantId AND c.IsDeleted = 0
        LEFT JOIN Vehicles v ON v.Id = b.VehicleId AND v.TenantId = b.TenantId AND v.IsDeleted = 0
        """;

    private const string BookingDetailSelect = """
        SELECT b.Id, b.RentalNumber, b.CustomerId, c.FullName AS CustomerName, c.Phone AS CustomerPhone,
               b.VehicleId, v.Name AS VehicleName, v.RegistrationNumber, b.VehicleCategory,
               b.RateId, b.RateType, b.RateAmount, b.StartAt, b.EndAt,
               b.PickupLocation, b.ReturnLocation, b.DiscountAmount,
               b.TotalAmount, b.DepositAmount, b.DepositHeld, b.DepositRefunded,
               b.DamageCharges, b.DamageNotes, b.Status, b.DepositStatus, b.PaymentStatus,
               b.PaidAmount, b.PaymentMethod, b.PaymentReference, b.LinkedPaymentId,
               b.PickedUpAt, b.PickupOdometer, b.PickupFuelLevel, b.PickupNotes,
               b.ReturnedAt, b.ReturnOdometer, b.ReturnFuelLevel, b.ReturnNotes,
               b.AgreementText, b.AgreementSignedAt, b.AgreementSignedBy,
               b.Notes, b.CreatedAt
        FROM RentalBookings b
        LEFT JOIN Customers c ON c.Id = b.CustomerId AND c.TenantId = b.TenantId AND c.IsDeleted = 0
        LEFT JOIN Vehicles v ON v.Id = b.VehicleId AND v.TenantId = b.TenantId AND v.IsDeleted = 0
        """;

    /// <summary>
    /// SQL for "booking <paramref name="alias"/> occupies its vehicle at some moment of the period
    /// [<paramref name="start"/>, <paramref name="end"/>)" — the one definition of a conflict, used by the
    /// availability check, the draft check, confirm and reschedule. Needs the <c>@Blocking</c> parameter.
    /// A confirmed or picked-up booking occupies its own period; periods that only touch do not conflict.
    /// A picked-up booking whose end has passed is still out: it occupies the vehicle up to the present
    /// moment, until its return is recorded. Later periods stay bookable (the hirer may simply be late);
    /// the handover of the next rental is what waits for the return (see <see cref="MarkPickedUpAsync"/>).
    /// </summary>
    private static string Occupies(string alias, string start, string end) => $"""
        {alias}.Status IN @Blocking
        AND {alias}.StartAt < {end}
        AND CASE WHEN {alias}.Status = N'PickedUp' AND {alias}.EndAt < SYSUTCDATETIME()
                 THEN SYSUTCDATETIME() ELSE {alias}.EndAt END > {start}
        """;

    public async Task<PagedResult<RentalRateDto>> GetRatesPagedAsync(
        int tenantId, int page, int pageSize, int? vehicleId, string? rateType, bool? isActive,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var offset = (page - 1) * pageSize;
        var clauses = new List<string> { "r.IsDeleted = 0", "r.TenantId = @TenantId" };
        if (vehicleId.HasValue) clauses.Add("r.VehicleId = @VehicleId");
        if (!string.IsNullOrWhiteSpace(rateType)) clauses.Add("r.RateType = @RateType");
        if (isActive.HasValue) clauses.Add("r.IsActive = @IsActive");
        var where = string.Join(" AND ", clauses);

        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COUNT(1) FROM RentalRates r WHERE {where}",
            new { TenantId = tenantId, VehicleId = vehicleId, RateType = rateType, IsActive = isActive },
            cancellationToken: cancellationToken));

        var items = (await connection.QueryAsync<RentalRateDto>(new CommandDefinition($"""
            {RateSelect}
            WHERE {where}
            ORDER BY r.RateType, v.Name, r.Id DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, RateType = rateType, IsActive = isActive, Offset = offset, PageSize = pageSize },
            cancellationToken: cancellationToken))).ToList();

        return new PagedResult<RentalRateDto>
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<RentalRateDto?> GetRateByIdAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<RentalRateDto>(new CommandDefinition($"""
            {RateSelect}
            WHERE r.Id = @Id AND r.TenantId = @TenantId AND r.IsDeleted = 0
            """, new { Id = id, TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<int> CreateRateAsync(int tenantId, CreateRentalRateDto dto, int? createdBy, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO RentalRates (TenantId, VehicleId, RateType, Amount, DepositAmount, Currency, IsActive, Notes, CreatedAt, CreatedBy, IsDeleted)
            VALUES (@TenantId, @VehicleId, @RateType, @Amount, @DepositAmount, @Currency, 1, @Notes, SYSUTCDATETIME(), @CreatedBy, 0);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """,
            new
            {
                TenantId = tenantId,
                dto.VehicleId,
                RateType = dto.RateType.Trim(),
                dto.Amount,
                dto.DepositAmount,
                Currency = string.IsNullOrWhiteSpace(dto.Currency) ? "PKR" : dto.Currency.Trim(),
                dto.Notes,
                CreatedBy = createdBy
            },
            cancellationToken: cancellationToken));
    }

    public async Task<bool> UpdateRateAsync(int id, int tenantId, UpdateRentalRateDto dto, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE RentalRates
            SET VehicleId = @VehicleId, RateType = @RateType, Amount = @Amount, DepositAmount = @DepositAmount,
                Currency = @Currency, IsActive = @IsActive, Notes = @Notes, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """,
            new
            {
                Id = id,
                TenantId = tenantId,
                dto.VehicleId,
                RateType = dto.RateType.Trim(),
                dto.Amount,
                dto.DepositAmount,
                Currency = string.IsNullOrWhiteSpace(dto.Currency) ? "PKR" : dto.Currency.Trim(),
                dto.IsActive,
                dto.Notes
            },
            cancellationToken: cancellationToken));
        return rows > 0;
    }

    public async Task<bool> SoftDeleteRateAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE RentalRates SET IsDeleted = 1, IsActive = 0, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { Id = id, TenantId = tenantId }, cancellationToken: cancellationToken));
        return rows > 0;
    }

    public async Task<RentalRateDto?> FindBestRateAsync(
        int tenantId, int vehicleId, string rateType, CancellationToken cancellationToken = default)
    {
        // Several active rates can match: the fleet default (VehicleId NULL) beside a rate for this vehicle, or a
        // newer rate added beside an older one. Exactly one prices the booking: the vehicle's own rate before the
        // fleet default, then the newest (highest Id). The row limit keeps that a single row — reading every match
        // with a single-row reader threw as soon as two rates matched.
        // Only a priced rate can price a booking: an active rate of 0 (the old form started at 0 and the API
        // accepted it) is passed over, so the fleet default applies, or the booking is refused for want of a rate.
        using var connection = dbFactory.CreateConnection();
        return await connection.QueryFirstOrDefaultAsync<RentalRateDto>(new CommandDefinition($"""
            {RateSelect}
            WHERE r.TenantId = @TenantId AND r.IsDeleted = 0 AND r.IsActive = 1 AND r.Amount > 0
              AND r.RateType = @RateType
              AND (r.VehicleId = @VehicleId OR r.VehicleId IS NULL)
            ORDER BY CASE WHEN r.VehicleId = @VehicleId THEN 0 ELSE 1 END, r.Id DESC
            OFFSET 0 ROWS FETCH NEXT 1 ROWS ONLY
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, RateType = rateType.Trim() },
            cancellationToken: cancellationToken));
    }

    public async Task<PagedResult<RentalBookingListItemDto>> GetBookingsPagedAsync(
        int tenantId, int page, int pageSize, string? status, int? vehicleId, int? customerId,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var offset = (page - 1) * pageSize;
        var clauses = new List<string> { "b.IsDeleted = 0", "b.TenantId = @TenantId" };
        if (!string.IsNullOrWhiteSpace(status)) clauses.Add("b.Status = @Status");
        if (vehicleId.HasValue) clauses.Add("b.VehicleId = @VehicleId");
        if (customerId.HasValue) clauses.Add("b.CustomerId = @CustomerId");
        var where = string.Join(" AND ", clauses);

        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COUNT(1) FROM RentalBookings b WHERE {where}",
            new { TenantId = tenantId, Status = status, VehicleId = vehicleId, CustomerId = customerId },
            cancellationToken: cancellationToken));

        var items = (await connection.QueryAsync<RentalBookingListItemDto>(new CommandDefinition($"""
            {BookingListSelect}
            WHERE {where}
            ORDER BY b.StartAt DESC, b.Id DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            new { TenantId = tenantId, Status = status, VehicleId = vehicleId, CustomerId = customerId, Offset = offset, PageSize = pageSize },
            cancellationToken: cancellationToken))).ToList();

        return new PagedResult<RentalBookingListItemDto>
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<RentalBookingDetailDto?> GetBookingByIdAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<RentalBookingDetailDto>(new CommandDefinition($"""
            {BookingDetailSelect}
            WHERE b.Id = @Id AND b.TenantId = @TenantId AND b.IsDeleted = 0
            """, new { Id = id, TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<bool> CustomerExistsAsync(int customerId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM Customers WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            ) THEN 1 ELSE 0 END
            """, new { Id = customerId, TenantId = tenantId }, cancellationToken: cancellationToken)) == 1;
    }

    public async Task<bool> VehicleExistsAsync(int vehicleId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            ) THEN 1 ELSE 0 END
            """, new { Id = vehicleId, TenantId = tenantId }, cancellationToken: cancellationToken)) == 1;
    }

    public async Task<bool> HasOverlappingBookingAsync(
        int tenantId, int vehicleId, DateTime startAt, DateTime endAt, int? excludeBookingId,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition($"""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM RentalBookings o
                WHERE o.TenantId = @TenantId AND o.VehicleId = @VehicleId AND o.IsDeleted = 0
                  AND (@ExcludeId IS NULL OR o.Id <> @ExcludeId)
                  AND {Occupies("o", "@StartAt", "@EndAt")}
            ) THEN 1 ELSE 0 END
            """,
            new
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                StartAt = startAt,
                EndAt = endAt,
                ExcludeId = excludeBookingId,
                Blocking = RentalBookingStatuses.Blocking
            },
            cancellationToken: cancellationToken)) == 1;
    }

    private sealed class VehicleSnap
    {
        public string? Name { get; set; }
        public string? RegistrationNumber { get; set; }
        public string? Model { get; set; }
    }

    public async Task<(string? Name, string? RegistrationNumber, string? Model)?> GetVehicleSnapshotAsync(
        int vehicleId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<VehicleSnap>(
            new CommandDefinition("""
                SELECT Name, RegistrationNumber, Model FROM Vehicles
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                """, new { Id = vehicleId, TenantId = tenantId }, cancellationToken: cancellationToken));
        return row is null ? null : (row.Name, row.RegistrationNumber, row.Model);
    }

    public async Task<string?> GetCustomerNameAsync(int customerId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT FullName FROM Customers WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { Id = customerId, TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<int> CreateBookingAsync(
        int tenantId, CreateRentalBookingDto dto, decimal totalAmount,
        decimal depositAmount, decimal rateAmount, string? vehicleCategory,
        Func<string, string?> agreementTextFor,
        int? createdBy, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open) connection.Open();
        using var transaction = connection.BeginTransaction();

        // One booking at a time per company gets a number: the lock is held until the insert commits, so the
        // next request reads a number that already includes this row. Other companies never wait.
        var locked = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DECLARE @rc INT;
            EXEC @rc = sp_getapplock @Resource = @Resource, @LockMode = N'Exclusive',
                                     @LockOwner = N'Transaction', @LockTimeout = 5000;
            SELECT @rc;
            """,
            new { Resource = $"rental-number:{tenantId}" },
            transaction, cancellationToken: cancellationToken));
        if (locked < 0) throw new ConflictException("Another rental is being created for this company. Try again.");

        var rentalNumber = await NextRentalNumberAsync(connection, transaction, tenantId, cancellationToken);

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO RentalBookings (
                TenantId, RentalNumber, CustomerId, VehicleId, VehicleCategory, RateId, RateType, RateAmount,
                StartAt, EndAt, PickupLocation, ReturnLocation, DiscountAmount,
                TotalAmount, DepositAmount, DepositHeld, DepositRefunded, DamageCharges,
                Status, DepositStatus, PaymentStatus, PaidAmount, AgreementText, Notes,
                CreatedAt, CreatedBy, IsDeleted)
            VALUES (
                @TenantId, @RentalNumber, @CustomerId, @VehicleId, @VehicleCategory, @RateId, @RateType, @RateAmount,
                @StartAt, @EndAt, @PickupLocation, @ReturnLocation, @DiscountAmount,
                @TotalAmount, @DepositAmount, 0, 0, 0,
                @Status, @DepositStatus, N'Unpaid', 0, @AgreementText, @Notes,
                SYSUTCDATETIME(), @CreatedBy, 0);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """,
            new
            {
                TenantId = tenantId,
                RentalNumber = rentalNumber,
                dto.CustomerId,
                dto.VehicleId,
                VehicleCategory = vehicleCategory,
                dto.RateId,
                RateType = dto.RateType.Trim(),
                RateAmount = rateAmount,
                dto.StartAt,
                dto.EndAt,
                dto.PickupLocation,
                dto.ReturnLocation,
                DiscountAmount = dto.DiscountAmount ?? 0,
                TotalAmount = totalAmount,
                DepositAmount = depositAmount,
                Status = RentalBookingStatuses.Draft,
                DepositStatus = RentalDepositStatuses.Pending,
                AgreementText = agreementTextFor(rentalNumber),
                dto.Notes,
                CreatedBy = createdBy
            },
            transaction, cancellationToken: cancellationToken));

        transaction.Commit();
        return id;
    }

    public async Task<RentalWriteOutcome> UpdateBookingScheduleAsync(
        int id, int tenantId, DateTime startAt, DateTime endAt,
        string? pickupLocation, string? returnLocation, string? notes,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open) connection.Open();
        using var transaction = connection.BeginTransaction();

        if (!await LockVehicleOfBookingAsync(connection, transaction, id, tenantId, cancellationToken))
            return RentalWriteOutcome.WrongStatus;

        // One statement decides and writes: the new period is taken only if no other confirmed or
        // picked-up booking of this vehicle overlaps it (back-to-back periods do not overlap).
        var rows = await connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE b
            SET b.StartAt = @StartAt, b.EndAt = @EndAt,
                b.PickupLocation = COALESCE(@PickupLocation, b.PickupLocation),
                b.ReturnLocation = COALESCE(@ReturnLocation, b.ReturnLocation),
                b.Notes = COALESCE(@Notes, b.Notes), b.UpdatedAt = SYSUTCDATETIME()
            FROM RentalBookings b
            WHERE b.Id = @Id AND b.TenantId = @TenantId AND b.IsDeleted = 0
              AND b.Status IN (N'Draft', N'Confirmed')
              AND NOT EXISTS (
                  SELECT 1 FROM RentalBookings o
                  WHERE o.TenantId = b.TenantId AND o.VehicleId = b.VehicleId AND o.IsDeleted = 0
                    AND o.Id <> b.Id
                    AND {Occupies("o", "@StartAt", "@EndAt")})
            """,
            new
            {
                Id = id,
                TenantId = tenantId,
                StartAt = startAt,
                EndAt = endAt,
                PickupLocation = pickupLocation,
                ReturnLocation = returnLocation,
                Notes = notes,
                Blocking = RentalBookingStatuses.Blocking
            },
            transaction, cancellationToken: cancellationToken));

        var outcome = rows > 0
            ? RentalWriteOutcome.Done
            : await WhyUnchangedAsync(
                connection, transaction, id, tenantId,
                [RentalBookingStatuses.Draft, RentalBookingStatuses.Confirmed], cancellationToken);
        transaction.Commit();
        return outcome;
    }

    public async Task<RentalWriteOutcome> ConfirmBookingAsync(
        int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open) connection.Open();
        using var transaction = connection.BeginTransaction();

        if (!await LockVehicleOfBookingAsync(connection, transaction, id, tenantId, cancellationToken))
            return RentalWriteOutcome.WrongStatus;

        // One statement decides and writes: the draft becomes Confirmed only if it is still a draft and no
        // other confirmed or picked-up booking of this vehicle overlaps its period.
        var rows = await connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE b
            SET b.Status = @Confirmed, b.UpdatedAt = SYSUTCDATETIME()
            FROM RentalBookings b
            WHERE b.Id = @Id AND b.TenantId = @TenantId AND b.IsDeleted = 0
              AND b.Status = @Draft
              AND NOT EXISTS (
                  SELECT 1 FROM RentalBookings o
                  WHERE o.TenantId = b.TenantId AND o.VehicleId = b.VehicleId AND o.IsDeleted = 0
                    AND o.Id <> b.Id
                    AND {Occupies("o", "b.StartAt", "b.EndAt")})
            """,
            new
            {
                Id = id,
                TenantId = tenantId,
                RentalBookingStatuses.Draft,
                RentalBookingStatuses.Confirmed,
                Blocking = RentalBookingStatuses.Blocking
            },
            transaction, cancellationToken: cancellationToken));

        var outcome = rows > 0
            ? RentalWriteOutcome.Done
            : await WhyUnchangedAsync(
                connection, transaction, id, tenantId, [RentalBookingStatuses.Draft], cancellationToken);
        transaction.Commit();
        return outcome;
    }

    public async Task<bool> CancelBookingAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // The status guard is part of the write: a booking picked up a moment ago is not cancelled over.
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE RentalBookings SET Status = @Cancelled, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
              AND Status IN (N'Draft', N'Confirmed')
            """,
            new { Id = id, TenantId = tenantId, RentalBookingStatuses.Cancelled },
            cancellationToken: cancellationToken));
        return rows > 0;
    }

    /// <summary>
    /// Takes the lock that serialises every write able to double-book a vehicle (confirm, reschedule): one
    /// exclusive application lock per company and vehicle, held until the transaction ends. Without it two
    /// requests could both read "vehicle is free" and both write. Other vehicles never wait.
    /// False when the booking does not exist in this company.
    /// </summary>
    private static async Task<bool> LockVehicleOfBookingAsync(
        IDbConnection connection, IDbTransaction transaction, int bookingId, int tenantId,
        CancellationToken cancellationToken)
    {
        // A booking never changes vehicle, so reading it before the lock is safe.
        var vehicleId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT VehicleId FROM RentalBookings WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { Id = bookingId, TenantId = tenantId }, transaction, cancellationToken: cancellationToken));
        if (vehicleId is null) return false;

        var locked = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DECLARE @rc INT;
            EXEC @rc = sp_getapplock @Resource = @Resource, @LockMode = N'Exclusive',
                                     @LockOwner = N'Transaction', @LockTimeout = 5000;
            SELECT @rc;
            """,
            new { Resource = $"rental-vehicle:{tenantId}:{vehicleId}" },
            transaction, cancellationToken: cancellationToken));
        // Answered as 409, not as a fault: the caller can simply try again.
        if (locked < 0) throw new ConflictException("This vehicle's bookings are being updated. Try again.");
        return true;
    }

    /// <summary>Why the guarded write changed nothing: the booking left the allowed statuses, or the vehicle is taken.</summary>
    private static async Task<RentalWriteOutcome> WhyUnchangedAsync(
        IDbConnection connection, IDbTransaction transaction, int bookingId, int tenantId,
        string[] allowedStatuses, CancellationToken cancellationToken)
    {
        var status = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT Status FROM RentalBookings WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { Id = bookingId, TenantId = tenantId }, transaction, cancellationToken: cancellationToken));
        return status is not null && allowedStatuses.Contains(status)
            ? RentalWriteOutcome.VehicleUnavailable
            : RentalWriteOutcome.WrongStatus;
    }

    public async Task<bool> MarkPickedUpAsync(
        int id, int tenantId, DateTime pickedUpAt, int? odometer, string? fuelLevel, string? notes,
        string depositStatus, decimal depositHeld, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open) connection.Open();
        using var transaction = connection.BeginTransaction();

        // Same lock as confirm and reschedule: two handovers of one vehicle cannot both pass the check below.
        if (!await LockVehicleOfBookingAsync(connection, transaction, id, tenantId, cancellationToken))
            return false;

        // A vehicle is handed over once: not while another rental of it is still picked up (not returned).
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE b
            SET b.Status = @Status, b.PickedUpAt = @PickedUpAt, b.PickupOdometer = @Odometer,
                b.PickupFuelLevel = @FuelLevel, b.PickupNotes = @Notes,
                b.DepositStatus = @DepositStatus, b.DepositHeld = @DepositHeld, b.UpdatedAt = SYSUTCDATETIME()
            FROM RentalBookings b
            WHERE b.Id = @Id AND b.TenantId = @TenantId AND b.IsDeleted = 0 AND b.Status = N'Confirmed'
              AND NOT EXISTS (
                  SELECT 1 FROM RentalBookings o
                  WHERE o.TenantId = b.TenantId AND o.VehicleId = b.VehicleId AND o.IsDeleted = 0
                    AND o.Id <> b.Id AND o.Status = @Status)
            """,
            new
            {
                Id = id,
                TenantId = tenantId,
                Status = RentalBookingStatuses.PickedUp,
                PickedUpAt = pickedUpAt,
                Odometer = odometer,
                FuelLevel = fuelLevel,
                Notes = notes,
                DepositStatus = depositStatus,
                DepositHeld = depositHeld
            },
            transaction, cancellationToken: cancellationToken));
        transaction.Commit();
        return rows > 0;
    }

    public async Task<string?> FindUnreturnedRentalNumberAsync(
        int tenantId, int vehicleId, int exceptBookingId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QueryFirstOrDefaultAsync<string?>(new CommandDefinition("""
            SELECT RentalNumber FROM RentalBookings
            WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
              AND Status = @PickedUp AND Id <> @ExceptId
            ORDER BY StartAt
            OFFSET 0 ROWS FETCH NEXT 1 ROWS ONLY
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, RentalBookingStatuses.PickedUp, ExceptId = exceptBookingId },
            cancellationToken: cancellationToken));
    }

    public async Task<bool> MarkReturnedAsync(
        int id, int tenantId, DateTime returnedAt, int? odometer, string? fuelLevel, string? notes,
        decimal damageCharges, string? damageNotes, decimal depositRefunded, string depositStatus,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE RentalBookings
            SET Status = @Status, ReturnedAt = @ReturnedAt, ReturnOdometer = @Odometer,
                ReturnFuelLevel = @FuelLevel, ReturnNotes = @Notes,
                DamageCharges = @DamageCharges, DamageNotes = @DamageNotes,
                DepositRefunded = @DepositRefunded, DepositStatus = @DepositStatus,
                TotalAmount = TotalAmount + @DamageCharges,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND Status = N'PickedUp'
            """,
            new
            {
                Id = id,
                TenantId = tenantId,
                Status = RentalBookingStatuses.Returned,
                ReturnedAt = returnedAt,
                Odometer = odometer,
                FuelLevel = fuelLevel,
                Notes = notes,
                DamageCharges = damageCharges,
                DamageNotes = damageNotes,
                DepositRefunded = depositRefunded,
                DepositStatus = depositStatus
            },
            cancellationToken: cancellationToken));
        return rows > 0;
    }

    public async Task<bool> CloseBookingAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE RentalBookings SET Status = @Status, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND Status = N'Returned'
            """,
            new { Id = id, TenantId = tenantId, Status = RentalBookingStatuses.Closed },
            cancellationToken: cancellationToken));
        return rows > 0;
    }

    public async Task<bool> SignAgreementAsync(
        int id, int tenantId, string signedBy, string agreementText, DateTime signedAt,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE RentalBookings
            SET AgreementText = @AgreementText, AgreementSignedBy = @SignedBy,
                AgreementSignedAt = @SignedAt, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
              AND Status NOT IN (N'Cancelled', N'Closed')
            """,
            new { Id = id, TenantId = tenantId, AgreementText = agreementText, SignedBy = signedBy, SignedAt = signedAt },
            cancellationToken: cancellationToken));
        return rows > 0;
    }

    public async Task<int> RecordPaymentAsync(
        int tenantId, int rentalBookingId, RecordRentalPaymentDto dto, int? createdBy,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO RentalPayments (
                TenantId, RentalBookingId, Amount, PaymentMethod, Status, PaymentDate,
                TransactionReference, Notes, CreatedAt, CreatedBy, IsDeleted)
            VALUES (
                @TenantId, @RentalBookingId, @Amount, @PaymentMethod, N'Paid', SYSUTCDATETIME(),
                @TransactionReference, @Notes, SYSUTCDATETIME(), @CreatedBy, 0);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """,
            new
            {
                TenantId = tenantId,
                RentalBookingId = rentalBookingId,
                dto.Amount,
                PaymentMethod = dto.PaymentMethod.Trim(),
                dto.TransactionReference,
                dto.Notes,
                CreatedBy = createdBy
            },
            cancellationToken: cancellationToken));
    }

    public async Task UpdateBookingPaymentTotalsAsync(
        int rentalBookingId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE b
            SET b.PaidAmount = ISNULL(p.TotalPaid, 0),
                b.PaymentMethod = p.LastMethod,
                b.PaymentReference = p.LastRef,
                b.PaymentStatus = CASE
                    WHEN ISNULL(p.TotalPaid, 0) <= 0 THEN N'Unpaid'
                    WHEN ISNULL(p.TotalPaid, 0) >= (b.TotalAmount + b.DepositAmount) THEN N'Paid'
                    ELSE N'Partial'
                END,
                b.UpdatedAt = SYSUTCDATETIME()
            FROM RentalBookings b
            OUTER APPLY (
                SELECT SUM(Amount) AS TotalPaid,
                       MAX(PaymentMethod) AS LastMethod,
                       MAX(TransactionReference) AS LastRef
                FROM RentalPayments
                WHERE RentalBookingId = b.Id AND TenantId = b.TenantId AND IsDeleted = 0 AND Status = N'Paid'
            ) p
            WHERE b.Id = @Id AND b.TenantId = @TenantId AND b.IsDeleted = 0
            """, new { Id = rentalBookingId, TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<RentalPaymentDto>> GetPaymentsAsync(
        int rentalBookingId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<RentalPaymentDto>(new CommandDefinition("""
            SELECT Id, RentalBookingId, Amount, PaymentMethod, Status, PaymentDate, TransactionReference, Notes
            FROM RentalPayments
            WHERE RentalBookingId = @RentalBookingId AND TenantId = @TenantId AND IsDeleted = 0
            ORDER BY PaymentDate DESC, Id DESC
            """, new { RentalBookingId = rentalBookingId, TenantId = tenantId }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<RentalAvailabilityDto> CheckAvailabilityAsync(
        int tenantId, int vehicleId, DateTime from, DateTime to,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var vehicle = await connection.QuerySingleOrDefaultAsync<(string? Name, string? RegistrationNumber)>(new CommandDefinition("""
            SELECT Name, RegistrationNumber FROM Vehicles
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { Id = vehicleId, TenantId = tenantId }, cancellationToken: cancellationToken));

        var conflicts = (await connection.QueryAsync<RentalAvailabilitySlotDto>(new CommandDefinition($"""
            SELECT b.Id AS RentalBookingId, b.RentalNumber, b.Status, b.StartAt, b.EndAt, c.FullName AS CustomerName
            FROM RentalBookings b
            LEFT JOIN Customers c ON c.Id = b.CustomerId AND c.TenantId = b.TenantId AND c.IsDeleted = 0
            WHERE b.TenantId = @TenantId AND b.VehicleId = @VehicleId AND b.IsDeleted = 0
              AND {Occupies("b", "@From", "@To")}
            ORDER BY b.StartAt
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, From = from, To = to, Blocking = RentalBookingStatuses.Blocking },
            cancellationToken: cancellationToken))).ToList();

        return new RentalAvailabilityDto(
            vehicleId,
            vehicle.Name,
            vehicle.RegistrationNumber,
            from,
            to,
            conflicts.Count == 0,
            conflicts);
    }

    /// <summary>
    /// The company's next rental number. Call it only inside the transaction that holds the company's
    /// "rental-number" lock and inserts the booking: read outside it, two requests got the same number and the
    /// second insert broke the unique key. The number is one above the company's highest booking id, which is
    /// above every number the company already holds (a booking's id is never below its number).
    /// </summary>
    private static async Task<string> NextRentalNumberAsync(
        IDbConnection connection, IDbTransaction transaction, int tenantId, CancellationToken cancellationToken)
    {
        var seq = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT ISNULL(MAX(Id), 0) + 1 FROM RentalBookings WHERE TenantId = @TenantId
            """, new { TenantId = tenantId }, transaction, cancellationToken: cancellationToken));
        return $"RNT-{tenantId}-{seq:D5}";
    }
}
