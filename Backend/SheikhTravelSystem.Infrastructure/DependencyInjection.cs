using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CustomerPortal;
using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers;
using SheikhTravelSystem.Infrastructure.Authentication;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Infrastructure.Persistence;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Infrastructure.Services;
using SheikhTravelSystem.Infrastructure.Services.Payments;
using SheikhTravelSystem.Infrastructure.Services.Ocr;
using SheikhTravelSystem.Infrastructure.Traccar;
using Azure.Storage.Blobs;
using SheikhTravelSystem.Infrastructure.Services.Notifications;
using SheikhTravelSystem.Infrastructure.Services.Ai.Tools;
using SheikhTravelSystem.Infrastructure.Services.GpsControl;
using SheikhTravelSystem.Infrastructure.Services.Fatigue;
using SheikhTravelSystem.Infrastructure.Services.Gps;
using SheikhTravelSystem.Application.Features.FatigueDetection;
using SheikhTravelSystem.Infrastructure.Services.Storage;
using SheikhTravelSystem.Infrastructure.Services.Google;
using SheikhTravelSystem.Infrastructure.Services.WhatsApp;
using SheikhTravelSystem.Application.Features.WhatsApp;
using SheikhTravelSystem.Application.Features.WhatsApp.Automation;
using SheikhTravelSystem.Application.Features.WhatsApp.Bot;
using SheikhTravelSystem.Application.Features.WhatsApp.AiAssist;
using SheikhTravelSystem.Infrastructure.Caching;
using SheikhTravelSystem.Infrastructure.SignalR;
using SheikhTravelSystem.Infrastructure.Services.Sos;

namespace SheikhTravelSystem.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<CacheOptions>(configuration.GetSection(CacheOptions.SectionName));
        var cacheOptions = configuration.GetSection(CacheOptions.SectionName).Get<CacheOptions>() ?? new CacheOptions();
        services.AddMemoryCache();
        if (!string.IsNullOrWhiteSpace(cacheOptions.RedisConnectionString))
        {
            // AbortOnConnectFail=false keeps the app usable when Redis is down;
            // AppCacheService also fail-opens to the factory on Redis errors.
            services.AddStackExchangeRedisCache(o =>
            {
                var redisOpts = StackExchange.Redis.ConfigurationOptions.Parse(
                    cacheOptions.RedisConnectionString);
                redisOpts.AbortOnConnectFail = false;
                redisOpts.ConnectTimeout = 2000;
                redisOpts.SyncTimeout = 2000;
                redisOpts.AsyncTimeout = 2000;
                o.ConfigurationOptions = redisOpts;
            });
        }
        else
        {
            services.AddDistributedMemoryCache();
        }
        services.AddSingleton<IAppCache, AppCacheService>();

        services.AddSingleton<IDbConnectionFactory, SqlConnectionFactory>();
        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<IAiInsightsRepository, AiInsightsRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IAuthRepository, AuthRepository>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IRouteRepository, RouteRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<ISmartAlertRepository, SmartAlertRepository>();
        services.AddScoped<ISmartAlertService, SheikhTravelSystem.Infrastructure.Services.SmartOperations.SmartAlertService>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.SmartOperations.SmartOpsRuleScanner>();
        services.AddScoped<IAccidentRiskRepository, AccidentRiskRepository>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.AccidentRisk.AccidentRiskProactiveScanner>();
        services.AddScoped<IGpsDeviceRepository, GpsDeviceRepository>();
        services.AddScoped<IGpsTrackingRepository, GpsTrackingRepository>();
        services.AddScoped<IDriverPerformanceScoringRepository, DriverPerformanceScoringRepository>();
        services.AddScoped<IAlertModuleGate, SheikhTravelSystem.Infrastructure.Services.Gps.AlertModuleGate>();
        services.AddScoped<IGpsAlertWriter, SheikhTravelSystem.Infrastructure.Services.Gps.GpsAlertWriter>();
        services.AddSingleton<SheikhTravelSystem.Application.Features.GuardianAi.Services.IGuardianRiskScorer,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianRiskScorer>();
        services.AddScoped<SheikhTravelSystem.Application.Features.GuardianAi.Services.IGuardianSecurityRepository,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianSecurityRepository>();
        services.AddSingleton<SheikhTravelSystem.Application.Features.GuardianAi.Services.IGuardianEscalationPlanner,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianEscalationPlanner>();
        services.AddScoped<SheikhTravelSystem.Application.Features.GuardianAi.Services.IGuardianPhase2Repository,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianPhase2Repository>();
        services.AddSingleton<SheikhTravelSystem.Application.Features.GuardianAi.Services.IGuardianAnomalyDetector,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianAnomalyDetector>();
        services.AddScoped<SheikhTravelSystem.Application.Features.GuardianAi.Services.IGuardianPhase3Repository,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianPhase3Repository>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.SignalR.IGuardianRealtimePublisher,
            SheikhTravelSystem.Infrastructure.SignalR.GuardianRealtimePublisher>();
        services.Configure<SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianVoiceOptions>(
            configuration.GetSection(SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianVoiceOptions.SectionName));
        services.AddHttpClient(SheikhTravelSystem.Infrastructure.Services.GuardianAi.TwilioGuardianVoiceCallProvider.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.GuardianAi.IGuardianVoiceCallProvider,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.TwilioGuardianVoiceCallProvider>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.GuardianAi.IGuardianDeliveryDispatcher,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianDeliveryDispatcher>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.GuardianAi.IGuardianInlineIngestService,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianInlineIngestService>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.GuardianAi.IGuardianEntitlementService,
            SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianEntitlementService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianSecurityMonitorHostedService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianAutoArmingHostedService>();
        services.AddSingleton<SheikhTravelSystem.Infrastructure.Services.Tenants.TenantPurgeSignal>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Tenants.TenantPurgeService>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Platform.ITenantPurgeService>(
            sp => sp.GetRequiredService<SheikhTravelSystem.Infrastructure.Services.Tenants.TenantPurgeService>());
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Tenants.TenantPurgeWorker>();
        services.AddScoped<IGeofenceWorkspaceRepository, GeofenceWorkspaceRepository>();
        services.AddScoped<SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.IGpsSimAlertService,
            SheikhTravelSystem.Infrastructure.Services.Gps.GpsSimAlertService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Gps.GpsSimAlertQueueWorkerHostedService>();

        // Phase 1 SMS gateway: provider-agnostic dispatcher + adapters. Adapters own payload & signature.
        services.AddScoped<SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms.ISmsGatewayAdapter,
            SheikhTravelSystem.Infrastructure.Services.Gps.SimAlertSms.ConsoleSmsAdapter>();
        services.AddScoped<SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms.ISmsGatewayAdapter,
            SheikhTravelSystem.Infrastructure.Services.Gps.SimAlertSms.BizSmsAdapter>();
        services.AddScoped<SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms.ISmsGatewayDispatcher,
            SheikhTravelSystem.Infrastructure.Services.Gps.SimAlertSms.SmsGatewayDispatcher>();
        services.AddHttpClient(SheikhTravelSystem.Infrastructure.Services.Gps.SimAlertSms.BizSmsAdapter.HttpClientName,
            c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<SheikhTravelSystem.Application.Features.GpsTracking.Services.IGeofenceAlertNotifier,
            SheikhTravelSystem.Infrastructure.Services.Gps.GeofenceAlertNotifier>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Drivers.Services.IDriverTelematicsEnforcementService,
            SheikhTravelSystem.Infrastructure.Services.Drivers.DriverTelematicsEnforcementService>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Gps.GpsPositionIngestionHelper>();
        // Positions pass the subscription's GPS-intake switch first (a pass-through unless
        // SubscriptionManagement:GpsIntakeEnforcement is on).
        services.AddScoped<IGpsPositionIngestionHelper>(sp =>
            new SheikhTravelSystem.Infrastructure.Services.Subscriptions.SubscriptionAwarePositionIngestion(
                sp.GetRequiredService<SheikhTravelSystem.Infrastructure.Services.Gps.GpsPositionIngestionHelper>(),
                sp.GetRequiredService<SheikhTravelSystem.Application.Features.Subscriptions.IEntitlementService>(),
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionManagementOptions>>()));
        services.AddScoped<IGpsDeviceTelemetryUpdater, SheikhTravelSystem.Infrastructure.Services.Gps.GpsDeviceTelemetryUpdater>();
        services.AddScoped<IGpsCommandSafetyChecker, SheikhTravelSystem.Infrastructure.Services.Gps.GpsCommandSafetyChecker>();
        services.AddScoped<IGpsFleetStatusCalculator, SheikhTravelSystem.Infrastructure.Services.Gps.GpsFleetStatusCalculator>();
        services.AddScoped<IGpsFleetHealthCalculator, SheikhTravelSystem.Infrastructure.Services.Gps.GpsFleetHealthCalculator>();
        services.AddScoped<IGpsTraccarFleetFetcher, SheikhTravelSystem.Infrastructure.Services.Gps.GpsTraccarFleetFetcher>();
        services.AddScoped<IGpsTripPersistenceService, SheikhTravelSystem.Infrastructure.Services.Gps.GpsTripPersistenceService>();
        services.AddScoped<IFleetTripModeRepository, FleetTripModeRepository>();
        services.Configure<SheikhTravelSystem.Application.Common.LocalizationOptions>(
            configuration.GetSection(SheikhTravelSystem.Application.Common.LocalizationOptions.SectionName));
        services.AddScoped<ITenantTimeZoneResolver, SheikhTravelSystem.Infrastructure.Services.TenantTimeZoneResolver>();
        services.AddScoped<ITripVehicleQueryHelper, SheikhTravelSystem.Infrastructure.Services.Gps.TripVehicleQueryHelper>();
        services.AddScoped<IPublicLeadRepository, PublicLeadRepository>();
        services.AddScoped<ITrackingRepository, TrackingRepository>();
        services.AddScoped<IFuelLogRepository, FuelLogRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<ICustomerInvoiceRepository, CustomerInvoiceRepository>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Invoices.Services.IInvoiceIssueService,
            SheikhTravelSystem.Application.Features.Invoices.Services.InvoiceIssueService>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Invoices.Services.IInvoiceEmailService,
            SheikhTravelSystem.Application.Features.Invoices.Services.InvoiceEmailService>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Invoices.Services.ITripInvoiceAutomation,
            SheikhTravelSystem.Application.Features.Invoices.Services.TripInvoiceAutomation>();
        services.AddScoped<ITripFeedbackRepository, TripFeedbackRepository>();
        services.AddScoped<SheikhTravelSystem.Application.Features.TripFeedback.ITripFeedbackAutomation,
            SheikhTravelSystem.Application.Features.TripFeedback.TripFeedbackAutomation>();
        services.AddScoped<IDriverSettlementRepository, DriverSettlementRepository>();
        services.AddScoped<IRentalRepository, RentalRepository>();
        services.AddScoped<ICargoShipmentRepository, Persistence.Repositories.CargoClearance.CargoShipmentRepository>();
        services.AddScoped<ICargoCustomsRepository, Persistence.Repositories.CargoClearance.CargoCustomsRepository>();
        services.AddScoped<ICargoFinanceRepository, Persistence.Repositories.CargoClearance.CargoFinanceRepository>();
        services.AddScoped<ICargoOperationsRepository, Persistence.Repositories.CargoClearance.CargoOperationsRepository>();
        services.AddScoped<ITravelConfigRepository, Persistence.Repositories.TravelNexus.TravelConfigRepository>();
        services.AddScoped<ITravelCustomerRepository, Persistence.Repositories.TravelNexus.TravelCustomerRepository>();
        services.AddScoped<ITravelTravelerRepository, Persistence.Repositories.TravelNexus.TravelTravelerRepository>();
        services.AddScoped<ITravelEnquiryRepository, Persistence.Repositories.TravelNexus.TravelEnquiryRepository>();
        services.AddScoped<ITravelVisaCaseRepository, Persistence.Repositories.TravelNexus.TravelVisaCaseRepository>();
        services.AddScoped<ITravelChecklistRepository, Persistence.Repositories.TravelNexus.TravelChecklistRepository>();
        services.AddScoped<ITravelDocumentRepository, Persistence.Repositories.TravelNexus.TravelDocumentRepository>();
        services.AddScoped<ITravelHotelRepository, Persistence.Repositories.TravelNexus.TravelHotelRepository>();
        services.AddScoped<ITravelPackageRepository, Persistence.Repositories.TravelNexus.TravelPackageRepository>();
        services.AddScoped<ITravelGroupRepository, Persistence.Repositories.TravelNexus.TravelGroupRepository>();
        services.AddScoped<ITravelSupplierRepository, Persistence.Repositories.TravelNexus.TravelSupplierRepository>();
        services.AddScoped<ITravelBookingRepository, Persistence.Repositories.TravelNexus.TravelBookingRepository>();
        services.AddScoped<ITravelInvoiceRepository, Persistence.Repositories.TravelNexus.TravelInvoiceRepository>();
        services.AddScoped<ITravelPaymentRepository, Persistence.Repositories.TravelNexus.TravelPaymentRepository>();
        services.AddScoped<ITravelSupplierSetupRepository, Persistence.Repositories.TravelNexus.TravelSupplierSetupRepository>();
        services.AddScoped<ITravelSupplierBillRepository, Persistence.Repositories.TravelNexus.TravelSupplierBillRepository>();
        services.AddScoped<ITravelSupplierPaymentRepository, Persistence.Repositories.TravelNexus.TravelSupplierPaymentRepository>();
        services.AddScoped<ITravelCommissionRepository, Persistence.Repositories.TravelNexus.TravelCommissionRepository>();
        services.AddScoped<ITravelProfitabilityRepository, Persistence.Repositories.TravelNexus.TravelProfitabilityRepository>();
        services.AddScoped<ITravelReminderRepository, Persistence.Repositories.TravelNexus.TravelReminderRepository>();
        services.AddScoped<ITravelDashboardRepository, Persistence.Repositories.TravelNexus.TravelDashboardRepository>();
        services.AddScoped<ITravelReportRepository, Persistence.Repositories.TravelNexus.TravelReportRepository>();
        services.AddHostedService<Services.TravelNexus.TravelReminderHostedService>();
        services.AddScoped<IDriverWalletRepository, DriverWalletRepository>();
        services.AddScoped<IDriverCashOutDisbursementService, StubDriverCashOutDisbursementService>();
        services.AddScoped<IPricingRepository, PricingRepository>();
        services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
        services.AddScoped<IMaintenanceModuleRepository, MaintenanceModuleRepository>();
        services.AddScoped<IMaintenanceWorkflowRepository, MaintenanceWorkflowRepository>();
        services.AddScoped<ITripRepository, TripRepository>();
        services.AddScoped<ITripEnhancementsRepository, TripEnhancementsRepository>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Trips.SmartAssignment.ITripSmartAssignmentRepository,
            TripSmartAssignmentRepository>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Trips.SmartAssignment.ITripSmartAssignmentService,
            SheikhTravelSystem.Infrastructure.Services.Trips.TripSmartAssignmentService>();
        services.AddScoped<IAssignmentRepository, AssignmentRepository>();
        services.AddScoped<IFleetRepository, FleetRepository>();
        services.AddScoped<IFleetEvAnomalyRepository, FleetEvAnomalyRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IWebsiteRepository, WebsiteRepository>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();
        services.AddScoped<ITenantLookupService, TenantLookupService>();
        services.AddScoped<IGpsDeviceAuthService, GpsDeviceAuthService>();
        services.AddScoped<IDevDataService, DevDataService>();
        services.AddScoped<IDriverRepository, DriverRepository>();
        services.AddScoped<IDriverAppRepository, DriverAppRepository>();
        services.AddScoped<ISosDispatchRepository, SosDispatchRepository>();
        services.AddScoped<ISosAutoDispatchService, SosAutoDispatchService>();
        services.AddScoped<IFatigueDetectionRepository, FatigueDetectionRepository>();
        services.AddScoped<IFatigueAlertOrchestrator, FatigueAlertOrchestrator>();
        services.AddScoped<IGpsAutomatedCommandService, GpsAutomatedCommandService>();
        services.AddScoped<IDriverMobileSyncRepository, DriverMobileSyncRepository>();
        services.AddScoped<IDriverAllowanceRepository, DriverAllowanceRepository>();
        services.AddScoped<ICustomerPortalRepository, CustomerPortalRepository>();
        services.AddScoped<IPortalPricingService, PortalPricingService>();
        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IAuthSessionService, AuthSessionService>();
        services.Configure<PortalAuthSettings>(configuration.GetSection(PortalAuthSettings.SectionName));
        services.Configure<PortalPaymentGatewaySettings>(configuration.GetSection(PortalPaymentGatewaySettings.SectionName));
        services.AddSingleton<IPortalOtpService, PortalOtpStore>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<IPlatformRepository, PlatformRepository>();
        services.AddScoped<IPlatformScope, PlatformScope>();
        services.AddScoped<IUserAccessService, UserAccessService>();
        services.AddScoped<IPermissionEngine, PermissionEngine>();
        services.AddScoped<IDataScopeEngine, DataScopeEngine>();
        services.AddScoped<ISecurityEngine, SecurityEngine>();
        services.AddScoped<ITenantModuleService, TenantModuleService>();
        services.AddScoped<ITenantRoleSeedService, TenantRoleSeedService>();
        services.AddScoped<ITenantProvisioningService, TenantProvisioningService>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddScoped<IDatabaseMigrationRunner, DatabaseMigrationRunner>();
        services.AddScoped<IDatabaseSeeder, DatabaseSeeder>();
        services.AddScoped<IDatabaseResetService, DatabaseResetService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuditEngine, AuditEngine>();
        services.AddScoped<IPiiRevealAudit, PiiRevealAudit>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<NotificationRecipientResolver>();
        services.AddScoped<INotificationRetentionService, NotificationRetentionService>();
        services.AddScoped<INotificationRealtimePublisher, NotificationRealtimePublisher>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Notifications.INotificationRouter,
            SheikhTravelSystem.Infrastructure.Services.Notifications.NotificationRouter>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Notifications.INotificationHistoryRepository,
            SheikhTravelSystem.Infrastructure.Services.Notifications.NotificationHistoryRepository>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Notifications.INotificationPreferencesRepository,
            SheikhTravelSystem.Infrastructure.Services.Notifications.NotificationPreferencesRepository>();
        // Singleton: in-memory MX domain cache shared across requests (TTL 5–15 min).
        services.AddSingleton<DnsClient.ILookupClient>(_ =>
        {
            var mxSection = configuration.GetSection("Notifications:Email:MxLookup");
            var timeoutMs = mxSection.GetValue("TimeoutMilliseconds", 3000);
            if (timeoutMs < 500) timeoutMs = 500;
            if (timeoutMs > 15000) timeoutMs = 15000;
            var options = new DnsClient.LookupClientOptions
            {
                Timeout = TimeSpan.FromMilliseconds(timeoutMs),
                Retries = 1,
                UseCache = false // we cache decisions ourselves by domain
            };
            return new DnsClient.LookupClient(options);
        });
        services.AddSingleton<IMxDnsLookup, DnsClientMxDnsLookup>();
        services.AddSingleton<IEmailRecipientMailabilityGuard, EmailRecipientMailabilityGuard>();
        services.AddScoped<INotificationChannelSender, EmailNotificationSender>();
        services.AddScoped<ISmsDeliveryPolicy, SmsDeliveryPolicy>();
        services.AddScoped<ISmsAlertService, SmsAlertService>();
        services.AddScoped<IAlertSmsWriter, AlertSmsWriter>();
        services.AddScoped<INotificationChannelSender, SmsNotificationSender>();
        services.AddHttpClient(SmsNotificationSender.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<INotificationChannelSender, PushNotificationSender>();
        services.AddScoped<INotificationChannelSender, BrowserNotificationSender>();
        services.AddScoped<INotificationChannelSender, WhatsAppNotificationSender>();
        services.AddScoped<WhatsAppInboxRepository>();
        services.AddScoped<IWhatsAppInboxRepository>(sp => sp.GetRequiredService<WhatsAppInboxRepository>());
        services.AddScoped<IWhatsAppInboxExtended>(sp => sp.GetRequiredService<WhatsAppInboxRepository>());
        services.AddScoped<IWhatsAppAiAssistAuditRepository, WhatsAppAiAssistAuditRepository>();
        services.AddScoped<WhatsAppAiAssistRunner>();
        services.AddScoped<IWhatsAppAutomationRepository, WhatsAppAutomationRepository>();
        services.AddScoped<IWhatsAppTemplateRepository, WhatsAppTemplateRepository>();
        services.AddScoped<WhatsAppCloudApiService>();
        services.AddScoped<IWhatsAppCloudApiService>(sp => sp.GetRequiredService<WhatsAppCloudApiService>());
        services.AddScoped<IWhatsAppCloudApiExtended>(sp => sp.GetRequiredService<WhatsAppCloudApiService>());
        services.AddSingleton<IWhatsAppAccountConfig, WhatsAppAccountConfig>();
        services.AddSingleton<IWhatsAppRoutingService, WhatsAppRoutingService>();
        services.AddScoped<IWhatsAppAccountResolver, WhatsAppAccountResolver>();
        services.AddScoped<IWhatsAppRealtimePublisher, WhatsAppRealtimePublisher>();
        services.AddScoped<IWhatsAppCrmLeadService, WhatsAppCrmLeadService>();
        services.AddScoped<IWhatsAppAutomationTrigger, WhatsAppAutomationTrigger>();
        services.AddScoped<IWhatsAppAutomationHooks, WhatsAppAutomationHooks>();
        services.AddSingleton<ITrackingTokenProtector, TrackingTokenProtector>();
        services.AddSingleton<IWhatsAppDemoQualificationBot, WhatsAppDemoQualificationBot>();
        services.AddScoped<IWhatsAppSelfServiceBot, WhatsAppSelfServiceBot>();
        services.AddScoped<IWhatsAppSelfServiceRepository, WhatsAppSelfServiceRepository>();
        services.AddScoped<IWhatsAppBotOrchestrator, WhatsAppBotOrchestrator>();
        services.AddScoped<IWhatsAppPaymentNotifier, WhatsAppPaymentNotifier>();
        services.Configure<WhatsAppOptions>(configuration.GetSection(WhatsAppOptions.SectionName));
        services.Configure<WhatsAppRoutingOptions>(configuration.GetSection(WhatsAppRoutingOptions.SectionName));
        services.AddHttpClient(WhatsAppCloudApiService.HttpClientName, (sp, client) =>
        {
            var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<WhatsAppOptions>>().Value;
            var version = string.IsNullOrWhiteSpace(opts.GraphApiVersion) ? "v21.0" : opts.GraphApiVersion.Trim();
            client.BaseAddress = new Uri($"https://graph.facebook.com/{version}/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddHostedService<WhatsAppRetentionHostedService>();
        services.AddSingleton<IWhatsAppWorkQueue, ChannelWhatsAppWorkQueue>();
        services.AddHostedService<WhatsAppInboundWorkerHostedService>();
        services.AddHostedService<WhatsAppAutomationWorkerHostedService>();
        services.AddHostedService<WhatsAppAutomationSchedulerHostedService>();
        services.AddSingleton<FcmHttpV1Client>();
        services.AddHttpClient("FcmHttpV1");
        services.AddHostedService<NotificationDispatchHostedService>();
        services.AddHostedService<NotificationRetentionHostedService>();

        // SheikhGo AI Platform
        services.AddScoped<INotificationDecisionEngine, SheikhTravelSystem.Infrastructure.Services.Ai.NotificationDecisionEngine>();
        services.AddScoped<IUserPresenceService, SheikhTravelSystem.Infrastructure.Services.Ai.UserPresenceService>();
        services.AddScoped<IDeviceTokenService, SheikhTravelSystem.Infrastructure.Services.Ai.DeviceTokenService>();
        services.AddScoped<IAlertNotificationAudit, SheikhTravelSystem.Infrastructure.Services.Ai.AlertNotificationAudit>();
        services.AddScoped<IFleetHealthService, SheikhTravelSystem.Infrastructure.Services.Ai.FleetHealthService>();
        services.AddScoped<IAiDigestService, SheikhTravelSystem.Infrastructure.Services.Ai.AiDigestService>();
        services.AddScoped<IAiRecommendationService, SheikhTravelSystem.Infrastructure.Services.Ai.AiRecommendationService>();
        services.AddScoped<IAiPredictionService, SheikhTravelSystem.Infrastructure.Services.Ai.AiPredictionService>();
        services.AddScoped<IAiManagementService, SheikhTravelSystem.Infrastructure.Services.Ai.AiManagementService>();
        services.AddScoped<IAiCopilotService, SheikhTravelSystem.Infrastructure.Services.Ai.AiCopilotService>();

        // Phase 2 AI Tool Engine
        services.AddScoped<AiEntityResolver>();
        services.AddScoped<IAiTool, GetFleetHealthTool>();
        services.AddScoped<IAiTool, GetOfflineVehiclesTool>();
        services.AddScoped<IAiTool, GetCriticalAlertsTool>();
        services.AddScoped<IAiTool, GetMaintenancePrioritiesTool>();
        services.AddScoped<IAiTool, GetDriverRiskTool>();
        services.AddScoped<IAiTool, GetVehicleStatusTool>();
        services.AddScoped<IAiTool, AssignDriverTool>();
        services.AddScoped<IAiTool, AssignVehicleToDriverTool>();
        services.AddScoped<IAiTool, SendNotificationTool>();
        // Phase 2 AI Assistant — allowlisted reporting tools
        services.AddScoped<IAiTool, GetFuelCostSummaryTool>();
        services.AddScoped<IAiTool, GetVehicleMaintenanceSummaryTool>();
        services.AddScoped<IAiTool, GetOverdueInvoicesTool>();
        services.AddScoped<IAiTool, GetTripSummaryTool>();
        services.AddScoped<IAiTool, GetVehicleUtilizationSummaryTool>();
        // Batch 1 — revenue / fuel usage / driver performance
        services.AddScoped<IAiTool, GetRevenueAnalyticsTool>();
        services.AddScoped<IAiTool, GetTopCustomersByRevenueTool>();
        services.AddScoped<IAiTool, GetSalesTrendComparisonTool>();
        services.AddScoped<IAiTool, GetFuelUsageTopVehicleTool>();
        services.AddScoped<IAiTool, GetBestDriverPerformanceTool>();
        // Batch 2 — cost/km / overspeed+geofence (trip/util/maintenance tools extended in-place)
        services.AddScoped<IAiTool, GetCostPerKilometerTool>();
        services.AddScoped<IAiTool, GetOverspeedGeofenceSummaryTool>();
        // Batch 3 — idle / SOS / expenses / tenant compare / peak hours
        services.AddScoped<IAiTool, GetIdleTimeReportTool>();
        services.AddScoped<IAiTool, GetSosEventsSummaryTool>();
        services.AddScoped<IAiTool, GetExpenseTrackingTool>();
        services.AddScoped<IAiTool, GetTenantComparisonTool>();
        services.AddScoped<IAiTool, GetPeakHoursAnalysisTool>();
        // Phase 3 — Predictive Intelligence (rules/stats; distinct names from Batch reporting)
        services.AddScoped<IAiTool, GetMaintenanceRiskForecastTool>();
        services.AddScoped<IAiTool, GetTripDelayRiskTool>();
        services.AddScoped<IAiTool, GetFuelAnomalyInvestigationTool>();
        // Platform subscription / entitlement modules (not MCP list_modules)
        services.AddScoped<IAiTool, GetTenantSubscriptionModulesTool>();
        services.AddScoped<IAiTool, GetTenantCompanyImageTool>();
        services.AddScoped<IAiToolEngine, AiToolEngine>();
        services.AddScoped<IAiAssistantGateway, SheikhTravelSystem.Infrastructure.Services.Ai.AiAssistantGateway>();

        // SheikhGo MCP bridge (opt-in; ADR-AI-001 allowlisted reporting tools only)
        services.Configure<SheikhTravelSystem.Application.Common.AiMcpBridgeOptions>(
            configuration.GetSection(SheikhTravelSystem.Application.Common.AiMcpBridgeOptions.SectionName));
        services.Configure<SheikhTravelSystem.Application.Common.AiConversationContextOptions>(
            configuration.GetSection(SheikhTravelSystem.Application.Common.AiConversationContextOptions.SectionName));
        services.AddSingleton<SheikhTravelSystem.Infrastructure.Services.Ai.Mcp.SheikhGoMcpStdioClient>();
        // Scoped: bridge filters elevated Logs/Audit tools via ICurrentUserService (Phase 3).
        services.AddScoped<IMcpExecutionAmbient, SheikhTravelSystem.Infrastructure.Services.Ai.Mcp.McpExecutionAmbient>();
        services.AddScoped<IMcpToolExecutionLogger, SheikhTravelSystem.Infrastructure.Services.Ai.Mcp.McpToolExecutionLogger>();
        services.AddScoped<IAiVehicleResolver, SheikhTravelSystem.Infrastructure.Services.Ai.Mcp.AiVehicleResolver>();
        // Backend GPS tools the model can call next to the MCP tools, plus the per-turn answer cards.
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiTurnVehicleTracker>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiTurnSuggestedPrompts>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiTurnGuidedFlow>();
        services.AddScoped<IAiGuidedTurn>(sp =>
            sp.GetRequiredService<SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiTurnGuidedFlow>());
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiFleetSnapshot>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiToolClock>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiPlaceSearch>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.ResolveVehicleTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.VehicleAlertsTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.VehicleStopsTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.DeviceHealthTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.VehicleDaySummaryTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.NearestVehiclesTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.RegisterTrackerTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.OnboardingListCompaniesTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.OnboardingListVehiclesTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.OnboardingCreateVehicleTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.OnboardingListDriversTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.OnboardingCreateDriverTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.OnboardingTrackerStatusTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.GuardianSecurityOverviewTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.GuardianActiveAlertsTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.GuardianTheftIncidentsTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.CargoSummaryTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.CargoImportersTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.CargoShipmentsTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.CargoDemurrageTool>();
        services.AddScoped<IAiCallableTool, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.CargoFollowUpsTool>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiCallableToolRouter>();
        services.AddScoped<IAiAnswerCards, SheikhTravelSystem.Infrastructure.Services.Ai.Tools.AiAnswerCardBuilder>();
        services.AddScoped<ISheikhGoMcpBridge, SheikhTravelSystem.Infrastructure.Services.Ai.Mcp.SheikhGoMcpBridge>();
        services.AddScoped<IMcpDatabaseRecordRouter, SheikhTravelSystem.Infrastructure.Services.Ai.Mcp.McpDatabaseRecordRouter>();
        services.AddScoped<IAiMcpToolCallingLoop, SheikhTravelSystem.Infrastructure.Services.Ai.AiMcpToolCallingLoop>();
        // Phase 7 — conversation memory + three-layer context (RAG deferred)
        services.AddScoped<IAiConversationMemoryService,
            SheikhTravelSystem.Infrastructure.Services.Ai.Conversation.AiConversationMemoryService>();
        services.AddScoped<IAiTurnPreferences, SheikhTravelSystem.Infrastructure.Services.Ai.AiTurnPreferences>();
        services.AddScoped<IAiConversationContextBuilder,
            SheikhTravelSystem.Infrastructure.Services.Ai.Conversation.AiConversationContextBuilder>();
        services.AddSingleton<IAiRagRetriever,
            SheikhTravelSystem.Infrastructure.Services.Ai.Conversation.DeferredAiRagRetriever>();

        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Providers.OllamaAiProvider>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Ai.Providers.DeepInfraAiProvider>();
        services.AddScoped<IAiProviderResolver,
            SheikhTravelSystem.Infrastructure.Services.Ai.Providers.AiProviderResolver>();
        services.AddScoped<IAiChatGateway, SheikhTravelSystem.Infrastructure.Services.Ai.AiChatGateway>();
        services.AddHttpClient(SheikhTravelSystem.Infrastructure.Services.Ai.Providers.OllamaAiProvider.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(120);
        });
        services.AddHttpClient(SheikhTravelSystem.Infrastructure.Services.Ai.Providers.DeepInfraAiProvider.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(120);
        });
        services.AddScoped<IEscalationService, SheikhTravelSystem.Infrastructure.Services.Ai.EscalationService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Ai.EscalationHostedService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Ai.AiJobsHostedService>();

        services.AddScoped<ISmsOtpService, ConsoleSmsOtpService>();
        services.AddScoped<PaymentGatewayPaymentRecorder>();
        services.AddScoped<IPaymentGatewayProvider, StripePaymentGatewayService>();
        services.AddScoped<IPaymentGatewayProvider, JazzCashPaymentGatewayService>();
        services.AddScoped<IPaymentGatewayProvider, EasyPaisaPaymentGatewayService>();
        services.AddScoped<IPaymentGatewayService, ConfiguredPaymentGatewayService>();
        // Subscription Management: one stored status per tenant, changed by the hourly lifecycle
        // engine or by an audited platform command. Replaces the daily billing job.
        services.Configure<SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionManagementOptions>(
            configuration.GetSection(SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionManagementOptions.Section));
        services.AddScoped<SheikhTravelSystem.Infrastructure.Persistence.Repositories.SubscriptionRepository>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionRepository>(
            sp => sp.GetRequiredService<SheikhTravelSystem.Infrastructure.Persistence.Repositories.SubscriptionRepository>());
        services.AddScoped<SheikhTravelSystem.Application.Features.Subscriptions.IEntitlementService,
            SheikhTravelSystem.Infrastructure.Services.Subscriptions.EntitlementService>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionModuleSync,
            SheikhTravelSystem.Infrastructure.Services.Subscriptions.SubscriptionModuleSync>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionNotifier,
            SheikhTravelSystem.Infrastructure.Services.Subscriptions.SubscriptionNotifier>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionRequestContext,
            SheikhTravelSystem.Infrastructure.Authentication.SubscriptionRequestContext>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionOperations>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionModuleChoice>();
        services.AddScoped<SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionLifecycle>(sp =>
            sp.GetRequiredService<SheikhTravelSystem.Infrastructure.Services.Subscriptions.SubscriptionLifecycleRunner>());
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Subscriptions.ISubscriptionTraccarSync,
            SheikhTravelSystem.Infrastructure.Services.Subscriptions.SubscriptionTraccarSync>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Subscriptions.SubscriptionLifecycleRunner>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Subscriptions.SubscriptionLifecycleHostedService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Subscriptions.SubscriptionOutboxDispatcher>();
        services.AddHostedService<ComplianceReminderHostedService>();
        services.AddHostedService<AssignmentActivationHostedService>();
        services.AddHostedService<MaintenanceAlertHostedService>();
        services.AddHostedService<PredictiveMaintenanceDriverNotifyHostedService>();
        services.Configure<SheikhTravelSystem.Application.Common.DriverVerificationOptions>(
            configuration.GetSection(SheikhTravelSystem.Application.Common.DriverVerificationOptions.SectionName));
        services.AddHttpClient(SheikhTravelSystem.Infrastructure.Services.Drivers.NadraCnicVerificationClient.HttpClientName);
        services.AddHttpClient(SheikhTravelSystem.Infrastructure.Services.Drivers.UaeKycBackgroundScreeningClient.HttpClientName);
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Drivers.NadraCnicVerificationClient>();
        services.AddScoped<SheikhTravelSystem.Infrastructure.Services.Drivers.UaeKycBackgroundScreeningClient>();
        services.AddScoped<IDriverVerificationOrchestrator, SheikhTravelSystem.Infrastructure.Services.Drivers.DriverVerificationOrchestrator>();
        services.AddHostedService<DriverVerificationExpiryHostedService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.SmartOperations.SmartOperationsHostedService>();
        services.AddHostedService<GpsFleetStatusSnapshotHostedService>();
        services.AddHostedService<GpsDailyRollupHostedService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Gps.GpsAutoTripHostedService>();
        services.AddHostedService<GpsOfflineDetectionHostedService>();
        services.AddHostedService<GeofenceRuleMonitorHostedService>();
        services.AddHostedService<FatigueEscalationHostedService>();
        services.AddHostedService<GpsCommandRetryHostedService>();
        services.AddHostedService<GpsCommandArmingHostedService>();
        services.Configure<GpsSettings>(configuration.GetSection(GpsSettings.SectionName));
        services.Configure<FatigueDetectionSettings>(configuration.GetSection(FatigueDetectionSettings.SectionName));
        services.Configure<OcrOptions>(configuration.GetSection(OcrOptions.SectionName));
        services.Configure<FileStorageOptions>(configuration.GetSection(FileStorageOptions.SectionName));
        services.Configure<TravelDocumentStorageOptions>(configuration.GetSection(TravelDocumentStorageOptions.SectionName));
        services.Configure<TranslatorOptions>(configuration.GetSection(TranslatorOptions.SectionName));
        services.AddHttpClient("PaddleOcr");
        services.AddHttpClient("AzureTranslator");
        services.AddSingleton<IUrduToEnglishTranslator, AzureUrduToEnglishTranslator>();
        services.AddScoped<PaddleOcrProvider>();
        services.AddScoped<AzureDocumentIntelligenceProvider>();
        services.AddScoped<IIdentityOcrService, HybridIdentityOcrService>();
        RegisterFileStorage(services, configuration);
        services.AddScoped<ILocationBroadcastService, LocationBroadcastService>();
        services.AddScoped<IReverseGeocodingService, NominatimReverseGeocodingService>();
        services.AddHttpContextAccessor();
        services.AddSignalR();

        // Traccar GPS integration
        services.Configure<TraccarOptions>(configuration.GetSection(TraccarOptions.SectionName));
        services.AddHttpClient<TraccarClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<TraccarOptions>>().Value;
            if (opts.TryGetBaseUri(out var baseUri))
                client.BaseAddress = baseUri;
            else if (opts.Enabled)
            {
                var logger = sp.GetRequiredService<ILogger<TraccarClient>>();
                logger.LogWarning(
                    "Traccar:Enabled is true but Traccar:BaseUrl is missing or invalid. " +
                    "Set Traccar:BaseUrl (e.g. http://20.174.1.230:8082) in user secrets or environment.");
            }

            if (!string.IsNullOrWhiteSpace(opts.Username))
            {
                var encoded = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{opts.Username}:{opts.Password}"));
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", encoded);
            }
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.Timeout = TimeSpan.FromSeconds(90);
        });
        // Trackers with a wrong clock (whole hours off) are corrected for every Traccar read.
        services.AddSingleton<ITrackerClockSkewRegistry, TrackerClockSkewRegistry>();
        services.AddTransient<ITraccarClient>(sp => new ClockSkewCorrectingTraccarClient(
            sp.GetRequiredService<TraccarClient>(),
            sp.GetRequiredService<ITrackerClockSkewRegistry>(),
            sp.GetRequiredService<ILogger<ClockSkewCorrectingTraccarClient>>()));
        services.AddHostedService<TraccarSyncService>();
        services.AddSingleton<ITraccarSyncState, TraccarSyncState>();
        // Singleton: FixTime watermark (_lastIngested) must survive each scoped poll tick.
        services.AddSingleton<ITraccarSyncOrchestrator, TraccarSyncOrchestrator>();
        services.AddScoped<ITrackerRegistrationService, TrackerRegistrationService>();

        // Stage 16 — GPS Device Control Center
        services.AddScoped<IGpsControlCenterService, GpsControlCenterService>();
        services.AddScoped<IGpsCommandTranslator, GpsCommandTranslator>();
        services.AddScoped<IGpsTransportRouter, GpsTransportRouter>();
        services.AddScoped<IGpsTransportProvider, TraccarGpsTransportProvider>();
        services.AddScoped<IGpsTransportProvider, SmsGpsTransportProvider>();
        services.AddScoped<IGpsTransportProvider, SimulatorGpsTransportProvider>();
        services.AddScoped<IGpsTransportProvider>(_ => new StubGpsTransportProvider("Tcp"));
        services.AddScoped<IGpsTransportProvider>(_ => new StubGpsTransportProvider("Mqtt"));
        services.AddScoped<IGpsTransportProvider>(_ => new StubGpsTransportProvider("Http"));
        services.AddScoped<IGpsTransportProvider>(_ => new StubGpsTransportProvider("Bluetooth"));
        services.AddScoped<IGpsTransportProvider>(_ => new StubGpsTransportProvider("Serial"));
        services.AddScoped<IGpsCommandResultParser, StatusGpsCommandResultParser>();
        services.AddScoped<IGpsCommandResultParser, VersionGpsCommandResultParser>();
        services.AddScoped<IGpsCommandResultParser, IccidGpsCommandResultParser>();
        services.AddScoped<IGpsCommandResultParser, ImsiGpsCommandResultParser>();
        services.AddScoped<IGpsCommandResultParser, ParamGpsCommandResultParser>();
        services.AddScoped<IGpsCommandResultParser, SignalGpsCommandResultParser>();
        services.AddScoped<IGpsCommandResultParserRegistry, GpsCommandResultParserRegistry>();

        // Reverse-geocoding backfill for positions Traccar's own geocoder didn't resolve.
        services.Configure<GeocodingOptions>(configuration.GetSection(GeocodingOptions.SectionName));
        services.AddOptions<GoogleMapsOptions>()
            .Bind(configuration.GetSection(GoogleMapsOptions.SectionName))
            .PostConfigure<IOptions<GeocodingOptions>>((opts, geocoding) =>
                GoogleMapsApiHelper.ApplyGeocodingFallback(opts, geocoding.Value));
        services.Configure<RoadSpeedAlertOptions>(configuration.GetSection(RoadSpeedAlertOptions.SectionName));
        services.AddHttpClient("Nominatim", (sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<GeocodingOptions>>().Value;
            client.BaseAddress = new Uri(opts.BaseUrl);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                string.IsNullOrWhiteSpace(opts.UserAgent) ? "SheikhGoERP/1.0" : opts.UserAgent);
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddHttpClient("GoogleMaps", client =>
        {
            client.BaseAddress = new Uri("https://maps.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(12);
        });
        services.AddHttpClient("GoogleRoads", client =>
        {
            client.BaseAddress = new Uri("https://roads.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddHttpClient("GoogleRoutes", client =>
        {
            client.BaseAddress = new Uri("https://routes.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddHttpClient("GoogleRouteOptimization", client =>
        {
            client.BaseAddress = new Uri("https://routeoptimization.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddHttpClient("GooglePlaces", client =>
        {
            client.BaseAddress = new Uri("https://places.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<IGoogleRoutesService, GoogleRoutesService>();
        services.AddScoped<IGoogleRoadsService, GoogleRoadsService>();
        // Scoped (not singleton): depends on scoped IGoogleRoadsService; process memory cache is static.
        services.AddScoped<IRoadSpeedLimitLookup, SheikhTravelSystem.Infrastructure.Services.Gps.RoadSpeedLimitLookupService>();
        services.AddScoped<IRoadSpeedAlertEvaluator, SheikhTravelSystem.Infrastructure.Services.Gps.RoadSpeedAlertEvaluator>();
        services.AddScoped<IFuelStationStopEvaluator, SheikhTravelSystem.Infrastructure.Services.Gps.FuelStationStopEvaluator>();
        services.AddScoped<IFuelFraudVerifier, SheikhTravelSystem.Infrastructure.Services.Gps.FuelFraudVerifier>();
        services.AddScoped<IFuelFraudRepository, FuelFraudRepository>();
        services.AddScoped<SheikhTravelSystem.Application.Features.FuelManagement.Services.IFuelCalibrationService, SheikhTravelSystem.Infrastructure.Services.Fuel.FuelCalibrationService>();
        services.AddScoped<SheikhTravelSystem.Application.Features.FuelManagement.Services.IFuelReadingProcessor, SheikhTravelSystem.Infrastructure.Services.Fuel.FuelReadingProcessor>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Fuel.FuelReadingProcessorHostedService>();
        services.AddScoped<SheikhTravelSystem.Application.Features.FuelManagement.Services.IFuelEventDetector, SheikhTravelSystem.Infrastructure.Services.Fuel.FuelEventDetectionService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Fuel.FuelEventDetectionHostedService>();
        services.AddScoped<SheikhTravelSystem.Application.Features.FuelManagement.Services.IFuelConsumptionRollup, SheikhTravelSystem.Infrastructure.Services.Fuel.FuelConsumptionRollupService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Fuel.FuelConsumptionRollupHostedService>();
        services.AddHostedService<SheikhTravelSystem.Infrastructure.Services.Fuel.FuelReadingPurgeHostedService>();
        services.AddScoped<IFleetAnomalyEvaluator, SheikhTravelSystem.Infrastructure.Services.Gps.FleetAnomalyEvaluator>();
        services.AddScoped<IGoogleTimeZoneService, GoogleTimeZoneService>();
        services.AddScoped<IGoogleStaticMapsService, GoogleStaticMapsService>();
        services.AddScoped<IGoogleStreetViewService, GoogleStreetViewService>();
        services.AddScoped<IGoogleRouteOptimizationService, GoogleRouteOptimizationService>();
        services.AddScoped<IGooglePlacesNearbyService, GooglePlacesNearbyService>();
        services.AddScoped<IGooglePlacesPhotoService, GooglePlacesPhotoService>();
        services.AddSingleton<GpsAddressBackfillHostedService>();
        services.AddSingleton<IGpsAddressBackfillQueue>(sp => sp.GetRequiredService<GpsAddressBackfillHostedService>());
        services.AddHostedService(sp => sp.GetRequiredService<GpsAddressBackfillHostedService>());
        // Places a History replay could not name from the cache, looked up after the response.
        services.AddSingleton<GpsAddressLookupHostedService>();
        services.AddSingleton<IGpsAddressLookupQueue>(sp => sp.GetRequiredService<GpsAddressLookupHostedService>());
        services.AddHostedService(sp => sp.GetRequiredService<GpsAddressLookupHostedService>());

        return services;
    }

    private static void RegisterFileStorage(IServiceCollection services, IConfiguration configuration)
    {
        var section = FileStorageOptions.SectionName;
        var provider = configuration.GetValue<string>($"{section}:Provider") ?? "Azure";
        var azureConnection = configuration.GetValue<string>($"{section}:AzureConnectionString")
            ?? Environment.GetEnvironmentVariable("AZURE_STORAGE_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("FileStorage__AzureConnectionString");

        if (string.Equals(provider, "Azure", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(azureConnection)
            && azureConnection != "__SET_IN_USER_SECRETS_OR_ENV__")
        {
            services.AddSingleton(_ => new BlobServiceClient(azureConnection));
            services.AddScoped<IFileStorageService, AzureBlobStorageService>();
            // Dedicated private container + short SAS for GPS playback coordinates (never public).
            services.AddScoped<IPlaybackCoordinateStorage, AzurePlaybackCoordinateStorage>();
            // TravelNexus passport/visa documents: own private container, streamed only via the API (no URLs).
            services.AddScoped<ITravelDocumentStorage, AzureTravelDocumentStorage>();
            return;
        }

        services.AddScoped<IFileStorageService, LocalFileStorageService>();
        services.AddScoped<IPlaybackCoordinateStorage, LocalPlaybackCoordinateStorage>();
        // Private local root outside the publicly served uploads folder.
        services.AddScoped<ITravelDocumentStorage, LocalTravelDocumentStorage>();
    }
}
