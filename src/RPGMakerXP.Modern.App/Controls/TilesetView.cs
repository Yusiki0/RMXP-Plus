using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Controls;

/// <summary>
/// Palette d'un tileset : première ligne pour la case vide et les sept autotiles, puis les tuiles sur huit colonnes.
/// Sert à choisir un pinceau, une tuile unique ou à afficher des attributs par-dessus chaque tuile.
/// </summary>
public sealed class TilesetView : FrameworkElement
{
    private BitmapSource? _sheet;
    private readonly BitmapSource?[] _autotiles = new BitmapSource?[7];
    private readonly bool[] _autotileUsed = new bool[7];
    private (int X, int Y) _from, _to;
    private bool _selecting;
    private readonly double _cell;

    /// <summary>Sélection rectangulaire autorisée (sinon une tuile à la fois).</summary>
    public bool MultiSelect { get; set; } = true;
    public bool ShowSelection { get; set; } = true;
    public bool ShowAutotiles { get; }
    /// <summary>Symbole à dessiner sur une tuile, avec sa couleur.</summary>
    public Func<int, (string Text, Brush Color)?>? Overlay { get; set; }
    /// <summary>Clic sur une tuile (identifiant, position relative 0-1, bouton).</summary>
    public event Action<int, Point, MouseButton>? TileClicked;
    public event Action<TilePattern>? SelectionChanged;
    public event Action<int>? AutotileExpandRequested;

    public TilesetView() : this(32) { }
    public TilesetView(double cell, bool showAutotiles = true)
    {
        _cell = cell;
        ShowAutotiles = showAutotiles;
        Focusable = true;
        FocusVisualStyle = null;
        SnapsToDevicePixels = true;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RenderOptions.SetBitmapScalingMode(this, cell >= 32 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
    }

    private int HeaderRows => ShowAutotiles ? 1 : 0;
    private int Rows => HeaderRows + (_sheet?.PixelHeight / 32 ?? 0);

    public void SetTileset(TilesetData? tileset, AssetResolver resolver) =>
        SetImages(tileset?.TilesetName, tileset?.AutotileNames ?? [], resolver);

    public void SetImages(string? tilesetName, IReadOnlyList<string?> autotiles, AssetResolver resolver)
    {
        _sheet = string.IsNullOrEmpty(tilesetName) ? null : ImageStore.TryLoad(resolver.ResolveTilesetImage(tilesetName));
        for (var i = 0; i < 7; i++)
        {
            var name = autotiles.ElementAtOrDefault(i);
            _autotileUsed[i] = !string.IsNullOrEmpty(name);
            _autotiles[i] = _autotileUsed[i] ? ImageStore.Crop(ImageStore.TryLoad(resolver.ResolveAutotileImage(name!)), 0, 0, 32, 32) : null;
        }
        InvalidateMeasure();
        InvalidateVisual();
    }

    private int IdAt(int x, int y) => ShowAutotiles && y == 0 ? x * 48 : 384 + (y - HeaderRows) * 8 + x;

    /// <summary>Montre dans la palette le pinceau choisi ailleurs (pipette).</summary>
    public void ShowPattern(TilePattern pattern)
    {
        var id = TilePainter.Family(pattern.At(0, 0)) is > 0 and var family ? family : pattern.At(0, 0);
        _from = id < 384 ? (id / 48, 0) : ((id - 384) % 8, (id - 384) / 8 + HeaderRows);
        _to = (Math.Min(7, _from.X + pattern.Width - 1), Math.Min(Rows - 1, _from.Y + pattern.Height - 1));
        if (IdAt(_to.X, _to.Y) != pattern.At(pattern.Width - 1, pattern.Height - 1)) _to = _from;
        InvalidateVisual();
        BringIntoView(new Rect(_from.X * _cell, _from.Y * _cell, _cell, _cell * 2));
    }
    public void SelectTile(int tileId) => ShowPattern(new TilePattern(1, 1, [(short)tileId]));

    protected override Size MeasureOverride(Size available) => new(8 * _cell, Math.Max(1, Rows) * _cell);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Ui.Form.Checkerboard, null, new Rect(0, 0, 8 * _cell, Rows * _cell));
        if (_sheet != null) dc.DrawImage(_sheet, new Rect(0, HeaderRows * _cell, _sheet.PixelWidth * _cell / 32, _sheet.PixelHeight * _cell / 32));
        if (ShowAutotiles)
            for (var i = 0; i < 7; i++)
            {
                var rect = new Rect((i + 1) * _cell, 0, _cell, _cell);
                if (_autotiles[i] is { } image) dc.DrawImage(image, rect);
                else if (_autotileUsed[i]) dc.DrawRectangle(Brushes.Firebrick, null, rect);
            }
        if (Overlay != null)
        {
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (var y = 0; y < Rows; y++)
                for (var x = 0; x < 8; x++)
                {
                    if (Overlay(IdAt(x, y)) is not { } mark || mark.Text.Length == 0) continue;
                    foreach (var (brush, offset) in new[] { ((Brush)Brushes.Black, 1.0), (mark.Color, 0.0) })
                    {
                        var text = new FormattedText(mark.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, OverlayFace, _cell * (mark.Text.Length > 1 ? 0.38 : 0.62), brush, dpi);
                        dc.DrawText(text, new Point(x * _cell + (_cell - text.Width) / 2 + offset, y * _cell + (_cell - text.Height) / 2 + offset));
                    }
                }
        }
        if (!ShowSelection) return;
        var area = new Rect(Math.Min(_from.X, _to.X) * _cell, Math.Min(_from.Y, _to.Y) * _cell, (Math.Abs(_to.X - _from.X) + 1) * _cell, (Math.Abs(_to.Y - _from.Y) + 1) * _cell);
        dc.DrawRectangle(null, OuterPen, Rect.Inflate(area, -1, -1));
        dc.DrawRectangle(null, InnerPen, Rect.Inflate(area, -1, -1));
    }
    private static readonly Typeface OverlayFace = new(new FontFamily("Segoe UI Symbol"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Pen OuterPen = Frozen(Brushes.Black, 4), InnerPen = Frozen(Brushes.White, 2);
    private static Pen Frozen(Brush brush, double width) { var pen = new Pen(brush, width); pen.Freeze(); return pen; }

    private (int X, int Y) CellAt(Point p) => (Math.Clamp((int)(p.X / _cell), 0, 7), Math.Clamp((int)(p.Y / _cell), 0, Math.Max(0, Rows - 1)));

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var point = e.GetPosition(this);
        var cell = CellAt(point);
        var id = IdAt(cell.X, cell.Y);
        TileClicked?.Invoke(id, new Point(point.X / _cell - cell.X, point.Y / _cell - cell.Y), e.ChangedButton);
        e.Handled = true;
        if (e.ChangedButton != MouseButton.Left || !ShowSelection) return;
        if (e.ClickCount == 2 && id is >= 48 and < 384) { AutotileExpandRequested?.Invoke(id); return; }
        _from = _to = cell;
        _selecting = true;
        CaptureMouse();
        InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_selecting || !MultiSelect) return;
        var cell = CellAt(e.GetPosition(this));
        if (cell == _to) return;
        _to = cell;
        InvalidateVisual();
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (!_selecting || e.ChangedButton != MouseButton.Left) return;
        _selecting = false;
        ReleaseMouseCapture();
        int left = Math.Min(_from.X, _to.X), top = Math.Min(_from.Y, _to.Y), width = Math.Abs(_to.X - _from.X) + 1, height = Math.Abs(_to.Y - _from.Y) + 1;
        var tiles = new short[width * height];
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) tiles[x + y * width] = (short)IdAt(left + x, top + y);
        SelectionChanged?.Invoke(new TilePattern(width, height, tiles));
        e.Handled = true;
    }
}
