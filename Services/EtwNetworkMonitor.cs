using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

namespace InternetMonitor.Services;

public sealed class EtwNetworkMonitor : IDisposable
{
    private const string CustomSessionName = "InternetMonitor_ETW_Session";

    private readonly StorageService _storage;
    private readonly ConcurrentDictionary<int, string> _pidCache = new();
    private TraceEventSession? _session;
    private Thread? _workerThread;
    private volatile bool _running;

    private long _intervalDownloadBytes;
    private long _intervalUploadBytes;
    private long _intervalLanBytes;

    public string? LastError { get; private set; }
    public bool IsRunning => _running;

    public EtwNetworkMonitor(StorageService storage)
    {
        _storage = storage;
        IpFilter.UpdateRules(
            _storage.Settings.ProxyInternetIps,
            _storage.Settings.ForceLanIps);
    }

    public void Start()
    {
        if (_running) return;
        _running = true;

        _workerThread = new Thread(RunEtwLoop)
        {
            Name = "ETW-Network-Listener",
            IsBackground = true
        };
        _workerThread.Start();
    }

    private void RunEtwLoop()
    {
        try
        {
            var sessionName = Environment.OSVersion.Version.Build >= 9200
                ? CustomSessionName
                : KernelTraceEventParser.KernelSessionName;

            var stale = TraceEventSession.GetActiveSession(sessionName);
            if (stale is not null)
            {
                stale.StopOnDispose = true;
                stale.Dispose();
            }

            _session = new TraceEventSession(sessionName)
            {
                StopOnDispose = true
            };

            _session.EnableKernelProvider(KernelTraceEventParser.Keywords.NetworkTCPIP);

            var kernel = _session.Source.Kernel;

            // TCP IPv4
            kernel.TcpIpSend += data => HandlePacket(data.ProcessID, data.ProcessName, data.saddr, data.sport, data.daddr, data.dport, data.size, isDownload: false);
            kernel.TcpIpRecv += data => HandlePacket(data.ProcessID, data.ProcessName, data.saddr, data.sport, data.daddr, data.dport, data.size, isDownload: true);

            // TCP IPv6
            kernel.TcpIpSendIPV6 += data => HandlePacket(data.ProcessID, data.ProcessName, data.saddr, data.sport, data.daddr, data.dport, data.size, isDownload: false);
            kernel.TcpIpRecvIPV6 += data => HandlePacket(data.ProcessID, data.ProcessName, data.saddr, data.sport, data.daddr, data.dport, data.size, isDownload: true);

            // UDP IPv4
            kernel.UdpIpSend += data => HandlePacket(data.ProcessID, data.ProcessName, data.saddr, data.sport, data.daddr, data.dport, data.size, isDownload: false);
            kernel.UdpIpRecv += data => HandlePacket(data.ProcessID, data.ProcessName, data.saddr, data.sport, data.daddr, data.dport, data.size, isDownload: true);

            // UDP IPv6
            kernel.UdpIpSendIPV6 += data => HandlePacket(data.ProcessID, data.ProcessName, data.saddr, data.sport, data.daddr, data.dport, data.size, isDownload: false);
            kernel.UdpIpRecvIPV6 += data => HandlePacket(data.ProcessID, data.ProcessName, data.saddr, data.sport, data.daddr, data.dport, data.size, isDownload: true);

            _session.Source.Process();
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
        finally
        {
            _running = false;
        }
    }

    private void HandlePacket(
        int pid, string? etwProcessName,
        IPAddress? saddr, int sport,
        IPAddress? daddr, int dport,
        int size, bool isDownload)
    {
        if (size <= 0) return;

        var scope = IpFilter.Classify(saddr, sport, daddr, dport, out bool isIPv6);
        if (scope == TrafficScope.Ignore)
            return;

        string procName = ResolveProcessName(pid, etwProcessName);

        // Chỉ áp dụng loại trừ đếm trùng VPN cho lưu lượng Internet
        if (scope == TrafficScope.Internet &&
            _storage.Settings.ExcludeCommonVpnProcesses &&
            _storage.Settings.ExcludedProcesses.Any(p => p.Equals(procName, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        if (scope == TrafficScope.Internet)
        {
            if (isDownload)
                Interlocked.Add(ref _intervalDownloadBytes, size);
            else
                Interlocked.Add(ref _intervalUploadBytes, size);
        }
        else if (scope == TrafficScope.Lan)
        {
            Interlocked.Add(ref _intervalLanBytes, size);
        }

        _storage.RecordTraffic(procName, size, isDownload, isIPv6, scope);
    }

    private string ResolveProcessName(int pid, string? fallbackName)
    {
        if (pid <= 4) return "System";

        if (_pidCache.TryGetValue(pid, out var cached))
            return cached;

        string name;
        try
        {
            using var p = Process.GetProcessById(pid);
            name = p.ProcessName;
        }
        catch
        {
            name = !string.IsNullOrWhiteSpace(fallbackName) ? fallbackName : $"PID_{pid}";
        }

        if (_pidCache.Count > 2000)
            _pidCache.Clear();

        _pidCache[pid] = name;
        return name;
    }

    public (long DownloadBytes, long UploadBytes, long LanBytes) ConsumeIntervalSpeed()
    {
        long dl = Interlocked.Exchange(ref _intervalDownloadBytes, 0);
        long ul = Interlocked.Exchange(ref _intervalUploadBytes, 0);
        long lan = Interlocked.Exchange(ref _intervalLanBytes, 0);
        return (dl, ul, lan);
    }

    public void Dispose()
    {
        _running = false;
        try
        {
            _session?.Stop();
            _session?.Dispose();
        }
        catch
        {
            // Bỏ qua lỗi khi đóng phiên ETW lúc thoát
        }
    }
}
