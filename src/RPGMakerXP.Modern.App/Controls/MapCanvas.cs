using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Rendering;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Controls;

public enum MapTool { Pencil, Rectangle, Ellipse, Fill, Select }

/// <summary>
/// Vue de carte. Le défilement et le zoom sont animés image par image (CompositionTarget.Rendering, actif seulement
/// pendant un mouvement) ; les tuiles proviennent de <see cref="ChunkRenderer"/>, ce qui borne le travail par image à
/// quelques dizaines de bitmaps, indépendamment de la taille de la carte.
/// </summary>
public sealed class MapCanvas : FrameworkElement
{
    public const int EventsLayer = 3;
    private const int TileSize = 32;

    /// <summary>
    /// Échelles proposées, en pixels d'écran par pixel de carte. Elles sont toutes exactes : un pixel d'origine devient un
    /// carré de côté entier, ou une réduction par deux déjà calculée par <see cref="TileAtlas"/>. Aucune n'est rééchantillonnée.
    /// </summary>
    private static readonly double[] Scales = [0.0625, 0.125, 0.25, 0.5, 1, 2, 3, 4, 5, 6, 8];

    /// <summary>
    /// Calque dont on peut choisir le filtrage. RenderOptions.SetBitmapScalingMode n'agit que sur les UIElement : appliqué
    /// à un DrawingVisual il est ignoré sans erreur, et les images restent lissées.
    /// </summary>
    private sealed class PixelVisual : DrawingVisual
    {
        public PixelVisual() => VisualEdgeMode = EdgeMode.Unspecified;
        public bool Smooth { set => VisualBitmapScalingMode = value ? BitmapScalingMode.Linear : BitmapScalingMode.NearestNeighbor; }
        public bool Aliased { set => VisualEdgeMode = value ? EdgeMode.Aliased : EdgeMode.Unspecified; }
    }

    private readonly VisualCollection _visuals;
    private readonly PixelVisual _tilesVisual = new();
    private readonly PixelVisual _gridVisual = new();
    private readonly PixelVisual _eventsVisual = new();
    private readonly DrawingVisual _overlayVisual = new();
    private readonly MatrixTransform _eventsTransform = new();
    private readonly ChunkRenderer _chunks;

    // Vue : coordonnées carte (pixels) du coin haut-gauche + zoom, et leurs cibles d'animation.
    private double _x, _y, _zoom = 1, _targetX, _targetY, _targetZoom = 1;
    private Point _zoomAnchor;
    private Vector _velocity;
    private bool _hooked, _viewDirty, _overlayDirty, _eventsDirty = true, _chunksReady;
    private long _lastFrame;
    private Rect _eventsRegion = Rect.Empty;
    private double _dpi = 1;

    private MapData? _map;
    private TilesetData? _tileset;
    private AssetResolver? _resolver;
    private BitmapSource? _tilesetImage;
    private int _loadVersion;
    private bool _initialRenderPending;
    private readonly List<string> _missingAssets = [];
    private Point? _startPosition;

    private bool _showTiles = true, _showEvents = true, _showGrid = true, _currentAndBelow, _dimOthers;
    private int _activeLayer = EventsLayer;

    // Interaction
    private bool _panning, _painting, _picking, _spaceDown;
    private Point _lastMouse;
    private readonly Queue<(long Time, Point Position)> _panSamples = new();
    private (int X, int Y)? _hover, _selected, _dragStart, _lastPainted;
    private Int32Rect? _region;
    private HashSet<(int X, int Y)>? _strokeChanges;
    private MapEvent? _draggedEvent;
    private (int X, int Y)? _draggedTo;
    private readonly Dictionary<(string, int, int, int), BitmapSource?> _sprites = [];

    private static readonly Pen HoverPen = FrozenPen(Color.FromArgb(230, 250, 204, 21), 2);
    private static readonly Pen HoverShadow = FrozenPen(Color.FromArgb(150, 0, 0, 0), 4);
    private static readonly Pen SelectionPen = FrozenPen(Color.FromArgb(240, 239, 68, 68), 2);
    private static readonly Brush SelectionFill = FrozenBrush(Color.FromArgb(40, 239, 68, 68));
    private static readonly Brush ShapeFill = FrozenBrush(Color.FromArgb(70, 78, 161, 255));
    private static readonly Pen ShapePen = FrozenPen(Color.FromRgb(78, 161, 255), 2);
    private static readonly Pen BorderPen = FrozenPen(Color.FromRgb(59, 130, 246), 2);
    private static readonly Brush EventFill = FrozenBrush(Color.FromArgb(70, 0, 0, 0));
    private static readonly Pen EventPen = FrozenPen(Colors.White, 1.5);
    private static readonly Brush LabelFill = FrozenBrush(Color.FromArgb(220, 12, 19, 30));
    private static readonly Brush StartFill = FrozenBrush(Color.FromArgb(200, 22, 131, 75));
    private static readonly Typeface LabelTypeface = new(new FontFamily("pack://application:,,,/Assets/Fonts/#Outfit"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    public event Action<double>? ZoomChanged;
    public event Action? ViewChanged;
    public event Action? InitialRenderCompleted;
    public event Action<int, int, short, short, short>? TileHovered;
    public event Action<int, int, short, short, short>? TileClicked;
    public event Action<MapEvent>? EventSelected;
    public event Action<int, int>? NewEventRequested;
    public event Action<MapEvent, int, int>? EventPositionChanged;
    public event Action<IReadOnlyList<string>>? MissingAssetsChanged;
    /// <summary>Menu contextuel du mode Événements : (x, y, événement éventuel).</summary>
    public event Action<int, int, MapEvent?>? EventMenuRequested;
    /// <summary>Un trait de dessin est terminé ; la table de la carte contient déjà le résultat.</summary>
    public event Action? TilesEdited;
    public event Action<TilePattern>? BrushPicked;
    /// <summary>Double-clic sur une case en simple consultation.</summary>
    public event Action? MouseDoubleClickOnTile;

    public MapCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        FocusVisualStyle = null;
        UseLayoutRounding = true;
        _eventsVisual.Transform = _eventsTransform;
        _gridVisual.Aliased = _tilesVisual.Aliased = true;
        _visuals = new VisualCollection(this) { _tilesVisual, _gridVisual, _eventsVisual, _overlayVisual };
        _chunks = new ChunkRenderer(() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () => { _chunksReady = true; Wake(); }));
        SizeChanged += (_, _) =>
        {
            if (_map == null) return;
            if (_initialRenderPending && _fitPending) FitToWindow();
            _targetX = ClampX(_targetX, _targetZoom); _targetY = ClampY(_targetY, _targetZoom);
            _viewDirty = true;
            Wake();
        };
        Loaded += (_, _) => AdoptDpi(VisualTreeHelper.GetDpi(this).DpiScaleX);
        IsVisibleChanged += (_, _) => { _viewDirty = true; Wake(); };
        Unloaded += (_, _) => Unhook();
    }

    private bool _fitPending;

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        AdoptDpi(newDpi.DpiScaleX);
    }

    /// <summary>Conserve l'échelle en pixels d'écran quand la fenêtre change de moniteur.</summary>
    private void AdoptDpi(double dpi)
    {
        if (dpi == _dpi) return;
        var scale = CurrentZoom;
        _dpi = dpi;
        _zoom = _targetZoom = scale / dpi;
        if (_map == null) return;
        if (_fitPending) FitToWindow();
        _x = _targetX = ClampX(_x, _zoom);
        _y = _targetY = ClampY(_y, _zoom);
        _viewDirty = _eventsDirty = true;
        Wake();
    }

    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    // ---- État public ----
    public MapData? CurrentMap => _map;
    public IReadOnlyList<string> MissingAssets => _missingAssets;
    /// <summary>Échelle visée, en pixels d'écran par pixel de carte (1 = 100 %).</summary>
    public double CurrentZoom => _targetZoom * _dpi;
    private double Scale => _zoom * _dpi;
    private bool IsExactScale(double scale) => Scales.Any(s => Math.Abs(s - scale) < 1e-6);
    public double ViewX => _x;
    public double ViewY => _y;
    public double ViewportMapWidth => ActualWidth / _zoom;
    public double ViewportMapHeight => ActualHeight / _zoom;
    public int MapPixelWidth => (_map?.Width ?? 0) * TileSize;
    public int MapPixelHeight => (_map?.Height ?? 0) * TileSize;
    public (int X, int Y)? SelectedTile => _selected;
    public bool WheelZooms { get; set; }
    /// <summary>Simple consultation : ni déplacement d'événement ni dessin.</summary>
    public bool IsReadOnly { get; set; }
    public MapTool Tool { get; set; } = MapTool.Pencil;
    public TilePattern Brush { get; set; } = TilePattern.Empty;
    public bool HasRegion => _region != null;

    public int ActiveLayer
    {
        get => _activeLayer;
        set
        {
            if (_activeLayer == value) return;
            _activeLayer = value;
            _region = null;
            _hover = null;
            Cursor = value == EventsLayer ? Cursors.Arrow : Cursors.Pen;
            RefreshLayerView();
            _overlayDirty = _eventsDirty = true;
            Wake();
        }
    }
    public bool ShowCurrentAndBelow { get => _currentAndBelow; set { if (_currentAndBelow != value) { _currentAndBelow = value; RefreshLayerView(); } } }
    public bool DimOtherLayers { get => _dimOthers; set { if (_dimOthers != value) { _dimOthers = value; RefreshLayerView(); } } }
    public bool ShowTiles { get => _showTiles; set { _showTiles = value; _viewDirty = true; Wake(); } }
    public bool ShowEvents { get => _showEvents; set { _showEvents = value; _eventsDirty = true; Wake(); } }
    public bool ShowGrid { get => _showGrid; set { _showGrid = value; _viewDirty = true; Wake(); } }
    /// <summary>Position de départ du héros sur cette carte, si elle s'y trouve.</summary>
    public Point? StartPosition { get => _startPosition; set { _startPosition = value; _eventsDirty = true; Wake(); } }

    private LayerView CurrentView => new(_activeLayer, _currentAndBelow, _dimOthers);
    private TileAtlas? _atlas;
    private void RefreshLayerView()
    {
        if (_map == null || _atlas == null) return;
        _chunks.SetScene(_map.TileData, _atlas, CurrentView, keepImages: true);
        _viewDirty = true;
        Wake();
    }

    // ---- Chargement ----
    public async void LoadMap(MapData map, TilesetData? tileset, AssetResolver resolver, bool keepView = false)
    {
        var version = ++_loadVersion;
        CancelInteraction();
        _map = map;
        _tileset = tileset;
        _resolver = resolver;
        _atlas = null;
        _chunks.SetScene(null, null, default);
        _sprites.Clear();
        _tilesetImage = null;
        _region = null;
        if (!keepView) { _selected = null; _fitPending = true; FitToWindow(); }
        _initialRenderPending = true;
        _viewDirty = _overlayDirty = _eventsDirty = true;
        Wake();

        var (atlas, image) = await Task.Run(() => (TileAtlas.For(tileset, resolver),
            ImageStore.TryLoad(tileset == null ? null : resolver.ResolveTilesetImage(tileset.TilesetName))));
        if (version != _loadVersion) return;
        _atlas = atlas;
        _tilesetImage = image;
        _missingAssets.Clear();
        _missingAssets.AddRange(atlas.Problems);
        _chunks.SetScene(map.TileData, atlas, CurrentView);
        _viewDirty = _eventsDirty = true;
        MissingAssetsChanged?.Invoke(_missingAssets);
        Wake();
    }

    /// <summary>Remplace les données de la carte affichée (événement modifié, annulation…) sans toucher à la vue.</summary>
    public void UpdateMapData(MapData map)
    {
        var tilesChanged = _map == null || _map.Width != map.Width || _map.Height != map.Height || !_map.TileData.RawData.AsSpan().SequenceEqual(map.TileData.RawData);
        _map = map;
        if (_atlas != null) _chunks.SetScene(map.TileData, _atlas, CurrentView, keepImages: true, sameTiles: !tilesChanged);
        _targetX = ClampX(_targetX, _targetZoom); _targetY = ClampY(_targetY, _targetZoom);
        _viewDirty = _overlayDirty = _eventsDirty = true;
        Wake();
    }

    public void UnloadMap()
    {
        ++_loadVersion;
        CancelInteraction();
        _map = null; _atlas = null; _tileset = null; _resolver = null; _tilesetImage = null;
        _chunks.SetScene(null, null, default);
        _missingAssets.Clear();
        _sprites.Clear();
        _selected = null; _hover = null; _region = null; _startPosition = null;
        _initialRenderPending = false;
        foreach (var visual in new[] { _tilesVisual, _gridVisual, _eventsVisual, _overlayVisual }) using (visual.RenderOpen()) { }
        MissingAssetsChanged?.Invoke(_missingAssets);
    }

    // ---- Boucle d'animation ----
    private void Wake()
    {
        if (_hooked || !IsVisible) return;
        _hooked = true;
        _lastFrame = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnFrame;
    }
    private void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var dt = Math.Min(0.05, (now - _lastFrame) / (double)Stopwatch.Frequency);
        _lastFrame = now;
        if (_map == null || ActualWidth <= 0) { Unhook(); return; }

        var moving = Animate(dt);
        if (_chunksReady || _chunks.HasPendingWork)
        {
            _chunksReady = false;
            if (_chunks.Collect()) _viewDirty = true;
        }
        if (_viewDirty) { DrawView(); _viewDirty = false; _overlayDirty = true; }
        // Le dessin des événements dépend aussi du niveau de détail : il est refait dès que le zoom en change.
        if (_eventsDirty || _eventsDetail != EventsDetail || !_eventsRegion.Contains(VisibleMapRect())) DrawEvents();
        if (_overlayDirty) { DrawOverlay(); _overlayDirty = false; }
        if (!moving && !_panning && !_chunks.HasPendingWork && !_chunksReady) Unhook();
    }

    private bool Animate(double dt)
    {
        var moved = false;
        if (!_panning && _velocity.LengthSquared > 4)
        {
            // Inertie après un panoramique : décélération exponentielle.
            _targetX = ClampX(_x + _velocity.X * dt, _zoom); _targetY = ClampY(_y + _velocity.Y * dt, _zoom);
            if (_targetX == _x) _velocity.X = 0;
            if (_targetY == _y) _velocity.Y = 0;
            _x = _targetX; _y = _targetY;
            _velocity *= Math.Exp(-5.5 * dt);
            moved = true;
        }
        else
        {
            _velocity = default;
            var ease = 1 - Math.Exp(-20 * dt);
            if (_zoom != _targetZoom)
            {
                var anchorX = _x + _zoomAnchor.X / _zoom;
                var anchorY = _y + _zoomAnchor.Y / _zoom;
                _zoom = Math.Abs(Math.Log(_targetZoom / _zoom)) < 0.002 ? _targetZoom : _zoom * Math.Pow(_targetZoom / _zoom, ease);
                _x = _targetX = ClampX(anchorX - _zoomAnchor.X / _zoom, _zoom);
                _y = _targetY = ClampY(anchorY - _zoomAnchor.Y / _zoom, _zoom);
                moved = true;
            }
            else if (_x != _targetX || _y != _targetY)
            {
                _x += (_targetX - _x) * ease;
                _y += (_targetY - _y) * ease;
                if (Math.Abs(_targetX - _x) * _zoom < 0.3) _x = _targetX;
                if (Math.Abs(_targetY - _y) * _zoom < 0.3) _y = _targetY;
                moved = true;
            }
        }
        if (moved)
        {
            _viewDirty = true;
            ViewChanged?.Invoke();
        }
        return moved;
    }

    // Une carte plus petite que la vue est centrée ; sinon on tolère une marge autour des bords.
    private double ClampX(double x, double zoom) => Clamp(x, MapPixelWidth, ActualWidth / zoom, zoom);
    private double ClampY(double y, double zoom) => Clamp(y, MapPixelHeight, ActualHeight / zoom, zoom);
    private static double Clamp(double value, double map, double view, double zoom)
    {
        if (map <= view) return (map - view) / 2;
        var margin = Math.Min(48 / zoom, view / 4);
        return Math.Clamp(value, -margin, map - view + margin);
    }

    private Rect VisibleMapRect() => new(_x, _y, Math.Max(1, ActualWidth / _zoom), Math.Max(1, ActualHeight / _zoom));
    // Une seule origine arrondie pour toute la vue : arrondir chaque bord séparément décalerait parfois une image d'un pixel.
    private double SnapX(double mapX) => (Math.Round(-_x * Scale) + Math.Round(mapX * Scale)) / _dpi;
    private double SnapY(double mapY) => (Math.Round(-_y * Scale) + Math.Round(mapY * Scale)) / _dpi;

    // ---- Dessin ----
    private int CurrentLevel => Math.Clamp((int)Math.Floor(Math.Log2(1 / Scale) + 0.05), 0, ChunkRenderer.CoarseLevel);

    private void DrawView()
    {
        var level = CurrentLevel;
        // Le lissage ne sert qu'aux réductions intermédiaires : animation du zoom, « Ajuster » et vue d'ensemble à 1/16.
        _exact = IsExactScale(Scale) && Scale >= 0.125;
        _tilesVisual.Smooth = !_exact && Scale < 1;
        _eventsVisual.Smooth = Scale < 1;
        using (var dc = _tilesVisual.RenderOpen())
        {
            if (_showTiles && _chunks.HasScene)
            {
                var visible = VisibleChunks(level, 0).ToArray();
                if (level != ChunkRenderer.CoarseLevel && visible.Any(k => _chunks.Get(k) == null))
                    foreach (var key in VisibleChunks(ChunkRenderer.CoarseLevel, 0)) DrawChunk(dc, key);
                foreach (var key in visible) DrawChunk(dc, key);
            }
        }
        RequestChunks(level);
        DrawGrid();
        _eventsTransform.Matrix = new Matrix(_zoom, 0, 0, _zoom, SnapX(0), SnapY(0));
        CompleteInitialRender(level);
    }

    private bool _exact;

    private void DrawChunk(DrawingContext dc, ChunkKey key)
    {
        if (_chunks.Get(key) is not { } image) return;
        var span = (double)(ChunkRenderer.TilesPerChunk(key.Level) * TileSize);
        // Les bords sont alignés sur les pixels de l'écran : aucune couture entre deux images voisines.
        double left = SnapX(key.X * span), top = SnapY(key.Y * span), right = SnapX((key.X + 1) * span), bottom = SnapY((key.Y + 1) * span);
        // À une échelle exacte les images se touchent au pixel près. Sinon, un pixel de recouvrement évite que le filtrage
        // des bords laisse transparaître le fond entre deux images.
        var overlap = _exact ? 0 : 1 / _dpi;
        dc.DrawImage(image, new Rect(left, top, right - left + overlap, bottom - top + overlap));
    }

    private IEnumerable<ChunkKey> VisibleChunks(int level, int overscan)
    {
        var span = (double)(ChunkRenderer.TilesPerChunk(level) * TileSize);
        var view = VisibleMapRect();
        int startX = Math.Max(0, (int)Math.Floor(view.Left / span) - overscan), endX = Math.Min(_chunks.Columns(level) - 1, (int)Math.Floor(view.Right / span) + overscan);
        int startY = Math.Max(0, (int)Math.Floor(view.Top / span) - overscan), endY = Math.Min(_chunks.Rows(level) - 1, (int)Math.Floor(view.Bottom / span) + overscan);
        for (var y = startY; y <= endY; y++)
            for (var x = startX; x <= endX; x++)
                yield return new ChunkKey(level, x, y);
    }

    private void RequestChunks(int level)
    {
        if (!_chunks.HasScene || !_showTiles) return;
        var span = (double)(ChunkRenderer.TilesPerChunk(level) * TileSize);
        // Anticipe dans le sens du mouvement.
        var ahead = new Vector(_targetX - _x, _targetY - _y) + _velocity * 0.25;
        double cx = (_x + ActualWidth / _zoom / 2 + ahead.X) / span - 0.5, cy = (_y + ActualHeight / _zoom / 2 + ahead.Y) / span - 0.5;
        var coarse = Enumerable.Range(0, _chunks.Rows(ChunkRenderer.CoarseLevel)).SelectMany(y =>
            Enumerable.Range(0, _chunks.Columns(ChunkRenderer.CoarseLevel)).Select(x => new ChunkKey(ChunkRenderer.CoarseLevel, x, y)));
        var visible = VisibleChunks(level, 0).ToHashSet();
        _chunks.Request(visible.OrderBy(Distance)
            .Concat(coarse.Where(k => !visible.Contains(k)))   // aperçu complet de la carte, disponible en permanence
            .Concat(VisibleChunks(level, 1).Where(k => !visible.Contains(k)).OrderBy(Distance)));
        double Distance(ChunkKey k) => (k.X - cx) * (k.X - cx) + (k.Y - cy) * (k.Y - cy);
    }

    private void CompleteInitialRender(int level)
    {
        if (!_initialRenderPending || _atlas == null || (_showTiles && VisibleChunks(level, 0).Any(k => _chunks.Get(k) == null))) return;
        _initialRenderPending = _fitPending = false;
        InitialRenderCompleted?.Invoke();
    }

    private void DrawGrid()
    {
        using var dc = _gridVisual.RenderOpen();
        if (_map == null) return;
        double left = SnapX(0), top = SnapY(0), right = SnapX(MapPixelWidth), bottom = SnapY(MapPixelHeight);
        var step = TileSize * _zoom;
        if (_showGrid && step >= 7)
        {
            // Seules les lignes visibles sont tracées, à un pixel d'écran.
            var brush = GridBrush((byte)(Math.Clamp((step - 7) / 14, 0, 1) * 70));
            var pixel = 1 / _dpi;
            double top0 = Math.Max(0, top), bottom0 = Math.Min(ActualHeight, bottom), left0 = Math.Max(0, left), right0 = Math.Min(ActualWidth, right);
            if (bottom0 > top0 && right0 > left0)
            {
                for (var x = Math.Max(1, (int)(_x / TileSize)); x < _map.Width && SnapX(x * TileSize) <= right0; x++)
                    dc.DrawRectangle(brush, null, new Rect(SnapX(x * TileSize), top0, pixel, bottom0 - top0));
                for (var y = Math.Max(1, (int)(_y / TileSize)); y < _map.Height && SnapY(y * TileSize) <= bottom0; y++)
                    dc.DrawRectangle(brush, null, new Rect(left0, SnapY(y * TileSize), right0 - left0, pixel));
            }
        }
        dc.DrawRectangle(null, BorderPen, new Rect(left - 1, top - 1, right - left + 2, bottom - top + 2));
    }
    private static readonly Brush?[] GridBrushes = new Brush?[256];
    private static Brush GridBrush(byte alpha) => GridBrushes[alpha] ??= FrozenBrush(Color.FromArgb(alpha, 128, 128, 128));

    private enum Detail { Marker, Sprite, Label }
    private Detail _eventsDetail;
    private Detail EventsDetail => Scale < 0.2 ? Detail.Marker : Scale < 0.45 ? Detail.Sprite : Detail.Label;

    private void DrawEvents()
    {
        _eventsDirty = false;
        _eventsDetail = EventsDetail;
        var view = VisibleMapRect();
        _eventsRegion = Rect.Inflate(view, view.Width / 2, view.Height / 2);
        using var dc = _eventsVisual.RenderOpen();
        if (_map == null) return;
        if (_startPosition is { } start)
        {
            var rect = new Rect(start.X * TileSize + 2, start.Y * TileSize + 2, 28, 28);
            dc.DrawRoundedRectangle(StartFill, EventPen, rect, 4, 4);
            var text = Label(L.T("D", "départ"), 18);
            dc.DrawText(text, new Point(rect.X + (28 - text.Width) / 2, rect.Y + (28 - text.Height) / 2));
        }
        if (!_showEvents) return;
        if (_activeLayer != EventsLayer) dc.PushOpacity(0.45);
        foreach (var ev in _map.Events.Values)
        {
            var (x, y) = ReferenceEquals(ev, _draggedEvent) && _draggedTo is { } to ? to : (ev.X, ev.Y);
            var tile = new Rect(x * TileSize, y * TileSize, TileSize, TileSize);
            if (!_eventsRegion.IntersectsWith(tile)) continue;
            if (_eventsDetail == Detail.Marker) { dc.DrawRectangle(Brushes.White, null, Rect.Inflate(tile, -6, -6)); continue; }
            var marker = Rect.Inflate(tile, -2, -2);
            dc.DrawRoundedRectangle(EventFill, null, marker, 4, 4);
            if (ev.Pages.Count > 0 && Sprite(ev.Pages[0]) is { } sprite)
            {
                // Comme dans RMXP : le graphisme n'est pas réduit, on en montre le centre (le haut pour un personnage).
                double left = marker.X + Math.Floor((marker.Width - sprite.PixelWidth) / 2);
                double top = marker.Y + (sprite.PixelHeight > TileSize ? -Math.Min(4, sprite.PixelHeight - marker.Height) : Math.Floor((marker.Height - sprite.PixelHeight) / 2));
                dc.PushClip(new RectangleGeometry(marker, 4, 4));
                if (ev.Pages[0].Opacity < 255) dc.PushOpacity(Math.Max(0.15, ev.Pages[0].Opacity / 255.0));
                dc.DrawImage(sprite, new Rect(left, top, sprite.PixelWidth, sprite.PixelHeight));
                if (ev.Pages[0].Opacity < 255) dc.Pop();
                dc.Pop();
            }
            dc.DrawRoundedRectangle(null, EventPen, marker, 4, 4);
            if (_eventsDetail != Detail.Label) continue;
            var label = Label(ev.Id.ToString(CultureInfo.InvariantCulture), 8);
            var box = new Rect(marker.Right - label.Width - 5, marker.Bottom - label.Height - 3, label.Width + 4, label.Height + 2);
            dc.DrawRoundedRectangle(LabelFill, null, box, 2, 2);
            dc.DrawText(label, new Point(box.X + 2, box.Y + 1));
        }
        if (_activeLayer != EventsLayer) dc.Pop();
    }

    private static readonly Dictionary<(string, double), FormattedText> Labels = [];
    private static FormattedText Label(string text, double size)
    {
        if (Labels.TryGetValue((text, size), out var label)) return label;
        return Labels[(text, size)] = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface, size, Brushes.White, 1.0);
    }

    private BitmapSource? Sprite(MapEventPage page)
    {
        if (page.TileId >= 384)
        {
            var key = ("", page.TileId, 0, 0);
            if (_sprites.TryGetValue(key, out var tile)) return tile;
            var index = page.TileId - 384;
            return _sprites[key] = ImageStore.Crop(_tilesetImage, index % 8 * TileSize, index / 8 * TileSize, TileSize, TileSize);
        }
        if (string.IsNullOrEmpty(page.CharacterName) || _resolver == null) return null;
        var spriteKey = (page.CharacterName, page.CharacterHue, page.Direction, page.Pattern);
        if (_sprites.TryGetValue(spriteKey, out var sprite)) return sprite;
        var charset = ImageStore.TryLoad(_resolver.ResolveAsset("Graphics", "Characters", page.CharacterName), page.CharacterHue);
        return _sprites[spriteKey] = ImageStore.CharacterFrame(charset, page.Direction, page.Pattern);
    }

    private Rect ScreenRect(int x, int y, int width, int height)
    {
        double left = SnapX(x * TileSize), top = SnapY(y * TileSize);
        return new Rect(left, top, SnapX((x + width) * TileSize) - left, SnapY((y + height) * TileSize) - top);
    }

    private void DrawOverlay()
    {
        using var dc = _overlayVisual.RenderOpen();
        if (_map == null) return;
        if (_activeLayer == EventsLayer || IsReadOnly)
        {
            if (_selected is { } s) dc.DrawRectangle(SelectionFill, SelectionPen, ScreenRect(s.X, s.Y, 1, 1));
            if (_hover is { } h && !_panning) dc.DrawRectangle(null, HoverPen, Rect.Inflate(ScreenRect(h.X, h.Y, 1, 1), -1, -1));
            return;
        }
        if (_region is { } region) dc.DrawRectangle(ShapeFill, ShapePen, ScreenRect(region.X, region.Y, region.Width, region.Height));
        if (_hover is not { } hover || _panning) return;
        if (_pasting is { } pasting)
        {
            dc.DrawRectangle(ShapeFill, ShapePen, ScreenRect(hover.X, hover.Y, pasting.Width, pasting.Height));
            return;
        }
        if (_dragStart is { } start && (_picking || Tool is MapTool.Rectangle or MapTool.Ellipse or MapTool.Select))
        {
            var shape = ScreenRect(Math.Min(start.X, hover.X), Math.Min(start.Y, hover.Y), Math.Abs(hover.X - start.X) + 1, Math.Abs(hover.Y - start.Y) + 1);
            if (Tool == MapTool.Ellipse && !_picking)
                dc.DrawEllipse(ShapeFill, ShapePen, new Point(shape.X + shape.Width / 2, shape.Y + shape.Height / 2), shape.Width / 2, shape.Height / 2);
            else dc.DrawRectangle(ShapeFill, ShapePen, shape);
            return;
        }
        var size = Tool == MapTool.Pencil ? (Brush.Width, Brush.Height) : (Width: 1, Height: 1);
        var cursor = ScreenRect(hover.X, hover.Y, size.Item1, size.Item2);
        dc.DrawRectangle(null, HoverShadow, cursor);
        dc.DrawRectangle(null, HoverPen, cursor);
    }

    // ---- Navigation ----
    public void ZoomIn() => ZoomTo(NextZoom(1), new Point(ActualWidth / 2, ActualHeight / 2));
    public void ZoomOut() => ZoomTo(NextZoom(-1), new Point(ActualWidth / 2, ActualHeight / 2));
    public void ResetZoom() => ZoomTo(1, new Point(ActualWidth / 2, ActualHeight / 2));

    private double NextZoom(int direction) => direction > 0
        ? Scales.FirstOrDefault(s => s > CurrentZoom * 1.01, Scales[^1])
        : Scales.LastOrDefault(s => s < CurrentZoom * 0.99, Scales[0]);

    /// <param name="scale">Pixels d'écran par pixel de carte (1 = 100 %).</param>
    public void ZoomTo(double scale, Point anchor)
    {
        if (_map == null) return;
        _velocity = default;
        _zoomAnchor = anchor;
        _targetZoom = Math.Clamp(scale, Scales[0], Scales[^1]) / _dpi;
        ZoomChanged?.Invoke(CurrentZoom);
        Wake();
    }

    public void FitToWindow()
    {
        if (_map == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        _velocity = default;
        var scale = Math.Clamp(Math.Min((ActualWidth - 24) / MapPixelWidth, (ActualHeight - 24) / MapPixelHeight) * _dpi, Scales[0], 2);
        // Agrandir reste exact ; réduire suit l'espace disponible pour montrer toute la carte.
        _zoom = _targetZoom = (scale >= 1 ? Math.Floor(scale) : scale) / _dpi;
        _x = _targetX = ClampX(0, _zoom);
        _y = _targetY = ClampY(0, _zoom);
        _viewDirty = true;
        ZoomChanged?.Invoke(CurrentZoom);
        ViewChanged?.Invoke();
        Wake();
    }

    /// <summary>Défilement animé, en pixels d'écran.</summary>
    public void ScrollBy(double dx, double dy)
    {
        if (_map == null) return;
        _velocity = default;
        _targetX = ClampX(_targetX + dx / _zoom, _zoom);
        _targetY = ClampY(_targetY + dy / _zoom, _zoom);
        Wake();
    }

    /// <summary>Positionne directement la vue (barres de défilement), en pixels de carte.</summary>
    public void ScrollTo(double? x, double? y)
    {
        if (_map == null) return;
        _velocity = default;
        if (x is { } newX) _x = _targetX = ClampX(newX, _zoom);
        if (y is { } newY) _y = _targetY = ClampY(newY, _zoom);
        _viewDirty = true;
        Wake();
    }

    public void CenterOn(int tileX, int tileY)
    {
        if (_map == null) return;
        _targetX = ClampX(tileX * TileSize + 16 - ActualWidth / _zoom / 2, _zoom);
        _targetY = ClampY(tileY * TileSize + 16 - ActualHeight / _zoom / 2, _zoom);
        Wake();
    }

    public void Select(int x, int y)
    {
        _selected = (x, y);
        _overlayDirty = true;
        Wake();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (_map == null) return;
        var notches = e.Delta / 120.0; // fraction sur les pavés tactiles de précision
        if (WheelZooms != Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            // Un cran = une échelle exacte ; les fractions d'un pavé tactile s'additionnent jusqu'au cran suivant.
            _wheelZoom = Math.Sign(_wheelZoom) == -Math.Sign(notches) ? notches : _wheelZoom + notches;
            if (Math.Abs(_wheelZoom) < 1) return;
            var direction = Math.Sign(_wheelZoom);
            _wheelZoom = 0;
            ZoomTo(NextZoom(direction), e.GetPosition(this));
            return;
        }
        var distance = -notches * 120;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) ScrollBy(distance, 0);
        else ScrollBy(0, distance);
    }

    // ---- Souris ----
    private double _wheelZoom;

    private (int X, int Y) TileAt(Point p) => ((int)Math.Floor((_x + p.X / _zoom) / TileSize), (int)Math.Floor((_y + p.Y / _zoom) / TileSize));
    private bool Inside((int X, int Y) t) => _map != null && t.X >= 0 && t.Y >= 0 && t.X < _map.Width && t.Y < _map.Height;
    private MapEvent? EventAt((int X, int Y) t) => _showEvents ? _map?.Events.Values.FirstOrDefault(e => e.X == t.X && e.Y == t.Y) : null;
    private void NotifyTile(Action<int, int, short, short, short>? handler, (int X, int Y) t)
    {
        if (_map != null) handler?.Invoke(t.X, t.Y, _map.TileData[t.X, t.Y, 0], _map.TileData[t.X, t.Y, 1], _map.TileData[t.X, t.Y, 2]);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        if (_map == null) return;
        var position = e.GetPosition(this);
        var tile = TileAt(position);
        e.Handled = true;

        if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && (_spaceDown || Keyboard.Modifiers == ModifierKeys.Control)))
        {
            _panning = true;
            _velocity = default;
            _targetZoom = _zoom;
            _lastMouse = position;
            _panSamples.Clear();
            Cursor = Cursors.SizeAll;
            CaptureMouse();
            Wake();
            return;
        }
        _velocity = default;

        if (_activeLayer != EventsLayer && !IsReadOnly)
        {
            if (_pasting is { } pasting)
            {
                _pasting = null;
                if (e.ChangedButton == MouseButton.Left) ApplyRegion(pasting, tile.X, tile.Y);
                _overlayDirty = true;
                Wake();
                return;
            }
            if (e.ChangedButton == MouseButton.Left) BeginDraw(tile);
            else if (e.ChangedButton == MouseButton.Right && Inside(tile))
            {
                _picking = true;
                _dragStart = tile;
                CaptureMouse();
            }
            return;
        }

        if (!Inside(tile) || e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;
        _selected = tile;
        _overlayDirty = true;
        Wake();
        var ev = EventAt(tile);
        if (e.ChangedButton == MouseButton.Right)
        {
            if (!IsReadOnly) EventMenuRequested?.Invoke(tile.X, tile.Y, ev);
            return;
        }
        NotifyTile(TileClicked, tile);
        if (IsReadOnly) { if (e.ClickCount == 2) MouseDoubleClickOnTile?.Invoke(); return; }
        if (e.ClickCount >= 2)
        {
            if (ev != null) EventSelected?.Invoke(ev);
            else NewEventRequested?.Invoke(tile.X, tile.Y);
            return;
        }
        if (ev == null) return;
        _draggedEvent = ev;
        _draggedTo = null;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_map == null) return;
        var position = e.GetPosition(this);
        if (_panning)
        {
            var delta = position - _lastMouse;
            _lastMouse = position;
            _x = _targetX = ClampX(_x - delta.X / _zoom, _zoom);
            _y = _targetY = ClampY(_y - delta.Y / _zoom, _zoom);
            var now = Stopwatch.GetTimestamp();
            _panSamples.Enqueue((now, position));
            while (_panSamples.Count > 1 && Stopwatch.GetElapsedTime(_panSamples.Peek().Time, now).TotalMilliseconds > 90) _panSamples.Dequeue();
            _viewDirty = true;
            ViewChanged?.Invoke();
            Wake();
            return;
        }

        var tile = TileAt(position);
        if (_hover == tile || (_hover == null && !Inside(tile))) return;
        if (_draggedEvent != null)
        {
            if (Inside(tile) && (tile != (_draggedEvent.X, _draggedEvent.Y) || _draggedTo != null))
            {
                Cursor = Cursors.SizeAll;
                _draggedTo = tile;
                _selected = tile;
                _eventsDirty = true;
            }
        }
        else if (_painting && Tool == MapTool.Pencil)
        {
            var from = _lastPainted ?? tile;
            PaintCells(TilePainter.Line(from.X, from.Y, tile.X, tile.Y).SelectMany(BrushFootprint));
            _lastPainted = tile;
        }
        _hover = Inside(tile) || _dragStart != null ? tile : null;
        _overlayDirty = true;
        if (Inside(tile)) NotifyTile(TileHovered, tile);
        Wake();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (IsMouseCaptured) return;
        _hover = null;
        _overlayDirty = true;
        Wake();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_map == null) return;
        e.Handled = true;
        if (_panning)
        {
            _panning = false;
            ReleaseMouseCapture();
            Cursor = _activeLayer == EventsLayer ? Cursors.Arrow : Cursors.Pen;
            if (_panSamples.Count > 1)
            {
                var now = Stopwatch.GetTimestamp();
                var (time, first) = _panSamples.Peek();
                var seconds = Stopwatch.GetElapsedTime(time, now).TotalSeconds;
                if (seconds is > 0.005 and < 0.15) _velocity = (first - e.GetPosition(this)) / seconds / _zoom;
            }
            _overlayDirty = true;
            Wake();
            return;
        }
        if (_draggedEvent is { } ev && e.ChangedButton == MouseButton.Left)
        {
            var to = _draggedTo;
            _draggedEvent = null;
            _draggedTo = null;
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();
            _eventsDirty = true;
            Wake();
            if (to is { } target && target != (ev.X, ev.Y)) EventPositionChanged?.Invoke(ev, target.X, target.Y);
            return;
        }
        if (_picking && e.ChangedButton == MouseButton.Right)
        {
            var (start, end) = (_dragStart!.Value, TileAt(e.GetPosition(this)));
            _picking = false;
            _dragStart = null;
            ReleaseMouseCapture();
            // Maj : la pipette garde la forme exacte des autotiles.
            Brush = TilePainter.Pick(_map.TileData, _activeLayer, start.X, start.Y, end.X, end.Y) with { Raw = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) };
            BrushPicked?.Invoke(Brush);
            _overlayDirty = true;
            Wake();
            return;
        }
        if (_painting && e.ChangedButton == MouseButton.Left) EndDraw(TileAt(e.GetPosition(this)));
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        if (_painting) EndDraw(_hover ?? _dragStart ?? (0, 0));
        _panning = _picking = false;
        _draggedEvent = null;
        _dragStart = null;
    }

    private void CancelInteraction()
    {
        _panning = _painting = _picking = false;
        _draggedEvent = null;
        _draggedTo = null;
        _dragStart = null;
        _strokeChanges = null;
        _velocity = default;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    // ---- Dessin de tuiles ----
    private IEnumerable<(int X, int Y)> BrushFootprint((int X, int Y) at)
    {
        for (var y = 0; y < Brush.Height; y++)
            for (var x = 0; x < Brush.Width; x++)
                yield return (at.X + x, at.Y + y);
    }

    private void BeginDraw((int X, int Y) tile)
    {
        if (_map == null) return;
        _painting = true;
        _dragStart = tile;
        _strokeChanges = [];
        _region = null;
        CaptureMouse();
        if (Tool == MapTool.Pencil)
        {
            PaintCells(BrushFootprint(tile));
            _lastPainted = tile;
        }
        else if (Tool == MapTool.Fill && Inside(tile)) PaintCells(TilePainter.FloodArea(_map.TileData, _activeLayer, tile.X, tile.Y));
        _overlayDirty = true;
        Wake();
    }

    private void EndDraw((int X, int Y) end)
    {
        _painting = false;
        var start = _dragStart ?? end;
        if (Tool == MapTool.Rectangle) PaintCells(TilePainter.Rectangle(start.X, start.Y, end.X, end.Y));
        else if (Tool == MapTool.Ellipse) PaintCells(TilePainter.Ellipse(start.X, start.Y, end.X, end.Y));
        else if (Tool == MapTool.Select && _map != null)
        {
            int left = Math.Max(0, Math.Min(start.X, end.X)), top = Math.Max(0, Math.Min(start.Y, end.Y));
            int right = Math.Min(_map.Width - 1, Math.Max(start.X, end.X)), bottom = Math.Min(_map.Height - 1, Math.Max(start.Y, end.Y));
            _region = right >= left && bottom >= top ? new Int32Rect(left, top, right - left + 1, bottom - top + 1) : null;
        }
        _dragStart = null;
        _lastPainted = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        CommitStroke();
        _overlayDirty = true;
        Wake();
    }

    private void PaintCells(IEnumerable<(int X, int Y)> cells)
    {
        if (_map == null || _activeLayer == EventsLayer) return;
        var origin = _dragStart ?? _hover ?? (0, 0);
        var changed = TilePainter.Paint(_map.TileData, _activeLayer, cells, Brush, origin.X, origin.Y, Brush.Raw || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        if (changed.Count == 0) return;
        _strokeChanges ??= [];
        _strokeChanges.UnionWith(changed);
        _chunks.Invalidate(changed, CurrentLevel);
        _viewDirty = true;
        Wake();
    }

    private void CommitStroke()
    {
        var any = _strokeChanges is { Count: > 0 };
        _strokeChanges = null;
        if (any) TilesEdited?.Invoke();
    }

    // ---- Zone sélectionnée (trois couches, comme RMXP) ----
    private TileRegion? _pasting;

    public TileRegion? CopyRegion() => _map != null && _region is { } r ? TilePainter.CopyRegion(_map.TileData, r.X, r.Y, r.Width, r.Height) : null;

    public void ClearRegion()
    {
        if (_map == null || _region is not { } r) return;
        ApplyRegion(new TileRegion(r.Width, r.Height, new short[r.Width * r.Height * 3]), r.X, r.Y);
    }

    /// <summary>La zone suit le curseur jusqu'au clic qui la pose ; Échap l'abandonne.</summary>
    public void BeginPaste(TileRegion region)
    {
        _pasting = region;
        _region = null;
        _overlayDirty = true;
        Focus();
        Wake();
    }

    private void ApplyRegion(TileRegion region, int x, int y)
    {
        var changed = TilePainter.PasteRegion(_map!.TileData, region, x, y);
        if (changed.Count == 0) return;
        _chunks.Invalidate(changed, CurrentLevel);
        _viewDirty = true;
        Wake();
        TilesEdited?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _pasting != null) { _pasting = null; _overlayDirty = true; Wake(); e.Handled = true; return; }
        if (e.Key == Key.Space) { _spaceDown = true; if (!IsMouseCaptured) Cursor = Cursors.Hand; e.Handled = true; return; }
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 320 : 96;
        switch (e.Key)
        {
            case Key.Left: ScrollBy(-step, 0); break;
            case Key.Right: ScrollBy(step, 0); break;
            case Key.Up: ScrollBy(0, -step); break;
            case Key.Down: ScrollBy(0, step); break;
            case Key.PageUp: ScrollBy(0, -ActualHeight * 0.9); break;
            case Key.PageDown: ScrollBy(0, ActualHeight * 0.9); break;
            default: return;
        }
        e.Handled = true;
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key != Key.Space) return;
        _spaceDown = false;
        if (!_panning) Cursor = _activeLayer == EventsLayer ? Cursors.Arrow : Cursors.Pen;
        e.Handled = true;
    }

    private static Brush FrozenBrush(Color color) { var b = new SolidColorBrush(color); b.Freeze(); return b; }
    private static Pen FrozenPen(Color color, double thickness) { var p = new Pen(FrozenBrush(color), thickness); p.Freeze(); return p; }
}
