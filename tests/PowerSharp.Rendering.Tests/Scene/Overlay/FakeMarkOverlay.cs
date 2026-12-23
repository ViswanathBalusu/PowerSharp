// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Overlay;

/// <summary>
/// The smallest overlay with marks (T24.17.03, FR-SCN-525): a numbered badge for each element of the metrics, with its corner on the top left corner of the
/// visual bounds of the element, wherever that is. The marks of chapter 38 start from the same corners and then move away from text and from each other.
/// </summary>
internal sealed class FakeMarkOverlay : ISceneOverlay
{
    public const float Height = 10;

    private const float EmSize = 10;
    private const float Digit = EmSize * BoxGlyphFontFace.AdvanceEm;

    public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
    {
        PaintId red = builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 1)));
        PaintId white = builder.AddPaint(new SolidPaint(new ColorF(1, 1, 1, 1)));
        for (int i = 0; i < metrics.Elements.Count; i++)
        {
            RectangleF bounds = metrics.Elements[i].VisualBounds;
            string number = (i + 1).ToString(CultureInfo.InvariantCulture);
            var box = new RectangleF(bounds.Left, bounds.Top, (number.Length * Digit) + 2, Height);
            builder.FillPath(
                builder.AddPath(new PathBuilder().MoveTo(new(box.Left, box.Top)).LineTo(new(box.Right, box.Top)).LineTo(new(box.Right, box.Bottom)).LineTo(new(box.Left, box.Bottom)).Close().ToPath()),
                red);
            builder.DrawGlyphRun(builder.AddGlyphRun(CreateNumber(number, new PointF(box.Left + 1, box.Bottom - 1.5f))), white);
        }
    }

    // The boxes of the test face stand for the digits; the text of the run is the number.
    private static GlyphRun CreateNumber(string number, PointF origin)
    {
        uint[] glyphs = [.. number.Select(static digit => (uint)digit)];
        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            EmSize,
            glyphs,
            GlyphPositions.FromAdvances([.. glyphs.Select(static _ => Digit)]),
            origin,
            GlyphOrientation.Horizontal,
            0,
            null,
            number,
            [.. glyphs.Select(static (_, i) => new GlyphCluster(i, 1))],
            new VerticalGlyphForm[glyphs.Length]);
    }
}
