using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RPGMakerXP.Modern.Controls;

/// <summary>
/// Symboles posés sur les tuiles d'un tileset. Tous sont dessinés dans un carré de 32 unités, avec un contour sombre
/// pour rester lisibles sur n'importe quelle image.
/// </summary>
public static class TileMarks
{
    public const double Size = 32;

    private static readonly Brush Ink = Solid(0xF0, 0x10, 0x14, 0x1C), Open = Solid(0xFF, 0x6F, 0xE3, 0x9B), Closed = Solid(0xFF, 0xFF, 0x5C, 0x5C),
        Arrow = Solid(0xFF, 0xFF, 0xFF, 0xFF), Shape = Solid(0xFF, 0xFF, 0xD1, 0x4D), Water = Solid(0xFF, 0x6C, 0xBE, 0xFF), Faint = Solid(0xA0, 0xFF, 0xFF, 0xFF);

    /// <summary>Voile qui détache les symboles de l'image de la tuile.</summary>
    public static Brush Veil { get; } = Solid(0x1E, 0x0C, 0x10, 0x18);
    public static Brush ClosedVeil { get; } = Solid(0x38, 0x9A, 0x10, 0x18);

    public static Drawing Passable { get; } = Stroke(new EllipseGeometry(new Point(16, 16), 5, 5), Open, 1.8);
    public static Drawing Blocked { get; } = Stroke(Geometry.Parse("M11.5,11.5 L20.5,20.5 M20.5,11.5 L11.5,20.5"), Closed, 2.1);
    public static Drawing Square { get; } = Stroke(new RectangleGeometry(new Rect(11, 11, 10, 10), 1, 1), Shape, 1.8);
    public static Drawing Bush { get; } = Stroke(Geometry.Parse("M9,14 Q12.5,10 16,14 T23,14 M9,19.5 Q12.5,15.5 16,19.5 T23,19.5"), Open, 1.8);
    public static Drawing Counter { get; } = Fill(Geometry.Parse("M16,10.5 L21.5,16 L16,21.5 L10.5,16 Z"), Water, 1.6);
    /// <summary>Attribut absent : un simple point discret.</summary>
    public static Drawing None { get; } = Fill(new EllipseGeometry(new Point(16, 16), 1.2, 1.2), Faint, 0.6);

    // Indice = bits de passage bloqués (1 bas, 2 gauche, 4 droite, 8 haut).
    private static readonly Drawing[] Sides = Enumerable.Range(0, 16).Select(BuildSides).ToArray();
    private static readonly Dictionary<int, Drawing> Numbers = [];

    /// <summary>Une flèche sur chaque bord ouvert, une barre rouge le long de chaque bord fermé.</summary>
    public static Drawing Directions(int blocked) => Sides[blocked & 15];
    /// <summary>Valeur exacte : Pokémon Essentials, par exemple, utilise des tags de terrain au-delà de 7.</summary>
    public static Drawing Number(int value)
    {
        if (value == 0) return None;
        if (!Numbers.TryGetValue(value, out var drawing)) Numbers[value] = drawing = BuildNumber(value);
        return drawing;
    }

    /// <summary>Quart de tuile visé par la souris (même numérotation que les bits), ou rond central pour 15.</summary>
    public static Geometry Zone(int bit)
    {
        if (bit == 15) return new EllipseGeometry(new Point(16, 16), CenterRadius * Size, CenterRadius * Size);
        return new CombinedGeometry(GeometryCombineMode.Exclude, Turned(Geometry.Parse("M0,0 L32,0 L16,16 Z"), bit), Zone(15));
    }
    /// <summary>Rayon de la zone centrale, en fraction de tuile.</summary>
    public const double CenterRadius = 0.19;

    /// <summary>Côté désigné par une position dans la tuile (0 à 1) : un bit de passage, ou 15 au centre.</summary>
    public static int SideAt(Point at)
    {
        double dx = at.X - 0.5, dy = at.Y - 0.5;
        if (dx * dx + dy * dy < CenterRadius * CenterRadius) return 15;
        return Math.Abs(dx) > Math.Abs(dy) ? (dx < 0 ? 2 : 4) : (dy < 0 ? 8 : 1);
    }

    private static Drawing BuildSides(int blocked)
    {
        var group = new DrawingGroup();
        // Les barres d'abord : aux angles, une flèche voisine reste entière.
        foreach (var bit in new[] { 8, 2, 4, 1 })
            if ((blocked & bit) != 0) group.Children.Add(Fill(Turned(new RectangleGeometry(new Rect(5, 1.3, 22, 2.1), 1, 1), bit), Closed, 1.2));
        foreach (var bit in new[] { 8, 2, 4, 1 })
            if ((blocked & bit) == 0) group.Children.Add(Fill(Turned(Geometry.Parse("M16,1.8 L19.2,5.6 L12.8,5.6 Z"), bit), Arrow, 1.3));
        group.Freeze();
        return group;
    }

    private static Drawing BuildNumber(int value)
    {
        var text = new FormattedText(value.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), value is > 0 and < 10 ? 15 : value is > 0 and < 100 ? 13.5 : 10, Shape, 1);
        return Fill(text.BuildGeometry(new Point(16 - text.Width / 2, 16 - text.Height / 2)), Shape, 2);
    }

    // Les géométries sont écrites pour le bord haut.
    private static Geometry Turned(Geometry top, int bit)
    {
        var geometry = top.Clone();
        geometry.Transform = new RotateTransform(bit switch { 4 => 90, 1 => 180, 2 => 270, _ => 0 }, 16, 16);
        return geometry;
    }
    private static Drawing Stroke(Geometry geometry, Brush color, double width)
    {
        var group = new DrawingGroup();
        foreach (var (brush, thickness) in new[] { (Ink, width + 1.5), (color, width) })
            group.Children.Add(new GeometryDrawing(null, new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, geometry));
        group.Freeze();
        return group;
    }
    private static Drawing Fill(Geometry geometry, Brush color, double outline = 2.4)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Ink, new Pen(Ink, outline) { LineJoin = PenLineJoin.Round }, geometry));
        group.Children.Add(new GeometryDrawing(color, null, geometry));
        group.Freeze();
        return group;
    }
    private static Brush Solid(byte a, byte r, byte g, byte b) { var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b)); brush.Freeze(); return brush; }
}
