using System.Net;
using System.Text.Json;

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

    [Fact]
    public async Task OpenApi_integers_are_integer_only_and_problems_carry_code_traceId_and_errors()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        Assert.Equal(["null", "integer"], Types(schemas.GetProperty("CurrentUser").GetProperty("properties").GetProperty("organizationId")));
        Assert.Equal(["integer"], Types(schemas.GetProperty("CurrentUserTeam").GetProperty("properties").GetProperty("id")));

        var problem = schemas.GetProperty("ProblemDetails");
        var properties = problem.GetProperty("properties");
        Assert.Equal(["string"], Types(properties.GetProperty("code")));
        Assert.Equal(["string"], Types(properties.GetProperty("traceId")));
        var errors = properties.GetProperty("errors");
        Assert.Equal(["object"], Types(errors));
        Assert.Equal(["array"], Types(errors.GetProperty("additionalProperties")));
        Assert.Equal(["string"], Types(errors.GetProperty("additionalProperties").GetProperty("items")));
        Assert.Equal(["code", "traceId"], problem.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Order(StringComparer.Ordinal));
    }

    private static string[] Types(JsonElement schema)
    {
        var type = schema.GetProperty("type");
        return type.ValueKind == JsonValueKind.Array ? [.. type.EnumerateArray().Select(t => t.GetString()!)] : [type.GetString()!];
    }
}
