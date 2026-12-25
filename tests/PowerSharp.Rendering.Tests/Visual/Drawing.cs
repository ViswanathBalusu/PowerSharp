// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>Short ways to draw the slides of the fixtures. Lengths are points.</summary>
internal static class Drawing
{
    public static ColorSpec Ink { get; } = Rgb(0x30, 0x30, 0x38);

    public static ColorSpec Blue { get; } = Rgb(0x3C, 0x78, 0xB8);

    public static ColorSpec Orange { get; } = Rgb(0xD0, 0x78, 0x28);

    public static ColorSpec Green { get; } = Rgb(0x40, 0x90, 0x60);

    public static ColorSpec Pale { get; } = Rgb(0xE4, 0xEA, 0xF2);

    public static ColorSpec Rgb(byte red, byte green, byte blue)
    {
        return ColorSpec.FromSrgb(red, green, blue);
    }

    /// <summary>Adds a slide without shapes and with a white background.</summary>
    public static Slide AddSlide(Presentation deck)
    {
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        slide.Shapes.Shapes.Clear();
        slide.ShowMasterShapes = false;
        slide.Background.Properties = new BackgroundProperties(Fill.Solid(Rgb(0xFF, 0xFF, 0xFF)));
        return slide;
    }

    public static Rect2D Bounds(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    /// <summary>Adds a filled shape without a line and without the style of new shapes.</summary>
    public static AutoShape AddShape(Slide slide, string name, PresetShape preset, double x, double y, double width, double height, ColorSpec? fill = null)
    {
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(preset, Bounds(x, y, width, height));
        shape.Name = name;
        shape.Style = null;
        shape.Format.Fill = fill is null ? Fill.None : Fill.Solid(fill);
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    public static LineProperties Line(double width, ColorSpec? color = null)
    {
        return new LineProperties(Length.FromPoints(width), fill: Fill.Solid(color ?? Ink));
    }

    /// <summary>Adds a box with text in it; the text is dark and starts at the top left.</summary>
    public static AutoShape AddText(Slide slide, string name, double x, double y, double width, double height, string text, double size = 14, bool frame = true)
    {
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Bounds(x, y, width, height), text);
        shape.Name = name;
        shape.TextBody!.Properties.Wrap = TextWrapping.Square;
        shape.TextBody.Properties.Autofit = new Autofit.None();
        if (frame)
        {
            shape.Format.Line = Line(0.75, Rgb(0x90, 0x90, 0x98));
        }

        SetText(shape.TextBody, size, Ink);
        return shape;
    }

    /// <summary>Adds a small line that explains a shape.</summary>
    public static void AddLabel(Slide slide, double x, double y, double width, string text, double size = 9)
    {
        AutoShape label = AddText(slide, VisualFixture.Label + " " + text, x, y, width, size * 1.6, text, size, frame: false);
        TextBodyProperties body = label.TextBody!.Properties;
        body.InsetLeft = body.InsetTop = body.InsetRight = body.InsetBottom = Length.Zero;
    }

    public static void SetText(TextBody body, double size, ColorSpec color)
    {
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Size = Length.FromPoints(size);
            run.Properties.Fill = Fill.Solid(color);
        }
    }
}
