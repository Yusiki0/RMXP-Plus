using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RPGMakerXP.Modern;

public partial class ModernDialog : Window
{
    public string Caption { get; }
    public string Message { get; }
    public MessageBoxResult Result { get; private set; } = MessageBoxResult.None;

    private ModernDialog(Window? owner, string message, string caption, MessageBoxButton buttons, MessageBoxImage image)
    {
        InitializeComponent();
        Caption = caption;
        Message = message;
        DataContext = this;
        CaptionText.Text = caption;
        MessageText.Text = message;
        // Windows 11 dessine lui-même le contour arrondi.
        if (Environment.OSVersion.Version.Build >= 22000) Frame.BorderThickness = new Thickness();
        ConfigureIcon(image);
        ConfigureButtons(buttons);
        if (owner is not null)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                Result = buttons == MessageBoxButton.YesNoCancel ? MessageBoxResult.Cancel :
                         buttons == MessageBoxButton.OKCancel ? MessageBoxResult.Cancel :
                         buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.OK;
                Close();
            }
        };
    }

    public static MessageBoxResult Show(Window? owner, string message, string caption,
        MessageBoxButton buttons, MessageBoxImage image)
    {
        var dialog = new ModernDialog(owner, message, caption, buttons, image);
        dialog.ShowDialog();
        return dialog.Result;
    }

    private void ConfigureIcon(MessageBoxImage image)
    {
        var (glyph, color) = image switch
        {
            MessageBoxImage.Error or MessageBoxImage.Hand or MessageBoxImage.Stop => ("×", "#F87171"),
            MessageBoxImage.Warning or MessageBoxImage.Exclamation => ("!", "#FBBF24"),
            MessageBoxImage.Question => ("?", "#A78BFA"),
            _ => ("i", "#4EA1FF")
        };
        IconGlyph.Text = glyph;
        IconGlyph.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }

    private void ConfigureButtons(MessageBoxButton buttons)
    {
        switch (buttons)
        {
            case MessageBoxButton.OK:
                AddButton("OK", MessageBoxResult.OK, true);
                break;
            case MessageBoxButton.OKCancel:
                AddButton(L.T("Annuler"), MessageBoxResult.Cancel, false);
                AddButton("OK", MessageBoxResult.OK, true);
                break;
            case MessageBoxButton.YesNo:
                AddButton(L.T("Non"), MessageBoxResult.No, false);
                AddButton(L.T("Oui"), MessageBoxResult.Yes, true);
                break;
            case MessageBoxButton.YesNoCancel:
                AddButton(L.T("Annuler"), MessageBoxResult.Cancel, false);
                AddButton(L.T("Non"), MessageBoxResult.No, false);
                AddButton(L.T("Oui"), MessageBoxResult.Yes, true);
                break;
        }
    }

    private void AddButton(string label, MessageBoxResult result, bool primary)
    {
        var button = new Button
        {
            Content = label,
            MinWidth = 84,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(14, 6, 14, 6),
            Style = (Style)FindResource(primary ? "PrimaryButtonStyle" : "GhostButtonStyle"),
            IsDefault = primary,
            IsCancel = result == MessageBoxResult.Cancel
        };
        button.Click += (_, _) => { Result = result; Close(); };
        ButtonPanel.Children.Add(button);
    }
}
