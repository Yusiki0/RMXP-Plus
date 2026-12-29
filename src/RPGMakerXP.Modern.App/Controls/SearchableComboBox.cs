using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;

namespace RPGMakerXP.Modern.Controls;

/// <summary>
/// Adds an isolated, per-combo search view to a ComboBox.
/// Typing filters only this control; choosing a result commits its ID.
/// </summary>
public static class SearchableComboBox
{
    public static void Enable(ComboBox comboBox, string prompt)
    {
        if (comboBox.ItemsSource is not IEnumerable source)
            throw new InvalidOperationException(L.T("Un sélecteur avec recherche doit utiliser une source de données."));

        var sourceItems = source.Cast<object>().ToList();
        var view = new ListCollectionView(sourceItems);
        var selectedValuePath = comboBox.SelectedValuePath;
        var displayMemberPath = comboBox.DisplayMemberPath;
        object? selectedValue = comboBox.SelectedValue;

        comboBox.ItemsSource = view;
        comboBox.SetResourceReference(FrameworkElement.StyleProperty, "SearchableComboBoxStyle");
        comboBox.IsEditable = true;
        comboBox.IsTextSearchEnabled = false;
        comboBox.StaysOpenOnEdit = true;
        comboBox.ToolTip = prompt;
        comboBox.Tag = prompt.StartsWith("🔍 ", StringComparison.Ordinal) ? prompt[2..] : prompt;

        var isUpdatingText = false;
        var isFiltering = false;
        var userQuery = string.Empty;
        var filterVersion = 0;
        TextBox? editableTextBox = null;

        void ApplyFilter(string query)
        {
            isFiltering = true;
            try
            {
                view.Filter = item => string.IsNullOrWhiteSpace(query) ||
                    GetDisplayText(item, displayMemberPath)
                        .Contains(query, StringComparison.CurrentCultureIgnoreCase);
                view.Refresh();
            }
            finally { isFiltering = false; }
        }

        object? FindSelectedItem()
        {
            if (string.IsNullOrEmpty(selectedValuePath))
                return null;

            return sourceItems.FirstOrDefault(item =>
            {
                var property = item.GetType().GetProperty(selectedValuePath, BindingFlags.Instance | BindingFlags.Public);
                return Equals(property?.GetValue(item), selectedValue);
            });
        }

        void RestoreSelection()
        {
            var match = FindSelectedItem();
            if (match is null) return;

            isUpdatingText = true;
            try
            {
                comboBox.SelectedValue = selectedValue;
                comboBox.Text = GetDisplayText(match, displayMemberPath);
            }
            finally { isUpdatingText = false; }
        }

        void OnEditableTextChanged(object sender, TextChangedEventArgs e)
        {
            if (isUpdatingText || isFiltering || editableTextBox is null ||
                !editableTextBox.IsKeyboardFocusWithin)
                return;

            userQuery = editableTextBox.Text;
            var query = userQuery;
            var version = ++filterVersion;
            comboBox.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (version != filterVersion || editableTextBox is null)
                    return;

                var caretIndex = editableTextBox.CaretIndex;
                var selectionStart = editableTextBox.SelectionStart;
                var selectionLength = editableTextBox.SelectionLength;
                ApplyFilter(query);

                if (editableTextBox.Text != query)
                {
                    isUpdatingText = true;
                    try
                    {
                        editableTextBox.Text = query;
                        if (selectionLength > 0)
                            editableTextBox.Select(selectionStart, selectionLength);
                        else
                            editableTextBox.CaretIndex = caretIndex;
                    }
                    finally { isUpdatingText = false; }
                }
            }));
            if (!comboBox.IsDropDownOpen)
                comboBox.IsDropDownOpen = true;
        }

        void AttachEditableTextBox()
        {
            if (comboBox.Template.FindName("PART_EditableTextBox", comboBox) is not TextBox textBox)
                return;

            if (ReferenceEquals(editableTextBox, textBox)) return;
            if (editableTextBox is not null)
                editableTextBox.TextChanged -= OnEditableTextChanged;

            editableTextBox = textBox;
            editableTextBox.TextChanged += OnEditableTextChanged;
        }

        comboBox.Loaded += (_, _) =>
        {
            AttachEditableTextBox();
            RestoreSelection();
        };
        comboBox.GotKeyboardFocus += (_, _) =>
        {
            AttachEditableTextBox();
            editableTextBox?.SelectAll();
        };

        comboBox.DropDownOpened += (_, _) =>
        {
            if (string.IsNullOrEmpty(userQuery))
                ApplyFilter(string.Empty);
        };

        comboBox.SelectionChanged += (_, _) =>
        {
            if (isFiltering || comboBox.SelectedValue is null)
                return;

            filterVersion++;
            selectedValue = comboBox.SelectedValue;
            userQuery = string.Empty;
            ApplyFilter(string.Empty);
            RestoreSelection();
        };

        comboBox.DropDownClosed += (_, _) =>
        {
            filterVersion++;
            userQuery = string.Empty;
            ApplyFilter(string.Empty);
            RestoreSelection();
        };

        comboBox.Unloaded += (_, _) =>
        {
            if (editableTextBox is not null)
            {
                editableTextBox.TextChanged -= OnEditableTextChanged;
                editableTextBox = null;
            }
        };
    }

    private static string GetDisplayText(object? item, string displayMemberPath)
    {
        if (item is null) return string.Empty;
        if (string.IsNullOrEmpty(displayMemberPath)) return item.ToString() ?? string.Empty;

        var property = item.GetType().GetProperty(displayMemberPath, BindingFlags.Instance | BindingFlags.Public);
        return property?.GetValue(item)?.ToString() ?? item.ToString() ?? string.Empty;
    }
}
