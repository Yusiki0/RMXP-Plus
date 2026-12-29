using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Choix d'une commande d'événement : catégories à gauche, commandes et leur rôle à droite, un clic pour insérer.</summary>
public sealed class EventCommandPickerWindow : EditorWindow
{
    private sealed record Category(string Name, string Color, string Icon);

    // Les couleurs sont celles de la liste de commandes de l'événement.
    private static readonly Category[] Categories =
    [
        new("Messages", "AccentBrush", "CommandIconMessage"),
        new("Flux", "ThemeColorD8B4FE", "CommandIconFlow"),
        new("Données", "ThemeColorFDE047", "CommandIconData"),
        new("Acteurs", "ThemeColorD9A95D", "CommandIconActor"),
        new("Déplacement", "ThemeColor93C5FD", "CommandIconMovement"),
        new("Écran", "ThemeColorFCA5A5", "CommandIconScreen"),
        new("Audio", "ThemeColorF472B6", "CommandIconAudio"),
        new("Combat", "ThemeColorFCA5A5", "CommandIconBattle"),
        new("Script", "ThemeColor86EFAC", "CommandIconScript")
    ];

    private static readonly IReadOnlyDictionary<int, string> Descriptions = new Dictionary<int, string>
    {
        [101] = "Afficher un texte dans la fenêtre de dialogue", [102] = "Proposer jusqu'à quatre réponses", [103] = "Demander un nombre au joueur", [104] = "Position et cadre des messages",
        [105] = "Attendre une touche et la mémoriser", [108] = "Note visible seulement dans l'éditeur", [303] = "Laisser le joueur nommer un acteur",
        [106] = "Faire une pause de quelques frames", [111] = "Exécuter une branche selon une condition", [112] = "Répéter un groupe de commandes", [113] = "Quitter la boucle en cours", [115] = "Terminer cet événement tout de suite",
        [116] = "Faire disparaître l'événement de la carte", [117] = "Lancer un événement de la base de données", [118] = "Poser un repère dans la liste", [119] = "Reprendre à un repère", [351] = "Ouvrir le menu du jeu", [352] = "Ouvrir l'écran de sauvegarde",
        [353] = "Terminer la partie", [354] = "Revenir à l'écran titre",
        [121] = "Activer ou désactiver un interrupteur", [122] = "Calculer la valeur d'une variable", [123] = "Interrupteur propre à cet événement", [124] = "Démarrer ou arrêter le compte à rebours", [125] = "Donner ou retirer de l'argent",
        [126] = "Donner ou retirer des objets", [127] = "Donner ou retirer des armes", [128] = "Donner ou retirer des armures", [129] = "Ajouter ou retirer un acteur de l'équipe", [131] = "Changer l'habillage des fenêtres", [132] = "Choisir la musique des combats",
        [133] = "Choisir la musique de fin de combat", [134] = "Autoriser ou interdire la sauvegarde", [135] = "Autoriser ou interdire le menu", [136] = "Activer ou couper les combats aléatoires", [302] = "Ouvrir une boutique",
        [201] = "Envoyer le héros ailleurs", [202] = "Placer un événement à un autre endroit", [203] = "Faire glisser la vue sur la carte", [204] = "Panorama, brouillard ou fond de combat", [205] = "Colorer le brouillard", [206] = "Rendre le brouillard plus ou moins dense",
        [207] = "Jouer une animation sur un personnage", [208] = "Masquer ou montrer le héros", [209] = "Faire suivre un itinéraire", [210] = "Attendre que les itinéraires soient finis",
        [221] = "Figer l'image avant une transition", [222] = "Révéler la nouvelle image", [223] = "Teinter tout l'écran", [224] = "Éclair de couleur", [225] = "Faire trembler l'écran", [231] = "Afficher une image à l'écran", [232] = "Déplacer ou redimensionner une image",
        [233] = "Faire tourner une image", [234] = "Teinter une image", [235] = "Retirer une image", [236] = "Pluie, tempête ou neige",
        [241] = "Jouer une musique de fond", [242] = "Baisser la musique jusqu'au silence", [245] = "Jouer un son d'ambiance", [246] = "Baisser l'ambiance jusqu'au silence", [247] = "Retenir la musique et l'ambiance", [248] = "Reprendre la musique retenue",
        [249] = "Jouer un court effet musical", [250] = "Jouer un effet sonore", [251] = "Couper les effets sonores",
        [301] = "Lancer un combat contre un groupe", [331] = "Blesser ou soigner un ennemi", [332] = "Donner ou retirer des PM à un ennemi", [333] = "Infliger ou soigner un état", [334] = "Soigner entièrement les ennemis", [335] = "Faire entrer un ennemi caché",
        [336] = "Changer un ennemi en un autre", [337] = "Jouer une animation sur un combattant", [338] = "Faire perdre des PV à un combattant", [339] = "Imposer une action à un combattant", [340] = "Arrêter le combat",
        [311] = "Blesser ou soigner un acteur", [312] = "Donner ou retirer des PM", [313] = "Infliger ou soigner un état", [314] = "Rendre tous les PV et PM", [315] = "Donner ou retirer de l'expérience", [316] = "Faire gagner ou perdre des niveaux",
        [317] = "Augmenter ou réduire une caractéristique", [318] = "Apprendre ou oublier une compétence", [319] = "Changer une pièce d'équipement", [320] = "Renommer un acteur", [321] = "Changer la classe d'un acteur", [322] = "Changer l'image d'un acteur",
        [355] = "Exécuter du code Ruby"
    };

    // Police d'icônes de Windows ; une commande absente d'ici prend l'icône de sa catégorie.
    private static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private static readonly IReadOnlyDictionary<int, char> Glyphs = new Dictionary<int, char>
    {
        [101] = '\uE8BD', [102] = '\uE8FD', [103] = '\uE8EF', [104] = '\uE8D2', [105] = '\uE765', [106] = '\uE916', [108] = '\uE90A', [112] = '\uE8EE', [113] = '\uF3B1', [115] = '\uE71A',
        [116] = '\uE75C', [117] = '\uE8A7', [118] = '\uE8EC', [119] = '\uE72A', [121] = '\uF19F', [122] = '\uE8EF', [123] = '\uE72E', [124] = '\uE916', [125] = '\uE8C7', [126] = '\uE7B8',
        [128] = '\uEA18', [129] = '\uE716', [131] = '\uE790', [132] = '\uEC4F', [133] = '\uE8D6', [134] = '\uE74E', [135] = '\uE700', [136] = '\uEBE8', [201] = '\uE707', [202] = '\uE7C2',
        [203] = '\uE8AB', [204] = '\uE81E', [205] = '\uE790', [206] = '\uEB42', [207] = '\uE945', [208] = '\uED1A', [209] = '\uE816', [210] = '\uE916', [221] = '\uE769', [222] = '\uE8AB',
        [223] = '\uE790', [224] = '\uE945', [225] = '\uE877', [231] = '\uE8B9', [232] = '\uE7C2', [233] = '\uE7AD', [234] = '\uE790', [235] = '\uE74D', [236] = '\uE753', [241] = '\uE8D6',
        [242] = '\uE992', [245] = '\uEC4F', [246] = '\uE992', [247] = '\uE718', [248] = '\uE72C', [249] = '\uE734', [250] = '\uE767', [251] = '\uE74F', [302] = '\uE719', [303] = '\uE8AC',
        [311] = '\uEB51', [312] = '\uEB42', [313] = '\uE95E', [314] = '\uE710', [315] = '\uE734', [316] = '\uE74A', [317] = '\uE9E9', [318] = '\uE7BE', [319] = '\uEA18', [320] = '\uE8AC',
        [321] = '\uE779', [322] = '\uE77B', [331] = '\uEB51', [332] = '\uEB42', [333] = '\uE95E', [334] = '\uE710', [335] = '\uE7B3', [336] = '\uE8AB', [337] = '\uE945', [338] = '\uEA92',
        [339] = '\uE768', [340] = '\uE71A', [351] = '\uE700', [352] = '\uE74E', [353] = '\uE7E8', [354] = '\uE80F'
    };

    private static string? _lastCategory;
    private readonly EventCommandDefinition[] _commands = EventCommandRegistry.Supported.OrderBy(d => d.Code).ToArray();
    private readonly TextBox _search = new() { MinHeight = 38, FontSize = 14 };
    private readonly StackPanel _rail = new();
    private readonly StackPanel _results = new();
    private readonly List<(EventCommandDefinition Command, Button Card)> _cards = [];
    private readonly ScrollViewer _scroll;
    private int _index;

    public int? SelectedCode { get; private set; }

    public EventCommandPickerWindow(bool inTroop = false) : base(L.T("Ajouter une commande"), null, 960, 720, accept: L.T("Insérer"))
    {
        MinWidth = 700;
        FooterText.Text = L.T("Un clic insère la commande · flèches et Entrée au clavier");
        _lastCategory ??= inTroop ? "Combat" : "Messages";
        foreach (var category in Categories)
        {
            var button = new RadioButton
            {
                Tag = category.Name, GroupName = "CommandCategory", IsChecked = category.Name == _lastCategory, HorizontalContentAlignment = HorizontalAlignment.Left, FontSize = 14, MinHeight = 38, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 2),
                Content = Form.Line(Icon(category, 16), new TextBlock { Text = L.T(category.Name), Margin = new Thickness(4, 0, 0, 0) })
            };
            button.SetResourceReference(StyleProperty, "ToolToggleStyle");
            button.Click += (_, _) => { _lastCategory = category.Name; _search.Clear(); Fill(); _search.Focus(); };
            _rail.Children.Add(button);
        }
        _scroll = Form.Scroll(_results);
        var search = Form.Search(_search, L.T("Rechercher dans toutes les commandes…"));
        search.Margin = new Thickness(0, 0, 0, 16);
        var body = new DockPanel();
        DockPanel.SetDock(search, Dock.Top);
        body.Children.Add(search);
        body.Children.Add(Form.Columns([184, 1], _rail, _scroll));
        Body = body;
        _search.TextChanged += (_, _) => Fill();
        PreviewKeyDown += Navigate;
        Loaded += (_, _) => _search.Focus();
        Fill();
    }

    /// <summary>Commandes sans description : la liste doit rester vide.</summary>
    public static IEnumerable<int> Undescribed => EventCommandRegistry.Supported.Select(d => d.Code).Where(code => !Descriptions.ContainsKey(code));

    private static System.Windows.Shapes.Path Icon(Category category, double size)
    {
        var icon = new System.Windows.Shapes.Path
        {
            Data = (Geometry)Application.Current.FindResource(category.Icon), Width = size, Height = size, Stretch = Stretch.Uniform, StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        };
        icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, category.Color);
        return icon;
    }

    private void Fill()
    {
        var query = _search.Text.Trim();
        _results.Children.Clear();
        _cards.Clear();
        foreach (var category in Categories.Where(c => query.Length > 0 || c.Name == _lastCategory))
        {
            var matches = _commands.Where(c => c.Category == category.Name && (query.Length == 0 || Matches(c, query))).ToArray();
            if (matches.Length == 0) continue;
            // L'intitulé n'est utile que si plusieurs catégories sont mélangées.
            if (query.Length > 0) _results.Children.Add(Form.Muted(L.T(category.Name), new Thickness(4, _results.Children.Count == 0 ? 0 : 14, 0, 6)));
            var grid = new UniformFields(2);
            foreach (var command in matches)
            {
                var card = Card(command, category);
                _cards.Add((command, card));
                grid.Children.Add(card);
            }
            _results.Children.Add(grid);
        }
        foreach (var button in _rail.Children.OfType<RadioButton>()) button.IsChecked = query.Length == 0 && (string)button.Tag == _lastCategory;
        if (_cards.Count == 0) _results.Children.Add(Form.Muted(L.F($"Aucune commande ne correspond à « {query} »."), new Thickness(4, 8, 0, 0)));
        AcceptButton.IsEnabled = _cards.Count > 0;
        _scroll.ScrollToTop();
        Highlight(0);
    }

    private static bool Matches(EventCommandDefinition command, string query)
    {
        // Sans tenir compte de la casse ni des accents : « etat » trouve « état ».
        var compare = System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
        const System.Globalization.CompareOptions options = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        return compare.IndexOf(command.Name, query, options) >= 0 || compare.IndexOf(L.T(Descriptions.GetValueOrDefault(command.Code, "")), query, options) >= 0;
    }

    private Button Card(EventCommandDefinition command, Category category)
    {
        // Un commentaire garde le vert qu'il a dans la liste de l'événement.
        var color = command.Code == 108 ? "ThemeColor71C69A" : category.Color;
        FrameworkElement icon;
        if (Glyphs.TryGetValue(command.Code, out var glyph))
        {
            icon = new TextBlock { Text = glyph.ToString(), FontFamily = Symbols, FontSize = 18, FontWeight = FontWeights.Normal };
            icon.SetResourceReference(TextBlock.ForegroundProperty, color);
        }
        else icon = Icon(command.Code == 127 ? category with { Icon = "CommandIconBattle" } : category, 18);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var tint = new Border { CornerRadius = new CornerRadius(8), Opacity = 0.14 };
        tint.SetResourceReference(Border.BackgroundProperty, color);
        var tile = new Grid { Width = 40, Height = 40, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, Children = { tint, icon } };

        var name = new TextBlock { Text = command.Name, FontSize = 15, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis };
        var description = Form.Muted(L.T(Descriptions.GetValueOrDefault(command.Code, "")), new Thickness(0, 3, 0, 0));
        description.FontSize = 13;
        description.FontWeight = FontWeights.Normal;
        description.TextTrimming = TextTrimming.CharacterEllipsis;
        description.TextWrapping = TextWrapping.NoWrap;
        var content = new DockPanel { Children = { tile, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, description } } } };
        var card = new Button { Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 72, Padding = new Thickness(14, 10, 14, 10), IsTabStop = false, Focusable = false, ToolTip = description.Text };
        System.Windows.Automation.AutomationProperties.SetName(card, command.Name);
        card.Click += (_, _) => { SelectedCode = command.Code; Finish(true); };
        return card;
    }

    private void Highlight(int index)
    {
        _index = _cards.Count == 0 ? -1 : Math.Clamp(index, 0, _cards.Count - 1);
        for (var i = 0; i < _cards.Count; i++)
        {
            _cards[i].Card.SetResourceReference(BorderBrushProperty, i == _index ? "AccentBrush" : "BorderBrush");
            _cards[i].Card.SetResourceReference(BackgroundProperty, i == _index ? "SelectionBrush" : "PanelBrush");
        }
        if (_index >= 0) _cards[_index].Card.BringIntoView();
    }

    private void Navigate(object sender, KeyEventArgs e)
    {
        // Gauche et droite restent au champ de recherche dès qu'il contient du texte.
        var step = e.Key switch { Key.Down => 2, Key.Up => -2, Key.Right when _search.Text.Length == 0 => 1, Key.Left when _search.Text.Length == 0 => -1, _ => 0 };
        if (step == 0) return;
        if (_index + step >= 0 && _index + step < _cards.Count) Highlight(_index + step);
        e.Handled = true;
    }

    protected override bool Accept()
    {
        if (_index < 0) return false;
        SelectedCode = _cards[_index].Command.Code;
        return true;
    }
}
