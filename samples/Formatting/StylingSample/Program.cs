// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Styles shapes with a gradient, a pattern, a picture, an arrow and shadows on a slide with a background, and writes the slide as PPTX and PNG (FR-FMT-410). The first argument is the
// folder of the files; without it a temporary folder is used.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-styling-").FullName;
string file = Path.Combine(folder, "styling.pptx");
using (var presentation = Presentation.Create())
{
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    slide.Shapes.Shapes.Clear();
    slide.Background.SetFill(Fill.LinearGradient(
        Angle.FromDegrees(90),
        new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(255, 255, 255)),
        new GradientStop(Ratio.One, ColorSpec.FromSrgb(214, 226, 240))));

    AutoShape gradient = Add(slide, "Gradient", PresetShape.RoundRectangle, 1);
    gradient.Format.Fill = Fill.LinearGradient(
        Angle.FromDegrees(45),
        new GradientStop(Ratio.Zero, ColorSpec.FromScheme(SchemeColor.Accent1)),
        new GradientStop(Ratio.One, ColorSpec.FromScheme(SchemeColor.Accent4)));
    gradient.Format.Line = LineProperties.Solid(ColorSpec.FromScheme(SchemeColor.Dark2), Length.FromPoints(3)) with { Dash = LineDash.Preset(PresetLineDash.Dash) };

    AutoShape pattern = Add(slide, "Pattern", PresetShape.Rectangle, 5);
    pattern.Format.Fill = Fill.Pattern(PresetPattern.DiagonalCross, ColorSpec.FromScheme(SchemeColor.Accent2), ColorSpec.FromScheme(SchemeColor.Light1));
    pattern.Format.Effects = new EffectList(OuterShadow: Shadow());

    AutoShape picture = Add(slide, "Picture", PresetShape.Ellipse, 9);
    picture.Format.Fill = Fill.Picture(presentation.Images.Add(Rings()).Reference);
    picture.Format.Effects = new EffectList(OuterShadow: Shadow(), Glow: new Glow(ColorSpec.FromScheme(SchemeColor.Accent4), Length.FromPoints(8)));

    AutoShape arrow = slide.Shapes.Shapes.AddAutoShape(PresetShape.Line, new Rect2D(Length.FromInches(1), Length.FromInches(5.5), Length.FromInches(11), Length.Zero));
    arrow.Name = "Arrow";
    arrow.Format.Line = LineProperties.Solid(ColorSpec.FromScheme(SchemeColor.Accent2), Length.FromPoints(6)) with
    {
        Head = new LineEnd(LineEndType.Oval),
        Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large),
    };

    presentation.Save(file);
}

// What the file holds, and how it looks.
using var saved = Presentation.Load(file);
Slide page = saved.Slides[0];
Console.WriteLine($"background: {page.Background.GetEffective().Fill.Value.GetType().Name}");
foreach (AutoShape shape in page.Shapes.Shapes.OfType<AutoShape>())
{
    EffectiveShapeFormat format = shape.GetEffectiveFormat();
    string effects = shape.Format.Effects is not EffectList list ? "none" : list.Glow is null ? "shadow" : "shadow, glow";
    string end = shape.Format.Line?.Tail is { } tail ? tail.Type.ToString() : "none";
    Console.WriteLine($"{shape.Name}: fill {format.Fill.Value.GetType().Name}, line end {end}, effects {effects}");
}

using RenderedImage image = page.RenderToImage(new RasterOptions { Width = 1280 });
image.Save(Path.Combine(folder, "styling.png"));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"styling.png: {image.Width} x {image.Height}"));

static AutoShape Add(Slide slide, string name, PresetShape shape, double left)
{
    AutoShape added = slide.Shapes.Shapes.AddAutoShape(shape, new Rect2D(Length.FromInches(left), Length.FromInches(1.5), Length.FromInches(3), Length.FromInches(3)));
    added.Name = name;
    return added;
}

static OuterShadow Shadow()
{
    return new OuterShadow(ColorSpec.FromSrgb(90, 90, 90), Length.FromPoints(6), Length.FromPoints(5), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, true);
}

// Rings in two colors.
static byte[] Rings()
{
    using var image = RasterImage.Create(300, 300, PixelFormat.Rgb24);
    for (int y = 0; y < image.Height; y++)
    {
        Span<byte> row = image.GetRowSpan(y);
        for (int x = 0; x < image.Width; x++)
        {
            int square = ((x - 150) * (x - 150)) + ((y - 150) * (y - 150));
            (byte red, byte green, byte blue) = square / 2500 % 2 == 0 ? ((byte)30, (byte)110, (byte)120) : ((byte)240, (byte)220, (byte)170);
            (row[x * 3], row[(x * 3) + 1], row[(x * 3) + 2]) = (red, green, blue);
        }
    }

    using var output = new MemoryStream();
    image.Encode(output, new PngEncoderOptions());
    return output.ToArray();
}
