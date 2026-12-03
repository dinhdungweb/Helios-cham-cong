using Helios.Attendance.Core.Data;
using Helios.Attendance.Core.Devices;
using Helios.Attendance.Core.Sync;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helios.Attendance.App;

public sealed class ServiceWorker : BackgroundService
{
    private readonly ILogger<ServiceWorker> _logger;
    private readonly AttendanceSyncStore _store;
    private readonly IAttendanceDeviceClient _deviceClient;

    public ServiceWorker(
        ILogger<ServiceWorker> logger,
        AttendanceSyncStore store,
        IAttendanceDeviceClient deviceClient)
    {
        _logger = logger;
        _store = store;
        _deviceClient = deviceClient;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await InitializeStoreAsync(stoppingToken);
        var nextPollAt = DateTimeOffset.MinValue;
        var nextPushAt = DateTimeOffset.MinValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            var autoPushEnabled = false;
            try
            {
                var now = DateTimeOffset.Now;
                var engine = new SyncEngine(_store, _deviceClient);

                if (now >= nextPollAt)
                {
                    var pollResult = await engine.PollDevicesAsync(
                        stoppingToken,
                        message => _logger.LogInformation("{Message}", message));

                    _logger.LogInformation(
                        "Poll finished. Success={Success}, Read={Read}, Failed={Failed}, Pending={Pending}",
                        pollResult.Success,
                        pollResult.TotalRead,
                        pollResult.TotalFailed,
                        pollResult.PendingCreated);

                    nextPollAt = DateTimeOffset.Now.AddMinutes(_store.GetPollIntervalMinutes());
                }

                autoPushEnabled = _store.GetAutoPushEnabled();
                if (autoPushEnabled && now >= nextPushAt)
                {
                    var pushResult = await engine.PushPendingAsync(
                        stoppingToken,
                        message => _logger.LogInformation("{Message}", message));

                    _logger.LogInformation(
                        "Auto push finished. Success={Success}, Sent={Sent}, Failed={Failed}, Pending={Pending}",
                        pushResult.Success,
                        pushResult.TotalSent,
                        pushResult.TotalFailed,
                        pushResult.PendingCreated);

                    nextPushAt = DateTimeOffset.Now.AddMinutes(_store.GetPushIntervalMinutes());
                }
                else if (!autoPushEnabled)
                {
                    nextPushAt = DateTimeOffset.MinValue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled service sync error");
                try
                {
                    _store.InsertAppError("SERVICE_ERROR", string.Empty, ex.Message, ex.ToString());
                }
                catch (Exception logError)
                {
                    _logger.LogError(logError, "Could not record service error");
                }
            }

            var nextDueAt = autoPushEnabled
                ? Min(nextPollAt, nextPushAt)
                : nextPollAt;
            var delay = nextDueAt - DateTimeOffset.Now;
            if (delay < TimeSpan.FromSeconds(5))
            {
                delay = TimeSpan.FromSeconds(5);
            }

            if (delay > TimeSpan.FromSeconds(30))
            {
                delay = TimeSpan.FromSeconds(30);
            }

            await Task.Delay(delay, stoppingToken);
        }
    }

    private async Task InitializeStoreAsync(CancellationToken stoppingToken)
    {
        // The database may be briefly locked or unavailable at boot; keep the service alive and retry.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                _store.Initialize();
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Database initialization failed (attempt {Attempt})", attempt);
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, attempt * 5)), stoppingToken);
            }
        }
    }

    private static DateTimeOffset Min(DateTimeOffset left, DateTimeOffset right) =>
        left <= right ? left : right;
}
