// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Agents.Tests.Canvas;

/// <summary>Decks with plain shapes for the tests of the canvas: they need no font.</summary>
internal static class CanvasDeck
{
    internal const string Canary = "CANARY-7f3a";

    internal static ElementRef Slide(uint id = 256)
    {
        return new ElementRef(RefScope.Slide(id));
    }

    /// <summary>Three slides, the second one hidden. The first has a turned box, a group of two boxes and a box that covers a part of the group; every name and text is the canary.</summary>
    internal static byte[] Create()
    {
        using var deck = Presentation.Create(new CreateOptions { TimeProvider = new PowerSharp.Testing.TestClock() });
        Slide first = deck.Slides.Add(deck.Masters[0].Layouts[^1]);
        while (first.Shapes.Shapes.Count > 0)
        {
            first.Shapes.Shapes.RemoveAt(0);
        }

        AutoShape turned = Box(first, 100, 100, 200, 80, 200, 0, 0);
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(30) };
        _ = first.Shapes.Group([Box(first, 400, 100, 100, 100, 0, 160, 0), Box(first, 520, 100, 100, 100, 0, 160, 0)]);
        _ = Box(first, 450, 150, 100, 100, 0, 0, 200);
        Slide second = deck.Slides.Add(deck.Masters[0].Layouts[^1]);
        _ = Box(second, 100, 100, 300, 300, 10, 20, 30);
        second.Hidden = true;
        Slide third = deck.Slides.Add(deck.Masters[0].Layouts[^1]);
        AutoShape ellipse = third.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, new Rect2D(Length.FromPoints(80), Length.FromPoints(60), Length.FromPoints(400), Length.FromPoints(300)));
        ellipse.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 192, 0));
        ellipse.Format.Line = new LineProperties(fill: Fill.Solid(ColorSpec.FromSrgb(40, 40, 40)));
        _ = Box(third, 600, 300, 250, 120, 0, 120, 200);
        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }

    internal static AutoShape Box(Slide slide, double x, double y, double width, double height, byte red, byte green, byte blue)
    {
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(
            PresetShape.Rectangle, new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height)));
        box.Name = Canary;
        box.AltText = Canary;
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(red, green, blue));
        box.Format.Line = new LineProperties(fill: Fill.None);
        return box;
    }

    internal static async Task<string> CreateWorkspaceAsync(this AgentHost host, byte[] deck)
    {
        using var file = new MemoryStream(deck);
        return (await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, file)).Id;
    }

    internal static RasterImage Decode(SlideImage image)
    {
        return RasterImage.Decode(image.Data.Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
    }

    internal static (int R, int G, int B) Pixel(RasterImage image, int x, int y)
    {
        ReadOnlySpan<byte> row = image.GetRowSpan(y);
        return (row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2]);
    }
}
