using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.IntegrationTests;

/// <summary>
/// Program keeps the Data Protection key ring in <c>identity.DataProtectionKeys</c> (D-050). Test hosts without a
/// test database would read, and create keys in, whatever <c>ConnectionStrings:ServiceDesk</c> points at, the
/// developer's database included (TESTING §3: tests never touch it). They keep their keys in memory instead. The
/// sign-in tests run on a test database and keep the real store.
/// </summary>
internal static class TestDataProtection
{
    public static IWebHostBuilder UseInMemoryDataProtectionKeys(this IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
            services.PostConfigure<KeyManagementOptions>(o => o.XmlRepository = new InMemoryXmlRepository()));

    private sealed class InMemoryXmlRepository : IXmlRepository
    {
        private readonly Lock _lock = new();
        private readonly List<XElement> _elements = [];

        public IReadOnlyCollection<XElement> GetAllElements()
        {
            lock (_lock)
            {
                return [.. _elements.Select(e => new XElement(e))];
            }
        }

        public void StoreElement(XElement element, string friendlyName)
        {
            lock (_lock)
            {
                _elements.Add(new XElement(element));
            }
        }
    }
}
