using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Core.Rgss;

namespace RPGMakerXP.Modern.Rendering;

public readonly record struct ChunkKey(int Level, int X, int Y);

/// <summary>Couches à composer : <c>ActiveLayer</c> vaut 3 en mode événements, au-dessus des trois couches de tuiles.</summary>
public readonly record struct LayerView(int ActiveLayer, bool CurrentAndBelow, bool DimOthers);

/// <summary>
/// Compose la carte en images de 512 × 512 pixels. Au niveau L une image couvre 16·2^L tuiles : le nombre d'images à
/// l'écran reste constant quel que soit le zoom. La composition a lieu sur des threads d'arrière-plan, les plus proches
/// du centre d'abord ; l'interface ne fait que récupérer des images gelées.
/// </summary>
public sealed class ChunkRenderer
{
    public const int ChunkPixels = 512;
    public const int CoarseLevel = TileAtlas.Levels - 1;
    private const int MaxCachedChunks = 144;

    private sealed class Entry
    {
        public BitmapSource? Image;
        public int Stamp = 1;          // incrémenté à chaque modification de la zone
        public int RenderedStamp;
        public long LastUsed;
    }

    private readonly Dictionary<ChunkKey, Entry> _entries = [];
    private readonly ConcurrentQueue<(int Generation, ChunkKey Key, int Stamp, BitmapSource Image)> _finished = new();
    private readonly Action _onFinished;
    private readonly int _maxWorkers = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    private readonly object _queueGate = new();
    private List<(ChunkKey Key, int Stamp)> _queue = [];
    private readonly HashSet<ChunkKey> _running = [];
    private int _workers;

    private volatile Scene? _scene;
    private int _generation;
    private long _clock;

    private sealed record Scene(int Generation, RgssTable Table, TileAtlas Atlas, LayerView View);

    public ChunkRenderer(Action onFinished) => _onFinished = onFinished;

    public static int TilesPerChunk(int level) => 16 << level;
    public int Columns(int level) => _scene is { } s ? (s.Table.XSize + TilesPerChunk(level) - 1) / TilesPerChunk(level) : 0;
    public int Rows(int level) => _scene is { } s ? (s.Table.YSize + TilesPerChunk(level) - 1) / TilesPerChunk(level) : 0;
    public bool HasScene => _scene != null;

    public void SetScene(RgssTable? table, TileAtlas? atlas, LayerView view, bool keepImages = false, bool sameTiles = false)
    {
        var generation = ++_generation;
        _scene = table == null || atlas == null ? null : new Scene(generation, table, atlas, view);
        lock (_queueGate) { _queue = []; _running.Clear(); }
        if (keepImages && sameTiles) return;
        if (keepImages) foreach (var entry in _entries.Values) entry.Stamp++; // l'ancienne image reste visible jusqu'à la nouvelle
        else _entries.Clear();
    }

    public BitmapSource? Get(ChunkKey key)
    {
        if (!_entries.TryGetValue(key, out var entry)) return null;
        entry.LastUsed = ++_clock;
        return entry.Image;
    }

    public bool IsCurrent(ChunkKey key) => _entries.TryGetValue(key, out var e) && e.Image != null && e.RenderedStamp == e.Stamp;

    /// <summary>Remplace la file d'attente par les images souhaitées, dans l'ordre de priorité.</summary>
    public void Request(IEnumerable<ChunkKey> wanted)
    {
        if (_scene == null) return;
        var queue = new List<(ChunkKey, int)>();
        foreach (var key in wanted)
        {
            if (!_entries.TryGetValue(key, out var entry)) _entries[key] = entry = new Entry { LastUsed = ++_clock };
            if (entry.RenderedStamp != entry.Stamp) queue.Add((key, entry.Stamp));
        }
        queue.Reverse(); // les threads dépilent par la fin
        lock (_queueGate)
        {
            _queue = queue;
            while (_workers < _maxWorkers && _workers < queue.Count)
            {
                _workers++;
                ThreadPool.UnsafeQueueUserWorkItem(static self => ((ChunkRenderer)self!).Work(), this);
            }
        }
    }

    public bool HasPendingWork { get { lock (_queueGate) return _queue.Count > 0 || _running.Count > 0 || !_finished.IsEmpty; } }

    private void Work()
    {
        var buffer = new int[ChunkPixels * ChunkPixels];
        while (true)
        {
            (ChunkKey Key, int Stamp) job;
            Scene? scene;
            lock (_queueGate)
            {
                scene = _scene;
                while (_queue.Count > 0 && _running.Contains(_queue[^1].Key)) _queue.RemoveAt(_queue.Count - 1);
                if (_queue.Count == 0 || scene == null) { _workers--; return; }
                job = _queue[^1];
                _queue.RemoveAt(_queue.Count - 1);
                _running.Add(job.Key);
            }
            try { _finished.Enqueue((scene.Generation, job.Key, job.Stamp, Compose(scene, job.Key, buffer))); }
            finally { lock (_queueGate) if (scene.Generation == _generation) _running.Remove(job.Key); }
            _onFinished();
        }
    }

    private static BitmapSource Compose(Scene scene, ChunkKey key, int[] buffer)
    {
        Array.Clear(buffer);
        var (table, atlas, view) = (scene.Table, scene.Atlas, scene.View);
        var data = table.RawData;
        int size = TileAtlas.TilePixels(key.Level), tiles = TilesPerChunk(key.Level);
        int left = key.X * tiles, top = key.Y * tiles;
        int right = Math.Min(left + tiles, table.XSize), bottom = Math.Min(top + tiles, table.YSize);
        var plane = table.XSize * table.YSize;
        for (var z = 0; z < Math.Min(3, table.ZSize); z++)
        {
            var opacity = 256;
            if (z > view.ActiveLayer)
            {
                if (view.CurrentAndBelow) break;
                if (view.DimOthers) opacity = 90;
            }
            if (view.DimOthers && z == view.ActiveLayer && z > 0) TileAtlas.Darken(buffer);
            for (var y = top; y < bottom; y++)
            {
                var index = z * plane + y * table.XSize + left;
                var offset = (y - top) * size * ChunkPixels;
                for (var x = left; x < right; x++, index++, offset += size)
                    atlas.Blend(TileAtlas.IndexOf(data[index]), key.Level, buffer, ChunkPixels, offset, opacity);
            }
        }
        // En mode événements, toutes les tuiles sont « les autres couches ».
        if (view.DimOthers && view.ActiveLayer >= table.ZSize) TileAtlas.Darken(buffer);
        var image = BitmapSource.Create(ChunkPixels, ChunkPixels, 96, 96, PixelFormats.Pbgra32, null, buffer, ChunkPixels * 4);
        image.Freeze();
        return image;
    }

    /// <summary>Intègre les images terminées (thread d'interface). Renvoie vrai si l'affichage doit être rafraîchi.</summary>
    public bool Collect()
    {
        var any = false;
        while (_finished.TryDequeue(out var done))
        {
            if (done.Generation != _generation || !_entries.TryGetValue(done.Key, out var entry) || done.Stamp < entry.RenderedStamp) continue;
            entry.Image = done.Image;
            entry.RenderedStamp = done.Stamp;
            any = true;
        }
        if (_entries.Count > MaxCachedChunks)
            foreach (var key in _entries.Where(e => e.Key.Level != CoarseLevel).OrderBy(e => e.Value.LastUsed)
                         .Take(_entries.Count - MaxCachedChunks).Select(e => e.Key).ToArray())
                _entries.Remove(key);
        return any;
    }

    /// <summary>Marque les images touchées ; celles de <paramref name="immediateLevel"/> déjà affichées sont recomposées sur-le-champ.</summary>
    public void Invalidate(IReadOnlyCollection<(int X, int Y)> cells, int immediateLevel)
    {
        if (_scene is not { } scene || cells.Count == 0) return;
        int[]? buffer = null;
        var immediate = 0;
        for (var level = 0; level < TileAtlas.Levels; level++)
        {
            var tiles = TilesPerChunk(level);
            foreach (var (x, y) in cells.Select(c => (c.X / tiles, c.Y / tiles)).Distinct())
            {
                if (!_entries.TryGetValue(new ChunkKey(level, x, y), out var entry)) continue;
                entry.Stamp++;
                if (level != immediateLevel || entry.Image == null || ++immediate > 6) continue;
                entry.Image = Compose(scene, new ChunkKey(level, x, y), buffer ??= new int[ChunkPixels * ChunkPixels]);
                entry.RenderedStamp = entry.Stamp;
            }
        }
    }
}
