using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern;

/// <summary>Editeur structuré des paramètres natifs : les tableaux et objets Ruby sont présentés comme des champs imbriqués, jamais comme du JSON.</summary>
public partial class EventCommandEditorWindow : Window
{
    private readonly EventCommandEdit _original;
    private readonly List<ParameterNode> _parameters = [];
    private readonly List<TextBox> _indentFields = [];
    private readonly List<TextBox> _choiceInputs = [];
    private readonly List<RadioButton> _choiceCancelOptions = [];
    private readonly DispatcherTimer _highlightTimer;
    private readonly ProjectDatabaseNames? _databaseNames;
    private readonly string? _projectRoot;
    private readonly string? _rtpPath;
    private RubyArray? _originalChoices;
    private RubyString? _originalScript;
    private int _variableOperandType;
    private ComboBox? _variableStartInput;
    private ComboBox? _variableEndInput;
    private ComboBox? _variableRangeStartInput;
    private RadioButton? _variableSingleOption;
    private RadioButton? _variableRangeOption;
    private readonly List<RadioButton> _variableOperationOptions = [];
    private readonly List<RadioButton> _variableOperandOptions = [];
    private readonly List<UIElement> _variableOperandEditors = [];
    private TextBox? _variableValueInput;
    private TextBox? _variableRandomMinInput;
    private TextBox? _variableRandomMaxInput;
    private TextBox? _variableActorIdInput;
    private TextBox? _variableEnemyIdInput;
    private TextBox? _variableCharacterIdInput;
    private ComboBox? _variableSourceInput;
    private ComboBox? _variableItemInput;
    private ComboBox? _variableActorParameterInput;
    private ComboBox? _variableEnemyParameterInput;
    private ComboBox? _variableCharacterParameterInput;
    private ComboBox? _variableOtherInput;
    private ComboBox? _switchSingleInput;
    private ComboBox? _switchStartInput;
    private ComboBox? _switchEndInput;
    private RadioButton? _switchSingleOption;
    private RadioButton? _switchRangeOption;
    private RadioButton? _switchOnOption;
    private RichTextBox? _messageEditor;
    private RichTextBox? _scriptEditor;
    private ListBox? _moveCommandList;
    private ComboBox? _moveTarget;
    private CheckBox? _moveRepeat;
    private CheckBox? _moveSkippable;
    private Button? _moveUpButton;
    private Button? _moveDownButton;
    private Button? _moveRemoveButton;
    private RubyObject? _originalMoveRoute;
    private RubyObject? _moveTerminator;
    private readonly List<MoveRouteCommand> _moveCommands = [];
    private bool _updatingHighlight;
    public EventCommandEdit? EditedCommand { get; private set; }

    public EventCommandEditorWindow(
        EventCommandEdit command,
        string? scriptText = null,
        ProjectDatabaseNames? databaseNames = null,
        string? projectRoot = null,
        string? rtpPath = null)
    {
        InitializeComponent();
        _highlightTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _highlightTimer.Tick += (_, _) =>
        {
            _highlightTimer.Stop();
            if (_messageEditor != null) ApplySyntaxHighlighting(_messageEditor, message: true);
            if (_scriptEditor != null) ApplySyntaxHighlighting(_scriptEditor, message: false);
        };
        Closed += (_, _) => _highlightTimer.Stop();
        _original = command;
        _databaseNames = databaseNames;
        _projectRoot = projectRoot;
        _rtpPath = rtpPath;
        CommandTitle.Text = EventCommandRegistry.TryGet(command.Code, out var definition) ? definition.Name : $"Commande native {command.Code}";
        CommandHint.Text = command.Code == 102
            ? "Définissez les réponses proposées et le comportement si le joueur annule."
            : command.Code == 355
            ? "Éditez le script Ruby avec coloration syntaxique. La coloration est appliquée après une courte pause de saisie."
            : command.Code == 101
            ? "Composez le texte du message et repérez visuellement les codes de contrôle RMXP."
            : command.Code == 231
            ? "Choisissez une image de Pictures, réglez sa position, son zoom, son opacité et son mode de fusion."
            : command.Code == 209
            ? "Composez une route de déplacement, choisissez sa cible et configurez ses options."
            : AudioSectionForCommand(command.Code) is { } audioSection
            ? $"Choisissez un fichier dans Audio\\{audioSection} et réglez son volume et son tempo dans le sélecteur."
            : "Modifiez les champs ci-dessous. Les tableaux et objets sont dépliés en champs interactifs et conservent leur structure Ruby native.";

        if (command.Code == 102)
        {
            BuildChoicesEditor(command);
        }
        else if (command.Code == 101)
        {
            BuildMessageEditor(command.Parameters.FirstOrDefault() as RubyString);
        }
        else if (command.Code == 121)
        {
            BuildSwitchEditor(command);
        }
        else if (command.Code == 122)
        {
            BuildVariableEditor(command);
        }
        else if (command.Code == 355)
        {
            _originalScript = command.Parameters.FirstOrDefault() as RubyString;
            BuildScriptEditor(scriptText ?? _originalScript?.Text ?? string.Empty);
        }
        else if (command.Code == 209)
        {
            BuildMoveRouteEditor(command);
        }
        else if (command.Code == 231)
        {
            BuildPictureCommandEditor(command);
        }
        else
        {
            var commandAudioSection = AudioSectionForCommand(command.Code);
            for (var i = 0; i < command.Parameters.Count; i++)
            {
                var node = BuildNode(command.Parameters[i], ParameterLabel(command.Code, i), 0,
                    command.Code is 101 or 108, GetParameterChoices(command.Code, i),
                    i == 0 ? commandAudioSection : null);
                _parameters.Add(node);
                if (commandAudioSection is null || string.IsNullOrWhiteSpace(_projectRoot) || i is not (1 or 2))
                    FieldsPanel.Children.Add(node.Container);
            }
        }

        if (command.Code != 102)
        {
            var indentPanel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            indentPanel.Children.Add(new TextBlock { Text = "Niveau d’indentation", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
            var indentBox = new TextBox { Text = command.Indent.ToString(CultureInfo.InvariantCulture), Width = 100, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 5, 8, 5) };
            _indentFields.Add(indentBox);
            indentPanel.Children.Add(indentBox);
            FieldsPanel.Children.Add(indentPanel);
        }
    }

    private void BuildPictureCommandEditor(EventCommandEdit command)
    {
        RubyValue[] defaults =
        [
            new RubyFixnum(1), new RubyString(string.Empty), new RubyFixnum(0), new RubyFixnum(0),
            new RubyFixnum(0), new RubyFixnum(0), new RubyFixnum(100), new RubyFixnum(100),
            new RubyFixnum(255), new RubyFixnum(0)
        ];
        var pictureNodes = new List<ParameterNode>();
        var parameterCount = Math.Max(defaults.Length, command.Parameters.Count);
        for (var index = 0; index < parameterCount; index++)
        {
            var value = index < command.Parameters.Count ? command.Parameters[index] : defaults[index];
            var node = BuildNode(
                value,
                ParameterLabel(command.Code, index),
                0,
                numericChoices: GetParameterChoices(command.Code, index));
            _parameters.Add(node);
            pictureNodes.Add(node);
        }

        Control GetEditor(int index)
        {
            var node = pictureNodes[index];
            var editor = (Control?)node.ChoiceEditor ?? node.Editor
                ?? throw new InvalidOperationException($"Le paramètre « {node.Label} » n’a pas de champ de saisie.");
            if (node.Container.Child is not StackPanel panel || !panel.Children.Contains(editor))
                throw new InvalidOperationException($"Impossible de préparer le champ « {node.Label} ».");
            panel.Children.Remove(editor);
            editor.MinWidth = 72;
            editor.HorizontalAlignment = HorizontalAlignment.Stretch;
            return editor;
        }

        TextBlock Label(string text) => new()
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            FontWeight = FontWeights.SemiBold
        };

        void AddField(Grid grid, int row, int column, string text, Control editor)
        {
            var field = new DockPanel { Margin = new Thickness(4, 5, 8, 5) };
            field.Children.Add(Label(text));
            editor.MinWidth = 72;
            DockPanel.SetDock(editor, Dock.Right);
            field.Children.Add(editor);
            Grid.SetRow(field, row);
            Grid.SetColumn(field, column);
            grid.Children.Add(field);
        }

        StackPanel CreateRadioGroup(string groupName, string title, int parameterIndex, (int Value, string Label)[] options)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(Label(title));
            var choiceEditor = pictureNodes[parameterIndex].ChoiceEditor
                ?? throw new InvalidOperationException($"Le paramètre « {pictureNodes[parameterIndex].Label} » n’a pas de choix disponibles.");
            foreach (var (value, label) in options)
            {
                var radio = new RadioButton
                {
                    Content = label,
                    Tag = value,
                    GroupName = groupName,
                    IsChecked = choiceEditor.SelectedValue is long selected && selected == value,
                    Margin = new Thickness(4, 2, 14, 2),
                    VerticalAlignment = VerticalAlignment.Center
                };
                radio.Checked += (_, _) => choiceEditor.SelectedValue = (long)value;
                panel.Children.Add(radio);
            }

            if (pictureNodes[parameterIndex].Container.Child is StackPanel sourcePanel)
                sourcePanel.Children.Remove(choiceEditor);
            return panel;
        }

        var imagePickerButton = new Button
        {
            Content = "Parcourir…",
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(10, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Center,
            IsEnabled = !string.IsNullOrWhiteSpace(_projectRoot),
            ToolTip = string.IsNullOrWhiteSpace(_projectRoot)
                ? "Aucun dossier de projet n’est disponible."
                : "Choisir une image dans le dossier Pictures du projet"
        };
        imagePickerButton.Click += (_, _) => OpenPicturePicker(pictureNodes[1].Editor);
        var imagePanel = new DockPanel();
        DockPanel.SetDock(imagePickerButton, Dock.Right);
        imagePanel.Children.Add(imagePickerButton);
        imagePanel.Children.Add(GetEditor(1));

        var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var pictureNumberLabel = Label("Numéro");
        Grid.SetColumn(pictureNumberLabel, 0);
        header.Children.Add(pictureNumberLabel);
        var pictureNumberInput = GetEditor(0);
        pictureNumberInput.Margin = new Thickness(4, 5, 8, 5);
        Grid.SetColumn(pictureNumberInput, 1);
        header.Children.Add(pictureNumberInput);
        Grid.SetColumn(imagePanel, 3);
        var imageLabel = Label("Image");
        Grid.SetColumn(imageLabel, 2);
        imagePanel.Margin = new Thickness(0, 5, 4, 5);
        header.Children.Add(imageLabel);
        header.Children.Add(imagePanel);
        FieldsPanel.Children.Add(header);

        var coordinatesGrid = new Grid();
        coordinatesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        coordinatesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        coordinatesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        coordinatesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        coordinatesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var originPanel = CreateRadioGroup(
            "PictureOrigin",
            "Origine de l’image",
            2,
            [(0, "Coin haut-gauche"), (1, "Centre")]);
        Grid.SetColumnSpan(originPanel, 2);
        coordinatesGrid.Children.Add(originPanel);

        var coordinateModePanel = CreateRadioGroup(
            "PictureCoordinateMode",
            "Position",
            3,
            [(0, "Prédéfinies"), (1, "Par variables")]);
        Grid.SetRow(coordinateModePanel, 1);
        Grid.SetColumnSpan(coordinateModePanel, 2);
        coordinatesGrid.Children.Add(coordinateModePanel);
        AddField(coordinatesGrid, 2, 0, "X", GetEditor(4));
        AddField(coordinatesGrid, 2, 1, "Y", GetEditor(5));

        var coordinatesGroup = new GroupBox
        {
            Header = "Coordonnées d’affichage",
            Content = coordinatesGrid,
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 10)
        };
        FieldsPanel.Children.Add(coordinatesGroup);

        var lowerGrid = new Grid();
        lowerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lowerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var zoomGrid = new Grid();
        zoomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        zoomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        AddField(zoomGrid, 0, 0, "Largeur (%)", GetEditor(6));
        AddField(zoomGrid, 0, 1, "Hauteur (%)", GetEditor(7));
        var zoomGroup = new GroupBox
        {
            Header = "Zoom",
            Content = zoomGrid,
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetColumn(zoomGroup, 0);
        lowerGrid.Children.Add(zoomGroup);

        var appearancePanel = new StackPanel();
        var opacityGrid = new Grid();
        opacityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        opacityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        AddField(opacityGrid, 0, 0, "Opacité", GetEditor(8));
        appearancePanel.Children.Add(opacityGrid);
        appearancePanel.Children.Add(Label("Mode de fusion"));
        appearancePanel.Children.Add(GetEditor(9));
        var appearanceGroup = new GroupBox
        {
            Header = "Apparence",
            Content = appearancePanel,
            Padding = new Thickness(8),
            Margin = new Thickness(8, 0, 0, 0)
        };
        Grid.SetColumn(appearanceGroup, 1);
        lowerGrid.Children.Add(appearanceGroup);
        FieldsPanel.Children.Add(lowerGrid);

        if (pictureNodes.Count > defaults.Length)
        {
            var extraFields = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            extraFields.Children.Add(new TextBlock
            {
                Text = "Paramètres supplémentaires",
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            });
            foreach (var node in pictureNodes.Skip(defaults.Length))
                extraFields.Children.Add(node.Container);
            FieldsPanel.Children.Add(extraFields);
        }

        void OpenPicturePicker(TextBox? imageNameInput)
        {
            if (imageNameInput is null || string.IsNullOrWhiteSpace(_projectRoot))
                return;

            var picker = new PictureFilePickerWindow(_projectRoot, imageNameInput.Text)
            {
                Owner = this
            };
            if (picker.ShowDialog() == true && picker.SelectedPictureName is { } selectedName)
                imageNameInput.Text = selectedName;
        }
    }

    private void BuildChoicesEditor(EventCommandEdit command)
    {
        _originalChoices = command.Parameters.FirstOrDefault() as RubyArray;
        var choices = _originalChoices?.Elements.OfType<RubyString>().ToArray() ?? [];
        var cancelType = command.Parameters.Count > 1 && command.Parameters[1] is RubyFixnum cancel
            ? cancel.Value is >= 0 and <= 5 ? (int)cancel.Value : -1
            : 0;

        var editorGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });

        var choicesPanel = new StackPanel();
        for (var i = 0; i < 4; i++)
        {
            var choicePanel = new StackPanel { Margin = new Thickness(0, 0, 12, 10) };
            choicePanel.Children.Add(new TextBlock
            {
                Text = $"Choix {i + 1}",
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 4)
            });

            var textBox = new TextBox
            {
                Text = i < choices.Length ? choices[i].Text : string.Empty,
                MinHeight = 32,
                Padding = new Thickness(9, 5, 9, 5)
            };
            _choiceInputs.Add(textBox);
            choicePanel.Children.Add(textBox);
            choicesPanel.Children.Add(choicePanel);
        }
        editorGrid.Children.Add(choicesPanel);

        var cancelGroup = new GroupBox
        {
            Header = "Si annulation",
            Padding = new Thickness(10),
            VerticalAlignment = VerticalAlignment.Top
        };
        var cancelPanel = new StackPanel();
        AddCancelOption(cancelPanel, "Interdire", 0, cancelType == 0);
        for (var i = 1; i <= 4; i++)
            AddCancelOption(cancelPanel, $"Choix {i}", i, cancelType == i);
        AddCancelOption(cancelPanel, "Autre", 5, cancelType == 5);
        cancelGroup.Content = cancelPanel;
        Grid.SetColumn(cancelGroup, 1);
        editorGrid.Children.Add(cancelGroup);

        FieldsPanel.Children.Add(editorGrid);
        FieldsPanel.Children.Add(new TextBlock
        {
            Text = "Laissez les champs inutilisés vides. Les options vides en fin de liste ne seront pas ajoutées.",
            Foreground = Brush("#98A7BA"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });

        foreach (var input in _choiceInputs)
            input.TextChanged += (_, _) => UpdateCancelOptionAvailability();
        UpdateCancelOptionAvailability();
        Loaded += (_, _) =>
        {
            _choiceInputs[0].Focus();
            _choiceInputs[0].SelectAll();
        };
    }

    private void BuildSwitchEditor(EventCommandEdit command)
    {
        var parameters = command.Parameters;
        var firstId = checked((int)ReadInteger(parameters.ElementAtOrDefault(0), 1));
        var lastId = checked((int)ReadInteger(parameters.ElementAtOrDefault(1), firstId));
        var isOn = ReadInteger(parameters.ElementAtOrDefault(2), 0) == 0;
        var isRange = firstId != lastId;

        var group = new GroupBox
        {
            Header = "Interrupteurs",
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(10)
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < 2; i++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _switchSingleOption = new RadioButton
        {
            Content = "Un seul",
            GroupName = "SwitchTarget",
            IsChecked = !isRange,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 4, 8, 4)
        };
        _switchRangeOption = new RadioButton
        {
            Content = "Plage de",
            GroupName = "SwitchTarget",
            IsChecked = isRange,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 4, 8, 4)
        };

        _switchSingleInput = CreateSwitchCombo(_databaseNames?.Switches, firstId);
        _switchStartInput = CreateSwitchCombo(_databaseNames?.Switches, firstId);
        _switchEndInput = CreateSwitchCombo(_databaseNames?.Switches, lastId);
        var singlePanel = new StackPanel { Orientation = Orientation.Horizontal };
        singlePanel.Children.Add(_switchSingleInput);
        var rangePanel = new StackPanel { Orientation = Orientation.Horizontal };
        rangePanel.Children.Add(_switchStartInput);
        rangePanel.Children.Add(new TextBlock
        {
            Text = "à",
            Margin = new Thickness(8, 6, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        rangePanel.Children.Add(_switchEndInput);

        Grid.SetRow(_switchSingleOption, 0);
        Grid.SetRow(singlePanel, 0);
        Grid.SetColumn(singlePanel, 1);
        Grid.SetRow(_switchRangeOption, 1);
        Grid.SetRow(rangePanel, 1);
        Grid.SetColumn(rangePanel, 1);
        grid.Children.Add(_switchSingleOption);
        grid.Children.Add(singlePanel);
        grid.Children.Add(_switchRangeOption);
        grid.Children.Add(rangePanel);
        group.Content = grid;
        FieldsPanel.Children.Add(group);

        _switchSingleOption.Checked += (_, _) => SetSwitchTargetMode(singlePanel, rangePanel);
        _switchRangeOption.Checked += (_, _) => SetSwitchTargetMode(singlePanel, rangePanel);

        var operationGroup = new GroupBox
        {
            Header = "Opération",
            Padding = new Thickness(10)
        };
        var operationPanel = new StackPanel { Orientation = Orientation.Horizontal };
        _switchOnOption = new RadioButton
        {
            Content = "Activer (ON)",
            GroupName = "SwitchOperation",
            IsChecked = isOn,
            Margin = new Thickness(0, 3, 18, 3)
        };
        var offOption = new RadioButton
        {
            Content = "Désactiver (OFF)",
            GroupName = "SwitchOperation",
            IsChecked = !isOn,
            Margin = new Thickness(0, 3, 8, 3)
        };
        operationPanel.Children.Add(_switchOnOption);
        operationPanel.Children.Add(offOption);
        operationGroup.Content = operationPanel;
        FieldsPanel.Children.Add(operationGroup);
        SetSwitchTargetMode(singlePanel, rangePanel);
    }

    private ComboBox CreateSwitchCombo(IReadOnlyDictionary<int, string>? names, int selectedId)
    {
        var choices = (names ?? new Dictionary<int, string>())
            .Select(pair => new KeyValuePair<int, string>(pair.Key, $"{pair.Key:D4}: {pair.Value}"))
            .ToList();
        if (!choices.Any(choice => choice.Key == selectedId))
            choices.Add(new KeyValuePair<int, string>(selectedId, $"{selectedId:D4}: Interrupteur {selectedId}"));
        var combo = CreateIdCombo(choices, selectedId, 250);
        SearchableComboBox.Enable(combo, "🔍 Rechercher un interrupteur...");
        return combo;
    }

    private void SetSwitchTargetMode(Panel singlePanel, Panel rangePanel)
    {
        var isRange = _switchRangeOption?.IsChecked == true;
        singlePanel.IsEnabled = !isRange;
        rangePanel.IsEnabled = isRange;
    }

    private IReadOnlyList<RubyValue> RebuildSwitchParameters()
    {
        var isRange = _switchRangeOption?.IsChecked == true;
        var selectedStart = isRange ? _switchStartInput?.SelectedValue : _switchSingleInput?.SelectedValue;
        if (selectedStart is not int startId ||
            (isRange && _switchEndInput?.SelectedValue is not int) ||
            _switchOnOption?.IsChecked is null)
            throw new ArgumentException("Sélectionnez un ou plusieurs interrupteurs et leur opération.");

        var endId = isRange ? (int)_switchEndInput!.SelectedValue : startId;
        if (startId > endId)
            throw new ArgumentException("Le premier interrupteur doit être inférieur ou égal au dernier.");

        return
        [
            new RubyFixnum(startId),
            new RubyFixnum(endId),
            new RubyFixnum(_switchOnOption.IsChecked == true ? 0 : 1)
        ];
    }

    private void BuildVariableEditor(EventCommandEdit command)
    {
        var parameters = command.Parameters;
        var firstId = ReadInteger(parameters.ElementAtOrDefault(0), 1);
        var lastId = ReadInteger(parameters.ElementAtOrDefault(1), firstId);
        var operation = (int)ReadInteger(parameters.ElementAtOrDefault(2), 0);
        _variableOperandType = (int)ReadInteger(parameters.ElementAtOrDefault(3), 0);
        var operand = parameters.ElementAtOrDefault(4);
        var operandSecond = parameters.ElementAtOrDefault(5);
        var isRange = firstId != lastId;

        var variableGroup = new GroupBox { Header = "Variables", Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(10) };
        var variableGrid = new Grid();
        variableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
        variableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        variableGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        variableGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _variableSingleOption = new RadioButton { Content = "Une seule", GroupName = "VariableTarget", IsChecked = !isRange, VerticalAlignment = VerticalAlignment.Center };
        _variableRangeOption = new RadioButton { Content = "Plage de", GroupName = "VariableTarget", IsChecked = isRange, VerticalAlignment = VerticalAlignment.Center };
        _variableStartInput = CreateVariableCombo(_databaseNames?.Variables, (int)firstId, "Variable");
        var singleRow = new StackPanel { Orientation = Orientation.Horizontal };
        singleRow.Children.Add(_variableStartInput);
        var rangeRow = new StackPanel { Orientation = Orientation.Horizontal };
        _variableRangeStartInput = CreateVariableCombo(_databaseNames?.Variables, (int)firstId, "Variable");
        rangeRow.Children.Add(_variableRangeStartInput);
        rangeRow.Children.Add(new TextBlock { Text = "à", Margin = new Thickness(8, 6, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        _variableEndInput = CreateVariableCombo(_databaseNames?.Variables, (int)lastId, "Variable");
        rangeRow.Children.Add(_variableEndInput);
        Grid.SetRow(_variableSingleOption, 0);
        Grid.SetRow(singleRow, 0);
        Grid.SetColumn(singleRow, 1);
        Grid.SetRow(_variableRangeOption, 1);
        Grid.SetRow(rangeRow, 1);
        Grid.SetColumn(rangeRow, 1);
        variableGrid.Children.Add(_variableSingleOption);
        variableGrid.Children.Add(singleRow);
        variableGrid.Children.Add(_variableRangeOption);
        variableGrid.Children.Add(rangeRow);
        variableGroup.Content = variableGrid;
        FieldsPanel.Children.Add(variableGroup);

        _variableSingleOption.Checked += (_, _) => SetVariableTargetMode();
        _variableRangeOption.Checked += (_, _) => SetVariableTargetMode();
        _variableStartInput.SelectionChanged += (_, _) =>
        {
            if (_variableSingleOption.IsChecked == true && _variableEndInput != null)
                _variableEndInput.SelectedValue = _variableStartInput.SelectedValue;
        };
        SetVariableTargetMode();

        var operationGroup = new GroupBox { Header = "Opération", Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(10) };
        var operationGrid = new UniformGrid { Columns = 3 };
        var operations = new[] { "Rendre égal", "Additionner", "Soustraire", "Multiplier", "Diviser", "Modulo" };
        for (var index = 0; index < operations.Length; index++)
        {
            var radio = new RadioButton
            {
                Content = operations[index],
                GroupName = "VariableOperation",
                Tag = index,
                IsChecked = operation == index,
                Margin = new Thickness(0, 3, 8, 5)
            };
            _variableOperationOptions.Add(radio);
            operationGrid.Children.Add(radio);
        }
        operationGroup.Content = operationGrid;
        FieldsPanel.Children.Add(operationGroup);

        var operandGroup = new GroupBox { Header = "Opérande", Padding = new Thickness(10) };
        var operandGrid = new Grid();
        operandGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        operandGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var operandRows = new[]
        {
            ("La valeur", 0),
            ("La variable", 1),
            ("Une valeur aléatoire entre", 2),
            ("Le nb d'objets", 3),
            ("L'allié", 4),
            ("L'ennemi", 5),
            ("L'événement", 6),
            ("Autre", 7)
        };
        for (var row = 0; row < operandRows.Length; row++)
            operandGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _variableValueInput = NumericInput(ReadOperandNumber(operand, 0), 100);
        AddVariableOperandRow(operandGrid, 0, operandRows[0].Item1, 0, _variableValueInput);

        _variableSourceInput = CreateVariableCombo(_databaseNames?.Variables, checked((int)ReadOperandNumber(operand, 1)), "Variable");
        AddVariableOperandRow(operandGrid, 1, operandRows[1].Item1, 1, _variableSourceInput);

        _variableRandomMinInput = NumericInput(ReadInteger(operand, 0), 90);
        _variableRandomMaxInput = NumericInput(ReadInteger(operandSecond, 0), 90);
        AddVariableOperandRow(operandGrid, 2, operandRows[2].Item1, 2, CreateBetweenPanel(_variableRandomMinInput, _variableRandomMaxInput));

        _variableItemInput = CreateNamedCombo(_databaseNames?.Items, checked((int)ReadOperandNumber(operand, 3)), "Objet");
        var itemPanel = new StackPanel { Orientation = Orientation.Horizontal };
        itemPanel.Children.Add(_variableItemInput);
        itemPanel.Children.Add(new TextBlock { Text = "possédés", Margin = new Thickness(8, 6, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        AddVariableOperandRow(operandGrid, 3, operandRows[3].Item1, 3, itemPanel);

        _variableActorIdInput = NumericInput(ReadInteger(operand, 1), 75);
        _variableActorParameterInput = CreateParameterCombo(
            ["Niveau", "Expérience", "PV", "PM", "PV max", "PM max", "Force", "Dextérité", "Agilité", "Intelligence"],
            ReadInteger(operandSecond, 0), 0);
        AddVariableOperandRow(operandGrid, 4, operandRows[4].Item1, 4, CreateIdAndParameterPanel(_variableActorIdInput, _variableActorParameterInput));

        _variableEnemyIdInput = NumericInput(ReadInteger(operand, 0), 75);
        _variableEnemyParameterInput = CreateParameterCombo(
            ["PV", "PM", "PV max", "PM max", "Force", "Dextérité", "Agilité", "Intelligence"],
            ReadInteger(operandSecond, 0), 0);
        AddVariableOperandRow(operandGrid, 5, operandRows[5].Item1, 5, CreateIdAndParameterPanel(_variableEnemyIdInput, _variableEnemyParameterInput));

        _variableCharacterIdInput = NumericInput(ReadInteger(operand, -1), 75);
        _variableCharacterParameterInput = CreateParameterCombo(
            ["Carte X", "Carte Y", "Direction", "Écran X", "Écran Y", "Tag de terrain"],
            ReadInteger(operandSecond, 0), 0);
        AddVariableOperandRow(operandGrid, 6, operandRows[6].Item1, 6, CreateIdAndParameterPanel(_variableCharacterIdInput, _variableCharacterParameterInput));

        _variableOtherInput = CreateParameterCombo(
            ["ID de la carte", "Nombre d'alliés", "Argent", "Pas", "Temps de jeu", "Chronomètre", "Nombre de sauvegardes"],
            ReadOperandNumber(operand, 7), 0);
        AddVariableOperandRow(operandGrid, 7, operandRows[7].Item1, 7, _variableOtherInput);

        operandGroup.Content = operandGrid;
        FieldsPanel.Children.Add(operandGroup);

        foreach (var radio in _variableOperandOptions)
            radio.IsChecked = (int)radio.Tag == _variableOperandType;
        UpdateVariableOperandAvailability();
    }

    private void AddVariableOperandRow(Grid grid, int row, string label, int operandType, UIElement editor)
    {
        var option = new RadioButton
        {
            Content = label,
            GroupName = "VariableOperand",
            Tag = operandType,
            IsChecked = operandType == _variableOperandType,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 4, 8, 4)
        };
        option.Checked += (_, _) =>
        {
            _variableOperandType = operandType;
            UpdateVariableOperandAvailability();
        };
        _variableOperandOptions.Add(option);
        _variableOperandEditors.Add(editor);
        Grid.SetRow(option, row);
        Grid.SetRow(editor, row);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(option);
        grid.Children.Add(editor);
    }

    private void SetVariableTargetMode()
    {
        var isRange = _variableRangeOption?.IsChecked == true;
        if (_variableStartInput != null)
            _variableStartInput.IsEnabled = !isRange;
        if (_variableRangeStartInput != null)
            _variableRangeStartInput.IsEnabled = isRange;
        if (_variableEndInput != null)
            _variableEndInput.IsEnabled = isRange;
    }

    private void UpdateVariableOperandAvailability()
    {
        for (var index = 0; index < _variableOperandEditors.Count; index++)
            _variableOperandEditors[index].IsEnabled = index == _variableOperandType;
    }

    private ComboBox CreateVariableCombo(IReadOnlyDictionary<int, string>? names, int selectedId, string fallbackKind)
    {
        var choices = (names ?? new Dictionary<int, string>())
            .Select(pair => new KeyValuePair<int, string>(pair.Key, $"{pair.Key:D4}: {pair.Value}"))
            .ToList();
        if (!choices.Any(choice => choice.Key == selectedId))
            choices.Add(new KeyValuePair<int, string>(selectedId, $"{selectedId:D4}: {fallbackKind} {selectedId}"));
        var combo = CreateIdCombo(choices, selectedId, 220);
        SearchableComboBox.Enable(combo, $"🔍 Rechercher une {fallbackKind.ToLowerInvariant()}...");
        return combo;
    }

    private static ComboBox CreateNamedCombo(IReadOnlyDictionary<int, string>? names, int selectedId, string kind)
    {
        var choices = (names ?? new Dictionary<int, string>())
            .Select(pair => new KeyValuePair<int, string>(pair.Key, $"{pair.Key:D4}: {pair.Value}"))
            .ToList();
        if (!choices.Any(choice => choice.Key == selectedId))
            choices.Add(new KeyValuePair<int, string>(selectedId, $"{selectedId:D4}: {kind} {selectedId}"));
        var combo = CreateIdCombo(choices, selectedId, 220);
        SearchableComboBox.Enable(combo, $"🔍 Rechercher un {kind.ToLowerInvariant()}...");
        return combo;
    }

    private static ComboBox CreateParameterCombo(IReadOnlyList<string> labels, long selected, int fallback)
    {
        var choices = labels.Select((label, index) => new KeyValuePair<int, string>(index, label)).ToList();
        var selectedIndex = selected is >= 0 and <= int.MaxValue ? (int)selected : fallback;
        if (!choices.Any(choice => choice.Key == selectedIndex))
            choices.Add(new KeyValuePair<int, string>(selectedIndex, $"Paramètre {selectedIndex}"));
        return CreateIdCombo(choices, selectedIndex, 180);
    }

    private static ComboBox CreateIdCombo(IReadOnlyList<KeyValuePair<int, string>> choices, int selected, double width) =>
        new()
        {
            ItemsSource = choices,
            DisplayMemberPath = "Value",
            SelectedValuePath = "Key",
            SelectedValue = selected,
            MinHeight = 32,
            Width = width,
            Padding = new Thickness(6, 3, 6, 3),
            VerticalAlignment = VerticalAlignment.Center
        };

    private static TextBox NumericInput(long? value, double width) =>
        new()
        {
            Text = (value ?? 0).ToString(CultureInfo.InvariantCulture),
            Width = width,
            MinHeight = 32,
            Padding = new Thickness(8, 5, 8, 5),
            VerticalContentAlignment = VerticalAlignment.Center
        };

    private static StackPanel CreateBetweenPanel(Control first, Control second)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(first);
        panel.Children.Add(new TextBlock { Text = "et", Margin = new Thickness(8, 6, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(second);
        return panel;
    }

    private static StackPanel CreateIdAndParameterPanel(Control idInput, Control parameterInput)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(idInput);
        panel.Children.Add(parameterInput);
        return panel;
    }

    private static long ReadInteger(RubyValue? value, long fallback) =>
        value is RubyFixnum integer ? integer.Value : fallback;

    private static long ReadOperandNumber(RubyValue? value, int operandType)
    {
        if (operandType == 2 && value is RubyArray randomRange)
            return randomRange.Elements.ElementAtOrDefault(0) is RubyFixnum lower ? lower.Value : 0;
        if (operandType is 4 or 5 or 6 && value is RubyArray pair)
            return pair.Elements.ElementAtOrDefault(0) is RubyFixnum id ? id.Value : 0;
        return value is RubyFixnum number ? number.Value : 0;
    }

    private void AddCancelOption(Panel panel, string label, int cancelType, bool isSelected)
    {
        var option = new RadioButton
        {
            Content = label,
            GroupName = "ChoiceCancelBehavior",
            Tag = cancelType,
            IsChecked = isSelected,
            Margin = new Thickness(0, 3, 0, 3)
        };
        option.Checked += (_, _) => UpdateCancelOptionAvailability();
        _choiceCancelOptions.Add(option);
        panel.Children.Add(option);
    }

    private void UpdateCancelOptionAvailability()
    {
        if (_choiceInputs.Count == 0)
            return;

        var lastChoiceIndex = _choiceInputs.FindLastIndex(input => !string.IsNullOrWhiteSpace(input.Text));
        foreach (var option in _choiceCancelOptions)
        {
            var cancelType = (int)option.Tag;
            option.IsEnabled = cancelType is 0 or 5 || cancelType <= lastChoiceIndex + 1;
        }
    }

    private IReadOnlyList<RubyValue> RebuildChoicesParameters()
    {
        var lastChoiceIndex = _choiceInputs.FindLastIndex(input => !string.IsNullOrWhiteSpace(input.Text));
        if (lastChoiceIndex < 0)
            throw new ArgumentException("Saisissez au moins un choix.");
        if (_choiceInputs.Take(lastChoiceIndex + 1).Any(input => string.IsNullOrWhiteSpace(input.Text)))
            throw new ArgumentException("Les choix doivent être consécutifs. Supprimez les espaces vides entre deux choix.");

        var cancelOption = _choiceCancelOptions.FirstOrDefault(option => option.IsChecked == true);
        if (cancelOption == null)
            throw new ArgumentException("Sélectionnez le comportement en cas d’annulation.");

        var cancelType = (int)cancelOption.Tag;
        if (cancelType is >= 1 and <= 4 && cancelType > lastChoiceIndex + 1)
            throw new ArgumentException("Le choix sélectionné pour l’annulation ne contient aucun texte.");

        var choiceArray = new RubyArray();
        for (var i = 0; i <= lastChoiceIndex; i++)
        {
            var original = _originalChoices != null && i < _originalChoices.Count
                ? _originalChoices[i] as RubyString
                : null;
            choiceArray.Elements.Add(original != null
                ? RebuildString(original, _choiceInputs[i].Text, $"Choix {i + 1}")
                : new RubyString(_choiceInputs[i].Text));
        }
        if (_originalChoices != null)
        {
            for (var i = _choiceInputs.Count; i < _originalChoices.Count; i++)
                choiceArray.Elements.Add(_originalChoices[i]);
            CopyInstanceVariables(_originalChoices, choiceArray);
        }

        var parameters = _original.Parameters.ToList();
        if (parameters.Count == 0)
            parameters.Add(choiceArray);
        else
            parameters[0] = choiceArray;

        var cancelValue = new RubyFixnum(cancelType);
        if (_original.Parameters.Count > 1)
            CopyInstanceVariables(_original.Parameters[1], cancelValue);
        if (parameters.Count < 2)
            parameters.Add(cancelValue);
        else
            parameters[1] = cancelValue;
        return parameters;
    }

    private IReadOnlyList<RubyValue> RebuildVariableParameters()
    {
        if (_variableStartInput?.SelectedValue is not int singleVariableId ||
            _variableRangeStartInput?.SelectedValue is not int rangeStartId ||
            _variableEndInput?.SelectedValue is not int rangeEndId)
            throw new ArgumentException("Sélectionnez une variable cible.");

        var startId = _variableRangeOption?.IsChecked == true ? rangeStartId : singleVariableId;
        var endId = _variableRangeOption?.IsChecked == true ? rangeEndId : singleVariableId;
        var operation = _variableOperationOptions.FirstOrDefault(option => option.IsChecked == true)?.Tag is int selectedOperation
            ? selectedOperation
            : throw new ArgumentException("Sélectionnez une opération.");

        RubyFixnum operandFirst;
        RubyFixnum? operandSecond = null;
        switch (_variableOperandType)
        {
            case 0:
                operandFirst = RebuildFixnum(_variableValueInput, "La valeur");
                break;
            case 1:
                operandFirst = RebuildFixnum(_variableSourceInput, "La variable");
                break;
            case 2:
                operandFirst = RebuildFixnum(_variableRandomMinInput, "La borne minimale");
                operandSecond = RebuildFixnum(_variableRandomMaxInput, "La borne maximale");
                break;
            case 3:
                operandFirst = RebuildFixnum(_variableItemInput, "L’objet");
                break;
            case 4:
                operandFirst = RebuildFixnum(_variableActorIdInput, "L’allié");
                operandSecond = RebuildFixnum(_variableActorParameterInput, "Le paramètre de l’allié");
                break;
            case 5:
                operandFirst = RebuildFixnum(_variableEnemyIdInput, "L’ennemi");
                operandSecond = RebuildFixnum(_variableEnemyParameterInput, "Le paramètre de l’ennemi");
                break;
            case 6:
                operandFirst = RebuildFixnum(_variableCharacterIdInput, "L’événement");
                operandSecond = RebuildFixnum(_variableCharacterParameterInput, "Le paramètre de l’événement");
                break;
            case 7:
                operandFirst = RebuildFixnum(_variableOtherInput, "Autre");
                break;
            default:
                throw new ArgumentException("Type d’opérande inconnu.");
        }

        var originalParameters = _original.Parameters;
        var rebuilt = new List<RubyValue>
        {
            PreserveRubyMetadata(originalParameters.ElementAtOrDefault(0), new RubyFixnum(startId)),
            PreserveRubyMetadata(originalParameters.ElementAtOrDefault(1), new RubyFixnum(endId)),
            PreserveRubyMetadata(originalParameters.ElementAtOrDefault(2), new RubyFixnum(operation)),
            PreserveRubyMetadata(originalParameters.ElementAtOrDefault(3), new RubyFixnum(_variableOperandType)),
            PreserveRubyMetadata(originalParameters.ElementAtOrDefault(4), operandFirst)
        };
        if (operandSecond != null)
            rebuilt.Add(PreserveRubyMetadata(originalParameters.ElementAtOrDefault(5), operandSecond));
        return rebuilt;
    }

    private static RubyFixnum RebuildFixnum(TextBox? input, string label)
    {
        if (input == null || !long.TryParse(input.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new ArgumentException($"« {label} » doit être un entier.");
        return new RubyFixnum(value);
    }

    private static RubyFixnum RebuildFixnum(ComboBox? input, string label)
    {
        if (input?.SelectedValue is not int value)
            throw new ArgumentException($"Sélectionnez « {label} ».");
        return new RubyFixnum(value);
    }

    private static RubyValue PreserveRubyMetadata(RubyValue? original, RubyValue replacement)
    {
        if (original != null)
            CopyInstanceVariables(original, replacement);
        return replacement;
    }

    private IReadOnlyList<RubyValue> RebuildTextParameters(RichTextBox editor, RubyString? original, string label)
    {
        var editedText = GetEditorText(editor);
        var rebuiltText = original != null
            ? RebuildString(original, editedText, label)
            : new RubyString(editedText);
        var parameters = _original.Parameters.ToList();
        if (parameters.Count == 0)
            parameters.Add(rebuiltText);
        else
            parameters[0] = rebuiltText;
        return parameters;
    }

    private static string GetEditorText(RichTextBox editor)
    {
        var text = new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Text;
        if (text.EndsWith("\r\n", StringComparison.Ordinal))
            text = text[..^2];
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    private IReadOnlyList<RubyValue> RebuildMoveRouteParameters()
    {
        if (_moveTarget?.SelectedValue is not int target)
            throw new ArgumentException("Sélectionnez une cible pour l’itinéraire.");

        var parameters = _original.Parameters.ToList();
        var targetValue = new RubyFixnum(target);
        if (parameters.Count > 0)
        {
            CopyInstanceVariables(parameters[0], targetValue);
            parameters[0] = targetValue;
        }
        else
        {
            parameters.Add(targetValue);
        }

        var original = _originalMoveRoute;
        var route = new RubyObject(original?.ClassName ?? "RPG::MoveRoute");
        if (original != null)
            CopyInstanceVariables(original, route);
        route.InstanceVariables["@repeat"] = _moveRepeat?.IsChecked == true ? RubyBool.True : RubyBool.False;
        route.InstanceVariables["@skippable"] = _moveSkippable?.IsChecked == true ? RubyBool.True : RubyBool.False;

        var routeList = new RubyArray();
        var originalList = original?.GetInstanceVariable<RubyArray>("@list");
        if (originalList != null)
            CopyInstanceVariables(originalList, routeList);
        foreach (var entry in _moveCommands)
        {
            var moveCommand = new RubyObject(entry.Original?.ClassName ?? "RPG::MoveCommand");
            if (entry.Original != null)
                CopyInstanceVariables(entry.Original, moveCommand);
            moveCommand.InstanceVariables["@code"] = new RubyFixnum(entry.Code);
            var commandParameters = new RubyArray();
            foreach (var value in entry.Parameters.Elements)
                commandParameters.Elements.Add(value);
            CopyInstanceVariables(entry.Parameters, commandParameters);
            moveCommand.InstanceVariables["@parameters"] = commandParameters;
            routeList.Elements.Add(moveCommand);
        }

        var terminator = _moveTerminator ?? new RubyObject("RPG::MoveCommand");
        if (_moveTerminator == null)
        {
            terminator.InstanceVariables["@code"] = new RubyFixnum(0);
            terminator.InstanceVariables["@parameters"] = new RubyArray();
        }
        routeList.Elements.Add(terminator);
        route.InstanceVariables["@list"] = routeList;

        if (parameters.Count > 1)
        {
            parameters[1] = route;
        }
        else
        {
            parameters.Add(route);
        }
        return parameters;
    }

    private void BuildMessageEditor(RubyString? original)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Texte du message",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 7)
        });
        _messageEditor = CreateCodeEditor(original?.Text ?? string.Empty, message: true);
        _messageEditor.MinHeight = 180;
        _messageEditor.Height = 270;
        panel.Children.Add(_messageEditor);
        panel.Children.Add(new TextBlock
        {
            Text = "Codes RMXP : \\V[n] variable · \\N[n] nom d’acteur · \\C[n] couleur · \\G monnaie · \\! pause · \\| attente",
            Foreground = Brush("#98A7BA"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        });
        FieldsPanel.Children.Add(panel);
    }

    private void BuildScriptEditor(string text)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Script Ruby",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 7)
        });
        _scriptEditor = CreateCodeEditor(text, message: false);
        _scriptEditor.PreviewKeyDown += ScriptEditor_PreviewKeyDown;
        _scriptEditor.MinHeight = 300;
        _scriptEditor.Height = 400;
        panel.Children.Add(_scriptEditor);
        panel.Children.Add(new TextBlock
        {
            Text = "Mots-clés, chaînes, nombres et commentaires sont colorés automatiquement.",
            Foreground = Brush("#98A7BA"),
            FontSize = 11,
            Margin = new Thickness(0, 7, 0, 0)
        });
        FieldsPanel.Children.Add(panel);
    }

    private RichTextBox CreateCodeEditor(string text, bool message)
    {
        var editor = new RichTextBox
        {
            AcceptsTab = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brush("#080B10"),
            Foreground = Brush("#D9E2EC"),
            BorderBrush = Brush("#344154"),
            BorderThickness = new Thickness(1),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13,
            Padding = new Thickness(10),
            IsUndoEnabled = true,
            UndoLimit = 100
        };
        editor.Document.PagePadding = new Thickness(0);
        editor.TextChanged += (_, _) =>
        {
            if (_updatingHighlight)
                return;
            _highlightTimer.Stop();
            _highlightTimer.Start();
        };
        SetEditorText(editor, text);
        ApplySyntaxHighlighting(editor, message);
        return editor;
    }

    private static void SetEditorText(RichTextBox editor, string text)
    {
        var document = new FlowDocument { PagePadding = new Thickness(0) };
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        foreach (var line in normalized.Split('\n'))
        {
            var paragraph = new Paragraph { Margin = new Thickness(0) };
            if (line.Length > 0)
                paragraph.Inlines.Add(new Run(line));
            document.Blocks.Add(paragraph);
        }
        editor.Document = document;
    }

    private void ApplySyntaxHighlighting(RichTextBox editor, bool message)
    {
        var content = new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Text;
        if (content.EndsWith("\r\n", StringComparison.Ordinal))
            content = content[..^2];
        var caretText = new TextRange(editor.Document.ContentStart, editor.CaretPosition).Text;
        content = NormalizeEditorLineEndings(content);
        var caretOffset = NormalizeEditorLineEndings(caretText).Length;
        caretOffset = Math.Clamp(caretOffset, 0, content.Length);

        _updatingHighlight = true;
        try
        {
            var document = new FlowDocument { PagePadding = new Thickness(0) };
            var lines = content.Split('\n');
            foreach (var line in lines)
            {
                var paragraph = new Paragraph { Margin = new Thickness(0) };
                var matches = message
                    ? Regex.Matches(line, @"\\(?:[VNPCG]|[.$|!><^{}]|[A-Z])(?:\[\d+\])?", RegexOptions.IgnoreCase)
                    : Regex.Matches(line, @"#.*$|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|\b(?:BEGIN|END|alias|and|begin|break|case|class|def|defined\?|do|else|elsif|end|ensure|false|for|if|in|module|next|nil|not|or|redo|rescue|retry|return|self|super|then|true|undef|unless|until|when|while|yield)\b|\b\d+(?:\.\d+)?\b|:[A-Za-z_]\w*[!?]?", RegexOptions.IgnoreCase);
                var cursor = 0;
                foreach (Match match in matches)
                {
                    if (match.Index > cursor)
                        paragraph.Inlines.Add(new Run(line[cursor..match.Index]) { Foreground = Brush("#D9E2EC") });
                    var color = message
                        ? "#C792EA"
                        : match.Value.StartsWith('#') ? "#7F9F7F"
                        : match.Value.StartsWith('"') || match.Value.StartsWith('\'') ? "#CE9178"
                        : char.IsDigit(match.Value[0]) ? "#B5CEA8"
                        : match.Value.StartsWith(':') ? "#DCDCAA"
                        : "#82AAFF";
                    paragraph.Inlines.Add(new Run(match.Value) { Foreground = Brush(color) });
                    cursor = match.Index + match.Length;
                }
                if (cursor < line.Length)
                    paragraph.Inlines.Add(new Run(line[cursor..]) { Foreground = Brush("#D9E2EC") });
                document.Blocks.Add(paragraph);
            }
            editor.Document = document;
            editor.CaretPosition = GetTextPosition(editor.Document, caretOffset);
        }
        finally
        {
            _updatingHighlight = false;
        }
    }

    private static TextPointer GetTextPosition(FlowDocument document, int offset)
    {
        var remaining = offset;
        var paragraphs = document.Blocks.OfType<Paragraph>().ToArray();
        for (var paragraphIndex = 0; paragraphIndex < paragraphs.Length; paragraphIndex++)
        {
            var paragraph = paragraphs[paragraphIndex];
            var paragraphLength = paragraph.Inlines.OfType<Run>().Sum(run => run.Text.Length);
            if (remaining <= paragraphLength)
            {
                foreach (var run in paragraph.Inlines.OfType<Run>())
                {
                    if (remaining <= run.Text.Length)
                        return run.ContentStart.GetPositionAtOffset(remaining, LogicalDirection.Forward) ?? run.ContentEnd;
                    remaining -= run.Text.Length;
                }
                return paragraph.ContentEnd;
            }
            remaining -= paragraphLength;
            if (paragraphIndex < paragraphs.Length - 1)
                remaining--;
        }
        return document.ContentEnd;
    }

    private static string NormalizeEditorLineEndings(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static void ScriptEditor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not RichTextBox editor)
            return;

        var currentLine = new TextRange(editor.CaretPosition.Paragraph.ContentStart, editor.CaretPosition).Text;
        var indentation = Regex.Match(currentLine, @"^[ \t]*").Value;
        var trimmedLine = currentLine.TrimEnd();
        if (Regex.IsMatch(trimmedLine, @"^end\b"))
        {
            indentation = indentation.Length >= 2 ? indentation[..^2] : string.Empty;
        }
        else if (Regex.IsMatch(trimmedLine, @"^(?:else|elsif|ensure|rescue|when)\b"))
        {
            indentation += "  ";
        }
        else if (Regex.IsMatch(trimmedLine, @"^(?:begin|case|class|def|for|if|module|unless|until|while)\b") ||
                 Regex.IsMatch(trimmedLine, @"\bdo\s*(?:\|[^|]*\|)?\s*(?:#.*)?$"))
        {
            indentation += "  ";
        }

        e.Handled = true;
        EditingCommands.EnterParagraphBreak.Execute(null, editor);
        if (indentation.Length > 0)
            editor.CaretPosition.InsertTextInRun(indentation);
    }

    private void BuildMoveRouteEditor(EventCommandEdit command)
    {
        _originalMoveRoute = command.Parameters.ElementAtOrDefault(1) as RubyObject;
        var route = _originalMoveRoute;
        var target = command.Parameters.FirstOrDefault() is RubyFixnum targetValue ? (int)targetValue.Value : 0;
        var targets = new[]
        {
            new KeyValuePair<int, string>(-1, "Cet événement"),
            new KeyValuePair<int, string>(0, "Le héros")
        }.ToList();
        if (target > 0)
            targets.Add(new KeyValuePair<int, string>(target, $"Événement {target}"));

        _moveTarget = new ComboBox
        {
            ItemsSource = targets,
            DisplayMemberPath = "Value",
            SelectedValuePath = "Key",
            SelectedValue = target,
            MinHeight = 32,
            Margin = new Thickness(0, 5, 0, 12)
        };
        _moveRepeat = new CheckBox
        {
            Content = "Répéter le déplacement",
            IsChecked = route?.GetInstanceVariable<RubyBool>("@repeat")?.Value ?? false,
            Margin = new Thickness(0, 0, 0, 6)
        };
        _moveSkippable = new CheckBox
        {
            Content = "Ignorer action impossible",
            IsChecked = route?.GetInstanceVariable<RubyBool>("@skippable")?.Value ?? false,
            Margin = new Thickness(0, 0, 0, 12)
        };

        var routeGrid = new Grid { Height = 480 };
        routeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(245) });
        routeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        routeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var routePanel = new DockPanel();
        var targetPanel = new StackPanel();
        targetPanel.Children.Add(new TextBlock { Text = "Cible de l’itinéraire", FontWeight = FontWeights.SemiBold });
        targetPanel.Children.Add(_moveTarget);
        targetPanel.Children.Add(_moveRepeat);
        targetPanel.Children.Add(_moveSkippable);
        DockPanel.SetDock(targetPanel, Dock.Top);
        routePanel.Children.Add(targetPanel);

        _moveCommandList = new ListBox { MinHeight = 260, DisplayMemberPath = nameof(MoveRouteCommand.DisplayText) };
        var existingCommands = route?.GetInstanceVariable<RubyArray>("@list");
        if (existingCommands != null)
        {
            var routeEntries = existingCommands.Elements.OfType<RubyObject>().ToArray();
            foreach (var value in routeEntries)
            {
                var code = value.GetInstanceVariable<RubyFixnum>("@code")?.AsInt32 ?? -1;
                var parameters = value.GetInstanceVariable<RubyArray>("@parameters") ?? new RubyArray();
                if (code == 0 && ReferenceEquals(value, routeEntries.LastOrDefault()))
                {
                    _moveTerminator = value;
                    continue;
                }
                _moveCommands.Add(new MoveRouteCommand(code, MoveCommandName(code), parameters, value));
            }
        }
        _moveCommandList.ItemsSource = _moveCommands;
        _moveCommandList.SelectionChanged += (_, _) => UpdateRouteCommandButtons();

        var routeActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        _moveUpButton = new Button { Content = "Monter", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 0) };
        _moveUpButton.Click += (_, _) => MoveRouteCommandSelection(-1);
        _moveDownButton = new Button { Content = "Descendre", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 0) };
        _moveDownButton.Click += (_, _) => MoveRouteCommandSelection(1);
        _moveRemoveButton = new Button { Content = "Supprimer", Padding = new Thickness(8, 4, 8, 4) };
        _moveRemoveButton.Click += (_, _) =>
        {
            var index = _moveCommandList.SelectedIndex;
            if (index < 0) return;
            _moveCommands.RemoveAt(index);
            _moveCommandList.Items.Refresh();
            if (_moveCommands.Count > 0) _moveCommandList.SelectedIndex = Math.Min(index, _moveCommands.Count - 1);
        };
        routeActions.Children.Add(_moveUpButton);
        routeActions.Children.Add(_moveDownButton);
        routeActions.Children.Add(_moveRemoveButton);
        DockPanel.SetDock(routeActions, Dock.Bottom);
        routePanel.Children.Add(routeActions);
        routePanel.Children.Add(_moveCommandList);
        routeGrid.Children.Add(routePanel);

        var actionGrid = new Grid();
        for (var i = 0; i < 3; i++)
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        AddRouteActionGroup(actionGrid, 0, "DÉPLACEMENT", MovementActions());
        AddRouteActionGroup(actionGrid, 1, "DIRECTION", DirectionActions());
        AddRouteActionGroup(actionGrid, 2, "OPTIONS", RouteOptionActions());
        Grid.SetColumn(actionGrid, 2);
        routeGrid.Children.Add(actionGrid);
        FieldsPanel.Children.Add(routeGrid);
        UpdateRouteCommandButtons();
    }

    private static RouteAction[] MovementActions() =>
    [
        new(1, "Un pas vers le bas"),
        new(2, "Un pas vers la gauche"),
        new(3, "Un pas vers la droite"),
        new(4, "Un pas vers le haut"),
        new(5, "Un pas bas/gauche"),
        new(6, "Un pas bas/droite"),
        new(7, "Un pas haut/gauche"),
        new(8, "Un pas haut/droite"),
        new(9, "Un pas direction aléatoire"),
        new(10, "Un pas vers le héros"),
        new(11, "Fuit le héros"),
        new(12, "Un pas en avant"),
        new(13, "Un pas en arrière")
    ];

    private static RouteAction[] DirectionActions() =>
    [
        new(16, "Regarde vers le bas"),
        new(17, "Regarde vers la gauche"),
        new(18, "Regarde vers la droite"),
        new(19, "Regarde vers le haut"),
        new(20, "Pivot de 90° à droite"),
        new(21, "Pivot de 90° à gauche"),
        new(22, "Pivot de 180°"),
        new(23, "Pivot de 90° au hasard"),
        new(24, "Regarde direction aléatoire"),
        new(25, "Regarde le héros"),
        new(26, "Tourne le dos au héros")
    ];

    private static RouteAction[] RouteOptionActions() =>
    [
        new(31, "Marche animée ON"),
        new(32, "Marche animée OFF"),
        new(33, "Animé à l’arrêt ON"),
        new(34, "Animé à l’arrêt OFF"),
        new(35, "Direction fixe ON"),
        new(36, "Direction fixe OFF"),
        new(37, "Traverse tout ON"),
        new(38, "Traverse tout OFF"),
        new(39, "Au-dessus de tout ON"),
        new(40, "Au-dessus de tout OFF"),
        new(15, "Attendre…", ["Durée (frames, 1–999)"], ["10"]),
        new(27, "Activer un interrupteur…", ["ID de l’interrupteur (1–999)"], ["1"]),
        new(28, "Désactiver un interrupteur…", ["ID de l’interrupteur (1–999)"], ["1"]),
        new(29, "Modifier la vitesse…", ["Vitesse (1–6)"], ["4"]),
        new(30, "Modifier la fréquence…", ["Fréquence (1–6)"], ["4"]),
        new(41, "Modifier l’apparence…", ["Nom du personnage", "Teinte (0–999)"], ["", "0"]),
        new(42, "Modifier l’opacité…", ["Opacité (0–255)"], ["255"]),
        new(43, "Modifier le mode de fusion…", ["Mode (0–2)"], ["0"]),
        new(44, "Jouer un effet sonore…", ["Nom du son", "Volume", "Tempo"], ["", "100", "100"]),
        new(45, "Insérer un script…", ["Script Ruby"], [""])
    ];

    private void AddRouteActionGroup(Grid grid, int column, string title, IReadOnlyList<RouteAction> actions)
    {
        var group = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 5, 0, 5, 0) };
        group.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("#98A7BA"),
            Margin = new Thickness(3, 0, 3, 7)
        });
        foreach (var action in actions)
        {
            var button = new Button
            {
                Content = action.Name,
                Tag = action,
                Height = 29,
                Padding = new Thickness(4, 2, 4, 2),
                Margin = new Thickness(0, 0, 0, 4),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                FontSize = 10,
                ToolTip = action.Name
            };
            button.Click += (_, _) =>
            {
                try
                {
                    AddRouteAction(action);
                }
                catch (ArgumentException ex)
                {
                    MessageBox.Show(this, ex.Message, "Paramètre de déplacement invalide", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            group.Children.Add(button);
        }
        Grid.SetColumn(group, column);
        grid.Children.Add(group);
    }

    private void AddRouteAction(RouteAction action)
    {
        var values = action.DefaultValues;
        if (action.ParameterLabels.Length > 0)
        {
            var enteredValues = PromptRouteParameters(action);
            if (enteredValues == null)
                return;
            values = enteredValues;
        }

        var parameters = new RubyArray();
        switch (action.Code)
        {
            case 15:
            case 27:
            case 28:
            case 29:
            case 30:
            case 42:
            case 43:
                if (!long.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                    throw new ArgumentException("La valeur doit être un entier.");
                if (action.Code == 15 && number is < 1 or > 999)
                    throw new ArgumentException("La durée d’attente doit être comprise entre 1 et 999 frames.");
                if (action.Code is 27 or 28 && number is < 1 or > 999)
                    throw new ArgumentException("L’identifiant de l’interrupteur doit être compris entre 1 et 999.");
                if (action.Code is 29 or 30 && number is < 1 or > 6)
                    throw new ArgumentException("La vitesse et la fréquence doivent être comprises entre 1 et 6.");
                if (action.Code == 42 && number is < 0 or > 255)
                    throw new ArgumentException("L’opacité doit être comprise entre 0 et 255.");
                if (action.Code == 43 && number is < 0 or > 2)
                    throw new ArgumentException("Le mode de fusion doit être compris entre 0 et 2.");
                if (number < 0)
                    throw new ArgumentException("La valeur doit être positive ou nulle.");
                parameters.Elements.Add(new RubyFixnum(number));
                break;
            case 41:
                if (!long.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var hue) || hue is < 0 or > 999)
                    throw new ArgumentException("La teinte doit être comprise entre 0 et 999.");
                parameters.Elements.Add(new RubyString(values[0]));
                parameters.Elements.Add(new RubyFixnum(hue));
                break;
            case 44:
                if (!int.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var volume) ||
                    !int.TryParse(values[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pitch) ||
                    volume is < 0 or > 100 || pitch is < 50 or > 150)
                    throw new ArgumentException("Le volume doit être entre 0 et 100, et le tempo entre 50 et 150.");
                var audio = new RubyObject("RPG::AudioFile");
                audio.InstanceVariables["@name"] = new RubyString(values[0]);
                audio.InstanceVariables["@volume"] = new RubyFixnum(volume);
                audio.InstanceVariables["@pitch"] = new RubyFixnum(pitch);
                parameters.Elements.Add(audio);
                break;
            case 45:
                parameters.Elements.Add(new RubyString(values[0]));
                break;
        }

        _moveCommands.Add(new MoveRouteCommand(action.Code, action.Name.TrimEnd('…'), parameters, null));
        _moveCommandList!.Items.Refresh();
        _moveCommandList.SelectedIndex = _moveCommands.Count - 1;
        _moveCommandList.ScrollIntoView(_moveCommandList.SelectedItem);
    }

    private string[]? PromptRouteParameters(RouteAction action)
    {
        var dialog = new Window
        {
            Title = action.Name.TrimEnd('…'),
            Owner = this,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            MinHeight = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = Brush("#10151E"),
            Foreground = Brush("#E6EDF5"),
            FontFamily = new FontFamily("Segoe UI")
        };
        var layout = new Grid { Margin = new Thickness(18) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var fields = new List<TextBox>();
        var fieldPanel = new StackPanel();
        for (var i = 0; i < action.ParameterLabels.Length; i++)
        {
            fieldPanel.Children.Add(new TextBlock
            {
                Text = action.ParameterLabels[i],
                Margin = new Thickness(0, 0, 0, 4),
                FontWeight = FontWeights.SemiBold
            });
            var input = new TextBox
            {
                Text = action.DefaultValues[i],
                MinHeight = 30,
                MaxLength = action.Code == 45 ? 0 : 3,
                AcceptsReturn = action.Code == 45,
                TextWrapping = action.Code == 45 ? TextWrapping.Wrap : TextWrapping.NoWrap,
                Height = action.Code == 45 ? 140 : double.NaN,
                Margin = new Thickness(0, 0, 0, 10)
            };
            fields.Add(input);
            fieldPanel.Children.Add(input);
        }
        Grid.SetRow(fieldPanel, 0);
        layout.Children.Add(fieldPanel);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Annuler", MinWidth = 85, Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => dialog.DialogResult = false;
        var accept = new Button { Content = "Ajouter", MinWidth = 85, Style = (Style)FindResource("PrimaryButtonStyle") };
        accept.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(accept);
        Grid.SetRow(buttons, 1);
        layout.Children.Add(buttons);
        dialog.Content = layout;
        return dialog.ShowDialog() == true ? fields.Select(field => field.Text).ToArray() : null;
    }

    private void MoveRouteCommandSelection(int direction)
    {
        if (_moveCommandList == null)
            return;
        var index = _moveCommandList.SelectedIndex;
        var destination = index + direction;
        if (index < 0 || destination < 0 || destination >= _moveCommands.Count)
            return;
        (_moveCommands[index], _moveCommands[destination]) = (_moveCommands[destination], _moveCommands[index]);
        _moveCommandList.Items.Refresh();
        _moveCommandList.SelectedIndex = destination;
    }

    private void UpdateRouteCommandButtons()
    {
        var index = _moveCommandList?.SelectedIndex ?? -1;
        _moveUpButton?.SetCurrentValue(IsEnabledProperty, index > 0);
        _moveDownButton?.SetCurrentValue(IsEnabledProperty, index >= 0 && index < _moveCommands.Count - 1);
        _moveRemoveButton?.SetCurrentValue(IsEnabledProperty, index >= 0);
    }

    private static string MoveCommandName(int code) => (code switch
    {
        1 => "Un pas vers le bas",
        2 => "Un pas vers la gauche",
        3 => "Un pas vers la droite",
        4 => "Un pas vers le haut",
        5 => "Un pas bas/gauche",
        6 => "Un pas bas/droite",
        7 => "Un pas haut/gauche",
        8 => "Un pas haut/droite",
        9 => "Un pas direction aléatoire",
        10 => "Un pas vers le héros",
        11 => "Fuit le héros",
        12 => "Un pas en avant",
        13 => "Un pas en arrière",
        15 => "Attendre",
        16 => "Regarde vers le bas",
        17 => "Regarde vers la gauche",
        18 => "Regarde vers la droite",
        19 => "Regarde vers le haut",
        20 => "Pivot de 90° à droite",
        21 => "Pivot de 90° à gauche",
        22 => "Pivot de 180°",
        23 => "Pivot de 90° au hasard",
        24 => "Regarde direction aléatoire",
        25 => "Regarde le héros",
        26 => "Tourne le dos au héros",
        27 => "Activer un interrupteur",
        28 => "Désactiver un interrupteur",
        29 => "Modifier la vitesse",
        30 => "Modifier la fréquence",
        31 => "Marche animée ON",
        32 => "Marche animée OFF",
        33 => "Animé à l’arrêt ON",
        34 => "Animé à l’arrêt OFF",
        35 => "Direction fixe ON",
        36 => "Direction fixe OFF",
        37 => "Traverse tout ON",
        38 => "Traverse tout OFF",
        39 => "Au-dessus de tout ON",
        40 => "Au-dessus de tout OFF",
        41 => "Modifier l’apparence",
        42 => "Modifier l’opacité",
        43 => "Modifier le mode de fusion",
        44 => "Jouer un effet sonore (SE)",
        45 => "Insérer un script",
        _ => $"Commande de déplacement {code}"
    });

    private ParameterNode BuildNode(
        RubyValue value,
        string label,
        int depth,
        bool forceMultiline = false,
        IReadOnlyList<KeyValuePair<long, string>>? numericChoices = null,
        string? audioSection = null)
    {
        var isComplex = value is RubyArray or RubyObject or RubyStruct or RubyHash;
        var container = new Border
        {
            Margin = new Thickness(0, 0, 0, 8),
            Padding = new Thickness(depth == 0 ? 12 : 8),
            BorderThickness = new Thickness(1),
            BorderBrush = Brush(depth == 0 ? "#3A4B61" : "#283548"),
            Background = Brush(depth == 0 ? "#202B3A" : "#18212D"),
            CornerRadius = new CornerRadius(6)
        };
        var stack = new StackPanel();
        if (depth > 0 && isComplex)
        {
            // Structures imbriquées repliables : les paramètres complexes ne prennent plus toute la fenêtre.
            container.Child = new Expander
            {
                Header = label,
                Content = stack,
                IsExpanded = value is RubyArray && depth == 1,
                Foreground = Brush("#DDE7F3"),
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(2)
            };
        }
        else
        {
            container.Child = stack;
            stack.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Foreground = Brush("#DDE7F3"), Margin = new Thickness(0, 0, 0, 8), FontSize = depth == 0 ? 13 : 12 });
        }
        var node = new ParameterNode(value, container);
        switch (value)
        {
            case RubyString s:
                node.Editor = new TextBox { Text = s.Text, MinHeight = 29, Padding = new Thickness(7, 4, 7, 4), AcceptsReturn = forceMultiline || s.Text.Contains('\n'), TextWrapping = forceMultiline || s.Text.Contains('\n') ? TextWrapping.Wrap : TextWrapping.NoWrap, MinWidth = 240, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                if (audioSection is null)
                {
                    stack.Children.Add(node.Editor);
                }
                else
                {
                    var audioPanel = new DockPanel();
                    var browseButton = new Button
                    {
                        Content = "Parcourir…",
                        Margin = new Thickness(8, 0, 0, 0),
                        Padding = new Thickness(10, 4, 10, 4),
                        VerticalAlignment = VerticalAlignment.Center,
                        IsEnabled = !string.IsNullOrWhiteSpace(_projectRoot),
                        ToolTip = string.IsNullOrWhiteSpace(_projectRoot)
                            ? "Aucun dossier de projet n’est disponible."
                            : $"Parcourir les fichiers Audio\\{audioSection}"
                    };
                    browseButton.Click += (_, _) => OpenAudioPicker(audioSection, node.Editor);
                    DockPanel.SetDock(browseButton, Dock.Right);
                    audioPanel.Children.Add(browseButton);
                    audioPanel.Children.Add(node.Editor);
                    stack.Children.Add(audioPanel);
                }
                break;
            case RubyFixnum n:
                if (numericChoices != null)
                {
                    var choices = numericChoices.ToList();
                    if (!choices.Any(choice => choice.Key == n.Value))
                        choices.Add(new KeyValuePair<long, string>(n.Value, $"Valeur native ({n.Value})"));
                    node.ChoiceEditor = new ComboBox
                    {
                        ItemsSource = choices,
                        DisplayMemberPath = "Value",
                        SelectedValuePath = "Key",
                        SelectedValue = n.Value,
                        MinHeight = 32,
                        MinWidth = 180,
                        Padding = new Thickness(6, 3, 6, 3),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    stack.Children.Add(node.ChoiceEditor);
                }
                else
                {
                    node.Editor = new TextBox { Text = n.Value.ToString(CultureInfo.InvariantCulture), MinHeight = 29, Padding = new Thickness(7, 4, 7, 4), MinWidth = 140 };
                    stack.Children.Add(node.Editor);
                }
                break;
            case RubyFloat f:
                node.Editor = new TextBox { Text = f.RawString, MinHeight = 29, Padding = new Thickness(7, 4, 7, 4), MinWidth = 140 };
                stack.Children.Add(node.Editor);
                break;
            case RubyBool b:
                node.Check = new CheckBox { Content = b.Value ? "Activé" : "Désactivé", IsChecked = b.Value, Margin = new Thickness(0, 3, 0, 0) };
                node.Check.Checked += (_, _) => node.Check.Content = "Activé";
                node.Check.Unchecked += (_, _) => node.Check.Content = "Désactivé";
                stack.Children.Add(node.Check);
                break;
            case RubySymbol symbol:
                node.Editor = new TextBox { Text = symbol.Name, MinHeight = 29, Padding = new Thickness(7, 4, 7, 4), MinWidth = 180 };
                stack.Children.Add(node.Editor);
                break;
            case RubyArray array:
                stack.Children.Add(new TextBlock { Text = array.Count == 0 ? "Liste vide" : $"{array.Count} élément(s) · sélectionnez un élément pour modifier sa valeur", Foreground = Brush("#98A7BA"), FontSize = 11, Margin = new Thickness(0, 0, 0, 7) });
                for (var i = 0; i < array.Count; i++) node.Children.Add(BuildNode(array[i], $"Élément {i + 1}", depth + 1));
                foreach (var child in node.Children) stack.Children.Add(child.Container);
                break;
            case RubyObject obj:
                stack.Children.Add(new TextBlock { Text = $"Structure native · {obj.ClassName}", Foreground = Brush("#82AAFF"), FontSize = 11, Margin = new Thickness(0, 0, 0, 7) });
                foreach (var pair in obj.InstanceVariables.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    var childAudioSection = obj.ClassName == "RPG::AudioFile" && pair.Key == "@name"
                        ? audioSection
                        : null;
                    node.NamedChildren.Add((pair.Key, BuildNode(
                        pair.Value,
                        FriendlyMemberName(pair.Key),
                        depth + 1,
                        audioSection: childAudioSection)));
                }
                foreach (var child in node.NamedChildren) stack.Children.Add(child.Node.Container);
                break;
            case RubyStruct structure:
                stack.Children.Add(new TextBlock { Text = $"Structure native · {structure.StructName}", Foreground = Brush("#82AAFF"), FontSize = 11, Margin = new Thickness(0, 0, 0, 7) });
                foreach (var pair in structure.Members.OrderBy(p => p.Key, StringComparer.Ordinal)) node.StructChildren.Add((pair.Key, BuildNode(pair.Value, FriendlyMemberName(pair.Key), depth + 1)));
                foreach (var child in node.StructChildren) stack.Children.Add(child.Node.Container);
                break;
            case RubyHash hash:
                stack.Children.Add(new TextBlock { Text = hash.Entries.Count == 0 ? "Table vide" : $"{hash.Entries.Count} entrée(s) · clé et valeur", Foreground = Brush("#98A7BA"), FontSize = 11, Margin = new Thickness(0, 0, 0, 7) });
                for (var i = 0; i < hash.Entries.Count; i++)
                {
                    var pair = hash.Entries[i];
                    var pairPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
                    var key = BuildNode(pair.Key, $"Clé {i + 1}", depth + 1);
                    var val = BuildNode(pair.Value, $"Valeur {i + 1}", depth + 1);
                    node.HashChildren.Add((key, val)); pairPanel.Children.Add(key.Container); pairPanel.Children.Add(val.Container); stack.Children.Add(pairPanel);
                }
                break;
            default:
                stack.Children.Add(new TextBlock { Text = value.ToString(), Foreground = Brush("#98A7BA"), TextWrapping = TextWrapping.Wrap });
                node.ReadOnly = true;
                break;
        }
        return node;
    }

    private static string ParameterLabel(int code, int index)
    {
        string[]? labels = code switch
        {
            102 => ["Choix disponibles", "Comportement en cas d’annulation"],
            103 => ["Variable cible", "Nombre maximal de chiffres"],
            111 => ["Type de condition", "Paramètre 2", "Paramètre 3", "Paramètre 4", "Paramètre 5"],
            121 => ["Premier interrupteur", "Dernier interrupteur", "Action (0 : activer, 1 : désactiver)"],
            122 => ["Première variable", "Dernière variable", "Opération", "Type de valeur", "Valeur / opérande"],
            123 => ["Interrupteur local", "Action (0 : activer, 1 : désactiver)"],
            124 => ["Action du chronomètre", "Minutes", "Secondes"],
            125 or 126 or 127 or 128 => ["Mode d’opération", "Identifiant", "Mode de quantité", "Quantité / opérande"],
            129 => ["Acteur", "Opération", "Position dans l’équipe"],
            131 => ["Fichier de skin"],
            132 or 133 => ["Fichier audio"],
            134 or 135 or 136 => ["Autorisation (0 : désactiver, 1 : activer)"],
            201 => ["Mode de destination", "Carte", "Mode de coordonnées", "X", "Y", "Direction", "Transition"],
            202 => ["Événement cible", "Mode de coordonnées", "X", "Y", "Direction"],
            203 => ["Direction du défilement", "Distance", "Vitesse", "Attendre la fin"],
            204 => ["Option de carte", "Valeur"],
            205 => ["Option du brouillard", "Nom", "Opacité", "Zoom", "Vitesse X", "Vitesse Y"],
            206 => ["Teinte du brouillard", "Durée"],
            207 => ["Cible de l’animation", "Animation", "Attendre la fin"],
            208 => ["Opacité"],
            209 => ["Cible du déplacement", "Itinéraire de déplacement"],
            223 => ["Durée", "Teinte (R, V, B, gris)", "Attendre la fin"],
            224 => ["Couleur du flash (R, V, B, alpha)", "Durée", "Attendre la fin"],
            225 => ["Puissance", "Vitesse", "Durée", "Attendre la fin"],
            231 => ["Numéro d’image", "Fichier", "Origine", "Mode de coordonnées", "X", "Y", "Zoom X", "Zoom Y", "Opacité", "Fusion"],
            232 => ["Numéro d’image", "Mode de coordonnées", "Origine", "X", "Y", "Zoom X", "Zoom Y", "Opacité", "Fusion", "Durée", "Attendre la fin"],
            233 => ["Numéro d’image", "Vitesse de rotation"],
            234 => ["Numéro d’image", "Teinte", "Durée", "Attendre la fin"],
            235 => ["Numéro d’image"],
            236 => ["Type de météo", "Puissance", "Durée"],
            241 or 245 or 249 or 250 => ["Fichier audio"],
            242 or 246 => ["Durée du fondu"],
            301 => ["Mode de rencontre", "Groupe d’ennemis", "Fuite autorisée", "Défaite autorisée"],
            302 => ["Objet / marchandise", "Identifiant", "Mode de prix", "Prix"],
            303 => ["Acteur", "Nombre de caractères minimum", "Nombre de caractères maximum"],
            311 or 312 or 315 or 316 => ["Cible", "Mode de modification", "Valeur", "Opération", "Opérande"],
            313 or 317 => ["Cible", "Opération", "Paramètre", "Action", "Valeur"],
            314 => ["Cible"],
            318 => ["Cible", "Opération", "Compétence", "Action"],
            319 => ["Cible", "Emplacement d’équipement", "Équipement"],
            320 => ["Acteur", "Nouveau nom"],
            321 => ["Acteur", "Classe", "Conserver l’expérience"],
            322 => ["Acteur", "Fichier de personnage", "Teinte du personnage", "Fichier de battler", "Teinte du battler"],
            331 or 332 => ["Ennemi", "Mode de modification", "Valeur", "Opération"],
            333 => ["Ennemi", "Opération", "État", "Résultat"],
            334 or 335 => ["Ennemi"],
            336 => ["Ennemi", "Nouvel ennemi"],
            337 => ["Cible", "Animation", "Attendre la fin"],
            338 => ["Cible", "Type de dégâts", "Valeur"],
            339 => ["Cible", "Acteur", "Action forcée", "Attendre la fin"],
            355 => ["Script Ruby"],
            _ => null
        };
        return labels != null && index < labels.Length ? labels[index] : $"Paramètre {index + 1}";
    }

    private static string? AudioSectionForCommand(int code) => code switch
    {
        132 or 241 => "BGM",
        245 => "BGS",
        133 or 249 => "ME",
        250 => "SE",
        _ => null
    };

    private void OpenAudioPicker(string section, TextBox? nameInput)
    {
        if (nameInput is null || string.IsNullOrWhiteSpace(_projectRoot))
            return;

        var currentVolume = _parameters.ElementAtOrDefault(1)?.Editor?.Text ?? "100";
        var currentTempo = _parameters.ElementAtOrDefault(2)?.Editor?.Text ?? "100";
        var picker = new AudioFilePickerWindow(section, _projectRoot, nameInput.Text, currentVolume, currentTempo)
        {
            Owner = this
        };
        if (picker.ShowDialog() == true && picker.SelectedAudioName is { } selectedName)
        {
            nameInput.Text = selectedName;
            if (_parameters.ElementAtOrDefault(1)?.Editor is { } volumeInput && picker.SelectedVolume is { } volume)
                volumeInput.Text = volume.ToString(CultureInfo.InvariantCulture);
            if (_parameters.ElementAtOrDefault(2)?.Editor is { } tempoInput && picker.SelectedTempo is { } tempo)
                tempoInput.Text = tempo.ToString(CultureInfo.InvariantCulture);
        }
    }

    private static IReadOnlyList<KeyValuePair<long, string>>? GetParameterChoices(int code, int index)
    {
        (long Value, string Label)[]? choices = (code, index) switch
        {
            (121, 2) or (123, 1) => [(0, "Activer"), (1, "Désactiver")],
            (124, 0) => [(0, "Démarrer"), (1, "Arrêter")],
            (125 or 126 or 127 or 128, 0) => [(0, "Augmenter"), (1, "Diminuer")],
            (125 or 126 or 127 or 128, 2) => [(0, "Valeur fixe"), (1, "Valeur variable")],
            (129, 1) => [(0, "Ajouter à l’équipe"), (1, "Retirer de l’équipe")],
            (134 or 135 or 136, 0) => [(0, "Interdire"), (1, "Autoriser")],
            (201, 0) => [(0, "Désignation directe"), (1, "Par variable")],
            (201, 2) => [(0, "Coordonnées directes"), (1, "Par variables")],
            (201, 5) => [(0, "Conserver"), (2, "Bas"), (4, "Gauche"), (6, "Droite"), (8, "Haut")],
            (203, 0) => [(2, "Bas"), (4, "Gauche"), (6, "Droite"), (8, "Haut")],
            (203, 2) => [(1, "Très lente"), (2, "Lente"), (3, "Modérée"), (4, "Normale"), (5, "Rapide"), (6, "Très rapide")],
            (207, 2) or (223, 2) or (224, 2) or (225, 3) => [(0, "Ne pas attendre"), (1, "Attendre la fin")],
            (231, 2) or (232, 2) => [(0, "Coin supérieur gauche"), (1, "Centré")],
            (231, 3) or (232, 1) => [(0, "Coordonnées directes"), (1, "Par variables")],
            (231, 9) or (232, 9) => [(0, "Normal"), (1, "Addition"), (2, "Soustraction")],
            (236, 0) => [(0, "Aucune"), (1, "Pluie"), (2, "Tempête"), (3, "Neige")],
            (301, 0) => [(0, "Désignation directe"), (1, "Par variable")],
            (302, 2) => [(0, "Prix normal"), (1, "Prix personnalisé")],
            _ => null
        };
        return choices?.Select(choice => new KeyValuePair<long, string>(choice.Value, choice.Label)).ToArray();
    }

    private static string FriendlyMemberName(string name)
    {
        var trimmed = name.TrimStart('@').Replace('_', ' ');
        return CultureInfo.GetCultureInfo("fr-FR").TextInfo.ToTitleCase(trimmed);
    }

    private RubyValue Rebuild(ParameterNode node)
    {
        switch (node.Original)
        {
            case RubyString originalString:
                return RebuildString(originalString, node.Editor?.Text ?? string.Empty, node.Label);
            case RubyFixnum:
                if (node.ChoiceEditor?.SelectedValue is long selectedValue)
                    return new RubyFixnum(selectedValue);
                if (!long.TryParse(node.Editor?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)) throw new ArgumentException($"« {node.Label} » doit être un entier.");
                return new RubyFixnum(integer);
            case RubyFloat f:
                if (!double.TryParse(node.Editor?.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var floating)) throw new ArgumentException($"« {node.Label} » doit être un nombre.");
                var rebuiltFloat = new RubyFloat(floating, node.Editor?.Text ?? f.RawString);
                CopyInstanceVariables(f, rebuiltFloat);
                return rebuiltFloat;
            case RubyBool:
                return node.Check?.IsChecked == true ? RubyBool.True : RubyBool.False;
            case RubySymbol:
                return new RubySymbol(node.Editor?.Text ?? string.Empty);
            case RubyArray array:
                var rebuiltArray = new RubyArray();
                foreach (var child in node.Children) rebuiltArray.Elements.Add(Rebuild(child));
                CopyInstanceVariables(node.Original, rebuiltArray);
                return rebuiltArray;
            case RubyObject obj:
                var rebuiltObject = new RubyObject(obj.ClassName);
                foreach (var pair in node.NamedChildren) rebuiltObject.InstanceVariables[pair.Name] = Rebuild(pair.Node);
                CopyInstanceVariables(obj, rebuiltObject, overwrite: false);
                return rebuiltObject;
            case RubyStruct structure:
                var rebuiltStruct = new RubyStruct(structure.StructName);
                foreach (var pair in node.StructChildren) rebuiltStruct.Members[pair.Name] = Rebuild(pair.Node);
                CopyInstanceVariables(structure, rebuiltStruct, overwrite: false);
                return rebuiltStruct;
            case RubyHash hash:
                var rebuiltHash = new RubyHash { DefaultValue = hash.DefaultValue };
                foreach (var pair in node.HashChildren) rebuiltHash.Entries.Add(new(Rebuild(pair.Key), Rebuild(pair.Value)));
                CopyInstanceVariables(hash, rebuiltHash);
                return rebuiltHash;
            default:
                return node.Original;
        }
    }

    private static void CopyInstanceVariables(RubyValue source, RubyValue destination, bool overwrite = true)
    {
        foreach (var pair in source.InstanceVariables)
            if (overwrite || !destination.InstanceVariables.ContainsKey(pair.Key)) destination.InstanceVariables[pair.Key] = pair.Value;
    }

    private static RubyString RebuildString(RubyString originalString, string editedText, string label)
    {
        var isUtf8 = originalString.InstanceVariables.TryGetValue("@E", out var encodingFlag) && encodingFlag is RubyBool { Value: true };
        if (!isUtf8)
        {
            try
            {
                _ = new UTF8Encoding(false, true).GetString(originalString.RawBytes);
                isUtf8 = originalString.RawBytes.Any(b => b >= 0x80);
            }
            catch (DecoderFallbackException) { isUtf8 = false; }
        }
        byte[] encoded;
        if (isUtf8) encoded = Encoding.UTF8.GetBytes(editedText);
        else
        {
            try { encoded = Encoding.GetEncoding(Encoding.Latin1.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetBytes(editedText); }
            catch (EncoderFallbackException ex) { throw new ArgumentException($"« {label} » contient des caractères non pris en charge par l’encodage natif du projet.", ex); }
        }
        var rebuiltString = new RubyString(encoded);
        CopyInstanceVariables(originalString, rebuiltString);
        return rebuiltString;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var indent = _indentFields.Count == 0
                ? _original.Indent
                : int.Parse(_indentFields[0].Text, CultureInfo.InvariantCulture);
            if (indent < 0 || indent > 99) throw new ArgumentException("L’indentation doit être comprise entre 0 et 99.");
            IReadOnlyList<RubyValue> parameters;
            if (_original.Code == 102)
            {
                parameters = RebuildChoicesParameters();
            }
            else if (_original.Code == 121)
            {
                parameters = RebuildSwitchParameters();
            }
            else if (_original.Code == 122)
            {
                parameters = RebuildVariableParameters();
            }
            else if (_messageEditor != null)
            {
                parameters = RebuildTextParameters(_messageEditor, _original.Parameters.FirstOrDefault() as RubyString, "Message");
            }
            else if (_scriptEditor != null)
            {
                parameters = RebuildTextParameters(_scriptEditor, _originalScript, "Script Ruby");
            }
            else if (_original.Code == 209)
            {
                parameters = RebuildMoveRouteParameters();
            }
            else parameters = _parameters.Select(Rebuild).ToArray();
            EditedCommand = new EventCommandEdit { Code = _original.Code, Indent = indent, Parameters = parameters };
            var error = EventCommandRegistry.Validate(EditedCommand);
            if (error != null) throw new ArgumentException(error);
            DialogResult = true;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Paramètres invalides", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private static SolidColorBrush Brush(string color)
    {
        var key = $"ThemeColor{color.TrimStart('#')}";
        if (Application.Current.TryFindResource(key) is SolidColorBrush themeBrush)
            return themeBrush;

        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private sealed class ParameterNode(RubyValue original, Border container)
    {
        public RubyValue Original { get; } = original;
        public Border Container { get; } = container;
        public string Label => (Container.Child as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "paramètre";
        public TextBox? Editor { get; set; }
        public ComboBox? ChoiceEditor { get; set; }
        public CheckBox? Check { get; set; }
        public bool ReadOnly { get; set; }
        public List<ParameterNode> Children { get; } = [];
        public List<(string Name, ParameterNode Node)> NamedChildren { get; } = [];
        public List<(string Name, ParameterNode Node)> StructChildren { get; } = [];
        public List<(ParameterNode Key, ParameterNode Value)> HashChildren { get; } = [];
    }

    private sealed record RouteAction(int Code, string Name, string[] ParameterLabels, string[] DefaultValues)
    {
        public RouteAction(int code, string name) : this(code, name, [], []) { }
    }

    private sealed record MoveRouteCommand(int Code, string Name, RubyArray Parameters, RubyObject? Original)
    {
        public string DisplayText
        {
            get
            {
                var values = Parameters.Elements.Select(value => value switch
                {
                    RubyString text => text.Text,
                    RubyObject audio when audio.ClassName == "RPG::AudioFile" =>
                        audio.GetInstanceVariable<RubyString>("@name")?.Text ?? "son",
                    _ => value.ToString()
                });
                var arguments = string.Join(", ", values.Where(value => !string.IsNullOrWhiteSpace(value)));
                return arguments.Length == 0 ? Name : $"{Name} · {arguments}";
            }
        }
    }
}
