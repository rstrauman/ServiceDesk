using System.Reflection;
using System.Runtime.CompilerServices;

namespace ServiceDesk.ArchitectureTests;

/// <summary>The module registry for architecture tests. Adding a module is one line here.</summary>
internal static class Modules
{
    public static readonly IReadOnlyDictionary<string, Assembly> All = new Dictionary<string, Assembly>
    {
        ["Identity"] = typeof(Identity.IdentityModule).Assembly,
        ["Directory"] = typeof(Directory.DirectoryModule).Assembly,
        ["Ticketing"] = typeof(Ticketing.TicketingModule).Assembly,
        ["Configuration"] = typeof(Configuration.ConfigurationModule).Assembly,
        ["Notifications"] = typeof(Notifications.NotificationsModule).Assembly,
    };

    public static readonly Assembly SharedKernel = Assembly.Load(new AssemblyName("ServiceDesk.SharedKernel"));

    public static readonly Assembly Host = typeof(Program).Assembly;

    public static TheoryData<string> Names => [.. All.Keys];

    public static TheoryData<string, string> Pairs =>
        [.. from a in All.Keys from b in All.Keys where a != b select (a, b)];

    public static string RootNamespace(string module) => $"ServiceDesk.{module}";

    public static string ContractsNamespace(string module) => $"{RootNamespace(module)}.Contracts";

    /// <summary>
    /// A namespace-less type the compiler emits into every assembly that needs it (e.g. <c>&lt;&gt;z__ReadOnlyList`1</c>
    /// for collection expressions), or a type nested in one (its <c>Enumerator</c>). The same name in two modules is not
    /// a dependency between them.
    /// </summary>
    public static bool IsSharedCompilerGenerated(Type type)
    {
        for (var t = type; t is not null; t = t.DeclaringType)
        {
            if (t.Namespace is null && t.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsInNamespace(Type type, string ns) =>
        type.Namespace == ns || (type.Namespace?.StartsWith(ns + ".", StringComparison.Ordinal) ?? false);
}
