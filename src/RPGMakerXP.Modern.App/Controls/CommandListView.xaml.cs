using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Ui;

namespace RPGMakerXP.Modern.Controls;

/// <summary>
/// Contenu d'une page d'événement, d'un événement commun ou d'une page de combat. Modifie directement la liste native
/// qui lui est confiée et tient son propre historique ; c'est la fenêtre hôte qui valide ou abandonne l'ensemble.
/// </summary>
public partial class CommandListView : UserControl
{
    private static IReadOnlyList<EventCommandEdit>? _clipboard; // partagé entre toutes les fenêtres, comme dans RMXP
    private RubyArray? _list;
    private EditorContext? _context;
    private readonly Stack<List<RubyValue>> _undo = new(), _redo = new();

    public event Action? Changed;

    public CommandListView()
    {
        InitializeComponent();
        CommandList.ContextMenu = BuildMenu();
    }

    public void Bind(RubyArray list, EditorContext context)
    {
        if (!ReferenceEquals(list, _list)) { _undo.Clear(); _redo.Clear(); }
        _list = list;
        _context = context;
        EventCommandList.RepairLegacy(list);
        if (list.Count == 0 || EventCommandList.Code(list[^1]) != 0) list.Elements.Add(RpgFactory.Command(0));
        Refresh(0);
    }

    private EventCommand? Selected => CommandList.SelectedItem as EventCommand;

    private void Refresh(int rawIndex)
    {
        if (_list == null) return;
        var rows = RpgMakerDecoder.DecodeCommandRows(_list, _context?.Names);
        CommandList.ItemsSource = rows;
        var count = rows.Count(r => r.Code != 0);
        CountText.Text = count == 1 ? L.T("1 ligne") : L.F($"{count} lignes");
        var row = rows.LastOrDefault(r => r.RawIndex <= rawIndex) ?? rows.FirstOrDefault();
        CommandList.SelectedItem = row;
        if (row == null) return;
        CommandList.ScrollIntoView(row);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (IsKeyboardFocusWithin || Keyboard.FocusedElement is null or Window) (CommandList.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem)?.Focus();
        });
    }

    /// <summary>Exécute une modification ; en cas d'erreur la liste retrouve son état antérieur.</summary>
    private void Change(Func<RubyArray, int> action)
    {
        if (_list == null) return;
        var before = _list.Elements.Select(e => e.DeepClone()).ToList();
        try
        {
            var select = action(_list);
            _undo.Push(before);
            _redo.Clear();
            Refresh(select);
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.IO.InvalidDataException)
        {
            _list.Elements.Clear();
            _list.Elements.AddRange(before);
            Refresh(Selected?.RawIndex ?? 0);
            ModernDialog.Show(Window.GetWindow(this), L.F($"La modification a été annulée :\n{ex.Message}"), L.T("Commande"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Restore(Stack<List<RubyValue>> from, Stack<List<RubyValue>> to)
    {
        if (_list == null || from.Count == 0) return;
        var select = Selected?.RawIndex ?? 0;
        to.Push(_list.Elements.Select(e => e.DeepClone()).ToList());
        _list.Elements.Clear();
        _list.Elements.AddRange(from.Pop());
        Refresh(select);
        Changed?.Invoke();
    }

    // Point d'insertion : avant la ligne choisie, au niveau d'indentation attendu.
    private (int Index, int Indent) InsertionPoint()
    {
        if (Selected is not { } row) return (_list!.Count - 1, 0);
        if (row.Code == 0) return (row.RawIndex, row.Indent);
        var index = EventCommandList.OwnerIndex(_list!, row.RawIndex);
        // Sur « Sinon », « Fin »… l'insertion se fait à la fin de la branche précédente.
        if (row.Code is 402 or 403 or 411 or 601 or 602 or 603) return (row.RawIndex + 1, row.Indent + 1);
        if (row.Code is 404 or 412 or 413 or 604) return (row.RawIndex + 1, row.Indent);
        return (index, EventCommandList.Indent(_list![index]));
    }

    private void InsertNew()
    {
        if (_list == null || _context == null) return;
        var picker = new EventCommandPickerWindow(_context.InTroop) { Owner = Window.GetWindow(this) };
        if (picker.ShowDialog() != true || picker.SelectedCode is not { } code) return;
        var (index, indent) = InsertionPoint();
        if (EventCommandEditorWindow.Edit(Window.GetWindow(this), _context, EventCommandRegistry.CreateDefault(code) with { Indent = indent }) is not { } command) return;
        Change(list =>
        {
            var count = EventCommandList.Insert(list, index, command);
            // Après un bloc à branches, on se place dans la première branche ; sinon juste après la commande.
            return code is 111 or 112 ? index + 1 : code is 102 or 301 && count > 1 ? index + 2 : index + count;
        });
    }

    private void EditSelected()
    {
        if (_list == null || _context == null) return;
        if (Selected is not { Code: not 0 } row) { InsertNew(); return; }
        var index = EventCommandList.OwnerIndex(_list, row.RawIndex);
        var original = EventCommandList.ToEdit(_list[index]);
        if (!CommandForms.HasForm(original.Code)) return;
        original = original.Code switch
        {
            101 or 108 or 355 => original with { Parameters = [new RubyString(EventCommandList.ReadText(_list, index))] },
            111 => original with { HasElse = EventCommandList.HasElse(_list, index) },
            302 => original with { Goods = EventCommandList.ReadGoods(_list, index) },
            _ => original
        };
        if (EventCommandEditorWindow.Edit(Window.GetWindow(this), _context, original) is { } edited)
            Change(list => { EventCommandList.Replace(list, index, edited); return index; });
    }

    // Débuts de blocs sélectionnés, sans ceux déjà contenus dans un autre bloc sélectionné.
    private List<int> SelectedBlocks()
    {
        var starts = new List<int>();
        var covered = -1;
        foreach (var raw in CommandList.SelectedItems.OfType<EventCommand>().Where(r => r.Code != 0)
                     .Select(r => EventCommandList.OwnerIndex(_list!, r.RawIndex)).Distinct().Order())
        {
            if (raw <= covered) continue;
            starts.Add(raw);
            covered = EventCommandList.BlockEnd(_list!, raw);
        }
        return starts;
    }

    private void Copy()
    {
        if (_list == null) return;
        var copied = new List<EventCommandEdit>();
        int? indent = null;
        foreach (var block in SelectedBlocks().Select(start => EventCommandList.Copy(_list, start)))
        {
            // Tous les blocs copiés sont ramenés au niveau du premier.
            indent ??= block[0].Indent;
            copied.AddRange(block.Select(c => c with { Indent = c.Indent - block[0].Indent + indent.Value }));
        }
        if (copied.Count > 0) _clipboard = copied;
    }

    private void Delete()
    {
        var starts = _list == null ? [] : SelectedBlocks();
        if (starts.Count == 0) return;
        Change(list =>
        {
            foreach (var start in Enumerable.Reverse(starts)) EventCommandList.Delete(list, start);
            return starts[0];
        });
    }

    private void Paste()
    {
        if (_list == null || _clipboard is not { Count: > 0 } clipboard) return;
        var (index, indent) = InsertionPoint();
        Change(list => { EventCommandList.Paste(list, index, clipboard, indent); return index + clipboard.Count; });
    }

    private void Move(int direction)
    {
        if (_list == null || Selected is not { Code: not 0 } row) return;
        var from = EventCommandList.OwnerIndex(_list, row.RawIndex);
        var indent = EventCommandList.Indent(_list[from]);
        var neighbor = direction > 0 ? EventCommandList.BlockEnd(_list, from) + 1 : from - 1;
        if (neighbor < 0 || neighbor >= _list.Count) return;
        neighbor = EventCommandList.OwnerIndex(_list, neighbor);
        // On reste dans la même branche.
        if (EventCommandList.Code(_list[neighbor]) == 0 || EventCommandList.Indent(_list[neighbor]) != indent || neighbor == from ||
            (direction < 0 && EventCommandList.BlockEnd(_list, neighbor) != from - 1)) return;
        Change(list =>
        {
            var size = EventCommandList.BlockEnd(list, neighbor) - neighbor + 1;
            EventCommandList.Move(list, from, neighbor);
            return direction > 0 ? from + size : neighbor;
        });
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        MenuItem Item(string header, string gesture, Action action)
        {
            var item = new MenuItem { Header = header, InputGestureText = gesture };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }
        Item(L.T("Insérer…"), L.T("Entrée"), InsertNew);
        var edit = Item(L.T("Modifier…"), L.T("Espace"), EditSelected);
        menu.Items.Add(new Separator());
        var undo = Item(L.T("Annuler"), "Ctrl+Z", () => Restore(_undo, _redo));
        var redo = Item(L.T("Rétablir"), "Ctrl+Y", () => Restore(_redo, _undo));
        menu.Items.Add(new Separator());
        var cut = Item(L.T("Couper"), "Ctrl+X", () => { Copy(); Delete(); });
        var copy = Item(L.T("Copier"), "Ctrl+C", Copy);
        var paste = Item(L.T("Coller"), "Ctrl+V", Paste);
        var delete = Item(L.T("Supprimer"), L.T("Suppr"), Delete);
        menu.Items.Add(new Separator());
        var up = Item(L.T("Monter"), "Alt+↑", () => Move(-1));
        var down = Item(L.T("Descendre"), "Alt+↓", () => Move(1));
        menu.Items.Add(new Separator());
        Item(L.T("Tout sélectionner"), "Ctrl+A", CommandList.SelectAll);
        menu.Opened += (_, _) =>
        {
            var any = CommandList.SelectedItems.OfType<EventCommand>().Any(c => c.Code != 0);
            foreach (var item in new[] { edit, cut, copy, delete, up, down }) item.IsEnabled = any;
            paste.IsEnabled = _clipboard is { Count: > 0 };
            undo.IsEnabled = _undo.Count > 0;
            redo.IsEnabled = _redo.Count > 0;
        };
        return menu;
    }

    private void CommandList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || ItemsControl.ContainerFromElement(CommandList, (DependencyObject)e.OriginalSource) == null) return;
        EditSelected();
        e.Handled = true;
    }

    private void CommandList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(CommandList, e.OriginalSource as DependencyObject) is not ListBoxItem item) return;
        if (!item.IsSelected) { CommandList.UnselectAll(); item.IsSelected = true; }
        item.Focus();
        e.Handled = true; // conserve la sélection multiple
        CommandList.ContextMenu!.PlacementTarget = CommandList;
        CommandList.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        CommandList.ContextMenu.IsOpen = true;
    }

    private void CommandList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        Action? action = (Keyboard.Modifiers, key) switch
        {
            (ModifierKeys.None, Key.Enter) => InsertNew,
            (ModifierKeys.None, Key.Space) => EditSelected,
            (ModifierKeys.None, Key.Delete) => Delete,
            (ModifierKeys.Control, Key.X) => () => { Copy(); Delete(); },
            (ModifierKeys.Control, Key.C) => Copy,
            (ModifierKeys.Control, Key.V) => Paste,
            (ModifierKeys.Control, Key.Z) => () => Restore(_undo, _redo),
            (ModifierKeys.Control, Key.Y) => () => Restore(_redo, _undo),
            (ModifierKeys.Alt, Key.Up) => () => Move(-1),
            (ModifierKeys.Alt, Key.Down) => () => Move(1),
            _ => null
        };
        if (action == null) return;
        e.Handled = true;
        action();
    }
}
