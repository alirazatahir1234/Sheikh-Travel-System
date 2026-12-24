using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Customers.Commands;
using SheikhTravelSystem.Application.Features.Customers.Queries;

namespace SheikhTravelSystem.API.Controllers;

[Authorize]
[RequireProduct("CRM", LogFirst = true)]
[RequirePermission(AnalyticsPermissions.CustomerView)]
/// <summary>
/// Manages customer operations.
/// </summary>
public class CustomersController : BaseApiController
{
    /// <summary>
    /// Gets customers using filter and pagination criteria.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] GetCustomersQuery query)
        => Ok(await Mediator.Send(query));

    /// <summary>
    /// Gets segment counts for the customer list filter chips.
    /// </summary>
    [HttpGet("stats")]
    public async Task<IActionResult> GetStats([FromQuery] GetCustomerListStatsQuery query)
        => Ok(await Mediator.Send(query));

    /// <summary>
    /// Gets a single customer by identifier.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
        => Ok(await Mediator.Send(new GetCustomerByIdQuery(id)));

    /// <summary>
    /// Creates a new customer.
    /// </summary>
    [RequirePermission(AnalyticsPermissions.CustomerCreate)]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCustomerCommand command)
    {
        var result = await Mediator.Send(command);
        return Created(string.Empty, result);
    }

    /// <summary>
    /// Updates an existing customer by identifier.
    /// </summary>
    [RequirePermission(AnalyticsPermissions.CustomerUpdate)]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateCustomerCommand command)
        => Ok(await Mediator.Send(command with { Id = id }));

    /// <summary>
    /// Soft-deletes a customer by identifier.
    /// </summary>
    [RequirePermission(AnalyticsPermissions.CustomerDelete)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
        => Ok(await Mediator.Send(new DeleteCustomerCommand(id)));
}
