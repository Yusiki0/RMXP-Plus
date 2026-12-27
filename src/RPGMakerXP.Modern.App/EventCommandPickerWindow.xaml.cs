using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern;

public partial class EventCommandPickerWindow : Window
{
    private readonly List<EventCommandDefinition> _definitions;
    private readonly ObservableCollection<CategoryItem> _categories = [];
    private readonly ObservableCollection<EventCommandDefinition> _visibleCommands = [];
    private bool _updating;

    private sealed record CategoryItem(string Name, Geometry Icon, int Count);

    public int? SelectedCode { get; private set; }

    private static string? _lastCategory;

    public EventCommandPickerWindow(bool inTroop = false)
    {
        InitializeComponent();
        _definitions = EventCommandRegistry.Supported.ToList();
        CategoryList.ItemsSource = _categories;
        CommandItems.ItemsSource = _visibleCommands;
        foreach (var category in _definitions.Select(d => d.Category).Distinct().OrderBy(CategorySort).ThenBy(c => c))
        {
            _categories.Add(new CategoryItem(
                category,
                CategoryIcon(category),
                _definitions.Count(d => d.Category == category)));
        }
        CategoryList.SelectedItem = _categories.FirstOrDefault(c => c.Name == (_lastCategory ?? (inTroop ? "Combat" : null))) ?? _categories.FirstOrDefault();
        Loaded += (_, _) => SearchBox.Focus();
    }

    private static int CategorySort(string category) => category switch
    {
        "Messages" or "Dialogue" => 0,
        "Flux" or "Flow" => 1,
        "Données" or "Data" => 2,
        "Déplacement" or "Movement" => 3,
        "Écran" or "Screen" => 4,
        "Audio" => 5,
        "Combat" or "Battle" => 6,
        "Script" => 7,
        _ => 8
    };

    private void CategoryList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshCommands();
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshCommands();

    private void RefreshCommands()
    {
        if (_updating || CommandItems is null) return;
        _updating = true;
        try
        {
            _visibleCommands.Clear();
            var category = (CategoryList.SelectedItem as CategoryItem)?.Name;
            var search = SearchBox.Text.Trim();
            var filtered = _definitions.Where(d =>
                (string.IsNullOrEmpty(search) || d.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) || d.Code.ToString().Contains(search, StringComparison.Ordinal)) &&
                (!string.IsNullOrEmpty(search) || category is null || d.Category == category));
            foreach (var item in filtered.OrderBy(d => d.Name)) _visibleCommands.Add(item);
            CommandCountText.Text = _visibleCommands.Count == 1
                ? "1 commande"
                : $"{_visibleCommands.Count} commandes";
            if (_visibleCommands.Count > 0) CommandItems.SelectedIndex = 0;
            else ClearDetails();
        }
        finally { _updating = false; }
    }

    private void CommandItems_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CommandItems.SelectedItem is not EventCommandDefinition definition) { ClearDetails(); return; }
        DetailName.Text = definition.Name;
        DetailCategory.Text = definition.Category.ToUpperInvariant();
        DetailIconPath.Data = CategoryIcon(definition.Category);
        DetailCode.Text = $"Code natif : {definition.Code}";
        DetailDescription.Text = DescriptionFor(definition.Code);
    }

    private static Geometry CategoryIcon(string category) => Geometry.Parse(category switch
    {
        "Messages" or "Dialogue" => "M 3,4 L 21,4 L 21,17 L 12,17 L 7,21 L 7,17 L 3,17 Z M 7,9 L 17,9 M 7,13 L 14,13",
        "Flux" or "Flow" => "M 4,4 L 12,4 L 12,10 L 20,10 M 16,6 L 20,10 L 16,14 M 12,10 L 12,18 L 4,18 M 4,15 L 4,21 M 1,18 L 7,18",
        "Données" or "Data" => "M 4,6 C 4,3 20,3 20,6 L 20,18 C 20,21 4,21 4,18 Z M 4,6 C 4,9 20,9 20,6 M 4,12 C 4,15 20,15 20,12",
        "Déplacement" or "Movement" => "M 4,5 L 8,3 L 12,5 L 16,3 L 20,5 L 20,19 L 16,21 L 12,19 L 8,21 L 4,19 Z M 8,3 L 8,21 M 16,3 L 16,21 M 12,5 L 12,19",
        "Écran" or "Screen" => "M 3,4 L 21,4 L 21,17 L 3,17 Z M 8,21 L 16,21 M 12,17 L 12,21 M 7,9 L 11,9 M 7,12 L 16,12",
        "Audio" => "M 4,10 L 8,10 L 14,5 L 14,19 L 8,14 L 4,14 Z M 18,9 C 20,11 20,13 18,15 M 20,6 C 24,10 24,14 20,18",
        "Combat" or "Battle" => "M 4,4 L 10,10 M 14,14 L 20,20 M 17,3 L 21,7 L 14,14 L 10,10 Z M 3,17 L 7,21 L 14,14 L 10,10 Z",
        "Acteurs" => "M 12,3 A 4,4 0 1 1 12,11 A 4,4 0 1 1 12,3 M 4,21 C 4,16 8,14 12,14 C 16,14 20,16 20,21",
        "Script" => "M 8,5 L 3,12 L 8,19 M 16,5 L 21,12 L 16,19 M 14,3 L 10,21",
        _ => "M 4,4 L 20,4 L 20,20 L 4,20 Z M 8,8 L 16,8 M 8,12 L 16,12 M 8,16 L 13,16"
    });

    private static string DescriptionFor(int code) => code switch
    {
        101 => "Affiche un message dans la fenêtre de dialogue.",
        106 => "Suspend l'exécution de l'événement pendant un nombre de frames.",
        108 => "Ajoute un commentaire à la liste de commandes.",
        111 => "Démarre une branche conditionnelle. Les marqueurs de branche sont gérés par l'éditeur.",
        112 => "Démarre une boucle. La commande de fin est gérée par l'éditeur.",
        121 => "Active ou désactive un ou plusieurs interrupteurs.",
        122 => "Modifie une ou plusieurs variables selon une opération native.",
        123 => "Active ou désactive un interrupteur local A, B, C ou D.",
        355 => "Exécute du code Ruby RGSS.",
        _ => Ui.CommandForms.Hint(code) is { Length: > 0 } hint ? hint
            : Ui.CommandForms.HasForm(code) ? "Ouvre ses réglages avant l'insertion." : "S'insère directement : cette commande n'a pas de réglage."
    };

    private void ClearDetails()
    {
        DetailName.Text = "Aucune commande";
        DetailCategory.Text = "AUCUN RÉSULTAT";
        DetailIconPath.Data = null;
        DetailCode.Text = string.Empty;
        DetailDescription.Text = "Aucun résultat ne correspond à la recherche.";
    }

    private void CommandItems_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ChooseSelected();
    private void Choose_Click(object sender, RoutedEventArgs e) => ChooseSelected();
    private void ChooseSelected()
    {
        if (CommandItems.SelectedItem is not EventCommandDefinition definition) return;
        SelectedCode = definition.Code;
        _lastCategory = (CategoryList.SelectedItem as CategoryItem)?.Name;
        DialogResult = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; }
        else if (e.Key is Key.Down or Key.Up && SearchBox.IsKeyboardFocusWithin && CommandItems.Items.Count > 0)
        {
            CommandItems.SelectedIndex = Math.Clamp(CommandItems.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, CommandItems.Items.Count - 1);
            CommandItems.ScrollIntoView(CommandItems.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter) { ChooseSelected(); e.Handled = true; }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
