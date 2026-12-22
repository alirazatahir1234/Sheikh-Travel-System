using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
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
    public UpdateCustomerCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        CustomerFieldRules.Apply(this,
            x => x.Customer.FullName, x => x.Customer.Phone, x => x.Customer.Email, x => x.Customer.Address,
            x => x.Customer.CNIC, x => x.Customer.FatherOrHusbandName, x => x.Customer.Gender, x => x.Customer.Nationality);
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
