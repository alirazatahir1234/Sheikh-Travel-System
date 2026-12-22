using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

// ── Queries ──────────────────────────────────────────────────────────────────

public sealed record GetSimAlertDashboardQuery(DateTime? FromUtc = null, DateTime? ToUtc = null)
    : IRequest<SimAlertDeliveryDashboardDto>;

public sealed class GetSimAlertDashboardQueryHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext) : IRequestHandler<GetSimAlertDashboardQuery, SimAlertDeliveryDashboardDto>
{
    public Task<SimAlertDeliveryDashboardDto> Handle(GetSimAlertDashboardQuery request, CancellationToken ct)
        => service.GetDashboardAsync(tenantContext.GetRequiredTenantId(), request.FromUtc, request.ToUtc, ct);
}

public sealed record GetSimDeviceCapabilitiesQuery : IRequest<IReadOnlyList<DeviceAlertCapabilityDto>>;

public sealed class GetSimDeviceCapabilitiesQueryHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext) : IRequestHandler<GetSimDeviceCapabilitiesQuery, IReadOnlyList<DeviceAlertCapabilityDto>>
{
    public Task<IReadOnlyList<DeviceAlertCapabilityDto>> Handle(GetSimDeviceCapabilitiesQuery request, CancellationToken ct)
        => service.GetCapabilitiesAsync(tenantContext.GetRequiredTenantId(), ct);
}

public sealed record GetSimAlertContactsQuery(int? VehicleId = null)
    : IRequest<IReadOnlyList<CustomerAlertContactDto>>;

public sealed class GetSimAlertContactsQueryHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext) : IRequestHandler<GetSimAlertContactsQuery, IReadOnlyList<CustomerAlertContactDto>>
{
    public Task<IReadOnlyList<CustomerAlertContactDto>> Handle(GetSimAlertContactsQuery request, CancellationToken ct)
        => service.GetContactsAsync(tenantContext.GetRequiredTenantId(), request.VehicleId, ct);
}

public sealed record GetSimNotificationRulesQuery(int? VehicleId = null)
    : IRequest<IReadOnlyList<SimNotificationRuleDto>>;

public sealed class GetSimNotificationRulesQueryHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext) : IRequestHandler<GetSimNotificationRulesQuery, IReadOnlyList<SimNotificationRuleDto>>
{
    public Task<IReadOnlyList<SimNotificationRuleDto>> Handle(GetSimNotificationRulesQuery request, CancellationToken ct)
        => service.GetRulesAsync(tenantContext.GetRequiredTenantId(), request.VehicleId, ct);
}

public sealed record GetSimNotificationTemplatesQuery(string? Language = null)
    : IRequest<IReadOnlyList<SimNotificationTemplateDto>>;

public sealed class GetSimNotificationTemplatesQueryHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext) : IRequestHandler<GetSimNotificationTemplatesQuery, IReadOnlyList<SimNotificationTemplateDto>>
{
    public Task<IReadOnlyList<SimNotificationTemplateDto>> Handle(GetSimNotificationTemplatesQuery request, CancellationToken ct)
        => service.GetTemplatesAsync(tenantContext.GetRequiredTenantId(), request.Language, ct);
}

public sealed record GetSimNotificationLogsQuery(
    int? VehicleId = null,
    string? Channel = null,
    string? Status = null,
    int Limit = 100) : IRequest<IReadOnlyList<SimNotificationLogItemDto>>;

public sealed class GetSimNotificationLogsQueryHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext) : IRequestHandler<GetSimNotificationLogsQuery, IReadOnlyList<SimNotificationLogItemDto>>
{
    public Task<IReadOnlyList<SimNotificationLogItemDto>> Handle(GetSimNotificationLogsQuery request, CancellationToken ct)
        => service.GetLogsAsync(tenantContext.GetRequiredTenantId(), request.VehicleId, request.Channel, request.Status, request.Limit, ct);
}

public sealed record GetTrackerCommandRepliesQuery(int GpsDeviceId, DateTime? SinceUtc = null)
    : IRequest<IReadOnlyList<TrackerCommandReplyDto>>;

public sealed class GetTrackerCommandRepliesQueryValidator : AbstractValidator<GetTrackerCommandRepliesQuery>
{
    public GetTrackerCommandRepliesQueryValidator()
    {
        RuleFor(x => x.GpsDeviceId).GreaterThan(0);
    }
}

public sealed class GetTrackerCommandRepliesQueryHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext) : IRequestHandler<GetTrackerCommandRepliesQuery, IReadOnlyList<TrackerCommandReplyDto>>
{
    public Task<IReadOnlyList<TrackerCommandReplyDto>> Handle(GetTrackerCommandRepliesQuery request, CancellationToken ct)
        => service.GetTrackerCommandRepliesAsync(tenantContext.GetRequiredTenantId(), request.GpsDeviceId, request.SinceUtc, ct);
}

// ── Commands ─────────────────────────────────────────────────────────────────

public sealed record UpsertSimDeviceCapabilityCommand(UpdateDeviceAlertCapabilityRequest Request)
    : IRequest<DeviceAlertCapabilityDto>;

public sealed class UpsertSimDeviceCapabilityCommandValidator : AbstractValidator<UpsertSimDeviceCapabilityCommand>
{
    public UpsertSimDeviceCapabilityCommandValidator()
    {
        RuleFor(x => x.Request.CatalogKey).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Request.MaxAuthorizedNumbers).InclusiveBetween(1, 5);
        RuleFor(x => x.Request.FirmwareVerificationStatus)
            .Must(s => s is "Verified" or "PendingConfirmation" or "ServerFallbackOnly")
            .WithMessage("FirmwareVerificationStatus must be Verified, PendingConfirmation, or ServerFallbackOnly.");
    }
}

public sealed class UpsertSimDeviceCapabilityCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService audit) : IRequestHandler<UpsertSimDeviceCapabilityCommand, DeviceAlertCapabilityDto>
{
    public async Task<DeviceAlertCapabilityDto> Handle(UpsertSimDeviceCapabilityCommand cmd, CancellationToken ct)
    {
        var tenantId = tenantContext.RequireTenantForWrite("updating tracker firmware capabilities");
        var dto = await service.UpsertCapabilityAsync(tenantId, currentUser.UserId, cmd.Request, ct);
        await audit.LogAsync("Updated", "DeviceAlertCapability", dto.Id, ct);
        return dto;
    }
}

public sealed record UpsertSimAlertContactCommand(UpsertCustomerAlertContactRequest Request) : IRequest<int>;

public sealed class UpsertSimAlertContactCommandValidator : AbstractValidator<UpsertSimAlertContactCommand>
{
    public UpsertSimAlertContactCommandValidator()
    {
        RuleFor(x => x.Request.ContactName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Request.PhoneNumber).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Request.SlotIndex).InclusiveBetween(1, 5);
        RuleFor(x => x.Request.PreferredLanguage).Must(l => l is "en" or "ur");
    }
}

public sealed class UpsertSimAlertContactCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    IAuditService audit) : IRequestHandler<UpsertSimAlertContactCommand, int>
{
    public async Task<int> Handle(UpsertSimAlertContactCommand cmd, CancellationToken ct)
    {
        var tenantId = tenantContext.RequireTenantForWrite("saving a customer SIM contact");
        var id = await service.UpsertContactAsync(tenantId, cmd.Request, ct);
        await audit.LogAsync(cmd.Request.Id is > 0 ? "Updated" : "Created", "CustomerAlertContact", id, ct);
        return id;
    }
}

public sealed record DeleteSimAlertContactCommand(int ContactId) : IRequest<bool>;

public sealed class DeleteSimAlertContactCommandValidator : AbstractValidator<DeleteSimAlertContactCommand>
{
    public DeleteSimAlertContactCommandValidator()
    {
        RuleFor(x => x.ContactId).GreaterThan(0);
    }
}

public sealed class DeleteSimAlertContactCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    IAuditService audit) : IRequestHandler<DeleteSimAlertContactCommand, bool>
{
    public async Task<bool> Handle(DeleteSimAlertContactCommand cmd, CancellationToken ct)
    {
        var tenantId = tenantContext.RequireTenantForWrite("deleting a customer SIM contact");
        var ok = await service.DeleteContactAsync(tenantId, cmd.ContactId, ct);
        if (ok)
            await audit.LogAsync("Deleted", "CustomerAlertContact", cmd.ContactId, ct);
        return ok;
    }
}

public sealed record SaveSimNotificationRulesCommand(SaveSimNotificationRulesRequest Request) : IRequest<Unit>;

public sealed class SaveSimNotificationRulesCommandValidator : AbstractValidator<SaveSimNotificationRulesCommand>
{
    public SaveSimNotificationRulesCommandValidator()
    {
        RuleFor(x => x.Request.Rules).NotEmpty();
        RuleForEach(x => x.Request.Rules).ChildRules(rule =>
        {
            rule.RuleFor(r => r.EventType).NotEmpty().MaximumLength(50);
            rule.RuleFor(r => r.CooldownSeconds).InclusiveBetween(10, 86400);
        });
    }
}

public sealed class SaveSimNotificationRulesCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService audit) : IRequestHandler<SaveSimNotificationRulesCommand, Unit>
{
    public async Task<Unit> Handle(SaveSimNotificationRulesCommand cmd, CancellationToken ct)
    {
        var tenantId = tenantContext.RequireTenantForWrite("saving notification rules");
        await service.SaveRulesAsync(tenantId, currentUser.UserId, cmd.Request, ct);
        await audit.LogAsync("Updated", "GpsSimNotificationRules", cmd.Request.VehicleId ?? 0, ct);
        return Unit.Value;
    }
}

public sealed record UpsertSimNotificationTemplateCommand(UpsertSimNotificationTemplateRequest Request) : IRequest<int>;

public sealed class UpsertSimNotificationTemplateCommandValidator : AbstractValidator<UpsertSimNotificationTemplateCommand>
{
    public UpsertSimNotificationTemplateCommandValidator()
    {
        RuleFor(x => x.Request.EventType).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Request.Language).Must(l => l is "en" or "ur");
        RuleFor(x => x.Request.Channel).Must(c => c is "SMS" or "VoiceCall");
        RuleFor(x => x.Request.TitleTemplate).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Request.BodyTemplate).NotEmpty().MaximumLength(1500);
    }
}

public sealed class UpsertSimNotificationTemplateCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    IAuditService audit) : IRequestHandler<UpsertSimNotificationTemplateCommand, int>
{
    public async Task<int> Handle(UpsertSimNotificationTemplateCommand cmd, CancellationToken ct)
    {
        var tenantId = tenantContext.RequireTenantForWrite("saving an SMS or voice template");
        var id = await service.UpsertTemplateAsync(tenantId, cmd.Request, ct);
        await audit.LogAsync("Upserted", "GpsSimNotificationTemplate", id, ct);
        return id;
    }
}

public sealed record ProvisionTrackerSimRulesCommand(int GpsDeviceId, bool SendViaGprs = true)
    : IRequest<TrackerProvisioningResultDto>;

public sealed class ProvisionTrackerSimRulesCommandValidator : AbstractValidator<ProvisionTrackerSimRulesCommand>
{
    public ProvisionTrackerSimRulesCommandValidator()
    {
        RuleFor(x => x.GpsDeviceId).GreaterThan(0);
    }
}

public sealed class ProvisionTrackerSimRulesCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService audit) : IRequestHandler<ProvisionTrackerSimRulesCommand, TrackerProvisioningResultDto>
{
    public async Task<TrackerProvisioningResultDto> Handle(ProvisionTrackerSimRulesCommand cmd, CancellationToken ct)
    {
        var tenantId = tenantContext.RequireTenantForWrite("provisioning a tracker's SIM alerts");
        var res = await service.ProvisionDeviceSimRulesAsync(
            tenantId, currentUser.UserId, cmd.GpsDeviceId, cmd.SendViaGprs, ct);
        if (cmd.SendViaGprs)
            await audit.LogAsync($"ProvisionedSimAlerts:{res.CommandsSentViaGprs}", "GpsDevice", cmd.GpsDeviceId, ct);
        return res;
    }
}

public sealed record ProvisionAllTrackerSimRulesCommand : IRequest<TrackerProvisionAllResultDto>;

public sealed class ProvisionAllTrackerSimRulesCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService audit) : IRequestHandler<ProvisionAllTrackerSimRulesCommand, TrackerProvisionAllResultDto>
{
    public async Task<TrackerProvisionAllResultDto> Handle(ProvisionAllTrackerSimRulesCommand cmd, CancellationToken ct)
    {
        var tenantId = tenantContext.RequireTenantForWrite("syncing all trackers' SIM alerts");
        var res = await service.ProvisionAllDevicesAsync(tenantId, currentUser.UserId, ct);
        foreach (var r in res.Results)
            await audit.LogAsync($"ProvisionedSimAlerts:{r.CommandsSentViaGprs}", "GpsDevice", r.GpsDeviceId, ct);
        return res;
    }
}

public sealed record RetrySimAlertQueueCommand : IRequest<int>;

public sealed class RetrySimAlertQueueCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext) : IRequestHandler<RetrySimAlertQueueCommand, int>
{
    public Task<int> Handle(RetrySimAlertQueueCommand request, CancellationToken ct)
        => service.RetryFailedQueueItemsAsync(
            tenantContext.RequireTenantForWrite("retrying failed alert dispatches"), ct);
}

public sealed record SendTestSimSmsCommand(TestSimAlertRequest Request) : IRequest<TestSimAlertResultDto>;

public sealed class SendTestSimSmsCommandValidator : AbstractValidator<SendTestSimSmsCommand>
{
    public SendTestSimSmsCommandValidator()
    {
        RuleFor(x => x.Request.PhoneNumber).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Request.Mode).Must(m => m is "TrackerSim" or "ServerSms");
    }
}

public sealed class SendTestSimSmsCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    ICurrentUserService currentUser) : IRequestHandler<SendTestSimSmsCommand, TestSimAlertResultDto>
{
    public Task<TestSimAlertResultDto> Handle(SendTestSimSmsCommand cmd, CancellationToken ct)
        => service.SendTestSmsAsync(
            tenantContext.RequireTenantForWrite("sending a test SMS"),
            currentUser.UserId, cmd.Request, ct);
}

public sealed record SendTestSimCallCommand(TestSimAlertRequest Request) : IRequest<TestSimAlertResultDto>;

public sealed class SendTestSimCallCommandValidator : AbstractValidator<SendTestSimCallCommand>
{
    public SendTestSimCallCommandValidator()
    {
        RuleFor(x => x.Request.PhoneNumber).NotEmpty().MaximumLength(40);
    }
}

public sealed class SendTestSimCallCommandHandler(
    IGpsSimAlertService service,
    ITenantContext tenantContext,
    ICurrentUserService currentUser) : IRequestHandler<SendTestSimCallCommand, TestSimAlertResultDto>
{
    public Task<TestSimAlertResultDto> Handle(SendTestSimCallCommand cmd, CancellationToken ct)
        => service.SendTestCallAsync(
            tenantContext.RequireTenantForWrite("sending a test voice call"),
            currentUser.UserId, cmd.Request, ct);
}
