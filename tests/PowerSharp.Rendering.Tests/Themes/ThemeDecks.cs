// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.ThemeVisuals;

/// <summary>The decks of the theme pictures: PowerPoint exports the pictures of the same files.</summary>
internal static class ThemeDecks
{
    private static readonly ColorSpec s_phClr = ColorSpec.FromScheme(SchemeColor.PlaceholderColor);

    /// <summary>
    /// A theme whose style lists can be told apart: fill 1 solid, fills 2 and 3 gradients to white and black, lines of 3, 8 and 16 points,
    /// shadows ever farther away, and a purple first dark color, which is not black.
    /// </summary>
    public static void Distinct(Theme theme)
    {
        var white = ColorSpec.FromSrgb(255, 255, 255);
        var black = ColorSpec.FromSrgb(0, 0, 0);
        theme.Colors.Dark1 = ColorSpec.FromSrgb(0x70, 0x10, 0x90);
        FormatScheme formats = theme.Formats;
        formats.SetFillStyle(0, Fill.Solid(s_phClr));
        formats.SetFillStyle(1, Gradient(90, s_phClr, white));
        formats.SetFillStyle(2, Gradient(0, s_phClr, black));
        formats.SetBackgroundFillStyle(0, Fill.Solid(s_phClr));
        formats.SetBackgroundFillStyle(1, Gradient(90, white, s_phClr));
        formats.SetBackgroundFillStyle(2, Gradient(0, black, s_phClr));
        double[] widths = [3, 8, 16];
        for (int i = 0; i < 3; i++)
        {
            formats.SetLineStyle(i, LineProperties.Solid(s_phClr, Length.FromPoints(widths[i])));
            var shadow = new OuterShadow(
                black, Length.FromPoints(0), Length.FromPoints(6 * (i + 1)), Angle.FromDegrees(45), Ratio.One, Ratio.One, Angle.Zero, Angle.Zero,
                RectAlignment.BottomLeft, RotateWithShape: false);
            formats.SetEffectStyle(i, new EffectStyle(new EffectList(OuterShadow: shadow), null, null));
        }
    }

    /// <summary>
    /// Slides of rectangles that take their fill, line or effect from the style matrix, with and without a color, and slides whose background
    /// does (TR-THM-004).
    /// </summary>
    public static Presentation StyleMatrix()
    {
        var deck = Presentation.Create();
        Distinct(deck.Masters[0].Theme);
        var accent = ColorSpec.FromScheme(SchemeColor.Accent2);
        int[][] rows =
        [
            [0, 1, 2, 3],
            [4, 7, 999, 1000],
            [1001, 1002, 1003, 1004],
        ];

        // Slides 1 to 3: fill, line and effect references of each index, the upper one of each pair with a color and the lower without.
        for (int kind = 0; kind < 3; kind++)
        {
            Slide slide = Blank(deck);
            for (int row = 0; row < rows.Length; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    for (int plain = 0; plain < 2; plain++)
                    {
                        double x = 40 + (column * 230);
                        double y = 30 + (row * 170) + (plain * 75);
                        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(
                            PresetShape.Rectangle, new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(170), Length.FromPoints(55)));
                        Style(shape, kind, rows[row][column], plain == 0 ? accent : null);
                    }
                }
            }
        }

        // Slides 4 to 11: background references.
        foreach (int index in new[] { 1001, 1002, 1003, 2, 1010 })
        {
            Blank(deck).Background.StyleReference = new BackgroundStyleReference(index, accent);
        }

        foreach (int index in new[] { 1001, 1002, 1000 })
        {
            Blank(deck).Background.StyleReference = new BackgroundStyleReference(index);
        }

        return deck;
    }

    /// <summary>The theme that <c>ApplyTheme</c> applies: other colors, other typefaces and the distinct style lists.</summary>
    public static Theme Applied()
    {
        using var source = Presentation.Create();
        Theme theme = source.Masters[0].Theme.Clone();
        Distinct(theme);
        theme.Name = "Applied";

        // A theme file without masters that carries an extra color scheme makes PowerPoint take the color map of that scheme for the
        // master it makes up, which is not what applying a theme to the masters of the deck does.
        foreach (ExtraColorScheme extra in theme.ExtraColorSchemes.ToArray())
        {
            _ = theme.ExtraColorSchemes.Remove(extra);
        }
        theme.Colors.Dark2 = ColorSpec.FromSrgb(0x20, 0x40, 0x20);
        theme.Colors.Accent1 = ColorSpec.FromSrgb(0x00, 0x80, 0x60);
        theme.Colors.Accent2 = ColorSpec.FromSrgb(0xC0, 0x30, 0x30);
        theme.Fonts.Major.Latin = new ThemeFont("Georgia");
        theme.Fonts.Minor.Latin = new ThemeFont("Verdana");
        return theme;
    }

    /// <summary>
    /// A deck whose colors, typefaces and styles all come from its theme: a title slide and two slides with a title, a body of bullets and
    /// shapes (TR-THM-008).
    /// </summary>
    public static Presentation ThemedContent()
    {
        var deck = Presentation.Create();
        AddText(deck.Slides.Add(deck.Layouts[0]), "Themed deck", "What the theme decides");
        for (int i = 0; i < 2; i++)
        {
            Slide slide = deck.Slides.Add(deck.Layouts[1]);
            AddText(slide, "Slide with shapes", "First point");
            for (int column = 0; column < 4; column++)
            {
                AutoShape shape = slide.Shapes.Shapes.AddAutoShape(
                    i == 0 ? PresetShape.Rectangle : PresetShape.Ellipse,
                    new Rect2D(Length.FromPoints(80 + (column * 210)), Length.FromPoints(380), Length.FromPoints(160), Length.FromPoints(90)));
                var color = ColorSpec.FromScheme((SchemeColor)((int)SchemeColor.Accent1 + column));
                shape.Style = new ShapeStyleReference
                {
                    Fill = new StyleMatrixReference(1 + (column % 3), color),
                    Line = new StyleMatrixReference(1, color),
                    Effect = new StyleMatrixReference(i, color),
                };
            }
        }

        return deck;
    }

    /// <summary>The template that <c>ApplyDesign</c> takes the design of: a deck with the applied theme and a band on its master.</summary>
    public static Presentation Template()
    {
        var template = Presentation.Create();
        template.ApplyTheme(Applied());
        AutoShape band = template.Masters[0].Shapes.Shapes.AddAutoShape(
            PresetShape.Rectangle, new Rect2D(Length.Zero, Length.FromPoints(500), Length.FromPoints(960), Length.FromPoints(40)));
        band.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2));
        _ = template.Slides.Add(template.Layouts[0]);
        return template;
    }

    private static void AddText(Slide slide, string title, string body)
    {
        string[] texts = [title, body];
        int next = 0;
        foreach (Shape shape in slide.Shapes.Shapes)
        {
            if (next < texts.Length && shape is AutoShape { Placeholder: not null, TextBody: { } text })
            {
                _ = text.Paragraphs[0].AppendRun(texts[next++]);
            }
        }
    }

    private static void Style(AutoShape shape, int kind, int index, ColorSpec? color)
    {
        var none = new StyleMatrixReference(0, null);
        var reference = new StyleMatrixReference(index, color);
        shape.Style = new ShapeStyleReference
        {
            Fill = kind == 0 ? reference : none,
            Line = kind == 1 ? reference : none,
            Effect = kind == 2 ? reference : none,
        };

        // A shadow needs something that casts it.
        if (kind == 2)
        {
            shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(230, 200, 60));
        }
    }

    private static Slide Blank(Presentation deck)
    {
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return slide;
    }

    private static GradientFill Gradient(double degrees, ColorSpec from, ColorSpec to)
    {
        return Fill.LinearGradient(Angle.FromDegrees(degrees), new GradientStop(Ratio.Zero, from), new GradientStop(Ratio.One, to));
    }
}
