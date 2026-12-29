using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Ui.Database;

/// <summary>Animation image par image : cellules déplaçables, interpolation, sons et flashs, lecture à 20 images par seconde.</summary>
public sealed class AnimationEditor : DockPanel
{
    // Colonnes de RPG::Animation::Frame#cell_data
    private const int Pattern = 0, X = 1, Y = 2, Zoom = 3, Angle = 4, Mirror = 5, Opacity_ = 6, Blend = 7;
    private const int StageWidth = 640, StageHeight = 400;
    private static List<short[]>? _frameClipboard;

    private readonly DatabaseWindow _window;
    private readonly RubyObject _animation;
    private readonly Canvas _stage = new() { Width = StageWidth, Height = StageHeight, ClipToBounds = true, Background = Brushes.Black, Focusable = true };
    private readonly ListBox _frameList = new() { Width = 70 };
    private readonly WrapPanel _sheet = new();
    private readonly ContentControl _cellPanel = new() { Focusable = false };
    private readonly System.Windows.Shapes.Rectangle _screenFlash = new() { Width = StageWidth, Height = StageHeight, IsHitTestVisible = false };
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
    private BitmapSource? _image;
    private int _frame, _cell = -1, _sheetPattern;
    private Point? _grab;
    private double _flashOpacity, _flashStep;

    public AnimationEditor(DatabaseWindow window, RubyObject animation)
    {
        (_window, _animation) = (window, animation);
        Tag = "fill";
        var c = window.Context;
        Ref R(string n) => Ref.Of(animation, n);
        SyncFrames();

        var frames = Form.Number(R("frame_max"), 1, 200, 80, () => { SyncFrames(); FillFrames(); });
        var top = Form.Columns([1.2, 1.4, 1, 0], Form.Field(L.T("Nom"), EntryTab.NameField(window, animation)),
            Form.Field(L.T("Planche"), Form.Asset(R("animation_name"), c, "Animations", R("animation_hue"), changed: () => { LoadSheet(); Draw(); })),
            Form.Field(L.T("Position"), Form.Combo(R("position"), [L.T("Haut", "position"), L.T("Milieu"), L.T("Bas", "position"), L.T("Écran")], changed: Draw)), Form.Field(L.T("Images", "animation"), frames));
        top.Margin = new Thickness(0, 0, 0, 10);
        SetDock(top, Dock.Top);
        Children.Add(top);

        // ---- Bas : planche et sons ----
        var timings = new ObjectList(animation.Arr("timings"), TimingText, 122, () => { var t = RpgFactory.AnimationTiming(); t.Set("frame", _frame); return t; }, EditTiming,
            () => animation.Arr("timings").Elements.Sort((a, b) => a.Int("frame").CompareTo(b.Int("frame"))));
        var sheetScroll = new ScrollViewer { Content = _sheet, Height = 168, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Form.Checkerboard };
        var bottom = Form.Columns([1.5, 1], Form.Group(L.T("Planche (cliquez un motif, puis cliquez dans la scène)"), sheetScroll), Form.Group(L.T("Sons et flashs"), timings));
        bottom.Margin = new Thickness(0, 10, 0, 0);
        SetDock(bottom, Dock.Bottom);
        Children.Add(bottom);

        // ---- Droite : outils et cellule ----
        var tools = new WrapPanel();
        foreach (var button in new[]
                 {
                     Form.Button(L.T("▶ Lire"), Play, L.T("Lire l'animation avec ses sons")), Form.Button(L.T("Image précédente"), PastePrevious, L.T("Recopier l'image précédente dans celle-ci")),
                     Form.Button(L.T("Copier"), () => _frameClipboard = [Cells(_frame)]), Form.Button(L.T("Coller"), PasteFrame), Form.Button(L.T("Vider"), () => { Store(_frame, [], 0); _cell = -1; Draw(); }),
                     Form.Button(L.T("Interpoler…"), Tween, L.T("Calculer les images intermédiaires")), Form.Button(L.T("Modifier en série…"), Batch, L.T("Changer une valeur sur plusieurs images"))
                 })
        {
            button.Margin = new Thickness(0, 0, 6, 6);
            tools.Children.Add(button);
        }
        var right = Form.Scroll(Form.Stack(tools, _cellPanel));
        right.Width = 270;
        right.Margin = new Thickness(12, 0, 0, 0);
        SetDock(right, Dock.Right);
        Children.Add(right);
        _frameList.Margin = new Thickness(0, 0, 12, 0);
        SetDock(_frameList, Dock.Left);
        Children.Add(_frameList);
        Children.Add(new Viewbox { Child = _stage, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });

        LoadSheet();
        FillFrames();
        _frameList.SelectionChanged += (_, _) => { if (_frameList.SelectedIndex >= 0) { _frame = _frameList.SelectedIndex; if (!_timer.IsEnabled) _cell = -1; Draw(); } };
        _stage.MouseLeftButtonDown += StageDown;
        _stage.MouseMove += StageMove;
        _stage.MouseLeftButtonUp += (_, _) => { _grab = null; _stage.ReleaseMouseCapture(); ShowCell(); };
        _stage.KeyDown += StageKey;
        _timer.Tick += (_, _) => Tick();
        Unloaded += (_, _) => _timer.Stop();
        Draw();
    }

    // ---- Données ----
    private RubyArray Frames => _animation.Arr("frames");
    private int FrameMax => Math.Max(1, _animation.Int("frame_max", 1));

    private void SyncFrames()
    {
        while (Frames.Count < FrameMax) Frames.Elements.Add(RpgFactory.AnimationFrame());
        if (Frames.Count > FrameMax) Frames.Elements.RemoveRange(FrameMax, Frames.Count - FrameMax);
        _frame = Math.Min(_frame, FrameMax - 1);
    }

    /// <summary>Cellules d'une image, huit valeurs par cellule.</summary>
    private short[] Cells(int frame)
    {
        var data = Frames[frame];
        var count = data.Int("cell_max");
        var result = new short[count * 8];
        if (count == 0 || data.GetInstanceVariable("cell_data") is not RubyUserDefined raw) return result;
        var table = RgssTable.FromBytes(raw.Data);
        for (var i = 0; i < count; i++) for (var k = 0; k < 8; k++) result[i * 8 + k] = table[i, k];
        return result;
    }

    private void Store(int frame, short[] cells, int count)
    {
        // Les cellules vides en fin d'image ne sont pas conservées.
        while (count > 0 && cells[(count - 1) * 8 + Pattern] < 0) count--;
        var data = (RubyObject)Frames[frame];
        data.Set("cell_max", count);
        if (count == 0) { data.Set("cell_data", RpgFactory.EmptyCells()); return; }
        var table = new RgssTable(count, 8);
        for (var i = 0; i < count; i++) for (var k = 0; k < 8; k++) table[i, k] = cells[i * 8 + k];
        data.Set("cell_data", RpgFactory.Table(table));
    }

    // ---- Affichage ----
    private void FillFrames()
    {
        _frameList.Items.Clear();
        for (var i = 0; i < FrameMax; i++) _frameList.Items.Add(new ListBoxItem { Content = $"#{i + 1:D3}", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0) });
        _frameList.SelectedIndex = _frame;
    }

    private void LoadSheet()
    {
        var c = _window.Context;
        _image = ImageStore.TryLoad(c.Resolver.ResolveAsset("Graphics", "Animations", _animation.Str("animation_name")), _animation.Int("animation_hue"));
        _sheet.Children.Clear();
        for (var i = 0; i < PatternCount; i++)
        {
            var index = i;
            var button = new RadioButton { Content = new Image { Source = CellImage(i), Width = 62, Height = 62 }, GroupName = "AnimationSheet", IsChecked = i == _sheetPattern, ToolTip = L.F($"Motif {i + 1}"), Padding = new Thickness(2) };
            button.SetResourceReference(StyleProperty, "ToolToggleStyle");
            button.Checked += (_, _) => _sheetPattern = index;
            _sheet.Children.Add(button);
        }
        if (_image == null) _sheet.Children.Add(Form.Muted(_animation.Str("animation_name").Length == 0 ? L.T("Choisissez une planche pour placer des cellules.") : L.T("Planche introuvable."), new Thickness(8)));
        SoundPlayer.Preload(_animation.Arr("timings").Elements.Select(t => c.Resolver.ResolveAudio("SE", t.Obj("se").Str("name"))));
    }
    private int PatternCount => _image == null ? 0 : _image.PixelWidth / 192 * (_image.PixelHeight / 192);
    private BitmapSource? CellImage(int pattern) => ImageStore.Crop(_image, pattern % 5 * 192, pattern / 5 * 192, 192, 192);

    private Point Origin()
    {
        var battler = Target();
        double height = battler?.PixelHeight ?? 160;
        return _animation.Int("position") switch { 0 => new(StageWidth / 2, StageHeight / 2 - height / 2), 2 => new(StageWidth / 2, StageHeight / 2 + height / 2), _ => new(StageWidth / 2, StageHeight / 2) };
    }
    private BitmapSource? Target() => ImageStore.TryLoad(_window.Context.Resolver.ResolveAsset("Graphics", "Battlers", _window.Data.System.Str("battler_name")), _window.Data.System.Int("battler_hue"));

    private void Draw()
    {
        _stage.Children.Clear();
        if (_animation.Int("position") != 3 && Target() is { } battler) Place(new Image { Source = battler, IsHitTestVisible = false, Opacity = 0.85 }, StageWidth / 2.0 - battler.PixelWidth / 2.0, StageHeight / 2.0 - battler.PixelHeight / 2.0);
        var origin = Origin();
        foreach (var (a, b) in new[] { (new Point(origin.X, 0), new Point(origin.X, StageHeight)), (new Point(0, origin.Y), new Point(StageWidth, origin.Y)) })
            if (!_timer.IsEnabled) _stage.Children.Add(new System.Windows.Shapes.Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), IsHitTestVisible = false });
        var cells = Cells(_frame);
        for (var i = 0; i < cells.Length / 8; i++)
        {
            var index = i;
            int pattern = cells[i * 8 + Pattern];
            if (pattern < 0) continue;
            var scale = cells[i * 8 + Zoom] / 100.0;
            var image = new Image
            {
                Source = CellImage(pattern), Width = 192, Height = 192, Opacity = cells[i * 8 + Opacity_] / 255.0, RenderTransformOrigin = new Point(0.5, 0.5), Tag = index,
                RenderTransform = new TransformGroup { Children = { new ScaleTransform(cells[i * 8 + Mirror] == 1 ? -scale : scale, scale), new RotateTransform(-cells[i * 8 + Angle]) } }
            };
            double x = origin.X + cells[i * 8 + X], y = origin.Y + cells[i * 8 + Y];
            Place(image, x - 96, y - 96);
            if (_timer.IsEnabled) continue;
            var frame = new Border { Width = 192 * scale, Height = 192 * scale, IsHitTestVisible = false, BorderThickness = new Thickness(index == _cell ? 2 : 1), BorderBrush = index == _cell ? Brushes.Gold : new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                Child = new TextBlock { Text = (i + 1).ToString(), Foreground = Brushes.White, Margin = new Thickness(4, 1, 0, 0), FontSize = 12 } };
            Place(frame, x - 96 * scale, y - 96 * scale);
        }
        Place(_screenFlash, 0, 0);
        if (!_timer.IsEnabled) ShowCell();
    }
    private void Place(FrameworkElement element, double x, double y) { Canvas.SetLeft(element, x); Canvas.SetTop(element, y); _stage.Children.Add(element); }

    private void ShowCell()
    {
        var cells = Cells(_frame);
        if (_cell < 0 || _cell >= cells.Length / 8)
        {
            _cellPanel.Content = Form.Muted(L.F($"Image {_frame + 1} · {cells.Length / 8} cellule(s).\nCliquez une cellule pour la régler, ou un endroit vide pour en ajouter une. Suppr : retirer. Flèches : déplacer d'un pixel."));
            return;
        }
        Ref V(int k) => new(() => new RubyFixnum(Cells(_frame)[_cell * 8 + k]), v => { var edited = Cells(_frame); edited[_cell * 8 + k] = (short)v.AsInt(); Store(_frame, edited, edited.Length / 8); Draw(); });
        // Le motif est présenté à partir de 1, comme sur la planche.
        var pattern = new Ref(() => new RubyFixnum(V(Pattern).Int + 1), v => V(Pattern).Int = v.AsInt() - 1);
        _cellPanel.Content = Form.Group(L.F($"Cellule {_cell + 1}"), Form.Stack(Form.Fields(2,
                Form.Field(L.T("Motif"), Form.Number(pattern, 1, Math.Max(1, PatternCount))), Form.Field(L.T("Opacité"), Form.Number(V(Opacity_), 0, 255)), Form.Field("X", Form.Number(V(X), -320, 320)), Form.Field("Y", Form.Number(V(Y), -240, 240)),
                Form.Field("Zoom %", Form.Number(V(Zoom), 20, 800)), Form.Field(L.T("Angle"), Form.Number(V(Angle), 0, 360))),
            Form.Field(L.T("Fusion"), Form.Combo(V(Blend), CommandSummary.BlendTypes)), Form.Check(L.T("Miroir horizontal"), new Ref(() => RpgFactory.B(V(Mirror).Int == 1), v => V(Mirror).Int = v.AsBool() ? 1 : 0)),
            Form.Button(L.T("Retirer la cellule"), RemoveCell)));
    }

    // ---- Souris et clavier ----
    private int CellAt(Point p)
    {
        var cells = Cells(_frame);
        var origin = Origin();
        for (var i = cells.Length / 8 - 1; i >= 0; i--)
        {
            if (cells[i * 8 + Pattern] < 0) continue;
            var half = 96 * cells[i * 8 + Zoom] / 100.0;
            if (Math.Abs(p.X - origin.X - cells[i * 8 + X]) <= half && Math.Abs(p.Y - origin.Y - cells[i * 8 + Y]) <= half) return i;
        }
        return -1;
    }

    private void StageDown(object sender, MouseButtonEventArgs e)
    {
        if (_timer.IsEnabled) { Stop(); return; }
        _stage.Focus();
        var p = e.GetPosition(_stage);
        var origin = Origin();
        // Alt ou double-clic : ajouter même au-dessus d'une cellule existante.
        var hit = e.ClickCount == 2 || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) ? -1 : CellAt(p);
        var cells = Cells(_frame);
        if (hit < 0)
        {
            if (PatternCount == 0 || cells.Length / 8 >= 16) return;
            hit = cells.Length / 8;
            cells = [.. cells, (short)Math.Min(_sheetPattern, PatternCount - 1), (short)(p.X - origin.X), (short)(p.Y - origin.Y), 100, 0, 0, 255, 1];
            Store(_frame, cells, hit + 1);
        }
        _cell = hit;
        _grab = new Point(p.X - cells[hit * 8 + X], p.Y - cells[hit * 8 + Y]);
        _stage.CaptureMouse();
        Draw();
    }
    private void StageMove(object sender, MouseEventArgs e)
    {
        if (_grab is not { } grab || _cell < 0) return;
        var p = e.GetPosition(_stage);
        MoveCell((int)(p.X - grab.X), (int)(p.Y - grab.Y));
    }
    private void MoveCell(int x, int y)
    {
        var cells = Cells(_frame);
        cells[_cell * 8 + X] = (short)Math.Clamp(x, -320, 320);
        cells[_cell * 8 + Y] = (short)Math.Clamp(y, -240, 240);
        Store(_frame, cells, cells.Length / 8);
        Draw();
    }
    private void StageKey(object sender, KeyEventArgs e)
    {
        if (_cell < 0) return;
        var cells = Cells(_frame);
        if (_cell >= cells.Length / 8) return;
        int x = cells[_cell * 8 + X], y = cells[_cell * 8 + Y], step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 8 : 1;
        switch (e.Key)
        {
            case Key.Delete: RemoveCell(); break;
            case Key.Left: MoveCell(x - step, y); break;
            case Key.Right: MoveCell(x + step, y); break;
            case Key.Up: MoveCell(x, y - step); break;
            case Key.Down: MoveCell(x, y + step); break;
            default: return;
        }
        e.Handled = true;
    }
    private void RemoveCell()
    {
        var cells = Cells(_frame).ToList();
        if (_cell < 0 || _cell >= cells.Count / 8) return;
        cells.RemoveRange(_cell * 8, 8);
        Store(_frame, [.. cells], cells.Count / 8);
        _cell = -1;
        Draw();
    }

    // ---- Outils ----
    private void PastePrevious()
    {
        if (_frame == 0) return;
        var cells = Cells(_frame - 1);
        Store(_frame, cells, cells.Length / 8);
        Draw();
    }
    private void PasteFrame()
    {
        if (_frameClipboard is not { Count: > 0 } copied) return;
        Store(_frame, copied[0], copied[0].Length / 8);
        Draw();
    }

    private static string[] BatchFields => [L.T("Motif"), "X", "Y", "Zoom %", L.T("Angle"), L.T("Miroir"), L.T("Opacité"), L.T("Fusion")];
    private void Tween()
    {
        var o = RpgFactory.Ints(1, FrameMax, 1, 16);
        var transform = RpgFactory.A(RubyBool.True, RubyBool.True, RubyBool.True);
        var body = Form.Stack(
            Form.Fields(4, Form.Field(L.T("De l'image"), Form.Number(Ref.At(o.Elements, 0), 1, FrameMax, 74)), Form.Field(L.T("à"), Form.Number(Ref.At(o.Elements, 1), 1, FrameMax, 74)), Form.Field(L.T("Cellules"), Form.Number(Ref.At(o.Elements, 2), 1, 16, 74)), Form.Field(L.T("à"), Form.Number(Ref.At(o.Elements, 3), 1, 16, 74))),
            Form.Group(L.T("Valeurs interpolées"), Form.Stack(Form.Check(L.T("Motif"), Ref.At(transform.Elements, 0)), Form.Check(L.T("Position, zoom et angle"), Ref.At(transform.Elements, 1)), Form.Check(L.T("Opacité et fusion"), Ref.At(transform.Elements, 2)))));
        if (!new ContentWindow(L.T("Interpolation"), body, 460, 380, L.T("Calcule les images situées entre la première et la dernière.")).ShowFor(_window)) return;
        int from = o[0].AsInt() - 1, to = o[1].AsInt() - 1;
        if (to - from < 2) return;
        short[] a = Cells(from), b = Cells(to);
        var last = Math.Min(o[3].AsInt(), Math.Min(a.Length, b.Length) / 8);
        for (var f = from + 1; f < to; f++)
        {
            var cells = Cells(f).ToList();
            while (cells.Count < last * 8) cells.AddRange([-1, 0, 0, 100, 0, 0, 255, 1]);
            for (var i = o[2].AsInt() - 1; i < last; i++)
            {
                if (a[i * 8] < 0 || b[i * 8] < 0) continue;
                if (cells[i * 8] < 0) for (var k = 0; k < 8; k++) cells[i * 8 + k] = a[i * 8 + k];
                for (var k = 0; k < 8; k++)
                {
                    if (!transform[k switch { Pattern => 0, Opacity_ or Blend => 2, _ => 1 }].AsBool()) continue;
                    cells[i * 8 + k] = k is Mirror or Blend ? a[i * 8 + k] : (short)Math.Round(a[i * 8 + k] + (b[i * 8 + k] - a[i * 8 + k]) * (double)(f - from) / (to - from));
                }
            }
            Store(f, [.. cells], cells.Count / 8);
        }
        Draw();
    }

    private void Batch()
    {
        var o = RpgFactory.Ints(1, FrameMax, 1, 16, 6, 0, 255);
        var body = Form.Stack(
            Form.Fields(4, Form.Field(L.T("De l'image"), Form.Number(Ref.At(o.Elements, 0), 1, FrameMax, 74)), Form.Field(L.T("à"), Form.Number(Ref.At(o.Elements, 1), 1, FrameMax, 74)), Form.Field(L.T("Cellules"), Form.Number(Ref.At(o.Elements, 2), 1, 16, 74)), Form.Field(L.T("à"), Form.Number(Ref.At(o.Elements, 3), 1, 16, 74))),
            Form.Fields(3, Form.Field(L.T("Valeur"), Form.Combo(Ref.At(o.Elements, 4), BatchFields)), Form.Field(L.T("Opération"), Form.Combo(Ref.At(o.Elements, 5), [L.T("Fixer à"), L.T("Ajouter")])), Form.Field(L.T("Nombre"), Form.Number(Ref.At(o.Elements, 6), -999, 999))));
        if (!new ContentWindow(L.T("Modifier en série"), body, 480, 330).ShowFor(_window)) return;
        var k = o[4].AsInt();
        (int Min, int Max) range = k switch { Pattern => (0, Math.Max(0, PatternCount - 1)), X => (-320, 320), Y => (-240, 240), Zoom => (20, 800), Angle => (0, 360), Mirror => (0, 1), Opacity_ => (0, 255), _ => (0, 2) };
        var amount = o[6].AsInt() - (k == Pattern && o[5].AsInt() == 0 ? 1 : 0);
        for (var f = o[0].AsInt() - 1; f < o[1].AsInt(); f++)
        {
            var cells = Cells(f);
            for (var i = o[2].AsInt() - 1; i < Math.Min(o[3].AsInt(), cells.Length / 8); i++)
                if (cells[i * 8] >= 0) cells[i * 8 + k] = (short)Math.Clamp(o[5].AsInt() == 0 ? amount : cells[i * 8 + k] + amount, range.Min, range.Max);
            Store(f, cells, cells.Length / 8);
        }
        Draw();
    }

    // ---- Sons, flashs, lecture ----
    private static string TimingText(RubyValue t)
    {
        var se = t.Obj("se").Str("name");
        var flash = t.Int("flash_scope") switch { 1 => L.T(" · flash cible"), 2 => L.T(" · flash écran"), 3 => L.T(" · cible masquée"), _ => "" };
        return $"#{t.Int("frame") + 1:D3}  {(se.Length > 0 ? se : L.T("(aucun son)"))}{flash}{t.Int("condition") switch { 1 => L.T(" · si touché"), 2 => L.T(" · si raté"), _ => "" }}";
    }

    private bool EditTiming(RubyObject t, Window? owner)
    {
        Ref R(string n) => Ref.Of(t, n);
        var frame = new Ref(() => new RubyFixnum(R("frame").Int + 1), v => R("frame").Int = v.AsInt() - 1);
        var color = Form.ColorSliders(R("flash_color"));
        color.IsEnabled = R("flash_scope").Int is 1 or 2;
        var body = Form.Stack(Form.Columns([1, 2.4, 1.6], Form.Field(L.T("Image", "animation"), Form.Number(frame, 1, FrameMax)), Form.Field(L.T("Son (SE)"), Form.Audio(R("se"), _window.Context, "SE")), Form.Field(L.T("Condition"), Form.Combo(R("condition"), [L.T("Aucune"), L.T("Si touché"), L.T("Si raté")]))),
            Form.Group(L.T("Flash"), Form.Stack(Form.Radios(R("flash_scope"), () => color.IsEnabled = R("flash_scope").Int is 1 or 2, L.T("Aucun"), L.T("Cible"), L.T("Écran"), L.T("Masquer la cible")), color, Form.Field(L.T("Durée en frames"), Form.Number(R("flash_duration"), 1, 200)))));
        return new ContentWindow(L.T("Son et flash"), body, 620, 540).ShowFor(owner);
    }

    private void Play()
    {
        if (_timer.IsEnabled) { Stop(); return; }
        _frame = 0;
        _cell = -1;
        _timer.Start();
        ShowPlayingFrame();
    }
    private void Stop()
    {
        _timer.Stop();
        _screenFlash.Fill = null;
        _frameList.SelectedIndex = _frame;
        Draw();
    }
    private void Tick()
    {
        if (++_frame >= FrameMax) { _frame = 0; Stop(); return; }
        ShowPlayingFrame();
    }
    private void ShowPlayingFrame()
    {
        _flashOpacity = Math.Max(0, _flashOpacity - _flashStep);
        _screenFlash.Opacity = _flashOpacity;
        foreach (var t in _animation.Arr("timings").Elements.Where(t => t.Int("frame") == _frame))
        {
            var se = t.Obj("se");
            SoundPlayer.Play(_window.Context.Resolver.ResolveAudio("SE", se.Str("name")), se.Int("volume", 80), se.Int("pitch", 100));
            if (t.Int("flash_scope") is not (1 or 2) || t.GetInstanceVariable("flash_color") is not RubyUserDefined raw) continue;
            var color = RgssColor.FromBytes(raw.Data);
            _screenFlash.Fill = new SolidColorBrush(Color.FromRgb((byte)color.Red, (byte)color.Green, (byte)color.Blue));
            _flashOpacity = color.Alpha / 255 * (t.Int("flash_scope") == 2 ? 0.8 : 0.4);
            _flashStep = _flashOpacity / Math.Max(1, t.Int("flash_duration"));
            _screenFlash.Opacity = _flashOpacity;
        }
        Draw();
    }
}
