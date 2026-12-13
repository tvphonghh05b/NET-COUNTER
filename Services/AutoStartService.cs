using System.Diagnostics;

namespace InternetMonitor.Services;

public static class AutoStartService
{
    private const string TaskName = "InternetMonitorETW_AutoStart";

    public static bool IsEnabled()
    {
        var (exitCode, _) = RunSchtasks($"/Query /TN \"{TaskName}\"");
        return exitCode == 0;
    }

    public static bool SetEnabled(bool enable, out string error)
    {
        error = string.Empty;

        if (!enable)
        {
            var (code, output) = RunSchtasks($"/Delete /TN \"{TaskName}\" /F");
            if (code != 0) error = output;
            return code == 0;
        }

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            error = "Không xác định được đường dẫn tệp thực thi.";
            return false;
        }

        string args = $"/Create /F /RL HIGHEST /SC ONLOGON /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\" --minimized\"";
        var (exitCode, result) = RunSchtasks(args);
        if (exitCode != 0)
            error = result;

        return exitCode == 0;
    }

    private static (int ExitCode, string Output) RunSchtasks(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return (-1, "Không thể chạy schtasks.exe");

            string output = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
            proc.WaitForExit(5000);
            return (proc.ExitCode, output.Trim());
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
