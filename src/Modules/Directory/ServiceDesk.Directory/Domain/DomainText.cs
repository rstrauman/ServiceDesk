namespace ServiceDesk.Directory.Domain;

internal static class DomainText
{
    /// <summary>Trims <paramref name="value"/> and checks it is present and at most <paramref name="maxLength"/> characters.</summary>
    public static string Required(string? value, int maxLength, string parameterName)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ArgumentException("A value is required.", parameterName);
        }

        return trimmed.Length <= maxLength
            ? trimmed
            : throw new ArgumentException($"At most {maxLength} characters are allowed.", parameterName);
    }

    /// <summary>Trims <paramref name="value"/>; blank becomes <see langword="null"/>.</summary>
    public static string? Optional(string? value, int maxLength, string parameterName) =>
        string.IsNullOrWhiteSpace(value) ? null : Required(value, maxLength, parameterName);
}
