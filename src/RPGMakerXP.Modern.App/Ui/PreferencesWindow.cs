using System.Windows.Controls;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using RPGMakerXP.Modern.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Préférences de l'éditeur : langue, thème, molette et mises à jour.</summary>
public sealed class PreferencesWindow : EditorWindow
{
    private readonly RubyArray _values;

    public string LanguageCode => L.Languages[_values[0].AsInt()].Code;
    public bool IsDark => _values[1].AsBool();
    public bool WheelZooms => _values[2].AsBool();
    public bool CheckUpdates => _values[3].AsBool();

    public PreferencesWindow() : base(L.T("Préférences"), null, 460, 440)
    {
        var settings = UserSettings.Current;
        var language = L.Languages.Select(l => l.Code).ToList().IndexOf(L.Language);
        _values = new RubyArray { Elements = { new RubyFixnum(language), RpgFactory.B(settings.IsDark), RpgFactory.B(settings.WheelZooms), RpgFactory.B(settings.CheckUpdates) } };
        Body = Form.Stack(
            Form.Field(L.T("Langue"), Form.Combo(Ref.At(_values.Elements, 0), L.Languages.Select(l => l.Name).ToArray(), 240)),
            Form.Muted(L.T("Les textes de votre projet ne sont pas traduits.")),
            Form.Group(L.T("Affichage"), Form.Stack(
                Form.Check(L.T("Mode sombre"), Ref.At(_values.Elements, 1)),
                Form.Check(L.T("La molette zoome (sinon : défile)"), Ref.At(_values.Elements, 2)))),
            Form.Group(L.T("Mises à jour"), Form.Check(L.T("Chercher une nouvelle version au démarrage"), Ref.At(_values.Elements, 3))));
    }

    protected override bool Accept() => true;
}
