using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;
using RPGMakerXP.Modern.Ui;
using RPGMakerXP.Modern.Ui.Database;

namespace RPGMakerXP.Modern;

public partial class MainWindow : Window
{
    private RpgMakerProject? _project;
    private MapData? _map;
    private AssetResolver? _resolver;
    private Dictionary<int, TreeViewItem> _mapNodes = [];
    private GridLength _explorerPaneWidth = new(286);
    private GridLength _inspectorPaneWidth = new(320);
    private int _mapLoadVersion;
    private readonly System.Windows.Threading.DispatcherTimer _mapLoadingTimer;
    private bool _syncingScroll, _syncingTree;
    private static RubyObject? _eventClipboard;
    private static TileRegion? _regionClipboard;
    private int? _mapClipboard;
    private Point _treeDragOrigin;

    private static string? ExplicitRtp => UserSettings.Current.RtpPath is { } path && Directory.Exists(path) ? path : null;

    public MainWindow()
    {
        InitializeComponent();
        DarkThemeMenuItem.IsChecked = UserSettings.Current.IsDark;
        WheelMenuItem.IsChecked = MapRenderer.WheelZooms = UserSettings.Current.WheelZooms;

        ShowInspector(UserSettings.Current.ShowInspector);
        L.Changed += RefreshLanguage;
        Closed += (_, _) => L.Changed -= RefreshLanguage;

        // L'indicateur n'apparaît que si le chargement se remarque.
        _mapLoadingTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _mapLoadingTimer.Tick += (_, _) => { _mapLoadingTimer.Stop(); MapLoadingOverlay.Visibility = Visibility.Visible; };

        MapRenderer.InitialRenderCompleted += HideLoading;
        MapRenderer.ZoomChanged += zoom => ZoomText.Text = $"{zoom * 100:0} %";
        MapRenderer.ViewChanged += SyncScrollBars;
        MapRenderer.SizeChanged += (_, _) => SyncScrollBars();
        MapRenderer.TileHovered += (x, y, l1, l2, l3) =>
        {
            CursorCoordsText.Text = L.F($"Case {x}, {y}");
            TileInfoText.Text = L.F($"Tuiles {l1} · {l2} · {l3}");
        };
        MapRenderer.TileClicked += ShowTile;
        MapRenderer.EventSelected += ev => EditEvent(ev.Id);
        MapRenderer.NewEventRequested += NewEvent;
        MapRenderer.EventMenuRequested += ShowEventMenu;
        MapRenderer.EventPositionChanged += (ev, x, y) => Try(L.T("Déplacement d'événement"), () =>
        {
            EventMapEditor.MoveEvent(_project!.RootPath, _map!.MapId, ev.Id, x, y);
            RefreshMap();
            Status(L.F($"EV{ev.Id:D3} déplacé en ({x}, {y})."));
        });
        MapRenderer.MissingAssetsChanged += _ => UpdateDiagnosticBox();
        MapRenderer.TilesEdited += CommitTiles;
        MapRenderer.BrushPicked += brush => { Palette.ShowPattern(brush); ChooseDrawingTool(); };
        Palette.SelectionChanged += brush => { MapRenderer.Brush = brush; ChooseDrawingTool(); if (MapRenderer.ActiveLayer == MapCanvas.EventsLayer) SetLayer(0); };
        Palette.AutotileExpandRequested += family =>
        {
            if (Tileset is not { } tileset || _resolver == null) return;
            var window = new AutotileWindow(tileset, _resolver, family);
            if (window.ShowFor(this)) MapRenderer.Brush = new TilePattern(1, 1, [(short)window.SelectedTile], Raw: true);
        };
        HomePage.OpenRequested += OpenProject;
        HomePage.BrowseRequested += () => OpenButton_Click(this, new RoutedEventArgs());
        HomePage.NewRequested += () => NewProject_Click(this, new RoutedEventArgs());
        HomePage.RtpRequested += () => RtpButton_Click(this, new RoutedEventArgs());
        HomePage.RecentChanged += FillRecentMenu;
        HomePage.UpdateRequested += UpdateEditor;
        UpdateCommands();
        ShowRecent();
        Loaded += (_, _) =>
        {
            if (UserSettings.Current.CheckUpdates) _ = Updates.Check(manual: false);
            // Ouverture directe : glisser un projet sur l'exécutable ou « ouvrir avec ».
            if (Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(a => File.Exists(a) || Directory.Exists(a)) is { } path) OpenProject(path);
        };
    }

    private TilesetData? Tileset => _map == null ? null : _project?.Tilesets.GetValueOrDefault(_map.TilesetId);
    private void Status(string text) => StatusText.Text = text;

    /// <summary>Exécute une action et présente ses erreurs prévisibles sans fermer l'éditeur.</summary>
    private bool Try(string title, Action action)
    {
        try { action(); return true; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or UnauthorizedAccessException or RubyMarshalException)
        {
            ModernDialog.Show(this, ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        finally { UpdateCommands(); }
    }

    // ==== Projet ====

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = L.T("Ouvrir un projet RPG Maker XP"), Filter = L.T("Projet RPG Maker XP (*.rxproj)|*.rxproj|Configuration du jeu (Game.ini)|Game.ini"), CheckFileExists = true };
        if (_project != null) dialog.InitialDirectory = Path.GetDirectoryName(_project.RootPath);
        if (dialog.ShowDialog(this) == true) OpenProject(dialog.FileName);
    }

    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        var window = new NewProjectWindow();
        if (window.ShowFor(this) && window.CreatedPath is { } path) OpenProject(path);
    }

    private async void UpdateEditor()
    {
        // Un projet a pu être ouvert pendant le téléchargement : l'installation attend alors le retour à l'accueil.
        if (Updates.Stage == UpdateStage.Ready || await Updates.Download() && _project == null) Updates.Install(this);
    }

    private static string? DroppedProject(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files && (Directory.Exists(files[0]) || files[0].EndsWith(".rxproj", StringComparison.OrdinalIgnoreCase)) ? files[0] : null;
    private void MainWindow_DragOver(object sender, DragEventArgs e) => HomePage.ShowDropTarget(DroppedProject(e) != null);
    private void MainWindow_DragLeave(object sender, DragEventArgs e) => HomePage.ShowDropTarget(false);
    private void MainWindow_Drop(object sender, DragEventArgs e)
    {
        HomePage.ShowDropTarget(false);
        if (DroppedProject(e) is { } path) OpenProject(path);
    }

    private void OpenProject(string path)
    {
        if (!ConfirmPending(L.T("avant d'ouvrir un autre projet"))) return;
        var selectMap = _project != null && Path.GetFullPath(_project.RootPath).Equals(ProjectService.ResolveRootDirectory(path), StringComparison.OrdinalIgnoreCase) ? _map?.MapId : null;
        CloseCurrentProject();
        var opened = Try(L.T("Ouverture du projet"), () =>
        {
            var root = ProjectService.ResolveRootDirectory(path);
            if (!File.Exists(ProjectStaging.DataPath(root, "MapInfos.rxdata")))
                throw new InvalidDataException(L.T("Ce dossier ne contient pas de projet RPG Maker XP (Data\\MapInfos.rxdata est absent)."));
            _project = ProjectService.LoadProject(root, ExplicitRtp);
        });
        if (!opened || _project == null) return;
        _resolver = new AssetResolver(_project.RootPath, ExplicitRtp);
        UserSettings.Current.AddRecent(_project.RootPath);
        ShowRecent();
        HomePage.Stop();
        HomePage.Visibility = Visibility.Collapsed;
        WorkspaceLayout.Visibility = StatusBar.Visibility = Visibility.Visible;
        FillMaps();
        PopulateDataFilesTree();
        UpdateDiagnosticBox();
        Status(L.F($"Projet « {_project.ProjectName} » : {_project.Maps.Count} carte(s)."));
        var start = selectMap ?? UserSettings.Current.NoteOf(_project.RootPath).LastMapId ?? EditMapId();
        if (_project.Maps.All(m => m.Id != start)) start = EditMapId();
        if (_project.Maps.Count > 0) SelectMap(_project.Maps.Any(m => m.Id == start) ? start : _project.Maps[0].Id);
        UpdateCommands();
    }

    // Dernière carte ouverte dans RMXP.
    private int EditMapId()
    {
        try { return new ProjectDatabase(_project!.RootPath).System.Int("edit_map_id"); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or RubyMarshalException) { return 0; }
    }

    private void CloseCurrentProject()
    {
        ++_mapLoadVersion;
        var wasOpen = _project != null;
        if (_project != null) EventMapEditor.DiscardPendingMaps(_project.RootPath);
        _project = null;
        _map = null;
        _resolver = null;
        _mapClipboard = null;
        if (wasOpen) ShowRecent();
        MapRenderer.UnloadMap();
        Palette.SetTileset(null, new AssetResolver(Path.GetTempPath(), Path.GetTempPath()));
        HideLoading();
        HomePage.Visibility = Visibility.Visible;
        WorkspaceLayout.Visibility = StatusBar.Visibility = Visibility.Collapsed;
        MapsTree.Items.Clear();
        DataFilesTree.Items.Clear();
        EmptyMapOverlay.Visibility = Visibility.Visible;
        UpdateCommands();
        UpdateDiagnosticBox();
    }

    private void CloseProject_Click(object sender, RoutedEventArgs e) { if (ConfirmPending(L.T("avant de fermer le projet"))) CloseCurrentProject(); }
    private void ReloadButton_Click(object sender, RoutedEventArgs e) { if (_project != null) OpenProject(_project.RootPath); }
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e) => e.Cancel = !ConfirmPending(L.T("avant de quitter"));

    /// <summary>Propose d'enregistrer les modifications en attente. Renvoie faux si l'utilisateur préfère rester.</summary>
    private bool ConfirmPending(string when)
    {
        if (_project == null || !EventMapEditor.HasAnyPendingChanges(_project.RootPath)) return true;
        switch (ModernDialog.Show(this, L.F($"Enregistrer les modifications {when} ?\n\nNon : elles seront abandonnées."), L.T("Modifications non enregistrées"), MessageBoxButton.YesNoCancel, MessageBoxImage.Warning))
        {
            case MessageBoxResult.Yes: return Save();
            case MessageBoxResult.No: EventMapEditor.DiscardPendingMaps(_project.RootPath); return true;
            default: return false;
        }
    }

    private void SaveProjectButton_Click(object sender, RoutedEventArgs e) => Save();

    private bool Save()
    {
        if (_project == null) return true;
        var saved = Try(L.T("Enregistrement"), () =>
        {
            var count = ProjectStaging.PendingFiles(_project.RootPath).Count;
            if (count == 0) return;
            var backups = ProjectStaging.Save(_project.RootPath);
            EventMapEditor.ForgetHistory(_project.RootPath);
            Status(L.F($"Projet enregistré : {count} fichier(s) écrit(s), {backups.Count} copie(s) de secours dans Data."));
        });
        if (saved) PopulateDataFilesTree();
        return saved;
    }

    private void UpdateCommands()
    {
        var pending = _project != null && EventMapEditor.HasAnyPendingChanges(_project.RootPath);
        SaveProjectButton.IsEnabled = SaveProjectMenuItem.IsEnabled = pending;
        Title = _project == null ? "RMXP Plus" : $"{(pending ? "● " : "")}{_project.ProjectName} — RMXP Plus";
        UndoButton.IsEnabled = _project != null && _map != null && EventMapEditor.CanUndo(_project.RootPath, _map.MapId);
        RedoButton.IsEnabled = _project != null && _map != null && EventMapEditor.CanRedo(_project.RootPath, _map.MapId);
        ProjectTools.Visibility = _project != null ? Visibility.Visible : Visibility.Collapsed;
        // Les entrées marquées « project » n'ont de sens qu'avec un projet ouvert.
        void Visit(ItemsControl parent)
        {
            foreach (var item in parent.Items.OfType<MenuItem>()) { if (item.Tag is "project") item.IsEnabled = _project != null; Visit(item); }
        }
        Visit(MainMenu);
    }

    private void ShowRecent()
    {
        FillRecentMenu();
        if (_project == null) HomePage.Refresh();
    }

    private void FillRecentMenu()
    {
        RecentMenuItem.Items.Clear();
        foreach (var path in UserSettings.Current.SortedProjects().Where(Directory.Exists))
        {
            var item = new MenuItem { Header = path.Replace("_", "__") };
            item.Click += (_, _) => OpenProject(path);
            RecentMenuItem.Items.Add(item);
        }
        RecentMenuItem.IsEnabled = RecentMenuItem.Items.Count > 0;
    }

    // ==== Cartes ====

    private void FillMaps(int? select = null)
    {
        if (_project == null) return;
        _project.Maps = MapTreeEditor.Load(_project.RootPath);
        _project.DatabaseNames = ProjectService.WithMaps(_project.DatabaseNames, _project.Maps);
        var expanded = _mapNodes.Count == 0 ? _project.Maps.Where(m => m.Expanded).Select(m => m.Id).ToHashSet() : _mapNodes.Where(n => n.Value.IsExpanded).Select(n => n.Key).ToHashSet();
        _syncingTree = true;
        _mapNodes = MapTree.Fill(MapsTree, _project.Maps, expanded);
        if ((select ?? _map?.MapId) is { } id && _mapNodes.TryGetValue(id, out var node)) MapTree.Reveal(node);
        _syncingTree = false;
        UpdateCommands();
    }

    private void MapsTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (!_syncingTree && e.NewValue is TreeViewItem { Tag: MapInfo map } && map.Id != _map?.MapId) SelectMap(map.Id);
    }

    private async void SelectMap(int mapId)
    {
        if (_project is not { } project || _resolver is not { } resolver) return;
        var version = ++_mapLoadVersion;
        _mapLoadingTimer.Stop();
        _mapLoadingTimer.Start();
        try
        {
            var map = await Task.Run(() => EventMapEditor.LoadPendingMap(project.RootPath, mapId, project.DatabaseNames));
            if (version != _mapLoadVersion) return;
            var tilesetChanged = _map?.TilesetId != map.TilesetId || MapRenderer.CurrentMap == null;
            _map = map;
            UserSettings.Current.RememberMap(project.RootPath, mapId);
            MapRenderer.LoadMap(map, Tileset, resolver);
            if (tilesetChanged) Palette.SetTileset(Tileset, resolver);
            EmptyMapOverlay.Visibility = Visibility.Collapsed;
            _syncingTree = true;
            if (_mapNodes.TryGetValue(mapId, out var node) && !node.IsSelected) MapTree.Reveal(node);
            _syncingTree = false;
            ShowMapProperties();
            ShowStartPosition();
            ShowMapHint();
            UpdateCommands();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or RubyMarshalException or ArgumentException)
        {
            if (version != _mapLoadVersion) return;
            HideLoading();
            ModernDialog.Show(this, L.F($"La carte {mapId:D3} est illisible :\n{ex.Message}"), L.T("Carte"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowMapHint() => ShowSelection(L.T("Sélection"), [], L.T("Cliquez une case pour connaître ses tuiles, ou un événement pour voir son résumé."));

    private void HideLoading()
    {
        _mapLoadingTimer.Stop();
        MapLoadingOverlay.Visibility = Visibility.Collapsed;
    }

    private void ShowMapProperties()
    {
        if (_map == null || _project == null) return;
        Fill(MapDetails,
            (L.T("Nom"), _project.DatabaseNames.Maps.GetValueOrDefault(_map.MapId, $"Map{_map.MapId:D3}")),
            (L.T("Identifiant"), $"{_map.MapId:D3}"),
            (L.T("Taille"), L.F($"{_map.Width} × {_map.Height} cases")),
            (L.T("Tileset"), Tileset is { } t ? $"{t.Id:D3} : {t.Name}" : L.F($"{_map.TilesetId} (inconnu)")),
            (L.T("Musique"), _map is { AutoplayBgm: true, BgmName.Length: > 0 } ? _map.BgmName : L.T("Aucune")),
            (L.T("Événements"), _map.Events.Count.ToString()));
    }

    private void ShowStartPosition()
    {
        if (_project == null || _map == null) return;
        try
        {
            var system = new ProjectDatabase(_project.RootPath).System;
            MapRenderer.StartPosition = system.Int("start_map_id") == _map.MapId ? new Point(system.Int("start_x"), system.Int("start_y")) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or RubyMarshalException) { MapRenderer.StartPosition = null; }
    }

    /// <summary>Relit la carte en attente après une modification, sans perdre la vue ni la sélection.</summary>
    private void RefreshMap()
    {
        if (_project == null || _map == null) return;
        var tileset = _map.TilesetId;
        _map = EventMapEditor.LoadPendingMap(_project.RootPath, _map.MapId, _project.DatabaseNames);
        if (_map.TilesetId != tileset)
        {
            Palette.SetTileset(Tileset, _resolver!);
            MapRenderer.LoadMap(_map, Tileset, _resolver!, keepView: true);
        }
        else MapRenderer.UpdateMapData(_map);
        ShowMapProperties();
    }

    private void CommitTiles() => Try(L.T("Dessin"), () =>
    {
        if (_project != null && _map != null) EventMapEditor.SetTiles(_project.RootPath, _map.MapId, _map.TileData);
    });

    private MapInfo? SelectedMapInfo => (MapsTree.SelectedItem as TreeViewItem)?.Tag as MapInfo;

    private EditorContext Context() => new()
    {
        Root = _project!.RootPath, Resolver = _resolver!, Names = _project.DatabaseNames, Tileset = Tileset, MapId = _map?.MapId ?? 0,
        MapEvents = _map?.Events.Values.ToDictionary(e => e.Id, e => e.Name) ?? [],
        RenameSwitchesOrVariables = null
    };

    /// <summary>Contexte d'un éditeur : renommer un interrupteur met à jour System.rxdata et les listes déjà ouvertes.</summary>
    private EditorContext EditingContext()
    {
        EditorContext? context = null;
        var basis = Context();
        context = new EditorContext
        {
            Root = basis.Root, Resolver = basis.Resolver, Names = basis.Names, Tileset = basis.Tileset, MapId = basis.MapId, MapEvents = basis.MapEvents,
            RenameSwitchesOrVariables = (variables, names) => Try(L.T("Interrupteurs et variables"), () =>
            {
                var data = new ProjectDatabase(_project!.RootPath);
                SwitchNames.Apply(data, variables, names);
                data.Commit();
                _project.DatabaseNames = data.Names(_project.DatabaseNames.Maps);
                context!.Names = _project.DatabaseNames;
            })
        };
        return context;
    }

    private void NewMap()
    {
        if (_project == null) return;
        var parent = SelectedMapInfo?.Id ?? 0;
        var window = new MapPropertiesWindow(Context(), RpgFactory.Map(20, 15, _map?.TilesetId ?? _project.Tilesets.Keys.DefaultIfEmpty(1).Min()), $"MAP{_project.Maps.Select(m => m.Id).DefaultIfEmpty(0).Max() + 1:D3}", true);
        if (!window.ShowFor(this)) return;
        Try(L.T("Nouvelle carte"), () =>
        {
            var source = window.Map;
            var id = MapTreeEditor.Create(_project.RootPath, parent, window.MapName, source.Int("tileset_id"), source.Int("width"), source.Int("height"), map => CopyProperties(source, map));
            FillMaps(id);
            SelectMap(id);
            Status(L.F($"Carte {id:D3} créée."));
        });
    }

    private static readonly string[] MapFields = ["tileset_id", "width", "height", "autoplay_bgm", "bgm", "autoplay_bgs", "bgs", "encounter_list", "encounter_step"];
    private static void CopyProperties(RubyObject from, RubyObject to)
    {
        foreach (var field in MapFields) if (from.GetInstanceVariable(field) is { } value) to.Set(field, value.DeepClone());
    }

    private void MapProperties_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || (SelectedMapInfo?.Id ?? _map?.MapId) is not { } id) return;
        Try(L.T("Propriétés de la carte"), () =>
        {
            var window = new MapPropertiesWindow(Context(), EventMapEditor.ReadMapObject(_project.RootPath, id), _project.DatabaseNames.Maps.GetValueOrDefault(id, ""), false);
            if (!window.ShowFor(this)) return;
            var removed = EventMapEditor.UpdateMap(_project.RootPath, id, map => CopyProperties(window.Map, map));
            MapTreeEditor.Rename(_project.RootPath, id, window.MapName);
            FillMaps();
            if (_map?.MapId == id) RefreshMap();
            Status(removed > 0 ? L.F($"Carte modifiée ; {removed} événement(s) hors limites supprimé(s).") : L.T("Carte modifiée."));
        });
    }

    private void DeleteMap()
    {
        if (_project == null || SelectedMapInfo is not { } map) return;
        var children = _project.Maps.Count(m => m.ParentId == map.Id);
        if (ModernDialog.Show(this, L.F($"Supprimer la carte {map.Id:D3} « {map.Name} »{(children > 0 ? L.T(" et toutes ses sous-cartes") : "")} ?\n\nRien n'est effacé du disque avant l'enregistrement, qui garde une copie de secours."), L.T("Supprimer une carte"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Try(L.T("Supprimer une carte"), () =>
        {
            var removed = MapTreeEditor.Delete(_project.RootPath, map.Id);
            var next = map.ParentId;
            if (_map != null && removed.Contains(_map.MapId)) { _map = null; MapRenderer.UnloadMap(); EmptyMapOverlay.Visibility = Visibility.Visible; }
            FillMaps(next);
            if (_map == null && _project.Maps.Count > 0) SelectMap(_project.Maps.Any(m => m.Id == next) ? next : _project.Maps[0].Id);
            Status(L.F($"{removed.Count} carte(s) supprimée(s)."));
        });
    }

    private void PasteMap()
    {
        if (_project == null || _mapClipboard is not { } source) return;
        Try(L.T("Coller une carte"), () =>
        {
            var id = MapTreeEditor.Duplicate(_project.RootPath, source, SelectedMapInfo?.Id ?? 0);
            FillMaps(id);
            SelectMap(id);
        });
    }

    private void MapsTree_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_project == null) return;
        var node = NodeAt(e.OriginalSource);
        if (node != null) { node.IsSelected = true; node.Focus(); }
        var menu = new ContextMenu();
        void Item(string header, string gesture, bool enabled, Action action) { var item = new MenuItem { Header = header, InputGestureText = gesture, IsEnabled = enabled }; item.Click += (_, _) => action(); menu.Items.Add(item); }
        Item(L.T("Propriétés…"), L.T("Espace"), node != null, () => MapProperties_Click(this, new RoutedEventArgs()));
        Item(L.T("Nouvelle carte…"), L.T("Inser"), true, NewMap);
        menu.Items.Add(new Separator());
        Item(L.T("Copier"), "Ctrl+C", node != null, () => _mapClipboard = SelectedMapInfo?.Id);
        Item(L.T("Coller"), "Ctrl+V", _mapClipboard != null, PasteMap);
        Item(L.T("Supprimer…"), L.T("Suppr"), node != null, DeleteMap);
        menu.PlacementTarget = MapsTree;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private static TreeViewItem? NodeAt(object source)
    {
        for (var element = source as DependencyObject; element != null; element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
            if (element is TreeViewItem node) return node;
        return null;
    }

    private void MapsTree_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && NodeAt(e.OriginalSource) is { HasItems: false } node && node.IsSelected && e.OriginalSource is not System.Windows.Shapes.Path) { MapProperties_Click(sender, e); e.Handled = true; }
    }

    private void MapsTree_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        Action? action = (Keyboard.Modifiers, e.Key) switch
        {
            (ModifierKeys.None, Key.Space) => () => MapProperties_Click(sender, e), (ModifierKeys.None, Key.Insert) => NewMap, (ModifierKeys.None, Key.Delete) => DeleteMap,
            (ModifierKeys.Control, Key.C) => () => _mapClipboard = SelectedMapInfo?.Id, (ModifierKeys.Control, Key.V) => PasteMap, _ => null
        };
        if (action == null) return;
        e.Handled = true;
        action();
    }

    private void MapsTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => _treeDragOrigin = e.GetPosition(MapsTree);
    private void MapsTree_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(MapsTree) - _treeDragOrigin).Length < 8 || NodeAt(e.OriginalSource) is not { Tag: MapInfo map } node) return;
        DragDrop.DoDragDrop(node, new DataObject(typeof(MapInfo), map), DragDropEffects.Move);
    }
    private void MapsTree_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(MapInfo)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }
    private void MapsTree_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_project == null || e.Data.GetData(typeof(MapInfo)) is not MapInfo moved) return;
        var node = NodeAt(e.OriginalSource);
        var target = node?.Tag as MapInfo;
        if (target?.Id == moved.Id) return;
        Try(L.T("Déplacer une carte"), () =>
        {
            // Quart supérieur d'une ligne : juste avant elle ; sinon : à l'intérieur.
            var before = node != null && e.GetPosition(node).Y < 7;
            MapTreeEditor.Move(_project.RootPath, moved.Id, target == null ? 0 : before ? target.ParentId : target.Id, before ? target!.Id : null);
            FillMaps();
        });
    }

    // ==== Événements ====

    private MapEvent? EventAtSelection() => MapRenderer.SelectedTile is { } t ? _map?.Events.Values.FirstOrDefault(e => e.X == t.X && e.Y == t.Y) : null;

    private void EditEvent(int eventId)
    {
        if (_project == null || _map == null) return;
        Try(L.T("Événement"), () => OpenEventEditor(EventMapEditor.ReadEvent(_project.RootPath, _map.MapId, eventId), eventId));
    }

    private void NewEvent(int x, int y)
    {
        if (_project == null || _map == null) return;
        var id = EventMapEditor.NextEventId(_project.RootPath, _map.MapId);
        OpenEventEditor(RpgFactory.Event(id, $"EV{id:D3}", x, y), id);
    }

    // Un nouvel événement n'existe sur la carte qu'une fois validé.
    private void OpenEventEditor(RubyObject ev, int eventId)
    {
        var mapId = _map!.MapId;
        new EventEditorWindow(EditingContext(), ev, edited =>
        {
            EventMapEditor.PutEvent(_project!.RootPath, mapId, edited, eventId);
            RefreshMap();
            UpdateCommands();
            Status(L.F($"EV{eventId:D3} mis à jour. Ctrl+S pour enregistrer le projet."));
        }).ShowFor(this);
        MapRenderer.Focus();
        UpdateCommands();
    }

    private void DeleteEvent(MapEvent ev) => Try(L.T("Supprimer un événement"), () =>
    {
        EventMapEditor.DeleteEvent(_project!.RootPath, _map!.MapId, ev.Id);
        RefreshMap();
        Status(L.F($"EV{ev.Id:D3} « {ev.Name} » supprimé. Ctrl+Z pour annuler."));
    });

    private void CopyEvent(MapEvent ev) => Try(L.T("Copier un événement"), () => _eventClipboard = EventMapEditor.ReadEvent(_project!.RootPath, _map!.MapId, ev.Id));

    private void PasteEvent(int x, int y)
    {
        if (_eventClipboard is not { } source || _map == null || _map.Events.Values.Any(e => e.X == x && e.Y == y)) return;
        Try(L.T("Coller un événement"), () =>
        {
            var copy = source.DeepClone();
            copy.Set("x", x);
            copy.Set("y", y);
            var id = EventMapEditor.PutEvent(_project!.RootPath, _map.MapId, copy);
            RefreshMap();
            Status(L.F($"Événement collé : EV{id:D3} en ({x}, {y})."));
        });
    }

    private void SetStartPosition(int x, int y) => Try(L.T("Position de départ"), () =>
    {
        var data = new ProjectDatabase(_project!.RootPath);
        data.System.Set("start_map_id", _map!.MapId);
        data.System.Set("start_x", x);
        data.System.Set("start_y", y);
        data.Commit();
        ShowStartPosition();
        Status(L.F($"Le héros commencera ici : ({x}, {y})."));
    });

    private void ShowEventMenu(int x, int y, MapEvent? ev)
    {
        var menu = new ContextMenu();
        void Item(string header, string gesture, bool enabled, Action action) { var item = new MenuItem { Header = header, InputGestureText = gesture, IsEnabled = enabled }; item.Click += (_, _) => action(); menu.Items.Add(item); }
        if (ev == null) Item(L.T("Nouvel événement…"), L.T("Entrée"), true, () => NewEvent(x, y));
        else Item(L.F($"Modifier EV{ev.Id:D3}…"), L.T("Entrée"), true, () => EditEvent(ev.Id));
        menu.Items.Add(new Separator());
        Item(L.T("Couper"), "Ctrl+X", ev != null, () => { CopyEvent(ev!); DeleteEvent(ev!); });
        Item(L.T("Copier"), "Ctrl+C", ev != null, () => CopyEvent(ev!));
        Item(L.T("Coller"), "Ctrl+V", ev == null && _eventClipboard != null, () => PasteEvent(x, y));
        Item(L.T("Supprimer"), L.T("Suppr"), ev != null, () => DeleteEvent(ev!));
        menu.Items.Add(new Separator());
        Item(L.T("Position de départ du héros"), "", true, () => SetStartPosition(x, y));
        menu.PlacementTarget = MapRenderer;
        menu.IsOpen = true;
    }

    private void ShowTile(int x, int y, short l1, short l2, short l3)
    {
        ShowSelection(L.F($"Case {x}, {y}"), [(L.T("Couche 1"), DescribeTile(l1)), (L.T("Couche 2"), DescribeTile(l2)), (L.T("Couche 3"), DescribeTile(l3))]);
        if (EventAtSelection() is not { } ev) return;
        var title = Form.Text($"EV{ev.Id:D3} · {ev.Name}");
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(0, 18, 0, 8);
        SelectionDetails.Children.Add(title);
        SelectionDetails.Children.Add(Form.Property(L.T("Pages"), ev.PagesCount.ToString()));
        foreach (var row in ev.Pages[0].Commands.Where(c => c.Code != 0).Take(6))
            SelectionDetails.Children.Add(new TextBlock { Text = row.DisplayText, TextWrapping = TextWrapping.Wrap, MaxHeight = 54, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(row.Indent * 12, 6, 0, 0) });
    }

    private static void Fill(Panel panel, params (string Label, string Value)[] rows)
    {
        panel.Children.Clear();
        foreach (var (label, value) in rows) panel.Children.Add(Form.Property(label, value));
    }

    private void ShowSelection(string title, (string Label, string Value)[] rows, string? note = null)
    {
        SelectionTitle.Text = title;
        Fill(SelectionDetails, rows);
        if (note != null) SelectionDetails.Children.Add(Form.Muted(note, new Thickness(0, rows.Length > 0 ? 8 : 0, 0, 0)));
    }

    // ==== Édition ====

    private void Undo_Click(object sender, RoutedEventArgs e) => History(EventMapEditor.Undo, L.T("Action annulée."));
    private void Redo_Click(object sender, RoutedEventArgs e) => History(EventMapEditor.Redo, L.T("Action rétablie."));
    private void History(Func<string, int, bool> step, string message)
    {
        if (_project == null || _map == null) return;
        Try(L.T("Historique"), () => { if (step(_project.RootPath, _map.MapId)) { RefreshMap(); Status(message); } });
    }

    private bool EventsMode => MapRenderer.ActiveLayer == MapCanvas.EventsLayer;
    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (EventsMode) { if (EventAtSelection() is { } ev) CopyEvent(ev); }
        else if (MapRenderer.CopyRegion() is { } region) { _regionClipboard = region; Status(L.F($"Zone copiée : {region.Width} × {region.Height}, trois couches.")); }
    }
    private void Cut_Click(object sender, RoutedEventArgs e) { Copy_Click(sender, e); Delete_Click(sender, e); }
    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        if (EventsMode) { if (MapRenderer.SelectedTile is { } t) PasteEvent(t.X, t.Y); }
        else if (_regionClipboard is { } region) { MapRenderer.BeginPaste(region); Status(L.T("Cliquez à l'endroit où poser la zone (Échap pour abandonner).")); }
    }
    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (EventsMode) { if (EventAtSelection() is { } ev) DeleteEvent(ev); }
        else MapRenderer.ClearRegion();
    }

    private void FileMenu_SubmenuOpened(object sender, RoutedEventArgs e) => UpdateCommands();
    private void EditMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        UndoMenuItem.IsEnabled = UndoButton.IsEnabled;
        RedoMenuItem.IsEnabled = RedoButton.IsEnabled;
        CutMenuItem.IsEnabled = CopyMenuItem.IsEnabled = DeleteMenuItem.IsEnabled = EventsMode ? EventAtSelection() != null : MapRenderer.HasRegion;
        PasteMenuItem.IsEnabled = EventsMode ? _eventClipboard != null : _regionClipboard != null;
    }

    private void SetLayer(int layer)
    {
        MapRenderer.ActiveLayer = layer;
        DrawingTools.Visibility = layer == MapCanvas.EventsLayer ? Visibility.Collapsed : Visibility.Visible;
        foreach (var button in LayerButtons.Children.OfType<RadioButton>()) button.IsChecked = (string)button.Tag == layer.ToString();
        Status(layer == MapCanvas.EventsLayer ? L.T("Événements : double-clic pour créer ou modifier, glisser pour déplacer, clic droit pour le menu.")
            : L.F($"Couche {layer + 1} : clic gauche pour dessiner, clic droit pour prélever une tuile, Maj pour ignorer les raccords d'autotile."));
    }
    private void SetTool(MapTool tool)
    {
        MapRenderer.Tool = tool;
        foreach (var button in ToolButtons.Children.OfType<RadioButton>()) button.IsChecked = (string)button.Tag == tool.ToString();
    }
    private void ChooseDrawingTool() { if (MapRenderer.Tool == MapTool.Select) SetTool(MapTool.Pencil); }
    private void LayerButton_Click(object sender, RoutedEventArgs e) => SetLayer(int.Parse((string)((FrameworkElement)sender).Tag));
    private void LayerMenu_Click(object sender, RoutedEventArgs e) => SetLayer(int.Parse((string)((FrameworkElement)sender).Tag));
    private void ToolButton_Click(object sender, RoutedEventArgs e) => SetTool(Enum.Parse<MapTool>((string)((FrameworkElement)sender).Tag));

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        // Sur certains portables les touches F se tapent avec Alt ou AltGr : même effet que sans, y compris F4, qui sinon fermerait l'éditeur.
        if (_project != null && key is >= Key.F2 and <= Key.F12 && (modifiers is ModifierKeys.Alt or (ModifierKeys.Alt | ModifierKeys.Control))) modifiers = ModifierKeys.None;
        Action? action = (modifiers, key) switch
        {
            (ModifierKeys.Control, Key.S) => () => Save(), (ModifierKeys.Control, Key.O) => () => OpenButton_Click(sender, e), (ModifierKeys.Control, Key.N) => () => NewProject_Click(sender, e),
            (ModifierKeys.Control, Key.OemComma) => () => Preferences_Click(sender, e),
            _ => null
        };
        if (action == null && _project != null)
            action = (modifiers, key) switch
            {
                (ModifierKeys.None, Key.F2) => () => ShowLayers(belowOnly: true), (ModifierKeys.None, Key.F3) => () => ShowLayers(belowOnly: false), (ModifierKeys.None, Key.F4) => () => DimLayers_Click(sender, e),
                (ModifierKeys.None, Key.F5) => () => SetLayer(0), (ModifierKeys.None, Key.F6) => () => SetLayer(1), (ModifierKeys.None, Key.F7) => () => SetLayer(2), (ModifierKeys.None, Key.F8) => () => SetLayer(3),
                (ModifierKeys.None, Key.F9) => () => Database_Click(sender, e), (ModifierKeys.None, Key.F10) => () => Materials_Click(sender, e), (ModifierKeys.None, Key.F11) => () => Scripts_Click(sender, e), (ModifierKeys.None, Key.F12) => () => Playtest_Click(sender, e),
                (ModifierKeys.Control, Key.Z) => () => Undo_Click(sender, e), (ModifierKeys.Control, Key.Y) => () => Redo_Click(sender, e), (ModifierKeys.Control, Key.D0 or Key.NumPad0) => MapRenderer.FitToWindow,
                (ModifierKeys.Control, Key.I) => () => ShowInspector(!UserSettings.Current.ShowInspector),
                (ModifierKeys.Control, Key.Add or Key.OemPlus) => MapRenderer.ZoomIn, (ModifierKeys.Control, Key.Subtract or Key.OemMinus) => MapRenderer.ZoomOut,
                _ => null
            };
        if (action == null && MapRenderer.IsKeyboardFocused)
            action = (Keyboard.Modifiers, key) switch
            {
                (ModifierKeys.Control, Key.C) => () => Copy_Click(sender, e), (ModifierKeys.Control, Key.X) => () => Cut_Click(sender, e), (ModifierKeys.Control, Key.V) => () => Paste_Click(sender, e), (ModifierKeys.None, Key.Delete) => () => Delete_Click(sender, e),
                (ModifierKeys.None, Key.Enter) when EventsMode && MapRenderer.SelectedTile is { } t => () => { if (EventAtSelection() is { } ev) EditEvent(ev.Id); else NewEvent(t.X, t.Y); },
                (ModifierKeys.None, Key.P) when !EventsMode => () => SetTool(MapTool.Pencil), (ModifierKeys.None, Key.R) when !EventsMode => () => SetTool(MapTool.Rectangle), (ModifierKeys.None, Key.E) when !EventsMode => () => SetTool(MapTool.Ellipse),
                (ModifierKeys.None, Key.F) when !EventsMode => () => SetTool(MapTool.Fill), (ModifierKeys.None, Key.S) when !EventsMode => () => SetTool(MapTool.Select),
                _ => null
            };
        if (action == null) return;
        e.Handled = true;
        action();
    }

    // ==== Outils ====

    private void Database_Click(object sender, RoutedEventArgs e) => OpenDatabase(null);
    private void OpenDatabase(string? tab)
    {
        if (_project == null || _resolver == null) return;
        Try(L.T("Base de données"), () => new DatabaseWindow(_project.RootPath, _resolver, _project.DatabaseNames.Maps, DatabaseChanged, tab).ShowFor(this));
    }

    private void DatabaseChanged()
    {
        if (_project == null) return;
        _project.Tilesets = RpgMakerDecoder.DecodeTilesets(ProjectStaging.Read(ProjectStaging.DataPath(_project.RootPath, "Tilesets.rxdata")));
        _project.DatabaseNames = new ProjectDatabase(_project.RootPath).Names(_project.DatabaseNames.Maps);
        ReloadGraphics();
        ShowStartPosition();
        UpdateCommands();
        Status(L.T("Base de données mise à jour. Ctrl+S pour enregistrer le projet."));
    }

    private void ReloadGraphics()
    {
        if (_project == null) return;
        _resolver = new AssetResolver(_project.RootPath, ExplicitRtp);
        if (_map == null) return;
        _map = EventMapEditor.LoadPendingMap(_project.RootPath, _map.MapId, _project.DatabaseNames);
        Palette.SetTileset(Tileset, _resolver);
        MapRenderer.LoadMap(_map, Tileset, _resolver, keepView: true);
        ShowMapProperties();
    }

    private void Materials_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        var window = new MaterialManagerWindow(_project.RootPath, _resolver?.RtpPath);
        window.ShowFor(this);
        if (window.Changed) ReloadGraphics();
    }

    private void Scripts_Click(object sender, RoutedEventArgs e)
    {
        if (_project != null) Try(L.T("Éditeur de scripts"), () => new ScriptEditorWindow(_project.RootPath, UpdateCommands).ShowFor(this));
    }

    private void SoundTest_Click(object sender, RoutedEventArgs e)
    {
        if (_project != null) new AudioFilePickerWindow((string)((MenuItem)sender).Tag, _project.RootPath, rtpPath: _resolver?.RtpPath, testOnly: true) { Owner = this }.ShowDialog();
    }

    private void Playtest_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        // Comme RMXP, le test lit les fichiers du disque : il faut enregistrer d'abord.
        if (EventMapEditor.HasAnyPendingChanges(_project.RootPath))
        {
            if (ModernDialog.Show(this, L.T("Le jeu utilise les fichiers enregistrés. Enregistrer le projet et lancer le test ?"), L.T("Tester le jeu"), MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK || !Save()) return;
        }
        Try(L.T("Tester le jeu"), () => GameLauncher.Playtest(_project.RootPath));
    }

    private void ChangeTitle_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;
        var prompt = new PromptWindow(L.T("Titre du jeu"), L.T("Titre"), _project.ProjectName, L.T("Affiché dans la barre de titre du jeu (Game.ini)."));
        if (!prompt.ShowFor(this)) return;
        Try(L.T("Titre du jeu"), () => { ProjectFactory.SetTitle(_project.RootPath, prompt.Value); _project.ProjectName = prompt.Value; });
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_project != null) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_project.RootPath}\"") { UseShellExecute = true })?.Dispose();
    }

    private void ExportGame_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null || !ConfirmPending(L.T("avant d'exporter le jeu"))) return;
        var dialog = new SaveFileDialog { Title = L.T("Exporter le jeu"), Filter = L.T("Archive ZIP (*.zip)|*.zip"), FileName = $"{string.Concat(_project.ProjectName.Split(Path.GetInvalidFileNameChars()))}.zip" };
        if (dialog.ShowDialog(this) != true) return;
        Try(L.T("Exporter le jeu"), () =>
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try { Status(L.F($"Jeu exporté : {ProjectFactory.Export(_project.RootPath, dialog.FileName)} fichiers dans {Path.GetFileName(dialog.FileName)}. Les joueurs doivent disposer du RTP.")); }
            finally { Mouse.OverrideCursor = null; }
        });
    }

    private void RtpButton_Click(object sender, RoutedEventArgs e)
    {
        var current = _resolver?.RtpPath ?? ExplicitRtp ?? AssetResolver.FindRtpPath(_project?.RootPath ?? "") ?? L.T("non détecté");
        if (ModernDialog.Show(this, L.F($"RTP utilisé :\n{current}\n\nChoisir un autre dossier ?"), L.T("Ressources RTP"), MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
        var dialog = new OpenFolderDialog { Title = L.T("Dossier du RTP (il contient Audio et Graphics)") };
        if (dialog.ShowDialog(this) != true) return;
        UserSettings.Current.RtpPath = dialog.FolderName;
        UserSettings.Current.Save();
        ReloadGraphics();
        UpdateDiagnosticBox();
        ShowRecent();
    }

    // ==== Affichage ====

    private void Preferences_Click(object sender, RoutedEventArgs e)
    {
        var window = new PreferencesWindow();
        if (!window.ShowFor(this)) return;
        var settings = UserSettings.Current;
        settings.Language = window.LanguageCode;
        settings.IsDark = DarkThemeMenuItem.IsChecked = window.IsDark;
        settings.CheckUpdates = window.CheckUpdates;
        settings.WheelZooms = WheelMenuItem.IsChecked = MapRenderer.WheelZooms = window.WheelZooms;
        settings.Save();
        ((App)Application.Current).ApplyTheme(window.IsDark);
        L.Use(window.LanguageCode);
    }

    /// <summary>Réécrit les textes composés dans le code ; ceux du XAML suivent la langue d'eux-mêmes.</summary>
    private void RefreshLanguage()
    {
        ShowRecent();
        CursorCoordsText.Text = TileInfoText.Text = "";
        Status("");
        if (_project != null)
        {
            Try(L.T("Ouverture du projet"), () =>
            {
                var diagnostics = ProjectService.LoadProject(_project.RootPath, ExplicitRtp).Diagnostics;
                _project.Diagnostics.Clear();
                _project.Diagnostics.AddRange(diagnostics);
                RefreshMap();
            });
            PopulateDataFilesTree();
            ShowMapHint();
        }
        UpdateDiagnosticBox();
        UpdateCommands();
    }

    private void DarkThemeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        UserSettings.Current.IsDark = DarkThemeMenuItem.IsChecked;
        UserSettings.Current.Save();
        ((App)Application.Current).ApplyTheme(DarkThemeMenuItem.IsChecked);
    }
    private void WheelMode_Click(object sender, RoutedEventArgs e)
    {
        UserSettings.Current.WheelZooms = MapRenderer.WheelZooms = WheelMenuItem.IsChecked;
        UserSettings.Current.Save();
    }
    private void LayerCheck_Click(object sender, RoutedEventArgs e)
    {
        MapRenderer.ShowTiles = TilesCheck.IsChecked == true;
        MapRenderer.ShowEvents = EventsCheck.IsChecked == true;
        MapRenderer.ShowGrid = GridCheck.IsChecked == true;
    }
    private void BelowLayers_Click(object sender, RoutedEventArgs e) => ShowLayers(belowOnly: true);
    private void AllLayers_Click(object sender, RoutedEventArgs e) => ShowLayers(belowOnly: false);
    private void ShowLayers(bool belowOnly)
    {
        MapRenderer.ShowCurrentAndBelow = BelowMenuItem.IsChecked = belowOnly;
        AllLayersMenuItem.IsChecked = !belowOnly;
        Status(belowOnly && EventsMode ? L.T("Affichage : couche active et inférieures. Les événements sont au-dessus de tout : choisissez une couche pour masquer celles du dessus.") : belowOnly ? L.T("Affichage : couche active et inférieures.") : L.T("Affichage : toutes les couches."));
    }
    private void DimLayers_Click(object sender, RoutedEventArgs e)
    {
        MapRenderer.DimOtherLayers = DimMenuItem.IsChecked = !DimMenuItem.IsChecked;
        Status(DimMenuItem.IsChecked ? L.T("Les autres couches sont assombries.") : L.T("Les autres couches gardent leur luminosité."));
    }
    private void Scale_Click(object sender, RoutedEventArgs e) => MapRenderer.ZoomTo(double.Parse((string)((MenuItem)sender).Tag, System.Globalization.CultureInfo.InvariantCulture), new Point(MapRenderer.ActualWidth / 2, MapRenderer.ActualHeight / 2));
    private void ZoomOutBtn_Click(object sender, RoutedEventArgs e) => MapRenderer.ZoomOut();
    private void ZoomResetBtn_Click(object sender, RoutedEventArgs e) => MapRenderer.ResetZoom();
    private void ZoomInBtn_Click(object sender, RoutedEventArgs e) => MapRenderer.ZoomIn();
    private void ZoomFitBtn_Click(object sender, RoutedEventArgs e) => MapRenderer.FitToWindow();
    private void ExplorerPaneMenu_Click(object sender, RoutedEventArgs e) => SetPaneVisibility((MenuItem)sender, ExplorerColumn, ExplorerSplitter, ref _explorerPaneWidth);
    private void InspectorPaneMenu_Click(object sender, RoutedEventArgs e) => ShowInspector(InspectorMenuItem.IsChecked);
    private void InspectorToggle_Changed(object sender, RoutedEventArgs e) => ShowInspector(InspectorToggle.IsChecked == true);
    private void InspectorClose_Click(object sender, RoutedEventArgs e) => ShowInspector(false);

    /// <summary>L'inspecteur est masqué par défaut ; le choix de l'utilisateur est conservé d'une session à l'autre.</summary>
    private void ShowInspector(bool visible)
    {
        InspectorMenuItem.IsChecked = visible;
        InspectorToggle.IsChecked = visible;
        SetPaneVisibility(InspectorMenuItem, InspectorColumn, InspectorSplitter, ref _inspectorPaneWidth);
        if (UserSettings.Current.ShowInspector == visible) return;
        UserSettings.Current.ShowInspector = visible;
        UserSettings.Current.Save();
    }

    private void DropDown_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu!.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.VerticalOffset = 6;
        button.ContextMenu.IsOpen = true;
    }
    private static void SetPaneVisibility(MenuItem item, ColumnDefinition column, GridSplitter splitter, ref GridLength width)
    {
        if (!item.IsChecked && column.Width.Value > 0) width = column.Width;
        column.Width = item.IsChecked ? width : new GridLength(0);
        splitter.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SyncScrollBars()
    {
        _syncingScroll = true;
        Update(HorizontalMapScroll, MapRenderer.ViewX, MapRenderer.ViewportMapWidth, MapRenderer.MapPixelWidth);
        Update(VerticalMapScroll, MapRenderer.ViewY, MapRenderer.ViewportMapHeight, MapRenderer.MapPixelHeight);
        _syncingScroll = false;
        static void Update(ScrollBar bar, double position, double viewport, double map)
        {
            // La plage inclut la marge tolérée autour de la carte ; la barre s'efface si tout est visible.
            double minimum = Math.Min(0, position), maximum = Math.Max(map - viewport, position);
            bar.IsEnabled = map > viewport;
            bar.Minimum = minimum;
            bar.Maximum = Math.Max(minimum, maximum);
            bar.ViewportSize = viewport;
            bar.LargeChange = viewport * 0.9;
            bar.SmallChange = 64;
            bar.Value = position;
        }
    }
    private void HorizontalMapScroll_Scroll(object sender, ScrollEventArgs e) { if (!_syncingScroll) MapRenderer.ScrollTo(e.NewValue, null); }
    private void VerticalMapScroll_Scroll(object sender, ScrollEventArgs e) { if (!_syncingScroll) MapRenderer.ScrollTo(null, e.NewValue); }

    // ==== Données et diagnostic ====

    private void DataFilesTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem { Tag: string path }) ShowSelection(Path.GetFileName(path), [(L.T("Taille"), L.F($"{new FileInfo(path).Length / 1024.0:N0} Ko"))], L.T("Double-cliquez pour ouvrir l'éditeur correspondant."));
        else if (e.NewValue is TreeViewItem { Tag: TilesetData ts })
            ShowSelection(L.F($"Tileset {ts.Id:D3} : {ts.Name}"), [(L.T("Image"), ts.TilesetName), ("Autotiles", string.Join(", ", ts.AutotileNames.Where(a => !string.IsNullOrEmpty(a))))]);
    }

    private void DataFilesTree_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataFilesTree.SelectedItem is TreeViewItem { Tag: TilesetData }) { OpenDatabase(L.T("Tilesets")); return; }
        if (DataFilesTree.SelectedItem is not TreeViewItem { Tag: string path }) return;
        var name = Path.GetFileNameWithoutExtension(path);
        if (name == "Scripts") { Scripts_Click(sender, e); return; }
        if (name.StartsWith("Map", StringComparison.Ordinal) && int.TryParse(name.AsSpan(3), out var id)) { SelectMap(id); return; }
        var tab = name switch
        {
            "Actors" => L.T("Acteurs"), "Classes" => L.T("Classes"), "Skills" => L.T("Compétences"), "Items" => L.T("Objets"), "Weapons" => L.T("Armes"), "Armors" => L.T("Armures"), "Enemies" => L.T("Ennemis"), "Troops" => L.T("Groupes"),
            "States" => L.T("États"), "Animations" => L.T("Animations"), "Tilesets" => L.T("Tilesets"), "CommonEvents" => L.T("Événements communs"), "System" => L.T("Système"), _ => null
        };
        if (tab != null) OpenDatabase(tab);
    }

    private void PopulateDataFilesTree()
    {
        DataFilesTree.Items.Clear();
        if (_project == null) return;

        var rootItem = new TreeViewItem
        {
            Header = L.F($"{_project.ProjectName} (Racine)"),
            IsExpanded = true,
            FontWeight = FontWeights.SemiBold
        };
        DataFilesTree.Items.Add(rootItem);

        var dataFolder = Path.Combine(_project.RootPath, "Data");
        if (Directory.Exists(dataFolder))
        {
            var dataItem = new TreeViewItem
            {
                Header = "Data",
                IsExpanded = true
            };
            rootItem.Items.Add(dataItem);

            foreach (var file in Directory.EnumerateFiles(dataFolder, "*.rxdata").OrderBy(f => f))
            {
                var fileName = Path.GetFileName(file);
                var fItem = new TreeViewItem
                {
                    Header = $"{fileName}",
                    Tag = file
                };
                dataItem.Items.Add(fItem);
            }
        }

        // Section des Tilesets
        if (_project.Tilesets.Count > 0)
        {
            var tilesetsRoot = new TreeViewItem
            {
                Header = L.F($"Tilesets ({_project.Tilesets.Count})"),
                IsExpanded = false,
                FontWeight = FontWeights.SemiBold
            };
            rootItem.Items.Add(tilesetsRoot);

            foreach (var kvp in _project.Tilesets.OrderBy(k => k.Key))
            {
                var ts = kvp.Value;
                var tItem = new TreeViewItem
                {
                    Header = $"[{ts.Id:D3}] {ts.Name} ({ts.TilesetName})",
                    Tag = ts
                };
                tilesetsRoot.Items.Add(tItem);
            }
        }
    }

    private static string DescribeTile(short tileId)
    {
        if (tileId == 0) return L.T("Vide");
        if (AutotileHelper.IsAutotile(tileId))
        {
            var (slot, pattern) = AutotileHelper.GetAutotileSlotAndPattern(tileId);
            return L.F($"Autotile {slot}, motif {pattern} ({tileId})");
        }
        return L.F($"Tuile {tileId - 384} ({tileId})");
    }

    private void UpdateDiagnosticBox()
    {
        if (_project == null) ProjectDetails.Children.Clear();
        else Fill(ProjectDetails, (L.T("Nom"), _project.ProjectName), (L.T("Version"), _project.DetectedVersion), ("RTP", _project.RtpName ?? L.T("Aucun")), (L.T("Dossier RTP"), _project.RtpPath ?? L.T("Non détecté")));

        var missing = MapRenderer.MissingAssets.Count;
        var messages = (_project?.Diagnostics ?? []).Concat(MapRenderer.MissingAssets.Select(asset => L.F($"Image manquante : {asset}")));
        DiagnosticBox.Text = string.Join("\n\n", messages) is { Length: > 0 } text ? text : L.T("Aucun problème détecté.");
        // L'inspecteur peut être masqué : une pastille sur son bouton signale les images manquantes.
        DiagnosticTab.Header = missing > 0 ? L.F($"Diagnostic ({missing})") : L.T("Diagnostic");
        InspectorAlert.Visibility = missing > 0 ? Visibility.Visible : Visibility.Collapsed;
        InspectorToggle.ToolTip = missing > 0 ? L.F($"{missing} image(s) manquante(s) : voir l'inspecteur (Ctrl+I)") : L.T("Afficher ou masquer l'inspecteur (Ctrl+I)");
    }

    private void AuditReportButton_Click(object sender, RoutedEventArgs e)
    {
        if (_project == null) return;

        var saveDialog = new SaveFileDialog
        {
            Title = L.T("Exporter le rapport d'audit"),
            Filter = L.T("Rapport Markdown (*.md)|*.md|Fichier texte (*.txt)|*.txt"),
            FileName = "rpg-maker-xp-audit.md",
            AddExtension = true
        };

        if (saveDialog.ShowDialog(this) != true) return;

        try
        {
            var sb = new StringBuilder();
            sb.AppendLine(L.T("# RMXP Plus — Rapport d'audit de projet"));
            sb.AppendLine();
            sb.AppendLine(L.F($"- Nom du projet : **{_project.ProjectName}**"));
            sb.AppendLine(L.F($"- Racine : `{_project.RootPath}`"));
            sb.AppendLine(L.F($"- Version détectée : **{_project.DetectedVersion}**"));
            sb.AppendLine(L.F($"- RTP configuré : `{_project.RtpName}` ({_project.RtpPath ?? L.T("Non résolu")})"));
            sb.AppendLine(L.F($"- Nombre de cartes : **{_project.Maps.Count}**"));
            sb.AppendLine(L.F($"- Nombre de tilesets : **{_project.Tilesets.Count}**"));
            sb.AppendLine();
            sb.AppendLine(L.T("## Cartes répertoriées"));
            sb.AppendLine(L.T("| ID | Nom | Parent ID | Ordre | Décodage |"));
            sb.AppendLine("|---:|---|---:|---:|---|");
            foreach (var m in _project.Maps)
            {
                sb.AppendLine($"| {m.Id} | `{m.Name}` | {m.ParentId} | {m.Order} | {L.T("Valide")} |");
            }
            sb.AppendLine();
            sb.AppendLine(L.T("## Diagnostics"));
            foreach (var d in _project.Diagnostics)
            {
                sb.AppendLine($"- {d}");
            }

            File.WriteAllText(saveDialog.FileName, sb.ToString(), new UTF8Encoding(false));
            StatusText.Text = L.F($"Rapport d'audit exporté avec succès dans : {saveDialog.FileName}");
            ModernDialog.Show(this, L.T("Le rapport d'audit a été exporté avec succès."), L.T("Export terminé"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, L.F($"Erreur lors de l'export du rapport :\n{ex.Message}"), L.T("Erreur d'export"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
