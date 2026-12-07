using Xunit;
using static LabFlow.Tests.Architecture.ArchitectureRules;

namespace LabFlow.Tests.Architecture;

/// <summary>Rregullat e shtresave L1–L4 (DDD 3.4, SAD 2.3).</summary>
public class LayerRulesTests
{
    [Fact]
    public void L1_Domain_does_not_depend_on_outer_layers_or_technology()
    {
        var r = NoDependency(DomainAssembly, "LabFlow.Domain",
            "LabFlow.Application", "LabFlow.Infrastructure", "LabFlow.Api",
            "Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql");
        Assert.True(r.IsSuccessful, Describe(r));
    }

    [Fact]
    public void L2_Application_does_not_depend_on_Infrastructure_Api_or_EF()
    {
        var r = NoDependency(ApplicationAssembly, "LabFlow.Application",
            "LabFlow.Infrastructure", "LabFlow.Api", "Microsoft.EntityFrameworkCore", "Npgsql");
        Assert.True(r.IsSuccessful, Describe(r));
    }

    [Fact]
    public void L3_Infrastructure_does_not_depend_on_Api()
    {
        var r = NoDependency(InfrastructureAssembly, "LabFlow.Infrastructure", "LabFlow.Api");
        Assert.True(r.IsSuccessful, Describe(r));
    }

    [Fact]
    public void L4_Controllers_do_not_depend_on_Infrastructure()
    {
        var r = NoDependency(ApiAssembly, "LabFlow.Api.Controllers", "LabFlow.Infrastructure");
        Assert.True(r.IsSuccessful, Describe(r));
    }

    // Kontroll shtesë, i pavarur nga NetArchTest: referencat e projekteve në metadata.
    [Fact]
    public void Project_references_follow_the_dependency_rules()
    {
        Assert.Empty(LabFlowReferences(DomainAssembly));
        Assert.DoesNotContain("LabFlow.Infrastructure", LabFlowReferences(ApplicationAssembly));
        Assert.DoesNotContain("LabFlow.Api", LabFlowReferences(ApplicationAssembly));
        Assert.DoesNotContain("LabFlow.Api", LabFlowReferences(InfrastructureAssembly));
    }
}
