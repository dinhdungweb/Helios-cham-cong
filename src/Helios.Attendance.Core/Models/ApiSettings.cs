namespace Helios.Attendance.Core.Models;

public sealed class ApiSettings
{
    public string ApiUrl { get; init; } = string.Empty;

    public string ApiToken { get; init; } = string.Empty;

    public string OneOfficeKey { get; init; } = string.Empty;

    public int TimeoutSeconds { get; init; } = 30;

    public static bool IsOneOfficeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.AbsolutePath.TrimEnd('/').EndsWith("/timekeep/attendance/service", StringComparison.OrdinalIgnoreCase);
}
