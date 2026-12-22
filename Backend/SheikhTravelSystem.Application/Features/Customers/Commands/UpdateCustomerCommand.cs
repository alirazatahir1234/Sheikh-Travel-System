using FluentValidation;
using FluentValidation.Results;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Customers.DTOs;

namespace SheikhTravelSystem.Application.Features.Customers.Commands;

public record UpdateCustomerCommand(int Id, UpdateCustomerDto Customer) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "Customer";
    public int? AuditEntityId => Id;
}

public class UpdateCustomerCommandValidator : AbstractValidator<UpdateCustomerCommand>
{
    private const string StoredCustomerKey = "StoredCustomer";

    private readonly ICustomerRepository? _customers;

    /// <summary>Rules only, with no stored row to compare against (every value is judged).</summary>
    public UpdateCustomerCommandValidator() : this(null)
    {
    }

    /// <summary>
    /// Used by the request pipeline: the stored row is read first so that a value the user left
    /// as it was is not refused by a format rule written after it was saved.
    /// </summary>
    public UpdateCustomerCommandValidator(ICustomerRepository? customers)
    {
        _customers = customers;

        RuleFor(x => x.Id).GreaterThan(0);
        CustomerFieldRules.Apply(this,
            x => x.Customer.FullName, x => x.Customer.Phone, x => x.Customer.Email, x => x.Customer.Address,
            x => x.Customer.CNIC, x => x.Customer.FatherOrHusbandName, x => x.Customer.Gender, x => x.Customer.Nationality,
            context => context.RootContextData.TryGetValue(StoredCustomerKey, out var row) ? row as CustomerDto : null);
    }

    public override async Task<ValidationResult> ValidateAsync(
        ValidationContext<UpdateCustomerCommand> context,
        CancellationToken cancellation = default)
    {
        if (_customers is not null && context.InstanceToValidate.Id > 0)
        {
            try
            {
                // Scoped to the caller's company by the repository; another company's id is "not found".
                context.RootContextData[StoredCustomerKey] =
                    await _customers.GetByIdAsync(context.InstanceToValidate.Id, cancellation);
            }
            catch (NotFoundException)
            {
                // Nothing to compare with: every value is judged, and the handler reports the 404.
            }
        }

        return await base.ValidateAsync(context, cancellation);
    }
}

public class UpdateCustomerCommandHandler(ICustomerRepository customerRepository)
    : IRequestHandler<UpdateCustomerCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = request.Customer with { CNIC = CustomerIdentityNumber.Normalize(request.Customer.CNIC) };
        var result = await customerRepository.UpdateAsync(request.Id, customer, cancellationToken);
        if (!result.Success)
            return ApiResponse<bool>.FailResponse(result.ErrorMessage!);

        return ApiResponse<bool>.SuccessResponse(true, "Customer updated successfully.");
    }
}
