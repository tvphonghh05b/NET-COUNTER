using System.Diagnostics;
using InternetMonitor.Models;
using InternetMonitor.Services;
using Microsoft.Win32;

namespace InternetMonitor;

public class MainForm : Form
{
    private readonly StorageService _storage;
    private readonly EtwNetworkMonitor _monitor;
    private readonly bool _startMinimized;

    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _uiTimer;
    private readonly System.Windows.Forms.Timer _saveTimer;

    private readonly Font _cardMainFont = new("Segoe UI", 13.5f, FontStyle.Bold);
    private readonly Font _cardCompactFont = new("Segoe UI", 10f, FontStyle.Bold);

    private Label _lblTodayTotal = null!;
    private Label _lblTodayDetail = null!;
    private Label _lblMonthTotal = null!;
    private Label _lblMonthDetail = null!;
    private Label _lblSpeed = null!;
    private Label _lblSpeedDetail = null!;
    private Label _lblProtoRatio = null!;
    private Label _lblProtoDetail = null!;

    private ComboBox _cboAppScope = null!;
    private DataGridView _gridApps = null!;
    private DataGridView _gridDaily = null!;
    private DataGridView _gridMonthly = null!;

    private CheckBox _chkAutoStart = null!;
    private CheckBox _chkMinimizeToTray = null!;
    private CheckBox _chkExcludeVpn = null!;
    private ToolStripStatusLabel _statusLabel = null!;

    private bool _allowRealExit;

    public MainForm(StorageService storage, EtwNetworkMonitor monitor, bool startMinimized)
    {
        _storage = storage;
        _monitor = monitor;
        _startMinimized = startMinimized;

        Text = "Internet Monitor (ETW IPv4 + IPv6)";
        MinimumSize = new Size(980, 560);
        Size = new Size(
            Math.Max(980, _storage.Settings.WindowWidth),
            Math.Max(560, _storage.Settings.WindowHeight));
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        BuildUi();

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Internet Monitor (ETW)",
            Visible = true,
            ContextMenuStrip = BuildTrayMenu()
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        _uiTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _uiTimer.Tick += (_, _) => RefreshUi();
        _uiTimer.Start();

        _saveTimer = new System.Windows.Forms.Timer { Interval = 30_000 };
        _saveTimer.Tick += (_, _) => _storage.SaveIfDirty();
        _saveTimer.Start();

        SystemEvents.SessionEnding += OnWindowsSessionEnding;

        _monitor.Start();
        UpdateStatusText();
        RefreshUi();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_startMinimized)
        {
            Hide();
            ShowInTaskbar = false;
        }
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1,
            Padding = new Padding(12, 12, 12, 6)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        // 1. Thẻ tổng quan phía trên
        var cards = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1
        };
        for (int i = 0; i < 4; i++)
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

        cards.Controls.Add(CreateCard($"Internet hôm nay ({DateTime.Now:dd/MM})", _cardMainFont, out _lblTodayTotal, out _lblTodayDetail, Color.FromArgb(240, 248, 255)), 0, 0);
        cards.Controls.Add(CreateCard($"Internet tháng {DateTime.Now:MM/yyyy}", _cardMainFont, out _lblMonthTotal, out _lblMonthDetail, Color.FromArgb(240, 255, 244)), 1, 0);
        cards.Controls.Add(CreateCard("Tốc độ trực tiếp", _cardCompactFont, out _lblSpeed, out _lblSpeedDetail, Color.FromArgb(255, 250, 240)), 2, 0);
        cards.Controls.Add(CreateCard("Đối chiếu tháng (v4 / v6 / LAN)", _cardCompactFont, out _lblProtoRatio, out _lblProtoDetail, Color.FromArgb(248, 245, 255)), 3, 0);

        root.Controls.Add(cards, 0, 0);

        // 2. Các tab chi tiết
        var tabs = new TabControl { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 6) };

        // Tab 1: Theo ứng dụng
        var tabApps = new TabPage("Theo ứng dụng");
        var appLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        appLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        appLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var appBar = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(4, 4, 4, 0) };
        appBar.Controls.Add(new Label { Text = "Phạm vi thống kê:", AutoSize = true, Padding = new Padding(0, 5, 4, 0) });
        _cboAppScope = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        _cboAppScope.Items.AddRange(new object[] { "Tháng hiện tại (từ ngày 01)", "Chỉ hôm nay" });
        _cboAppScope.SelectedIndex = 0;
        _cboAppScope.SelectedIndexChanged += (_, _) => RefreshUi();
        appBar.Controls.Add(_cboAppScope);

        _gridApps = CreateGrid();
        _gridApps.Columns.Add("App", "Ứng dụng / Tiến trình");
        _gridApps.Columns.Add("Down", "Tải xuống (Net)");
        _gridApps.Columns.Add("Up", "Tải lên (Net)");
        _gridApps.Columns.Add("IPv4", "IPv4");
        _gridApps.Columns.Add("IPv6", "IPv6");
        _gridApps.Columns.Add("Total", "Tổng Internet");
        _gridApps.Columns.Add("Lan", "Lưu lượng LAN");

        appLayout.Controls.Add(appBar, 0, 0);
        appLayout.Controls.Add(_gridApps, 0, 1);
        tabApps.Controls.Add(appLayout);

        // Tab 2: Lịch sử ngày
        var tabDaily = new TabPage("Lịch sử theo ngày");
        _gridDaily = CreateGrid();
        _gridDaily.Columns.Add("Date", "Ngày");
        _gridDaily.Columns.Add("Down", "Tải xuống (Net)");
        _gridDaily.Columns.Add("Up", "Tải lên (Net)");
        _gridDaily.Columns.Add("IPv4", "IPv4");
        _gridDaily.Columns.Add("IPv6", "IPv6");
        _gridDaily.Columns.Add("Total", "Tổng Internet");
        _gridDaily.Columns.Add("Lan", "Lưu lượng LAN");
        tabDaily.Controls.Add(_gridDaily);

        // Tab 3: Lịch sử tháng
        var tabMonthly = new TabPage("Lịch sử theo tháng");
        _gridMonthly = CreateGrid();
        _gridMonthly.Columns.Add("Month", "Tháng");
        _gridMonthly.Columns.Add("Days", "Số ngày");
        _gridMonthly.Columns.Add("Down", "Tải xuống (Net)");
        _gridMonthly.Columns.Add("Up", "Tải lên (Net)");
        _gridMonthly.Columns.Add("IPv4", "IPv4");
        _gridMonthly.Columns.Add("IPv6", "IPv6");
        _gridMonthly.Columns.Add("Total", "Tổng Internet");
        _gridMonthly.Columns.Add("Lan", "Lưu lượng LAN");
        tabMonthly.Controls.Add(_gridMonthly);

        tabs.TabPages.Add(tabApps);
        tabs.TabPages.Add(tabDaily);
        tabs.TabPages.Add(tabMonthly);
        root.Controls.Add(tabs, 0, 1);

        // 3. Thanh công cụ phía dưới
        var bottomBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 0)
        };

        _chkAutoStart = new CheckBox
        {
            Text = "Tự khởi động Windows",
            AutoSize = true,
            Checked = AutoStartService.IsEnabled(),
            Margin = new Padding(0, 6, 10, 0)
        };
        _chkAutoStart.CheckedChanged += OnAutoStartChanged;

        _chkMinimizeToTray = new CheckBox
        {
            Text = "Thu nhỏ khay",
            AutoSize = true,
            Checked = _storage.Settings.MinimizeToTrayOnClose,
            Margin = new Padding(0, 6, 10, 0)
        };
        _chkMinimizeToTray.CheckedChanged += (_, _) =>
        {
            _storage.Settings.MinimizeToTrayOnClose = _chkMinimizeToTray.Checked;
            _storage.SaveSettings();
        };

        _chkExcludeVpn = new CheckBox
        {
            Text = "Tránh đếm trùng VPN",
            AutoSize = true,
            Checked = _storage.Settings.ExcludeCommonVpnProcesses,
            Margin = new Padding(0, 6, 12, 0)
        };
        _chkExcludeVpn.CheckedChanged += (_, _) =>
        {
            _storage.Settings.ExcludeCommonVpnProcesses = _chkExcludeVpn.Checked;
            _storage.SaveSettings();
        };

        var btnIpRules = new Button { Text = "IP Proxy / Ngoại lệ", AutoSize = true, Margin = new Padding(0, 2, 6, 0) };
        btnIpRules.Click += OnOpenIpRulesDialog;

        var exportMenu = BuildExportMenu();
        var btnExport = new Button { Text = "Xuất Excel / CSV ▾", AutoSize = true, Margin = new Padding(0, 2, 6, 0) };
        btnExport.Click += (_, _) => exportMenu.Show(btnExport, new Point(0, btnExport.Height));

        var btnSave = new Button { Text = "Lưu ngay", AutoSize = true, Margin = new Padding(0, 2, 6, 0) };
        btnSave.Click += (_, _) =>
        {
            _storage.SaveIfDirty(force: true);
            UpdateStatusText($"Đã lưu lúc {DateTime.Now:HH:mm:ss}");
        };

        var btnOpenFolder = new Button { Text = "Thư mục", AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
        btnOpenFolder.Click += (_, _) => Process.Start("explorer.exe", _storage.DataDirectory);

        bottomBar.Controls.AddRange(new Control[]
        {
            _chkAutoStart, _chkMinimizeToTray, _chkExcludeVpn, btnIpRules, btnExport, btnSave, btnOpenFolder
        });
        root.Controls.Add(bottomBar, 0, 2);

        var statusStrip = new StatusStrip();
        _statusLabel = new ToolStripStatusLabel { Text = "ETW đang chạy..." };
        statusStrip.Items.Add(_statusLabel);

        Controls.Add(root);
        Controls.Add(statusStrip);
    }

    private ContextMenuStrip BuildExportMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Xuất toàn bộ ra Excel (.xlsx — 3 sheet)", null, (_, _) => ExportExcel());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Xuất Lịch sử tháng ra CSV (.csv)", null, (_, _) => ExportCsv(CsvExportTarget.Monthly, "LichSuThang"));
        menu.Items.Add("Xuất Lịch sử ngày ra CSV (.csv)", null, (_, _) => ExportCsv(CsvExportTarget.Daily, "LichSuNgay"));
        menu.Items.Add("Xuất Theo ứng dụng ra CSV (.csv)", null, (_, _) => ExportCsv(CsvExportTarget.Apps, "TheoUngDung"));
        return menu;
    }

    private void ExportExcel()
    {
        using var sfd = new SaveFileDialog
        {
            Title = "Xuất báo cáo Internet Monitor ra Excel",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            FileName = $"InternetMonitor_{DateTime.Now:yyyyMMdd_HHmm}.xlsx"
        };

        if (sfd.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            bool monthScope = _cboAppScope.SelectedIndex == 0;
            ExportService.ExportToExcel(sfd.FileName, _storage, monthScope);
            UpdateStatusText($"Đã xuất Excel: {Path.GetFileName(sfd.FileName)}");
            PromptOpenFile(sfd.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không thể xuất tệp Excel:\n{ex.Message}", "Lỗi xuất báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportCsv(CsvExportTarget target, string prefix)
    {
        using var sfd = new SaveFileDialog
        {
            Title = "Xuất báo cáo ra CSV (UTF-8)",
            Filter = "CSV UTF-8 (*.csv)|*.csv",
            FileName = $"InternetMonitor_{prefix}_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };

        if (sfd.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            bool monthScope = _cboAppScope.SelectedIndex == 0;
            ExportService.ExportToCsv(sfd.FileName, _storage, target, monthScope);
            UpdateStatusText($"Đã xuất CSV: {Path.GetFileName(sfd.FileName)}");
            PromptOpenFile(sfd.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không thể xuất tệp CSV:\n{ex.Message}", "Lỗi xuất báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void PromptOpenFile(string filePath)
    {
        var result = MessageBox.Show(
            $"Đã xuất báo cáo thành công:\n{filePath}\n\nBạn có muốn mở tệp ngay không?",
            "Xuất báo cáo thành công",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information);

        if (result == DialogResult.Yes)
        {
            Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
        }
    }

    private static Panel CreateCard(string title, Font mainFont, out Label mainLabel, out Label subLabel, Color bg)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = bg,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(4),
            Padding = new Padding(10, 7, 10, 6)
        };

        var lblTitle = new Label
        {
            Text = title,
            Dock = DockStyle.Top,
            Height = 20,
            ForeColor = Color.FromArgb(70, 70, 70),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };

        mainLabel = new Label
        {
            Text = "0 B",
            Dock = DockStyle.Top,
            Height = 40,
            Font = mainFont,
            ForeColor = Color.FromArgb(20, 20, 20)
        };

        subLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Fill,
            ForeColor = Color.DimGray,
            Font = new Font("Segoe UI", 8.2f)
        };

        panel.Controls.Add(subLabel);
        panel.Controls.Add(mainLabel);
        panel.Controls.Add(lblTitle);
        return panel;
    }

    private static DataGridView CreateGrid() => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle
    };

    private ContextMenuStrip BuildTrayMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Mở Internet Monitor", null, (_, _) => RestoreFromTray());
        menu.Items.Add("Xuất báo cáo Excel (.xlsx)...", null, (_, _) => ExportExcel());
        menu.Items.Add("IP Proxy / Ngoại lệ...", null, OnOpenIpRulesDialog);
        menu.Items.Add("Lưu dữ liệu ngay", null, (_, _) => _storage.SaveIfDirty(force: true));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Thoát hoàn toàn", null, (_, _) =>
        {
            _allowRealExit = true;
            Close();
        });
        return menu;
    }

    private void OnOpenIpRulesDialog(object? sender, EventArgs e)
    {
        using var dlg = new IpRulesDialog(
            _storage.Settings.ProxyInternetIps,
            _storage.Settings.ForceLanIps);

        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        _storage.Settings.ProxyInternetIps = dlg.ProxyInternetLines;
        _storage.Settings.ForceLanIps = dlg.ForceLanLines;
        _storage.SaveSettings();

        IpFilter.UpdateRules(
            _storage.Settings.ProxyInternetIps,
            _storage.Settings.ForceLanIps);

        UpdateStatusText("Đã áp dụng danh sách IP Proxy / Ngoại lệ");
    }

    private void UpdateStatusText(string? note = null)
    {
        var (proxyCount, lanCount) = IpFilter.ActiveRuleCounts;
        string rulesSummary = $"Quy tắc đang bật: {proxyCount} Proxy Internet, {lanCount} ngoại lệ LAN";

        if (!string.IsNullOrEmpty(_monitor.LastError))
            _statusLabel.Text = $"Lỗi ETW: {_monitor.LastError} | {rulesSummary}";
        else if (!string.IsNullOrEmpty(note))
            _statusLabel.Text = $"{note} | {rulesSummary}";
        else
            _statusLabel.Text = $"ETW đang chạy | {rulesSummary}";
    }

    private void OnAutoStartChanged(object? sender, EventArgs e)
    {
        if (!AutoStartService.SetEnabled(_chkAutoStart.Checked, out string err))
        {
            MessageBox.Show($"Không thể cập nhật tự khởi động:\n{err}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _chkAutoStart.CheckedChanged -= OnAutoStartChanged;
            _chkAutoStart.Checked = AutoStartService.IsEnabled();
            _chkAutoStart.CheckedChanged += OnAutoStartChanged;
        }
    }

    private void RefreshUi()
    {
        var (dlSpeed, ulSpeed, lanSpeed) = _monitor.ConsumeIntervalSpeed();
        var today = _storage.GetTodayTotal();
        var month = _storage.GetCurrentMonthTotal();

        _lblTodayTotal.Text = ExportService.FormatBytes(today.TotalBytes);
        _lblTodayDetail.Text = $"↓ {ExportService.FormatBytes(today.DownloadBytes)} | ↑ {ExportService.FormatBytes(today.UploadBytes)} | LAN: {ExportService.FormatBytes(today.LanTotalBytes)}";

        _lblMonthTotal.Text = ExportService.FormatBytes(month.TotalBytes);
        _lblMonthDetail.Text = $"↓ {ExportService.FormatBytes(month.DownloadBytes)} | ↑ {ExportService.FormatBytes(month.UploadBytes)} | LAN: {ExportService.FormatBytes(month.LanTotalBytes)}";

        _lblSpeed.Text = $"Net ↓ {ExportService.FormatBytes(dlSpeed)}/s\nNet ↑ {ExportService.FormatBytes(ulSpeed)}/s";
        _lblSpeedDetail.Text = $"LAN: {ExportService.FormatBytes(lanSpeed)}/s";

        _lblProtoRatio.Text = $"v4: {ExportService.FormatBytes(month.IPv4Bytes)}\nv6: {ExportService.FormatBytes(month.IPv6Bytes)}";
        _lblProtoDetail.Text = $"Tổng LAN tháng: {ExportService.FormatBytes(month.LanTotalBytes)}";

        string trayText = $"Net tháng: {ExportService.FormatBytes(month.TotalBytes)} | LAN: {ExportService.FormatBytes(month.LanTotalBytes)}";
        _trayIcon.Text = trayText.Length <= 63 ? trayText : trayText[..63];

        if (!string.IsNullOrEmpty(_monitor.LastError))
            UpdateStatusText();

        if (!Visible) return;

        bool monthScope = _cboAppScope.SelectedIndex == 0;
        var apps = _storage.GetAppBreakdown(monthScope);
        _gridApps.Rows.Clear();
        foreach (var (proc, st) in apps.Take(100))
        {
            _gridApps.Rows.Add(
                proc,
                ExportService.FormatBytes(st.DownloadBytes),
                ExportService.FormatBytes(st.UploadBytes),
                ExportService.FormatBytes(st.IPv4Bytes),
                ExportService.FormatBytes(st.IPv6Bytes),
                ExportService.FormatBytes(st.TotalBytes),
                ExportService.FormatBytes(st.LanTotalBytes));
        }

        var daily = _storage.GetDailyHistory();
        _gridDaily.Rows.Clear();
        foreach (var d in daily)
        {
            _gridDaily.Rows.Add(
                d.Date,
                ExportService.FormatBytes(d.Total.DownloadBytes),
                ExportService.FormatBytes(d.Total.UploadBytes),
                ExportService.FormatBytes(d.Total.IPv4Bytes),
                ExportService.FormatBytes(d.Total.IPv6Bytes),
                ExportService.FormatBytes(d.Total.TotalBytes),
                ExportService.FormatBytes(d.Total.LanTotalBytes));
        }

        var monthly = _storage.GetMonthlyHistory();
        _gridMonthly.Rows.Clear();
        foreach (var m in monthly)
        {
            _gridMonthly.Rows.Add(
                m.Month,
                m.TrackedDays,
                ExportService.FormatBytes(m.Total.DownloadBytes),
                ExportService.FormatBytes(m.Total.UploadBytes),
                ExportService.FormatBytes(m.Total.IPv4Bytes),
                ExportService.FormatBytes(m.Total.IPv6Bytes),
                ExportService.FormatBytes(m.Total.TotalBytes),
                ExportService.FormatBytes(m.Total.LanTotalBytes));
        }
    }

    private void RestoreFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = FormWindowState.Normal;
        Activate();
        RefreshUi();
    }

    private void OnWindowsSessionEnding(object sender, SessionEndingEventArgs e)
    {
        _storage.SaveIfDirty(force: true);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowRealExit && _storage.Settings.MinimizeToTrayOnClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
            return;
        }

        if (WindowState == FormWindowState.Normal)
        {
            _storage.Settings.WindowWidth = Width;
            _storage.Settings.WindowHeight = Height;
            _storage.SaveSettings();
        }

        SystemEvents.SessionEnding -= OnWindowsSessionEnding;
        _uiTimer.Stop();
        _saveTimer.Stop();
        _monitor.Dispose();
        _storage.SaveIfDirty(force: true);
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _cardMainFont.Dispose();
        _cardCompactFont.Dispose();

        base.OnFormClosing(e);
    }
}
