using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Customers;
using SheikhTravelSystem.Application.Features.Customers.DTOs;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed class CustomerRepository(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IDataScopeEngine dataScopeEngine) : ICustomerRepository
{
    public async Task<CustomerMutationResult<int>> CreateAsync(
        CreateCustomerDto dto,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        if (!string.IsNullOrWhiteSpace(dto.CNIC))
        {
            var dup = await connection.ExecuteScalarAsync<int?>(
                new CommandDefinition(
                    $"SELECT TOP 1 Id FROM Customers WHERE {CustomerQueryFilters.CnicKeySql} = @CnicKey AND TenantId = @TenantId AND IsDeleted = 0",
                    new { CnicKey = CustomerIdentityNumber.ComparisonKey(dto.CNIC), TenantId = tenantId },
                    cancellationToken: cancellationToken));
            if (dup.HasValue)
                return CustomerMutationResult<int>.Fail("A customer with this CNIC already exists.");
        }

        var id = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                @"INSERT INTO Customers (TenantId, FullName, Phone, Email, Address, CNIC, FatherOrHusbandName, Gender, DateOfBirth, Nationality, IsActive, CreatedAt, IsDeleted)
                  VALUES (@TenantId, @FullName, @Phone, @Email, @Address, @CNIC, @FatherOrHusbandName, @Gender, @DateOfBirth, @Nationality, 1, @CreatedAt, 0);
                  SELECT SCOPE_IDENTITY();",
                new
                {
                    TenantId = tenantId,
                    dto.FullName,
                    dto.Phone,
                    dto.Email,
                    dto.Address,
                    dto.CNIC,
                    dto.FatherOrHusbandName,
                    dto.Gender,
                    dto.DateOfBirth,
                    dto.Nationality,
                    CreatedAt = DateTime.UtcNow
                },
                cancellationToken: cancellationToken));

        return CustomerMutationResult<int>.Ok(id);
    }

    public async Task<CustomerMutationResult<bool>> UpdateAsync(
        int id,
        UpdateCustomerDto dto,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        // One row or none; CNIC may be NULL, so read a list rather than a nullable scalar.
        var storedRows = (await connection.QueryAsync<string?>(
            new CommandDefinition(
                "SELECT CNIC FROM Customers WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken))).ToList();

        if (storedRows.Count == 0)
            throw new NotFoundException("Customer", id);

        var cnicCheck = ResolveCnicForUpdate(storedRows[0], dto.CNIC);
        if (cnicCheck.ValueToStore is not null)
        {
            var conflict = await connection.ExecuteScalarAsync<int?>(
                new CommandDefinition(
                    cnicCheck.ExactMatchOnly
                        ? "SELECT TOP 1 Id FROM Customers WHERE CNIC = @Cnic AND TenantId = @TenantId AND IsDeleted = 0 AND Id <> @Id"
                        : $"SELECT TOP 1 Id FROM Customers WHERE {CustomerQueryFilters.CnicKeySql} = @CnicKey AND TenantId = @TenantId AND IsDeleted = 0 AND Id <> @Id",
                    new
                    {
                        Cnic = cnicCheck.ValueToStore,
                        CnicKey = CustomerIdentityNumber.ComparisonKey(cnicCheck.ValueToStore),
                        TenantId = tenantId,
                        Id = id
                    },
                    cancellationToken: cancellationToken));
            if (conflict.HasValue)
                return CustomerMutationResult<bool>.Fail("Another customer already uses this CNIC.");
        }
        dto = dto with { CNIC = cnicCheck.ValueToStore };

        await connection.ExecuteAsync(
            new CommandDefinition(
                @"UPDATE Customers SET FullName = @FullName, Phone = @Phone, Email = @Email,
                  Address = @Address, CNIC = @CNIC,
                  FatherOrHusbandName = @FatherOrHusbandName, Gender = @Gender, DateOfBirth = @DateOfBirth, Nationality = @Nationality,
                  UpdatedAt = @UpdatedAt WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new
                {
                    dto.FullName,
                    dto.Phone,
                    dto.Email,
                    dto.Address,
                    dto.CNIC,
                    dto.FatherOrHusbandName,
                    dto.Gender,
                    dto.DateOfBirth,
                    dto.Nationality,
                    UpdatedAt = DateTime.UtcNow,
                    Id = id,
                    TenantId = tenantId
                },
                cancellationToken: cancellationToken));

        return CustomerMutationResult<bool>.Ok(true);
    }

    /// <summary>
    /// The identity number to write on update and how to look for another customer holding it.
    /// <para>
    /// When the number is the one already stored (same digits and letters, whatever the dashes),
    /// the stored text is kept and only the old exact-match check runs. Two rows of a company may
    /// already hold one CNIC in two spellings (3520112345671 from the seeder or an old form,
    /// 35201-1234567-1 from OCR); the separator-blind check would block both from ever being
    /// saved again, even when nobody touched the CNIC. A new or changed number gets the
    /// separator-blind check, so a new duplicate is still refused.
    /// </para>
    /// </summary>
    internal static (string? ValueToStore, bool ExactMatchOnly) ResolveCnicForUpdate(string? storedCnic, string? incomingCnic)
    {
        if (string.IsNullOrWhiteSpace(incomingCnic))
            return (null, false);

        if (!string.IsNullOrWhiteSpace(storedCnic)
            && CustomerIdentityNumber.ComparisonKey(storedCnic) == CustomerIdentityNumber.ComparisonKey(incomingCnic))
            return (storedCnic, true);

        return (incomingCnic, false);
    }

    public async Task SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var exists = await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(
                "SELECT CASE WHEN EXISTS(SELECT 1 FROM Customers WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0) THEN 1 ELSE 0 END",
                new { Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (!exists)
            throw new NotFoundException("Customer", id);

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE Customers SET IsDeleted = 1, UpdatedAt = @UpdatedAt WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = id, TenantId = tenantId, UpdatedAt = DateTime.UtcNow },
                cancellationToken: cancellationToken));
    }

    public async Task<PagedResult<CustomerDto>> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        bool? isActive,
        string? recency,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var offset = (page - 1) * pageSize;
        var tenantId = tenantContext.GetRequiredTenantId();
        var (whereClause, parameters) = CustomerQueryFilters.Build(
            search,
            isActive,
            recency,
            tenantId: tenantId);

        parameters.Add("Offset", offset);
        parameters.Add("PageSize", pageSize);

        // Customers have no BranchId/DepartmentId — tenant isolation + soft company-wide/pass-through only.
        if (currentUser.UserId is int userId)
            _ = await dataScopeEngine.ResolveAsync(userId, tenantId, cancellationToken);

        var customers = await connection.QueryAsync<CustomerDto>(
            new CommandDefinition(
                $@"SELECT Id, FullName, Phone, Email, Address, CNIC, IsActive, CreatedAt,
                  FatherOrHusbandName, Gender, DateOfBirth, Nationality
                  FROM Customers
                  {whereClause}
                  ORDER BY CreatedAt DESC
                  OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY",
                parameters,
                cancellationToken: cancellationToken));

        var totalCount = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                $"SELECT COUNT(*) FROM Customers {whereClause}",
                parameters,
                cancellationToken: cancellationToken));

        return new PagedResult<CustomerDto>
        {
            Items = customers.ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<CustomerDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var customer = await connection.QuerySingleOrDefaultAsync<CustomerDto>(
            new CommandDefinition(
                @"SELECT Id, FullName, Phone, Email, Address, CNIC, IsActive, CreatedAt,
                  FatherOrHusbandName, Gender, DateOfBirth, Nationality
                  FROM Customers WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (customer is null)
            throw new NotFoundException("Customer", id);

        return customer;
    }

    public async Task<CustomerListStatsDto> GetListStatsAsync(
        string? search,
        bool? isActive,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var (whereClause, parameters) = CustomerQueryFilters.Build(
            search,
            isActive,
            recency: null,
            applyRecency: false,
            tenantId: tenantId);

        return await connection.QuerySingleAsync<CustomerListStatsDto>(
            new CommandDefinition(
                $@"SELECT
                    COUNT(*) AS Total,
                    SUM(CASE WHEN CreatedAt >= @NewSince THEN 1 ELSE 0 END) AS New,
                    SUM(CASE WHEN CreatedAt < @NewSince THEN 1 ELSE 0 END) AS Returning
                  FROM Customers
                  {whereClause}",
                parameters,
                cancellationToken: cancellationToken));
    }
}

/// <summary>
/// Shared WHERE-clause builder for customer list/stats queries (moved from Application).
/// </summary>
internal static class CustomerQueryFilters
{
    public const int NewCustomerDays = 30;

    /// <summary>
    /// The CNIC column without dashes and spaces. A CNIC is stored as 12345-1234567-1, but older
    /// rows hold it bare, so the duplicate check and the search compare it without separators.
    /// </summary>
    public const string CnicKeySql = "REPLACE(REPLACE(CNIC, N'-', N''), N' ', N'')";

    public static (string WhereClause, DynamicParameters Parameters) Build(
        string? search,
        bool? isActive,
        string? recency,
        bool applyRecency = true,
        int? tenantId = null)
    {
        var where = "WHERE IsDeleted = 0";
        var parameters = new DynamicParameters();
        var newSince = DateTime.UtcNow.Date.AddDays(-NewCustomerDays);
        parameters.Add("NewSince", newSince);

        if (tenantId.HasValue)
        {
            where += " AND TenantId = @TenantId";
            parameters.Add("TenantId", tenantId.Value);
        }

        if (isActive.HasValue)
        {
            where += " AND IsActive = @IsActive";
            parameters.Add("IsActive", isActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var cnicClause = "CNIC LIKE @SearchPattern";

            // A search made only of digits and dashes also matches a CNIC written with other separators.
            var cnicKey = CustomerIdentityNumber.ComparisonKey(search.Trim());
            if (cnicKey.Length > 0 && cnicKey.All(c => c is >= '0' and <= '9'))
            {
                cnicClause += $" OR {CnicKeySql} LIKE @SearchCnicKeyPattern";
                parameters.Add("SearchCnicKeyPattern", $"%{cnicKey}%");
            }

            where += $@" AND (
                FullName LIKE @SearchPattern OR
                Phone LIKE @SearchPattern OR
                Email LIKE @SearchPattern OR
                {cnicClause} OR
                Address LIKE @SearchPattern)";
            parameters.Add("SearchPattern", $"%{search.Trim()}%");
        }

        if (applyRecency && !string.IsNullOrWhiteSpace(recency))
        {
            switch (recency.Trim().ToUpperInvariant())
            {
                case "NEW":
                    where += " AND CreatedAt >= @NewSince";
                    break;
                case "RETURNING":
                    where += " AND CreatedAt < @NewSince";
                    break;
            }
        }

        return (where, parameters);
    }
}
