using System.Diagnostics;
using System.ServiceProcess;
using Helios.Attendance.Core;
using Helios.Attendance.Core.Data;
using Helios.Attendance.Core.Devices;
using Helios.Attendance.Core.Models;
using Helios.Attendance.Core.Sync;
using Helios.Attendance.Presentation;

namespace Helios.Attendance.App;

public sealed class MainForm : Form
{
    private const int InputHeight = 36;
    private const int FieldLabelHeight = 20;
    private const int FieldSpacing = 12;

    private static readonly Color StatusReadyColor = ThemeColor(AttendancePalette.Success);
    private static readonly Color StatusBusyColor = ThemeColor(AttendancePalette.Warning);
    private static readonly Color StatusErrorColor = ThemeColor(AttendancePalette.Danger);
    private static readonly Color AccentColor = ThemeColor(AttendancePalette.Accent);
    private static readonly Color AccentHoverColor = ThemeColor(AttendancePalette.AccentHover);
    private static readonly Color AccentTintColor = ThemeColor(AttendancePalette.AccentTint);
    private static readonly Color SidebarBackColor = ThemeColor(AttendancePalette.Sidebar);
    private static readonly Color SidebarHoverColor = ThemeColor(AttendancePalette.SidebarHover);
    private static readonly Color SidebarSelectedColor = ThemeColor(AttendancePalette.SidebarSelected);
    private static readonly Color SidebarTextColor = ThemeColor(AttendancePalette.SidebarText);
    private static readonly Color ShellBackColor = ThemeColor(AttendancePalette.Canvas);
    private static readonly Color SurfaceColor = ThemeColor(AttendancePalette.Surface);
    private static readonly Color TextColor = ThemeColor(AttendancePalette.Ink);
    private static readonly Color CardBorderColor = ThemeColor(AttendancePalette.Border);
    private static readonly Color SoftColor = ThemeColor(AttendancePalette.Soft);
    private static readonly Color HoverColor = ThemeColor(AttendancePalette.Hover);
    private static readonly Color MutedTextColor = ThemeColor(AttendancePalette.Muted);
    private static readonly Color SubtleTextColor = ThemeColor(AttendancePalette.Subtle);
    private static readonly Color FormInputBorderColor = ThemeColor(AttendancePalette.BorderStrong);
    private static readonly Color FormInputHoverBorderColor = SubtleTextColor;
    private static readonly Color FormInputBackColor = SurfaceColor;

    private static Color ThemeColor(int rgb) => Color.FromArgb(unchecked((int)0xFF000000) | rgb);

    private readonly AttendanceSyncStore _store = new();
    private readonly IAttendanceDeviceClient _deviceClient = new DeviceTypeAttendanceDeviceClient();
    private readonly SyncEngine _syncEngine;

    private readonly ToolStripStatusLabel _statusText = new();
    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill, Margin = new Padding(0) };
    private readonly Label _pageTitle = new() { Dock = DockStyle.Fill };
    private readonly Label _pageDescription = new() { Dock = DockStyle.Fill, ForeColor = MutedTextColor, AutoEllipsis = true };
    private readonly List<(string Title, string Description, Panel View)> _pages = [];
    private enum Page { Overview, Devices, Api, Pending, Search, History, Support }
    private int _currentPage = -1;
    private readonly List<NavButton> _menuButtons = [];
    private Button _pollButton = null!;
    private Button _pushButton = null!;
    private Button _overviewActionButton = null!;
    private readonly Label _overviewActionTitle = SectionTitle(string.Empty);
    private readonly Label _overviewActionDescription = new() { Dock = DockStyle.Fill, ForeColor = MutedTextColor };
    private AttendancePage _overviewDestination;
    private bool _readingDevices;
    private bool _sendingLogs;
    private int _pendingCount;
    private readonly ToolStripStatusLabel _deviceActivity = new() { ForeColor = StatusBusyColor, Visible = false };

    private readonly Label _serviceStatusValue = ValueLabel();
    private readonly Label _apiStatusValue = ValueLabel();
    private readonly Label _activeDeviceValue = ValueLabel();
    private readonly Label _lastSyncValue = ValueLabel();
    private readonly Label _sentTodayValue = ValueLabel();
    private readonly Label _pendingValue = ValueLabel();
    private readonly Label _errorDeviceValue = ValueLabel();
    private readonly Label _activeHint = HintLabel();
    private readonly Label _pendingHint = HintLabel();
    private readonly Label _sentHint = HintLabel();
    private readonly Label _errorHint = HintLabel();
    private readonly Label _homeTitle = SectionTitle("Thiết bị chấm công");
    private readonly TextBox _outputText = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill
    };

    private readonly DataGridView _devicesGrid = Grid();
    private readonly DataGridView _homeGrid = Grid();
    private readonly TextBox _homeSearchText = new();
    private readonly TextBox _deviceIdText = new();
    private readonly TextBox _deviceNameText = new();
    private readonly TextBox _storeCodeText = new();
    private readonly StyledSelectInput _deviceTypeInput = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList
    };
    private readonly TextBox _ipAddressText = new();
    private readonly StyledNumberInput _portInput = new()
    {
        Minimum = 1,
        Maximum = 65535,
        Value = 4370
    };
    private readonly StyledNumberInput _passwordInput = new()
    {
        Minimum = 0,
        Maximum = 999999999,
        Value = 0
    };
    private readonly CheckBox _deviceActiveCheck = new()
    {
        Text = "Kích hoạt thiết bị",
        Checked = true,
        AutoSize = true
    };

    private readonly TextBox _apiUrlText = new();
    private readonly RevealableKeyInput _oneOfficeKeyInput = new();
    private readonly TextBox _apiTokenText = new()
    {
        UseSystemPasswordChar = true
    };
    private readonly StyledNumberInput _apiTimeoutInput = new()
    {
        Minimum = 1,
        Maximum = 300,
        Value = 30
    };
    private readonly StyledNumberInput _syncIntervalInput = new()
    {
        Minimum = 1,
        Maximum = 1440,
        Value = 5
    };
    private readonly StyledNumberInput _pushIntervalInput = new()
    {
        Minimum = 1,
        Maximum = 1440,
        Value = 1
    };
    private readonly StyledNumberInput _pushBatchSizeInput = new()
    {
        Minimum = 1,
        Maximum = 5000,
        Value = 200
    };
    private readonly StyledNumberInput _readBackDaysInput = new()
    {
        Minimum = 0,
        Maximum = 365,
        Value = 1
    };
    private readonly CheckBox _autoPushCheck = new()
    {
        Text = "Tự động gửi log chờ",
        AutoSize = true
    };

    private readonly DataGridView _historyGrid = Grid();
    private readonly DataGridView _pendingGrid = Grid();
    private readonly DataGridView _pendingAllGrid = Grid();
    private const int PendingPageSize = 200;
    private readonly TextBox _pendingSearchText = new();
    private readonly Label _pendingPageLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private Button _clearPendingButton = null!;
    private Button _previousPendingButton = null!;
    private Button _nextPendingButton = null!;
    private int _pendingOffset;
    private readonly DataGridView _errorsGrid = Grid();
    private readonly TextBox _searchEmployeeText = new();
    private readonly SearchDatePicker _searchFromDate = new();
    private readonly SearchDatePicker _searchToDate = new();

    private bool _loadingDevices;
    private bool _serviceInstallPromptShown;

    public MainForm()
    {
        _store.Initialize();
        _syncEngine = new SyncEngine(_store, _deviceClient);

        Text = "HOFFICE · Đồng bộ chấm công";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? Icon;
        Font = new Font("Segoe UI", 9.75F);
        ForeColor = TextColor;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1120, 720);
        Size = new Size(1240, 790);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;

        ConfigureDeviceTypeInput();
        ConfigureControlStyles();
        InitializeLayout();
        LoadSettingsIntoForm();
        RefreshDynamicData();
        Shown += async (_, _) => await OfferServiceInstallIfMissingAsync();
    }

    private void ConfigureDeviceTypeInput()
    {
        _deviceTypeInput.DataSource = AttendanceDeviceTypes.Options.ToList();
        _deviceTypeInput.DisplayMember = nameof(DeviceTypeOption.Label);
        _deviceTypeInput.ValueMember = nameof(DeviceTypeOption.Value);
        _deviceTypeInput.SelectedValue = AttendanceDeviceTypes.ZkRonaldJack;
    }

    private void ConfigureControlStyles()
    {
        foreach (var input in new Control[]
        {
            _homeSearchText,
            _deviceIdText,
            _deviceNameText,
            _storeCodeText,
            _ipAddressText,
            _apiUrlText,
            _apiTokenText,
            _oneOfficeKeyInput,
            _searchEmployeeText,
            _pendingSearchText,
            _deviceTypeInput,
            _portInput,
            _passwordInput,
            _apiTimeoutInput,
            _syncIntervalInput,
            _pushIntervalInput,
            _pushBatchSizeInput,
            _readBackDaysInput,
            _searchFromDate,
            _searchToDate
        })
        {
            StyleInputControl(input);
        }

        _homeSearchText.PlaceholderText = "Tìm thiết bị, cửa hàng hoặc IP";
        _outputText.BorderStyle = BorderStyle.None;
        _outputText.BackColor = SurfaceColor;
        _outputText.ForeColor = TextColor;
        _outputText.Font = new Font("Consolas", 9F);
    }

    private void InitializeLayout()
    {
        BackColor = ShellBackColor;
        SetStatus("Sẵn sàng", StatusReadyColor);

        _pages.AddRange([
            ("Tổng quan", "Theo dõi thiết bị và tình trạng đồng bộ chấm công.", BuildOverviewTab()),
            ("Thiết bị", "Thêm thiết bị, chỉnh thông tin kết nối và lấy log từ máy.", BuildDevicesTab()),
            ("API và lịch đồng bộ", "Kết nối API chấm công và đặt lịch đồng bộ.", BuildApiTab()),
            ("Log chờ", "Xem lại giờ chấm công và gửi các log đang chờ.", BuildPendingTab()),
            ("Tìm kiếm log", "Tra cứu log đã đọc theo mã nhân viên và khoảng ngày.", BuildSearchTab()),
            ("Lịch sử", "Xem kết quả các lượt lấy log và gửi dữ liệu gần đây.", BuildHistoryTab()),
            ("Hỗ trợ", "Tra cứu lỗi và quản lý dịch vụ đồng bộ trên Windows.", BuildErrorsTab())
        ]);

        foreach (var page in _pages)
        {
            page.View.Visible = false;
            _pageHost.Controls.Add(page.View);
        }

        var statusStrip = new StatusStrip
        {
            BackColor = SurfaceColor,
            ForeColor = MutedTextColor,
            Padding = new Padding(24, 8, 16, 8),
            SizingGrip = false,
            ShowItemToolTips = true,
            Stretch = false
        };
        _statusText.Spring = true;
        _statusText.TextAlign = ContentAlignment.MiddleLeft;
        statusStrip.Items.AddRange([_statusText, _deviceActivity]);

        var workspace = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ShellBackColor
        };
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        workspace.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        workspace.Controls.Add(BuildAppHeader(), 0, 0);
        workspace.Controls.Add(_pageHost, 0, 1);
        workspace.Controls.Add(statusStrip, 0, 2);

        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ShellBackColor
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.Controls.Add(BuildSidebar(), 0, 0);
        shell.Controls.Add(workspace, 1, 0);
        Controls.Add(shell);
        ShowPage(0);
    }

    private Control BuildAppHeader()
    {
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(28, 0, 28, 0),
            BackColor = ShellBackColor
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _pageTitle.TextAlign = ContentAlignment.BottomLeft;
        _pageTitle.Font = new Font("Segoe UI Semibold", 16.5F);
        _pageTitle.ForeColor = TextColor;
        _pageTitle.Margin = new Padding(0);

        var actions = new FlowLayoutPanel
        {
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6),
            WrapContents = false
        };
        _pollButton = Button("Lấy log từ máy", async (_, _) => await PollNowAsync(), primary: true, glyph: Glyphs.Download);
        _pushButton = Button("Đẩy toàn bộ log chờ", async (_, _) => await PushNowAsync(), primary: true, glyph: Glyphs.Upload);
        _pushButton.AccessibleDescription = "Gửi toàn bộ hàng đợi, kể cả các log ngoài kết quả tìm kiếm.";
        _pollButton.Margin = _pushButton.Margin = new Padding(0);
        actions.Controls.AddRange([_pollButton, _pushButton]);

        var heading = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Margin = new Padding(0, 0, 16, 0), Padding = new Padding(0, 14, 0, 4)
        };
        heading.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        heading.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        _pageDescription.Margin = new Padding(1, 0, 0, 0);
        heading.Controls.Add(_pageTitle, 0, 0);
        heading.Controls.Add(_pageDescription, 0, 1);
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(actions, 1, 0);
        return header;
    }

    private Control BuildSidebar()
    {
        var sidebar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 13, 14),
            BackColor = SidebarBackColor
        };
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 196));
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(CardBorderColor);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var brand = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(8, 16, 0, 14)
        };
        brand.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        brand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        brand.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        brand.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

        var sidebarLogo = Icon?.ToBitmap();
        Disposed += (_, _) => sidebarLogo?.Dispose();
        var mark = new PictureBox
        {
            Image = sidebarLogo,
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(32, 32),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0)
        };
        brand.Controls.Add(mark, 0, 0);
        brand.SetRowSpan(mark, 2);
        brand.Controls.Add(new Label
        {
            Text = "HOFFICE",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
            ForeColor = TextColor,
            TextAlign = ContentAlignment.BottomLeft,
            Margin = new Padding(0)
        }, 1, 0);
        brand.Controls.Add(new Label
        {
            Text = "Đồng bộ chấm công",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.25F),
            ForeColor = MutedTextColor,
            TextAlign = ContentAlignment.TopLeft,
            Margin = new Padding(0)
        }, 1, 1);

        var navigation = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = _pages.Count + 3,
            Margin = new Padding(0)
        };
        var row = 0;
        foreach (var (section, pages) in new (string Section, Page[] Pages)[]
        {
            ("VẬN HÀNH", [Page.Overview, Page.Pending, Page.Search, Page.History]),
            ("CẤU HÌNH", [Page.Devices, Page.Api]),
            ("CHẨN ĐOÁN", [Page.Support])
        })
        {
            navigation.RowStyles.Add(new RowStyle(SizeType.Absolute, row == 0 ? 26 : 36));
            navigation.Controls.Add(new Label
            {
                Text = section, Dock = DockStyle.Fill, ForeColor = SubtleTextColor,
                Font = new Font("Segoe UI", 7.75F, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft, Margin = new Padding(12, 0, 0, 6)
            }, 0, row++);
            foreach (var page in pages)
            {
                navigation.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
                navigation.Controls.Add(SideNavButton(_pages[(int)page].Title, (int)page, PageGlyph(page)), 0, row++);
            }
        }

        sidebar.Controls.Add(brand, 0, 0);
        sidebar.Controls.Add(navigation, 0, 1);
        sidebar.Controls.Add(BuildSyncStatusCard(), 0, 2);
        return sidebar;
    }

    private static string PageGlyph(Page page) => page switch
    {
        Page.Overview => Glyphs.Home,
        Page.Pending => Glyphs.Queue,
        Page.Search => Glyphs.Search,
        Page.History => Glyphs.History,
        Page.Devices => Glyphs.Devices,
        Page.Api => Glyphs.Link,
        _ => Glyphs.Help
    };

    /// <summary>Background sync, API and last-run status, visible on every page.</summary>
    private Control BuildSyncStatusCard()
    {
        var card = new FlatCard { Dock = DockStyle.Fill, BackColor = SoftColor, Padding = new Padding(14, 12, 12, 10), Margin = new Padding(0) };
        var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, BackColor = SoftColor, Margin = new Padding(0) };
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        rows.Controls.Add(new Label
        {
            Text = "TRẠNG THÁI ĐỒNG BỘ", Dock = DockStyle.Fill, ForeColor = SubtleTextColor,
            Font = new Font("Segoe UI", 7.75F, FontStyle.Bold), TextAlign = ContentAlignment.TopLeft, Margin = new Padding(0)
        }, 0, 0);
        var row = 1;
        foreach (var (caption, value) in new[]
        {
            ("Dịch vụ nền", _serviceStatusValue), ("API chấm công", _apiStatusValue), ("Lần chạy gần nhất", _lastSyncValue)
        })
        {
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            rows.Controls.Add(new Label
            {
                Text = caption, Dock = DockStyle.Fill, ForeColor = MutedTextColor, Font = new Font("Segoe UI", 8.25F),
                TextAlign = ContentAlignment.BottomLeft, Margin = new Padding(0)
            }, 0, row++);
            value.AutoSize = false;
            value.Dock = DockStyle.Fill;
            value.AutoEllipsis = true;
            value.Margin = new Padding(0);
            value.TextAlign = ContentAlignment.TopLeft;
            rows.Controls.Add(value, 0, row++);
        }

        card.Controls.Add(rows);
        return card;
    }

    private NavButton SideNavButton(string text, int pageIndex, string glyph)
    {
        var button = new NavButton
        {
            Text = text,
            Glyph = glyph,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 2),
            Font = new Font("Segoe UI", 9.75F),
            Tag = pageIndex
        };
        if ((Page)pageIndex == Page.Support)
        {
            button.BadgeColor = StatusErrorColor;
        }

        button.Click += (_, _) => ShowPage(pageIndex);
        _menuButtons.Add(button);
        return button;
    }

    private NavButton NavFor(Page page) => _menuButtons.First(button => (int)button.Tag! == (int)page);

    private Control MetricCard(string title, Label value, Label hint, string glyph, PillKind kind, Page page)
    {
        var card = new FlatCard { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 14, 12) };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            BackColor = SurfaceColor
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));

        value.AutoSize = false;
        value.Dock = DockStyle.Fill;
        value.Margin = new Padding(0);
        value.Font = new Font("Segoe UI", 20F, FontStyle.Bold);
        value.ForeColor = TextColor;
        value.TextAlign = ContentAlignment.MiddleLeft;

        layout.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            ForeColor = MutedTextColor,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0)
        }, 0, 0);
        var tile = new IconTile(glyph, kind) { Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = new Padding(0) };
        layout.Controls.Add(tile, 1, 0);
        layout.SetRowSpan(tile, 2);
        layout.Controls.Add(value, 0, 1);
        layout.Controls.Add(hint, 0, 2);
        layout.SetColumnSpan(hint, 2);
        card.Controls.Add(layout);
        card.MakeClickable(() => ShowPage((int)page), $"{title}. Mở trang {_pages[(int)page].Title}");
        return card;
    }

    private static Panel CardPanel(Padding padding)
    {
        return CardPanel(padding, new Padding(0));
    }

    private static Panel CardPanel(Padding padding, Padding margin) => new FlatCard
    {
        Dock = DockStyle.Fill,
        Padding = padding,
        Margin = margin
    };

    private void ShowPage(int pageIndex)
    {
        if (pageIndex == _currentPage)
        {
            return;
        }

        if (_currentPage >= 0)
        {
            _pages[_currentPage].View.Hide();
        }

        var page = _pages[pageIndex];
        page.View.Show();
        _pageTitle.Text = page.Title;
        _pageDescription.Text = page.Description;
        _currentPage = pageIndex;
        _pollButton.Visible = (Page)pageIndex is Page.Overview or Page.Devices;
        _pushButton.Visible = (Page)pageIndex == Page.Pending;
        if ((Page)pageIndex == Page.Pending)
        {
            RefreshOverview();
            RefreshPendingList();
        }

        foreach (var button in _menuButtons)
        {
            button.Selected = (int)button.Tag! == pageIndex;
        }
    }

    private Panel BuildOverviewTab()
    {
        var tab = new Panel { Dock = DockStyle.Fill, BackColor = ShellBackColor };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1,
            Padding = new Padding(28, 12, 28, 20)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 124));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var metrics = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1,
            Margin = new Padding(0, 0, 0, 16)
        };
        var cards = new[]
        {
            MetricCard("Thiết bị hoạt động", _activeDeviceValue, _activeHint, Glyphs.Devices, PillKind.Accent, Page.Devices),
            MetricCard("Log chờ gửi", _pendingValue, _pendingHint, Glyphs.Queue, PillKind.Warning, Page.Pending),
            MetricCard("Đã đẩy hôm nay", _sentTodayValue, _sentHint, Glyphs.Upload, PillKind.Success, Page.History),
            MetricCard("Thiết bị có lỗi", _errorDeviceValue, _errorHint, Glyphs.Error, PillKind.Danger, Page.Support)
        };
        for (var column = 0; column < cards.Length; column++)
        {
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            cards[column].Margin = new Padding(column == 0 ? 0 : 7, 0, column == cards.Length - 1 ? 0 : 7, 0);
            metrics.Controls.Add(cards[column], column, 0);
        }

        var nextStep = new FlatCard
        {
            Dock = DockStyle.Fill, BackColor = AccentTintColor, BorderColor = AccentTintColor,
            Padding = new Padding(20, 12, 16, 12), Margin = new Padding(0, 0, 0, 16)
        };
        var nextStepLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new Padding(0), BackColor = AccentTintColor
        };
        nextStepLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        nextStepLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        nextStepLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        nextStepLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        _overviewActionTitle.Dock = DockStyle.Fill;
        _overviewActionTitle.TextAlign = ContentAlignment.BottomLeft;
        _overviewActionDescription.TextAlign = ContentAlignment.TopLeft;
        _overviewActionTitle.Margin = _overviewActionDescription.Margin = new Padding(0);
        _overviewActionButton = Button("Mở thiết bị", (_, _) => ShowPage((int)(_overviewDestination switch
        {
            AttendancePage.Api => Page.Api, AttendancePage.Pending => Page.Pending,
            AttendancePage.History => Page.History, _ => Page.Devices
        })), primary: true, glyph: Glyphs.Forward);
        _overviewActionButton.Anchor = AnchorStyles.Right;
        _overviewActionButton.Margin = new Padding(12, 0, 0, 0);
        nextStepLayout.Controls.Add(_overviewActionTitle, 0, 0);
        nextStepLayout.Controls.Add(_overviewActionDescription, 0, 1);
        nextStepLayout.Controls.Add(_overviewActionButton, 1, 0);
        nextStepLayout.SetRowSpan(_overviewActionButton, 2);
        nextStep.Controls.Add(nextStepLayout);

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0)
        };
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var tableHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2,
            Margin = new Padding(0), Padding = new Padding(19, 12, 19, 12)
        };
        tableHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tableHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        _homeTitle.Dock = DockStyle.Fill;
        tableHeader.Controls.Add(_homeTitle, 0, 0);
        _homeSearchText.TextChanged += (_, _) => RefreshHome();
        _homeSearchText.PlaceholderText = "Tìm thiết bị, cửa hàng hoặc IP";
        _homeSearchText.AccessibleName = "Tìm thiết bị, cửa hàng hoặc IP";
        tableHeader.Controls.Add(SearchFrame(_homeSearchText), 1, 0);
        table.Controls.Add(tableHeader, 0, 0);
        table.Controls.Add(_homeGrid, 0, 1);
        var tableCard = CardPanel(new Padding(1));
        tableCard.Controls.Add(table);

        layout.Controls.Add(metrics, 0, 0);
        layout.Controls.Add(nextStep, 0, 1);
        layout.Controls.Add(tableCard, 0, 2);
        tab.Controls.Add(layout);
        return tab;
    }

    private Panel BuildDevicesTab()
    {
        var tab = new Panel { Dock = DockStyle.Fill, BackColor = ShellBackColor };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(28, 12, 28, 20),
            BackColor = ShellBackColor
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 410));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _devicesGrid.SelectionChanged += (_, _) => LoadSelectedDeviceIntoForm();
        var gridPanel = CardPanel(new Padding(1), new Padding(0, 0, 14, 0));
        var deviceTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0)
        };
        deviceTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        deviceTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var deviceHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            Padding = new Padding(15, 0, 15, 0), Margin = new Padding(0)
        };
        deviceHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        deviceHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var deviceTitle = SectionTitle("Thiết bị đã cấu hình");
        deviceTitle.Dock = DockStyle.Fill;
        deviceTitle.Margin = new Padding(0, 0, 6, 0);
        var addDevice = Button("Thêm thiết bị", (_, _) => NewDevice(), glyph: Glyphs.Add);
        addDevice.Anchor = AnchorStyles.Right;
        addDevice.Margin = new Padding(0);
        deviceHeader.Controls.Add(deviceTitle, 0, 0);
        deviceHeader.Controls.Add(addDevice, 1, 0);
        deviceTable.Controls.Add(deviceHeader, 0, 0);
        deviceTable.Controls.Add(_devicesGrid, 0, 1);
        gridPanel.Controls.Add(deviceTable);
        layout.Controls.Add(gridPanel, 0, 0);

        var form = FormGrid();
        AddFieldRow(form, ("Mã thiết bị", _deviceIdText), ("Mã cửa hàng", _storeCodeText));
        AddFieldRow(form, ("Tên thiết bị", _deviceNameText));
        AddFieldRow(form, ("Nguồn dữ liệu", _deviceTypeInput));
        AddFieldRow(form, ("IP hoặc hostname", _ipAddressText));
        AddFieldRow(form, ("Cổng", _portInput), ("Mật khẩu kết nối", _passwordInput));
        AddCheckRow(form, _deviceActiveCheck);

        var buttons = ActionRow(new Padding(0));
        buttons.Controls.Add(Button("Lưu thiết bị", (_, _) => SaveDevice(), primary: true, glyph: Glyphs.Save));
        buttons.Controls.Add(Button("Kiểm tra kết nối", async (_, _) => await TestDeviceAsync(), glyph: Glyphs.Connect));
        buttons.Controls.Add(Button("Xóa thiết bị", (_, _) => DeleteSelectedDevice(), glyph: Glyphs.Delete, danger: true));
        buttons.Controls.Add(Button("Làm mới", (_, _) => RefreshDevices(), glyph: Glyphs.Refresh));
        layout.Controls.Add(SettingsCard("Cấu hình thiết bị", form, buttons, new Padding(0)), 1, 0);

        tab.Controls.Add(layout);
        return tab;
    }

    private Panel BuildApiTab()
    {
        var tab = new Panel { Dock = DockStyle.Fill, BackColor = ShellBackColor };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            Padding = new Padding(28, 12, 28, 20)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 340));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var api = FormGrid();
        AddFieldRow(api, ("URL đồng bộ", _apiUrlText));
        var keyRow = api.RowCount;
        AddFieldRow(api, ("Mã bảo mật 1Office (key)", _oneOfficeKeyInput));
        var tokenRow = api.RowCount;
        AddFieldRow(api, ("API token (tùy chọn)", _apiTokenText));
        AddFieldRow(api, ("Thời gian chờ (giây)", _apiTimeoutInput));
        _apiUrlText.PlaceholderText = "https://…/timekeep/attendance/service";

        void UpdateCredentialField()
        {
            var url = _apiUrlText.Text.Trim();
            var showKey = url.Length == 0 || ApiSettings.IsOneOfficeUrl(url);
            const int fieldHeight = FieldLabelHeight + InputHeight + FieldSpacing;
            api.GetControlFromPosition(0, keyRow)!.Visible = showKey;
            api.RowStyles[keyRow].Height = showKey ? fieldHeight : 0;
            api.GetControlFromPosition(0, tokenRow)!.Visible = !showKey;
            api.RowStyles[tokenRow].Height = showKey ? 0 : fieldHeight;
        }

        _apiUrlText.TextChanged += (_, _) => UpdateCredentialField();
        UpdateCredentialField();

        var schedule = FormGrid();
        AddFieldRow(schedule, ("Lấy log mỗi (phút)", _syncIntervalInput), ("Đẩy log mỗi (phút)", _pushIntervalInput));
        AddFieldRow(schedule, ("Số ngày đọc lùi", _readBackDaysInput), ("Số log mỗi lô", _pushBatchSizeInput));
        AddCheckRow(schedule, _autoPushCheck);

        var apiActions = ActionRow(new Padding(0));
        apiActions.Controls.Add(Button("Lưu API", (_, _) => SaveSettings("Đã lưu cấu hình API.",
            () => _store.SaveApiSettings(ReadApiSettingsFromForm())), primary: true, glyph: Glyphs.Save));
        apiActions.Controls.Add(Button("Kiểm tra API", async (_, _) => await TestApiAsync(), glyph: Glyphs.Connect));
        var scheduleActions = ActionRow(new Padding(0));
        scheduleActions.Controls.Add(Button("Lưu lịch", (_, _) => SaveSettings("Đã lưu lịch đồng bộ.", () =>
            _store.SaveSyncSettings((int)_syncIntervalInput.Value, (int)_pushIntervalInput.Value,
                (int)_readBackDaysInput.Value, (int)_pushBatchSizeInput.Value, _autoPushCheck.Checked)), primary: true, glyph: Glyphs.Save));
        layout.Controls.Add(SettingsCard("API chấm công", api, apiActions, new Padding(0, 0, 6, 0)), 0, 0);
        layout.Controls.Add(SettingsCard("Lịch đồng bộ", schedule, scheduleActions, new Padding(6, 0, 0, 0)), 1, 0);
        tab.Controls.Add(layout);
        return tab;
    }

    private static Panel SettingsCard(string title, Control form, Control actions, Padding margin)
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0)
        };
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(SectionTitle(title), 0, 0);

        var fields = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0) };
        fields.Controls.Add(form);
        content.Controls.Add(fields, 0, 1);

        actions.Padding = new Padding(0, 12, 0, 0);
        actions.Paint += (sender, e) =>
        {
            var footer = (Control)sender!;
            using var pen = new Pen(CardBorderColor);
            e.Graphics.DrawLine(pen, 0, 0, footer.ClientSize.Width, 0);
        };
        content.Controls.Add(actions, 0, 2);

        var card = CardPanel(new Padding(16, 14, 16, 8), margin);
        card.Controls.Add(content);
        return card;
    }

    private Panel BuildHistoryTab()
    {
        var tab = new Panel { Dock = DockStyle.Fill, BackColor = ShellBackColor };
        tab.Controls.Add(BuildGridPanel(_historyGrid, Button("Làm mới", (_, _) => RefreshHistory(), glyph: Glyphs.Refresh)));
        return tab;
    }

    private Panel BuildSearchTab()
    {
        var tab = new Panel { Dock = DockStyle.Fill, BackColor = ShellBackColor };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            ColumnCount = 1,
            Padding = new Padding(28, 12, 28, 20),
            BackColor = ShellBackColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 136));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterContent = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2
        };
        filterContent.Controls.Add(SectionTitle("Tìm kiếm dữ liệu chấm công"), 0, 0);

        var filters = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(0, 8, 0, 0)
        };

        void AddFilter(string label, Control control, int width)
        {
            var field = LabeledInput(label, control);
            field.Dock = DockStyle.None;
            field.Size = new Size(width, FieldLabelHeight + InputHeight);
            field.Margin = new Padding(0, 0, FieldSpacing, 0);
            filters.Controls.Add(field);
        }

        AddFilter("Mã nhân viên", _searchEmployeeText, 205);
        AddFilter("Từ ngày", _searchFromDate, 190);
        AddFilter("Đến ngày", _searchToDate, 190);

        var searchButton = Button("Tìm kiếm", (_, _) => RefreshPending(), primary: true, glyph: Glyphs.Search);
        searchButton.Width = 110;
        searchButton.Margin = new Padding(0, FieldLabelHeight, 0, 0);
        filters.Controls.Add(searchButton);
        filterContent.Controls.Add(filters, 0, 1);

        var filterCard = CardPanel(new Padding(14), new Padding(0, 0, 0, 12));
        filterCard.Controls.Add(filterContent);

        var gridCard = CardPanel(new Padding(1));
        gridCard.Controls.Add(_pendingGrid);

        layout.Controls.Add(filterCard, 0, 0);
        layout.Controls.Add(gridCard, 0, 1);
        tab.Controls.Add(layout);
        return tab;
    }

    private Panel BuildPendingTab()
    {
        var tab = new Panel { Dock = DockStyle.Fill, BackColor = ShellBackColor };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(28, 12, 28, 20)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var actions = ActionRow(new Padding(0));
        _pendingSearchText.PlaceholderText = "Tìm nhân viên, máy, cửa hàng, ngày giờ";
        _pendingSearchText.AccessibleName = _pendingSearchText.PlaceholderText;
        _pendingSearchText.TextChanged += (_, _) =>
        {
            _pendingOffset = 0;
            RefreshPendingList();
        };
        var search = SearchFrame(_pendingSearchText);
        search.Width = 372;
        search.Margin = new Padding(0, 0, 8, 8);
        _clearPendingButton = Button("Xóa toàn bộ log chờ", (_, _) => ClearPendingLogs(), glyph: Glyphs.Delete, danger: true);
        actions.Controls.AddRange([search, Button("Làm mới", (_, _) => RefreshDynamicData(), glyph: Glyphs.Refresh), _clearPendingButton]);
        var actionCard = CardPanel(new Padding(12, 10, 12, 2), new Padding(0, 0, 0, 10));
        actionCard.Controls.Add(actions);

        _previousPendingButton = Button("Trang trước", (_, _) => MovePendingPage(-PendingPageSize), glyph: Glyphs.ChevronLeft);
        _nextPendingButton = Button("Trang sau", (_, _) => MovePendingPage(PendingPageSize), glyph: Glyphs.ChevronRight);
        var pager = ActionRow(new Padding(0, 8, 0, 0));
        _pendingPageLabel.Margin = new Padding(0, 0, 12, 8);
        pager.Controls.AddRange([_pendingPageLabel, _previousPendingButton, _nextPendingButton]);

        var gridCard = CardPanel(new Padding(1));
        gridCard.Controls.Add(_pendingAllGrid);
        layout.Controls.Add(actionCard, 0, 0);
        layout.Controls.Add(gridCard, 0, 1);
        layout.Controls.Add(pager, 0, 2);
        tab.Controls.Add(layout);
        return tab;
    }

    private void UpdatePendingActions()
    {
        _clearPendingButton.Enabled = !_sendingLogs && _pendingCount > 0;
        if (_pushButton is not null)
        {
            _pushButton.Enabled = _clearPendingButton.Enabled;
        }
    }

    private void MovePendingPage(int distance)
    {
        _pendingOffset = Math.Max(0, _pendingOffset + distance);
        RefreshPendingList();
    }

    private Panel BuildErrorsTab()
    {
        var tab = new Panel { Dock = DockStyle.Fill, BackColor = ShellBackColor };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1,
            Padding = new Padding(28, 12, 28, 20),
            BackColor = ShellBackColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 128));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));

        var actionContent = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2
        };
        actionContent.Controls.Add(SectionTitle("Công cụ vận hành"), 0, 0);

        var actions = ActionRow(new Padding(0, 8, 0, 0));
        actions.Controls.Add(Button("Cài driver", async (_, _) => await InstallDeviceDriverAsync(), glyph: Glyphs.Settings));
        actions.Controls.Add(Button("Cài hoặc cập nhật dịch vụ", async (_, _) => await InstallServiceAsync(), glyph: Glyphs.Download));
        actions.Controls.Add(Button("Khởi động lại dịch vụ", async (_, _) => await RestartServiceAsync(), glyph: Glyphs.Sync));
        actions.Controls.Add(Button("Mở thư mục log", (_, _) => OpenDataFolder(), glyph: Glyphs.Folder));
        actions.Controls.Add(Button("Làm mới", (_, _) => RefreshDynamicData(), glyph: Glyphs.Refresh));
        actionContent.Controls.Add(actions, 0, 1);

        var actionCard = CardPanel(new Padding(14), new Padding(0, 0, 0, 12));
        actionCard.Controls.Add(actionContent);

        var errorCard = SupportPanel("Lỗi đồng bộ", _errorsGrid, new Padding(0, 0, 0, 12));
        var outputCard = SupportPanel("Nhật ký vận hành", _outputText, new Padding(0));

        layout.Controls.Add(actionCard, 0, 0);
        layout.Controls.Add(errorCard, 0, 1);
        layout.Controls.Add(outputCard, 0, 2);
        tab.Controls.Add(layout);
        return tab;
    }

    private static Panel SupportPanel(string title, Control content, Padding margin)
    {
        var card = CardPanel(new Padding(1), margin);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var label = SectionTitle(title);
        label.Dock = DockStyle.Fill;
        label.Padding = new Padding(15, 0, 0, 0);
        layout.Controls.Add(label, 0, 0);
        layout.Controls.Add(content, 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    private static Control BuildGridPanel(DataGridView grid, params Button[] buttons)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            ColumnCount = 1,
            Padding = new Padding(28, 12, 28, 20),
            BackColor = ShellBackColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var actions = ActionRow(new Padding(0));
        actions.Controls.AddRange(buttons);
        var actionCard = CardPanel(new Padding(14), new Padding(0, 0, 0, 12));
        actionCard.Controls.Add(actions);

        var gridCard = CardPanel(new Padding(1));
        gridCard.Controls.Add(grid);

        layout.Controls.Add(actionCard, 0, 0);
        layout.Controls.Add(gridCard, 0, 1);
        return layout;
    }

    private async Task PollNowAsync()
    {
        if (_readingDevices)
        {
            return;
        }

        _readingDevices = true;
        _pollButton.Enabled = false;
        _deviceActivity.Text = "Đang lấy log từ thiết bị…";
        _deviceActivity.Visible = true;
        try
        {
            var result = await _syncEngine.PollDevicesAsync(CancellationToken.None, AppendOutput);
            var message = result.DeviceCount == 0 ? "Chưa có thiết bị đang hoạt động." :
                result.Success ? $"Đã đọc {result.TotalRead:N0} log. Thêm {result.PendingCreated:N0} log vào hàng đợi." :
                $"Lấy log có lỗi. Đã thêm {result.PendingCreated:N0} log vào hàng đợi. Xem chi tiết trong Hỗ trợ.";
            AppendOutput(message);
            RefreshDynamicData(refreshDevices: false);
            if (!_sendingLogs && !UseWaitCursor)
            {
                SetStatus(message, result.DeviceCount == 0 ? StatusBusyColor :
                    result.Success ? StatusReadyColor : StatusErrorColor);
            }
        }
        catch (Exception ex)
        {
            AppendOutput(ex.Message);
            if (!_sendingLogs && !UseWaitCursor)
            {
                SetStatus(ex.Message, StatusErrorColor);
            }
        }
        finally
        {
            _readingDevices = false;
            _pollButton.Enabled = true;
            _deviceActivity.Visible = false;
        }
    }

    private Task PushNowAsync() => SendLogsAsync("Đang đẩy toàn bộ log chờ…",
        () => _syncEngine.PushPendingAsync(CancellationToken.None, AppendOutput));

    private async Task SendLogsAsync(string starting, Func<Task<SyncRunResult>> send)
    {
        if (_sendingLogs)
        {
            return;
        }

        _sendingLogs = true;
        UpdatePendingActions();
        try
        {
            SetStatus(starting, StatusBusyColor);
            var result = await send();
            RefreshDynamicData(refreshDevices: false);
            var summary = $"Đã gửi {result.TotalSent:N0} log, còn chờ {_pendingCount:N0}.";
            var message = result.Success ? summary : $"{result.Message} {summary}";
            AppendOutput(message);
            SetStatus(message, result.Success ? StatusReadyColor : StatusErrorColor);
        }
        catch (Exception ex)
        {
            AppendOutput(ex.Message);
            SetStatus(ex.Message, StatusErrorColor);
        }
        finally
        {
            _sendingLogs = false;
            UpdatePendingActions();
        }
    }

    private async Task TestApiAsync()
    {
        await RunBusyAsync("Đang kiểm tra API…", async () =>
        {
            var client = new AttendanceApiClient(ReadApiSettingsFromForm(), _store);
            var result = await client.TestAsync(CancellationToken.None);
            var message = result.Success ? "API phản hồi thành công." : $"Kiểm tra API thất bại. {result.Message}";
            AppendOutput(message);
            SetStatus(message, result.Success ? StatusReadyColor : StatusErrorColor);
        });
    }

    private async Task TestDeviceAsync()
    {
        await RunBusyAsync("Đang test thiết bị...", async () =>
        {
            var device = ReadDeviceFromForm();
            var result = await _deviceClient.TestConnectionAsync(device, CancellationToken.None);
            AppendOutput(result.Success ? $"Kiểm tra thiết bị thành công. {result.Message}" : $"Kiểm tra thiết bị thất bại. {result.Message}");
            SetStatus(result.Message, result.Success ? StatusReadyColor : StatusErrorColor);
            if (!result.Success && IsMissingZkSdk(result.Message))
            {
                var confirm = MessageBox.Show(
                    $"{result.Message}{Environment.NewLine}{Environment.NewLine}App có thể tự tìm và cài driver. Bấm Yes để cài ngay.",
                    "Thiếu driver",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (confirm == DialogResult.Yes)
                {
                    await InstallDeviceDriverCoreAsync();
                }

                return;
            }

            MessageBox.Show(result.Message, result.Success ? "Thành công" : "Lỗi", MessageBoxButtons.OK,
                result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        });
    }

    private async Task InstallDeviceDriverAsync()
    {
        await RunBusyAsync("Đang cài driver...", InstallDeviceDriverCoreAsync);
    }

    private async Task InstallDeviceDriverCoreAsync()
    {
        var deviceType = Convert.ToString(_deviceTypeInput.SelectedValue);
        if (AttendanceDeviceTypes.Normalize(deviceType) == AttendanceDeviceTypes.ZkRonaldJack)
        {
            await InstallZkSdkCoreAsync();
            return;
        }

        var deviceTypeName = AttendanceDeviceTypes.GetDisplayName(deviceType);
        var message = $"Loại máy {deviceTypeName} chưa có bộ cài driver tự động trong bản này. Cần bổ sung SDK/giao thức của hãng trước.";
        AppendOutput(message);
        MessageBox.Show(message, "Chưa hỗ trợ driver", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async Task InstallZkSdkCoreAsync()
    {
        if (ZkSdkInstaller.IsRegistered())
        {
            AppendOutput("SDK ZK đã sẵn sàng.");
            MessageBox.Show("SDK ZK đã sẵn sàng. Hãy bấm Test kết nối lại.", "SDK ZK", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        AppendOutput("Đang tìm nhanh SDK ZK (sdk.zip hoặc zkemkeeper.dll)...");
        var dllPath = await Task.Run(() => ZkSdkInstaller.FindSdkSource(TimeSpan.FromSeconds(3)));
        if (string.IsNullOrWhiteSpace(dllPath))
        {
            AppendOutput("Không tìm thấy SDK ZK tự động, mở cửa sổ chọn file.");
            MessageBox.Show(
                "Không tìm thấy driver gốc tự động. Hãy chọn sdk.zip hoặc zkemkeeper.dll trong thư mục cài phần mềm/SDK của nhà cung cấp, ví dụ DTC Software, ZK hoặc ZKTeco.",
                "Chọn driver",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            using var dialog = new OpenFileDialog
            {
                Title = "Chọn sdk.zip hoặc zkemkeeper.dll",
                Filter = "ZK SDK (sdk.zip; zkemkeeper.dll)|sdk.zip;zkemkeeper.dll|ZIP files (*.zip)|*.zip|DLL files (*.dll)|*.dll|All files (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                AppendOutput("Chưa chọn SDK ZK.");
                return;
            }

            dllPath = dialog.FileName;
        }

        AppendOutput($"Đang cài SDK ZK từ {dllPath}.");
        var result = await Task.Run(() => ZkSdkInstaller.RegisterSdk(dllPath));
        AppendOutput(result.Success ? $"Cài SDK ZK thành công: {result.Message}" : $"Cài SDK ZK lỗi: {result.Message}");

        MessageBox.Show(
            result.Message,
            result.Success ? "Cài SDK ZK thành công" : "Cài SDK ZK lỗi",
            MessageBoxButtons.OK,
            result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private async Task RestartServiceAsync()
    {
        await RunBusyAsync("Đang restart service...", async () =>
        {
            if (!ServiceInstaller.IsServiceInstalled())
            {
                var confirm = MessageBox.Show(
                    "Service nền chưa được cài vào Windows. Bạn có muốn cài ngay không?",
                    "Chưa cài service",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (confirm == DialogResult.Yes)
                {
                    await InstallServiceAsync();
                }

                return;
            }

            await Task.Run(ServiceInstaller.LaunchElevatedRestart);
            await Task.Delay(1200);
            AppendServiceStatus("Đã gửi lệnh restart service");
            RefreshOverview();
        });
    }

    private async Task InstallServiceAsync()
    {
        if (ServiceInstaller.IsServiceInstalled())
        {
            var confirm = MessageBox.Show(
                "Service nền đã được cài. Bạn có muốn cập nhật service sang file app hiện tại không?",
                "Cập nhật service",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes)
            {
                RefreshOverview();
                return;
            }
        }

        await RunBusyAsync("Đang cài service...", async () =>
        {
            await Task.Run(ServiceInstaller.LaunchElevatedInstall);
            await Task.Delay(1200);
            AppendServiceStatus("Đã cài/cập nhật service nền");
            RefreshOverview();
        });
    }

    private async Task OfferServiceInstallIfMissingAsync()
    {
        if (_serviceInstallPromptShown || ServiceInstaller.IsServiceInstalled())
        {
            return;
        }

        _serviceInstallPromptShown = true;
        var confirm = MessageBox.Show(
            "Service nền chưa được cài. Cài service để app tự đồng bộ kể cả khi không mở giao diện?",
            "Cài service nền",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            await InstallServiceAsync();
        }
    }

    private void OpenDataFolder()
    {
        AppPaths.EnsureDirectories();
        Process.Start(new ProcessStartInfo
        {
            FileName = AppPaths.DataDirectory,
            UseShellExecute = true
        });
    }

    private void AppendServiceStatus(string action)
    {
        try
        {
            var status = ServiceInstaller.GetServiceStatus();
            if (status is null)
            {
                AppendOutput($"{action}, nhưng Windows chưa thấy service {AppPaths.ServiceName}.");
                return;
            }

            if (status == ServiceControllerStatus.Running)
            {
                AppendOutput($"{action}. Service đang Running.");
                return;
            }

            AppendOutput($"{action}, nhưng service hiện đang {status}. Nếu dịch vụ vẫn dừng, chọn Cài hoặc cập nhật dịch vụ trong Hỗ trợ.");
        }
        catch (Exception ex)
        {
            AppendOutput($"{action}, nhưng chưa đọc được trạng thái service: {ex.Message}");
        }
    }

    private void NewDevice()
    {
        _devicesGrid.CurrentCell = null;
        _devicesGrid.ClearSelection();
        _deviceIdText.Clear();
        _deviceNameText.Clear();
        _storeCodeText.Clear();
        _deviceTypeInput.SelectedValue = AttendanceDeviceTypes.ZkRonaldJack;
        _ipAddressText.Clear();
        _portInput.Value = 4370;
        _passwordInput.Value = 0;
        _deviceActiveCheck.Checked = true;
        _deviceIdText.Focus();
    }

    private void SaveDevice()
    {
        try
        {
            var device = ReadDeviceFromForm();
            if (string.IsNullOrWhiteSpace(device.DeviceId) || string.IsNullOrWhiteSpace(device.IpAddress))
            {
                MessageBox.Show("Device ID và IP là bắt buộc.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _store.SaveDevice(device);
            var message = $"Đã lưu thiết bị {device.DeviceId}.";
            AppendOutput(message);
            SetStatus(message, StatusReadyColor);
            RefreshDevices();
            RefreshOverview();
            RefreshHome();
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void DeleteSelectedDevice()
    {
        if (_devicesGrid.CurrentRow?.DataBoundItem is not Device device || device.Id <= 0)
        {
            return;
        }

        var confirm = MessageBox.Show(
            $"Xóa thiết bị {device.DeviceId}?",
            "Xác nhận",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _store.DeleteDevice(device.Id);
        AppendOutput($"Đã xóa thiết bị {device.DeviceId}.");
        RefreshDevices();
        RefreshOverview();
    }

    private void ClearPendingLogs()
    {
        var confirm = MessageBox.Show(
            "Xóa toàn bộ log chờ, kể cả các log ngoài kết quả tìm kiếm?",
            "Xóa toàn bộ log chờ",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        try
        {
            _store.ClearAllPendingLogs();
            RefreshPending();
            RefreshOverview();
            RefreshPendingList();
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void LoadSettingsIntoForm()
    {
        var settings = _store.GetApiSettings();
        _apiUrlText.Text = settings.ApiUrl;
        _apiTokenText.Text = settings.ApiToken;
        _oneOfficeKeyInput.Value = settings.OneOfficeKey;
        _apiTimeoutInput.Value = Math.Clamp(settings.TimeoutSeconds, 1, 300);
        _syncIntervalInput.Value = Math.Clamp(_store.GetPollIntervalMinutes(), 1, 1440);
        _pushIntervalInput.Value = Math.Clamp(_store.GetPushIntervalMinutes(), 1, 1440);
        _pushBatchSizeInput.Value = Math.Clamp(_store.GetPushBatchSize(), 1, 5000);
        _readBackDaysInput.Value = Math.Clamp(_store.GetReadBackDays(), 0, 365);
        _autoPushCheck.Checked = _store.GetAutoPushEnabled();
        _searchFromDate.Value = DateTime.Today.AddDays(-Math.Max(1, (int)_readBackDaysInput.Value));
        _searchToDate.Value = DateTime.Today;
    }

    private void SaveSettings(string message, Action save)
    {
        try
        {
            save();
            RefreshOverview();
            AppendOutput(message);
            SetStatus(message, StatusReadyColor);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, StatusErrorColor);
        }
    }

    private ApiSettings ReadApiSettingsFromForm() => new()
    {
        ApiUrl = _apiUrlText.Text.Trim(),
        ApiToken = _apiTokenText.Text.Trim(),
        OneOfficeKey = _oneOfficeKeyInput.Value.Trim(),
        TimeoutSeconds = (int)_apiTimeoutInput.Value
    };

    private Device ReadDeviceFromForm() => new()
    {
        DeviceId = _deviceIdText.Text.Trim(),
        DeviceName = _deviceNameText.Text.Trim(),
        StoreCode = _storeCodeText.Text.Trim(),
        DeviceType = Convert.ToString(_deviceTypeInput.SelectedValue) ?? AttendanceDeviceTypes.ZkRonaldJack,
        IpAddress = _ipAddressText.Text.Trim(),
        Port = (int)_portInput.Value,
        Password = (int)_passwordInput.Value,
        IsActive = _deviceActiveCheck.Checked
    };

    private void LoadSelectedDeviceIntoForm()
    {
        if (_loadingDevices || _devicesGrid.CurrentRow?.DataBoundItem is not Device device)
        {
            return;
        }

        _deviceIdText.Text = device.DeviceId;
        _deviceNameText.Text = device.DeviceName;
        _storeCodeText.Text = device.StoreCode;
        _deviceTypeInput.SelectedValue = AttendanceDeviceTypes.Normalize(device.DeviceType);
        _ipAddressText.Text = device.IpAddress;
        _portInput.Value = Math.Clamp(device.Port, 1, 65535);
        _passwordInput.Value = Math.Clamp(device.Password, 0, 999999999);
        _deviceActiveCheck.Checked = device.IsActive;
    }

    private void RefreshDynamicData(bool refreshDevices = true)
    {
        RefreshOverview();
        RefreshHome();
        if (refreshDevices)
        {
            RefreshDevices();
        }

        RefreshHistory();
        RefreshPending();
        RefreshPendingList();
        RefreshErrors();
    }

    private void RefreshHome()
    {
        var filter = _homeSearchText.Text.Trim();
        var pendingByDevice = _store.GetPendingLogCountsByDevice();

        var rows = _store.GetDevices()
            .Select(device => DeviceHomeRow.From(device, pendingByDevice.GetValueOrDefault(device.DeviceId)))
            .Where(row => string.IsNullOrWhiteSpace(filter) ||
                row.Location.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                row.Code.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                row.IpAddress.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        _homeGrid.DataSource = null;
        _homeGrid.DataSource = rows;
        _homeTitle.Text = $"Thiết bị chấm công · {rows.Count:N0}";
        FormatHomeGrid();
    }

    private void RefreshOverview()
    {
        var stats = _store.GetDashboardStats();
        _serviceStatusValue.Text = GetServiceStatus();
        var apiConfigured = !string.IsNullOrWhiteSpace(_store.GetApiSettings().ApiUrl);
        _apiStatusValue.Text = apiConfigured ? "Đã cấu hình" : "Chưa cấu hình";
        _apiStatusValue.ForeColor = apiConfigured ? TextColor : StatusBusyColor;
        _serviceStatusValue.ForeColor = _serviceStatusValue.Text == "Đang chạy" ? StatusReadyColor : StatusBusyColor;
        _activeDeviceValue.Text = stats.ActiveDevices.ToString("N0");
        _lastSyncValue.Text = string.IsNullOrWhiteSpace(stats.LastSyncAt) ? "Chưa có" : stats.LastSyncAt;
        _sentTodayValue.Text = stats.SentToday.ToString("N0");
        _pendingCount = stats.PendingLogs;
        _pendingValue.Text = _pendingCount.ToString("N0");
        _errorDeviceValue.Text = stats.DeviceErrors.ToString("N0");
        _activeHint.Text = $"trên {stats.TotalDevices:N0} thiết bị đã cấu hình";
        _pendingHint.Text = _pendingCount == 0 ? "Hàng đợi đang trống" : "Đang chờ gửi lên API";
        _sentHint.Text = string.IsNullOrWhiteSpace(stats.LastSyncAt) ? "Chưa có lượt đồng bộ" : $"Lần chạy cuối {ShortTime(stats.LastSyncAt)}";
        _errorHint.Text = stats.DeviceErrors == 0 ? "Mọi thiết bị kết nối tốt" : "Cần kiểm tra kết nối";
        NavFor(Page.Pending).Badge = _pendingCount == 0 ? string.Empty : _pendingCount > 999 ? "999+" : _pendingCount.ToString("N0");
        NavFor(Page.Support).Badge = stats.DeviceErrors == 0 ? string.Empty : stats.DeviceErrors.ToString("N0");
        UpdatePendingActions();
        var action = OverviewAction.For(stats.ActiveDevices, _pendingCount, apiConfigured);
        _overviewDestination = action.Page;
        _overviewActionTitle.Text = action.Title;
        _overviewActionDescription.Text = action.Description;
        _overviewActionButton.Text = action.Button;
    }

    private void RefreshDevices()
    {
        _loadingDevices = true;
        _devicesGrid.DataSource = null;
        _devicesGrid.DataSource = _store.GetDevices().ToList();
        FormatDevicesGrid();
        _loadingDevices = false;
        LoadSelectedDeviceIntoForm();
    }

    private void FormatDevicesGrid()
    {
        HideColumn("DeviceType");
        HideColumn("CreatedAt");
        HideColumn("UpdatedAt");

        HideColumn("Id");
        HideColumn("Password");
        SetColumn("DeviceTypeName", "Loại máy", 130);
        SetColumn("DeviceId", "Mã máy", 90);
        SetColumn("DeviceName", "Tên máy", 130);
        SetColumn("StoreCode", "Chi nhánh", 120);
        SetColumn("IpAddress", "IP", 120);
        SetColumn("Port", "Port", 70);
        SetColumn("IsActive", "Kích hoạt", 85);
        if (_devicesGrid.Columns.Count > 0)
        {
            _devicesGrid.Columns[nameof(Device.DeviceId)].DisplayIndex = 0;
            _devicesGrid.Columns[nameof(Device.StoreCode)].DisplayIndex = 1;
            _devicesGrid.Columns[nameof(Device.IsActive)].DisplayIndex = 2;
        }
        SetColumn("LastSuccessSyncAt", "Lần đồng bộ", 140);
        SetColumn("LastError", "Lỗi gần nhất", 220);
    }

    private void FormatHomeGrid()
    {
        SetGridColumn(_homeGrid, nameof(DeviceHomeRow.Code), "Mã thiết bị", 126);
        if (_homeGrid.Columns.Contains(nameof(DeviceHomeRow.Code)))
        {
            _homeGrid.Columns[nameof(DeviceHomeRow.Code)].DisplayIndex = 0;
        }
        SetGridColumn(_homeGrid, nameof(DeviceHomeRow.Location), "Mã cửa hàng", 120);
        SetGridColumn(_homeGrid, nameof(DeviceHomeRow.Status), "Trạng thái", 130);
        SetGridColumn(_homeGrid, nameof(DeviceHomeRow.LogCount), "Chờ gửi", 80);
        SetGridColumn(_homeGrid, nameof(DeviceHomeRow.LastLoadedAt), "Lần tải cuối", 145);
        SetGridColumn(_homeGrid, nameof(DeviceHomeRow.IpAddress), "IP", 120);
        SetGridColumn(_homeGrid, nameof(DeviceHomeRow.Port), "Port", 70);
        SetGridColumn(_homeGrid, nameof(DeviceHomeRow.DeviceType), "Loại máy", 130);
    }

    private void HideColumn(string name)
    {
        if (_devicesGrid.Columns.Contains(name))
        {
            _devicesGrid.Columns[name].Visible = false;
        }
    }

    private void SetColumn(string name, string header, int width)
    {
        if (!_devicesGrid.Columns.Contains(name))
        {
            return;
        }

        var column = _devicesGrid.Columns[name];
        column.HeaderText = header;
        column.Width = width;
    }

    private void RefreshHistory()
    {
        var devices = _store.GetDevices()
            .ToDictionary(device => device.DeviceId, StringComparer.OrdinalIgnoreCase);

        _historyGrid.DataSource = null;
        _historyGrid.DataSource = _store.GetRecentSyncLogs()
            .Select(log => SyncLogRow.From(log, devices.GetValueOrDefault(log.DeviceId)))
            .ToList();
        FormatHistoryGrid();
    }

    private void RefreshPending()
    {
        var employee = _searchEmployeeText.Text.Trim();
        if (!TryReadSearchDates(out var from, out var to))
        {
            return;
        }

        var toExclusive = to.Date.AddDays(1);

        _pendingGrid.DataSource = null;
        _pendingGrid.DataSource = _store.SearchPendingLogs(null, limit: 5000, from: from, until: toExclusive, employeeCode: employee)
            .Items.Select(PendingLogRow.From).ToList();
        FormatPendingGrid(_pendingGrid);
    }

    private void RefreshPendingList()
    {
        var (rows, total) = _store.SearchPendingLogs(_pendingSearchText.Text, PendingPageSize, _pendingOffset);
        if (_pendingOffset > 0 && rows.Count == 0)
        {
            _pendingOffset = Math.Max(0, (total - 1) / PendingPageSize * PendingPageSize);
            (rows, total) = _store.SearchPendingLogs(_pendingSearchText.Text, PendingPageSize, _pendingOffset);
        }

        _pendingAllGrid.DataSource = rows.Select(PendingLogRow.From).ToList();
        FormatPendingGrid(_pendingAllGrid);
        var columns = _pendingAllGrid.Columns;
        if (columns.Count > 0)
        {
            columns[nameof(PendingLogRow.Id)].Visible = false;
            columns[nameof(PendingLogRow.PunchTime)].DisplayIndex = 0;
            columns[nameof(PendingLogRow.EmployeeCode)].DisplayIndex = 1;
            columns[nameof(PendingLogRow.DeviceId)].DisplayIndex = 2;
            columns[nameof(PendingLogRow.StoreCode)].DisplayIndex = 3;
            columns[nameof(PendingLogRow.RetryCount)].DisplayIndex = 4;
            columns[nameof(PendingLogRow.LastError)].DisplayIndex = 5;
        }

        _pendingAllGrid.CurrentCell = null;
        _pendingAllGrid.ClearSelection();

        var count = rows.Count == 0 ? "0 log" : $"{_pendingOffset + 1:N0}–{_pendingOffset + rows.Count:N0} / {total:N0} log";
        _pendingPageLabel.Text = string.IsNullOrWhiteSpace(_pendingSearchText.Text)
            ? count : $"{count} phù hợp · {_pendingCount:N0} log trong hàng đợi";
        UpdatePendingActions();
        _previousPendingButton.Enabled = _pendingOffset > 0;
        _nextPendingButton.Enabled = _pendingOffset + rows.Count < total;
    }

    private bool TryReadSearchDates(out DateTime from, out DateTime to)
    {
        from = DateTime.Today;
        to = DateTime.Today;

        from = _searchFromDate.Value.Date;
        to = _searchToDate.Value.Date;

        from = from.Date;
        to = to.Date;
        if (to < from)
        {
            ShowError(new InvalidOperationException("Đến ngày phải lớn hơn hoặc bằng Từ ngày."));
            return false;
        }

        return true;
    }

    private void RefreshErrors()
    {
        _errorsGrid.DataSource = null;
        _errorsGrid.DataSource = _store.GetRecentErrors()
            .Select(AppErrorRow.From)
            .ToList();
        FormatErrorsGrid();
    }

    private void FormatHistoryGrid()
    {
        SetGridColumn(_historyGrid, nameof(SyncLogRow.Time), "Thời gian", 145);
        SetGridColumn(_historyGrid, nameof(SyncLogRow.Location), "Địa điểm", 130);
        SetGridColumn(_historyGrid, nameof(SyncLogRow.IpAddress), "IP", 120);
        SetGridColumn(_historyGrid, nameof(SyncLogRow.Content), "Nội dung", 140);
        SetGridColumn(_historyGrid, nameof(SyncLogRow.FromDate), "Từ ngày", 110);
        SetGridColumn(_historyGrid, nameof(SyncLogRow.ToDate), "Đến ngày", 110);
        SetGridColumn(_historyGrid, nameof(SyncLogRow.Result), "Kết quả", 120);
        SetGridColumn(_historyGrid, nameof(SyncLogRow.Data), "Dữ liệu", 140);
        SetGridColumn(_historyGrid, nameof(SyncLogRow.Note), "Thông báo", 270);
        var columns = _historyGrid.Columns;
        if (columns.Count == 0)
        {
            return;
        }

        columns[nameof(SyncLogRow.Result)].DisplayIndex = 2;
        columns[nameof(SyncLogRow.Content)].DisplayIndex = 3;
        columns[nameof(SyncLogRow.Data)].DisplayIndex = 4;
        columns[nameof(SyncLogRow.Note)].DisplayIndex = 5;
        columns[nameof(SyncLogRow.FromDate)].Visible = false;
        columns[nameof(SyncLogRow.ToDate)].Visible = false;
    }

    private void FormatPendingGrid(DataGridView grid)
    {
        SetGridColumn(grid, nameof(PendingLogRow.Id), "#", 48);
        SetGridColumn(grid, nameof(PendingLogRow.DeviceId), "Máy", 80);
        SetGridColumn(grid, nameof(PendingLogRow.StoreCode), "Chi nhánh", 110);
        SetGridColumn(grid, nameof(PendingLogRow.EmployeeCode), "Mã nhân viên", 110);
        SetGridColumn(grid, nameof(PendingLogRow.PunchTime), "Thời gian chấm", 150);
        SetGridColumn(grid, nameof(PendingLogRow.VerifyText), "Kiểu chấm", 150);
        SetGridColumn(grid, nameof(PendingLogRow.StateText), "Vào/Ra", 120);
        SetGridColumn(grid, nameof(PendingLogRow.RetryCount), "Lần gửi", 70);
        SetGridColumn(grid, nameof(PendingLogRow.LastError), "Lỗi gửi", 260);
        SetGridColumn(grid, nameof(PendingLogRow.UpdatedAt), "Cập nhật", 145);
    }

    private void FormatErrorsGrid()
    {
        SetGridColumn(_errorsGrid, nameof(AppErrorRow.Id), "#", 48);
        SetGridColumn(_errorsGrid, nameof(AppErrorRow.ErrorType), "Loại lỗi", 110);
        SetGridColumn(_errorsGrid, nameof(AppErrorRow.DeviceId), "Máy", 90);
        SetGridColumn(_errorsGrid, nameof(AppErrorRow.Message), "Thông báo", 320);
        SetGridColumn(_errorsGrid, nameof(AppErrorRow.Detail), "Chi tiết", 360);
        SetGridColumn(_errorsGrid, nameof(AppErrorRow.CreatedAt), "Thời gian", 145);
    }

    private static void SetGridColumn(DataGridView grid, string name, string header, int width)
    {
        if (!grid.Columns.Contains(name))
        {
            return;
        }

        var column = grid.Columns[name];
        column.HeaderText = header;
        column.Width = width;
    }

    private static string GetServiceStatus()
    {
        try
        {
            return ServiceInstaller.GetServiceStatus() switch
            {
                null => "Chưa cài service",
                ServiceControllerStatus.Running => "Đang chạy",
                ServiceControllerStatus.Stopped => "Đã dừng",
                ServiceControllerStatus.StartPending => "Đang khởi động",
                ServiceControllerStatus.StopPending => "Đang dừng",
                ServiceControllerStatus.Paused => "Tạm dừng",
                var status => $"{status}"
            };
        }
        catch (InvalidOperationException)
        {
            return "Chưa cài service";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private static bool IsMissingZkSdk(string message) =>
        message.Contains(ZkSdkInstaller.ProgId, StringComparison.OrdinalIgnoreCase) ||
        message.Contains("driver ZK SDK", StringComparison.OrdinalIgnoreCase);

    private async Task RunBusyAsync(string status, Func<Task> action)
    {
        try
        {
            UseWaitCursor = true;
            SetStatus(status, StatusBusyColor);
            await action();
            if (_statusText.Text == status)
            {
                SetStatus("Sẵn sàng", StatusReadyColor);
            }
        }
        catch (Exception ex)
        {
            SetStatus("Có lỗi", StatusErrorColor);
            AppendOutput($"Lỗi: {ex.Message}");
            ShowError(ex);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private void SetStatus(string text, Color color)
    {
        _statusText.Text = text;
        _statusText.ToolTipText = text;
        _statusText.ForeColor = MutedTextColor;
        var previousImage = _statusText.Image;
        _statusText.Image = CreateStatusDot(color);
        previousImage?.Dispose();
        _statusText.ImageAlign = ContentAlignment.MiddleLeft;
        _statusText.TextImageRelation = TextImageRelation.ImageBeforeText;
    }

    private static Bitmap CreateStatusDot(Color color)
    {
        const int size = 12;
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        using var brush = new SolidBrush(color);
        using var border = new Pen(ControlPaint.Dark(color), 1);
        graphics.FillEllipse(brush, 2, 2, size - 5, size - 5);
        graphics.DrawEllipse(border, 2, 2, size - 5, size - 5);
        return bitmap;
    }

    private void AppendOutput(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => AppendOutput(message));
            return;
        }

        _outputText.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private static void ShowError(Exception ex)
    {
        MessageBox.Show(ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private static Button Button(string text, EventHandler onClick, bool primary = false, string? glyph = null, bool danger = false)
    {
        var button = new FlatButton
        {
            Text = text,
            Glyph = glyph,
            Kind = primary ? FlatButtonKind.Primary : danger ? FlatButtonKind.Danger : FlatButtonKind.Secondary,
            AutoSize = true,
            MinimumSize = new Size(44, InputHeight),
            Padding = new Padding(14, 0, 14, 0),
            Margin = new Padding(0, 0, 8, 8)
        };
        button.Click += onClick;
        return button;
    }

    private static Label SectionTitle(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Top,
        Height = 32,
        Font = new Font("Segoe UI Semibold", 11.25F),
        ForeColor = TextColor,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private static FlowLayoutPanel ActionRow(Padding padding) => new()
    {
        AutoSize = true,
        Dock = DockStyle.Fill,
        Padding = padding,
        Margin = new Padding(0),
        WrapContents = true
    };

    private static readonly Font GridPillFont = new("Segoe UI Semibold", 8.25F);

    private static DataGridView Grid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            BackgroundColor = SurfaceColor,
            BorderStyle = BorderStyle.None,
            GridColor = CardBorderColor,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 38,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            RowTemplate = new DataGridViewRow
            {
                Height = 42
            },
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = SoftColor,
                ForeColor = SubtleTextColor,
                Font = new Font("Segoe UI Semibold", 8.25F),
                Padding = new Padding(12, 0, 8, 0),
                SelectionBackColor = SoftColor,
                SelectionForeColor = SubtleTextColor
            },
            DefaultCellStyle = new DataGridViewCellStyle
            {
                SelectionBackColor = AccentTintColor,
                SelectionForeColor = TextColor,
                BackColor = SurfaceColor,
                ForeColor = TextColor,
                Padding = new Padding(12, 0, 8, 0)
            }
        };
        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Graphics is null ||
                GridPill(grid.Columns[e.ColumnIndex].DataPropertyName, e.Value) is not { } pill)
            {
                return;
            }

            e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border |
                DataGridViewPaintParts.SelectionBackground);
            var content = new Rectangle(e.CellBounds.X + 4, e.CellBounds.Y, e.CellBounds.Width - 4, e.CellBounds.Height - 1);
            FlatTheme.DrawPill(e.Graphics, content, pill.Text, pill.Kind, GridPillFont, pill.Dot);
            e.Handled = true;
        };
        grid.Paint += (_, e) =>
        {
            if (grid.RowCount != 0)
            {
                return;
            }

            var content = grid.ClientRectangle;
            content.Y += grid.ColumnHeadersHeight;
            content.Height -= grid.ColumnHeadersHeight;
            if (content.Height > 0)
            {
                TextRenderer.DrawText(e.Graphics, "Chưa có dữ liệu.", grid.Font, content, MutedTextColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        };
        return grid;
    }

    /// <summary>Columns shown as colored status pills instead of plain text.</summary>
    private static (string Text, PillKind Kind, bool Dot)? GridPill(string property, object? value) => (property, value) switch
    {
        (nameof(DeviceHomeRow.Status), string status) => (status, status switch
        {
            "Hoạt động" => PillKind.Success, "Có lỗi" => PillKind.Danger, _ => PillKind.Neutral
        }, true),
        (nameof(SyncLogRow.Result), string result) => (result, result switch
        {
            "Thành công" => PillKind.Success, "Có lỗi" => PillKind.Warning, "Thất bại" => PillKind.Danger, _ => PillKind.Neutral
        }, true),
        (nameof(AppErrorRow.ErrorType), string type) => (type, type switch
        {
            "Thiết bị" => PillKind.Danger, "Gửi API" => PillKind.Warning, _ => PillKind.Neutral
        }, false),
        (nameof(PendingLogRow.RetryCount), int retries) => (retries.ToString("N0"), retries > 0 ? PillKind.Danger : PillKind.Neutral, false),
        (nameof(Device.IsActive), bool active) => (active ? "Đang bật" : "Tạm dừng", active ? PillKind.Success : PillKind.Neutral, true),
        _ => null
    };

    private static TableLayoutPanel FormGrid()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        return panel;
    }

    private static void AddFieldRow(TableLayoutPanel form, params (string Label, Control Input)[] fields)
    {
        var row = form.RowCount++;
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, FieldLabelHeight + InputHeight + FieldSpacing));
        for (var column = 0; column < fields.Length; column++)
        {
            var (label, input) = fields[column];
            var field = LabeledInput(label, input);
            field.Margin = new Padding(
                column == 1 ? FieldSpacing / 2 : 0, 0,
                fields.Length == 2 && column == 0 ? FieldSpacing / 2 : 0, FieldSpacing);
            form.Controls.Add(field, column, row);
            if (fields.Length == 1)
            {
                form.SetColumnSpan(field, 2);
            }
        }
    }

    private static void AddCheckRow(TableLayoutPanel form, CheckBox control)
    {
        var row = form.RowCount++;
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(0);
        form.Controls.Add(control, 0, row);
        form.SetColumnSpan(control, 2);
    }

    private static Control LabeledInput(string label, Control input)
    {
        var field = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0)
        };
        field.RowStyles.Add(new RowStyle(SizeType.Absolute, FieldLabelHeight));
        field.RowStyles.Add(new RowStyle(SizeType.Absolute, InputHeight));
        field.Controls.Add(new Label
        {
            Text = label, Dock = DockStyle.Fill, ForeColor = MutedTextColor,
            TextAlign = ContentAlignment.TopLeft, Margin = new Padding(0)
        }, 0, 0);
        input.AccessibleName = label;
        field.Controls.Add(InputFrame(input), 0, 1);
        return field;
    }

    private static Control InputFrame(Control control)
    {
        var frame = new Panel
        {
            Dock = DockStyle.Fill,
            Height = InputHeight,
            MinimumSize = new Size(0, InputHeight),
            Margin = new Padding(0),
            Padding = new Padding(1),
            BackColor = FormInputBorderColor,
            TabStop = false
        };
        var content = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(10, 0, control is IStyledInputChrome ? 4 : 10, 0),
            BackColor = FormInputBackColor,
            TabStop = false
        };
        var active = false;
        var hovering = false;

        void ApplyVisualState()
        {
            frame.BackColor = active ? AccentColor : hovering ? FormInputHoverBorderColor : FormInputBorderColor;
            content.BackColor = FormInputBackColor;
            control.BackColor = FormInputBackColor;
            if (control is IStyledInputChrome chrome)
            {
                chrome.SetChromeBackColor(FormInputBackColor);
            }
        }

        void LayoutControl()
        {
            if (control is TextBox text)
            {
                var width = content.ClientSize.Width - content.Padding.Horizontal;
                AlignInputText(text, content.Padding.Left, width, content.ClientSize.Height);
            }
        }

        void MouseEntered(object? _, EventArgs __)
        {
            hovering = true;
            ApplyVisualState();
        }

        void MouseLeft(object? _, EventArgs __)
        {
            hovering = frame.ClientRectangle.Contains(frame.PointToClient(Cursor.Position));
            ApplyVisualState();
        }

        void FocusEntered(object? _, EventArgs __)
        {
            active = true;
            ApplyVisualState();
        }

        void FocusLeft(object? _, EventArgs __)
        {
            active = false;
            ApplyVisualState();
        }

        frame.Resize += (_, _) => LayoutControl();
        content.Resize += (_, _) => LayoutControl();
        frame.MouseEnter += MouseEntered;
        content.MouseEnter += MouseEntered;
        control.MouseEnter += MouseEntered;
        frame.MouseLeave += MouseLeft;
        content.MouseLeave += MouseLeft;
        control.MouseLeave += MouseLeft;
        control.Enter += FocusEntered;
        control.Leave += FocusLeft;
        control.FontChanged += (_, _) => LayoutControl();
        if (control is IStyledInputChrome)
        {
            control.Dock = DockStyle.Fill;
        }

        content.Controls.Add(control);
        frame.Controls.Add(content);
        LayoutControl();
        ApplyVisualState();
        return frame;
    }

    /// <summary>Input frame with a search icon before the text.</summary>
    private static Control SearchFrame(TextBox text)
    {
        var frame = InputFrame(text);
        if (FlatTheme.IconFamily is not null && frame.Controls[0] is Panel content)
        {
            content.Padding = new Padding(34, 0, 10, 0);
            var icon = new Label
            {
                Text = Glyphs.Search,
                Font = FlatTheme.IconFont(9.5f),
                ForeColor = SubtleTextColor,
                BackColor = FormInputBackColor,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(8, 0, 22, InputHeight - 2),
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom
            };
            icon.Click += (_, _) => text.Focus();
            content.Controls.Add(icon);
        }

        return frame;
    }

    private static void AlignInputText(TextBox text, int left, int width, int height)
    {
        var textHeight = text.PreferredHeight;
        text.Bounds = new Rectangle(left, Math.Max(0, (height - textHeight) / 2),
            Math.Max(0, width), textHeight);
    }

    private static Point InputPopupOrigin(Control input, int gap)
    {
        var frame = input.Parent?.Parent ?? input;
        return frame.PointToScreen(new Point(0, frame.Height + gap));
    }

    private static void StyleInputControl(Control control)
    {
        control.Font = new Font("Segoe UI", 9.75F);
        control.ForeColor = TextColor;
        control.BackColor = SurfaceColor;
        control.Margin = new Padding(0);
        control.Dock = DockStyle.None;

        switch (control)
        {
            case TextBox textBox:
                textBox.BorderStyle = BorderStyle.None;
                break;
            case NumericUpDown numeric:
                numeric.BorderStyle = BorderStyle.None;
                numeric.TextAlign = HorizontalAlignment.Left;
                break;
            case ComboBox comboBox:
                comboBox.FlatStyle = FlatStyle.Flat;
                break;
        }
    }

    private static Label HintLabel() => new()
    {
        Dock = DockStyle.Fill,
        AutoEllipsis = true,
        ForeColor = MutedTextColor,
        Font = new Font("Segoe UI", 8.5F),
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(0)
    };

    private static Label ValueLabel() => new()
    {
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Font = new Font("Segoe UI", 9F, FontStyle.Bold)
    };

    private interface IStyledInputChrome
    {
        void SetChromeBackColor(Color color);
    }

    private sealed class RevealableKeyInput : UserControl, IStyledInputChrome
    {
        private readonly TextBox _key = new()
        {
            AccessibleName = "Mã bảo mật 1Office",
            BorderStyle = BorderStyle.None,
            UseSystemPasswordChar = true
        };

        private readonly Button _eye = new()
        {
            AccessibleName = "Hiện mã bảo mật",
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand
        };

        public RevealableKeyInput()
        {
            _eye.FlatAppearance.BorderSize = 0;
            _eye.FlatAppearance.MouseOverBackColor = HoverColor;
            _eye.FlatAppearance.MouseDownBackColor = AccentTintColor;
            _eye.Click += (_, _) => SetRevealed(_key.UseSystemPasswordChar);
            _eye.Paint += DrawEye;
            VisibleChanged += (_, _) =>
            {
                if (!Visible)
                {
                    SetRevealed(false);
                }
            };
            Controls.AddRange([_key, _eye]);
        }

        public string Value
        {
            get => _key.Text;
            set => _key.Text = value;
        }

        public void SetChromeBackColor(Color color) => _key.BackColor = _eye.BackColor = color;

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            var buttonWidth = Math.Min(Width, LogicalToDeviceUnits(30));
            _eye.Bounds = new Rectangle(Width - buttonWidth, 0, buttonWidth, Height);
            AlignInputText(_key, 0, Width - buttonWidth - LogicalToDeviceUnits(4), Height);
        }

        private void SetRevealed(bool revealed)
        {
            _key.UseSystemPasswordChar = !revealed;
            _eye.AccessibleName = revealed ? "Che mã bảo mật" : "Hiện mã bảo mật";
            _eye.Invalidate();
        }

        private void DrawEye(object? sender, PaintEventArgs e)
        {
            var scale = DeviceDpi / 96f;
            var graphics = e.Graphics;
            var state = graphics.Save();
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.TranslateTransform((_eye.Width - 18 * scale) / 2, (_eye.Height - 12 * scale) / 2);
            graphics.ScaleTransform(scale, scale);

            using var pen = new Pen(MutedTextColor, 1.35f);
            using var outline = new System.Drawing.Drawing2D.GraphicsPath();
            outline.AddBezier(1, 6, 5, 0, 13, 0, 17, 6);
            outline.AddBezier(17, 6, 13, 12, 5, 12, 1, 6);
            graphics.DrawPath(pen, outline);
            graphics.DrawEllipse(pen, 6.5f, 3.5f, 5, 5);
            if (!_key.UseSystemPasswordChar)
            {
                graphics.DrawLine(pen, 2, 0, 16, 12);
            }

            graphics.Restore(state);
        }
    }

    private sealed class StyledNumberInput : UserControl, IStyledInputChrome
    {
        private readonly TextBox _textBox = new()
        {
            BorderStyle = BorderStyle.None,
            BackColor = FormInputBackColor,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 9.75F)
        };
        private readonly Button _upButton = NumberButton("▴");
        private readonly Button _downButton = NumberButton("▾");
        private decimal _minimum;
        private decimal _maximum = 100;
        private decimal _value;

        public StyledNumberInput()
        {
            Height = InputHeight - 2;
            BackColor = FormInputBackColor;
            TabStop = true;
            _textBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    CommitText();
                    e.SuppressKeyPress = true;
                }
            };
            _textBox.Leave += (_, _) => CommitText();
            _textBox.Enter += (_, _) => OnEnter(EventArgs.Empty);
            _textBox.Leave += (_, _) => OnLeave(EventArgs.Empty);
            _textBox.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
            _textBox.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);
            _upButton.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
            _upButton.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);
            _downButton.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
            _downButton.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);
            _upButton.Click += (_, _) => Value += 1;
            _downButton.Click += (_, _) => Value -= 1;
            Controls.Add(_textBox);
            Controls.Add(_upButton);
            Controls.Add(_downButton);
            UpdateText();
        }

        public decimal Minimum
        {
            get => _minimum;
            set
            {
                _minimum = value;
                Value = _value;
            }
        }

        public decimal Maximum
        {
            get => _maximum;
            set
            {
                _maximum = value;
                Value = _value;
            }
        }

        public decimal Value
        {
            get => _value;
            set
            {
                _value = Math.Min(Math.Max(value, Minimum), Maximum);
                UpdateText();
            }
        }

        public void SetChromeBackColor(Color color)
        {
            BackColor = color;
            _textBox.BackColor = color;
            _upButton.BackColor = color;
            _downButton.BackColor = color;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            var buttonWidth = Math.Min(Width / 3, LogicalToDeviceUnits(26));
            var incrementLeft = Math.Max(0, Width - 2 * buttonWidth);
            _upButton.Bounds = new Rectangle(incrementLeft, 0, buttonWidth, Height);
            _downButton.Bounds = new Rectangle(incrementLeft + buttonWidth, 0, buttonWidth, Height);
            AlignInputText(_textBox, 0, incrementLeft - LogicalToDeviceUnits(4), Height);
        }

        private static Button NumberButton(string text)
        {
            var button = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = FormInputBackColor,
                ForeColor = MutedTextColor,
                Margin = new Padding(0),
                TabStop = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = HoverColor;
            button.FlatAppearance.MouseDownBackColor = AccentTintColor;
            return button;
        }

        private void CommitText()
        {
            if (decimal.TryParse(_textBox.Text.Trim(), out var parsed))
            {
                Value = parsed;
                return;
            }

            UpdateText();
        }

        private void UpdateText()
        {
            _textBox.Text = decimal.Truncate(_value) == _value
                ? decimal.ToInt64(_value).ToString()
                : _value.ToString("0.##");
        }
    }

    private sealed class StyledSelectInput : UserControl, IStyledInputChrome
    {
        private readonly TextBox _textBox = new()
        {
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            BackColor = FormInputBackColor,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 9.75F)
        };
        private readonly Button _button = new()
        {
            Text = "▾",
            FlatStyle = FlatStyle.Flat,
            BackColor = FormInputBackColor,
            ForeColor = TextColor,
            TabStop = false
        };
        private readonly List<object> _items = [];
        private Form? _popup;
        private object? _dataSource;
        private string _displayMember = string.Empty;
        private string _valueMember = string.Empty;
        private int _selectedIndex = -1;

        public StyledSelectInput()
        {
            Height = InputHeight - 2;
            BackColor = FormInputBackColor;
            TabStop = true;
            _button.FlatAppearance.BorderSize = 0;
            _button.FlatAppearance.MouseOverBackColor = HoverColor;
            _button.FlatAppearance.MouseDownBackColor = AccentTintColor;
            _button.Click += (_, _) => ShowPopup();
            _textBox.Click += (_, _) => ShowPopup();
            _textBox.Enter += (_, _) => OnEnter(EventArgs.Empty);
            _textBox.Leave += (_, _) => OnLeave(EventArgs.Empty);
            _textBox.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
            _textBox.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);
            _button.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
            _button.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);
            Controls.Add(_textBox);
            Controls.Add(_button);
        }

        public ComboBoxStyle DropDownStyle { get; set; } = ComboBoxStyle.DropDownList;

        public object? DataSource
        {
            get => _dataSource;
            set
            {
                _dataSource = value;
                ReloadItems();
            }
        }

        public string DisplayMember
        {
            get => _displayMember;
            set
            {
                _displayMember = value;
                UpdateText();
            }
        }

        public string ValueMember
        {
            get => _valueMember;
            set
            {
                _valueMember = value;
                UpdateText();
            }
        }

        public object? SelectedValue
        {
            get => _selectedIndex >= 0 && _selectedIndex < _items.Count ? GetMemberValue(_items[_selectedIndex], ValueMember) : null;
            set => SelectByValue(value);
        }

        public void SetChromeBackColor(Color color)
        {
            BackColor = color;
            _textBox.BackColor = color;
            _button.BackColor = color;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            var buttonWidth = Math.Min(Width, LogicalToDeviceUnits(26));
            _button.Bounds = new Rectangle(Width - buttonWidth, 0, buttonWidth, Height);
            AlignInputText(_textBox, 0, Width - buttonWidth - LogicalToDeviceUnits(4), Height);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClosePopup();
            }

            base.Dispose(disposing);
        }

        private void ReloadItems()
        {
            _items.Clear();
            if (DataSource is System.Collections.IEnumerable source && DataSource is not string)
            {
                foreach (var item in source)
                {
                    _items.Add(item);
                }
            }

            _selectedIndex = _items.Count > 0 ? 0 : -1;
            UpdateText();
        }

        private void SelectByValue(object? value)
        {
            for (var i = 0; i < _items.Count; i++)
            {
                var itemValue = GetMemberValue(_items[i], ValueMember);
                if (Equals(itemValue, value) || string.Equals(Convert.ToString(itemValue), Convert.ToString(value), StringComparison.Ordinal))
                {
                    _selectedIndex = i;
                    UpdateText();
                    return;
                }
            }

            UpdateText();
        }

        private void ShowPopup()
        {
            if (_popup is { IsDisposed: false, Visible: true })
            {
                _popup.Activate();
                return;
            }

            ClosePopup();
            var list = new ListBox
            {
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 30,
                BackColor = SurfaceColor,
                ForeColor = TextColor,
                IntegralHeight = false
            };
            foreach (var item in _items)
            {
                list.Items.Add(item);
            }

            list.DrawItem += (_, e) =>
            {
                if (e.Index < 0)
                {
                    return;
                }

                var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                using var background = new SolidBrush(selected ? AccentColor : SurfaceColor);
                using var textBrush = new SolidBrush(selected ? SurfaceColor : TextColor);
                e.Graphics.FillRectangle(background, e.Bounds);
                e.Graphics.DrawString(DisplayValue(list.Items[e.Index]), e.Font ?? Font, textBrush, new Rectangle(e.Bounds.Left + 10, e.Bounds.Top, e.Bounds.Width - 20, e.Bounds.Height), new StringFormat { LineAlignment = StringAlignment.Center });
            };
            if (_selectedIndex >= 0 && _selectedIndex < list.Items.Count)
            {
                list.SelectedIndex = _selectedIndex;
            }

            list.Click += (_, _) =>
            {
                if (list.SelectedIndex < 0)
                {
                    return;
                }

                _selectedIndex = list.SelectedIndex;
                UpdateText();
                ClosePopup();
            };

            var popup = new Form
            {
                AutoScaleMode = AutoScaleMode.None,
                BackColor = FormInputBorderColor,
                ClientSize = new Size(Math.Max(Parent?.Parent?.Width ?? Width, LogicalToDeviceUnits(220)), Math.Min(210, Math.Max(32, _items.Count * list.ItemHeight)) + 2),
                FormBorderStyle = FormBorderStyle.None,
                Padding = new Padding(1),
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                TopMost = true
            };
            list.Dock = DockStyle.Fill;
            popup.Controls.Add(list);
            popup.Deactivate += (_, _) => ClosePopup();
            popup.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(_popup, popup))
                {
                    _popup = null;
                }
            };

            var location = InputPopupOrigin(this, LogicalToDeviceUnits(2));
            var screen = Screen.FromControl(this).WorkingArea;
            if (location.X + popup.Width > screen.Right)
            {
                location.X = Math.Max(screen.Left, screen.Right - popup.Width);
            }

            if (location.Y + popup.Height > screen.Bottom)
            {
                location.Y = Math.Max(screen.Top, PointToScreen(Point.Empty).Y - popup.Height - 1);
            }

            popup.Location = location;
            _popup = popup;
            popup.Show();
            popup.Activate();
        }

        private void ClosePopup()
        {
            var popup = _popup;
            _popup = null;
            if (popup is null || popup.IsDisposed)
            {
                return;
            }

            popup.Close();
        }

        private void UpdateText()
        {
            _textBox.Text = _selectedIndex >= 0 && _selectedIndex < _items.Count ? DisplayValue(_items[_selectedIndex]) : string.Empty;
        }

        private string DisplayValue(object item) => Convert.ToString(GetMemberValue(item, DisplayMember)) ?? string.Empty;

        private static object? GetMemberValue(object item, string member)
        {
            if (string.IsNullOrWhiteSpace(member))
            {
                return item;
            }

            return item.GetType().GetProperty(member)?.GetValue(item);
        }
    }

    private sealed class SearchDatePicker : UserControl, IStyledInputChrome
    {
        private readonly TextBox _textBox = new()
        {
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            BackColor = SurfaceColor,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 9.75F)
        };

        private readonly Button _button = new()
        {
            Text = "▾",
            FlatStyle = FlatStyle.Flat,
            BackColor = FormInputBackColor,
            ForeColor = TextColor,
            TabStop = false
        };

        private DateTime _value = DateTime.Today;
        private Form? _calendarPopup;

        public SearchDatePicker()
        {
            Height = InputHeight - 2;
            BackColor = SurfaceColor;
            TabStop = true;

            _button.FlatAppearance.BorderSize = 0;
            _button.FlatAppearance.MouseOverBackColor = HoverColor;
            _button.FlatAppearance.MouseDownBackColor = AccentTintColor;
            _button.Click += (_, _) => ShowCalendar();
            _textBox.Click += (_, _) => ShowCalendar();
            _textBox.Enter += (_, _) => OnEnter(EventArgs.Empty);
            _textBox.Leave += (_, _) => OnLeave(EventArgs.Empty);
            _textBox.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
            _textBox.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);
            _button.MouseEnter += (_, _) => OnMouseEnter(EventArgs.Empty);
            _button.MouseLeave += (_, _) => OnMouseLeave(EventArgs.Empty);

            Controls.Add(_textBox);
            Controls.Add(_button);
            UpdateText();
        }

        public void SetChromeBackColor(Color color)
        {
            BackColor = color;
            _textBox.BackColor = color;
            _button.BackColor = color;
        }

        public DateTime Value
        {
            get => _value;
            set
            {
                _value = value.Date;
                UpdateText();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            var buttonWidth = Math.Min(Width, LogicalToDeviceUnits(26));
            _button.Bounds = new Rectangle(Width - buttonWidth, 0, buttonWidth, Height);
            AlignInputText(_textBox, 0, Width - buttonWidth - LogicalToDeviceUnits(4), Height);
        }

        private void ShowCalendar()
        {
            if (_calendarPopup is { IsDisposed: false, Visible: true })
            {
                _calendarPopup.Activate();
                return;
            }

            CloseCalendar();

            var popup = new CalendarPopup(Value, selectedDate =>
            {
                Value = selectedDate;
                CloseCalendar();
            });

            popup.Deactivate += (_, _) => CloseCalendar();
            popup.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(_calendarPopup, popup))
                {
                    _calendarPopup = null;
                }
            };
            var location = InputPopupOrigin(this, LogicalToDeviceUnits(2));
            var screen = Screen.FromControl(this).WorkingArea;
            if (location.X + popup.Width > screen.Right)
            {
                location.X = Math.Max(screen.Left, screen.Right - popup.Width);
            }

            if (location.Y + popup.Height > screen.Bottom)
            {
                location.Y = Math.Max(screen.Top, PointToScreen(Point.Empty).Y - popup.Height - 1);
            }

            popup.Location = location;
            popup.TopMost = true;
            _calendarPopup = popup;

            popup.Show();
            popup.Activate();
        }

        private void CloseCalendar()
        {
            var popup = _calendarPopup;
            _calendarPopup = null;
            if (popup is null || popup.IsDisposed)
            {
                return;
            }

            popup.Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CloseCalendar();
            }

            base.Dispose(disposing);
        }

        private void UpdateText()
        {
            _textBox.Text = _value.ToString("dd/MM/yyyy");
        }
    }

    private sealed class CalendarPopup : Form
    {
        private static readonly string[] WeekDays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
        private readonly Action<DateTime> _selectDate;
        private readonly Label _titleLabel = new()
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = TextColor
        };
        private readonly TableLayoutPanel _calendarGrid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 7,
            RowCount = 7,
            BackColor = SurfaceColor,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        private readonly DateTime _selectedDate;
        private DateTime _displayMonth;

        public CalendarPopup(DateTime selectedDate, Action<DateTime> selectDate)
        {
            _selectedDate = selectedDate.Date;
            _displayMonth = new DateTime(selectedDate.Year, selectedDate.Month, 1);
            _selectDate = selectDate;

            AutoScaleMode = AutoScaleMode.None;
            BackColor = FormInputBorderColor;
            ClientSize = new Size(280, 238);
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(1);
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = SurfaceColor,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(8, 6, 8, 8)
            };
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                Margin = new Padding(0)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
            header.Controls.Add(CalendarNavButton("<", (_, _) => MoveMonth(-1)), 0, 0);
            header.Controls.Add(_titleLabel, 1, 0);
            header.Controls.Add(CalendarNavButton(">", (_, _) => MoveMonth(1)), 2, 0);

            for (var i = 0; i < 7; i++)
            {
                _calendarGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 7f));
            }

            _calendarGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            for (var i = 1; i < 7; i++)
            {
                _calendarGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 6f));
            }

            body.Controls.Add(header, 0, 0);
            body.Controls.Add(_calendarGrid, 0, 1);
            Controls.Add(body);
            RenderCalendar();
        }

        private static Button CalendarNavButton(string text, EventHandler onClick)
        {
            var button = new Button
            {
                Text = text,
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0),
                BackColor = SurfaceColor,
                ForeColor = TextColor,
                TabStop = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += onClick;
            return button;
        }

        private void MoveMonth(int offset)
        {
            _displayMonth = _displayMonth.AddMonths(offset);
            RenderCalendar();
        }

        private void RenderCalendar()
        {
            _calendarGrid.SuspendLayout();
            _calendarGrid.Controls.Clear();
            _titleLabel.Text = _displayMonth.ToString("M yyyy");

            for (var column = 0; column < WeekDays.Length; column++)
            {
                _calendarGrid.Controls.Add(new Label
                {
                    Text = WeekDays[column],
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = MutedTextColor,
                    Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
                }, column, 0);
            }

            var start = _displayMonth.AddDays(-(int)_displayMonth.DayOfWeek);
            for (var index = 0; index < 42; index++)
            {
                var date = start.AddDays(index);
                var isCurrentMonth = date.Month == _displayMonth.Month;
                var isSelected = date.Date == _selectedDate;
                var button = new Button
                {
                    Text = date.Day.ToString(),
                    Dock = DockStyle.Fill,
                    FlatStyle = FlatStyle.Flat,
                    Margin = new Padding(1),
                    BackColor = isSelected ? AccentColor : SurfaceColor,
                    ForeColor = isSelected
                        ? SurfaceColor
                        : isCurrentMonth ? TextColor : Color.FromArgb(150, 160, 164),
                    Font = new Font("Segoe UI", 8.5F),
                    TabStop = false
                };
                button.FlatAppearance.BorderColor = date.Date == DateTime.Today ? FormInputBorderColor : SurfaceColor;
                button.FlatAppearance.BorderSize = date.Date == DateTime.Today && !isSelected ? 1 : 0;
                button.Click += (_, _) => _selectDate(date.Date);
                _calendarGrid.Controls.Add(button, index % 7, (index / 7) + 1);
            }

            _calendarGrid.ResumeLayout();
        }
    }

    private sealed class PendingLogRow
    {
        public int Id { get; init; }

        public string DeviceId { get; init; } = string.Empty;

        public string StoreCode { get; init; } = string.Empty;

        public string EmployeeCode { get; init; } = string.Empty;

        public string PunchTime { get; init; } = string.Empty;

        public string VerifyText { get; init; } = string.Empty;

        public string StateText { get; init; } = string.Empty;

        public int RetryCount { get; init; }

        public string LastError { get; init; } = string.Empty;

        public string UpdatedAt { get; init; } = string.Empty;

        public static PendingLogRow From(PendingLog log)
        {
            var parsed = ParsedVerifyType.Parse(log.VerifyType);
            return new PendingLogRow
            {
                Id = log.Id,
                DeviceId = log.DeviceId,
                StoreCode = log.StoreCode,
                EmployeeCode = log.EmployeeCode,
                PunchTime = FormatDateTimeText(log.PunchTime),
                VerifyText = parsed.VerifyText,
                StateText = parsed.StateText,
                RetryCount = log.RetryCount,
                LastError = log.LastError,
                UpdatedAt = FormatDateTimeText(log.UpdatedAt)
            };
        }
    }

    private sealed class SyncLogRow
    {
        public string Time { get; init; } = string.Empty;

        public string Location { get; init; } = string.Empty;

        public string IpAddress { get; init; } = string.Empty;

        public string Content { get; init; } = string.Empty;

        public string FromDate { get; init; } = string.Empty;

        public string ToDate { get; init; } = string.Empty;

        public string Result { get; init; } = string.Empty;

        public string Data { get; init; } = string.Empty;

        public string Note { get; init; } = string.Empty;

        public static SyncLogRow From(SyncLog log, Device? device) => new()
        {
            Time = FormatDateTimeText(log.StartedAt),
            Location = string.IsNullOrWhiteSpace(device?.StoreCode) ? log.DeviceId : device.StoreCode,
            IpAddress = device?.IpAddress ?? string.Empty,
            Content = GetContent(log),
            FromDate = "",
            ToDate = "",
            Result = TranslateStatus(log.Status),
            Data = GetData(log),
            Note = log.ErrorMessage
        };

        private static string GetContent(SyncLog log)
        {
            if (log.TotalRead > 0 && log.TotalSent > 0)
            {
                return "Lấy và đẩy log";
            }

            if (log.TotalSent > 0)
            {
                return "Đẩy log";
            }

            return log.TotalRead > 0 ? "Lấy log" : "Kiểm tra";
        }

        private static string GetData(SyncLog log)
        {
            var parts = new List<string>();
            if (log.TotalRead > 0)
            {
                parts.Add($"{log.TotalRead} đọc");
            }

            if (log.TotalSent > 0)
            {
                parts.Add($"{log.TotalSent} gửi");
            }

            if (log.TotalFailed > 0)
            {
                parts.Add($"{log.TotalFailed} lỗi");
            }

            return parts.Count == 0 ? "0 log" : string.Join(", ", parts);
        }
    }

    private sealed class DeviceHomeRow
    {
        public string Location { get; init; } = string.Empty;

        public string Status { get; init; } = string.Empty;

        public int LogCount { get; init; }

        public string LastLoadedAt { get; init; } = string.Empty;

        public string Code { get; init; } = string.Empty;

        public string IpAddress { get; init; } = string.Empty;

        public int Port { get; init; }

        public string DeviceType { get; init; } = string.Empty;

        public static DeviceHomeRow From(Device device, int pendingLogs)
        {
            return new DeviceHomeRow
            {
                Location = device.StoreCode,
                Status = !device.IsActive ? "Tạm dừng" : string.IsNullOrWhiteSpace(device.LastError) ? "Hoạt động" : "Có lỗi",
                LogCount = pendingLogs,
                LastLoadedAt = FormatDateTimeText(device.LastSuccessSyncAt ?? string.Empty),
                Code = device.DeviceId,
                IpAddress = device.IpAddress,
                Port = device.Port,
                DeviceType = device.DeviceTypeName
            };
        }
    }

    private sealed class AppErrorRow
    {
        public int Id { get; init; }

        public string ErrorType { get; init; } = string.Empty;

        public string DeviceId { get; init; } = string.Empty;

        public string Message { get; init; } = string.Empty;

        public string Detail { get; init; } = string.Empty;

        public string CreatedAt { get; init; } = string.Empty;

        public static AppErrorRow From(AppError error) => new()
        {
            Id = error.Id,
            ErrorType = ErrorKind(error.ErrorType),
            DeviceId = error.DeviceId,
            Message = error.Message,
            Detail = error.Detail,
            CreatedAt = FormatDateTimeText(error.CreatedAt)
        };
    }

    private static string ErrorKind(string type)
    {
        var code = type.ToUpperInvariant();
        return code.StartsWith("POLL", StringComparison.Ordinal) ? "Thiết bị"
            : code.StartsWith("API", StringComparison.Ordinal) || code.StartsWith("PUSH", StringComparison.Ordinal) ? "Gửi API"
            : code.StartsWith("MAPPING", StringComparison.Ordinal) ? "Ánh xạ"
            : string.IsNullOrWhiteSpace(type) ? "Khác" : type;
    }

    private sealed record ParsedVerifyType(string VerifyText, string StateText)
    {
        public static ParsedVerifyType Parse(string raw)
        {
            var values = raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(part => part.Split(':', 2))
                .Where(parts => parts.Length == 2 && int.TryParse(parts[1], out _))
                .ToDictionary(parts => parts[0], parts => int.Parse(parts[1]), StringComparer.OrdinalIgnoreCase);

            var verify = values.GetValueOrDefault("verify", -1);
            var state = values.GetValueOrDefault("state", -1);
            var work = values.GetValueOrDefault("work", 0);

            var verifyText = verify switch
            {
                0 => "Mật khẩu",
                1 => "Vân tay",
                2 => "Thẻ",
                3 => "Mật khẩu",
                4 => "Thẻ",
                15 => "Khuôn mặt",
                _ when string.IsNullOrWhiteSpace(raw) => "",
                _ => $"Mã xác minh {verify}"
            };

            var stateText = state switch
            {
                0 => "Vào/ra mặc định",
                1 => "Vào",
                2 => "Ra",
                3 => "Tăng ca vào",
                4 => "Tăng ca ra",
                5 => "Ra ngoài",
                _ => state < 0 ? "" : $"Trạng thái {state}"
            };

            if (work > 0)
            {
                stateText = string.IsNullOrWhiteSpace(stateText)
                    ? $"Work {work}"
                    : $"{stateText} | Work {work}";
            }

            return new ParsedVerifyType(verifyText, stateText);
        }
    }

    private static string ShortTime(string value) => DateTime.TryParse(value, out var time)
        ? time.Date == DateTime.Today ? time.ToString("HH:mm") : time.ToString("dd/MM HH:mm")
        : value;

    private static string FormatDateTimeText(string value)
    {
        return DateTime.TryParse(value, out var dateTime)
            ? dateTime.ToString("yyyy-MM-dd HH:mm:ss")
            : value;
    }

    private static string TranslateStatus(string status)
    {
        return status.ToUpperInvariant() switch
        {
            "SUCCESS" => "Thành công",
            "PARTIAL" or "WARNING" => "Có lỗi",
            "FAILED" or "ERROR" => "Thất bại",
            _ => status
        };
    }
}
