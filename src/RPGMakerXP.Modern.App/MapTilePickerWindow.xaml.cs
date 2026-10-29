using System.Windows;
using System.Windows.Controls;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern;

public partial class MapTilePickerWindow : Window
{
    private readonly string _projectRoot;
    private readonly ProjectDatabaseNames? _databaseNames;
    private MapCanvas? _preview;
    private int _selectedMapId;
    public int SelectedMapId => _selectedMapId;
    public int SelectedX { get; private set; }
    public int SelectedY { get; private set; }

    public MapTilePickerWindow(string projectRoot, ProjectDatabaseNames? databaseNames, int mapId, int x, int y)
    {
        InitializeComponent();
        _projectRoot = projectRoot;
        _databaseNames = databaseNames;
        SelectedX = Math.Max(0, x);
        SelectedY = Math.Max(0, y);
        // Reuse the exact parent/child hierarchy used by the main map browser.
        var maps = ProjectService.LoadProject(_projectRoot).Maps.OrderBy(m => m.Order).ThenBy(m => m.Id).ToList();
        var nodesById = new Dictionary<int, TreeViewItem>();
        foreach (var map in maps)
        {
            var id = new TextBlock
            {
                Text = map.Id.ToString("D3"),
                FontWeight = FontWeights.Thin,
                Margin = new Thickness(0, 0, 8, 0)
            };
            id.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            nodesById[map.Id] = new TreeViewItem
            {
                Header = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children = { id, new TextBlock { Text = map.Name } }
                },
                Tag = new MapChoice(map.Id, $"{map.Id:D3} · {map.Name}"),
                IsExpanded = false,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 2)
            };
        }
        foreach (var map in maps)
        {
            var node = nodesById[map.Id];
            if (map.ParentId > 0 && nodesById.TryGetValue(map.ParentId, out var parent))
                parent.Items.Add(node);
            else
                MapList.Items.Add(node);
        }
        var selected = nodesById.GetValueOrDefault(mapId) ?? nodesById.Values.FirstOrDefault();
        if (selected != null)
        {
            ExpandParents(selected);
            selected.IsSelected = true;
            selected.BringIntoView();
        }
    }

    private static void ExpandParents(TreeViewItem node)
    {
        var parent = ItemsControl.ItemsControlFromItemContainer(node) as TreeViewItem;
        while (parent != null)
        {
            parent.IsExpanded = true;
            parent = ItemsControl.ItemsControlFromItemContainer(parent) as TreeViewItem;
        }
    }

    private void MapList_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not TreeViewItem { Tag: MapChoice choice }) return;
        try
        {
            var project = ProjectService.LoadProject(_projectRoot);
            var map = ProjectService.LoadMap(_projectRoot, choice.Id, _databaseNames);
            project.Tilesets.TryGetValue(map.TilesetId, out var tileset);
            _selectedMapId = choice.Id;
            MapTitle.Text = $"{choice.DisplayName}  —  {map.Width} × {map.Height}";

            // Reuse the editor's production map renderer: tileset, autotiles, layers and cached bitmaps.
            var preview = new MapCanvas
            {
                Width = Math.Max(1, map.Width) * 32,
                Height = Math.Max(1, map.Height) * 32,
                ShowEvents = false,
                ShowGrid = true,
                ShowTiles = true,
                Margin = new Thickness(8)
            };
            preview.LoadMap(map, tileset, new AssetResolver(_projectRoot), new Dictionary<int, EventEdit>());
            preview.TileClicked += (x, y, _, _, _) => SelectTile(x, y);
            _preview = preview;
            PreviewHost.Content = preview;
            SelectTile(Math.Clamp(SelectedX, 0, map.Width - 1), Math.Clamp(SelectedY, 0, map.Height - 1));
        }
        catch (Exception ex)
        {
            _preview = null;
            PreviewHost.Content = new TextBlock
            {
                Text = $"Impossible de prévisualiser cette carte avec le moteur de rendu de l’éditeur.\n{ex.Message}",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20)
            };
        }
    }

    private void SelectTile(int x, int y)
    {
        SelectedX = x;
        SelectedY = y;
        CoordinateText.Text = $"X : {x}   Y : {y}";
        // MapCanvas renders the clicked tile selection itself; invalidation keeps the outline immediate.
        _preview?.InvalidateVisual();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedMapId <= 0) return;
        DialogResult = true;
    }

    private sealed record MapChoice(int Id, string DisplayName);
}
