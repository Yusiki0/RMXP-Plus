using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern;

public partial class EventEditorWindow : Window
{
    private static IReadOnlyList<EventCommandEdit>? _commandClipboard;
    private MapEvent _mapEvent;
    private readonly AssetResolver _assetResolver;
    private readonly int _mapWidth;
    private readonly int _mapHeight;
    private readonly ProjectDatabaseNames? _databaseNames;
    private readonly Dictionary<int, EventPageEdit> _pendingPageEdits = [];
    private readonly Action<EventEdit> _applyEdit;
    private readonly Action? _saveRequested;
    private readonly string? _projectRoot;
    private readonly int _mapId;
    private readonly Action? _mapChanged;
    private MapEventPage _currentPageAppearance = new();
    private int _currentPageIndex = -1;
    private bool _isInitializing = true;

    public EventEditorWindow(
        MapEvent mapEvent,
        AssetResolver assetResolver,
        int mapWidth,
        int mapHeight,
        EventEdit? initialEdit = null,
        Action<EventEdit>? applyEdit = null,
        Action? saveRequested = null,
        ProjectDatabaseNames? databaseNames = null,
        string? projectRoot = null,
        int mapId = 0,
        Action? mapChanged = null)
    {
        InitializeComponent();
        // Le sélecteur n'était relié à aucun événement dans le XAML : changer de page
        // modifiait seulement la sélection visuelle, sans recharger les champs.
        PageSelector.SelectionChanged += PageSelector_SelectionChanged;
        CommandList.ContextMenu = BuildCommandContextMenu();
        _mapEvent = mapEvent;
        _assetResolver = assetResolver;
        _mapWidth = mapWidth;
        _mapHeight = mapHeight;
        _databaseNames = databaseNames;
        _applyEdit = applyEdit ?? (_ => { });
        _saveRequested = saveRequested;
        _projectRoot = projectRoot;
        _mapId = mapId;
        _mapChanged = mapChanged;
        initialEdit ??= EventEdit.FromMapEvent(mapEvent);
        foreach (var (index, edit) in initialEdit.PageEdits)
            _pendingPageEdits[index] = edit;
        Title = $"Événement EV{mapEvent.Id:D3}";
        EventNameInput.Text = initialEdit.Name;
        EventXInput.Text = initialEdit.X.ToString(CultureInfo.InvariantCulture);
        EventYInput.Text = initialEdit.Y.ToString(CultureInfo.InvariantCulture);

        foreach (var page in mapEvent.Pages)
        {
            PageSelector.Items.Add($"Page {page.Index}");
        }

        PageSummaryText.Text = $"{mapEvent.Pages.Count} page(s)";
        PageSelector.IsEnabled = mapEvent.Pages.Count > 0;
        PageSettingsPanel.IsEnabled = mapEvent.Pages.Count > 0;

        if (mapEvent.Pages.Count > 0)
        {
            PageSelector.SelectedIndex = 0;
            _currentPageIndex = 0;
            var firstPage = mapEvent.Pages[0];
            if (_pendingPageEdits.TryGetValue(firstPage.Index, out var firstPageEdit))
            {
                PopulatePageEditor(firstPageEdit);
                UpdateGraphicPreview(ToMapEventPage(firstPageEdit));
                CommandList.ItemsSource = firstPage.Commands;
                CommandCountText.Text = CommandCount(firstPage.Commands);
            }
            else
            {
                DisplayPage(firstPage);
            }
        }
        else
        {
            ClearPage();
        }

        _isInitializing = false;
    }

    private void AddEventPageButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;

        try
        {
            if (_currentPageIndex >= 0)
                _pendingPageEdits[_mapEvent.Pages[_currentPageIndex].Index] = ReadPageEditor();
        }
        catch (ArgumentException ex)
        {
            ModernDialog.Show(this, ex.Message, "Paramètre de page invalide",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var maxIndex = 0;
        foreach (var p in _mapEvent.Pages)
            if (p.Index > maxIndex) maxIndex = p.Index;
        var nextIndex = maxIndex + 1;

        var newPage = new MapEventPage
        {
            Index = nextIndex,
            Trigger = 0
        };
        _mapEvent = CopyEventWithPages(_mapEvent, _mapEvent.Pages.Append(newPage).ToArray());

        var edit = ToEventPageEdit(newPage);
        _pendingPageEdits.Add(nextIndex, edit);

        PageSelector.Items.Clear();
        foreach (var p in _mapEvent.Pages)
            PageSelector.Items.Add($"Page {p.Index}");

        PageSelector.SelectedIndex = _mapEvent.Pages.Count - 1;
        _currentPageIndex = PageSelector.SelectedIndex;

        DisplayPage(newPage);

        PageSummaryText.Text = $"{_mapEvent.Pages.Count} page(s)";
        PageSelector.IsEnabled = true;
        PageSettingsPanel.IsEnabled = true;

    }

    private void DeleteEventPageButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _currentPageIndex < 0 || PageSelector.SelectedIndex < 0)
            return;

        var currentAppearedPage = _mapEvent.Pages[_currentPageIndex];

        var shouldRemove = ModernDialog.Show(
            this,
            $"Voulez-vous vraiment supprimer la page {currentAppearedPage.Index}?\n\n" +
            "Cette action est irréversible.",
            "Supprimer la page",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

        if (!shouldRemove)
            return;

        try
        {
            _pendingPageEdits[_mapEvent.Pages[_currentPageIndex].Index] = ReadPageEditor();
        }
        catch (ArgumentException ex)
        {
            ModernDialog.Show(this, ex.Message, "Paramètre de page invalide",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _pendingPageEdits.Remove(currentAppearedPage.Index);
        _mapEvent = CopyEventWithPages(_mapEvent,
            _mapEvent.Pages.Where((_, index) => index != _currentPageIndex).ToArray());

        PageSelector.Items.Clear();
        foreach (var p in _mapEvent.Pages)
            PageSelector.Items.Add($"Page {p.Index}");

        if (_mapEvent.Pages.Count > 0)
        {
            var newIndex = Math.Min(_currentPageIndex, _mapEvent.Pages.Count - 1);
            PageSelector.SelectedIndex = newIndex;
            _currentPageIndex = newIndex;
            var page = _mapEvent.Pages[newIndex];
            if (_pendingPageEdits.TryGetValue(page.Index, out var pendingEdit))
            {
                PopulatePageEditor(pendingEdit);
                UpdateGraphicPreview(ToMapEventPage(pendingEdit));
                CommandList.ItemsSource = page.Commands;
                CommandCountText.Text = CommandCount(page.Commands);
            }
            else
            {
                DisplayPage(page);
            }
        }
        else
        {
            ClearPage();
        }

        PageSummaryText.Text = $"{_mapEvent.Pages.Count} page(s)";
        if (_mapEvent.Pages.Count > 0)
        {
            PageSelector.IsEnabled = true;
            PageSettingsPanel.IsEnabled = true;
        }
        else
        {
            PageSelector.IsEnabled = false;
            PageSettingsPanel.IsEnabled = false;
        }

    }

    private void PageSelector_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_isInitializing || PageSelector.SelectedIndex < 0 || PageSelector.SelectedIndex >= _mapEvent.Pages.Count)
        {
            return;
        }

        if (_currentPageIndex >= 0 && _currentPageIndex != PageSelector.SelectedIndex)
        {
            try
            {
                _pendingPageEdits[_mapEvent.Pages[_currentPageIndex].Index] = ReadPageEditor();
            }
            catch (ArgumentException ex)
            {
                _isInitializing = true;
                PageSelector.SelectedIndex = _currentPageIndex;
                _isInitializing = false;
                ModernDialog.Show(this, ex.Message, "Paramètre de page invalide",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        _currentPageIndex = PageSelector.SelectedIndex;
        var page = _mapEvent.Pages[PageSelector.SelectedIndex];
        if (_pendingPageEdits.TryGetValue(page.Index, out var pendingEdit))
        {
            PopulatePageEditor(pendingEdit);
            UpdateGraphicPreview(ToMapEventPage(pendingEdit));
            CommandList.ItemsSource = page.Commands;
            CommandCountText.Text = CommandCount(page.Commands);
        }
        else
            DisplayPage(page);
    }

    private void DisplayPage(MapEventPage page)
    {
        PopulatePageEditor(page);
        UpdateGraphicPreview(page);

        CommandList.ItemsSource = page.Commands;
        CommandCountText.Text = CommandCount(page.Commands);
    }

    private void UpdateGraphicPreview(MapEventPage page)
    {
        _currentPageAppearance = page;
        GraphicPreviewImage.Source = null;
        GraphicPreviewImage.Visibility = Visibility.Collapsed;
        GraphicPreviewImage.ToolTip = null;
        GraphicPreviewBorder.ToolTip = "Double-cliquez pour modifier l'apparence";
        GraphicPreviewText.Visibility = Visibility.Visible;

        if (!string.IsNullOrWhiteSpace(page.CharacterName))
        {
            var path = _assetResolver.ResolveAsset("Graphics", "Characters", page.CharacterName);
            if (path != null && File.Exists(path))
            {
                try
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = new Uri(path, UriKind.Absolute);
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.EndInit();
                    bitmap.Freeze();

                    var frameWidth = bitmap.PixelWidth / 4;
                    var frameHeight = bitmap.PixelHeight / 4;
                    if (frameWidth <= 0 || frameHeight <= 0)
                    {
                        GraphicPreviewText.Text = "Charset\ninvalide";
                        return;
                    }
                    var directionRow = page.Direction switch
                    {
                        2 => 0,
                        4 => 1,
                        6 => 2,
                        8 => 3,
                        _ => 0
                    };
                    var pattern = Math.Clamp(page.Pattern, 0, 3);
                    var sprite = new CroppedBitmap(
                        bitmap,
                        new Int32Rect(
                            pattern * frameWidth,
                            directionRow * frameHeight,
                            frameWidth,
                            frameHeight));
                    sprite.Freeze();
                    GraphicPreviewImage.Source = sprite;
                    GraphicPreviewImage.Opacity = page.Opacity / 255.0;
                    GraphicPreviewImage.Visibility = Visibility.Visible;
                    GraphicPreviewImage.ToolTip = path;
                    GraphicPreviewBorder.ToolTip = $"{page.CharacterName}\nDouble-cliquez pour modifier l'apparence";
                    GraphicPreviewText.Text = string.Empty;
                    GraphicPreviewText.Visibility = Visibility.Collapsed;
                    return;
                }
                catch (Exception ex)
                {
                    GraphicPreviewText.Text = "Charset\nillisible";
                    GraphicPreviewText.Visibility = Visibility.Visible;
                    GraphicPreviewBorder.ToolTip = $"{path}\n{ex.Message}";
                    return;
                }
            }

            GraphicPreviewText.Text = "Charset\nintrouvable";
            GraphicPreviewText.Visibility = Visibility.Visible;
            GraphicPreviewBorder.ToolTip = $"Fichier absent des dossiers Graphics/Characters du projet et du RTP : {page.CharacterName}";
            return;
        }

        GraphicPreviewImage.ToolTip = null;
        GraphicPreviewText.Visibility = Visibility.Visible;
        GraphicPreviewText.Text = page.TileId > 0 ? $"Tuile\n{page.TileId}" : "Sans\napparence";
    }

    private void ClearPage()
    {
        PopulatePageEditor(new MapEventPage());
        GraphicPreviewText.Text = "Aucune\npage";
        GraphicPreviewText.Visibility = Visibility.Visible;
        GraphicPreviewImage.Source = null;
        GraphicPreviewImage.Visibility = Visibility.Collapsed;
        CommandList.ItemsSource = null;
        CommandCountText.Text = "0 commande";
    }

    private void GraphicPreview_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || _mapEvent.Pages.Count == 0)
            return;

        try
        {
            var dialog = new EventGraphicPickerWindow(_assetResolver, ReadPageEditor())
            {
                Owner = this
            };
            if (dialog.ShowDialog() == true && dialog.EditedPage is { } editedPage)
            {
                PopulatePageEditor(editedPage);
                UpdateGraphicPreview(ToMapEventPage(editedPage));
            }
            e.Handled = true;
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, $"Impossible d'ouvrir le sélecteur de graphismes :\n{ex.Message}",
                "Erreur de graphisme", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void EventEditorWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!CommandList.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                if (TryApplyCurrentEdit())
                    _saveRequested?.Invoke();
            }
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.S:
                    e.Handled = true;
                    if (TryApplyCurrentEdit())
                        _saveRequested?.Invoke();
                    return;
                case Key.X:
                    e.Handled = true;
                    CutSelectedCommands();
                    return;
                case Key.C:
                    e.Handled = true;
                    CopySelectedCommands();
                    return;
                case Key.V:
                    e.Handled = true;
                    PasteCommands();
                    return;
                case Key.A:
                    e.Handled = true;
                    CommandList.SelectAll();
                    return;
            }
        }

        if (e.Key == Key.Space)
        {
            e.Handled = true;
            EditSelectedCommand();
            return;
        }
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ShowCommandPicker();
            return;
        }
        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            DeleteSelectedCommand(confirm: false);
        }
    }

    private bool CanEditCommands() => !string.IsNullOrWhiteSpace(_projectRoot) && _mapId > 0 && _currentPageIndex >= 0;

    private void AddCommandButton_Click(object sender, RoutedEventArgs e) => ShowCommandPicker();

    private void ShowCommandPicker()
    {
        if (!CanEditCommands()) { ShowCommandStorageError(); return; }
        var picker = new EventCommandPickerWindow { Owner = this };
        if (picker.ShowDialog() == true && picker.SelectedCode is int code)
            AddNativeCommand(code);
    }

    private System.Windows.Controls.ContextMenu BuildCommandContextMenu()
    {
        var menu = new System.Windows.Controls.ContextMenu
        {
            Style = (Style)Resources[typeof(System.Windows.Controls.ContextMenu)]
        };
        menu.Resources[typeof(System.Windows.Controls.MenuItem)] = Resources[typeof(System.Windows.Controls.MenuItem)];
        menu.Resources[typeof(System.Windows.Controls.Separator)] = Resources[typeof(System.Windows.Controls.Separator)];
        AddMenuItem(menu, "Insérer…", "Entrée", (_, _) => ShowCommandPicker());
        menu.Items.Add(new System.Windows.Controls.Separator());
        AddMenuItem(menu, "Modifier…", "Espace", (_, _) => EditSelectedCommand(), true);
        menu.Items.Add(new System.Windows.Controls.Separator());
        AddMenuItem(menu, "Couper", "Ctrl+X", (_, _) => CutSelectedCommands(), true);
        AddMenuItem(menu, "Copier", "Ctrl+C", (_, _) => CopySelectedCommands(), true);
        AddMenuItem(menu, "Coller", "Ctrl+V", (_, _) => PasteCommands(), true);
        AddMenuItem(menu, "Supprimer", "Suppr", (_, _) => DeleteSelectedCommand(confirm: false), true);
        menu.Items.Add(new System.Windows.Controls.Separator());
        AddMenuItem(menu, "Tout sélectionner", "Ctrl+A", (_, _) => CommandList.SelectAll());
        menu.Opened += (_, _) => UpdateCommandContextMenuState(menu);
        return menu;
    }

    private static void AddMenuItem(System.Windows.Controls.ContextMenu menu, string header, string gesture, RoutedEventHandler action, bool initiallyDisabled = false)
    {
        var item = new System.Windows.Controls.MenuItem
        {
            Header = header,
            InputGestureText = gesture,
            IsEnabled = !initiallyDisabled
        };
        item.Click += action;
        menu.Items.Add(item);
    }

    private void UpdateCommandContextMenuState(System.Windows.Controls.ContextMenu menu)
    {
        var selectedCommands = CommandList.SelectedItems.OfType<EventCommand>().Where(command => command.Code != 0).ToArray();
        var hasSelection = selectedCommands.Length > 0;
        var allCommands = menu.Items.OfType<System.Windows.Controls.MenuItem>().ToArray();
        if (allCommands.Length < 7)
            return;
        allCommands[0].IsEnabled = CanEditCommands();
        allCommands[1].IsEnabled = hasSelection;
        allCommands[2].IsEnabled = hasSelection;
        allCommands[3].IsEnabled = hasSelection;
        allCommands[4].IsEnabled = _commandClipboard is { Count: > 0 } && CanEditCommands();
        allCommands[5].IsEnabled = hasSelection;
        allCommands[6].IsEnabled = CommandList.Items.Count > 0;
    }

    private void CommandList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var item = ItemsControl.ContainerFromElement(CommandList, e.OriginalSource as DependencyObject) as System.Windows.Controls.ListBoxItem;
        if (item != null)
        {
            if (!item.IsSelected)
            {
                CommandList.SelectedItems.Clear();
                item.IsSelected = true;
            }
            item.Focus();
        }
        else
        {
            CommandList.SelectedItem = null;
        }
    }

    private void CommandList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (CommandList.ContextMenu is not { } menu) return;
        UpdateCommandContextMenuState(menu);
    }

    private IReadOnlyList<int> SelectedRawCommandIndices()
    {
        return CommandList.SelectedItems
            .OfType<EventCommand>()
            .Where(command => command.Code != 0)
            .Select(command => CommandList.Items.IndexOf(command))
            .Where(index => index >= 0)
            .Select(RawCommandIndex)
            .Distinct()
            .OrderBy(index => index)
            .ToArray();
    }

    private void CopySelectedCommands()
    {
        if (!CanEditCommands())
            return;
        var selectedIndices = SelectedRawCommandIndices();
        if (selectedIndices.Count == 0)
            return;

        var allSelected = CommandList.SelectedItems.Count == CommandList.Items.Count;
        var commands = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
        if (allSelected)
        {
            var count = commands.Count > 0 && commands[^1].Code == 0 ? commands.Count - 1 : commands.Count;
            _commandClipboard = commands.Take(count).ToArray();
            return;
        }

        var copied = new List<EventCommandEdit>();
        var coveredThrough = -1;
        foreach (var index in selectedIndices)
        {
            if (index <= coveredThrough || index >= commands.Count || commands[index].Code == 0)
                continue;
            var block = EventMapEditor.ReadCommandBlock(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, index);
            copied.AddRange(block);
            coveredThrough = index + block.Count - 1;
        }
        _commandClipboard = copied;
    }

    private void CutSelectedCommands()
    {
        if (!CanEditCommands())
            return;
        CopySelectedCommands();
        if (_commandClipboard is not { Count: > 0 })
            return;
        try
        {
            var selectedIndices = SelectedRawCommandIndices();
            var commands = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
            if (CommandList.SelectedItems.Count == CommandList.Items.Count)
            {
                while (commands.Count > 1)
                {
                    EventMapEditor.DeleteCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, 0);
                    commands = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
                }
                ReloadCommands(0);
                return;
            }

            foreach (var index in selectedIndices.Reverse())
            {
                var current = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
                if (index < current.Count && current[index].Code != 0)
                    EventMapEditor.DeleteCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, index);
            }
            ReloadCommandsAtVisibleIndex(Math.Max(0, CommandList.SelectedIndex - 1));
        }
        catch (Exception ex)
        {
            ShowCommandError(ex);
        }
    }

    private void PasteCommands()
    {
        if (!CanEditCommands() || _commandClipboard is not { Count: > 0 })
            return;
        try
        {
            var index = GetPasteInsertionIndex();
            EventMapEditor.InsertCommandBlock(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, index, _commandClipboard);
            ReloadCommands(index);
        }
        catch (Exception ex)
        {
            ShowCommandError(ex);
        }
    }

    private int GetPasteInsertionIndex()
    {
        var selected = CommandList.SelectedItem as EventCommand;
        if (selected == null || selected.Code == 0)
            return selected == null ? GetCommandInsertionIndex() : RawCommandIndex(CommandList.SelectedIndex);
        var rawIndex = RawCommandIndex(CommandList.SelectedIndex);
        var block = EventMapEditor.ReadCommandBlock(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, rawIndex);
        return rawIndex + block.Count;
    }

    private void AddNativeCommand(int code)
    {
        var selectedCommand = CommandList.SelectedItem as EventCommand;
        var insertionIndent = selectedCommand?.Indent ?? 0;
        if (selectedCommand is { IsInsertionSlot: true })
        {
            // The blank row is already at the correct child indentation.
            insertionIndent = selectedCommand.Indent;
        }
        else if (selectedCommand is { Code: not 0 } && CommandList.SelectedIndex + 1 < CommandList.Items.Count &&
                 CommandList.Items[CommandList.SelectedIndex + 1] is EventCommand nextCommand)
        {
            insertionIndent = nextCommand.Indent;
            // Inserting after a branch marker means adding the first command inside that branch,
            // not another sibling branch at the marker's indentation.
            if (selectedCommand.Code is 402 or 403 or 411 or 601 or 602 or 603)
                insertionIndent = selectedCommand.Indent + 1;
        }
        var command = EventCommandRegistry.CreateDefault(code) with { Indent = insertionIndent };
        var insertionIndex = selectedCommand == null
            ? GetCommandInsertionIndex()
            : selectedCommand.Code == 0
                ? RawCommandIndex(CommandList.SelectedIndex)
                : CommandList.SelectedIndex + 1 < CommandList.Items.Count
                    ? RawCommandIndex(CommandList.SelectedIndex + 1)
                    : GetCommandInsertionIndex();
        if (AudioSectionForCommand(code) is { } audioSection)
        {
            OpenAudioCommandPicker(command, audioSection, audio =>
            {
                EventMapEditor.InsertCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, insertionIndex, audio);
                ReloadCommands(insertionIndex);
            });
            return;
        }

        var editor = new EventCommandEditorWindow(
            command,
            databaseNames: _databaseNames,
            projectRoot: _projectRoot,
            rtpPath: _assetResolver.RtpPath) { Owner = this };
        if (editor.ShowDialog() != true) return;
        try
        {
            var edited = editor.EditedCommand ?? command;
            if (edited.Code == 111)
                EventMapEditor.InsertConditionalBlock(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, insertionIndex, edited);
            else if (edited.Code == 102)
                EventMapEditor.InsertChoicesBlock(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, insertionIndex, edited);
            else if (edited.Code == 301)
                EventMapEditor.InsertBattleBlock(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, insertionIndex, edited);
            else if (edited.Code == 112)
                EventMapEditor.InsertLoopBlock(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, insertionIndex, edited.Indent);
            else
                EventMapEditor.InsertCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, insertionIndex, edited);
            ReloadCommands(insertionIndex);
        }
        catch (Exception ex) { ShowCommandError(ex); }
    }

    private void EditCommandButton_Click(object sender, RoutedEventArgs e) => EditSelectedCommand();
    private void CommandList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => EditSelectedCommand();
    private void EditSelectedCommand()
    {
        if (!CanEditCommands()) { ShowCommandStorageError(); return; }
        if (CommandList.SelectedIndex < 0) { ModernDialog.Show(this, "Sélectionnez une commande à modifier.", "Commande", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (CommandList.SelectedItem is EventCommand { Code: 0 })
        {
            ShowCommandPicker();
            return;
        }
        try
        {
            var rawIndex = RawCommandIndex(CommandList.SelectedIndex);
            var original = EventMapEditor.ReadCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, rawIndex);
            if (AudioSectionForCommand(original.Code) is { } audioSection)
            {
                OpenAudioCommandPicker(original, audioSection, edited =>
                {
                    EventMapEditor.ReplaceCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, rawIndex, edited);
                    ReloadCommands(rawIndex);
                });
                return;
            }

            var scriptText = original.Code == 355
                ? EventMapEditor.ReadScriptText(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, rawIndex)
                : null;
            string? messageText = null;
            if (original.Code == 401)
            {
                messageText = original.Parameters.FirstOrDefault() is RubyString continuationText
                    ? continuationText.Text
                    : string.Empty;
            }
            if (original.Code == 101)
            {
                var nativeCommands = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
                var messageLines = new List<string>();
                // Les 401 sont la source native du texte dans RMXP. Ne pas filtrer les
                // chaînes vides : elles représentent des lignes vides intentionnelles.
                for (var i = rawIndex + 1; i < nativeCommands.Count && nativeCommands[i].Code == 401; i++)
                {
                    var parameters = nativeCommands[i].Parameters;
                    messageLines.Add(parameters.FirstOrDefault() switch
                    {
                        RubyString text => text.Text,
                        _ => string.Empty
                    });
                }
                messageText = string.Join("\n", messageLines);

                // Certains fichiers non standards stockent la première ligne directement
                // dans le 101. N'utiliser ce repli que lorsqu'aucun 401 n'est présent.
                if (messageLines.Count == 0)
                {
                    var inlineText = original.Parameters.OfType<RubyString>()
                        .Select(value => value.Text)
                        .Where(value => !string.IsNullOrEmpty(value))
                        .ToArray();
                    if (inlineText.Length > 0)
                        messageText = string.Join("\n", inlineText);
                }
            }

            var editor = new EventCommandEditorWindow(
                original,
                scriptText,
                _databaseNames,
                _projectRoot,
                _assetResolver.RtpPath,
                messageText) { Owner = this };
            if (editor.ShowDialog() == true && editor.EditedCommand is { } edited)
            {
                if (original.Code == 101 && editor.EditedMessageText is { } editedMessage)
                    EventMapEditor.ReplaceMessageText(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, rawIndex, editedMessage);
                else if (original.Code == 401 && editor.EditedMessageText is { } editedLine)
                    EventMapEditor.ReplaceCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, rawIndex,
                        original with { Parameters = [new RubyString(editedLine)] });
                else
                    EventMapEditor.ReplaceCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, rawIndex, edited);
                ReloadCommands(rawIndex);
            }
        }
        catch (Exception ex) { ShowCommandError(ex); }
    }

    private void OpenAudioCommandPicker(EventCommandEdit command, string section, Action<EventCommandEdit> applyEdit)
    {
        if (string.IsNullOrWhiteSpace(_projectRoot))
        {
            ModernDialog.Show(this, "Aucun dossier de projet n’est disponible pour sélectionner un fichier audio.",
                "Sélection audio", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var sourceAudio = command.Parameters.FirstOrDefault() is RubyObject { ClassName: "RPG::AudioFile" } audioObject
            ? audioObject
            : null;
        var currentName = sourceAudio?.GetInstanceVariable<RubyString>("name")?.Text;
        var currentVolume = sourceAudio?.GetInstanceVariable<RubyFixnum>("volume")?.Value ?? 100;
        var currentTempo = sourceAudio?.GetInstanceVariable<RubyFixnum>("pitch")?.Value ?? 100;
        if (sourceAudio is null)
        {
            currentName = command.Parameters.ElementAtOrDefault(0) is RubyString legacyName ? legacyName.Text : null;
            currentVolume = command.Parameters.ElementAtOrDefault(1) is RubyFixnum legacyVolume ? legacyVolume.Value : 100;
            currentTempo = command.Parameters.ElementAtOrDefault(2) is RubyFixnum legacyTempo ? legacyTempo.Value : 100;
        }

        var picker = new AudioFilePickerWindow(
            section,
            _projectRoot,
            currentName,
            currentVolume.ToString(CultureInfo.InvariantCulture),
            currentTempo.ToString(CultureInfo.InvariantCulture))
        {
            Owner = this
        };
        if (picker.ShowDialog() != true || picker.SelectedAudioName is not { } selectedName ||
            picker.SelectedVolume is not { } volume || picker.SelectedTempo is not { } tempo)
            return;

        var audioFile = new RubyObject("RPG::AudioFile");
        if (sourceAudio is not null)
        {
            foreach (var pair in sourceAudio.InstanceVariables)
                audioFile.InstanceVariables[pair.Key] = pair.Value;
        }
        audioFile.InstanceVariables["@name"] = new RubyString(selectedName);
        audioFile.InstanceVariables["@volume"] = new RubyFixnum(volume);
        audioFile.InstanceVariables["@pitch"] = new RubyFixnum(tempo);

        var editedCommand = command with { Parameters = [audioFile] };
        if (EventCommandRegistry.Validate(editedCommand) is { } validationError)
        {
            ModernDialog.Show(this, validationError, "Paramètres audio", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            applyEdit(editedCommand);
        }
        catch (Exception ex)
        {
            ShowCommandError(ex);
        }
    }

    private static string? AudioSectionForCommand(int code) => code switch
    {
        132 or 241 => "BGM",
        133 or 249 => "ME",
        245 => "BGS",
        250 => "SE",
        _ => null
    };

    private void DeleteCommandButton_Click(object sender, RoutedEventArgs e) => DeleteSelectedCommand();
    private void DeleteSelectedCommand(bool confirm = true)
    {
        if (!CanEditCommands()) { ShowCommandStorageError(); return; }
        var selectedIndices = SelectedRawCommandIndices();
        if (selectedIndices.Count == 0) return;
        if (confirm && ModernDialog.Show(this, selectedIndices.Count == 1 ? "Supprimer la commande sélectionnée ?" : $"Supprimer les {selectedIndices.Count} commandes sélectionnées ?", "Supprimer une commande", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            var visibleIndex = CommandList.SelectedIndex;
            foreach (var raw in selectedIndices.Reverse())
            {
                var commands = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
                if (raw < commands.Count && commands[raw].Code != 0)
                    EventMapEditor.DeleteCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, raw);
            }
            ReloadCommandsAtVisibleIndex(Math.Max(0, visibleIndex - 1));
        }
        catch (Exception ex) { ShowCommandError(ex); }
    }
    private void DuplicateCommandButton_Click(object sender, RoutedEventArgs e) => DuplicateSelectedCommand();
    private void DuplicateSelectedCommand()
    {
        if (!CanEditCommands()) { ShowCommandStorageError(); return; }
        if (CommandList.SelectedIndex < 0 || CommandList.SelectedItem is EventCommand { Code: 0 }) return;
        try
        {
            var visibleIndex = CommandList.SelectedIndex;
            var raw = RawCommandIndex(visibleIndex);
            EventMapEditor.DuplicateCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, raw);
            ReloadCommandsAtVisibleIndex(visibleIndex + 1);
        }
        catch (Exception ex) { ShowCommandError(ex); }
    }
    private void MoveCommandUpButton_Click(object sender, RoutedEventArgs e) => MoveSelectedCommand(-1);
    private void MoveCommandDownButton_Click(object sender, RoutedEventArgs e) => MoveSelectedCommand(1);
    private void MoveSelectedCommand(int delta)
    {
        if (!CanEditCommands() || CommandList.SelectedIndex < 0 || CommandList.SelectedItem is EventCommand { Code: 0 }) return;
        try
        {
            var destinationVisible = CommandList.SelectedIndex + delta;
            if (destinationVisible < 0 || destinationVisible >= CommandList.Items.Count ||
                CommandList.Items[destinationVisible] is EventCommand { Code: 0 })
                return;
            var raw = RawCommandIndex(CommandList.SelectedIndex);
            var destination = RawCommandIndex(destinationVisible);
            EventMapEditor.MoveCommand(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1, raw, destination);
            ReloadCommandsAtVisibleIndex(destinationVisible);
        }
        catch (Exception ex) { ShowCommandError(ex); }
    }
    private int GetCommandInsertionIndex()
    {
        var commands = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
        // RMXP attend un marqueur terminal code 0 à la fin de chaque liste : insérer avant ce marqueur.
        return commands.Count > 0 && commands[^1].Code == 0 ? commands.Count - 1 : commands.Count;
    }

    private static string CommandCount(IReadOnlyList<EventCommand> commands)
    {
        var count = commands.Count(command => command.Code != 0 && !command.IsInsertionSlot);
        return $"{count} commande(s)";
    }

    private int RawCommandIndex(int visibleIndex)
    {
        if (visibleIndex < 0 || visibleIndex >= CommandList.Items.Count)
            throw new ArgumentOutOfRangeException(nameof(visibleIndex));

        var native = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
        var raw = 0;
        for (var visible = 0; visible <= visibleIndex; visible++)
        {
            if (CommandList.Items[visible] is not EventCommand item)
                throw new InvalidOperationException("Ligne de commande invalide.");

            // Les lignes d'insertion synthétiques n'existent pas dans la liste native.
            if (item.IsInsertionSlot && !item.IsNativeInsertionSlot)
                continue;

            if (visible == visibleIndex)
                return raw;

            if (raw >= native.Count)
                throw new ArgumentOutOfRangeException(nameof(visibleIndex));

            var code = native[raw].Code;
            raw++;
            // Le décodeur présente un bloc Ruby (355 + suites 655) sur une seule ligne.
            // Il faut donc sauter les 655 natifs avant de faire correspondre la ligne visible suivante.
            if (code == 355)
                while (raw < native.Count && native[raw].Code == 655)
                    raw++;
        }

        throw new ArgumentOutOfRangeException(nameof(visibleIndex));
    }

    private int VisibleCommandIndex(int rawIndex)
    {
        var native = EventMapEditor.ReadCommands(_projectRoot!, _mapId, _mapEvent.Id, _currentPageIndex + 1);
        var visible = 0;
        var raw = 0;
        while (raw < native.Count)
        {
            // Ignore les lignes d'insertion purement visuelles.
            while (visible < CommandList.Items.Count &&
                   CommandList.Items[visible] is EventCommand slot &&
                   slot.IsInsertionSlot && !slot.IsNativeInsertionSlot)
                visible++;

            if (raw == rawIndex)
                return Math.Min(visible, Math.Max(0, CommandList.Items.Count - 1));

            var code = native[raw].Code;
            raw++;
            if (code == 355)
                while (raw < native.Count && native[raw].Code == 655)
                    raw++;
            visible++;
        }

        return Math.Min(visible, Math.Max(0, CommandList.Items.Count - 1));
    }

    private void ReloadCommands(int selectRawIndex)
    {
        var map = ProjectService.LoadMap(_projectRoot!, _mapId, _databaseNames);
        _mapEvent = map.Events[_mapEvent.Id];
        var page = _mapEvent.Pages[_currentPageIndex]; CommandList.ItemsSource = page.Commands; CommandCountText.Text = CommandCount(page.Commands);
        CommandList.SelectedIndex = VisibleCommandIndex(selectRawIndex);
        _mapChanged?.Invoke();
    }

    private void ReloadCommandsAtVisibleIndex(int visibleIndex)
    {
        var map = ProjectService.LoadMap(_projectRoot!, _mapId, _databaseNames);
        _mapEvent = map.Events[_mapEvent.Id];
        var page = _mapEvent.Pages[_currentPageIndex];
        CommandList.ItemsSource = page.Commands;
        CommandCountText.Text = CommandCount(page.Commands);
        CommandList.SelectedIndex = Math.Min(visibleIndex, Math.Max(0, page.Commands.Count - 1));
        _mapChanged?.Invoke();
    }
    private void ShowCommandStorageError() => ModernDialog.Show(this, "Cette fenêtre n'est pas reliée à un fichier de carte enregistrable.", "Commandes indisponibles", MessageBoxButton.OK, MessageBoxImage.Warning);
    private void ShowCommandError(Exception ex) => ModernDialog.Show(this, $"La modification a été annulée :\n{ex.Message}", "Commande invalide", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void OkEventEditButton_Click(object sender, RoutedEventArgs e)
    {
        if (TryApplyCurrentEdit())
            DialogResult = true;
    }

    private void ApplyEventEditButton_Click(object sender, RoutedEventArgs e) => TryApplyCurrentEdit();

    private void CancelEventEditButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private bool TryApplyCurrentEdit()
    {
        if (string.IsNullOrWhiteSpace(EventNameInput.Text))
        {
            ModernDialog.Show(this, "Le nom de l'événement ne peut pas être vide.", "Nom invalide",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (!int.TryParse(EventXInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ||
            !int.TryParse(EventYInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
        {
            ModernDialog.Show(this, "Les coordonnées X et Y doivent être des nombres entiers.", "Coordonnées invalides",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (x < 0 || x >= _mapWidth || y < 0 || y >= _mapHeight)
        {
            ModernDialog.Show(this, $"La position doit rester dans la carte (X : 0–{_mapWidth - 1}, Y : 0–{_mapHeight - 1}).",
                "Position hors carte", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        try
        {
            var pageEdits = new Dictionary<int, EventPageEdit>(_pendingPageEdits);
            if (_mapEvent.Pages.Count > 0)
            {
                if (PageSelector.SelectedIndex < 0 || PageSelector.SelectedIndex >= _mapEvent.Pages.Count)
                {
                    ModernDialog.Show(this, "Sélectionnez une page à modifier.", "Page invalide",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
                pageEdits[_mapEvent.Pages[PageSelector.SelectedIndex].Index] = ReadPageEditor();
            }

            _applyEdit(new EventEdit
            {
                Name = EventNameInput.Text.Trim(),
                X = x,
                Y = y,
                PageEdits = pageEdits
            });
            _pendingPageEdits.Clear();
            foreach (var (index, edit) in pageEdits)
                _pendingPageEdits[index] = edit;
            return true;
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, $"Impossible d'appliquer les modifications :\n{ex.Message}", "Erreur de modification",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private static MapEvent CopyEventWithPages(MapEvent source, IReadOnlyList<MapEventPage> pages) => new()
    {
        Id = source.Id,
        Name = source.Name,
        X = source.X,
        Y = source.Y,
        PagesCount = pages.Count,
        Pages = pages
    };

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

    private void PopulatePageEditor(MapEventPage page)
    {
        EditSwitch1Check.IsChecked = page.Switch1Valid;
        PopulateDatabaseChoices(EditSwitch1Id, _databaseNames?.Switches, page.Switch1Id, "Interrupteur");
        EditSwitch2Check.IsChecked = page.Switch2Valid;
        PopulateDatabaseChoices(EditSwitch2Id, _databaseNames?.Switches, page.Switch2Id, "Interrupteur");
        EditVariableCheck.IsChecked = page.VariableValid;
        PopulateDatabaseChoices(EditVariableId, _databaseNames?.Variables, page.VariableId, "Variable");
        EditVariableValue.Text = page.VariableValue.ToString(CultureInfo.InvariantCulture);
        EditSelfSwitchCheck.IsChecked = page.SelfSwitchValid;
        SelectSelfSwitch(page.SelfSwitch);

        _currentPageAppearance = page;
        SelectComboValue(EditMoveType, page.MoveType);
        SelectComboValue(EditMoveSpeed, page.MoveSpeed);
        SelectComboValue(EditMoveFrequency, page.MoveFrequency);
        EditWalkAnime.IsChecked = page.WalkAnime;
        EditStepAnime.IsChecked = page.StepAnime;
        EditDirectionFix.IsChecked = page.DirectionFix;
        EditThrough.IsChecked = page.Through;
        EditAlwaysOnTop.IsChecked = page.AlwaysOnTop;
        SelectComboValue(EditTrigger, page.Trigger);
    }

    private void PopulatePageEditor(EventPageEdit page) => PopulatePageEditor(ToMapEventPage(page));

    private static MapEventPage ToMapEventPage(EventPageEdit page) => new()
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

    private EventPageEdit ReadPageEditor() => new()
    {
        Switch1Valid = EditSwitch1Check.IsChecked == true,
        Switch1Id = ReadDatabaseChoice(EditSwitch1Id, "l'interrupteur 1"),
        Switch2Valid = EditSwitch2Check.IsChecked == true,
        Switch2Id = ReadDatabaseChoice(EditSwitch2Id, "l'interrupteur 2"),
        VariableValid = EditVariableCheck.IsChecked == true,
        VariableId = ReadDatabaseChoice(EditVariableId, "la variable"),
        VariableValue = ReadInteger(EditVariableValue, "Valeur minimale de la variable"),
        SelfSwitchValid = EditSelfSwitchCheck.IsChecked == true,
        SelfSwitch = (EditSelfSwitch.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "A",
        CharacterName = _currentPageAppearance.CharacterName,
        TileId = _currentPageAppearance.TileId,
        CharacterHue = _currentPageAppearance.CharacterHue,
        Direction = _currentPageAppearance.Direction,
        Pattern = _currentPageAppearance.Pattern,
        Opacity = _currentPageAppearance.Opacity,
        BlendType = _currentPageAppearance.BlendType,
        MoveType = ReadSelectedValue(EditMoveType, "Type de déplacement"),
        MoveSpeed = ReadSelectedValue(EditMoveSpeed, "Vitesse"),
        MoveFrequency = ReadSelectedValue(EditMoveFrequency, "Fréquence"),
        WalkAnime = EditWalkAnime.IsChecked == true,
        StepAnime = EditStepAnime.IsChecked == true,
        DirectionFix = EditDirectionFix.IsChecked == true,
        Through = EditThrough.IsChecked == true,
        AlwaysOnTop = EditAlwaysOnTop.IsChecked == true,
        Trigger = ReadSelectedValue(EditTrigger, "Déclenchement")
    };

    private static void PopulateDatabaseChoices(
        System.Windows.Controls.ComboBox comboBox,
        IReadOnlyDictionary<int, string>? names,
        int selectedId,
        string kind)
    {
        var choices = new List<KeyValuePair<int, string>>();
        if (names is not null)
        {
            foreach (var (id, name) in names.OrderBy(pair => pair.Key))
                choices.Add(new KeyValuePair<int, string>(id, $"{(string.IsNullOrWhiteSpace(name) ? kind : name)} (#{id})"));
        }

        if (names is null || !names.ContainsKey(selectedId))
            choices.Add(new KeyValuePair<int, string>(selectedId, $"{kind} #{selectedId}"));

        comboBox.ItemsSource = choices;
        comboBox.DisplayMemberPath = nameof(KeyValuePair<int, string>.Value);
        comboBox.SelectedValuePath = nameof(KeyValuePair<int, string>.Key);
        comboBox.SelectedValue = selectedId;
        SearchableComboBox.Enable(comboBox, $"🔍 Rechercher un {kind.ToLowerInvariant()}...");
    }

    private static int ReadDatabaseChoice(System.Windows.Controls.ComboBox comboBox, string fieldName)
    {
        if (int.TryParse(comboBox.SelectedValue?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            && id >= 0)
            return id;

        throw new ArgumentException($"Sélectionnez une valeur valide pour {fieldName}.");
    }

    private static int ReadInteger(System.Windows.Controls.TextBox input, string fieldName)
    {
        if (int.TryParse(input.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= 0)
            return value;

        throw new ArgumentException($"{fieldName} doit être un entier positif ou nul.");
    }

    private static int ReadSelectedValue(System.Windows.Controls.ComboBox comboBox, string fieldName)
    {
        if (int.TryParse(comboBox.SelectedValue?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            return value;

        throw new ArgumentException($"Sélectionnez une valeur valide pour « {fieldName} ».");
    }

    private static void SelectComboValue(System.Windows.Controls.ComboBox comboBox, int value)
    {
        var tag = value.ToString(CultureInfo.InvariantCulture);
        if (!comboBox.Items.Cast<System.Windows.Controls.ComboBoxItem>()
                .Any(item => string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal)))
        {
            comboBox.Items.Add(new System.Windows.Controls.ComboBoxItem
            {
                Content = $"Valeur existante ({tag})",
                Tag = tag
            });
        }
        comboBox.SelectedValue = tag;
    }

    private void SelectSelfSwitch(string value)
    {
        var item = EditSelfSwitch.Items
            .OfType<System.Windows.Controls.ComboBoxItem>()
            .FirstOrDefault(candidate => string.Equals(candidate.Content?.ToString(), value, StringComparison.Ordinal));
        if (item == null)
        {
            item = new System.Windows.Controls.ComboBoxItem { Content = value };
            EditSelfSwitch.Items.Add(item);
        }
        EditSelfSwitch.SelectedItem = item;
    }
}
