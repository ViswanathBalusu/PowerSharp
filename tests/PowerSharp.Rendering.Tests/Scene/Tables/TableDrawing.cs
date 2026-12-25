// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

/// <summary>Draws the slide of a <see cref="TableTestDeck"/> and lists what is drawn, in the points of the page. The tables of the deck are at (100, 50).</summary>
internal static class TableDrawing
{
    public static ScenePage Build(TableTestDeck deck, RecordingDiagnosticsSink? sink = null, RenderOptions? options = null)
    {
        using var session = RenderSession.Create(deck.Presentation, (options ?? new RenderOptions()) with { Diagnostics = sink ?? new RecordingDiagnosticsSink() }, deck.Fonts, null);
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
    }

    /// <summary>
    /// Lists the drawing of the shapes of the slide (what is shared with other slides is in sub-lists): <c>fill left top width height color</c>, <c>line x1 y1 x2 y2 width color</c>,
    /// <c>text x y</c> with the origin of the text frame, <c>clip</c>, <c>layer</c> and <c>end</c>.
    /// </summary>
    public static string[] List(ScenePage page)
    {
        var items = new List<string>();
        var transforms = new Stack<Matrix3x2>([Matrix3x2.Identity]);
        foreach (Command command in page.DisplayList.Commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    transforms.Push(command.AsPushTransform(page.DisplayList.Payloads).Transform * transforms.Peek());
                    break;
                case Opcode.PopTransform:
                    _ = transforms.Pop();
                    break;
                case Opcode.FillPath:
                    RectangleF box = page.DisplayList.Resources.Paths[command.AsFillPath().Path].Bounds;
                    var corner = Vector2.Transform(new Vector2(box.X, box.Y), transforms.Peek());
                    items.Add($"fill {Join(corner.X, corner.Y, box.Width, box.Height)} {ColorOf(page, command.AsFillPath().Paint)}");
                    break;
                case Opcode.StrokePath:
                    ReadOnlySpan<Vector2> points = page.DisplayList.Resources.Paths[command.AsStrokePath().Path].Points;
                    var start = Vector2.Transform(points[0], transforms.Peek());
                    var end = Vector2.Transform(points[^1], transforms.Peek());
                    float width = page.DisplayList.Resources.Strokes[command.AsStrokePath().Stroke].Width;
                    items.Add($"line {Join(start.X, start.Y, end.X, end.Y, width)} {ColorOf(page, command.AsStrokePath().Paint)}");
                    break;
                case Opcode.DrawGlyphRun:
                    string text = "text " + Join(transforms.Peek().M31, transforms.Peek().M32);
                    if (items.Count == 0 || items[^1] != text)
                    {
                        items.Add(text);
                    }

                    break;
                case Opcode.PushClip:
                    items.Add("clip");
                    break;
                case Opcode.PushLayer:
                    items.Add("layer");
                    break;
                case Opcode.PopLayer:
                    items.Add("end");
                    break;
                default:
                    break;
            }
        }

        return [.. items];
    }

    public static void AssertList(TableTestDeck deck, params string[] expected)
    {
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', List(Build(deck))));
    }

    public static LineProperties Line(double width, byte red)
    {
        return new LineProperties(width: Length.FromPoints(width), fill: Solid(red));
    }

    public static Fill Solid(byte red)
    {
        return Fill.Solid(ColorSpec.FromSrgb(red, 0, 0));
    }

    private static string Join(params float[] values)
    {
        return string.Join(' ', values.Select(static value => (MathF.Round(value, 2) + 0f).ToString(CultureInfo.InvariantCulture)));
    }

    private static string ColorOf(ScenePage page, Graphics.Resources.PaintId paint)
    {
        return page.DisplayList.Resources.Paints[paint] is SolidPaint solid ? "r" + MathF.Round(solid.Color.R * 255).ToString(CultureInfo.InvariantCulture) : "other";
    }
}
