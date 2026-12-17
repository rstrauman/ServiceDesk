using NetArchTest.Rules;

namespace ServiceDesk.ArchitectureTests;

/// <summary>Module contracts are plain .NET types (B-013 AC 2: the auth-email contract is EF-free; ARCHITECTURE §2.2).</summary>
public sealed class ContractsTests
{
    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Module_Contracts_DoNotDependOnEfCoreOrSqlClientOrMailKit(string module)
    {
        var result = Types.InAssembly(Modules.All[module])
            .That().ResideInNamespace(Modules.ContractsNamespace(module))
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.Data.SqlClient", "MailKit", "MimeKit")
            .GetResult();

        Assert.True(result.IsSuccessful, $"{module} contracts must be persistence- and transport-free. Failing types: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Notifications_exposes_the_auth_email_contract_and_renderer_only()
    {
        var contracts = Modules.All["Notifications"].GetExportedTypes()
            .Where(t => Modules.IsInNamespace(t, Modules.ContractsNamespace("Notifications")))
            .Select(t => t.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["AuthEmail", "AuthEmailKind", "EmailTemplate", "IAuthEmailSender", "RenderedEmail"], contracts);
    }
}
