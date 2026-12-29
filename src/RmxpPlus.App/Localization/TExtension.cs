using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;

namespace RmxpPlus.Localization;

/// <summary>Translated text in XAML: <c>Header="{l:T 'Annuler'}"</c>. It changes along with the language.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension(string text) : MarkupExtension
{
    private static readonly Dictionary<string, Entry> Entries = [];

    static TExtension() => L.Changed += () => { foreach (var entry in Entries.Values) entry.Refresh(); };

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (!Entries.TryGetValue(text, out var entry)) Entries[text] = entry = new Entry(text);
        return new Binding(nameof(Entry.Value)) { Source = entry, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
    }

    private sealed class Entry(string text) : INotifyPropertyChanged
    {
        public string Value => L.T(text);
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }
}
