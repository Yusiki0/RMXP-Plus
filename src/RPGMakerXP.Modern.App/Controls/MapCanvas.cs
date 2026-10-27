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
    private const double SimplifiedEventsZoomThreshold = 0.15;
    private const double ChunkBuildBudgetMilliseconds = 4;

    private readonly VisualCollection _visuals;
    private readonly ContainerVisual _mapContainer;

    // Couche unique unifiée pour le rendu des tuiles (les 3 couches RPG Maker XP regroupées)
    private readonly ContainerVisual _tilesVisual = new();
    private readonly Dictionary<(int X, int Y), DrawingVisual?> _tileChunks = new();
    private readonly HashSet<(int X, int Y)> _attachedChunkKeys = [];
    private (int StartX, int EndX, int StartY, int EndY)? _lastVisibleChunkRange;
    private bool _lastVisibleTileState;
    private readonly Queue<ChunkBuildRequest> _pendingChunkBuilds = new();
    private readonly HashSet<(int Version, int X, int Y)> _queuedChunkBuilds = [];
    private readonly DrawingVisual _eventsVisual = new();
    private readonly DrawingVisual _gridVisual = new();
    private StreamGeometry? _cachedGridGeometry;
    private StreamGeometry? _cachedMapBorderGeometry;
    private int _cachedGridWidth = -1;
    private int _cachedGridHeight = -1;
    private bool _gridVisualHasContent;
    private readonly DrawingVisual _selectionVisual = new();
    private readonly DrawingVisual _hoverVisual = new();
    private readonly TranslateTransform _hoverTransform = new();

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
    private bool _initialRenderPending;
    private MapEvent? _draggedEvent;
    private Point? _draggedEventPosition;
    private Point? _draggedEventStartPosition;
    private bool _eventDragMoved;

    // Tuile survolée / sélectionnée
    private Point? _hoveredTile;
    private Point? _selectedTile;
    private DispatcherOperation? _hoverUpdateOperation;
    private (int X, int Y, short L1, short L2, short L3)? _pendingHoverInfo;

    // Visibilité
    private bool _showTiles = true;
    private bool _showEvents = true;
    private bool _showGrid = true;

    private static readonly Pen HoverPen = CreateFrozenPen(Color.FromArgb(180, 250, 204, 21), 1.5);
    private static readonly Pen SelectionPen = CreateFrozenPen(Color.FromArgb(240, 239, 68, 68), 2);
    // Keep the grid neutral so it stays consistent across light and dark themes.
    private static readonly Pen GridPen = CreateFrozenPen(Color.FromArgb(72, 128, 128, 128), 0.6);
    private static readonly Pen MapBorderPen = CreateFrozenPen(Color.FromRgb(59, 130, 246), 2);
    private static readonly Brush SelectionBrush = CreateFrozenBrush(Color.FromArgb(40, 239, 68, 68));
    private static readonly Brush EventBrush = CreateFrozenBrush(Color.FromArgb(70, 0, 0, 0));
    private static readonly Pen EventBorderPen = CreateFrozenPen(Color.FromRgb(255, 255, 255), 1.5);
    private static readonly Brush EventLabelBrush = CreateFrozenBrush(Color.FromArgb(220, 12, 19, 30));
    private static readonly FontFamily OutfitFontFamily = new("pack://application:,,,/Assets/Fonts/#Outfit");
    private static readonly Typeface EventLabelTypeface = new(OutfitFontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    // Événements pour notifier le ViewModel / MainWindow
    public event Action<double>? ZoomChanged;
    public event Action? InitialRenderCompleted;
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

    public bool ShowTiles
    {
        get => _showTiles;
        set { if (_showTiles == value) return; _showTiles = value; RefreshVisibleChunks(); }
    }

    // Propriétés de rétro-compatibilité
    public bool ShowLayer1
    {
        get => _showTiles;
        set => ShowTiles = value;
    }

    public bool ShowLayer2
    {
        get => _showTiles;
        set => ShowTiles = value;
    }

    public bool ShowLayer3
    {
        get => _showTiles;
        set => ShowTiles = value;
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
        SnapsToDevicePixels = true;

        _hoverVisual.Transform = _hoverTransform;
        _mapContainer.Children.Add(_tilesVisual);
        _mapContainer.Children.Add(_eventsVisual);
        _mapContainer.Children.Add(_gridVisual);
        _mapContainer.Children.Add(_selectionVisual);
        _mapContainer.Children.Add(_hoverVisual);
        InitHoverVisual();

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
            CompleteInitialRenderIfReady();
        };
    }

    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];

    public void UnloadMap()
    {
        ++_mapVersion;
        _initialRenderPending = false;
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
        _tilesVisual.Children.Clear();
        _tileChunks.Clear();
        _attachedChunkKeys.Clear();
        _lastVisibleChunkRange = null;
        _lastVisibleTileState = false;

        using (_eventsVisual.RenderOpen()) { }
        using (_gridVisual.RenderOpen()) { }
        using (_selectionVisual.RenderOpen()) { }

        _matrixTransform.Matrix = Matrix.Identity;
        _currentZoom = 1.0;
        _hoveredTile = null;
        _selectedTile = null;
        UpdateHoverTilePosition(null, null);
        _draggedEvent = null;
        _draggedEventPosition = null;
        _draggedEventStartPosition = null;
        _eventDragMoved = false;
        _simplifiedEventsActive = false;
        _hoverUpdateOperation?.Abort();
        _hoverUpdateOperation = null;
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

    public void LoadMap(
        MapData map,
        TilesetData? tileset,
        AssetResolver resolver,
        IReadOnlyDictionary<int, EventEdit> eventEdits)
    {
        ++_mapVersion;
        _initialRenderPending = true;
        _chunkBuildTimer.Stop();
        _pendingChunkBuilds.Clear();
        _queuedChunkBuilds.Clear();
        _mapData = map;
        _mapHasTiles = HasTiles(map);
        _tilesetData = tileset;
        _assetResolver = resolver;
        _eventEdits = eventEdits;
        _missingAssets.Clear();

        LoadGraphics();

        RedrawTiles();
        RedrawEvents();
        RedrawGrid();
        RedrawSelection();

        MissingAssetsChanged?.Invoke(_missingAssets);
        FitToWindow();
        CompleteInitialRenderIfReady();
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

    public void RedrawTiles()
    {
        _tilesVisual.Children.Clear();
        _tileChunks.Clear();
        _attachedChunkKeys.Clear();
        _lastVisibleChunkRange = null;

        if (!_showTiles || _mapData == null) return;

        RefreshVisibleChunks();
    }

    private void RefreshVisibleChunks()
    {
        if (_mapData == null) return;

        var isVisible = _showTiles;
        if (!_mapHasTiles)
        {
            _tilesVisual.Children.Clear();
            _attachedChunkKeys.Clear();
            _lastVisibleTileState = isVisible;
            _lastVisibleChunkRange = null;
            return;
        }

        var visibleRange = isVisible ? GetVisibleChunkRange() : null;
        if (_lastVisibleTileState == isVisible &&
            _lastVisibleChunkRange == visibleRange)
        {
            return;
        }

        _lastVisibleTileState = isVisible;
        _lastVisibleChunkRange = visibleRange;

        if (!isVisible)
        {
            _tilesVisual.Children.Clear();
            _attachedChunkKeys.Clear();
            return;
        }

        if (visibleRange is not { } range)
        {
            _tilesVisual.Children.Clear();
            _attachedChunkKeys.Clear();
            return;
        }

        bool IsInRange((int X, int Y) key) =>
            key.X >= range.StartX && key.X <= range.EndX &&
            key.Y >= range.StartY && key.Y <= range.EndY;

        // Détacher les visuels hors écran, tout en conservant le cache mémoire
        foreach (var key in _attachedChunkKeys.ToArray())
        {
            if (IsInRange(key)) continue;
            if (_tileChunks.TryGetValue(key, out var oldVisual) && oldVisual != null)
                _tilesVisual.Children.Remove(oldVisual);
            _attachedChunkKeys.Remove(key);
        }

        // Construire uniquement les chunks manquants
        for (var chunkY = range.StartY; chunkY <= range.EndY; chunkY++)
        {
            for (var chunkX = range.StartX; chunkX <= range.EndX; chunkX++)
            {
                var key = (chunkX, chunkY);
                if (!_tileChunks.TryGetValue(key, out var visual))
                {
                    QueueChunkBuild(key);
                    continue;
                }

                if (visual != null && _attachedChunkKeys.Add(key))
                    _tilesVisual.Children.Add(visual);
            }
        }

        if (_pendingChunkBuilds.Count > 0)
            _chunkBuildTimer.Start();

        // Limiter la taille du cache mémoire
        if (_tileChunks.Count > MaxCachedChunksPerLayer)
        {
            foreach (var key in _tileChunks.Keys.Where(key => !IsInRange(key)).ToArray())
            {
                if (_tileChunks.Count <= MaxCachedChunksPerLayer) break;
                if (_attachedChunkKeys.Remove(key) && _tileChunks.TryGetValue(key, out var visual) && visual != null)
                    _tilesVisual.Children.Remove(visual);
                _tileChunks.Remove(key);
            }
        }
    }

    private void QueueChunkBuild((int X, int Y) key)
    {
        var requestKey = (_mapVersion, key.X, key.Y);
        if (!_queuedChunkBuilds.Add(requestKey)) return;

        _pendingChunkBuilds.Enqueue(new ChunkBuildRequest(_mapVersion, key.X, key.Y));
    }

    private void BuildPendingChunks()
    {
        var stopwatch = Stopwatch.StartNew();
        while (_pendingChunkBuilds.TryDequeue(out var request))
        {
            _queuedChunkBuilds.Remove((request.Version, request.X, request.Y));
            if (request.Version != _mapVersion || _mapData == null) continue;
            if (!_showTiles) continue;

            var range = GetVisibleChunkRange();
            if (range is not { } visibleRange ||
                request.X < visibleRange.StartX || request.X > visibleRange.EndX ||
                request.Y < visibleRange.StartY || request.Y > visibleRange.EndY)
            {
                continue;
            }

            var key = (request.X, request.Y);
            if (!_tileChunks.ContainsKey(key))
            {
                var visual = CreateChunkVisual(request.X, request.Y);
                _tileChunks.Add(key, visual);
                if (visual != null && _attachedChunkKeys.Add(key))
                    _tilesVisual.Children.Add(visual);
            }

            if (stopwatch.Elapsed.TotalMilliseconds >= ChunkBuildBudgetMilliseconds)
                break;
        }

        if (_pendingChunkBuilds.Count == 0)
        {
            _chunkBuildTimer.Stop();
            CompleteInitialRenderIfReady();
        }
    }

    private void CompleteInitialRenderIfReady()
    {
        if (!_initialRenderPending || _mapData == null || _pendingChunkBuilds.Count > 0)
            return;
        if (_mapHasTiles && GetVisibleChunkRange() == null)
            return;

        _initialRenderPending = false;
        InitialRenderCompleted?.Invoke();
    }

    private readonly record struct ChunkBuildRequest(int Version, int X, int Y);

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

    private DrawingVisual? CreateChunkVisual(int chunkX, int chunkY)
    {
        if (_mapData == null) return null;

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
                    var destRect = new Rect(x * TileSize, y * TileSize, TileSize, TileSize);

                    // Rendu unifié des 3 couches de fond en un seul passage optimisé
                    for (var z = 0; z < 3; z++)
                    {
                        var tileId = table[x, y, z];
                        if (tileId <= 0) continue;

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
        UpdateGridOpacity();
        if (!_showGrid || _mapData == null || _mapData.Width <= 0 || _mapData.Height <= 0 ||
            _currentZoom < 0.1)
        {
            if (_gridVisualHasContent)
            {
                using (_gridVisual.RenderOpen()) { }
                _gridVisualHasContent = false;
            }
            return;
        }

        var mapWidth = _mapData.Width * TileSize;
        var mapHeight = _mapData.Height * TileSize;
        if (_cachedGridGeometry == null || _cachedGridWidth != mapWidth || _cachedGridHeight != mapHeight)
        {
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                for (var x = 0; x <= mapWidth; x += TileSize)
                {
                    context.BeginFigure(new Point(x, 0), false, false);
                    context.LineTo(new Point(x, mapHeight), true, false);
                }

                for (var y = 0; y <= mapHeight; y += TileSize)
                {
                    context.BeginFigure(new Point(0, y), false, false);
                    context.LineTo(new Point(mapWidth, y), true, false);
                }
            }
            geometry.Freeze();
            _cachedGridGeometry = geometry;

            var border = new StreamGeometry();
            using (var context = border.Open())
            {
                context.BeginFigure(new Point(0, 0), false, false);
                context.LineTo(new Point(mapWidth, 0), true, false);
                context.LineTo(new Point(mapWidth, mapHeight), true, false);
                context.LineTo(new Point(0, mapHeight), true, false);
                context.LineTo(new Point(0, 0), true, false);
            }
            border.Freeze();
            _cachedMapBorderGeometry = border;
            _cachedGridWidth = mapWidth;
            _cachedGridHeight = mapHeight;
            _gridVisualHasContent = false;
        }

        if (_gridVisualHasContent) return;

        using (var dc = _gridVisual.RenderOpen())
        {
            dc.DrawGeometry(null, GridPen, _cachedGridGeometry);
            if (_cachedMapBorderGeometry != null)
                dc.DrawGeometry(null, MapBorderPen, _cachedMapBorderGeometry);
        }
        _gridVisualHasContent = true;
    }

    private void InitHoverVisual()
    {
        using var dc = _hoverVisual.RenderOpen();
        dc.DrawRectangle(null, HoverPen, new Rect(0, 0, TileSize, TileSize));
        _hoverVisual.Opacity = 0;
    }

    private void UpdateHoverTilePosition(int? x, int? y)
    {
        if (x.HasValue && y.HasValue)
        {
            _hoverTransform.X = x.Value * TileSize;
            _hoverTransform.Y = y.Value * TileSize;
            _hoverVisual.Opacity = 1;
        }
        else
        {
            _hoverVisual.Opacity = 0;
        }
    }

    private void RedrawSelection()
    {
        using var dc = _selectionVisual.RenderOpen();

        // Tuile sélectionnée uniquement (invalidation rare, lors d'un clic)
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
        UpdateGridOpacity();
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

    private void UpdateGridOpacity() =>
        _gridVisual.Opacity = Math.Clamp((_currentZoom - 0.1) / 0.5, 0, 1);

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
                    UpdateHoverTilePosition(tx, ty);
                    var l1 = _mapData.TileData[tx, ty, 0];
                    var l2 = _mapData.TileData[tx, ty, 1];
                    var l3 = _mapData.TileData[tx, ty, 2];
                    QueueHoverInfoUpdate((tx, ty, l1, l2, l3));
                }
                else
                {
                    UpdateHoverTilePosition(null, null);
                    QueueHoverInfoUpdate(null);
                }
            }
        }
        else
        {
            if (_hoveredTile != null)
            {
                _hoveredTile = null;
                UpdateHoverTilePosition(null, null);
                QueueHoverInfoUpdate(null);
            }
        }
    }

    private void QueueHoverInfoUpdate((int X, int Y, short L1, short L2, short L3)? hoverInfo)
    {
        _pendingHoverInfo = hoverInfo;
        if (_hoverUpdateOperation is { Status: DispatcherOperationStatus.Pending }) return;
        _hoverUpdateOperation = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(FlushHoverInfo));
    }

    private void FlushHoverInfo()
    {
        _hoverUpdateOperation = null;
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
