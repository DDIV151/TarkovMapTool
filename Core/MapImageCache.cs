namespace TarkovMapTool.Core;

/// <summary>
/// 地图图片的 LRU 缓存。浮窗与预览窗共享同一份解码位图；
/// 切换地图时在后台加载新图，旧图在超出容量后释放。
/// </summary>
public sealed class MapImageCache : IDisposable
{
    private sealed class Entry
    {
        public string Path = "";
        public Task<MapImage?>? Task;
        public CancellationTokenSource? Cts;
    }

    private readonly object _gate = new();
    private readonly List<Entry> _entries = new();
    private readonly int _capacity;
    private bool _disposed;

    public MapImageCache(int capacity = 2)
    {
        _capacity = Math.Max(1, capacity);
    }

    public Task<MapImage?> GetAsync(string path, CancellationToken cancellationToken)
    {
        Entry entry;
        lock (_gate)
        {
            if (_disposed) return Task.FromCanceled<MapImage?>(cancellationToken);

            Entry? existing = _entries.FirstOrDefault(e => e.Path == path);
            if (existing != null)
            {
                entry = existing;
                _entries.Remove(entry);
            }
            else
            {
                entry = new Entry { Path = path };
            }
            _entries.Add(entry); // 最近使用放在末尾

            bool needsLoad = entry.Task == null ||
                             entry.Task.IsFaulted ||
                             (entry.Task.IsCompletedSuccessfully && entry.Task.Result == null);
            if (needsLoad)
            {
                entry.Cts?.Dispose();
                var cts = new CancellationTokenSource();
                entry.Cts = cts;
                Entry captured = entry;
                entry.Task = Task.Run(() => LoadEntry(captured, cts));
            }

            EvictLocked();
        }
        return entry.Task!.WaitAsync(cancellationToken);
    }

    private MapImage? LoadEntry(Entry entry, CancellationTokenSource cts)
    {
        MapImage? image = MapImage.TryLoad(entry.Path);
        if (image == null) return null;

        // 解码与缩放档位都在后台线程完成，全部构建完毕后才发布给界面，
        // 绘制线程与构建线程不会同时使用同一张 GDI+ 位图。
        try
        {
            if (!cts.IsCancellationRequested) image.BuildLevels(cts.Token);
        }
        catch
        {
            // 构建中断时继续走下面的校验，失败则释放
        }

        lock (_gate)
        {
            if (_disposed || cts.IsCancellationRequested || !_entries.Contains(entry))
            {
                image.Dispose();
                return null;
            }
        }
        return image;
    }

    private void EvictLocked()
    {
        while (_entries.Count > _capacity)
        {
            Entry old = _entries[0];
            _entries.RemoveAt(0);

            if (old.Task is { IsCompleted: true })
            {
                if (old.Task.IsCompletedSuccessfully) old.Task.Result?.Dispose();
                old.Cts?.Dispose();
            }
            else
            {
                old.Cts?.Cancel();
                old.Task?.ContinueWith(
                    t => { if (t.IsCompletedSuccessfully) t.Result?.Dispose(); },
                    TaskScheduler.Default);
            }
        }
    }

    public void Dispose()
    {
        List<Entry> entries;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            entries = _entries.ToList();
            _entries.Clear();
        }

        foreach (Entry entry in entries)
        {
            if (entry.Task is { IsCompleted: true })
            {
                if (entry.Task.IsCompletedSuccessfully) entry.Task.Result?.Dispose();
                entry.Cts?.Dispose();
            }
            else
            {
                entry.Cts?.Cancel();
                entry.Task?.ContinueWith(
                    t => { if (t.IsCompletedSuccessfully) t.Result?.Dispose(); },
                    TaskScheduler.Default);
            }
        }
    }
}
