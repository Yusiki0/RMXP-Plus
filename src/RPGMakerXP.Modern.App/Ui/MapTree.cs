using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RPGMakerXP.Modern.Core.Models;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Construit l'arborescence des cartes, identique dans l'explorateur et les sélecteurs de destination.</summary>
public static class MapTree
{
    public static Dictionary<int, TreeViewItem> Fill(ItemsControl tree, IReadOnlyList<MapInfo> maps, IReadOnlySet<int>? expanded = null)
    {
        tree.Items.Clear();
        var nodes = maps.ToDictionary(m => m.Id, m =>
        {
            var id = new TextBlock { Text = m.Id.ToString("D3"), FontWeight = FontWeights.Normal, FontSize = 11, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            id.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            var header = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            header.Children.Add(id);
            header.Children.Add(new TextBlock { Text = m.Name });
            var node = new TreeViewItem { Header = header, Tag = m, IsExpanded = expanded?.Contains(m.Id) ?? false };
            System.Windows.Automation.AutomationProperties.SetName(node, $"{m.Id:D3} {m.Name}");
            return node;
        });
        foreach (var map in maps)
            (map.ParentId > 0 && map.ParentId != map.Id && nodes.TryGetValue(map.ParentId, out var parent) ? (ItemsControl)parent : tree).Items.Add(nodes[map.Id]);
        return nodes;
    }

    public static void Reveal(TreeViewItem node)
    {
        for (var parent = node.Parent as TreeViewItem; parent != null; parent = parent.Parent as TreeViewItem) parent.IsExpanded = true;
        node.IsSelected = true;
        node.BringIntoView();
    }
}
