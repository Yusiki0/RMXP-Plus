using System.Globalization;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using System.Windows.Controls;

namespace RPGMakerXP.Modern.Controls;

public sealed class MapCanvas : FrameworkElement
{
    private const int TileSize = 32;
    // Chunking keeps the visual tree spatially bounded: WPF can cull off-screen chunks while panning.
    // Larger chunks reduce WPF visual count and per-frame composition overhead.
    // The chunk cache keeps recently visited chunks alive while detaching off-screen visuals.
    private const int ChunkTileSize = 32;
    private const int MaxCachedChunksPerLayer = 128;
    private const double OverviewCacheZoomThreshold = 0.2;
    private const double SimplifiedEventsZoomThreshold = 0.15;
    private const double ChunkBuildBudgetMilliseconds = 4;

    private readonly VisualCollection _visuals;
    private readonly ContainerVisual _mapContainer;

    private readonly ContainerVisual _layer1Visual = new();
    private readonly ContainerVisual _layer2Visual = new();
    private readonly ContainerVisual _layer3Visual = new();
    private readonly Dictionary<(int X, int Y), DrawingVisual?>[] _layerChunks = [new(), new(), new()];
    private readonly HashSet<(int X, int Y)>[] _attachedChunkKeys = [new(), new(), new()];
    private readonly (int StartX, int EndX, int StartY, int EndY)?[] _lastVisibleChunkRanges = new (int, int, int, int)?[3];
    private readonly bool[] _lastVisibleLayerStates = new bool[3];
    private readonly Queue<ChunkBuildRequest> _pendingChunkBuilds = new();
    private readonly HashSet<(int Version, int Layer, int X, int Y)> _queuedChunkBuilds = [];
    private readonly DrawingVisual _eventsVisual = new();
    private readonly DrawingVisual _gridVisual = new();
    private readonly DrawingVisual _selectionVisual = new();

    private readonly MatrixTransform _matrixTransform = new();
    private bool _simplifiedEventsActive;
    // Shared frozen image caches avoid decoding the same RTP/project assets whenever
    // the user switches maps. They are bounded to avoid retaining an entire large project.
    private const int MaxSharedBitmapCacheEntries = 256;
    private const int MaxSharedAutotileCacheEntries = 32;
    private static readonly Dictionary<string, BitmapSource> BitmapCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, BitmapSource[]> AutotilePatternCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, BitmapSource> _tilesetTileCache = [];
    private readonly Dictionary<string, BitmapSource> _eventGraphicCache = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<int, EventEdit> _eventEdits = new Dictionary<int, EventEdit>();

    // Données de carte actuelles
    private MapData? _mapData;
    private bool _mapHasTiles;
    private TilesetData? _tilesetData;
    private AssetResolver? _assetResolver;

    // Bitmaps mises en cache pour le tileset et autotiles
    private BitmapSource? _tilesetBitmap;
    private readonly Dictionary<int, BitmapSource[]> _autotileCache = []; // Slot (0..6) => 48 patterns
    private readonly List<string> _missingAssets = [];

    // Interaction Pan & Zoom
    private bool _isPanning;
    private Point _lastMousePos;
    private Vector _pendingPanOffset;
    private bool _panUpdateQueued;
    private DispatcherOperation? _panOperation;
    private double _pendingZoomFactor = 1.0;
    private Point _pendingZoomCenter;
    private bool _zoomUpdateQueued;
    private DispatcherOperation? _zoomOperation;
    private readonly DispatcherTimer _zoomSettleTimer;
    private readonly DispatcherTimer _chunkBuildTimer;
    private double _currentZoom = 1.0;
    private int _mapVersion;
    private MapEvent? _draggedEvent;
    private Point? _draggedEventPosition;
    private Point? _draggedEventStartPosition;
    private bool _eventDragMoved;

    // Tuile survolée / sélectionnée
    private Point? _hoveredTile;
    private Point? _selectedTile;
    private DispatcherOperation? _hoverUpdateOperation;
    private bool _selectionRedrawPending;
    private bool _hoverInfoUpdatePending;
    private (int X, int Y, short L1, short L2, short L3)? _pendingHoverInfo;

    // Visibilité
    private bool _showLayer1 = true;
    private bool _showLayer2 = true;
    private bool _showLayer3 = true;
    private bool _showEvents = true;
    private bool _showGrid = true;

    private static readonly Pen HoverPen = CreateFrozenPen(Color.FromArgb(180, 250, 204, 21), 1.5);
    private static readonly Pen SelectionPen = CreateFrozenPen(Color.FromArgb(240, 239, 68, 68), 2);
    private static readonly Pen GridPen = CreateFrozenPen(Color.FromRgb(0, 0, 0), 1.0);
    private static readonly Pen MapBorderPen = CreateFrozenPen(Color.FromRgb(59, 130, 246), 2);
    private static readonly Brush SelectionBrush = CreateFrozenBrush(Color.FromArgb(40, 239, 68, 68));
    private static readonly Brush EventBrush = CreateFrozenBrush(Color.FromArgb(70, 0, 0, 0));
    private static readonly Pen EventBorderPen = CreateFrozenPen(Color.FromRgb(255, 255, 255), 1.5);
    private static readonly Brush EventLabelBrush = CreateFrozenBrush(Color.FromArgb(220, 12, 19, 30));
    private static readonly FontFamily OutfitFontFamily = new("pack://application:,,,/Assets/Fonts/#Outfit");
    private static readonly Typeface EventLabelTypeface = new(OutfitFontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    // Événements pour notifier le ViewModel / MainWindow
    public event Action<double>? ZoomChanged;
    public event Action<int, int, short, short, short>? TileHovered;
    public event Action<int, int, short, short, short>? TileClicked;
    public event Action<MapEvent>? EventSelected;
    public event Action<int, int>? NewEventRequested;
    public event Action<MapEvent>? DeleteEventRequested;
    public event Action<MapEvent, int, int>? EventPositionChanged;
    public event Action<IReadOnlyList<string>>? MissingAssetsChanged;

    public double CurrentZoom => _currentZoom;
    public MapData? CurrentMap => _mapData;
    public IReadOnlyList<string> MissingAssets => _missingAssets;

    public void SetEventEdits(IReadOnlyDictionary<int, EventEdit> eventEdits)
    {
        if (ReferenceEquals(_eventEdits, eventEdits)) return;
        _eventEdits = eventEdits;
        RedrawEvents();
    }

    public void UpdateMapData(MapData map)
    {
        _mapData = map;
        RedrawEvents();
        RedrawSelection();
    }

    public bool ShowLayer1
    {
        get => _showLayer1;
        set { if (_showLayer1 == value) return; _showLayer1 = value; RefreshVisibleChunks(1); }
    }

    public bool ShowLayer2
    {
        get => _showLayer2;
        set { if (_showLayer2 == value) return; _showLayer2 = value; RefreshVisibleChunks(2); }
    }

    public bool ShowLayer3
    {
        get => _showLayer3;
        set { if (_showLayer3 == value) return; _showLayer3 = value; RefreshVisibleChunks(3); }
    }

    public bool ShowEvents
    {
        get => _showEvents;
        set { if (_showEvents == value) return; _showEvents = value; RedrawEvents(); }
    }

    public bool ShowGrid
    {
        get => _showGrid;
        set { if (_showGrid == value) return; _showGrid = value; RedrawGrid(); }
    }

    public MapCanvas()
    {
        ClipToBounds = true;
        Focusable = true;

        _mapContainer = new ContainerVisual
        {
            Transform = _matrixTransform
        };
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetBitmapScalingMode(_mapContainer, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(_gridVisual, EdgeMode.Aliased);
        SnapsToDevicePixels = true;

        _mapContainer.Children.Add(_layer1Visual);
        _mapContainer.Children.Add(_layer2Visual);
        _mapContainer.Children.Add(_layer3Visual);
        _mapContainer.Children.Add(_eventsVisual);
        _mapContainer.Children.Add(_gridVisual);
        _mapContainer.Children.Add(_selectionVisual);

        _visuals = new VisualCollection(this) { _mapContainer };
        _zoomSettleTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };
        _zoomSettleTimer.Tick += (_, _) =>
        {
            _zoomSettleTimer.Stop();
            UpdateZoomQuality();
            RefreshVisibleChunks();
            RedrawGrid();
        };
        _chunkBuildTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(1)
        };
        _chunkBuildTimer.Tick += (_, _) => BuildPendingChunks();

        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += OnMouseUp;
        MouseWheel += OnMouseWheel;
        SizeChanged += (_, _) =>
        {
            if (_mapData == null) return;
            _zoomSettleTimer.Stop();
            if (_currentZoom == 1.0) FitToWindow();
            else
            {
                UpdateZoomQuality();
                RefreshVisibleChunks();
                RedrawGrid();
            }
        };
    }

    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];

    public void UnloadMap()
    {
        ++_mapVersion;
        _chunkBuildTimer.Stop();
        _pendingChunkBuilds.Clear();
        _queuedChunkBuilds.Clear();
        _mapData = null;
        _mapHasTiles = false;
        _tilesetData = null;
        _assetResolver = null;
        _tilesetBitmap = null;
        _eventEdits = new Dictionary<int, EventEdit>();
        _missingAssets.Clear();
        _tilesetTileCache.Clear();
        _eventGraphicCache.Clear();
        _autotileCache.Clear();
        foreach (var layer in new[] { _layer1Visual, _layer2Visual, _layer3Visual })
            layer.Children.Clear();
        foreach (var chunks in _layerChunks)
            chunks.Clear();
        foreach (var attached in _attachedChunkKeys)
            attached.Clear();
        Array.Clear(_lastVisibleChunkRanges);
        Array.Clear(_lastVisibleLayerStates);

        using (_eventsVisual.RenderOpen()) { }
        using (_gridVisual.RenderOpen()) { }
        using (_selectionVisual.RenderOpen()) { }

        _matrixTransform.Matrix = Matrix.Identity;
        _currentZoom = 1.0;
        _hoveredTile = null;
        _selectedTile = null;
        _draggedEvent = null;
        _draggedEventPosition = null;
        _draggedEventStartPosition = null;
        _eventDragMoved = false;
        _simplifiedEventsActive = false;
        _hoverUpdateOperation?.Abort();
        _hoverUpdateOperation = null;
        _selectionRedrawPending = false;
        _hoverInfoUpdatePending = false;
        _pendingHoverInfo = null;
        _isPanning = false;
        _pendingPanOffset = default;
        _pendingZoomFactor = 1.0;
        _zoomSettleTimer.Stop();
        _panOperation?.Abort();
        _panOperation = null;
        _panUpdateQueued = false;
        _zoomOperation?.Abort();
        _zoomOperation = null;
        _zoomUpdateQueued = false;
        _gridVisual.Opacity = 1;
        Cursor = Cursors.Arrow;
        if (IsMouseCaptured) ReleaseMouseCapture();

        MissingAssetsChanged?.Invoke(_missingAssets);
        ZoomChanged?.Invoke(_currentZoom);
    }

    public void LoadMap(MapData map, TilesetData? tileset, AssetResolver resolver)
    {
        ++_mapVersion;
        _chunkBuildTimer.Stop();
        _pendingChunkBuilds.Clear();
        _queuedChunkBuilds.Clear();
        _mapData = map;
        _mapHasTiles = HasTiles(map);
        _tilesetData = tileset;
        _assetResolver = resolver;
        _missingAssets.Clear();

        LoadGraphics();

        RedrawLayer(1);
        RedrawLayer(2);
        RedrawLayer(3);
        RedrawEvents();
        RedrawGrid();
        RedrawSelection();

        MissingAssetsChanged?.Invoke(_missingAssets);
        FitToWindow();
    }

    private static bool HasTiles(MapData map)
    {
        foreach (var tileId in map.TileData.RawData)
        {
            if (tileId != 0) return true;
        }

        return false;
    }

    private void LoadGraphics()
    {
        _tilesetBitmap = null;
        _autotileCache.Clear();
        _tilesetTileCache.Clear();
        _eventGraphicCache.Clear();

        if (_tilesetData == null || _assetResolver == null) return;

        // 1. Charger le tileset principal
        if (!string.IsNullOrWhiteSpace(_tilesetData.TilesetName))
        {
            var tilesetPath = _assetResolver.ResolveTilesetImage(_tilesetData.TilesetName);
            if (tilesetPath != null && File.Exists(tilesetPath))
            {
                try
                {
                    _tilesetBitmap = LoadCachedBitmap(tilesetPath);
                }
                catch
                {
                    _missingAssets.Add($"Échec de lecture de l'image de tileset : {_tilesetData.TilesetName}");
                }
            }
            else
            {
                _missingAssets.Add($"Tileset introuvable : {_tilesetData.TilesetName}");
            }
        }

        // 2. Charger les autotiles (7 slots)
        for (var slot = 0; slot < 7; slot++)
        {
            var autotileName = (slot < _tilesetData.AutotileNames.Length) ? _tilesetData.AutotileNames[slot] : null;
            if (string.IsNullOrWhiteSpace(autotileName)) continue;

            var path = _assetResolver.ResolveAutotileImage(autotileName);
            if (path != null && File.Exists(path))
            {
                try
                {
                    var cacheKey = GetAssetCacheKey(path);
                    if (AutotilePatternCache.TryGetValue(cacheKey, out var cachedPatterns))
                    {
                        _autotileCache[slot] = cachedPatterns;
                        continue;
                    }

                    var patterns = AutotileRenderer.Generate48Patterns(LoadCachedBitmap(path));
                    _autotileCache[slot] = patterns;
                    if (AutotilePatternCache.Count >= MaxSharedAutotileCacheEntries)
                        AutotilePatternCache.Remove(AutotilePatternCache.Keys.First());
                    AutotilePatternCache[cacheKey] = patterns;
                }
                catch
                {
                    _missingAssets.Add($"Échec de découpage de l'autotile : {autotileName}");
                }
            }
            else
            {
                _missingAssets.Add($"Autotile introuvable : {autotileName}");
            }
        }
    }

    private static BitmapSource LoadCachedBitmap(string path)
    {
        var cacheKey = GetAssetCacheKey(path);
        if (BitmapCache.TryGetValue(cacheKey, out var cachedBitmap))
        {
            return cachedBitmap;
        }

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = new Uri(path, UriKind.Absolute);
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.EndInit();
        bitmap.Freeze();
        if (BitmapCache.Count >= MaxSharedBitmapCacheEntries)
            BitmapCache.Remove(BitmapCache.Keys.First());
        BitmapCache[cacheKey] = bitmap;
        return bitmap;
    }

    private static string GetAssetCacheKey(string path) =>
        $"{Path.GetFullPath(path)}|{File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture)}";

    private BitmapSource GetTilesetTile(int tileIndex)
    {
        if (_tilesetTileCache.TryGetValue(tileIndex, out var cachedTile))
        {
            return cachedTile;
        }

        var col = tileIndex % 8;
        var row = tileIndex / 8;
        var cropped = new CroppedBitmap(
            _tilesetBitmap!,
            new Int32Rect(col * TileSize, row * TileSize, TileSize, TileSize));
        cropped.Freeze();
        _tilesetTileCache[tileIndex] = cropped;
        return cropped;
    }

    private void RedrawLayer(int layerIndex)
    {
        var layerContainer = layerIndex switch
        {
            1 => _layer1Visual,
            2 => _layer2Visual,
            3 => _layer3Visual,
            _ => null
        };
        if (layerContainer == null) return;

        layerContainer.Children.Clear();
        _layerChunks[layerIndex - 1].Clear();
        _attachedChunkKeys[layerIndex - 1].Clear();
        _lastVisibleChunkRanges[layerIndex - 1] = null;

        var isVisible = layerIndex switch
        {
            1 => _showLayer1,
            2 => _showLayer2,
            3 => _showLayer3,
            _ => false
        };
        if (!isVisible || _mapData == null) return;

        RefreshVisibleChunks(layerIndex);
    }

    private void RefreshVisibleChunks()
    {
        for (var layerIndex = 1; layerIndex <= 3; layerIndex++)
            RefreshVisibleChunks(layerIndex);
    }

    private void RefreshVisibleChunks(int layerIndex)
    {
        if (_mapData == null) return;

        var layerContainer = layerIndex switch
        {
            1 => _layer1Visual,
            2 => _layer2Visual,
            3 => _layer3Visual,
            _ => null
        };
        if (layerContainer == null) return;

        var isVisible = layerIndex switch
        {
            1 => _showLayer1,
            2 => _showLayer2,
            3 => _showLayer3,
            _ => false
        };
        var cacheIndex = layerIndex - 1;
        var chunks = _layerChunks[cacheIndex];
        var attached = _attachedChunkKeys[cacheIndex];
        if (!_mapHasTiles)
        {
            layerContainer.Children.Clear();
            attached.Clear();
            _lastVisibleLayerStates[cacheIndex] = isVisible;
            _lastVisibleChunkRanges[cacheIndex] = null;
            return;
        }

        var visibleRange = isVisible ? GetVisibleChunkRange() : null;
        if (_lastVisibleLayerStates[cacheIndex] == isVisible &&
            _lastVisibleChunkRanges[cacheIndex] == visibleRange)
        {
            return;
        }

        _lastVisibleLayerStates[cacheIndex] = isVisible;
        _lastVisibleChunkRanges[cacheIndex] = visibleRange;

        if (!isVisible)
        {
            layerContainer.Children.Clear();
            attached.Clear();
            // Keep the cached chunk drawings. Toggling a layer no longer forces every
            // visible chunk to be rasterized and rebuilt again.
            return;
        }

        if (visibleRange is not { } range)
        {
            layerContainer.Children.Clear();
            attached.Clear();
            return;
        }

        bool IsInRange((int X, int Y) key) =>
            key.X >= range.StartX && key.X <= range.EndX &&
            key.Y >= range.StartY && key.Y <= range.EndY;

        // Detach off-screen visuals, but keep their drawing data in a bounded cache.
        foreach (var key in attached.ToArray())
        {
            if (IsInRange(key)) continue;
            if (chunks.TryGetValue(key, out var oldVisual) && oldVisual != null)
                layerContainer.Children.Remove(oldVisual);
            attached.Remove(key);
        }

        // Build only missing chunks. Null entries cache empty chunks as well, avoiding
        // repeated scans of empty map regions during zoom and pan.
        for (var chunkY = range.StartY; chunkY <= range.EndY; chunkY++)
        {
            for (var chunkX = range.StartX; chunkX <= range.EndX; chunkX++)
            {
                var key = (chunkX, chunkY);
                if (!chunks.TryGetValue(key, out var visual))
                {
                    QueueChunkBuild(layerIndex, key);
                    continue;
                }

                if (visual != null && attached.Add(key))
                    layerContainer.Children.Add(visual);
            }
        }

        if (_pendingChunkBuilds.Count > 0)
            _chunkBuildTimer.Start();

        // Bound memory for explored areas. Never evict a currently visible chunk.
        if (chunks.Count > MaxCachedChunksPerLayer)
        {
            foreach (var key in chunks.Keys.Where(key => !IsInRange(key)).ToArray())
            {
                if (chunks.Count <= MaxCachedChunksPerLayer) break;
                if (attached.Remove(key) && chunks.TryGetValue(key, out var visual) && visual != null)
                    layerContainer.Children.Remove(visual);
                chunks.Remove(key);
            }
        }
    }

    private void QueueChunkBuild(int layerIndex, (int X, int Y) key)
    {
        var requestKey = (_mapVersion, layerIndex, key.X, key.Y);
        if (!_queuedChunkBuilds.Add(requestKey)) return;

        _pendingChunkBuilds.Enqueue(new ChunkBuildRequest(_mapVersion, layerIndex, key.X, key.Y));
    }

    private void BuildPendingChunks()
    {
        var stopwatch = Stopwatch.StartNew();
        while (_pendingChunkBuilds.TryDequeue(out var request))
        {
            _queuedChunkBuilds.Remove((request.Version, request.LayerIndex, request.X, request.Y));
            if (request.Version != _mapVersion || _mapData == null) continue;

            var layerIndex = request.LayerIndex;
            var layerOffset = layerIndex - 1;
            var isVisible = layerIndex switch
            {
                1 => _showLayer1,
                2 => _showLayer2,
                3 => _showLayer3,
                _ => false
            };
            if (!isVisible) continue;

            var range = GetVisibleChunkRange();
            if (range is not { } visibleRange ||
                request.X < visibleRange.StartX || request.X > visibleRange.EndX ||
                request.Y < visibleRange.StartY || request.Y > visibleRange.EndY)
            {
                continue;
            }

            var key = (request.X, request.Y);
            var chunks = _layerChunks[layerOffset];
            if (!chunks.ContainsKey(key))
            {
                var visual = CreateChunkVisual(layerIndex, request.X, request.Y);
                chunks.Add(key, visual);
                if (visual != null && _attachedChunkKeys[layerOffset].Add(key))
                    GetLayerVisual(layerIndex).Children.Add(visual);
            }

            if (stopwatch.Elapsed.TotalMilliseconds >= ChunkBuildBudgetMilliseconds)
                break;
        }

        if (_pendingChunkBuilds.Count == 0)
            _chunkBuildTimer.Stop();
    }

    private ContainerVisual GetLayerVisual(int layerIndex) => layerIndex switch
    {
        1 => _layer1Visual,
        2 => _layer2Visual,
        3 => _layer3Visual,
        _ => throw new ArgumentOutOfRangeException(nameof(layerIndex))
    };

    private readonly record struct ChunkBuildRequest(int Version, int LayerIndex, int X, int Y);

    private (int StartX, int EndX, int StartY, int EndY)? GetVisibleChunkRange()
    {
        if (_mapData == null || ActualWidth <= 0 || ActualHeight <= 0) return null;

        var matrix = _matrixTransform.Matrix;
        if (!matrix.HasInverse) return null;
        matrix.Invert();

        var topLeft = matrix.Transform(new Point(0, 0));
        var bottomRight = matrix.Transform(new Point(ActualWidth, ActualHeight));
        var chunkPixelSize = TileSize * ChunkTileSize;
        var chunkCountX = (_mapData.Width + ChunkTileSize - 1) / ChunkTileSize;
        var chunkCountY = (_mapData.Height + ChunkTileSize - 1) / ChunkTileSize;
        if (chunkCountX == 0 || chunkCountY == 0) return null;

        var minX = Math.Min(topLeft.X, bottomRight.X);
        var maxX = Math.Max(topLeft.X, bottomRight.X);
        var minY = Math.Min(topLeft.Y, bottomRight.Y);
        var maxY = Math.Max(topLeft.Y, bottomRight.Y);
        if (maxX < 0 || maxY < 0 || minX >= _mapData.Width * TileSize || minY >= _mapData.Height * TileSize)
            return null;

        const int overscanChunks = 1;
        var startX = Math.Clamp((int)Math.Floor(minX / chunkPixelSize) - overscanChunks, 0, chunkCountX - 1);
        var endX = Math.Clamp((int)Math.Floor(maxX / chunkPixelSize) + overscanChunks, 0, chunkCountX - 1);
        var startY = Math.Clamp((int)Math.Floor(minY / chunkPixelSize) - overscanChunks, 0, chunkCountY - 1);
        var endY = Math.Clamp((int)Math.Floor(maxY / chunkPixelSize) + overscanChunks, 0, chunkCountY - 1);

        return (startX, endX, startY, endY);
    }

    private DrawingVisual? CreateChunkVisual(int layerIndex, int chunkX, int chunkY)
    {
        if (_mapData == null) return null;

        var z = layerIndex - 1;
        var table = _mapData.TileData;
        var width = _mapData.Width;
        var height = _mapData.Height;
        chunkX *= ChunkTileSize;
        chunkY *= ChunkTileSize;

        var chunkVisual = new DrawingVisual();
        var hasContent = false;
        using (var dc = chunkVisual.RenderOpen())
        {
            var endY = Math.Min(chunkY + ChunkTileSize, height);
            var endX = Math.Min(chunkX + ChunkTileSize, width);
            for (var y = chunkY; y < endY; y++)
            {
                for (var x = chunkX; x < endX; x++)
                {
                    var tileId = table[x, y, z];
                    if (tileId <= 0) continue;

                    var destRect = new Rect(x * TileSize, y * TileSize, TileSize, TileSize);

                    if (AutotileHelper.IsAutotile(tileId))
                    {
                        var (slot, pattern) = AutotileHelper.GetAutotileSlotAndPattern(tileId);
                        if (_autotileCache.TryGetValue(slot, out var patterns) &&
                            pattern >= 0 && pattern < patterns.Length)
                        {
                            dc.DrawImage(patterns[pattern], destRect);
                        }
                        else
                        {
                            DrawDiagnosticTile(dc, destRect, $"AT{slot}", Color.FromArgb(60, 59, 130, 246));
                        }

                        hasContent = true;
                    }
                    else if (tileId >= 384)
                    {
                        if (_tilesetBitmap != null)
                        {
                            var tileIndex = tileId - 384;
                            var srcX = (tileIndex % 8) * TileSize;
                            var srcY = (tileIndex / 8) * TileSize;

                            if (srcX + TileSize <= _tilesetBitmap.PixelWidth &&
                                srcY + TileSize <= _tilesetBitmap.PixelHeight)
                            {
                                dc.DrawImage(GetTilesetTile(tileIndex), destRect);
                            }
                            else
                            {
                                DrawDiagnosticTile(dc, destRect, $"{tileId}", Color.FromArgb(60, 234, 88, 12));
                            }
                        }
                        else
                        {
                            DrawDiagnosticTile(dc, destRect, $"{tileId}", Color.FromArgb(40, 107, 114, 128));
                        }

                        hasContent = true;
                    }
                }
            }
        }

        return hasContent ? chunkVisual : null;
    }

    private static void DrawDiagnosticTile(DrawingContext dc, Rect rect, string label, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(120, color.R, color.G, color.B)), 1);
        pen.Freeze();

        dc.DrawRectangle(brush, pen, rect);

        var ft = new FormattedText(
            label,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(OutfitFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            9,
            Brushes.White,
            1.0);
        dc.DrawText(ft, new Point(rect.X + 2, rect.Y + 2));
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen CreateFrozenPen(Color color, double thickness)
    {
        var pen = new Pen(CreateFrozenBrush(color), thickness);
        pen.Freeze();
        return pen;
    }

    private void RedrawEvents()
    {
        using var dc = _eventsVisual.RenderOpen();
        if (!_showEvents || _mapData == null) return;

        foreach (var ev in _mapData.Events.Values)
        {
            _eventEdits.TryGetValue(ev.Id, out var edit);
            var eventPosition = ReferenceEquals(ev, _draggedEvent) && _draggedEventPosition.HasValue
                ? _draggedEventPosition.Value
                : edit != null
                    ? new Point(edit.X, edit.Y)
                    : new Point(ev.X, ev.Y);
            if (_simplifiedEventsActive)
            {
                var markerCenter = new Point(
                    eventPosition.X * TileSize + TileSize / 2,
                    eventPosition.Y * TileSize + TileSize / 2);
                dc.DrawEllipse(EventBrush, EventBorderPen, markerCenter, 5, 5);
                continue;
            }

            var tileRect = new Rect(eventPosition.X * TileSize, eventPosition.Y * TileSize, TileSize, TileSize);
            var markerRect = new Rect(tileRect.X + 2, tileRect.Y + 2, TileSize - 4, TileSize - 4);
            dc.DrawRoundedRectangle(EventBrush, EventBorderPen, markerRect, 4, 4);

            var firstPage = ev.Pages.Count > 0 ? ev.Pages[0] : null;
            if (firstPage != null && edit?.PageEdits.TryGetValue(firstPage.Index, out var pageEdit) == true)
            {
                firstPage = ToEditedPage(firstPage, pageEdit);
            }

            var hasGraphic = firstPage != null && TryDrawEventGraphic(dc, firstPage, markerRect);
            if (hasGraphic)
            {
                dc.DrawRoundedRectangle(null, EventBorderPen, markerRect, 4, 4);
            }

            var label = $"{ev.Id}";
            var ft = new FormattedText(
                label,
                CultureInfo.InvariantCulture,
                System.Windows.FlowDirection.LeftToRight,
                EventLabelTypeface,
                8,
                Brushes.White,
                1.0);

            const double labelPaddingX = 2;
            const double labelPaddingY = 1;
            var labelRect = new Rect(
                markerRect.Right - ft.Width - labelPaddingX * 2 - 1,
                markerRect.Bottom - ft.Height - labelPaddingY * 2 - 1,
                ft.Width + labelPaddingX * 2,
                ft.Height + labelPaddingY * 2);
            dc.DrawRoundedRectangle(EventLabelBrush, null, labelRect, 2, 2);
            var textPos = new Point(labelRect.X + labelPaddingX, labelRect.Y + labelPaddingY);
            dc.DrawText(ft, textPos);
        }
    }

    private static MapEventPage ToEditedPage(MapEventPage page, EventPageEdit edit) => new()
    {
        Index = page.Index,
        TileId = edit.TileId,
        CharacterName = edit.CharacterName,
        CharacterHue = edit.CharacterHue,
        Direction = edit.Direction,
        Pattern = edit.Pattern,
        Opacity = edit.Opacity,
        BlendType = edit.BlendType
    };

    private bool TryDrawEventGraphic(DrawingContext dc, MapEventPage page, Rect destination)
    {
        if (page.TileId >= 384 && _tilesetBitmap != null)
        {
            var tileIndex = page.TileId - 384;
            var srcX = tileIndex % 8 * TileSize;
            var srcY = tileIndex / 8 * TileSize;
            if (srcX + TileSize <= _tilesetBitmap.PixelWidth &&
                srcY + TileSize <= _tilesetBitmap.PixelHeight)
            {
                dc.DrawImage(GetTilesetTile(tileIndex), destination);
                return true;
            }
        }

        if (string.IsNullOrWhiteSpace(page.CharacterName) || _assetResolver == null)
        {
            return false;
        }

        var path = _assetResolver.ResolveAsset("Graphics", "Characters", page.CharacterName);
        if (path == null || !File.Exists(path))
        {
            return false;
        }

        try
        {
            var pattern = Math.Clamp(page.Pattern, 0, 3);
            var directionRow = page.Direction switch
            {
                2 => 0,
                4 => 1,
                6 => 2,
                8 => 3,
                _ => 0
            };
            var cacheKey = $"{GetAssetCacheKey(path)}|{directionRow}|{pattern}";
            if (!_eventGraphicCache.TryGetValue(cacheKey, out var sprite))
            {
                var bitmap = LoadCachedBitmap(path);
                var frameWidth = bitmap.PixelWidth / 4;
                var frameHeight = bitmap.PixelHeight / 4;
                if (frameWidth <= 0 || frameHeight <= 0)
                {
                    return false;
                }

                sprite = new CroppedBitmap(
                    bitmap,
                    new Int32Rect(
                        pattern * frameWidth,
                        directionRow * frameHeight,
                        frameWidth,
                        frameHeight));
                sprite.Freeze();
                _eventGraphicCache[cacheKey] = sprite;
            }

            dc.DrawImage(sprite, destination);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private void RedrawGrid()
    {
        using var dc = _gridVisual.RenderOpen();
        if (!_showGrid || _currentZoom < OverviewCacheZoomThreshold || _mapData == null || ActualWidth <= 0 || ActualHeight <= 0) return;

        var mapWidth = _mapData.Width * TileSize;
        var mapHeight = _mapData.Height * TileSize;
        var matrix = _matrixTransform.Matrix;
        if (!matrix.HasInverse) return;
        matrix.Invert();

        var topLeft = matrix.Transform(new Point(0, 0));
        var bottomRight = matrix.Transform(new Point(ActualWidth, ActualHeight));
        var left = Math.Max(0, Math.Min(topLeft.X, bottomRight.X));
        var top = Math.Max(0, Math.Min(topLeft.Y, bottomRight.Y));
        var right = Math.Min(mapWidth, Math.Max(topLeft.X, bottomRight.X));
        var bottom = Math.Min(mapHeight, Math.Max(topLeft.Y, bottomRight.Y));
        if (left >= right || top >= bottom) return;

        var gridGeometry = new StreamGeometry();
        using (var context = gridGeometry.Open())
        {
        var firstColumn = (int)Math.Floor(left / TileSize);
        var lastColumn = (int)Math.Ceiling(right / TileSize);
        for (var column = firstColumn; column <= lastColumn; column++)
        {
            var x = column * TileSize;
                context.BeginFigure(new Point(x, top), false, false);
                context.LineTo(new Point(x, bottom), true, false);
        }

        var firstRow = (int)Math.Floor(top / TileSize);
        var lastRow = (int)Math.Ceiling(bottom / TileSize);
        for (var row = firstRow; row <= lastRow; row++)
        {
            var y = row * TileSize;
                context.BeginFigure(new Point(left, y), false, false);
                context.LineTo(new Point(right, y), true, false);
        }
        }
        gridGeometry.Freeze();
        dc.DrawGeometry(null, GridPen, gridGeometry);

        var borderGeometry = new StreamGeometry();
        var hasBorder = false;
        using (var context = borderGeometry.Open())
        {
        if (Math.Min(topLeft.Y, bottomRight.Y) <= 0)
            {
                context.BeginFigure(new Point(left, 0), false, false);
                context.LineTo(new Point(right, 0), true, false);
                hasBorder = true;
            }
        if (Math.Max(topLeft.Y, bottomRight.Y) >= mapHeight)
            {
                context.BeginFigure(new Point(left, mapHeight), false, false);
                context.LineTo(new Point(right, mapHeight), true, false);
                hasBorder = true;
            }
        if (Math.Min(topLeft.X, bottomRight.X) <= 0)
            {
                context.BeginFigure(new Point(0, top), false, false);
                context.LineTo(new Point(0, bottom), true, false);
                hasBorder = true;
            }
        if (Math.Max(topLeft.X, bottomRight.X) >= mapWidth)
            {
                context.BeginFigure(new Point(mapWidth, top), false, false);
                context.LineTo(new Point(mapWidth, bottom), true, false);
                hasBorder = true;
            }
        }
        if (hasBorder)
        {
            borderGeometry.Freeze();
            dc.DrawGeometry(null, MapBorderPen, borderGeometry);
        }
    }

    private void RedrawSelection()
    {
        using var dc = _selectionVisual.RenderOpen();

        // Tuile survolée
        if (_hoveredTile.HasValue && _mapData != null)
        {
            var hx = (int)_hoveredTile.Value.X;
            var hy = (int)_hoveredTile.Value.Y;
            if (hx >= 0 && hx < _mapData.Width && hy >= 0 && hy < _mapData.Height)
            {
                dc.DrawRectangle(null, HoverPen, new Rect(hx * TileSize, hy * TileSize, TileSize, TileSize));
            }
        }

        // Tuile sélectionnée
        if (_selectedTile.HasValue && _mapData != null)
        {
            var sx = (int)_selectedTile.Value.X;
            var sy = (int)_selectedTile.Value.Y;
            if (sx >= 0 && sx < _mapData.Width && sy >= 0 && sy < _mapData.Height)
            {
                dc.DrawRectangle(SelectionBrush, SelectionPen, new Rect(sx * TileSize, sy * TileSize, TileSize, TileSize));
            }
        }
    }

    public void ZoomIn() => ZoomAt(1.25, new Point(ActualWidth / 2, ActualHeight / 2));
    public void ZoomOut() => ZoomAt(0.8, new Point(ActualWidth / 2, ActualHeight / 2));
    public void ResetZoom()
    {
        _zoomSettleTimer.Stop();
        _currentZoom = 1.0;
        _matrixTransform.Matrix = Matrix.Identity;
        UpdateZoomQuality();
        RefreshVisibleChunks();
        RedrawGrid();
        ZoomChanged?.Invoke(_currentZoom);
    }

    public void FitToWindow()
    {
        if (_mapData == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        _zoomSettleTimer.Stop();

        var mapWidth = _mapData.Width * TileSize;
        var mapHeight = _mapData.Height * TileSize;

        var scaleX = (ActualWidth - 40) / mapWidth;
        var scaleY = (ActualHeight - 40) / mapHeight;
        var scale = Math.Min(Math.Min(scaleX, scaleY), 2.0); // max 200% pour petit ajustement
        if (scale < 0.1) scale = 0.1;

        _currentZoom = scale;
        var offsetX = (ActualWidth - mapWidth * scale) / 2;
        var offsetY = (ActualHeight - mapHeight * scale) / 2;

        var m = new Matrix();
        m.Scale(scale, scale);
        m.Translate(offsetX, offsetY);
        _matrixTransform.Matrix = m;

        UpdateZoomQuality();
        RefreshVisibleChunks();
        RedrawGrid();
        ZoomChanged?.Invoke(_currentZoom);
    }

    private void ZoomAt(double factor, Point center, bool refreshContent = true)
    {
        var newZoom = _currentZoom * factor;
        if (newZoom is < 0.1 or > 8.0) return;

        var m = _matrixTransform.Matrix;
        m.ScaleAt(factor, factor, center.X, center.Y);
        _matrixTransform.Matrix = m;

        _currentZoom = newZoom;
        if (refreshContent)
        {
            _zoomSettleTimer.Stop();
            UpdateZoomQuality();
            RefreshVisibleChunks();
            RedrawGrid();
        }
        else
        {
            _zoomSettleTimer.Stop();
            _zoomSettleTimer.Start();
        }
        ZoomChanged?.Invoke(_currentZoom);
    }

    private void UpdateZoomQuality()
    {
        var simplifyEvents = _currentZoom < SimplifiedEventsZoomThreshold;
        if (_simplifiedEventsActive != simplifyEvents)
        {
            _simplifiedEventsActive = simplifyEvents;
            RedrawEvents();
        }
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        if (e.ChangedButton == MouseButton.Right)
        {
            var rightMapPos = GetMapCoordinates(e.GetPosition(this));
            if (rightMapPos is { } rightTile && _mapData != null)
            {
                var rx = (int)rightTile.X;
                var ry = (int)rightTile.Y;
                if (rx >= 0 && rx < _mapData.Width && ry >= 0 && ry < _mapData.Height)
                {
                    _selectedTile = new Point(rx, ry);
                    RedrawSelection();
                    var existing = _mapData.Events.Values.FirstOrDefault(ev =>
                        (_eventEdits.TryGetValue(ev.Id, out var edit) ? edit.X == rx && edit.Y == ry : ev.X == rx && ev.Y == ry));
                    var menu = new ContextMenu();
                    var create = new MenuItem { Header = "Nouvel événement", IsEnabled = existing == null };
                    create.Click += (_, _) => NewEventRequested?.Invoke(rx, ry);
                    menu.Items.Add(create);
                    if (existing != null)
                    {
                        var open = new MenuItem { Header = $"Ouvrir EV{existing.Id:D3} — {existing.Name}" };
                        open.Click += (_, _) => EventSelected?.Invoke(existing);
                        menu.Items.Add(open);
                        var delete = new MenuItem { Header = $"Supprimer EV{existing.Id:D3}…" };
                        delete.Click += (_, _) => DeleteEventRequested?.Invoke(existing);
                        menu.Items.Add(new Separator());
                        menu.Items.Add(delete);
                    }
                    ContextMenu = menu;
                    menu.PlacementTarget = this;
                    menu.IsOpen = true;
                    e.Handled = true;
                    return;
                }
            }
            return;
        }

        if (e.ChangedButton == MouseButton.Middle ||
            (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))
        {
            _isPanning = true;
            _gridVisual.Opacity = 0;
            _lastMousePos = e.GetPosition(this);
            Cursor = Cursors.SizeAll;
            CaptureMouse();
            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButton.Left)
        {
            var mapPos = GetMapCoordinates(e.GetPosition(this));
            if (mapPos.HasValue && _mapData != null)
            {
                var tx = (int)mapPos.Value.X;
                var ty = (int)mapPos.Value.Y;
                if (tx >= 0 && tx < _mapData.Width && ty >= 0 && ty < _mapData.Height)
                {
                    _selectedTile = new Point(tx, ty);
                    RedrawSelection();

                    var l1 = _mapData.TileData[tx, ty, 0];
                    var l2 = _mapData.TileData[tx, ty, 1];
                    var l3 = _mapData.TileData[tx, ty, 2];
                    TileClicked?.Invoke(tx, ty, l1, l2, l3);

                    var evt = _showEvents
                        ? _mapData.Events.Values.FirstOrDefault(ev =>
                            (_eventEdits.TryGetValue(ev.Id, out var edit) ? edit.X == tx && edit.Y == ty : ev.X == tx && ev.Y == ty))
                        : null;
                    if (evt != null)
                    {
                        if (e.ClickCount >= 2)
                        {
                            EventSelected?.Invoke(evt);
                            e.Handled = true;
                            return;
                        }

                        _draggedEvent = evt;
                        _draggedEventPosition = new Point(tx, ty);
                        _draggedEventStartPosition = new Point(tx, ty);
                        _eventDragMoved = false;
                        _lastMousePos = e.GetPosition(this);
                        Cursor = Cursors.SizeAll;
                        CaptureMouse();
                        e.Handled = true;
                    }
                    else if (e.ClickCount >= 2)
                    {
                        NewEventRequested?.Invoke(tx, ty);
                        e.Handled = true;
                    }
                }
            }
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        var pos = e.GetPosition(this);

        if (_isPanning)
        {
            var delta = pos - _lastMousePos;
            _lastMousePos = pos;
            QueuePan(delta);
            return;
        }

        if (_draggedEvent != null && e.LeftButton == MouseButtonState.Pressed)
        {
            var dragMapPos = GetMapCoordinates(pos);
            if (dragMapPos is { } target &&
                _mapData != null &&
                target.X >= 0 && target.X < _mapData.Width &&
                target.Y >= 0 && target.Y < _mapData.Height &&
                _draggedEventPosition != target)
            {
                _draggedEventPosition = target;
                _selectedTile = target;
                _eventDragMoved = true;
                RedrawEvents();
                RedrawSelection();
            }

            return;
        }

        var mapPos = GetMapCoordinates(pos);
        if (mapPos.HasValue && _mapData != null)
        {
            var tx = (int)mapPos.Value.X;
            var ty = (int)mapPos.Value.Y;

            if (_hoveredTile != new Point(tx, ty))
            {
                _hoveredTile = new Point(tx, ty);

                if (tx >= 0 && tx < _mapData.Width && ty >= 0 && ty < _mapData.Height)
                {
                    var l1 = _mapData.TileData[tx, ty, 0];
                    var l2 = _mapData.TileData[tx, ty, 1];
                    var l3 = _mapData.TileData[tx, ty, 2];
                    QueueHoverRefresh(true, (tx, ty, l1, l2, l3), true);
                }
                else
                    QueueHoverRefresh(true, null, true);
            }
        }
        else
        {
            if (_hoveredTile != null)
            {
                _hoveredTile = null;
                QueueHoverRefresh(true, null, true);
            }
        }
    }

    private void QueueHoverRefresh(
        bool redrawSelection,
        (int X, int Y, short L1, short L2, short L3)? hoverInfo,
        bool updateHoverInfo)
    {
        _selectionRedrawPending |= redrawSelection;
        if (updateHoverInfo)
        {
            _pendingHoverInfo = hoverInfo;
            _hoverInfoUpdatePending = true;
        }

        if (_hoverUpdateOperation is { Status: DispatcherOperationStatus.Pending }) return;
        _hoverUpdateOperation = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(FlushHoverRefresh));
    }

    private void FlushHoverRefresh()
    {
        _hoverUpdateOperation = null;
        if (_selectionRedrawPending)
        {
            _selectionRedrawPending = false;
            RedrawSelection();
        }

        if (!_hoverInfoUpdatePending) return;
        _hoverInfoUpdatePending = false;
        if (_pendingHoverInfo is { } hoverInfo)
            TileHovered?.Invoke(hoverInfo.X, hoverInfo.Y, hoverInfo.L1, hoverInfo.L2, hoverInfo.L3);
        _pendingHoverInfo = null;
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && _draggedEvent != null)
        {
            var draggedEvent = _draggedEvent;
            var destination = _draggedEventPosition;
            var shouldMove = _eventDragMoved && destination.HasValue &&
                             destination != _draggedEventStartPosition;
            _draggedEvent = null;
            _draggedEventPosition = null;
            _draggedEventStartPosition = null;
            _eventDragMoved = false;
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();
            RedrawEvents();

            if (shouldMove)
                EventPositionChanged?.Invoke(draggedEvent, (int)destination!.Value.X, (int)destination.Value.Y);

            e.Handled = true;
            return;
        }

        if (_isPanning)
        {
            FlushPendingPan();
            _isPanning = false;
            _gridVisual.Opacity = 1;
            RedrawGrid();
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void QueuePan(Vector delta)
    {
        _pendingPanOffset += delta;
        if (_panUpdateQueued) return;

        _panUpdateQueued = true;
        _panOperation = Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(FlushPendingPan));
    }

    private void FlushPendingPan()
    {
        _panUpdateQueued = false;
        _panOperation = null;
        if (_pendingPanOffset.X == 0 && _pendingPanOffset.Y == 0) return;

        var m = _matrixTransform.Matrix;
        m.Translate(_pendingPanOffset.X, _pendingPanOffset.Y);
        _matrixTransform.Matrix = m;
        _pendingPanOffset = default;
        RefreshVisibleChunks();
        if (!_isPanning) RedrawGrid();
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        QueueZoom(e.Delta > 0 ? 1.2 : 1.0 / 1.2, e.GetPosition(this));
        e.Handled = true;
    }

    private void QueueZoom(double factor, Point center)
    {
        _pendingZoomFactor *= factor;
        _pendingZoomCenter = center;
        if (_zoomUpdateQueued) return;

        _zoomUpdateQueued = true;
        _zoomOperation = Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(FlushPendingZoom));
    }

    private void FlushPendingZoom()
    {
        _zoomUpdateQueued = false;
        _zoomOperation = null;
        if (Math.Abs(_pendingZoomFactor - 1.0) < double.Epsilon) return;

        var factor = _pendingZoomFactor;
        _pendingZoomFactor = 1.0;
        ZoomAt(factor, _pendingZoomCenter, refreshContent: false);
    }

    private Point? GetMapCoordinates(Point screenPos)
    {
        var m = _matrixTransform.Matrix;
        if (!m.HasInverse) return null;

        m.Invert();
        var mapWorldPos = m.Transform(screenPos);
        var tileX = (int)Math.Floor(mapWorldPos.X / TileSize);
        var tileY = (int)Math.Floor(mapWorldPos.Y / TileSize);
        return new Point(tileX, tileY);
    }
}
