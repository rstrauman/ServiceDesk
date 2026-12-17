using System.Reflection;
using NetArchTest.Rules;

namespace ServiceDesk.ArchitectureTests;

/// <summary>Enforces module boundaries and layering (D-021, ARCHITECTURE §2.1 – §2.3).</summary>
public sealed class ModuleBoundaryTests
{
    // (a) A module may use another module only through that module's Contracts namespace.
    [Theory]
    [MemberData(nameof(Modules.Pairs), MemberType = typeof(Modules))]
    public void Module_DependsOnOtherModule_OnlyThroughContracts(string module, string other)
    {
        var otherContracts = Modules.ContractsNamespace(other);
        var forbidden = Modules.All[other].GetTypes()
            .Where(t => !Modules.IsInNamespace(t, otherContracts))
            .Where(t => !Modules.IsSharedCompilerGenerated(t))
            .Select(t => t.FullName!)
            .ToArray();

        var result = Types.InAssembly(Modules.All[module])
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        AssertSuccess(result, $"{module} must use {other} only through {otherContracts}");
    }

    // (b) SharedKernel depends on no module and not on the Host.
    [Fact]
    public void SharedKernel_DoesNotDependOnModulesOrHost()
    {
        string[] forbidden = [.. Modules.All.Values.Append(Modules.Host).Select(a => a.GetName().Name!)];

        AssertNoAssemblyReference(Modules.SharedKernel, forbidden);
    }

    // (c) Modules do not depend on the Host.
    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Module_DoesNotDependOnHost(string module) =>
        AssertNoAssemblyReference(Modules.All[module], [Modules.Host.GetName().Name!]);

    // (d) Inside a module: Domain <- Application <- Endpoints; Infrastructure implements Application.
    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Domain_DoesNotDependOnOuterLayers(string module) =>
        AssertLayer(module, "Domain", "Application", "Infrastructure", "Endpoints");

    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Application_DoesNotDependOnInfrastructureOrEndpoints(string module) =>
        AssertLayer(module, "Application", "Infrastructure", "Endpoints");

    // (e) Only Contracts types and the <Name>Module class are public.
    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Module_PublicTypes_AreContractsOrModuleClass(string module)
    {
        var root = Modules.RootNamespace(module);
        var offenders = Modules.All[module].GetExportedTypes()
            .Where(t => !Modules.IsInNamespace(t, Modules.ContractsNamespace(module)))
            .Where(t => t.FullName != $"{root}.{module}Module")
            .Select(t => t.FullName)
            .ToList();

        Assert.True(offenders.Count == 0, $"Public types outside Contracts in {module}: {string.Join(", ", offenders)}");
    }

    private static void AssertLayer(string module, string layer, params string[] outer)
    {
        var root = Modules.RootNamespace(module);
        var result = Types.InAssembly(Modules.All[module])
            .That().ResideInNamespace($"{root}.{layer}")
            .ShouldNot().HaveDependencyOnAny([.. outer.Select(o => $"{root}.{o}")])
            .GetResult();

        AssertSuccess(result, $"{module}.{layer} must not depend on {string.Join("/", outer)}");
    }

    private static void AssertNoAssemblyReference(Assembly assembly, string[] forbidden)
    {
        var offenders = assembly.GetReferencedAssemblies()
            .Select(r => r.Name)
            .Where(forbidden.Contains)
            .ToList();

        Assert.True(offenders.Count == 0, $"{assembly.GetName().Name} references {string.Join(", ", offenders)}");
    }

    private static void AssertSuccess(NetArchTest.Rules.TestResult result, string rule) =>
        Assert.True(result.IsSuccessful, $"{rule}. Failing types: {string.Join(", ", result.FailingTypeNames ?? [])}");
}
