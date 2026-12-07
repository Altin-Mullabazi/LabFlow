using System.Reflection;
using Xunit;
using static LabFlow.Tests.Architecture.ArchitectureRules;

// Tipe qëllimisht "të këqija" për testin kanari, në nën-namespace që të provohet edhe përputhja me prefiks (si te rregullat reale). Ndodhen vetëm në projektin e testeve.
namespace LabFlow.Tests.Architecture.Canary.ModuleB.Nested
{
    public class Target { }
}

namespace LabFlow.Tests.Architecture.Canary.ModuleA.Nested
{
    public class Violator
    {
        public LabFlow.Tests.Architecture.Canary.ModuleB.Nested.Target Dependency { get; } = new();
    }
}

namespace LabFlow.Tests.Architecture
{
    /// <summary>
    /// Pa kanarin, një rregull me emër namespace të gabuar do të kalonte gjithmonë pa kontrolluar asgjë.
    /// Ky test konfirmon që mekanizmi e zbulon një shkelje të njohur (DDD 3.4).
    /// </summary>
    public class CanaryTests
    {
        [Fact]
        public void The_rule_helper_detects_a_known_violation()
        {
            var r = NoDependency(
                Assembly.GetExecutingAssembly(),
                "LabFlow.Tests.Architecture.Canary.ModuleA",
                "LabFlow.Tests.Architecture.Canary.ModuleB");
            Assert.False(r.IsSuccessful);
        }
    }
}
