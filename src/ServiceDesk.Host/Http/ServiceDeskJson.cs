using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ServiceDesk.Host.Http;

/// <summary>
/// API JSON conventions (API_CONTRACTS §1.1): camelCase, enums as camelCase strings, nulls written, UTC timestamps,
/// numbers only as JSON numbers.
/// </summary>
public static class ServiceDeskJson
{
    /// <summary>ISO 8601 UTC with exactly millisecond precision, e.g. <c>2026-12-13T09:15:00.000Z</c>.</summary>
    public const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public static void Apply(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.Never;

        // Numbers are JSON numbers: "5" is not accepted for an int, and OpenAPI types ints as integer only.
        options.NumberHandling = JsonNumberHandling.Strict;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.Converters.Add(new UtcDateTimeOffsetConverter());
        options.Converters.Add(new UtcDateTimeConverter());
    }

    private sealed class UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetDateTimeOffset().ToUniversalTime();

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture));
    }

    /// <summary>Values of kind <see cref="DateTimeKind.Unspecified"/> are UTC by convention (DATABASE §1).</summary>
    private sealed class UtcDateTimeConverter : JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            ToUtc(reader.GetDateTime());

        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
            writer.WriteStringValue(ToUtc(value).ToString(TimestampFormat, CultureInfo.InvariantCulture));

        private static DateTime ToUtc(DateTime value) => value.Kind switch
        {
            DateTimeKind.Local => value.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            _ => value,
        };
    }
}
