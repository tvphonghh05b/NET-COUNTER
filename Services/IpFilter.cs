using System.Net;
using System.Net.Sockets;

namespace InternetMonitor.Services;

public enum TrafficScope
{
    Ignore,
    Lan,
    Internet
}

public readonly record struct IpRuleEntry(IPAddress Address, int? Port)
{
    public bool Matches(IPAddress ip, int port) =>
        Address.Equals(ip) && (!Port.HasValue || Port.Value == port);
}

public static class IpFilter
{
    private sealed class RuleSnapshot
    {
        public IpRuleEntry[] ProxyInternet { get; init; } = Array.Empty<IpRuleEntry>();
        public IpRuleEntry[] ForceLan { get; init; } = Array.Empty<IpRuleEntry>();
    }

    private static volatile RuleSnapshot _rules = new();

    public static (int ProxyCount, int ForceLanCount) ActiveRuleCounts
    {
        get
        {
            var snap = _rules;
            return (snap.ProxyInternet.Length, snap.ForceLan.Length);
        }
    }

    public static void UpdateRules(IEnumerable<string>? proxyInternetLines, IEnumerable<string>? forceLanLines)
    {
        TryParseRules(proxyInternetLines ?? Array.Empty<string>(), out var proxyParsed, out _);
        TryParseRules(forceLanLines ?? Array.Empty<string>(), out var lanParsed, out _);

        _rules = new RuleSnapshot
        {
            ProxyInternet = proxyParsed.ToArray(),
            ForceLan = lanParsed.ToArray()
        };
    }

    /// <summary>
    /// Phân tích danh sách dòng nhập liệu. Chấp nhận "IP", "IP:Port", "[IPv6]:Port" và chú thích sau dấu '#'.
    /// </summary>
    public static bool TryParseRules(
        IEnumerable<string> lines,
        out List<IpRuleEntry> parsed,
        out List<string> invalidLines)
    {
        parsed = new List<IpRuleEntry>();
        invalidLines = new List<string>();

        foreach (var raw in lines)
        {
            var cleaned = raw.Split('#', 2)[0].Trim();
            if (string.IsNullOrEmpty(cleaned))
                continue;

            // Thử phân tích IP thuần trước (tránh nhầm dấu ':' của IPv6 với cổng)
            if (IPAddress.TryParse(cleaned, out var ipOnly))
            {
                if (ipOnly.IsIPv4MappedToIPv6) ipOnly = ipOnly.MapToIPv4();
                parsed.Add(new IpRuleEntry(ipOnly, null));
                continue;
            }

            // Thử phân tích dạng IP:Port hoặc [IPv6]:Port
            if (IPEndPoint.TryParse(cleaned, out var ep) && ep.Port is >= 1 and <= 65535)
            {
                var ip = ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address;
                parsed.Add(new IpRuleEntry(ip, ep.Port));
                continue;
            }

            invalidLines.Add(cleaned);
        }

        return invalidLines.Count == 0;
    }

    public static TrafficScope Classify(
        IPAddress? saddr, int sport,
        IPAddress? daddr, int dport,
        out bool isIPv6)
    {
        isIPv6 = false;
        if (saddr is null || daddr is null)
            return TrafficScope.Ignore;

        if (saddr.IsIPv4MappedToIPv6) saddr = saddr.MapToIPv4();
        if (daddr.IsIPv4MappedToIPv6) daddr = daddr.MapToIPv4();

        // Luôn bỏ qua Loopback, Multicast, Broadcast và địa chỉ chưa xác định
        if (IsLoopbackOrControl(saddr) || IsLoopbackOrControl(daddr))
            return TrafficScope.Ignore;

        isIPv6 = saddr.AddressFamily == AddressFamily.InterNetworkV6 &&
                 daddr.AddressFamily == AddressFamily.InterNetworkV6;

        var snap = _rules;

        // Ưu tiên 1: IP Proxy nội bộ -> Ép tính vào Internet
        if (MatchesAny(snap.ProxyInternet, saddr, sport, daddr, dport))
            return TrafficScope.Internet;

        // Ưu tiên 2: IP ngoại lệ -> Ép tính vào LAN
        if (MatchesAny(snap.ForceLan, saddr, sport, daddr, dport))
            return TrafficScope.Lan;

        // Địa chỉ Link-Local (169.254.x.x hoặc fe80::/10) -> LAN
        if (IsLinkLocal(saddr) || IsLinkLocal(daddr))
            return TrafficScope.Lan;

        // Cả hai đầu đều thuộc dải mạng riêng -> LAN
        if (IsPrivateLan(saddr) && IsPrivateLan(daddr))
            return TrafficScope.Lan;

        return TrafficScope.Internet;
    }

    private static bool MatchesAny(IpRuleEntry[] rules, IPAddress saddr, int sport, IPAddress daddr, int dport)
    {
        for (int i = 0; i < rules.Length; i++)
        {
            if (rules[i].Matches(saddr, sport) || rules[i].Matches(daddr, dport))
                return true;
        }
        return false;
    }

    private static bool IsLoopbackOrControl(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip))
            return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            if (!ip.TryWriteBytes(b, out _)) return true;

            if (b[0] == 0) return true;   // 0.0.0.0/8
            if (b[0] == 127) return true; // 127.0.0.0/8
            if (b[0] >= 224) return true; // Multicast & Broadcast/Reserved
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ip.Equals(IPAddress.IPv6None) || ip.IsIPv6Multicast;
        }

        return true;
    }

    private static bool IsLinkLocal(IPAddress ip)
    {
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            return ip.TryWriteBytes(b, out _) && b[0] == 169 && b[1] == 254;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal;
        }

        return false;
    }

    private static bool IsPrivateLan(IPAddress ip)
    {
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            if (!ip.TryWriteBytes(b, out _)) return true;

            if (b[0] == 10) return true;                               // 10.0.0.0/8
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;  // 172.16.0.0/12
            if (b[0] == 192 && b[1] == 168) return true;               // 192.168.0.0/16
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true; // 100.64.0.0/10
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            Span<byte> b = stackalloc byte[16];
            if (!ip.TryWriteBytes(b, out _)) return true;

            return (b[0] & 0xFE) == 0xFC; // fc00::/7 (ULA)
        }

        return true;
    }
}
