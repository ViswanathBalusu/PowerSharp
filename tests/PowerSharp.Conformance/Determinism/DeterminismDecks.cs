// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Conformance.Xps;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Determinism;

/// <summary>
/// The decks of the determinism tests that need no corpus: built here, so that every runner has them. A new deck takes its creation time, and from it the seed of its identifiers, from the clock of its
/// options: with the clock of the system each runner compared a deck of its own.
/// </summary>
internal static class DeterminismDecks
{
    /// <summary>Gets the inputs: text of several scripts, drawings with everything that has a vectorized kernel, and an almost empty deck.</summary>
    internal static (string Name, byte[] Data)[] Built()
    {
        return [("multilingual", XpsDeterminismTests.MultilingualDeck()), ("drawing", Drawing()), ("minimal", MinimalPptx.Transitional())];
    }

    /// <summary>Gradients, a pattern, a scaled and cropped picture, transparency, shadow, glow, soft edges, dashes, a table and a chart.</summary>
    internal static byte[] Drawing()
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        slide.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(90), new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(255, 255, 255)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(214, 226, 240))));
        AutoShape gradient = slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, Box(0.5, 0.5, 3, 2));
        gradient.Format.Fill = Fill.LinearGradient(Angle.FromDegrees(33), new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(200, 30, 90)), new GradientStop(Ratio.FromFraction(0.4), ColorSpec.FromSrgb(20, 160, 90)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(30, 60, 220)));
        gradient.Format.Line = LineProperties.Solid(ColorSpec.FromSrgb(10, 20, 30), Length.FromPoints(3)) with { Dash = LineDash.Preset(PresetLineDash.Dash) };
        AutoShape pattern = slide.Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, Box(4, 0.5, 3, 2));
        pattern.Format.Fill = Fill.Pattern(PresetPattern.DiagonalCross, ColorSpec.FromSrgb(160, 60, 20), ColorSpec.FromSrgb(250, 240, 220));
        pattern.Format.Effects = new EffectList(
            OuterShadow: new OuterShadow(ColorSpec.FromSrgb(90, 90, 90), Length.FromPoints(6), Length.FromPoints(5), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, true),
            Glow: new Glow(ColorSpec.FromSrgb(20, 90, 200), Length.FromPoints(8)));
        PresentationImage photo = presentation.Images.Add(Photo());
        _ = slide.Shapes.Shapes.AddPicture(photo.Reference, Box(7.5, 0.5, 4.3, 2.9), PictureFit.Stretch);
        slide.Shapes.Shapes.AddPicture(photo.Reference, Box(9, 4, 1.7, 2.1), PictureFit.Stretch).SetCrop(new CropInsets(Ratio.FromFraction(0.11), Ratio.Zero, Ratio.FromFraction(0.37), Ratio.Zero));
        _ = slide.Shapes.Shapes.AddTable(2, 3, BuiltInTableStyle.MediumStyle2Accent1);

        Slide second = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = second.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box(1, 1, 8, 5));
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));
    }

    // Soft colours with noise and transparency, which reach every filter of PNG and every part of the scaler.
    private static byte[] Photo()
    {
        using var image = RasterImage.Create(397, 293, PixelFormat.Rgba32);
        uint noise = 1;
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < row.Length; x++)
            {
                noise = (noise * 1_103_515_245) + 12_345;
                row[x] = (byte)(x % 4 == 3 ? 255 - (y / 2) : 40 + (x * 90 / row.Length) + (y * (60 + (x % 3 * 20)) / image.Height) + (noise >> 29));
            }
        }

        using var output = new MemoryStream();
        image.Encode(output, new PngEncoderOptions());
        return output.ToArray();
    }
}
