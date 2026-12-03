using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Helios.Attendance.Core.Models;

namespace Helios.Attendance.Core.Sync;

internal sealed class OneOfficeAttendanceApi
{
    internal const int MaxBatchSize = 300;
    internal static readonly TimeSpan MinimumRequestInterval = TimeSpan.FromSeconds(15);

    public Uri Endpoint { get; }
    private readonly string _key;
    public string Destination { get; }

    public OneOfficeAttendanceApi(Uri url, string key)
    {
        var parameters = url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        var remaining = new List<string>();
        var urlKey = string.Empty;
        foreach (var parameter in parameters)
        {
            var pair = parameter.Split('=', 2);
            if (Uri.UnescapeDataString(pair[0]).Equals("key", StringComparison.OrdinalIgnoreCase))
            {
                urlKey = pair.Length == 2 ? Uri.UnescapeDataString(pair[1].Replace('+', ' ')) : string.Empty;
            }
            else
            {
                remaining.Add(parameter);
            }
        }

        Endpoint = new UriBuilder(url) { Query = string.Join("&", remaining), Fragment = string.Empty }.Uri;
        _key = string.IsNullOrWhiteSpace(key) ? urlKey : key;
        var destination = Endpoint.GetLeftPart(UriPartial.Path).TrimEnd('/') + Endpoint.Query + "\n" + _key;
        Destination = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(destination)));
    }

    public HttpContent CreateContent(Device device, IReadOnlyList<AttendancePunch> logs, JsonSerializerOptions options)
    {
        if (string.IsNullOrWhiteSpace(_key))
        {
            throw new InvalidOperationException("Nhập mã bảo mật 1Office (key) hoặc dán URL chấm công đã có key.");
        }

        if (Endpoint.Scheme != Uri.UriSchemeHttps && !Endpoint.IsLoopback)
        {
            throw new InvalidOperationException("URL đồng bộ 1Office cần dùng HTTPS.");
        }

        if (logs.Count > MaxBatchSize)
        {
            throw new InvalidOperationException($"1Office chỉ nhận tối đa {MaxBatchSize} log mỗi lần.");
        }

        var machineCode = string.IsNullOrWhiteSpace(device.DeviceName) ? device.DeviceId : device.DeviceName;
        var machineIp = IPAddress.TryParse(device.IpAddress, out _) ? device.IpAddress : null;
        var punches = logs.Select(log => new
        {
            code = ParseCode(log.EmployeeCode),
            time = DateTimeText.Format(log.PunchTime),
            machine_code = string.IsNullOrWhiteSpace(machineCode) ? null : machineCode,
            machine_ip = machineIp
        }).ToArray();

        return new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["key"] = _key,
            ["data"] = JsonSerializer.Serialize(punches, options)
        });
    }

    private static long ParseCode(string employeeCode)
    {
        if (long.TryParse(employeeCode.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var code))
        {
            return code;
        }

        throw new FormatException($"Mã chấm công \"{employeeCode}\" phải là số nguyên để gửi lên 1Office.");
    }

    public ApiSyncResult ParseResponse(string text, int count)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("error", out var error))
        {
            return ApiSyncResult.Fail("Phản hồi 1Office thiếu trường error.");
        }

        switch (error.ValueKind)
        {
            case JsonValueKind.False:
            case JsonValueKind.Number when error.TryGetInt32(out var number) && number == 0:
            case JsonValueKind.String when error.GetString() == "0":
                return new ApiSyncResult { Success = true, Acknowledged = count };

            case JsonValueKind.True:
            case JsonValueKind.Number when error.TryGetInt32(out var number) && number == 1:
            case JsonValueKind.String when error.GetString() == "1":
                var code = ReadValue(root, "error_code") ?? ReadValue(root, "code");
                var message = ReadValue(root, "error_message") ?? ReadValue(root, "message");
                var detail = string.Join(" · ", new[] { code, message }.Where(value => !string.IsNullOrWhiteSpace(value)));
                return ApiSyncResult.Fail(Redact(detail.Length == 0 ? "1Office từ chối dữ liệu." : $"1Office · {detail}"));

            default:
                return ApiSyncResult.Fail("Phản hồi 1Office có giá trị error không hợp lệ.");
        }
    }

    private static string? ReadValue(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? value.ToString()
            : null;

    public string Redact(string message) =>
        string.IsNullOrEmpty(_key) ? message : message.Replace(_key, "[đã ẩn]", StringComparison.Ordinal);
}
