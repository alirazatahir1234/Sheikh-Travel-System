using FluentAssertions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Services.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

public class PushDeepLinkDataTests
{
    private static ChannelSendRequest Request(
        string? typeName = "TripAssigned",
        string? module = "Trips",
        int? referenceId = 42) =>
        new(
            NotificationId: 7,
            UserId: 3,
            TenantId: 1,
            Title: "New trip",
            Message: "You have a new trip",
            Channel: "Push",
            TypeName: typeName,
            Module: module,
            ReferenceId: referenceId);

    [Fact]
    public void Carries_the_fields_the_app_deep_links_on()
    {
        var data = PushNotificationSender.BuildDeepLinkData(Request());

        data["notificationId"].Should().Be("7");
        data["type"].Should().Be("TripAssigned");
        data["module"].Should().Be("Trips");
        data["referenceId"].Should().Be("42");
    }

    [Fact]
    public void Omits_empty_values_so_the_app_fallbacks_are_not_confused()
    {
        var data = PushNotificationSender.BuildDeepLinkData(
            Request(typeName: null, module: "  ", referenceId: 0));

        data.Should().ContainKey("notificationId");
        data.Should().NotContainKey("type");
        data.Should().NotContainKey("module");
        data.Should().NotContainKey("referenceId");
    }

    [Fact]
    public void Command_Center_notices_carry_their_template_key_next_to_the_type()
    {
        var data = PushNotificationSender.BuildDeepLinkData(
            Request(typeName: "EngineCommandSent", module: "gps-commands", referenceId: 12)
                with { TemplateKey = "gps.command.approval" });

        data["type"].Should().Be("EngineCommandSent");
        data["module"].Should().Be("gps-commands");
        data["templateKey"].Should().Be("gps.command.approval");
    }
}
