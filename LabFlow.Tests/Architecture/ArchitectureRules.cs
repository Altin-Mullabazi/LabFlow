using System.Reflection;
using NetArchTest.Rules;

namespace LabFlow.Tests.Architecture;

/// <summary>
/// Ndihmës për rregullat e varësisë (DDD 3.4). Një rregull thotë: tipet në <c>fromNamespace</c>
/// nuk varen nga asnjë prej <c>forbidden</c>.
/// </summary>
internal static class ArchitectureRules
{
    public static readonly Assembly DomainAssembly = typeof(LabFlow.Domain.AssemblyReference).Assembly;
    public static readonly Assembly ApplicationAssembly = typeof(LabFlow.Application.AssemblyReference).Assembly;
    public static readonly Assembly InfrastructureAssembly = typeof(LabFlow.Infrastructure.AssemblyReference).Assembly;
    public static readonly Assembly ApiAssembly = typeof(LabFlow.Api.AssemblyReference).Assembly;

    public static TestResult NoDependency(Assembly assembly, string fromNamespace, params string[] forbidden) =>
        Types.InAssembly(assembly)
            .That().ResideInNamespace(fromNamespace)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

    public static string Describe(TestResult result) =>
        result.FailingTypeNames is null
            ? "ok"
            : "Shkelje nga: " + string.Join(", ", result.FailingTypeNames);

    public static IEnumerable<string> LabFlowReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(n => n.StartsWith("LabFlow", StringComparison.Ordinal))
            .OrderBy(n => n);
}
