namespace InternetMonitor.Models;

public class TrafficStats
{
    // Lưu lượng Internet
    public long DownloadBytes { get; set; }
    public long UploadBytes { get; set; }
    public long IPv4Bytes { get; set; }
    public long IPv6Bytes { get; set; }

    // Lưu lượng mạng nội bộ (LAN)
    public long LanDownloadBytes { get; set; }
    public long LanUploadBytes { get; set; }

    public long TotalBytes => DownloadBytes + UploadBytes;
    public long LanTotalBytes => LanDownloadBytes + LanUploadBytes;

    public void AddInternet(long bytes, bool isDownload, bool isIPv6)
    {
        if (isDownload) DownloadBytes += bytes;
        else UploadBytes += bytes;

        if (isIPv6) IPv6Bytes += bytes;
        else IPv4Bytes += bytes;
    }

    public void AddLan(long bytes, bool isDownload)
    {
        if (isDownload) LanDownloadBytes += bytes;
        else LanUploadBytes += bytes;
    }

    public TrafficStats Clone() => new()
    {
        DownloadBytes = DownloadBytes,
        UploadBytes = UploadBytes,
        IPv4Bytes = IPv4Bytes,
        IPv6Bytes = IPv6Bytes,
        LanDownloadBytes = LanDownloadBytes,
        LanUploadBytes = LanUploadBytes
    };
}

public class DailyRecord
{
    public string Date { get; set; } = string.Empty; // yyyy-MM-dd
    public TrafficStats Total { get; set; } = new();
    public Dictionary<string, TrafficStats> Apps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class MonthlySummary
{
    public string Month { get; set; } = string.Empty; // yyyy-MM
    public int TrackedDays { get; set; }
    public TrafficStats Total { get; set; } = new();
}

public class UsageDatabase
{
    public Dictionary<string, DailyRecord> Days { get; set; } = new();
}

public class AppSettings
{
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool ExcludeCommonVpnProcesses { get; set; } = false;
    public List<string> ExcludedProcesses { get; set; } = new()
    {
        "wireguard",
        "ProtonVPN.WireGuardService",
        "openvpn",
        "sing-box",
        "xray"
    };

    // Danh sách IP/IP:Port nội bộ nhưng ép tính vào Internet (ví dụ Proxy trong LAN)
    public List<string> ProxyInternetIps { get; set; } = new();

    // Danh sách IP/IP:Port ép tính vào LAN (ví dụ máy nội bộ có IPv6 công cộng)
    public List<string> ForceLanIps { get; set; } = new();

    public int WindowWidth { get; set; } = 1080;
    public int WindowHeight { get; set; } = 660;
}
