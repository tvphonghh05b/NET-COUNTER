using InternetMonitor.Services;
using Microsoft.Diagnostics.Tracing.Session;

namespace InternetMonitor;

internal static class Program
{
    private const string SingleInstanceMutexName = "Global\\InternetMonitor_ETW_SingleInstance";

    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, SingleInstanceMutexName, out bool isNewInstance);
        if (!isNewInstance)
        {
            MessageBox.Show("Internet Monitor đang chạy (kiểm tra biểu tượng ở khay hệ thống).",
                "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();

        if (TraceEventSession.IsElevated() != true)
        {
            MessageBox.Show("Ứng dụng cần chạy với quyền Administrator để đọc Windows ETW.",
                "Thiếu quyền Administrator", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        var storage = new StorageService();
        using var monitor = new EtwNetworkMonitor(storage);
        Application.Run(new MainForm(storage, monitor, startMinimized));
    }
}
