using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record UploadWorkOrderFileCommand(int Id, string Kind, Stream FileStream, string FileName, string ContentType, long FileLength)
    : IRequest<ApiResponse<WorkOrderBoardDto>>, IAuditableCommand
{
    public string AuditAction => "AttachFile";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}
public class UploadWorkOrderFileCommandValidator : AbstractValidator<UploadWorkOrderFileCommand>
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public UploadWorkOrderFileCommandValidator()
    {
        RuleFor(x => x.Kind).Must(k => WorkOrderEditRules.FileKinds.Contains(k)).WithMessage("File kind is CheckIn, Invoice or Other.");
        RuleFor(x => x.FileLength).GreaterThan(0).LessThanOrEqualTo(MaxBytes).WithMessage("Files must be 10 MB or smaller.");
        RuleFor(x => x.ContentType)
            .Must(t => t.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || t.Equals("application/pdf", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Upload a photo or a PDF.");
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(260);
    }
}
public class UploadWorkOrderFileCommandHandler(IWorkOrderLifecycleRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<UploadWorkOrderFileCommand, ApiResponse<WorkOrderBoardDto>>
{
    public async Task<ApiResponse<WorkOrderBoardDto>> Handle(UploadWorkOrderFileCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await repo.AddFileAsync(tenantId, request.Id, request.Kind, request.FileStream, request.FileName,
            request.ContentType, currentUser.UserId, ct);
        return await LifecycleResponses.AfterWriteAsync(repo, tenantId, request.Id, result, ct);
    }
}
