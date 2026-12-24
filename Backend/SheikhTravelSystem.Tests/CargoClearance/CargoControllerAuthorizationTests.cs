using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.API.Controllers.CargoClearance;
using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CargoControllerAuthorizationTests
{
    private static readonly Type[] Controllers =
    [
        typeof(CargoOperationsController),
        typeof(CargoShipmentsController),
        typeof(CargoCustomsController),
        typeof(CargoFinanceController)
    ];

    [Fact]
    public void DomainControllers_RequireAuthorizationModuleAndViewPermission()
    {
        foreach (var controller in Controllers)
        {
            Assert.NotEmpty(controller.GetCustomAttributes<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>());
            Assert.Contains(
                controller.GetCustomAttributes<RequireModuleAttribute>(),
                attribute => attribute.ModuleCode == TenantModuleCatalog.CargoClearanceModuleCode);
            Assert.Contains(
                controller.GetCustomAttributes<RequirePermissionAttribute>(),
                attribute => attribute.Policy == CargoClearancePermissions.View);
        }
    }

    [Fact]
    public void TransportController_RequiresAuthorizationModuleAndItsOwnViewPermission()
    {
        var controller = typeof(CargoTransportController);
        Assert.NotEmpty(controller.GetCustomAttributes<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>());
        Assert.Contains(controller.GetCustomAttributes<RequireModuleAttribute>(), a => a.ModuleCode == TenantModuleCatalog.CargoClearanceModuleCode);
        Assert.Equal([CargoTransportPermissions.View], controller.GetCustomAttributes<RequirePermissionAttribute>().Select(a => a.Policy));
    }

    [Fact]
    public void WriteActions_RequireAnActionLevelPermission()
    {
        var writeVerbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "POST",
            "PUT",
            "PATCH",
            "DELETE"
        };

        var actions = Controllers.Append(typeof(CargoTransportController))
            .SelectMany(controller => controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>()
                .Any(attribute => attribute.HttpMethods.Any(writeVerbs.Contains)))
            .ToArray();

        Assert.NotEmpty(actions);
        Assert.All(actions, action => Assert.NotEmpty(action.GetCustomAttributes<RequirePermissionAttribute>()));
    }

    [Theory]
    [InlineData(typeof(CargoOperationsController), nameof(CargoOperationsController.GetExchangeRates), CargoClearancePermissions.FinanceView)]
    [InlineData(typeof(CargoShipmentsController), nameof(CargoShipmentsController.GetDemurrageRecords), CargoClearancePermissions.FinanceView)]
    [InlineData(typeof(CargoShipmentsController), nameof(CargoShipmentsController.CreateDemurrageRecord), CargoClearancePermissions.FinanceManage)]
    public void FinancialActions_RequireFinancePermission(Type controller, string actionName, string permission)
    {
        var action = controller.GetMethod(actionName);

        Assert.NotNull(action);
        Assert.Contains(
            action!.GetCustomAttributes<RequirePermissionAttribute>(),
            attribute => attribute.Policy == permission);
    }
}
