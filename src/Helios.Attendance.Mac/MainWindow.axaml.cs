using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Helios.Attendance.Core;
using Helios.Attendance.Core.Data;
using Helios.Attendance.Core.Models;
using Helios.Attendance.Core.Sync;
using Helios.Attendance.Presentation;

namespace Helios.Attendance.Mac;

public partial class MainWindow : Window
{
    private readonly AttendanceSyncStore _store = new();
    private readonly ZkTcpAttendanceDeviceClient _deviceClient = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly SyncEngine _engine;
    private const int PendingPageSize = 200;
    private int _pendingOffset;
    private IReadOnlyList<DeviceRow> _overview = [];
    private Control? _currentPage;
    private DateTimeOffset _nextPoll;
    private DateTimeOffset _nextPush;
    private bool _busy;
    private bool _deviceBusy;
    private bool _ready;
    private bool _quitting;
    private int _statusColor = AttendancePalette.Success;
    private int _pendingCount;
    private AttendancePage _overviewDestination;
    private FileStream? _instanceLock;

    public MainWindow()
    {
        InitializeComponent();
        _engine = new SyncEngine(_store, _deviceClient);
        _timer.Tick += RunScheduled;
        Opened += Start;
        Closing += HideWhenClosed;
    }

    public void PrepareToQuit()
    {
        _quitting = true;
        _timer.Stop();
        _shutdown.Cancel();
    }

    public void ReleaseInstanceLock() => _instanceLock?.Dispose();

    private void Start(object? sender, EventArgs e)
    {
        Opened -= Start;
        try
        {
            AppPaths.EnsureDirectories();
            _instanceLock = new FileStream(Path.Combine(AppPaths.DataDirectory, "instance.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            _store.Initialize();
            ReloadDevices();
            var settings = _store.GetApiSettings();
            UrlInput.Text = settings.ApiUrl;
            TokenInput.Text = settings.ApiToken;
            OneOfficeKeyInput.Text = settings.OneOfficeKey;
            TimeoutInput.Value = settings.TimeoutSeconds;
            PollIntervalInput.Value = _store.GetPollIntervalMinutes();
            PushIntervalInput.Value = _store.GetPushIntervalMinutes();
            ReadBackInput.Value = _store.GetReadBackDays();
            BatchInput.Value = _store.GetPushBatchSize();
            AutoPushInput.IsChecked = _store.GetAutoPushEnabled();
            _ready = true;
            RefreshDashboard();
            _timer.Start();
        }
        catch (Exception ex)
        {
            _ready = false;
            Navigation.IsEnabled = false;
            PageContent.IsEnabled = false;
            SetBusy(true);
            SetStatus($"Không mở được dữ liệu HOFFICE. Kiểm tra quyền thư mục hoặc cửa sổ HOFFICE đã chạy. {ex.Message}", AttendancePalette.Danger);
        }
    }

    private static readonly Dictionary<string, (string Title, string Description)> PageText = new()
    {
        ["overview"] = ("Tổng quan", "Theo dõi thiết bị và tình trạng đồng bộ chấm công."),
        ["pending"] = ("Log chờ", "Xem lại giờ chấm công và gửi các log đang chờ."),
        ["history"] = ("Lịch sử", "Kết quả các lượt lấy log và gửi dữ liệu gần đây."),
        ["devices"] = ("Thiết bị", "Thêm thiết bị, chỉnh thông tin kết nối và lấy log từ máy."),
        ["api"] = ("API và lịch đồng bộ", "Kết nối API chấm công và đặt lịch đồng bộ."),
        ["support"] = ("Hỗ trợ", "Tra cứu lỗi kết nối thiết bị và đồng bộ dữ liệu.")
    };

    private void Navigate(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag })
        {
            return;
        }

        var page = tag switch
        {
            "overview" => OverviewPage,
            "devices" => DevicePage,
            "api" => ApiPage,
            "pending" => PendingPage,
            "history" => HistoryPage,
            "support" => SupportPage,
            _ => (Control?)null
        };
        if (page is null)
        {
            return;
        }

        if (page != ApiPage)
        {
            OneOfficeKeyInput.RevealPassword = false;
        }

        (_currentPage ?? OverviewPage).IsVisible = false;
        page.IsVisible = true;
        _currentPage = page;
        (PageTitle.Text, PageDescription.Text) = PageText[tag];
        PollButton.IsVisible = page == OverviewPage || page == DevicePage;
        PushButton.IsVisible = page == PendingPage;
        ImportButton.IsVisible = page == PendingPage;
    }

    private void OpenMetric(object? sender, RoutedEventArgs e)
    {
        var button = (sender as Control)?.Tag switch
        {
            "devices" => DevicesNav,
            "pending" => PendingNav,
            "history" => HistoryNav,
            "support" => SupportNav,
            _ => OverviewNav
        };
        button.IsChecked = true;
        Navigate(button, e);
    }

    private void OpenOverviewAction(object? sender, RoutedEventArgs e)
    {
        var button = _overviewDestination switch
        {
            AttendancePage.Devices => DevicesNav,
            AttendancePage.Api => ApiNav,
            AttendancePage.Pending => PendingNav,
            _ => HistoryNav
        };
        button.IsChecked = true;
        Navigate(button, e);
    }

    private void HideWhenClosed(object? sender, WindowClosingEventArgs e)
    {
        if (_ready && !_quitting && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            OneOfficeKeyInput.RevealPassword = false;
            Hide();
        }
    }

    private async void PollNow(object? sender, RoutedEventArgs e) =>
        await RunOperationAsync("Đang lấy log từ thiết bị…", PollAsync, usesDevice: true);

    private async void PushNow(object? sender, RoutedEventArgs e) =>
        await RunOperationAsync("Đang đẩy log…", PushAsync);

    private async Task<(string Message, bool Success)> PollAsync(CancellationToken token)
    {
        if (!_store.GetDevices(activeOnly: true).Any(IsNetworkDevice))
        {
            return ("Chưa có máy ZK / Ronald Jack đang hoạt động. Có thể nhập tệp CSV trong Log chờ.", false);
        }

        var result = await _engine.PollDevicesAsync(token, isPollable: IsNetworkDevice);
        return result.Success
            ? ($"Đã đọc {result.TotalRead:N0} log. Thêm {result.PendingCreated:N0} log vào hàng đợi.", true)
            : ($"Lấy log có lỗi. Đã thêm {result.PendingCreated:N0} log vào hàng đợi. Xem chi tiết trong Hỗ trợ.", false);
    }

    private async Task<(string Message, bool Success)> PushAsync(CancellationToken token)
    {
        var result = await _engine.PushPendingAsync(token);
        var remaining = _store.GetPendingLogCount();
        var summary = $"Đã gửi {result.TotalSent:N0} log, còn chờ {remaining:N0}.";
        return (result.Success ? summary : $"{result.Message} {summary}", result.Success);
    }

    private static bool IsNetworkDevice(Device device) => device.DeviceType == AttendanceDeviceTypes.ZkRonaldJack;

    private async void RunScheduled(object? sender, EventArgs e)
    {
        if (_busy || _deviceBusy || !_ready)
        {
            return;
        }

        try
        {
            var now = DateTimeOffset.Now;
            if (now >= _nextPoll)
            {
                _nextPoll = now.AddMinutes(_store.GetPollIntervalMinutes());
                if (_store.GetDevices(activeOnly: true).Any(IsNetworkDevice))
                {
                    await RunOperationAsync("Đang lấy log theo lịch…", PollAsync, usesDevice: true);
                }
            }

            if (!_quitting && !_busy && !_deviceBusy && now >= _nextPush && _store.GetAutoPushEnabled())
            {
                _nextPush = now.AddMinutes(_store.GetPushIntervalMinutes());
                if (_store.GetPendingLogCount() != 0)
                {
                    await RunOperationAsync("Đang đẩy log theo lịch…", PushAsync);
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Lỗi lịch đồng bộ. {ex.Message}", AttendancePalette.Danger);
        }
    }

    private async Task RunOperationAsync(string starting, Func<CancellationToken, Task<(string Message, bool Success)>> action, bool usesDevice = false)
    {
        if (_busy || (usesDevice && _deviceBusy) || !_ready || _quitting)
        {
            return;
        }

        if (usesDevice)
        {
            _deviceBusy = true;
            DeviceActivityText.Text = starting;
            DeviceActivityText.IsVisible = true;
            UpdateOperationControls();
        }
        else
        {
            SetBusy(true);
            SetStatus(starting, AttendancePalette.Warning);
        }

        (string Message, bool Success)? result = null;
        try
        {
            result = await Task.Run(() => action(_shutdown.Token), _shutdown.Token);
            RefreshDashboard();
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            result = (ex.Message, false);
        }
        finally
        {
            if (usesDevice)
            {
                _deviceBusy = false;
                DeviceActivityText.IsVisible = false;
                UpdateOperationControls();
                if (!_busy && result is { } outcome)
                {
                    SetStatus(outcome.Message, outcome.Success ? AttendancePalette.Success : AttendancePalette.Danger);
                }
            }
            else
            {
                if (result is { } outcome)
                {
                    SetStatus(outcome.Message, outcome.Success ? AttendancePalette.Success : AttendancePalette.Danger);
                }

                SetBusy(false);
            }
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UpdateOperationControls();
    }

    private void UpdateOperationControls()
    {
        ImportButton.IsEnabled = !_busy;
        PushButton.IsEnabled = !_busy && _pendingCount > 0;
        PollButton.IsEnabled = TestDeviceButton.IsEnabled = SaveDeviceButton.IsEnabled = !_busy && !_deviceBusy;
        UpdatePendingSelection();
    }

    private void SetStatus(string message, int color = AttendancePalette.Success)
    {
        StatusText.Text = message;
        if (_statusColor != color)
        {
            _statusColor = color;
            StatusIndicator.Fill = new SolidColorBrush(Color.FromUInt32(0xFF000000u | (uint)color));
        }
    }

    private async void ImportCsv(object? sender, RoutedEventArgs e)
    {
        if (_busy || !_ready)
        {
            return;
        }

        try
        {
            SetBusy(true);
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Chọn tệp log chấm công",
                FileTypeFilter = [new FilePickerFileType("Tệp CSV") { Patterns = ["*.csv"] }]
            });
            if (files.Count == 0)
            {
                return;
            }

            SetStatus("Đang nhập CSV…", AttendancePalette.Warning);
            await using var stream = await files[0].OpenReadAsync();
            var (read, added) = await Task.Run(() => AttendanceCsv.Import(_store, stream));
            ReloadDevices();
            RefreshDashboard();
            SetStatus($"Đã đọc {read:N0} dòng CSV và thêm {added:N0} log vào hàng đợi.");
        }
        catch (Exception ex)
        {
            SetStatus($"Không nhập được CSV. {ex.Message}", AttendancePalette.Danger);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ReloadDevices(string? selectedDeviceId = null)
    {
        var devices = _store.GetDevices().Select(device => new DeviceRow(device)).ToList();
        DeviceList.ItemsSource = devices;
        DeviceListEmpty.IsVisible = devices.Count == 0;
        DeviceList.SelectedItem = devices.FirstOrDefault(row => row.Device.DeviceId == selectedDeviceId);
    }

    private void SelectDevice(object? sender, SelectionChangedEventArgs e)
    {
        if (DeviceList.SelectedItem is DeviceRow row)
        {
            ShowDevice(row.Device);
        }
    }

    private void NewDevice(object? sender, RoutedEventArgs e)
    {
        DeviceList.SelectedItem = null;
        ShowDevice(new Device());
        DeviceIdInput.Focus();
    }

    private void ShowDevice(Device device)
    {
        var isNew = device.Id == 0;
        DeviceFormTitle.Text = isNew ? "Thiết bị mới" : "Sửa thiết bị";
        DeviceFormSubtitle.Text = isNew
            ? "Điền thông tin rồi chọn Lưu thiết bị."
            : $"{device.DeviceId} · {(string.IsNullOrWhiteSpace(device.DeviceName) ? device.StoreCode : device.DeviceName)}";
        DeviceIdInput.Text = device.DeviceId;
        DeviceIdInput.IsReadOnly = !isNew;
        DeviceNameInput.Text = device.DeviceName;
        StoreInput.Text = device.StoreCode;
        SourceInput.SelectedIndex = device.DeviceType == AttendanceDeviceTypes.CsvExcel ? 1 : 0;
        AddressInput.Text = device.IpAddress;
        PortInput.Value = device.Port;
        PasswordInput.Text = device.Password == 0 ? string.Empty : device.Password.ToString(CultureInfo.InvariantCulture);
        ActiveInput.IsChecked = device.IsActive;
    }

    private void SelectSource(object? sender, SelectionChangedEventArgs e)
    {
        if (NetworkFields is not null)
        {
            NetworkFields.IsVisible = SourceInput.SelectedIndex == 0;
        }
    }

    private Device BuildDevice()
    {
        var id = Value(DeviceIdInput);
        var store = Value(StoreInput);
        var address = Value(AddressInput);
        var passwordText = Value(PasswordInput);
        var lan = SourceInput.SelectedIndex == 0;
        if (id.Length == 0 || store.Length == 0 || (lan && address.Length == 0))
        {
            throw new InvalidOperationException("Nhập mã thiết bị, mã cửa hàng và địa chỉ mạng nếu dùng LAN.");
        }

        var password = 0;
        if (lan && passwordText.Length > 0 &&
            (!int.TryParse(passwordText, NumberStyles.None, CultureInfo.InvariantCulture, out password) || password < 0))
        {
            throw new InvalidOperationException("Mật khẩu kết nối phải là số nguyên dương hoặc để trống.");
        }

        return new Device
        {
            DeviceId = id,
            DeviceName = Value(DeviceNameInput),
            StoreCode = store,
            DeviceType = lan ? AttendanceDeviceTypes.ZkRonaldJack : AttendanceDeviceTypes.CsvExcel,
            IpAddress = lan ? address : string.Empty,
            Port = Number(PortInput, 4370),
            Password = password,
            IsActive = ActiveInput.IsChecked == true
        };
    }

    private void SaveDevice(object? sender, RoutedEventArgs e) =>
        SaveSettings(() =>
        {
            var device = BuildDevice();
            var existing = _store.GetDeviceByDeviceId(device.DeviceId);
            if (existing is not null && DeviceList.SelectedItem is not DeviceRow)
            {
                throw new InvalidOperationException("Mã thiết bị đã có. Chọn thiết bị trong danh sách để chỉnh sửa.");
            }

            if (existing is not null && existing.StoreCode != device.StoreCode &&
                _store.GetPendingLogCountsByDevice().ContainsKey(device.DeviceId))
            {
                throw new InvalidOperationException("Hãy xử lý log chờ của thiết bị trước khi thay mã cửa hàng.");
            }

            _store.SaveDevice(device);
            ReloadDevices(device.DeviceId);
            RefreshDashboard();
            return $"Đã lưu thiết bị {device.DeviceId}.";
        });

    private async void TestDevice(object? sender, RoutedEventArgs e)
    {
        Device device;
        try
        {
            device = BuildDevice();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, AttendancePalette.Danger);
            return;
        }

        if (!IsNetworkDevice(device))
        {
            SetStatus("Mở Log chờ và chọn Nhập CSV để nạp dữ liệu từ tệp.", AttendancePalette.Warning);
            return;
        }

        await RunOperationAsync("Đang kiểm tra kết nối thiết bị…", async token =>
        {
            var result = await _deviceClient.TestConnectionAsync(device, token);
            return (result.Message, result.Success);
        }, usesDevice: true);
    }

    private void SaveApi(object? sender, RoutedEventArgs e) =>
        SaveSettings(() =>
        {
            _store.SaveApiSettings(BuildApiSettings(allowEmpty: true));
            return "Đã lưu cấu hình API.";
        });

    private void ApiUrlChanged(object? sender, TextChangedEventArgs e)
    {
        if (OneOfficeKeyField is null || LegacyTokenField is null)
        {
            return;
        }

        var url = Value(UrlInput);
        var useOneOfficeField = string.IsNullOrWhiteSpace(url) || ApiSettings.IsOneOfficeUrl(url);
        if (!useOneOfficeField)
        {
            OneOfficeKeyInput.RevealPassword = false;
        }

        OneOfficeKeyField.IsVisible = useOneOfficeField;
        LegacyTokenField.IsVisible = !useOneOfficeField;
    }

    private async void TestApi(object? sender, RoutedEventArgs e)
    {
        ApiSettings settings;
        try
        {
            settings = BuildApiSettings(allowEmpty: false);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, AttendancePalette.Danger);
            return;
        }

        await RunOperationAsync("Đang kiểm tra API…", async token =>
        {
            var result = await new AttendanceApiClient(settings, _store).TestAsync(token);
            return (result.Success ? "API phản hồi thành công." : $"Kiểm tra API thất bại. {result.Message}", result.Success);
        });
    }

    private ApiSettings BuildApiSettings(bool allowEmpty)
    {
        var url = Value(UrlInput);
        if (!(allowEmpty && url.Length == 0) &&
            (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")))
        {
            throw new FormatException("Nhập một URL HTTPS hoặc HTTP hợp lệ.");
        }

        return new ApiSettings
        {
            ApiUrl = url,
            ApiToken = Value(TokenInput),
            OneOfficeKey = Value(OneOfficeKeyInput),
            TimeoutSeconds = Number(TimeoutInput, 30)
        };
    }

    private void SaveSchedule(object? sender, RoutedEventArgs e) =>
        SaveSettings(() =>
        {
            _store.SaveSyncSettings(Number(PollIntervalInput, 5), Number(PushIntervalInput, 1),
                Number(ReadBackInput, 1), Number(BatchInput, 200), AutoPushInput.IsChecked == true);
            var now = DateTimeOffset.Now;
            _nextPoll = now.AddMinutes(_store.GetPollIntervalMinutes());
            _nextPush = now.AddMinutes(_store.GetPushIntervalMinutes());
            return "Đã lưu lịch đồng bộ.";
        });

    private void SaveSettings(Func<string> save)
    {
        if (_busy || !_ready)
        {
            SetStatus("Đợi thao tác hiện tại hoàn tất rồi lưu lại.", AttendancePalette.Warning);
            return;
        }

        try
        {
            SetStatus(save());
            UpdateSummary(_store.GetDashboardStats());
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, AttendancePalette.Danger);
        }
    }

    private void RefreshDashboard()
    {
        var stats = _store.GetDashboardStats();
        ActiveMetric.Text = stats.ActiveDevices.ToString("N0");
        PendingMetric.Text = stats.PendingLogs.ToString("N0");
        SentMetric.Text = stats.SentToday.ToString("N0");
        ErrorMetric.Text = stats.DeviceErrors.ToString("N0");
        ActiveMetricHint.Text = $"trên {stats.TotalDevices:N0} thiết bị đã cấu hình";
        SentMetricHint.Text = string.IsNullOrEmpty(stats.LastSyncAt) ? "Chưa có lượt đồng bộ" : $"Lần chạy cuối {ShortTime(stats.LastSyncAt)}";
        ErrorMetricHint.Text = stats.DeviceErrors == 0 ? "Mọi thiết bị kết nối tốt" : "Cần kiểm tra kết nối";
        UpdateSummary(stats);

        var pendingCounts = _store.GetPendingLogCountsByDevice();
        _overview = _store.GetDevices()
            .Select(device => new DeviceRow(device) { Pending = pendingCounts.GetValueOrDefault(device.DeviceId) })
            .ToArray();
        ApplyOverviewFilter();
        var history = _store.GetRecentSyncLogs();
        HistoryList.ItemsSource = history.Select(log => new HistoryRow(log)).ToArray();
        HistoryListEmpty.IsVisible = history.Count == 0;
        var errors = _store.GetRecentErrors();
        ErrorList.ItemsSource = errors.Select(error => new ErrorRow(error)).ToArray();
        ErrorListEmpty.IsVisible = errors.Count == 0;
        ApplyPendingFilter();
    }

    private void UpdateSummary(DashboardStats stats)
    {
        ScheduleSummary.Text = _store.GetAutoPushEnabled() ? "Tự động lấy và đẩy" : "Tự động lấy log";
        var apiConfigured = !string.IsNullOrWhiteSpace(_store.GetApiSettings().ApiUrl);
        ApiSummary.Text = apiConfigured ? "Đã lưu URL" : "Chưa cấu hình";
        LastSyncSummary.Text = string.IsNullOrEmpty(stats.LastSyncAt) ? "Chưa có" : stats.LastSyncAt;
        _pendingCount = stats.PendingLogs;
        PushButton.IsEnabled = !_busy && _pendingCount > 0;
        PendingMetricHint.Text = _pendingCount == 0 ? "Hàng đợi đang trống" : "Đang chờ gửi lên API";
        PendingBadge.IsVisible = _pendingCount > 0;
        PendingBadgeText.Text = _pendingCount > 999 ? "999+" : _pendingCount.ToString("N0");
        ErrorBadge.IsVisible = stats.DeviceErrors > 0;
        ErrorBadgeText.Text = stats.DeviceErrors.ToString("N0");
        var action = OverviewAction.For(stats.ActiveDevices, stats.PendingLogs, apiConfigured);
        _overviewDestination = action.Page;
        OverviewActionTitle.Text = action.Title;
        OverviewActionDescription.Text = action.Description;
        OverviewActionButton.Content = action.Button;
    }

    private void FilterOverview(object? sender, TextChangedEventArgs e) => ApplyOverviewFilter();

    private void ApplyOverviewFilter()
    {
        if (OverviewList is null || OverviewListEmpty is null)
        {
            return;
        }

        var query = Value(OverviewSearch);
        var rows = _overview.Where(entry =>
            entry.Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            entry.Store.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            entry.Address.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        OverviewList.ItemsSource = rows;
        OverviewCount.Text = query.Length == 0 ? $"{rows.Length:N0}" : $"{rows.Length:N0} / {_overview.Count:N0}";
        OverviewListEmpty.IsVisible = rows.Length == 0;
        OverviewListEmpty.Text = query.Length == 0 ? "Thiết bị sẽ xuất hiện ở đây sau khi được thêm." : "Không tìm thấy thiết bị phù hợp.";
    }

    private void FilterPending(object? sender, TextChangedEventArgs e)
    {
        _pendingOffset = 0;
        ApplyPendingFilter();
    }

    private void PreviousPendingPage(object? sender, RoutedEventArgs e)
    {
        _pendingOffset = Math.Max(0, _pendingOffset - PendingPageSize);
        ApplyPendingFilter();
    }

    private void NextPendingPage(object? sender, RoutedEventArgs e)
    {
        _pendingOffset += PendingPageSize;
        ApplyPendingFilter();
    }

    private void ApplyPendingFilter()
    {
        if (!_ready)
        {
            return;
        }

        var query = Value(PendingSearch);
        var (rows, total) = _store.SearchPendingLogs(query, PendingPageSize, _pendingOffset);
        if (_pendingOffset > 0 && rows.Count == 0)
        {
            _pendingOffset = Math.Max(0, (total - 1) / PendingPageSize * PendingPageSize);
            (rows, total) = _store.SearchPendingLogs(query, PendingPageSize, _pendingOffset);
        }

        var selected = (PendingList.SelectedItem as PendingLog)?.Id;
        PendingList.ItemsSource = rows;
        PendingList.SelectedItem = rows.FirstOrDefault(row => row.Id == selected);
        PendingListEmpty.IsVisible = rows.Count == 0;
        PendingListEmpty.Text = query.Length == 0 ? "Log mới sẽ xuất hiện ở đây sau khi lấy từ máy hoặc nhập CSV." : "Không tìm thấy log phù hợp.";
        var count = rows.Count == 0 ? "0 log" : $"{_pendingOffset + 1:N0}–{_pendingOffset + rows.Count:N0} / {total:N0} log";
        PendingPageLabel.Text = query.Length == 0 ? count : $"{count} phù hợp · {_pendingCount:N0} log trong hàng đợi";
        PreviousPendingButton.IsEnabled = _pendingOffset > 0;
        NextPendingButton.IsEnabled = _pendingOffset + rows.Count < total;
        UpdatePendingSelection();
    }

    private void PendingSelectionChanged(object? sender, SelectionChangedEventArgs e) => UpdatePendingSelection();

    private void UpdatePendingSelection()
    {
        if (EditPendingButton is not null && PushSelectedButton is not null)
        {
            var log = PendingList?.SelectedItem as PendingLog;
            EditPendingButton.IsEnabled = PushSelectedButton.IsEnabled = !_busy && log is not null;
            PendingSelection.Text = log is null
                ? "Chọn một dòng để sửa giờ hoặc đẩy riêng."
                : $"Đã chọn {log.EmployeeCode} · {log.PunchTime} · {log.DeviceId}";
        }
    }

    private async void EditPending(object? sender, RoutedEventArgs e)
    {
        if (_busy || PendingList.SelectedItem is not PendingLog log)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var edited = await new EditPendingTimeWindow(log).ShowDialog<DateTime?>(this);
            if (edited is DateTime time)
            {
                _store.UpdatePendingPunchTime(log, time);
                RefreshDashboard();
                SetStatus($"Đã lưu giờ chấm công {DateTimeText.Format(time)}.");
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, AttendancePalette.Danger);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void PushSelected(object? sender, RoutedEventArgs e)
    {
        if (PendingList.SelectedItem is PendingLog log)
        {
            await RunOperationAsync("Đang đẩy log đã chọn…", async token =>
            {
                var result = await _engine.PushPendingLogAsync(log.Id, token);
                return (result.Success ? "Đã đẩy log đã chọn." : result.Message, result.Success);
            });
        }
    }

    private static string ShortTime(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time.Date == DateTime.Today ? time.ToString("HH:mm") : time.ToString("dd/MM HH:mm")
            : value;

    private static int Number(NumericUpDown input, int fallback) => (int)(input.Value ?? fallback);

    private static string Value(TextBox input) => input.Text?.Trim() ?? string.Empty;
}

internal sealed record DeviceRow(Device Device)
{
    public string Code => Device.DeviceId;
    public string Name => Device.DeviceName;
    public bool HasName => !string.IsNullOrWhiteSpace(Device.DeviceName);
    public string Store => Device.StoreCode;
    public string Address => Device.IpAddress;
    public string Connection => Device.DeviceType == AttendanceDeviceTypes.CsvExcel ? "Tệp CSV"
        : string.IsNullOrWhiteSpace(Device.IpAddress) ? "—" : $"{Device.IpAddress}:{Device.Port}";
    public string LastRead => Device.LastSuccessSyncAt ?? string.Empty;
    public string LastReadText => string.IsNullOrWhiteSpace(Device.LastSuccessSyncAt) ? "Chưa tải" : Device.LastSuccessSyncAt;
    public int Pending { get; init; }
    public bool IsOk => Device.IsActive && string.IsNullOrWhiteSpace(Device.LastError);
    public bool IsError => Device.IsActive && !string.IsNullOrWhiteSpace(Device.LastError);
    public string Status => !Device.IsActive ? "Tạm dừng" : IsError ? "Có lỗi" : "Hoạt động";
}

internal sealed record HistoryRow(SyncLog Log)
{
    private string Code => Log.Status.ToUpperInvariant();
    public bool IsSuccess => Code == "SUCCESS";
    public bool IsWarning => Code is "PARTIAL" or "WARNING";
    public bool IsFailed => Code is "FAILED" or "ERROR";
    public bool HasFailures => Log.TotalFailed > 0;
    public string Result => IsSuccess ? "Thành công" : IsWarning ? "Có lỗi" : IsFailed ? "Thất bại" : Log.Status;
}

internal sealed record ErrorRow(AppError Error)
{
    private string Code => Error.ErrorType.ToUpperInvariant();
    public bool IsDevice => Code.StartsWith("POLL", StringComparison.Ordinal);
    public bool IsApi => Code.StartsWith("API", StringComparison.Ordinal) || Code.StartsWith("PUSH", StringComparison.Ordinal);
    public string Detail => string.IsNullOrWhiteSpace(Error.Detail) ? Error.Message : Error.Detail;
    public string Kind => IsDevice ? "Thiết bị" : IsApi ? "Gửi API"
        : Code.StartsWith("MAPPING", StringComparison.Ordinal) ? "Ánh xạ"
        : string.IsNullOrWhiteSpace(Error.ErrorType) ? "Khác" : Error.ErrorType;
}
