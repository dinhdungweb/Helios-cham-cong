using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Helios.Attendance.Core.Data;
using Helios.Attendance.Core.Models;

namespace Helios.Attendance.Core.Sync;

public sealed class AttendanceApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly ApiSettings _settings;
    private readonly AttendanceSyncStore? _store;
    private readonly OneOfficeAttendanceApi? _oneOffice;

    public AttendanceApiClient(ApiSettings settings, AttendanceSyncStore? store = null)
    {
        _settings = settings;
        _store = store;
        if (ApiSettings.IsOneOfficeUrl(settings.ApiUrl))
        {
            _oneOffice = new OneOfficeAttendanceApi(new Uri(settings.ApiUrl), settings.OneOfficeKey);
        }
    }

    internal string? OneOfficeDestination => _oneOffice?.Destination;

    internal int MaxBatchSize => _oneOffice is null ? int.MaxValue : OneOfficeAttendanceApi.MaxBatchSize;

    public Task<ApiSyncResult> TestAsync(CancellationToken cancellationToken)
    {
        var testDevice = new Device
        {
            DeviceId = "HELIOS_TEST",
            StoreCode = "TEST"
        };

        return SendPayloadAsync(testDevice, [], cancellationToken, sendEmptyBatch: true);
    }

    public Task<ApiSyncResult> SendAsync(
        Device device,
        IReadOnlyList<AttendancePunch> logs,
        CancellationToken cancellationToken)
    {
        return logs.Count == 0
            ? Task.FromResult(ApiSyncResult.EmptySuccess())
            : SendPayloadAsync(device, logs, cancellationToken, sendEmptyBatch: false);
    }

    private async Task<ApiSyncResult> SendPayloadAsync(
        Device device,
        IReadOnlyList<AttendancePunch> logs,
        CancellationToken cancellationToken,
        bool sendEmptyBatch)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiUrl))
        {
            return ApiSyncResult.Fail("Chưa cấu hình API URL.");
        }

        if (!Uri.TryCreate(_settings.ApiUrl, UriKind.Absolute, out var uri))
        {
            return ApiSyncResult.Fail("API URL không hợp lệ.");
        }

        if (!sendEmptyBatch && logs.Count == 0)
        {
            return ApiSyncResult.EmptySuccess();
        }

        try
        {
            using var httpClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = _oneOffice is null })
            {
                Timeout = TimeSpan.FromSeconds(Math.Clamp(_settings.TimeoutSeconds, 1, 300))
            };

            if (_oneOffice is null && !string.IsNullOrWhiteSpace(_settings.ApiToken))
            {
                httpClient.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", _settings.ApiToken);
            }

            using var content = _oneOffice?.CreateContent(device, logs, JsonOptions) ?? CreateLegacyContent(device, logs);
            if (_oneOffice is not null)
            {
                var store = _store ?? new AttendanceSyncStore();
                if (_store is null)
                {
                    store.Initialize();
                }

                await store.WaitForOneOfficeRequestSlotAsync(cancellationToken);
            }

            using var response = await httpClient.PostAsync(_oneOffice?.Endpoint ?? uri, content, cancellationToken);
            if (_oneOffice is not null && !response.IsSuccessStatusCode)
            {
                return ApiSyncResult.Fail($"1Office trả HTTP {(int)response.StatusCode}. Kiểm tra URL và mã bảo mật.");
            }

            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return ApiSyncResult.Fail($"HTTP {(int)response.StatusCode}: {responseText}");
            }

            if (_oneOffice is not null)
            {
                return _oneOffice.ParseResponse(responseText, logs.Count);
            }

            var result = JsonSerializer.Deserialize<ApiSyncResult>(responseText, JsonOptions);
            return result ?? ApiSyncResult.Fail("API trả response rỗng hoặc không đúng JSON.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiSyncResult.Fail("API timeout.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ApiSyncResult.Fail(_oneOffice?.Redact(ex.Message) ?? ex.Message);
        }
    }

    private static HttpContent CreateLegacyContent(Device device, IReadOnlyList<AttendancePunch> logs)
    {
        var payload = new
        {
            device_id = device.DeviceId,
            store_code = device.StoreCode,
            logs = logs.Select(log => new
            {
                employee_code = log.EmployeeCode,
                punch_time = DateTimeText.Format(log.PunchTime),
                verify_type = log.VerifyType
            }).ToArray()
        };
        return new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json");
    }
}
