using Xunit;
using static LabFlow.Tests.Architecture.ArchitectureRules;

namespace LabFlow.Tests.Architecture;

/// <summary>
/// Rregullat e moduleve M1–M9 dhe M11 (DDD 3.4). M1 = PatientPortal, M2 = LabProcessing.
/// Rregullat M10 dhe M12 shtohen kur krijohen tipet që ato kontrollojnë.
/// </summary>
public class ModuleRulesTests
{
    [Fact]
    public void M9_Event_handlers_live_only_in_a_Handlers_namespace()
    {
        var handlers = ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(LabFlow.Application.Shared.IEventHandler<>)))
            .ToList();
        var failing = handlers
            .Where(t => t.Namespace?.EndsWith(".Handlers", StringComparison.Ordinal) != true)
            .Select(t => t.FullName)
            .ToList();

        Assert.NotEmpty(handlers); // the rule is not vacuous: M1 has handlers
        Assert.True(failing.Count == 0, "Shkelje nga: " + string.Join(", ", failing));
    }

    [Fact]
    public void M11_Handlers_do_not_use_the_current_user()
    {
        var r = NoDependency(ApplicationAssembly, AppPP + ".Handlers", "LabFlow.Application.Shared.Auth.ICurrentUser");
        var b = NoDependency(ApplicationAssembly, AppLP + ".Handlers", "LabFlow.Application.Shared.Auth.ICurrentUser");
        Assert.True(r.IsSuccessful, Describe(r));
        Assert.True(b.IsSuccessful, Describe(b));
    }

    private const string DomPP = "LabFlow.Domain.PatientPortal";
    private const string DomLP = "LabFlow.Domain.LabProcessing";
    private const string AppPP = "LabFlow.Application.PatientPortal";
    private const string AppLP = "LabFlow.Application.LabProcessing";
    private const string InfPP = "LabFlow.Infrastructure.PatientPortal";
    private const string InfLP = "LabFlow.Infrastructure.LabProcessing";

    [Fact]
    public void M1_Domain_modules_do_not_know_each_other()
    {
        var a = NoDependency(DomainAssembly, DomPP, DomLP);
        var b = NoDependency(DomainAssembly, DomLP, DomPP);
        Assert.True(a.IsSuccessful, Describe(a));
        Assert.True(b.IsSuccessful, Describe(b));
    }

    [Fact]
    public void M2_PatientPortal_application_uses_LabProcessing_only_through_Queries_and_Events()
    {
        var r = NoDependency(ApplicationAssembly, AppPP,
            AppLP + ".Services", AppLP + ".Ports", AppLP + ".Dtos",
            DomLP + ".Entities", DomLP + ".Enums");
        Assert.True(r.IsSuccessful, Describe(r));
    }

    [Fact]
    public void M3_LabProcessing_application_uses_PatientPortal_only_through_Queries_and_Events()
    {
        var r = NoDependency(ApplicationAssembly, AppLP,
            AppPP + ".Services", AppPP + ".Ports", AppPP + ".Dtos", AppPP + ".Handlers", AppPP + ".Auth",
            DomPP + ".Entities", DomPP + ".ValueObjects", DomPP + ".Enums");
        Assert.True(r.IsSuccessful, Describe(r));
    }

    [Fact]
    public void M4_Infrastructure_modules_are_independent()
    {
        var a = NoDependency(InfrastructureAssembly, InfPP, InfLP);
        var b = NoDependency(InfrastructureAssembly, InfLP, InfPP);
        Assert.True(a.IsSuccessful, Describe(a));
        Assert.True(b.IsSuccessful, Describe(b));
    }

    [Fact]
    public void M5_Infrastructure_module_does_not_use_the_other_modules_application()
    {
        var a = NoDependency(InfrastructureAssembly, InfPP, AppLP);
        var b = NoDependency(InfrastructureAssembly, InfLP, AppPP);
        Assert.True(a.IsSuccessful, Describe(a));
        Assert.True(b.IsSuccessful, Describe(b));
    }

    [Fact]
    public void M6_Controllers_use_only_their_own_modules_services()
    {
        var a = NoDependency(ApiAssembly, "LabFlow.Api.Controllers.PatientPortal", AppLP);
        var b = NoDependency(ApiAssembly, "LabFlow.Api.Controllers.LabProcessing", AppPP);
        Assert.True(a.IsSuccessful, Describe(a));
        Assert.True(b.IsSuccessful, Describe(b));
    }

    [Fact]
    public void M7_Public_query_types_are_interfaces_or_Info_Item_Progress_contracts()
    {
        var queryTypes = ApplicationAssembly.GetExportedTypes()
            .Where(t => t.Namespace?.EndsWith(".Queries", StringComparison.Ordinal) == true)
            .ToList();

        var failing = queryTypes
            .Where(t => !t.IsInterface
                        && !t.Name.EndsWith("Info", StringComparison.Ordinal)
                        && !t.Name.EndsWith("Item", StringComparison.Ordinal)
                        && !t.Name.EndsWith("Progress", StringComparison.Ordinal))
            .Select(t => t.FullName)
            .ToList();

        Assert.NotEmpty(queryTypes); // the rule is not vacuous: M1 already offers queries
        Assert.True(failing.Count == 0, "Shkelje nga: " + string.Join(", ", failing));
    }

    [Fact]
    public void M8_Shared_kernel_does_not_depend_on_any_module()
    {
        var a = NoDependency(DomainAssembly, "LabFlow.Domain.Shared", DomPP, DomLP);
        var b = NoDependency(ApplicationAssembly, "LabFlow.Application.Shared", AppPP, AppLP, DomPP, DomLP);
        Assert.True(a.IsSuccessful, Describe(a));
        Assert.True(b.IsSuccessful, Describe(b));
    }
}
