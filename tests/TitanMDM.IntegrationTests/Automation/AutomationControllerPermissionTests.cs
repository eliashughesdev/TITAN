using System.Reflection;

using TitanMDM.Api.Controllers;
using TitanMDM.Api.Security;
using TitanMDM.Application.Automation;

namespace TitanMDM.IntegrationTests.Automation;

public sealed class AutomationControllerPermissionTests
{
    [Theory]
    [InlineData(
        nameof(AutomationController.CreateEnterpriseRule),
        "permission:automation.rules.edit|automation.engine.edit")]
    [InlineData(
        nameof(AutomationController.UpdateEnterpriseRule),
        "permission:automation.rules.edit|automation.engine.edit")]
    [InlineData(
        nameof(AutomationController.Simulate),
        "permission:automation.simulation.edit|automation.engine.edit")]
    [InlineData(
        nameof(AutomationController.RetryExecution),
        "permission:automation.execution.edit|automation.engine.edit")]
    [InlineData(
        nameof(AutomationController.Dashboard),
        "permission:automation.rules.view|automation.rules.edit|automation.engine.edit")]
    [InlineData(
        nameof(AutomationController.DeleteSchedule),
        "permission:automation.rules.delete|automation.engine.edit")]
    public void EnterpriseEndpointRequiresExpectedPermission(
        string methodName,
        string expectedPolicy)
    {
        var method = typeof(AutomationController)
            .GetMethod(methodName)
            ?? throw new InvalidOperationException(
                $"Method '{methodName}' was not found.");

        var attribute = method.GetCustomAttribute<
            RequireAnyPermissionAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(expectedPolicy, attribute.Policy);
    }

    [Theory]
    [InlineData(nameof(
        IAutomationPlatformService.CreateEnterpriseRuleAsync))]
    [InlineData(nameof(
        IAutomationPlatformService.UpdateEnterpriseRuleAsync))]
    public void EnterpriseMutationReturnsEnterpriseContract(
        string methodName)
    {
        var method = typeof(IAutomationPlatformService)
            .GetMethod(methodName)
            ?? throw new InvalidOperationException(
                $"Method '{methodName}' was not found.");

        Assert.Equal(
            typeof(Task<AutomationEnterpriseRuleDto>),
            method.ReturnType);
    }
}
