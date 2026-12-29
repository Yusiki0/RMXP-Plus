using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using RmxpPlus.Core.Services;
using RmxpPlus.Services;
using Path = System.IO.Path;

namespace RmxpPlus.Ui;

/// <summary>Home page: recent projects with a preview, a drop zone, and useful links at the bottom.</summary>
public sealed class HomeView : DockPanel
{
    private const double PictureHeight = 140, CardHeight = 204;

    private readonly StackPanel _content = new() { MaxWidth = 1100, Margin = new Thickness(40, 44, 40, 32) };
    private readonly Border _footer = new() { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(20, 8, 20, 8) };
    private readonly ContentControl _update = new() { Focusable = false };
    private Rectangle? _dropOutline;
    private Button? _checkLink;
    // Kept while downloading, so that the bar glides instead of being rebuilt at every percent.
    private (ProgressBar Bar, TextBlock Percent, TextBlock Size)? _progress;
    private int _version;

    public event Action<string>? OpenRequested;
    public event Action? BrowseRequested, NewRequested, RtpRequested, RecentChanged, UpdateRequested;

    public HomeView()
    {
        SetResourceReference(BackgroundProperty, "WindowBrush");
        _footer.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        SetDock(_footer, Dock.Bottom);
        Children.Add(_footer);
        Updates.Changed += ShowUpdate;
        Children.Add(new ScrollViewer { Content = _content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
    }

    /// <summary>Highlights the drop zone while a file is dragged over the window.</summary>
    public void ShowDropTarget(bool active)
    {
        _dropOutline?.SetResourceReference(Shape.StrokeProperty, active ? "AccentBrush" : "ControlBorderBrush");
        _dropOutline?.SetResourceReference(Shape.FillProperty, active ? "SelectionBrush" : "WindowBrush");
    }

    /// <summary>Drops the previews in progress: a project is opening and needs the processor.</summary>
    public void Stop() => _version++;

    public void Refresh()
    {
        var version = ++_version;
        var projects = UserSettings.Current.SortedProjects();
        _content.Children.Clear();
        _progress = null;
        _content.Children.Add(_update);
        _content.Children.Add(Header(projects.Count == 0));
        if (AssetResolver.FindRtpPath("") == null && UserSettings.Current.RtpPath is not { Length: > 0 }) _content.Children.Add(RtpNotice());

        var pictures = new List<(string Path, Action<ProjectPreview> Show)>();
        if (projects.Count > 0)
        {
            var title = new TextBlock { Text = L.T("Vos projets"), FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) };
            var grid = new UniformGrid { Columns = 3, Margin = new Thickness(-8) };
            foreach (var path in projects) grid.Children.Add(Card(path, pictures));
            grid.Children.Add(DropZone(CardHeight, new Thickness(8)));
            _content.Children.Add(title);
            _content.Children.Add(grid);
        }
        else _content.Children.Add(DropZone(260, new Thickness(0)));
        FillFooter();
        ShowUpdate();
        LoadPictures(pictures, version);
    }

    // One project after another, off the UI thread; a new list interrupts the previous one.
    private async void LoadPictures(List<(string Path, Action<ProjectPreview> Show)> pictures, int version)
    {
        var rtp = UserSettings.Current.RtpPath is { } folder && Directory.Exists(folder) ? folder : null;
        foreach (var (path, show) in pictures)
        {
            var lastMap = UserSettings.Current.NoteOf(path).LastMapId;
            var preview = await Task.Run(() => ProjectPreview.Load(path, lastMap, rtp));
            if (version != _version) return;
            show(preview);
        }
    }

    private UIElement Header(bool isFirstRun)
    {
        var logo = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png")), Width = 52, Height = 52, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        var name = new TextBlock { Text = isFirstRun ? L.T("Hey maker !") : "RMXP Plus", FontSize = 28, FontWeight = FontWeights.SemiBold };
        var hint = Form.Muted(isFirstRun ? L.T("Ouvrez un projet RPG Maker XP que vous avez déjà, ou lancez-vous dans un nouveau.") : L.T("Content de vous revoir ! On reprend où ?"));
        hint.FontSize = 14;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, hint } };

        var open = IconButton("IconFolder", L.T("Ouvrir un projet"), "PrimaryButtonStyle", () => BrowseRequested?.Invoke());
        var create = IconButton("IconPlus", L.T("Nouveau projet"), "GhostButtonStyle", () => NewRequested?.Invoke());
        create.Margin = new Thickness(0, 0, 10, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { create, open } };
        SetDock(buttons, Dock.Right);
        SetDock(logo, Dock.Left);
        return new DockPanel { Margin = new Thickness(0, 0, 0, 36), Children = { buttons, logo, texts } };
    }

    private static Button IconButton(string icon, string label, string style, Action action)
    {
        var picture = Icon(icon);
        var text = new TextBlock { Text = label, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var button = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { picture, text } }, Height = 40, Padding = new Thickness(16, 0, 16, 0) };
        button.SetResourceReference(StyleProperty, style);
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        button.Click += (_, _) => action();
        return button;
    }
    private static System.Windows.Shapes.Path Icon(string key)
    {
        var icon = new System.Windows.Shapes.Path { Data = (Geometry)Application.Current.FindResource(key), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(StyleProperty, "Icon");
        return icon;
    }

    /// <summary>Update banner, and label of the check link at the bottom of the page.</summary>
    private void ShowUpdate()
    {
        if (_checkLink != null)
            _checkLink.Content = Updates.Stage switch
            {
                UpdateStage.Checking => L.T("Recherche…"),
                UpdateStage.UpToDate => L.T("Vous êtes à jour"),
                UpdateStage.Unreachable => L.T("GitHub injoignable, réessayer"),
                _ => L.T("Chercher une mise à jour")
            };
        if (Updates.Stage == UpdateStage.Downloading)
        {
            _progress ??= BuildProgress();
            ShowProgress(_progress.Value);
            return;
        }
        _progress = null;
        var version = Updates.Release?.Version.ToString();
        var text = Updates.Stage switch
        {
            UpdateStage.Available => L.F($"RMXP Plus {version} est disponible ! Vous avez la {Updates.Current}."),
            UpdateStage.Ready => L.F($"RMXP Plus {version} est prêt à être installé."),
            UpdateStage.Failed => Updates.Error,
            _ => null
        };
        if (text == null) { _update.Content = null; return; }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        void Add(string label, string style, Action action)
        {
            var button = Form.Button(label, action);
            button.SetResourceReference(StyleProperty, style);
            button.Margin = new Thickness(8, 0, 0, 0);
            if (style == "ToolButtonStyle") button.Padding = new Thickness(10, 0, 10, 0);
            buttons.Children.Add(button);
        }
        if (Updates.Stage == UpdateStage.Available) Add(L.T("Plus tard"), "ToolButtonStyle", Updates.Ignore);
        Add(L.T("Quoi de neuf ?"), "ToolButtonStyle", () => Start(Updates.Release!.Page.AbsoluteUri));
        if (Updates.CanInstall) Add(Updates.Stage switch { UpdateStage.Ready => L.T("Redémarrer et installer"), UpdateStage.Failed => L.T("Réessayer"), _ => L.T("Mettre à jour") }, "PrimaryButtonStyle", () => UpdateRequested?.Invoke());
        else Add(L.T("Télécharger"), "PrimaryButtonStyle", () => Start(Updates.Release!.Page.AbsoluteUri));
        SetDock(buttons, Dock.Right);
        var label = Form.Text(text);
        label.FontSize = 14;
        label.FontWeight = FontWeights.Medium;
        ShowBanner(new DockPanel { MinHeight = 32, Children = { buttons, label } });
    }

    private void ShowBanner(UIElement content)
    {
        var box = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 10, 10, 10), Margin = new Thickness(0, 0, 0, 28), Child = content };
        box.SetResourceReference(Border.BackgroundProperty, "SelectionBrush");
        box.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        _update.Content = box;
    }

    private (ProgressBar, TextBlock, TextBlock) BuildProgress()
    {
        var bar = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 10, 6, 4) };
        System.Windows.Automation.AutomationProperties.SetName(bar, L.T("Téléchargement"));
        var title = new TextBlock { Text = L.F($"Téléchargement de RMXP Plus {Updates.Release?.Version}"), FontSize = 14, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
        var size = Form.Muted("", new Thickness(12, 1, 0, 0));
        size.VerticalAlignment = VerticalAlignment.Center;
        var percent = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, MinWidth = 48, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = Form.Button(L.T("Annuler"), Updates.CancelDownload);
        cancel.SetResourceReference(StyleProperty, "ToolButtonStyle");
        cancel.Padding = new Thickness(10, 0, 10, 0);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { percent, cancel } };
        SetDock(right, Dock.Right);
        SetDock(title, Dock.Left);
        ShowBanner(new StackPanel { Children = { new DockPanel { MinHeight = 32, Children = { right, title, size } }, bar } });
        return (bar, percent, size);
    }

    private static void ShowProgress((ProgressBar Bar, TextBlock Percent, TextBlock Size) view)
    {
        var total = (Updates.Release?.Setup?.Size ?? 0) / 1048576.0;
        view.Percent.Text = $"{Updates.Progress * 100:0} %";
        view.Size.Text = total > 0 ? L.F($"{Updates.Progress * total:0} sur {total:0} Mo") : "";
        view.Bar.BeginAnimation(RangeBase.ValueProperty, new DoubleAnimation(Updates.Progress, TimeSpan.FromMilliseconds(250)));
    }

    private UIElement RtpNotice()
    {
        var button = Form.Button(L.T("Choisir le dossier…"), () => RtpRequested?.Invoke());
        SetDock(button, Dock.Right);
        var text = Form.Text(L.T("Les images et sons de base de RPG Maker XP (RTP) sont introuvables. Certains projets en ont besoin."));
        text.Margin = new Thickness(0, 0, 16, 0);
        var box = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 10, 10, 10), Margin = new Thickness(0, 0, 0, 28), Child = new DockPanel { Children = { button, text } } };
        box.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        box.SetResourceReference(Border.BorderBrushProperty, "ThemeColorD9A95D");
        return box;
    }

    private UIElement Card(string path, List<(string, Action<ProjectPreview>)> pictures)
    {
        var note = UserSettings.Current.NoteOf(path);
        var exists = Directory.Exists(path);
        var name = new TextBlock { Text = Path.GetFileName(path.TrimEnd('\\', '/')), FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 30, 0) };
        var details = Form.Muted(exists ? Opened(note.OpenedAt) ?? path : L.T("Dossier introuvable"), new Thickness(0, 3, 0, 0));
        details.TextWrapping = TextWrapping.NoWrap;
        details.TextTrimming = TextTrimming.CharacterEllipsis;

        var picture = new Border { Height = PictureHeight, CornerRadius = new CornerRadius(7, 7, 0, 0) };
        picture.SetResourceReference(Border.BackgroundProperty, "PanelInsetBrush");
        var placeholder = Icon("IconImage");
        placeholder.HorizontalAlignment = HorizontalAlignment.Center;
        placeholder.Opacity = 0.35;
        picture.Child = placeholder;

        var texts = new StackPanel { Margin = new Thickness(14, 11, 10, 0), Children = { name, details } };
        var body = new DockPanel { LastChildFill = true };
        SetDock(picture, Dock.Top);
        body.Children.Add(picture);
        body.Children.Add(texts);
        var button = new Button { Content = body, Height = CardHeight, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = path, Opacity = exists ? 1 : 0.55 };
        // Top-aligned content: the button template centers vertically.
        body.Height = CardHeight - 2;
        button.SetResourceReference(StyleProperty, "BaseButtonStyle");
        button.SetResourceReference(BackgroundProperty, "PanelBrush");
        button.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        button.MouseEnter += (_, _) => button.SetResourceReference(Control.BorderBrushProperty, "AccentBrush");
        button.MouseLeave += (_, _) => button.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        System.Windows.Automation.AutomationProperties.SetName(button, L.F($"Ouvrir {name.Text}"));
        button.Click += (_, _) => { if (Directory.Exists(path)) OpenRequested?.Invoke(path); else AskRemove(path); };

        var menu = Menu(path, note.Pinned, exists);
        button.ContextMenu = menu;
        var more = new Button { Content = "•••", FontSize = 11, Width = 32, MinHeight = 26, Height = 26, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, PictureHeight + 9, 8, 0), ToolTip = L.T("Plus d'options") };
        more.SetResourceReference(StyleProperty, "ToolButtonStyle");
        System.Windows.Automation.AutomationProperties.SetName(more, L.T("Plus d'options"));
        more.Click += (_, _) => { menu.PlacementTarget = more; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };

        var card = new Grid { Margin = new Thickness(8), Children = { button, more } };
        if (note.Pinned)
        {
            var badge = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(10, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
                Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x14, 0x18, 0x20)), Child = new TextBlock { Text = L.T("Épinglé"), FontSize = 11, FontWeight = FontWeights.Medium, Foreground = Brushes.White } };
            card.Children.Add(badge);
        }
        if (exists) pictures.Add((path, preview =>
        {
            name.Text = preview.Name;
            var maps = preview.MapCount switch { 0 => null, 1 => L.T("1 carte"), var n => L.F($"{n} cartes") };
            details.Text = string.Join(" · ", new[] { maps, Opened(note.OpenedAt) }.Where(t => t != null)) is { Length: > 0 } line ? line : path;
            if (preview.Image == null) return;
            picture.Child = null;
            picture.Background = new ImageBrush(preview.Image) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        }));
        return card;
    }

    private static string? Opened(DateTime? at)
    {
        if (at is not { } date) return null;
        return (DateTime.Today - date.ToLocalTime().Date).Days switch
        {
            <= 0 => L.T("ouvert aujourd'hui"),
            1 => L.T("ouvert hier"),
            var days and < 30 => L.F($"ouvert il y a {days} jours"),
            _ => L.F($"ouvert le {date.ToLocalTime():d}")
        };
    }

    private ContextMenu Menu(string path, bool pinned, bool exists)
    {
        var menu = new ContextMenu { MinWidth = 200 };
        void Item(string header, bool enabled, Action action)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Item(L.T("Ouvrir"), exists, () => OpenRequested?.Invoke(path));
        Item(pinned ? L.T("Détacher") : L.T("Épingler en haut"), true, () => { UserSettings.Current.Pin(path, !pinned); Changed(); });
        Item(L.T("Ouvrir le dossier"), exists, () => Start(path));
        menu.Items.Add(new Separator());
        Item(L.T("Retirer de la liste"), true, () => Remove(path));
        return menu;
    }

    private void AskRemove(string path)
    {
        if (ModernDialog.Show(Window.GetWindow(this), L.F($"Ce dossier n'existe plus :\n{path}\n\nRetirer le projet de la liste ?"), L.T("Dossier introuvable"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) Remove(path);
    }
    // Only the list entry goes away: the project is not touched.
    private void Remove(string path)
    {
        UserSettings.Current.Forget(path);
        ProjectPreview.Remove(path);
        Changed();
    }
    private void Changed() { Refresh(); RecentChanged?.Invoke(); }

    private UIElement DropZone(double height, Thickness margin)
    {
        _dropOutline = new Rectangle { RadiusX = 8, RadiusY = 8, StrokeThickness = 1.5, StrokeDashArray = [4, 4] };
        ShowDropTarget(false);
        var icon = Icon("IconFolder");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.LayoutTransform = new ScaleTransform(1.6, 1.6);
        icon.Opacity = 0.6;
        var title = new TextBlock { Text = L.T("Déposez un projet ici"), FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        var hint = Form.Muted(L.T("ou cliquez pour le chercher"), new Thickness(0, 3, 0, 0));
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button { Content = new StackPanel { Children = { icon, title, hint } }, Background = Brushes.Transparent, Height = height };
        button.SetResourceReference(StyleProperty, "BaseButtonStyle");
        button.Background = Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetName(button, title.Text);
        button.Click += (_, _) => BrowseRequested?.Invoke();
        return new Grid { Margin = margin, Height = height, Children = { _dropOutline, button } };
    }

    private void FillFooter()
    {
        var language = new ComboBox { ItemsSource = L.Languages.Select(l => l.Name).ToArray(), SelectedIndex = L.Languages.ToList().FindIndex(l => l.Code == L.Language), Width = 116, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(language, L.T("Langue"));
        language.SelectionChanged += (_, _) =>
        {
            UserSettings.Current.Language = L.Languages[language.SelectedIndex].Code;
            UserSettings.Current.Save();
            // The page is rebuilt: wait until the drop-down has finished handling the click.
            Dispatcher.BeginInvoke(() => L.Use(UserSettings.Current.Language));
        };
        _checkLink = LinkButton(L.T("Chercher une mise à jour"), () => _ = Updates.Check(manual: true));
        var links = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _checkLink, Link("GitHub", ReleaseFeed.Repository), Link(L.T("Signaler un bug"), ReleaseFeed.Repository + "/issues/new"), language } };
        SetDock(links, Dock.Right);
        var about = Form.Muted($"RMXP Plus {Updates.Current} · " + L.T("Projet de fan, sans lien avec Enterbrain"));
        about.TextTrimming = TextTrimming.CharacterEllipsis;
        about.TextWrapping = TextWrapping.NoWrap;
        about.VerticalAlignment = VerticalAlignment.Center;
        _footer.Child = new DockPanel { Children = { links, about } };
    }
    private static Button Link(string label, string url) => LinkButton(label, () => Start(url), url);
    private static Button LinkButton(string label, Action action, string? tooltip = null)
    {
        var button = Form.Button(label, action, tooltip);
        button.SetResourceReference(StyleProperty, "ToolButtonStyle");
        button.Padding = new Thickness(10, 0, 10, 0);
        button.Margin = new Thickness(0, 0, 6, 0);
        return button;
    }
    private static void Start(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { /* No browser, or the folder is gone: nothing to open. */ }
    }
}
