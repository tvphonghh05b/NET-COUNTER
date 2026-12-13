using InternetMonitor.Services;

namespace InternetMonitor;

public sealed class IpRulesDialog : Form
{
    private readonly TextBox _txtProxyInternet;
    private readonly TextBox _txtForceLan;

    public List<string> ProxyInternetLines { get; private set; } = new();
    public List<string> ForceLanLines { get; private set; } = new();

    public IpRulesDialog(IEnumerable<string> currentProxyIps, IEnumerable<string> currentForceLanIps)
    {
        Text = "Cấu hình IP Proxy & Ngoại lệ";
        Size = new Size(560, 470);
        MinimumSize = new Size(480, 400);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9.5f);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 6,
            ColumnCount = 1,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        var lblHint = new Label
        {
            Text = "Mỗi dòng 1 mục. Hỗ trợ IP thuần (192.168.1.10), IP:Port (192.168.88.1:8080) hoặc [IPv6]:Port. Dùng '#' để ghi chú.",
            AutoSize = true,
            MaximumSize = new Size(510, 0),
            ForeColor = Color.DimGray,
            Margin = new Padding(0, 0, 0, 8)
        };

        var lblProxy = new Label
        {
            Text = "1. IP Proxy nội bộ — Ép tính vào Internet (ví dụ máy chủ Proxy trong LAN):",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Margin = new Padding(0, 2, 0, 4)
        };

        _txtProxyInternet = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            Font = new Font("Consolas", 9.5f),
            Text = string.Join(Environment.NewLine, currentProxyIps)
        };

        var lblLan = new Label
        {
            Text = "2. IP Ngoại lệ — Ép tính vào LAN (ví dụ thiết bị nội bộ dùng IP công cộng / IPv6):",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Margin = new Padding(0, 10, 0, 4)
        };

        _txtForceLan = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            Font = new Font("Consolas", 9.5f),
            Text = string.Join(Environment.NewLine, currentForceLanIps)
        };

        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0)
        };

        var btnSave = new Button { Text = "Lưu & Áp dụng ngay", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
        var btnCancel = new Button { Text = "Hủy", AutoSize = true, DialogResult = DialogResult.Cancel, Padding = new Padding(8, 2, 8, 2) };

        btnSave.Click += OnSaveClick;

        btnPanel.Controls.Add(btnCancel);
        btnPanel.Controls.Add(btnSave);

        root.Controls.Add(lblHint, 0, 0);
        root.Controls.Add(lblProxy, 0, 1);
        root.Controls.Add(_txtProxyInternet, 0, 2);
        root.Controls.Add(lblLan, 0, 3);
        root.Controls.Add(_txtForceLan, 0, 4);
        root.Controls.Add(btnPanel, 0, 5);

        Controls.Add(root);
        CancelButton = btnCancel;
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        var proxyRaw = SplitLines(_txtProxyInternet.Text);
        var lanRaw = SplitLines(_txtForceLan.Text);

        var errors = new List<string>();
        if (!IpFilter.TryParseRules(proxyRaw, out _, out var badProxy))
            errors.Add("IP Proxy không hợp lệ:\n - " + string.Join("\n - ", badProxy));

        if (!IpFilter.TryParseRules(lanRaw, out _, out var badLan))
            errors.Add("IP Ngoại lệ LAN không hợp lệ:\n - " + string.Join("\n - ", badLan));

        if (errors.Count > 0)
        {
            MessageBox.Show(
                string.Join("\n\n", errors),
                "Sai định dạng IP",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        ProxyInternetLines = proxyRaw;
        ForceLanLines = lanRaw;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static List<string> SplitLines(string text) =>
        text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrEmpty(l))
            .ToList();
}
