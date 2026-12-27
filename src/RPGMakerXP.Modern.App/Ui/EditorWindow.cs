using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Cadre commun des fenêtres d'édition : titre, aide, contenu et pied Valider / Appliquer / Annuler.</summary>
public abstract class EditorWindow : Window
{
    private readonly ContentControl _body = new() { Focusable = false };
    private readonly StackPanel _footer = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    protected TextBlock FooterText { get; } = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 11 };
    protected Button AcceptButton { get; }

    protected EditorWindow(string title, string? hint, double width, double height, bool canApply = false, string accept = "Valider", bool showCancel = true)
    {
        Title = title;
        Width = width;
        Height = height;
        MinWidth = Math.Min(width, 420);
        MinHeight = Math.Min(height, 240);
        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, "WindowBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        SetResourceReference(FontFamilyProperty, "OutfitFont");
        FontSize = 13;
        FontWeight = FontWeights.Medium;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        FooterText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        var root = new DockPanel { Margin = new Thickness(16) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold });
        if (hint != null) header.Children.Add(Form.Muted(hint, new Thickness(0, 4, 0, 0)));
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        AcceptButton = new Button { Content = accept, MinWidth = 96, IsDefault = true };
        AcceptButton.SetResourceReference(StyleProperty, "PrimaryButtonStyle");
        AcceptButton.Click += (_, _) => { if (TryAccept()) Finish(true); };
        if (showCancel) AddFooterButton("Annuler", () => Finish(false)).IsCancel = true;
        else AcceptButton.IsCancel = true;
        if (canApply) AddFooterButton("Appliquer", () => TryAccept());
        _footer.Children.Add(AcceptButton);

        var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(_footer, Dock.Right);
        bottom.Children.Add(_footer);
        bottom.Children.Add(FooterText);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(_body);
        Content = root;
    }

    protected UIElement? Body { get => _body.Content as UIElement; set => _body.Content = value; }

    protected Button AddFooterButton(string label, Action action)
    {
        var button = new Button { Content = label, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        button.Click += (_, _) => action();
        _footer.Children.Insert(Math.Max(0, _footer.Children.Contains(AcceptButton) ? _footer.Children.Count - 1 : _footer.Children.Count), button);
        return button;
    }

    /// <summary>Valide et transmet les modifications. Renvoyer faux garde la fenêtre ouverte.</summary>
    protected abstract bool Accept();

    private bool TryAccept()
    {
        // Le champ en cours de saisie doit valider sa valeur avant la lecture du formulaire.
        if (Keyboard.FocusedElement is TextBox box) { AcceptButton.Focus(); if (box.IsKeyboardFocused) Keyboard.ClearFocus(); }
        try { return Accept(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            ModernDialog.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    protected bool ApplyNow() => TryAccept();

    protected void Finish(bool result)
    {
        if (System.Windows.Interop.ComponentDispatcher.IsThreadModal) DialogResult = result;
        else Close();
    }

    public bool ShowFor(Window? owner)
    {
        if (owner is { IsLoaded: true }) Owner = owner;
        return ShowDialog() == true;
    }
}
