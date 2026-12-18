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

    [Fact]
    public void S1_an_auth_email_cannot_opt_out_of_being_a_secret()
    {
        var authEmail = Modules.All["Notifications"].GetType("ServiceDesk.Notifications.Contracts.AuthEmail", throwOnError: true)!;

        Assert.Equal(
            ["HtmlBody", "Kind", "Subject", "TextBody", "ToAddress"],
            authEmail.GetProperties().Select(p => p.Name).Where(n => n != "EqualityContract").Order(StringComparer.Ordinal));
        Assert.All(
            authEmail.GetConstructors().SelectMany(c => c.GetParameters()).Concat(authEmail.GetMethod("From")!.GetParameters()),
            p => Assert.NotEqual(typeof(bool), p.ParameterType));
    }
}
