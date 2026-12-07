using Xunit;
using static LabFlow.Tests.Architecture.ArchitectureRules;

namespace LabFlow.Tests.Architecture;

/// <summary>
/// Rregullat e moduleve M1–M8 (DDD 3.4). M1 = PatientPortal, M2 = LabProcessing.
/// Rregullat M7 dhe M9–M12 kërkojnë tipe konkrete (queries, handlers, ngjarje) dhe shtohen kur ato krijohen.
/// </summary>
public class ModuleRulesTests
{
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
    public void M8_Shared_kernel_does_not_depend_on_any_module()
    {
        var a = NoDependency(DomainAssembly, "LabFlow.Domain.Shared", DomPP, DomLP);
        var b = NoDependency(ApplicationAssembly, "LabFlow.Application.Shared", AppPP, AppLP, DomPP, DomLP);
        Assert.True(a.IsSuccessful, Describe(a));
        Assert.True(b.IsSuccessful, Describe(b));
    }
}
