using System.Windows;
using System.Windows.Controls;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Choix d'une carte et d'une case, avec le même moteur de rendu que l'éditeur.</summary>
public sealed class MapTilePickerWindow : EditorWindow
{
    private readonly EditorContext _context;
    private readonly Dictionary<int, TilesetData> _tilesets;
    private readonly MapCanvas _canvas = new() { IsReadOnly = true, ShowEvents = true };
    private readonly TreeView _tree = new() { BorderThickness = new Thickness(0) };

    public int SelectedMapId { get; private set; }
    public int SelectedX { get; private set; }
    public int SelectedY { get; private set; }

    public MapTilePickerWindow(EditorContext context, int mapId, int x, int y, bool allMaps = true, string? title = null)
        : base(title ?? L.T("Destination"), L.T("Cliquez sur la case voulue. Molette : défiler · Ctrl + molette : zoomer · clic du milieu : déplacer la vue."), 1080, 740)
    {
        _context = context;
        (SelectedMapId, SelectedX, SelectedY) = (mapId, x, y);
        _tilesets = RpgMakerDecoder.DecodeTilesets(ProjectStaging.Read(ProjectStaging.DataPath(context.Root, "Tilesets.rxdata")));
        var maps = MapTreeEditor.Load(context.Root).Where(m => allMaps || m.Id == mapId).ToList();
        var nodes = MapTree.Fill(_tree, maps);
        _tree.SelectedItemChanged += (_, e) => { if (e.NewValue is TreeViewItem { Tag: MapInfo map }) Show(map); };

        var frame = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = _canvas, ClipToBounds = true };
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        frame.SetResourceReference(Border.BackgroundProperty, "PanelInsetBrush");
        Body = allMaps ? Form.Columns([260, 1], _tree, frame) : frame;
        _canvas.TileClicked += (tx, ty, _, _, _) => Pick(tx, ty);
        _canvas.MouseDoubleClickOnTile += () => { if (ApplyNow()) Finish(true); };
        Loaded += (_, _) =>
        {
            var node = nodes.GetValueOrDefault(mapId) ?? nodes.Values.FirstOrDefault();
            if (node == null) return;
            if (allMaps) MapTree.Reveal(node);
            else Show((MapInfo)node.Tag);
        };
    }

    private void Show(MapInfo info)
    {
        try
        {
            var map = EventMapEditor.LoadPendingMap(_context.Root, info.Id, _context.Names);
            if (SelectedMapId != info.Id) (SelectedX, SelectedY) = (0, 0);
            SelectedMapId = info.Id;
            _canvas.LoadMap(map, _tilesets.GetValueOrDefault(map.TilesetId), _context.Resolver);
            Pick(Math.Clamp(SelectedX, 0, map.Width - 1), Math.Clamp(SelectedY, 0, map.Height - 1));
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException or InvalidOperationException)
        {
            _canvas.UnloadMap();
            SelectedMapId = 0;
            FooterText.Text = L.F($"Carte illisible : {ex.Message}");
        }
    }

    private void Pick(int x, int y)
    {
        (SelectedX, SelectedY) = (x, y);
        _canvas.Select(x, y);
        FooterText.Text = $"{_context.Names.Maps.GetValueOrDefault(SelectedMapId, L.F($"Carte {SelectedMapId:D3}"))}   X : {x}   Y : {y}";
    }

    protected override bool Accept() => SelectedMapId > 0 ? true : throw new ArgumentException(L.T("Choisissez une carte."));
}
