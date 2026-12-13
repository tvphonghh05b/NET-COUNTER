using System.Text.Json;
using InternetMonitor.Models;

namespace InternetMonitor.Services;

public class StorageService
{
    private readonly object _sync = new();
    private readonly string _dataDir;
    private readonly string _dbPath;
    private readonly string _settingsPath;
    private UsageDatabase _db = new();
    private bool _isDirty;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public AppSettings Settings { get; private set; } = new();
    public string DataDirectory => _dataDir;

    public StorageService()
    {
        _dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "InternetMonitor");
        Directory.CreateDirectory(_dataDir);

        _dbPath = Path.Combine(_dataDir, "usage_history.json");
        _settingsPath = Path.Combine(_dataDir, "settings.json");

        Load();
    }

    private void Load()
    {
        lock (_sync)
        {
            if (File.Exists(_dbPath))
            {
                try
                {
                    var json = File.ReadAllText(_dbPath);
                    _db = JsonSerializer.Deserialize<UsageDatabase>(json) ?? new UsageDatabase();
                }
                catch
                {
                    _db = new UsageDatabase();
                }
            }

            if (File.Exists(_settingsPath))
            {
                try
                {
                    var json = File.ReadAllText(_settingsPath);
                    Settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                }
                catch
                {
                    Settings = new AppSettings();
                }
            }
        }
    }

    public void RecordTraffic(string processName, long bytes, bool isDownload, bool isIPv6, TrafficScope scope)
    {
        if (bytes <= 0 || scope == TrafficScope.Ignore) return;

        var todayKey = DateTime.Now.ToString("yyyy-MM-dd");
        lock (_sync)
        {
            if (!_db.Days.TryGetValue(todayKey, out var day))
            {
                day = new DailyRecord { Date = todayKey };
                _db.Days[todayKey] = day;
            }

            if (!day.Apps.TryGetValue(processName, out var appStats))
            {
                appStats = new TrafficStats();
                day.Apps[processName] = appStats;
            }

            if (scope == TrafficScope.Internet)
            {
                day.Total.AddInternet(bytes, isDownload, isIPv6);
                appStats.AddInternet(bytes, isDownload, isIPv6);
            }
            else if (scope == TrafficScope.Lan)
            {
                day.Total.AddLan(bytes, isDownload);
                appStats.AddLan(bytes, isDownload);
            }

            _isDirty = true;
        }
    }

    public TrafficStats GetTodayTotal()
    {
        var todayKey = DateTime.Now.ToString("yyyy-MM-dd");
        lock (_sync)
        {
            return _db.Days.TryGetValue(todayKey, out var day)
                ? day.Total.Clone()
                : new TrafficStats();
        }
    }

    public TrafficStats GetCurrentMonthTotal()
    {
        var monthPrefix = DateTime.Now.ToString("yyyy-MM");
        var sum = new TrafficStats();
        lock (_sync)
        {
            foreach (var (dateKey, day) in _db.Days)
            {
                if (dateKey.StartsWith(monthPrefix, StringComparison.Ordinal))
                    Accumulate(sum, day.Total);
            }
        }
        return sum;
    }

    public List<(string ProcessName, TrafficStats Stats)> GetAppBreakdown(bool currentMonthOnly)
    {
        var filterPrefix = currentMonthOnly
            ? DateTime.Now.ToString("yyyy-MM")
            : DateTime.Now.ToString("yyyy-MM-dd");

        var merged = new Dictionary<string, TrafficStats>(StringComparer.OrdinalIgnoreCase);

        lock (_sync)
        {
            foreach (var (dateKey, day) in _db.Days)
            {
                if (!dateKey.StartsWith(filterPrefix, StringComparison.Ordinal))
                    continue;

                foreach (var (app, st) in day.Apps)
                {
                    if (!merged.TryGetValue(app, out var target))
                    {
                        target = new TrafficStats();
                        merged[app] = target;
                    }
                    Accumulate(target, st);
                }
            }
        }

        return merged
            .OrderByDescending(kv => kv.Value.TotalBytes)
            .ThenByDescending(kv => kv.Value.LanTotalBytes)
            .Select(kv => (kv.Key, kv.Value))
            .ToList();
    }

    public List<DailyRecord> GetDailyHistory()
    {
        lock (_sync)
        {
            return _db.Days.Values
                .OrderByDescending(d => d.Date, StringComparer.Ordinal)
                .Select(d => new DailyRecord
                {
                    Date = d.Date,
                    Total = d.Total.Clone()
                })
                .ToList();
        }
    }

    public List<MonthlySummary> GetMonthlyHistory()
    {
        lock (_sync)
        {
            return _db.Days.Values
                .GroupBy(d => d.Date.Length >= 7 ? d.Date[..7] : d.Date)
                .Select(g =>
                {
                    var total = new TrafficStats();
                    foreach (var d in g)
                        Accumulate(total, d.Total);

                    return new MonthlySummary
                    {
                        Month = g.Key,
                        TrackedDays = g.Count(),
                        Total = total
                    };
                })
                .OrderByDescending(m => m.Month, StringComparer.Ordinal)
                .ToList();
        }
    }

    public void SaveIfDirty(bool force = false)
    {
        string? jsonToWrite = null;
        lock (_sync)
        {
            if (!_isDirty && !force) return;
            jsonToWrite = JsonSerializer.Serialize(_db, JsonOptions);
            _isDirty = false;
        }

        WriteFileAtomic(_dbPath, jsonToWrite);
    }

    public void SaveSettings()
    {
        string json;
        lock (_sync)
        {
            json = JsonSerializer.Serialize(Settings, JsonOptions);
        }
        WriteFileAtomic(_settingsPath, json);
    }

    private static void Accumulate(TrafficStats target, TrafficStats source)
    {
        target.DownloadBytes += source.DownloadBytes;
        target.UploadBytes += source.UploadBytes;
        target.IPv4Bytes += source.IPv4Bytes;
        target.IPv6Bytes += source.IPv6Bytes;
        target.LanDownloadBytes += source.LanDownloadBytes;
        target.LanUploadBytes += source.LanUploadBytes;
    }

    private static void WriteFileAtomic(string path, string content)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }
}
