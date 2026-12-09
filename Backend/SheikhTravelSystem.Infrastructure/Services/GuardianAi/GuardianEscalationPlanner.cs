using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianEscalationPlanner : IGuardianEscalationPlanner
{
    public IReadOnlyList<PlannedEscalationStep> BuildEscalationPlan(
        int riskScore,
        string? ownerPhone,
        string? ownerEmail,
        IReadOnlyList<EmergencyContactDto> emergencyContacts)
    {
        var steps = new List<PlannedEscalationStep>();

        if (riskScore <= 30)
            return steps;

        // Level 1: Instant mobile push notification
        steps.Add(new PlannedEscalationStep(
            1,
            "Push",
            !string.IsNullOrWhiteSpace(ownerEmail) ? ownerEmail : "vehicle-owner",
            "Level 1: Instant mobile push notification"));

        if (riskScore <= 60)
            return steps;

        // Level 2: SMS and WhatsApp notifications
        if (!string.IsNullOrWhiteSpace(ownerPhone))
        {
            steps.Add(new PlannedEscalationStep(2, "Sms", ownerPhone, "Level 2: SMS security alert"));
            steps.Add(new PlannedEscalationStep(2, "WhatsApp", ownerPhone, "Level 2: WhatsApp security alert"));
        }

        if (riskScore <= 80)
            return steps;

        // Level 3: Automated voice call
        if (!string.IsNullOrWhiteSpace(ownerPhone))
        {
            steps.Add(new PlannedEscalationStep(
                3,
                "VoiceCall",
                ownerPhone,
                "Level 3: Automated interactive voice verification call (Press 1 = Authorized, Press 2 = Emergency)"));
        }

        // Level 4: Emergency contacts (SMS, WhatsApp, and Voice Call per contact preference)
        foreach (var contact in emergencyContacts.Where(c => c.IsActive).OrderBy(c => c.PriorityOrder))
        {
            if (contact.ReceiveSms && !string.IsNullOrWhiteSpace(contact.PhoneNumber))
            {
                steps.Add(new PlannedEscalationStep(
                    4, "EmergencyContact", contact.PhoneNumber,
                    $"Level 4: Notify emergency contact {contact.Name}"));
            }
            if (contact.ReceiveWhatsApp && !string.IsNullOrWhiteSpace(contact.WhatsAppNumber ?? contact.PhoneNumber))
            {
                steps.Add(new PlannedEscalationStep(
                    4, "WhatsApp", contact.WhatsAppNumber ?? contact.PhoneNumber,
                    $"Level 4: WhatsApp emergency contact {contact.Name}"));
            }
            if (contact.ReceiveVoiceCall && !string.IsNullOrWhiteSpace(contact.PhoneNumber))
            {
                steps.Add(new PlannedEscalationStep(
                    4, "VoiceCall", contact.PhoneNumber,
                    $"Level 4: Automated voice call to emergency contact {contact.Name}"));
            }
        }

        // Level 5: Security Operations Center incident escalation
        steps.Add(new PlannedEscalationStep(
            5,
            "Soc",
            "sheikhgo-soc",
            "Level 5: Escalate to SheikhGo Security Operations Center"));

        return steps;
    }
}
