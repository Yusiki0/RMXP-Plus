using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern;

public partial class MapTilePickerWindow : Window
{
    private readonly string _projectRoot;
    private readonly ProjectDatabaseNames? _databaseNames;
    private readonly IReadOnlyDictionary<int, string> _maps;
    private TileMapPreview? _preview;
    private int _selectedMapId;
    public int SelectedMapId => _selectedMapId;
    public int SelectedX { get; private set; }
    public int SelectedY { get; private set; }

    public MapTilePickerWindow(string projectRoot, ProjectDatabaseNames? databaseNames, int mapId, int x, int y)
    {
        InitializeComponent();
        _projectRoot = projectRoot;
        _databaseNames = databaseNames;
        _maps = databaseNames?.Maps ?? new Dictionary<int, string>();
        SelectedX = Math.Max(0, x); SelectedY = Math.Max(0, y);
        MapList.ItemsSource = _maps.OrderBy(p => p.Key).Select(p => new MapChoice(p.Key, $"{p.Key:D3}  ·  {p.Value}")).ToList();
        var target = MapList.Items.Cast<MapChoice>().FirstOrDefault(m => m.Id == mapId);
        MapList.SelectedItem = target ?? MapList.Items.Cast<MapChoice>().FirstOrDefault();
    }

    private void MapList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MapList.SelectedItem is not MapChoice choice) return;
        try
        {
            var map = ProjectService.LoadMap(_projectRoot, choice.Id, _databaseNames);
            _selectedMapId = choice.Id;
            MapTitle.Text = $"{choice.DisplayName}  —  {map.Width} × {map.Height}";
            _preview = new TileMapPreview(map, SelectTile) { Margin = new Thickness(8) };
            PreviewHost.Content = _preview;
            SelectTile(Math.Clamp(SelectedX, 0, map.Width - 1), Math.Clamp(SelectedY, 0, map.Height - 1));
        }
        catch (Exception ex)
        {
            PreviewHost.Content = new TextBlock { Text = $"Impossible de prévisualiser cette carte.\n{ex.Message}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20) };
        }
    }

    private void SelectTile(int x, int y)
    {
        SelectedX = x; SelectedY = y;
        CoordinateText.Text = $"X : {x}   Y : {y}";
        _preview?.InvalidateVisual();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedMapId <= 0) return;
        DialogResult = true;
    }

    private sealed record MapChoice(int Id, string DisplayName);

    private sealed class TileMapPreview : FrameworkElement
    {
        private readonly MapData _map;
        private readonly Action<int, int> _select;
        private const double TileSize = 16;
        public TileMapPreview(MapData map, Action<int, int> select) { _map = map; _select = select; Width = Math.Max(1, map.Width) * TileSize; Height = Math.Max(1, map.Height) * TileSize; Cursor = Cursors.Hand; }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var table = _map.TileData;
            for (int y = 0; y < _map.Height; y++)
            for (int x = 0; x < _map.Width; x++)
            {
                var id = table[x, y, 0];
                var hue = Math.Abs((int)id * 47 % 360);
                var color = id == 0 ? Color.FromRgb(35, 43, 52) : ColorFromHsl(hue, 0.24, 0.39 + ((id % 3) * 0.035));
                dc.DrawRectangle(new SolidColorBrush(color), new Pen(new SolidColorBrush(Color.FromArgb(32, 210, 220, 230)), 0.5), new Rect(x * TileSize, y * TileSize, TileSize, TileSize));
            }
            dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(80, 160, 230)), 1), new Rect(0, 0, Width, Height));
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e); var p = e.GetPosition(this);
            _select(Math.Clamp((int)(p.X / TileSize), 0, _map.Width - 1), Math.Clamp((int)(p.Y / TileSize), 0, _map.Height - 1));
            e.Handled = true;
        }
        private static Color ColorFromHsl(double h, double s, double l)
        {
            h /= 360; double r = l, g = l, b = l;
            if (s != 0) { double q = l < 0.5 ? l * (1 + s) : l + s - l * s; double p = 2 * l - q; r = Hue(p, q, h + 1.0 / 3); g = Hue(p, q, h); b = Hue(p, q, h - 1.0 / 3); }
            return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }
        private static double Hue(double p, double q, double t) { if (t < 0) t++; if (t > 1) t--; if (t < 1.0 / 6) return p + (q - p) * 6 * t; if (t < 1.0 / 2) return q; if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6; return p; }
    }
}
