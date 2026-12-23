// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>Slides at a moment of their animations: what the tests of the animated scene share.</summary>
internal static class AnimatedSceneProbe
{
    /// <summary>Makes the state of a slide.</summary>
    public static SlideAnimationState State(params (Shape Shape, TargetAnimationState State)[] shapes)
    {
        return new SlideAnimationState(new TimelinePosition(0, TimeSpan.Zero), shapes.ToDictionary(static entry => entry.Shape.Id, static entry => entry.State), []);
    }

    public static RenderOptions Options(params (Shape Shape, TargetAnimationState State)[] shapes)
    {
        return new RenderOptions { AnimationState = State(shapes) };
    }

    /// <summary>Adds a box without a line.</summary>
    public static AutoShape AddFilled(ShapeCollection shapes, double x, double y, double width, double height, byte red = 255, byte green = 0, byte blue = 0)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(shapes, "Box", x, y, width, height);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(red, green, blue));
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    /// <summary>Draws a page with one pixel for a point.</summary>
    public static RasterImage Draw(ScenePage page)
    {
        return new ManagedRasterBackend().Rasterize(page.DisplayList, new PixelSize((int)page.DisplayList.PageSize.Width, (int)page.DisplayList.PageSize.Height), CancellationToken.None);
    }

    /// <summary>Gets the color of a pixel over the white paper; the image is premultiplied and has no background.</summary>
    public static (byte Red, byte Green, byte Blue) At(this RasterImage image, double x, double y)
    {
        ReadOnlySpan<byte> pixel = image.GetRowSpan((int)y).Slice(4 * (int)x, 4);
        int paper = byte.MaxValue - pixel[3];
        return ((byte)(pixel[0] + paper), (byte)(pixel[1] + paper), (byte)(pixel[2] + paper));
    }

    /// <summary>Gets the alpha of a red shape on the white slide.</summary>
    public static double AlphaOfRed(this RasterImage image, double x, double y)
    {
        return 1 - (image.At(x, y).Green / 255.0);
    }

    /// <summary>Gets the texts of the glyph runs with their places on the slide.</summary>
    public static (string Text, double X, double Y)[] Texts(ScenePage page)
    {
        var texts = new List<(string, double, double)>();
        var matrices = new Stack<Matrix3x2>([Matrix3x2.Identity]);
        foreach (Command command in page.DisplayList.Commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    matrices.Push(command.AsPushTransform(page.DisplayList.Payloads).Transform * matrices.Peek());
                    break;
                case Opcode.PopTransform:
                    _ = matrices.Pop();
                    break;
                case Opcode.DrawGlyphRun:
                    var run = (GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun];
                    var place = Vector2.Transform(new Vector2(run.Origin.X, run.Origin.Y), matrices.Peek());
                    texts.Add((run.SourceText, Math.Round(place.X, 2), Math.Round(place.Y, 2)));
                    break;
                default:
                    break;
            }
        }

        return [.. texts];
    }

    public static int Count(ScenePage page, Opcode opcode)
    {
        int count = 0;
        foreach (Command command in page.DisplayList.Commands)
        {
            count += command.Opcode == opcode ? 1 : 0;
        }

        return count;
    }

    /// <summary>Gets the colors of the glyph runs in drawing order.</summary>
    public static ColorF[] TextColors(ScenePage page)
    {
        var colors = new List<ColorF>();
        foreach (Command command in page.DisplayList.Commands)
        {
            if (command.Opcode == Opcode.DrawGlyphRun && command.AsDrawGlyphRun(page.DisplayList.Payloads).FillPaint is { } paint)
            {
                colors.Add(((Graphics.Paints.SolidPaint)page.DisplayList.Resources.Paints[paint]).Color);
            }
        }

        return [.. colors];
    }
}
