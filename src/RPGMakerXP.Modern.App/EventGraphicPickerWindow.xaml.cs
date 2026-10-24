using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern;

public partial class EventGraphicPickerWindow : Window
{
    private static readonly int[] Directions = [2, 4, 6, 8];
    private readonly EventPageEdit _page;
    private readonly List<GraphicChoice> _graphics;
    private readonly List<GraphicChoice> _visibleGraphics = [];
    private int _selectedPattern;
    private int _selectedDirection;
    private bool _isInitializing = true;

    public EventGraphicPickerWindow(AssetResolver assetResolver, EventPageEdit page)
    {
        InitializeComponent();
        _page = page;
        _selectedPattern = Math.Clamp(page.Pattern, 0, 3);
        _selectedDirection = Array.IndexOf(Directions, page.Direction);
        if (_selectedDirection < 0)
            _selectedDirection = 0;

        _graphics = [];
        if (page.TileId > 0)
            _graphics.Add(new GraphicChoice($"(Tuile ID {page.TileId})", null, IsTileGraphic: true));
        _graphics.Add(new GraphicChoice("(Sans apparence)", null));
        _graphics.AddRange(assetResolver.EnumerateAssets("Graphics", "Characters")
            .Select(asset => new GraphicChoice(asset.Name, asset.Path)));

        if (!string.IsNullOrWhiteSpace(page.CharacterName) &&
            !_graphics.Any(graphic => string.Equals(graphic.Name, page.CharacterName, StringComparison.OrdinalIgnoreCase)))
        {
            var existingGraphicPath = assetResolver.ResolveAsset("Graphics", "Characters", page.CharacterName);
            var existingGraphic = existingGraphicPath != null
                ? new GraphicChoice(page.CharacterName, existingGraphicPath, IsCurrentAppearance: true)
                : new GraphicChoice(page.CharacterName, null, IsCurrentAppearance: true);
            _graphics.Insert(page.TileId > 0 ? 1 : 0, existingGraphic);
        }

        _visibleGraphics.AddRange(_graphics);
        GraphicList.ItemsSource = _visibleGraphics;
        OpacitySlider.Value = Math.Clamp(page.Opacity, 0, 255);
        HueSlider.Value = Math.Clamp(page.CharacterHue, 0, 360);
        SelectComboValue(BlendTypeCombo, page.BlendType);
        BuildFrameGrid();

        var currentGraphic = page.TileId > 0
            ? _graphics.FirstOrDefault(graphic => graphic.IsTileGraphic)
            : _graphics.FirstOrDefault(graphic => graphic.IsCurrentAppearance) ??
              _graphics.FirstOrDefault(graphic =>
                  string.Equals(graphic.Name, page.CharacterName, StringComparison.OrdinalIgnoreCase));
        GraphicList.SelectedItem = currentGraphic ?? _graphics[0];
        if (currentGraphic != null)
        {
            GraphicList.UpdateLayout();
            GraphicList.ScrollIntoView(currentGraphic);
        }
        _isInitializing = false;
        OpacityValueText.Text = ((int)OpacitySlider.Value).ToString(CultureInfo.InvariantCulture);
        HueValueText.Text = ((int)HueSlider.Value).ToString(CultureInfo.InvariantCulture);
        UpdateSelectedGraphic();
    }

    public EventPageEdit? EditedPage { get; private set; }

    private void GraphicSearchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = GraphicSearchInput.Text.Trim();
        var current = GraphicList.SelectedItem as GraphicChoice;
        var filtered = _graphics
            .Where(graphic => graphic.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .ToArray();

        _visibleGraphics.Clear();
        _visibleGraphics.AddRange(filtered);
        GraphicList.Items.Refresh();
        if (current != null && _visibleGraphics.Contains(current))
            GraphicList.SelectedItem = current;
        else if (_visibleGraphics.Count > 0)
            GraphicList.SelectedIndex = 0;
        else
        {
            SelectedGraphicText.Text = "Aucun charset correspondant";
            UpdateSelectedGraphic();
        }
    }

    private void BuildFrameGrid()
    {
        for (var directionIndex = 0; directionIndex < Directions.Length; directionIndex++)
        {
            for (var pattern = 0; pattern < 4; pattern++)
            {
                var frameIndex = directionIndex * 4 + pattern;
                var image = new Image
                {
                    Width = 40,
                    Height = 48,
                    Stretch = Stretch.Uniform
                };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
                var button = new Button
                {
                    Tag = frameIndex,
                    Width = 62,
                    Height = 66,
                    Margin = new Thickness(2),
                    Padding = new Thickness(3),
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Content = image,
                    ToolTip = $"{DirectionName(Directions[directionIndex])} · motif {pattern}"
                };
                button.Click += FrameButton_Click;
                FrameGrid.Children.Add(button);
            }
        }
    }

    private void GraphicList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitializing)
            UpdateSelectedGraphic();
    }

    private void UpdateSelectedGraphic()
    {
        if (GraphicList.SelectedItem is not GraphicChoice graphic)
            return;

        SelectedGraphicText.Text = graphic.Path == null
            ? graphic.IsTileGraphic ? "Apparence de tuile conservée" :
                graphic.Name == "(Sans apparence)" ? "Aucun charset" : $"{graphic.Name} · fichier introuvable"
            : $"{graphic.Name} · {Path.GetFileName(graphic.Path)}";

        BitmapSource? bitmap = null;
        if (graphic.Path != null)
        {
            try
            {
                var source = new BitmapImage();
                source.BeginInit();
                source.UriSource = new Uri(graphic.Path, UriKind.Absolute);
                source.CacheOption = BitmapCacheOption.OnLoad;
                source.EndInit();
                source.Freeze();
                bitmap = source;
            }
            catch (IOException ex)
            {
                SelectedGraphicText.Text = $"{graphic.Name} · lecture impossible : {ex.Message}";
            }
            catch (NotSupportedException ex)
            {
                SelectedGraphicText.Text = $"{graphic.Name} · format invalide : {ex.Message}";
            }
            catch (InvalidOperationException ex)
            {
                SelectedGraphicText.Text = $"{graphic.Name} · lecture impossible : {ex.Message}";
            }
        }

        for (var index = 0; index < FrameGrid.Children.Count; index++)
        {
            var button = (Button)FrameGrid.Children[index];
            var frameImage = (Image)button.Content;
            frameImage.Source = GetFrame(bitmap, index);
            frameImage.Opacity = OpacitySlider.Value / 255.0;
            var isSelected = index == _selectedDirection * 4 + _selectedPattern;
            if (isSelected)
            {
                button.SetResourceReference(Button.BorderBrushProperty, "AccentBrush");
                button.SetResourceReference(Button.BackgroundProperty, "SelectionBrush");
            }
            else
            {
                button.BorderBrush = Brushes.Transparent;
                button.Background = Brushes.Transparent;
            }
            button.IsEnabled = bitmap != null;
        }

        UpdateFrameDescription();
    }

    private static BitmapSource? GetFrame(BitmapSource? bitmap, int index)
    {
        if (bitmap == null)
            return null;

        var frameWidth = bitmap.PixelWidth / 4;
        var frameHeight = bitmap.PixelHeight / 4;
        if (frameWidth <= 0 || frameHeight <= 0)
            return null;

        var pattern = index % 4;
        var directionRow = index / 4;
        var frame = new CroppedBitmap(
            bitmap,
            new Int32Rect(pattern * frameWidth, directionRow * frameHeight, frameWidth, frameHeight));
        frame.Freeze();
        return frame;
    }

    private void FrameButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: int frameIndex })
            return;

        _selectedDirection = frameIndex / 4;
        _selectedPattern = frameIndex % 4;
        UpdateSelectedGraphic();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OpacityValueText != null)
            OpacityValueText.Text = ((int)e.NewValue).ToString(CultureInfo.InvariantCulture);
        if (!_isInitializing)
            UpdateSelectedGraphic();
    }

    private void HueSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (HueValueText != null)
            HueValueText.Text = ((int)e.NewValue).ToString(CultureInfo.InvariantCulture);
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        if (GraphicList.SelectedItem is not GraphicChoice graphic)
            return;

        EditedPage = _page with
        {
            CharacterName = graphic.IsTileGraphic || graphic.Name == "(Sans apparence)" ? string.Empty : graphic.Name,
            TileId = graphic.IsTileGraphic ? _page.TileId : 0,
            CharacterHue = (int)HueSlider.Value,
            Direction = Directions[_selectedDirection],
            Pattern = _selectedPattern,
            Opacity = (int)OpacitySlider.Value,
            BlendType = ReadSelectedValue(BlendTypeCombo)
        };
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void UpdateFrameDescription()
    {
        FrameDescriptionText.Text =
            $"{DirectionName(Directions[_selectedDirection])} · motif {_selectedPattern}";
    }

    private static string DirectionName(int direction) => direction switch
    {
        2 => "Bas",
        4 => "Gauche",
        6 => "Droite",
        8 => "Haut",
        _ => "Bas"
    };

    private static void SelectComboValue(ComboBox comboBox, int value)
    {
        var tag = value.ToString(CultureInfo.InvariantCulture);
        if (!comboBox.Items.Cast<ComboBoxItem>()
                .Any(item => string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal)))
        {
            comboBox.Items.Add(new ComboBoxItem
            {
                Content = $"{tag} - Valeur existante",
                Tag = tag
            });
        }
        comboBox.SelectedValue = tag;
    }

    private static int ReadSelectedValue(ComboBox comboBox) =>
        int.TryParse(comboBox.SelectedValue?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;

    private sealed record GraphicChoice(
        string Name,
        string? Path,
        bool IsTileGraphic = false,
        bool IsCurrentAppearance = false);
}
