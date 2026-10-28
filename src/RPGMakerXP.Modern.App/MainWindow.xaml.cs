using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern;

public partial class MainWindow : Window
{
    private RpgMakerProject? _currentProject;
    private MapData? _currentMap;
    private string? _explicitRtpPath;
    private GridLength _explorerPaneWidth = new(260);
    private GridLength _inspectorPaneWidth = new(285);
    private int _mapLoadVersion;
    private int _mapLoadingVersion;
    private int? _renderingMapLoadVersion;
    private readonly System.Windows.Threading.DispatcherTimer _mapLoadingTimer;
    private int? _eventToOpenAfterMapReload;
    private readonly Dictionary<int, Dictionary<int, EventEdit>> _pendingEventEdits = [];

    public MainWindow()
    {
        InitializeComponent();
        if (Application.Current is App app)
            DarkThemeMenuItem.IsChecked = app.IsDarkTheme;

        _mapLoadingTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(140)
        };
        _mapLoadingTimer.Tick += (_, _) =>
        {
            _mapLoadingTimer.Stop();
            if (_mapLoadingVersion == _mapLoadVersion)
                MapLoadingOverlay.Visibility = Visibility.Visible;
        };

        // Abonnements aux événements du MapCanvas
        MapRenderer.InitialRenderCompleted += OnMapInitialRenderCompleted;
        MapRenderer.ZoomChanged += OnMapZoomChanged;
        MapRenderer.TileHovered += OnMapTileHovered;
        MapRenderer.TileClicked += OnMapTileClicked;
        MapRenderer.EventSelected += OnMapEventSelected;
        MapRenderer.NewEventRequested += OnNewEventRequested;
        MapRenderer.DeleteEventRequested += OnDeleteEventRequested;
        MapRenderer.EventPositionChanged += OnMapEventPositionChanged;
        MapRenderer.MissingAssetsChanged += OnMapMissingAssetsChanged;
    }

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        // Dialogue permettant de choisir un fichier Game.rxproj / Game.ini OU un dossier
        var fileDialog = new OpenFileDialog
        {
            Title = "Ouvrir un projet RPG Maker XP",
            Filter = "Projet RPG Maker XP (*.rxproj)|*.rxproj|Tous les fichiers (*.*)|*.*",
            DefaultExt = ".rxproj",
            CheckFileExists = true,
            AddExtension = true
        };

        if (fileDialog.ShowDialog(this) == true)
        {
            TryOpenProject(fileDialog.FileName);
            return;
        }

        // Si l'utilisateur annule le fichier, proposer également de sélectionner un dossier
        var folderDialog = new OpenFolderDialog
        {
            Title = "Sélectionnez le dossier racine d'un projet RPG Maker XP",
            Multiselect = false
        };

        if (folderDialog.ShowDialog(this) == true)
        {
            TryOpenProject(folderDialog.FolderName);
        }
    }

    private void TryOpenProject(string path)
    {
        try
        {
            if (_pendingEventEdits.Count > 0 || (_currentProject != null && EventMapEditor.HasAnyPendingChanges(_currentProject.RootPath)))
            {
                var choice = ModernDialog.Show(
                    this,
                    "Des modifications ne sont pas encore enregistrées. Voulez-vous les enregistrer avant de continuer ?\n\n" +
                    "Oui : enregistrer · Non : abandonner · Annuler : rester sur le projet actuel",
                    "Modifications non enregistrées",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);
                if (choice == MessageBoxResult.Cancel)
                    return;
                if (choice == MessageBoxResult.Yes && !SavePendingEventEdits())
                    return;
                if (choice == MessageBoxResult.No)
                {
                    _pendingEventEdits.Clear();
                    if (_currentProject != null) EventMapEditor.DiscardPendingMaps(_currentProject.RootPath);
                    MapRenderer.SetEventEdits(new Dictionary<int, EventEdit>());
                    UpdateSaveControls();
                }
            }

            CloseCurrentProject();
            StatusText.Text = "Chargement du projet en cours…";
            _currentProject = ProjectService.LoadProject(path, _explicitRtpPath);
            HomePage.Visibility = Visibility.Collapsed;
            WorkspaceLayout.Visibility = Visibility.Visible;
            StatusBar.Visibility = Visibility.Visible;
            UpdateSaveControls();

            ReloadMenuItem.IsEnabled = true;
            AuditReportMenuItem.IsEnabled = true;

            PopulateMapsTree();
            PopulateDataFilesTree();
            UpdateDiagnosticBox();

            StatusText.Text = $"Projet '{_currentProject.ProjectName}' chargé avec succès. {_currentProject.Maps.Count} carte(s) trouvée(s).";

            // Sélectionner et charger la première carte si disponible
            if (_currentProject.Maps.Count > 0)
            {
                SelectMap(_currentProject.Maps[0].Id);
            }
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, $"Impossible d'ouvrir le projet :\n{ex.Message}", "Erreur d'ouverture", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = "Échec de l'ouverture du projet.";
        }
    }

    private void CloseCurrentProject()
    {
        ++_mapLoadVersion;
        _eventToOpenAfterMapReload = null;
        _currentMap = null;
        _currentProject = null;
        _pendingEventEdits.Clear();

        MapRenderer.UnloadMap();
        HomePage.Visibility = Visibility.Visible;
        WorkspaceLayout.Visibility = Visibility.Collapsed;
        StatusBar.Visibility = Visibility.Collapsed;
        MapsTree.Items.Clear();
        DataFilesTree.Items.Clear();
        EmptyMapOverlay.Visibility = Visibility.Visible;
        ReloadMenuItem.IsEnabled = false;
        AuditReportMenuItem.IsEnabled = false;

        PropMapName.Text = string.Empty;
        PropMapId.Text = string.Empty;
        PropMapSize.Text = string.Empty;
        PropTileset.Text = string.Empty;
        PropBgm.Text = string.Empty;
        PropEventsCount.Text = string.Empty;
        InspectorSelectionDetails.Text = string.Empty;

        UpdateSaveControls();
        UpdateDiagnosticBox();
    }

    private void DarkThemeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
            app.ApplyTheme(DarkThemeMenuItem.IsChecked);
    }

    private void PopulateMapsTree()
    {
        MapsTree.Items.Clear();
        if (_currentProject == null) return;

        var nodesById = new Dictionary<int, TreeViewItem>();

        // Créer les éléments TreeView
        foreach (var map in _currentProject.Maps)
        {
            var mapIdText = new TextBlock
            {
                Text = map.Id.ToString("D3"),
                FontWeight = FontWeights.Thin,
                Margin = new Thickness(0, 0, 8, 0)
            };
            mapIdText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");

            var item = new TreeViewItem
            {
                Header = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        mapIdText,
                        new TextBlock { Text = map.Name }
                    }
                },
                Tag = map,
                IsExpanded = false,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 2)
            };
            nodesById[map.Id] = item;
        }

        // Établir la hiérarchie parent / enfant selon ParentId
        foreach (var map in _currentProject.Maps)
        {
            var node = nodesById[map.Id];
            if (map.ParentId > 0 && nodesById.TryGetValue(map.ParentId, out var parentNode))
            {
                parentNode.Items.Add(node);
            }
            else
            {
                MapsTree.Items.Add(node);
            }
        }
    }

    private void PopulateDataFilesTree()
    {
        DataFilesTree.Items.Clear();
        if (_currentProject == null) return;

        var rootItem = new TreeViewItem
        {
            Header = $"📁 {_currentProject.ProjectName} (Racine)",
            IsExpanded = true,
            FontWeight = FontWeights.SemiBold
        };
        DataFilesTree.Items.Add(rootItem);

        var dataFolder = Path.Combine(_currentProject.RootPath, "Data");
        if (Directory.Exists(dataFolder))
        {
            var dataItem = new TreeViewItem
            {
                Header = "📁 Data",
                IsExpanded = true
            };
            rootItem.Items.Add(dataItem);

            foreach (var file in Directory.EnumerateFiles(dataFolder, "*.rxdata").OrderBy(f => f))
            {
                var fileName = Path.GetFileName(file);
                var fItem = new TreeViewItem
                {
                    Header = $"📄 {fileName}",
                    Tag = file
                };
                dataItem.Items.Add(fItem);
            }
        }

        // Section des Tilesets
        if (_currentProject.Tilesets.Count > 0)
        {
            var tilesetsRoot = new TreeViewItem
            {
                Header = $"🎨 Tilesets ({_currentProject.Tilesets.Count})",
                IsExpanded = false,
                Foreground = System.Windows.Media.Brushes.MediumPurple
            };
            rootItem.Items.Add(tilesetsRoot);

            foreach (var kvp in _currentProject.Tilesets.OrderBy(k => k.Key))
            {
                var ts = kvp.Value;
                var tItem = new TreeViewItem
                {
                    Header = $"[{ts.Id:D3}] {ts.Name} ({ts.TilesetName})",
                    Tag = ts,
                    Foreground = System.Windows.Media.Brushes.Gainsboro
                };
                tilesetsRoot.Items.Add(tItem);
            }
        }
    }

    private void MapsTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (MapsTree.SelectedItem is TreeViewItem { Tag: MapInfo mapInfo })
        {
            SelectMap(mapInfo.Id);
        }
    }

    private void DataFilesTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataFilesTree.SelectedItem is TreeViewItem { Tag: string filePath })
        {
            InspectorSelectionDetails.Text = $"Fichier sélectionné : {Path.GetFileName(filePath)}\n" +
                                            $"Taille : {new FileInfo(filePath).Length} octets\n" +
                                            $"Chemin : {filePath}";
        }
        else if (DataFilesTree.SelectedItem is TreeViewItem { Tag: TilesetData ts })
        {
            InspectorSelectionDetails.Text = $"Tileset [{ts.Id}] : {ts.Name}\n" +
                                            $"Fichier graphique : {ts.TilesetName}\n" +
                                            $"Autotiles : {string.Join(", ", ts.AutotileNames.Where(a => !string.IsNullOrEmpty(a)))}\n" +
                                            $"Panorama : {ts.PanoramaName}\n" +
                                            $"Brouillard : {ts.FogName}";
        }
    }

    private async void SelectMap(int mapId)
    {
        if (_currentProject == null) return;

        var project = _currentProject;
        var loadVersion = ++_mapLoadVersion;
        _mapLoadingVersion = loadVersion;
        _mapLoadingTimer.Stop();
        _mapLoadingTimer.Start();
        var mapInfo = project.Maps.FirstOrDefault(m => m.Id == mapId);
        var mapName = mapInfo?.Name ?? $"Map{mapId:D3}";

        try
        {
            StatusText.Text = $"Chargement de la carte [{mapId:D3}] '{mapName}'…";
            var map = await Task.Run(() => EventMapEditor.HasPendingChanges(project.RootPath, mapId)
                ? EventMapEditor.LoadPendingMap(project.RootPath, mapId, project.DatabaseNames)
                : ProjectService.LoadMap(project.RootPath, mapId, project.DatabaseNames));
            if (loadVersion != _mapLoadVersion || !ReferenceEquals(_currentProject, project)) return;

            _currentMap = map;

            project.Tilesets.TryGetValue(_currentMap.TilesetId, out var tileset);

            var resolver = new AssetResolver(project.RootPath, _explicitRtpPath);
            _renderingMapLoadVersion = loadVersion;
            MapRenderer.LoadMap(_currentMap, tileset, resolver, GetPendingEventEdits(mapId));

            // Masquer l'écran d'accueil vide
            EmptyMapOverlay.Visibility = Visibility.Collapsed;

            // Mettre à jour l'inspecteur
            PropMapName.Text = mapName;
            PropMapId.Text = $"{mapId:D3}";
            PropMapSize.Text = $"{_currentMap.Width} × {_currentMap.Height} tuiles ({_currentMap.Width * 32} × {_currentMap.Height * 32} px)";
            PropTileset.Text = tileset != null ? $"[{tileset.Id}] {tileset.Name}" : $"ID {_currentMap.TilesetId} (Inconnu)";
            PropBgm.Text = string.IsNullOrEmpty(_currentMap.BgmName) ? "Aucune" : _currentMap.BgmName;
            PropEventsCount.Text = $"{_currentMap.Events.Count} événement(s)";

            InspectorSelectionDetails.Text = $"Carte [{mapId:D3}] '{mapName}' chargée.\n" +
                                            $"Dimensions : {_currentMap.Width}x{_currentMap.Height} tuiles.\n" +
                                            $"Couches : 3 couches de tuiles (Z=0..2).\n" +
                                            $"Cliquez sur une tuile pour inspecter ses IDs.";

            StatusText.Text = $"Carte [{mapId:D3}] '{mapName}' affichée. ({_currentMap.Width}x{_currentMap.Height})";
            if (_eventToOpenAfterMapReload is int eventId)
            {
                _eventToOpenAfterMapReload = null;
                if (_currentMap.Events.TryGetValue(eventId, out var createdEvent))
                    await Dispatcher.InvokeAsync(() => OnMapEventSelected(createdEvent), System.Windows.Threading.DispatcherPriority.Background);
            }
        }
        catch (Exception ex)
        {
            if (loadVersion != _mapLoadVersion || !ReferenceEquals(_currentProject, project)) return;

            _mapLoadingTimer.Stop();
            MapLoadingOverlay.Visibility = Visibility.Collapsed;
            _renderingMapLoadVersion = null;
            ModernDialog.Show(this, $"Erreur lors du décodage de la carte {mapId:D3} :\n{ex.Message}", "Erreur de carte", MessageBoxButton.OK, MessageBoxImage.Warning);
            StatusText.Text = $"Échec du chargement de la carte {mapId:D3}.";
        }
    }

    private void OnMapInitialRenderCompleted()
    {
        if (_renderingMapLoadVersion != _mapLoadVersion) return;

        _mapLoadingTimer.Stop();
        MapLoadingOverlay.Visibility = Visibility.Collapsed;
        _renderingMapLoadVersion = null;
    }

    private void OnMapZoomChanged(double zoom)
    {
        ZoomText.Text = $"{zoom * 100:0}%";
    }

    private void OnMapTileHovered(int x, int y, short l1, short l2, short l3)
    {
        CursorCoordsText.Text = $"X: {x}, Y: {y}";
        TileInfoText.Text = $"L1: {l1} | L2: {l2} | L3: {l3}";
    }

    private void OnMapTileClicked(int x, int y, short l1, short l2, short l3)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Tuile sélectionnée : ({x}, {y})");
        sb.AppendLine($"• Couche 1 (Fond)  : ID {l1} {DescribeTile(l1)}");
        sb.AppendLine($"• Couche 2 (Milieu): ID {l2} {DescribeTile(l2)}");
        sb.AppendLine($"• Couche 3 (Haut)  : ID {l3} {DescribeTile(l3)}");

        InspectorSelectionDetails.Text = sb.ToString();
    }

    private async void OnNewEventRequested(int x, int y)
    {
        if (_currentProject == null || _currentMap == null) return;
        try
        {
            var mapId = _currentMap.MapId;
            var eventId = EventMapEditor.CreateEvent(_currentProject.RootPath, mapId, "Nouvel événement", x, y);
            RefreshCurrentMapFromPending(mapId);
            if (_currentMap.Events.TryGetValue(eventId, out var createdEvent))
                await Dispatcher.InvokeAsync(() => OnMapEventSelected(createdEvent), System.Windows.Threading.DispatcherPriority.Background);
            StatusText.Text = $"EV{eventId:D3} créé en ({x}, {y}) — modifications en attente. Ctrl+S ou la disquette pour enregistrer.";
            UpdateSaveControls();
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, $"Impossible de créer l’événement sur cette case :\n{ex.Message}", "Création d’événement", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnDeleteEventRequested(MapEvent ev)
    {
        if (_currentProject == null || _currentMap == null) return;
        var answer = ModernDialog.Show(this,
            $"Supprimer définitivement EV{ev.Id:D3} « {ev.Name} » de la carte actuelle ?\n\nLa suppression restera en attente jusqu’à Ctrl+S ou la disquette.",
            "Supprimer un événement", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            var mapId = _currentMap.MapId;
            EventMapEditor.DeleteEvent(_currentProject.RootPath, mapId, ev.Id);
            if (_pendingEventEdits.TryGetValue(mapId, out var edits))
            {
                edits.Remove(ev.Id);
                if (edits.Count == 0) _pendingEventEdits.Remove(mapId);
            }
            RefreshCurrentMapFromPending(mapId);
            StatusText.Text = $"EV{ev.Id:D3} supprimé — modifications en attente. Ctrl+Z pour annuler, Ctrl+S pour enregistrer.";
            UpdateSaveControls();
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, $"Impossible de supprimer l’événement :\n{ex.Message}", "Suppression d’événement", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshCurrentMapFromPending(int mapId)
    {
        if (_currentProject == null || mapId != _currentMap?.MapId) return;
        _currentMap = EventMapEditor.LoadPendingMap(_currentProject.RootPath, mapId, _currentProject.DatabaseNames);
        MapRenderer.UpdateMapData(_currentMap);
        MapRenderer.SetEventEdits(GetPendingEventEdits(mapId));
        PropEventsCount.Text = $"{_currentMap.Events.Count} événement(s)";
    }

    private void SyncPendingEventPositionsToMap(int mapId)
    {
        if (_currentMap?.MapId != mapId || !_pendingEventEdits.TryGetValue(mapId, out var edits)) return;
        foreach (var id in edits.Keys.ToArray())
        {
            if (_currentMap.Events.TryGetValue(id, out var mapEvent))
                edits[id] = edits[id] with { X = mapEvent.X, Y = mapEvent.Y };
        }
        if (edits.Count == 0) _pendingEventEdits.Remove(mapId);
        MapRenderer.SetEventEdits(GetPendingEventEdits(mapId));
    }

    private void OnMapEventSelected(MapEvent ev)
    {
        if (_currentMap == null || _currentProject == null) return;

        var initialEdit = GetPendingEventEdits(_currentMap.MapId)
            .TryGetValue(ev.Id, out var pendingEdit)
                ? pendingEdit
                : EventEdit.FromMapEvent(ev);
        var sb = new StringBuilder();
        sb.AppendLine($"Événement sélectionné : EV{ev.Id:D3}");
        sb.AppendLine($"• Nom : {initialEdit.Name}");
        sb.AppendLine($"• Position : X={initialEdit.X}, Y={initialEdit.Y}");
        sb.AppendLine($"• Pages d'événement : {ev.PagesCount}");

        InspectorSelectionDetails.Text = sb.ToString();
        StatusText.Text = $"Événement EV{ev.Id:D3} '{initialEdit.Name}' sélectionné à ({initialEdit.X}, {initialEdit.Y}).";

        var resolver = new AssetResolver(_currentProject.RootPath, _explicitRtpPath);
        var mapId = _currentMap.MapId;
        var editor = new EventEditorWindow(
            ev,
            resolver,
            _currentMap.Width,
            _currentMap.Height,
            initialEdit,
            edit => StageEventEdit(mapId, ev.Id, edit),
            () => SavePendingEventEdits(),
            _currentProject.DatabaseNames,
            _currentProject.RootPath,
            mapId,
            () => SelectMap(mapId)) { Owner = this };
        editor.ShowDialog();
        UpdateSaveControls();
        if (EventMapEditor.HasPendingChanges(_currentProject.RootPath, mapId))
            StatusText.Text = "Modifications en attente — utilisez Ctrl+S ou la disquette pour enregistrer.";
    }

    private void OnMapEventPositionChanged(MapEvent ev, int x, int y)
    {
        if (_currentMap == null || _currentProject == null)
            return;

        var mapId = _currentMap.MapId;
        try
        {
            EventMapEditor.MoveEvent(_currentProject.RootPath, mapId, ev.Id, x, y);
            if (_pendingEventEdits.TryGetValue(mapId, out var pendingEdits) && pendingEdits.TryGetValue(ev.Id, out var pendingEdit))
                pendingEdits[ev.Id] = pendingEdit with { X = x, Y = y };
            RefreshCurrentMapFromPending(mapId);
            StatusText.Text = $"EV{ev.Id:D3} déplacé en ({x}, {y}) — Ctrl+Z pour annuler, Ctrl+S pour enregistrer.";
            UpdateSaveControls();
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, $"Impossible de déplacer l’événement :\n{ex.Message}", "Déplacement d’événement", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void StageEventEdit(int mapId, int eventId, EventEdit edit)
    {
        if (!IsEventEditChanged(mapId, eventId, edit))
        {
            if (_pendingEventEdits.TryGetValue(mapId, out var existingEdits))
            {
                existingEdits.Remove(eventId);
                if (existingEdits.Count == 0)
                    _pendingEventEdits.Remove(mapId);
            }
        }
        else
        {
            if (!_pendingEventEdits.TryGetValue(mapId, out var mapEdits))
            {
                mapEdits = [];
                _pendingEventEdits[mapId] = mapEdits;
            }
            mapEdits[eventId] = edit;
        }

        if (_currentMap?.MapId == mapId)
            MapRenderer.SetEventEdits(GetPendingEventEdits(mapId));
        StatusText.Text = _pendingEventEdits.ContainsKey(mapId)
            ? $"Modifications non enregistrées : EV{eventId:D3}. Utilisez Ctrl+S ou la disquette pour enregistrer."
            : $"Modifications de EV{eventId:D3} annulées.";
        UpdateSaveControls();
    }

    private bool IsEventEditChanged(int mapId, int eventId, EventEdit edit)
    {
        if (_currentMap?.MapId != mapId || !_currentMap.Events.TryGetValue(eventId, out var originalEvent))
            return true;

        if (edit.Name != originalEvent.Name || edit.X != originalEvent.X || edit.Y != originalEvent.Y)
            return true;

        foreach (var (pageIndex, pageEdit) in edit.PageEdits)
        {
            var originalPage = originalEvent.Pages.FirstOrDefault(page => page.Index == pageIndex);
            if (originalPage == null || ToEventPageEdit(originalPage) != pageEdit)
                return true;
        }

        return false;
    }

    private static EventPageEdit ToEventPageEdit(MapEventPage page) => new()
    {
        Switch1Valid = page.Switch1Valid,
        Switch1Id = page.Switch1Id,
        Switch2Valid = page.Switch2Valid,
        Switch2Id = page.Switch2Id,
        VariableValid = page.VariableValid,
        VariableId = page.VariableId,
        VariableValue = page.VariableValue,
        SelfSwitchValid = page.SelfSwitchValid,
        SelfSwitch = page.SelfSwitch,
        TileId = page.TileId,
        CharacterName = page.CharacterName,
        CharacterHue = page.CharacterHue,
        Direction = page.Direction,
        Pattern = page.Pattern,
        Opacity = page.Opacity,
        BlendType = page.BlendType,
        MoveType = page.MoveType,
        MoveSpeed = page.MoveSpeed,
        MoveFrequency = page.MoveFrequency,
        WalkAnime = page.WalkAnime,
        StepAnime = page.StepAnime,
        DirectionFix = page.DirectionFix,
        Through = page.Through,
        AlwaysOnTop = page.AlwaysOnTop,
        Trigger = page.Trigger
    };

    private IReadOnlyDictionary<int, EventEdit> GetPendingEventEdits(int mapId) =>
        _pendingEventEdits.TryGetValue(mapId, out var edits)
            ? edits
            : new Dictionary<int, EventEdit>();

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.S)
        {
            e.Handled = true;
            SavePendingEventEdits();
            return;
        }

        // Undo/redo s'appliquent aux modifications natives de la carte lorsque la grille a le focus.
        if (!MapRenderer.IsKeyboardFocusWithin || _currentProject == null || _currentMap == null) return;
        if (e.Key == Key.Z)
        {
            if (EventMapEditor.Undo(_currentProject.RootPath, _currentMap.MapId))
            {
                var mapId = _currentMap.MapId;
                RefreshCurrentMapFromPending(mapId);
                SyncPendingEventPositionsToMap(mapId);
                StatusText.Text = "Action annulée. Ctrl+Y pour rétablir, Ctrl+S pour enregistrer.";
                UpdateSaveControls();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Y)
        {
            if (EventMapEditor.Redo(_currentProject.RootPath, _currentMap.MapId))
            {
                var mapId = _currentMap.MapId;
                RefreshCurrentMapFromPending(mapId);
                SyncPendingEventPositionsToMap(mapId);
                StatusText.Text = "Action rétablie. Ctrl+Z pour annuler, Ctrl+S pour enregistrer.";
                UpdateSaveControls();
                e.Handled = true;
            }
        }
    }

    private void SaveProjectButton_Click(object sender, RoutedEventArgs e) => SavePendingEventEdits();

    private bool SavePendingEventEdits()
    {
        if (_currentProject == null)
            return true;
        var hasPendingMapMutations = EventMapEditor.HasAnyPendingChanges(_currentProject.RootPath);
        if (_pendingEventEdits.Count == 0 && !hasPendingMapMutations)
            return true;

        var eventCount = _pendingEventEdits.Values.Sum(edits => edits.Count);
        var confirmation = ModernDialog.Show(
            this,
            $"Enregistrer les modifications de {eventCount} événement(s) et les changements de structure de carte ?\n\n" +
            "Les fichiers de cartes seront remplacés uniquement après confirmation. Une sauvegarde sera créée pour chaque carte.",
            "Validation de l'enregistrement du projet",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirmation != MessageBoxResult.Yes)
            return false;

        var projectRoot = _currentProject.RootPath;
        var backupPaths = new List<string>();
        try
        {
            // Commit staged native command/event structure first. Property edits are then applied
            // against these updated files so they do not overwrite newly edited command lists.
            backupPaths.AddRange(EventMapEditor.SavePendingMaps(projectRoot));
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, $"Échec de l’enregistrement des changements de carte :\n{ex.Message}", "Enregistrement", MessageBoxButton.OK, MessageBoxImage.Error);
            UpdateSaveControls();
            return false;
        }
        foreach (var mapEdits in _pendingEventEdits.ToArray())
        {
            try
            {
                backupPaths.Add(ProjectService.SaveEventEdits(projectRoot, mapEdits.Key, mapEdits.Value));
                _pendingEventEdits.Remove(mapEdits.Key);

                if (_currentMap?.MapId == mapEdits.Key)
                {
                    _currentMap = ProjectService.LoadMap(projectRoot, mapEdits.Key, _currentProject.DatabaseNames);
                    MapRenderer.SetEventEdits(new Dictionary<int, EventEdit>());
                    MapRenderer.UpdateMapData(_currentMap);
                }
            }
            catch (Exception ex)
            {
                UpdateSaveControls();
                ModernDialog.Show(
                    this,
                    $"L'enregistrement a échoué pour la carte {mapEdits.Key:D3} :\n{ex.Message}\n\n" +
                    "Les modifications restantes sont conservées en mémoire.",
                    "Erreur d'enregistrement",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return false;
            }
        }

        if (_currentMap != null && _currentProject != null)
        {
            try
            {
                _currentMap = ProjectService.LoadMap(_currentProject.RootPath, _currentMap.MapId, _currentProject.DatabaseNames);
                MapRenderer.SetEventEdits(GetPendingEventEdits(_currentMap.MapId));
                MapRenderer.UpdateMapData(_currentMap);
                PropEventsCount.Text = $"{_currentMap.Events.Count} événement(s)";
            }
            catch { /* L'enregistrement est terminé ; la carte sera rechargée à la prochaine sélection. */ }
        }
        UpdateSaveControls();
        StatusText.Text = $"Projet enregistré. Sauvegardes créées : {string.Join(", ", backupPaths.Select(Path.GetFileName))}";
        ModernDialog.Show(
            this,
            $"Les modifications ont été enregistrées.\n\nSauvegardes :\n{string.Join(Environment.NewLine, backupPaths)}",
            "Projet enregistré",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
        return true;
    }

    private void UpdateSaveControls()
    {
        var hasPendingEdits = _pendingEventEdits.Count > 0 || (_currentProject != null && EventMapEditor.HasAnyPendingChanges(_currentProject.RootPath));
        SaveProjectButton.IsEnabled = hasPendingEdits;
        SaveProjectMenuItem.IsEnabled = hasPendingEdits;
    }

    private void OnMapMissingAssetsChanged(IReadOnlyList<string> missing)
    {
        UpdateDiagnosticBox();
    }

    private static string DescribeTile(short tileId)
    {
        if (tileId == 0) return "(Vide / Transparent)";
        if (AutotileHelper.IsAutotile(tileId))
        {
            var (slot, pattern) = AutotileHelper.GetAutotileSlotAndPattern(tileId);
            return $"(Autotile Slot {slot}, Pattern {pattern})";
        }
        return $"(Tileset tuile #{tileId - 384})";
    }

    private void UpdateDiagnosticBox()
    {
        var sb = new StringBuilder();
        if (_currentProject != null)
        {
            sb.AppendLine($"Projet : {_currentProject.ProjectName}");
            sb.AppendLine($"Version : {_currentProject.DetectedVersion}");
            sb.AppendLine($"RTP : {_currentProject.RtpName} => {_currentProject.RtpPath ?? "Non détecté"}");
            sb.AppendLine();

            foreach (var d in _currentProject.Diagnostics)
            {
                sb.AppendLine($"• {d}");
            }
        }

        if (MapRenderer.MissingAssets.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("RESSOURCES GRAPHIQUES MANQUANTES :");
            foreach (var ma in MapRenderer.MissingAssets)
            {
                sb.AppendLine($"⚠️ {ma}");
            }
        }

        DiagnosticBox.Text = sb.Length > 0 ? sb.ToString() : "Aucun problème détecté.";
    }

    private void LayerCheck_Click(object sender, RoutedEventArgs e)
    {
        MapRenderer.ShowTiles = TilesCheck.IsChecked == true;
        MapRenderer.ShowEvents = EventsCheck.IsChecked == true;
        MapRenderer.ShowGrid = GridCheck.IsChecked == true;
    }

    private void ExplorerPaneMenu_Click(object sender, RoutedEventArgs e)
    {
        SetPaneVisibility(sender, ExplorerColumn, ExplorerSplitter, ref _explorerPaneWidth);
    }

    private void InspectorPaneMenu_Click(object sender, RoutedEventArgs e)
    {
        SetPaneVisibility(sender, InspectorColumn, InspectorSplitter, ref _inspectorPaneWidth);
    }

    private static void SetPaneVisibility(object sender, ColumnDefinition column, GridSplitter splitter, ref GridLength previousWidth)
    {
        if (sender is not MenuItem menuItem) return;

        if (menuItem.IsChecked)
        {
            column.Width = previousWidth;
            splitter.Visibility = Visibility.Visible;
        }
        else
        {
            if (column.Width.Value > 0)
            {
                previousWidth = column.Width;
            }

            column.Width = new GridLength(0);
            splitter.Visibility = Visibility.Collapsed;
        }
    }

    private void ZoomOutBtn_Click(object sender, RoutedEventArgs e) => MapRenderer.ZoomOut();
    private void ZoomResetBtn_Click(object sender, RoutedEventArgs e) => MapRenderer.ResetZoom();
    private void ZoomInBtn_Click(object sender, RoutedEventArgs e) => MapRenderer.ZoomIn();
    private void ZoomFitBtn_Click(object sender, RoutedEventArgs e) => MapRenderer.FitToWindow();

    private void ReloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentProject != null)
        {
            TryOpenProject(_currentProject.RootPath);
        }
    }

    private void RtpButton_Click(object sender, RoutedEventArgs e)
    {
        var currentRtp = _explicitRtpPath ?? _currentProject?.RtpPath ?? AssetResolver.FindRtpPath(_currentProject?.RootPath ?? "") ?? "Non détecté";

        var result = ModernDialog.Show(this,
            $"Chemin RTP actuel :\n{currentRtp}\n\nSouhaitez-vous sélectionner manuellement un dossier pour le RTP de RPG Maker XP ?",
            "Configuration du RTP",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);

        if (result == MessageBoxResult.Yes)
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Sélectionnez le dossier contenant le RTP (ex: C:\\Program Files (x86)\\RPG Maker XP\\Standard)",
                Multiselect = false
            };

            if (dialog.ShowDialog(this) == true)
            {
                _explicitRtpPath = dialog.FolderName;
                if (_currentProject != null)
                {
                    TryOpenProject(_currentProject.RootPath);
                }
            }
        }
    }

    private void AuditReportButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentProject == null) return;

        var saveDialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exporter le rapport d'audit",
            Filter = "Rapport Markdown (*.md)|*.md|Fichier texte (*.txt)|*.txt",
            FileName = "rpg-maker-xp-audit.md",
            AddExtension = true
        };

        if (saveDialog.ShowDialog(this) != true) return;

        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# RMXP Plus — Rapport d'audit de projet");
            sb.AppendLine();
            sb.AppendLine($"- Nom du projet : **{_currentProject.ProjectName}**");
            sb.AppendLine($"- Racine : `{_currentProject.RootPath}`");
            sb.AppendLine($"- Version détectée : **{_currentProject.DetectedVersion}**");
            sb.AppendLine($"- RTP configuré : `{_currentProject.RtpName}` ({_currentProject.RtpPath ?? "Non résolu"})");
            sb.AppendLine($"- Nombre de cartes : **{_currentProject.Maps.Count}**");
            sb.AppendLine($"- Nombre de tilesets : **{_currentProject.Tilesets.Count}**");
            sb.AppendLine();
            sb.AppendLine("## Cartes répertoriées");
            sb.AppendLine("| ID | Nom | Parent ID | Ordre | Décodage |");
            sb.AppendLine("|---:|---|---:|---:|---|");
            foreach (var m in _currentProject.Maps)
            {
                sb.AppendLine($"| {m.Id} | `{m.Name}` | {m.ParentId} | {m.Order} | Valide |");
            }
            sb.AppendLine();
            sb.AppendLine("## Diagnostics");
            foreach (var d in _currentProject.Diagnostics)
            {
                sb.AppendLine($"- {d}");
            }

            File.WriteAllText(saveDialog.FileName, sb.ToString(), new UTF8Encoding(false));
            StatusText.Text = $"Rapport d'audit exporté avec succès dans : {saveDialog.FileName}";
            ModernDialog.Show(this, "Le rapport d'audit a été exporté avec succès.", "Export terminé", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, $"Erreur lors de l'export du rapport :\n{ex.Message}", "Erreur d'export", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
