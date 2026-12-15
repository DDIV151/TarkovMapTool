namespace TarkovMapTool.Core;

/// <summary>
/// 截图目录监控。
/// - FileSystemWatcher 只用于得到“有新截图”的信号，并把事件路径直接作为候选，避免全目录枚举与排序；
/// - 事件先经过防抖合并，再在后台线程解析文件名；
/// - SnapshotDetected 在后台线程触发，订阅方需自行切回 UI 线程；
/// - 只解析文件名，绝不读取图片内容。
/// </summary>
public sealed class ScreenshotMonitor : IDisposable
{
    private const int DebounceMs = 150;

    private readonly object _gate = new();
    private readonly System.Threading.Timer _debounceTimer;

    private FileSystemWatcher? _watcher;
    private string? _directory;
    private string? _pendingPath;
    private bool _pendingFullScan;
    private int _generation;
    private bool _disposed;

    private string? _lastSnapshotPath;
    private string? _lastKnownFile;

    /// <summary>在后台线程触发，订阅方需自行切回 UI 线程。</summary>
    public event Action<PlayerSnapshot>? SnapshotDetected;

    /// <summary>最近一次解析出的玩家状态。</summary>
    public PlayerSnapshot? LatestSnapshot { get; private set; }

    public string? Directory
    {
        get { lock (_gate) return _directory; }
    }

    public ScreenshotMonitor()
    {
        _debounceTimer = new System.Threading.Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>切换截图目录并重开监控。</summary>
    public void ChangeDirectory(string? path)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _pendingPath = null;
            _pendingFullScan = false;
            _lastSnapshotPath = null;
            _lastKnownFile = null;
            LatestSnapshot = null;
            _directory = string.IsNullOrWhiteSpace(path) ? null : path;
            StopWatcherLocked();
            if (!string.IsNullOrWhiteSpace(path)) StartWatcherLocked(path);
        }
    }

    /// <summary>
    /// 立即处理最新截图：已知最新文件时直接复用，否则做一次轻量扫描。
    /// 由热点快捷键或浮窗启动时调用。
    /// </summary>
    public void RefreshLatest()
    {
        string? preferred;
        bool scan;
        lock (_gate)
        {
            if (_disposed || string.IsNullOrEmpty(_directory)) return;
            scan = _lastKnownFile == null;
            preferred = _pendingPath ?? _lastKnownFile;
            _pendingFullScan = false;
        }
        StartProcessing(preferred, scan);
    }

    private void StartWatcherLocked(string path)
    {
        if (!System.IO.Directory.Exists(path)) return;
        try
        {
            var watcher = new FileSystemWatcher(path, "*.png")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite,
                InternalBufferSize = 64 * 1024,
                EnableRaisingEvents = false,
            };
            watcher.Created += OnFileCreated;
            watcher.Renamed += OnFileRenamed;
            watcher.Error += OnWatcherError;
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch
        {
            _watcher = null;
        }
    }

    private void StopWatcherLocked()
    {
        FileSystemWatcher? watcher = _watcher;
        _watcher = null;
        if (watcher == null) return;
        try
        {
            watcher.EnableRaisingEvents = false;
            watcher.Created -= OnFileCreated;
            watcher.Renamed -= OnFileRenamed;
            watcher.Error -= OnWatcherError;
            watcher.Dispose();
        }
        catch
        {
            // 忽略释放异常
        }
    }

    private void OnFileCreated(object sender, FileSystemEventArgs e)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _pendingPath = e.FullPath;
            _lastKnownFile = e.FullPath;
            _pendingFullScan = false;
        }
        _debounceTimer.Change(DebounceMs, Timeout.Infinite);
    }

    private void OnFileRenamed(object sender, RenamedEventArgs e)
    {
        if (!e.FullPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return;
        OnFileCreated(sender, e);
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        // 缓冲区溢出等情况：退化为一次全量扫描
        lock (_gate)
        {
            if (_disposed) return;
            _pendingFullScan = true;
            _pendingPath = null;
        }
        _debounceTimer.Change(300, Timeout.Infinite);
    }

    private void OnDebounceElapsed(object? state)
    {
        string? preferred;
        bool scan;
        lock (_gate)
        {
            if (_disposed) return;
            preferred = _pendingPath;
            scan = _pendingFullScan || preferred == null;
            _pendingPath = null;
            _pendingFullScan = false;
        }
        StartProcessing(preferred, scan);
    }

    private void StartProcessing(string? preferredPath, bool forceScan)
    {
        string? dir;
        int generation;
        lock (_gate)
        {
            if (_disposed || string.IsNullOrEmpty(_directory)) return;
            dir = _directory;
            if (preferredPath != null && !forceScan)
            {
                // 事件路径已经知道，直接使用，无需访问文件系统
            }
            generation = ++_generation;
        }

        Task.Run(() =>
        {
            try
            {
                string? path = !forceScan && preferredPath != null ? preferredPath : FindLatest(dir);
                if (string.IsNullOrEmpty(path)) return;
                if (!ScreenshotParser.TryParseFile(path, out PlayerSnapshot snapshot)) return;

                lock (_gate)
                {
                    if (_disposed || generation != _generation) return;
                    if (path == _lastSnapshotPath) return;
                    _lastSnapshotPath = path;
                    _lastKnownFile = path;
                    LatestSnapshot = snapshot;
                }
                try
                {
                    SnapshotDetected?.Invoke(snapshot);
                }
                catch
                {
                    // 订阅方异常不影响监控
                }
            }
            catch
            {
                // 监控失败不影响主流程
            }
        });
    }

    /// <summary>
    /// 在目录中找到最新的截图：
    /// 文件名以 yyyy-MM-dd[HH-mm] 开头时先按时间前缀筛选（只比较字符串，不访问文件系统），
    /// 同一分钟内再按修改时间取最新；遇到非标准命名时退回逐个比较修改时间。
    /// </summary>
    public static string? FindLatest(string? directory)
    {
        if (string.IsNullOrEmpty(directory) || !System.IO.Directory.Exists(directory)) return null;

        List<string> files;
        try
        {
            files = System.IO.Directory.EnumerateFiles(directory, "*.png").ToList();
        }
        catch
        {
            return null;
        }
        if (files.Count == 0) return null;

        bool allTimestamped = true;
        string? bestPrefix = null;
        var candidates = new List<string>();
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            if (!TryGetTimestampPrefix(name, out string prefix))
            {
                allTimestamped = false;
                break;
            }
            int cmp = bestPrefix == null ? 1 : string.CompareOrdinal(prefix, bestPrefix);
            if (cmp > 0)
            {
                bestPrefix = prefix;
                candidates.Clear();
                candidates.Add(file);
            }
            else if (cmp == 0)
            {
                candidates.Add(file);
            }
        }

        if (!allTimestamped)
            candidates = files;

        if (candidates.Count == 1)
        {
            // 仍需确认文件存在（枚举结果来自目录，通常可信）
            return candidates[0];
        }

        string best = candidates[0];
        DateTime bestTime = SafeLastWriteUtc(best);
        for (int i = 1; i < candidates.Count; i++)
        {
            DateTime time = SafeLastWriteUtc(candidates[i]);
            if (time > bestTime)
            {
                bestTime = time;
                best = candidates[i];
            }
        }
        return best;
    }

    private static bool TryGetTimestampPrefix(string fileName, out string prefix)
    {
        // yyyy-MM-dd[HH-mm]
        prefix = "";
        if (fileName.Length < 17) return false;
        if (fileName[4] != '-' || fileName[7] != '-' || fileName[10] != '[' || fileName[13] != '-' || fileName[16] != ']')
            return false;
        for (int i = 0; i < 17; i++)
        {
            char c = fileName[i];
            if (i is 4 or 7 or 10 or 13 or 16) continue;
            if (!char.IsAsciiDigit(c)) return false;
        }
        prefix = fileName.Substring(0, 17);
        return true;
    }

    private static DateTime SafeLastWriteUtc(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch
        {
            return DateTime.MinValue;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _generation++;
            StopWatcherLocked();
        }
        _debounceTimer.Dispose();
    }
}
