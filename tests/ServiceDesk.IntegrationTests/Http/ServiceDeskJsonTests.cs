using System.Text.Json;
using ServiceDesk.Host.Http;

namespace ServiceDesk.IntegrationTests.Http;

/// <summary>Unit tests for the API JSON conventions (API_CONTRACTS §1.1).</summary>
public sealed class ServiceDeskJsonTests
{
    private static readonly JsonSerializerOptions _options = Create();

    private sealed record Payload(string? OptionalText, SampleStatus Status, DateTimeOffset? At, DateTime? Stamp);

    [Fact]
    public void Serialize_Object_UsesCamelCaseNamesAndWritesNulls() =>
        Assert.Equal(
            """{"optionalText":null,"status":"onRequester","at":null,"stamp":null}""",
            JsonSerializer.Serialize(new Payload(null, SampleStatus.OnRequester, null, null), _options));

    [Theory]
    [InlineData(SampleStatus.InProgress, "\"inProgress\"")]
    [InlineData(SampleStatus.OnRequester, "\"onRequester\"")]
    public void Serialize_Enum_WritesCamelCaseString(SampleStatus status, string expected) =>
        Assert.Equal(expected, JsonSerializer.Serialize(status, _options));

    [Fact]
    public void Deserialize_NumberAsString_IsRejected() =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<int>("\"5\"", _options));

    [Fact]
    public void Deserialize_EnumAsInteger_IsRejected() =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SampleStatus>("1", _options));

    [Fact]
    public void Serialize_DateTimeOffsetWithOffset_WritesUtcWithZAndMilliseconds()
    {
        var value = new DateTimeOffset(2026, 12, 13, 11, 15, 0, TimeSpan.FromHours(2));

        Assert.Equal("\"2026-12-13T09:15:00.000Z\"", JsonSerializer.Serialize(value, _options));
    }

    [Fact]
    public void Serialize_DateTimeOffsetWithSubMillisecondTicks_TruncatesToMilliseconds()
    {
        var value = new DateTimeOffset(2026, 12, 13, 9, 15, 0, 123, TimeSpan.Zero).AddTicks(9999);

        Assert.Equal("\"2026-12-13T09:15:00.123Z\"", JsonSerializer.Serialize(value, _options));
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Serialize_DateTimeUtcOrUnspecified_WritesAsUtc(DateTimeKind kind)
    {
        var value = new DateTime(2026, 12, 13, 9, 15, 0, 7, kind);

        Assert.Equal("\"2026-12-13T09:15:00.007Z\"", JsonSerializer.Serialize(value, _options));
    }

    [Fact]
    public void Serialize_DateTimeLocal_ConvertsToUtc()
    {
        var utc = new DateTime(2026, 12, 13, 9, 15, 0, DateTimeKind.Utc);

        Assert.Equal("\"2026-12-13T09:15:00.000Z\"", JsonSerializer.Serialize(utc.ToLocalTime(), _options));
    }

    [Fact]
    public void Deserialize_Timestamps_ReturnUtc()
    {
        var payload = JsonSerializer.Deserialize<Payload>(
            """{"optionalText":"x","status":"inProgress","at":"2026-12-13T10:15:00.000+01:00","stamp":"2026-12-13T09:15:00.000Z"}""",
            _options)!;

        Assert.Equal(TimeSpan.Zero, payload.At!.Value.Offset);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 9, 15, 0, TimeSpan.Zero), payload.At);
        Assert.Equal(DateTimeKind.Utc, payload.Stamp!.Value.Kind);
        Assert.Equal(new DateTime(2026, 12, 13, 9, 15, 0, DateTimeKind.Utc), payload.Stamp);
    }

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        ServiceDeskJson.Apply(options);
        return options;
    }
}
