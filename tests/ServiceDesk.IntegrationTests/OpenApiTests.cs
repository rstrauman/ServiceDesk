using System.Net;

namespace ServiceDesk.IntegrationTests;

public sealed class OpenApiTests(ServiceDeskFactory factory) : IClassFixture<ServiceDeskFactory>
{
    [Fact]
    public async Task GetOpenApiDocument_Development_Returns200()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
