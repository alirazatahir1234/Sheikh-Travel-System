using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Customers.DTOs;

namespace SheikhTravelSystem.Application.Features.Customers.Commands;

public record CreateCustomerCommand(CreateCustomerDto Customer) : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "Create";
    public string AuditEntityName => "Customer";
    public int? AuditEntityId => null;
}

public class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerCommandValidator()
    {
        CustomerFieldRules.Apply(this,
            x => x.Customer.FullName, x => x.Customer.Phone, x => x.Customer.Email, x => x.Customer.Address,
            x => x.Customer.CNIC, x => x.Customer.FatherOrHusbandName, x => x.Customer.Gender, x => x.Customer.Nationality);
    }
}

public class CreateCustomerCommandHandler(ICustomerRepository customerRepository)
    : IRequestHandler<CreateCustomerCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = request.Customer with { CNIC = CustomerIdentityNumber.Normalize(request.Customer.CNIC) };
        var result = await customerRepository.CreateAsync(customer, cancellationToken);
        if (!result.Success)
            return ApiResponse<int>.FailResponse(result.ErrorMessage!);

        return ApiResponse<int>.SuccessResponse(result.Data, "Customer created successfully.");
    }
}
