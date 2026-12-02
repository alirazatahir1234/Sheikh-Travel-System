using System.Reflection;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using SheikhTravelSystem.Application.Common.Behaviors;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application;

/// <summary>
/// Registers application-layer services, handlers, validators, and pipeline behaviors.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds MediatR, FluentValidation, and pipeline behaviors.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(assembly);
        RegisterValidators(services, assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(RequestLoggingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        // "Act as" sessions are read-only: no command runs.
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(Features.Platform.ImpersonationReadOnlyBehavior<,>));
        // Read-only companies: commands from tenant users stop here with 402.
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(Features.Subscriptions.SubscriptionEntitlementBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLoggingBehavior<,>));

        // Command Center schedules and automations: shared input checks.
        services.AddScoped<Features.GpsTracking.CommandCenter.Jobs.CommandJobInput>();

        // TravelNexus application services
        services.AddScoped<Features.TravelNexus.Common.ITravelBranchScopeResolver, Features.TravelNexus.Common.TravelBranchScopeResolver>();
        services.AddScoped<Features.TravelNexus.Travelers.Commands.TravelTravelerGuard>();
        services.AddScoped<Features.TravelNexus.Enquiries.Commands.TravelEnquiryGuard>();
        services.AddScoped<Features.TravelNexus.VisaCases.Commands.TravelVisaCaseGuard>();
        services.AddScoped<Features.TravelNexus.Documents.TravelDocumentPlanner>();
        services.AddScoped<Features.TravelNexus.Documents.Commands.TravelDocumentGuard>();
        services.AddScoped<Features.TravelNexus.Checklists.Commands.TravelChecklistGuard>();
        services.AddScoped<Features.TravelNexus.Groups.Commands.TravelGroupGuard>();
        services.AddScoped<Features.TravelNexus.Bookings.Commands.TravelBookingGuard>();
        services.AddScoped<Features.TravelNexus.Finance.Commands.TravelFinanceGuard>();
        services.AddScoped<Features.TravelNexus.SupplierFinance.Commands.TravelSupplierFinanceGuard>();
        services.AddScoped<Features.TravelNexus.Profitability.TravelProfitabilityService>();
        services.AddScoped<Features.TravelNexus.Reminders.ITravelReminderRunner, Features.TravelNexus.Reminders.TravelReminderDispatcher>();

        return services;
    }

    private static void RegisterValidators(IServiceCollection services, Assembly assembly)
    {
        var validatorType = typeof(IValidator<>);
        var validators = assembly.GetTypes()
            .Where(t => !t.IsAbstract && !t.IsGenericTypeDefinition
                && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == validatorType));

        foreach (var validator in validators)
        {
            foreach (var iface in validator.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == validatorType))
            {
                services.AddTransient(iface, validator);
            }
        }
    }
}
