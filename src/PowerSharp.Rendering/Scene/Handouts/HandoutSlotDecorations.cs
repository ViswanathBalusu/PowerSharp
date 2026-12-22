// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws what surrounds a slide on a handout page: its frame, the lines for notes and its number (FR-SCN-322 to FR-SCN-324, spec 24 section 6.14).</summary>
internal static class HandoutSlotDecorations
{
    /// <summary>The height of the band below a slide that has its number.</summary>
    internal const float NumberHeight = 12f;

    /// <summary>The number of lines for notes beside a slide; measured in PowerPoint, the last one is level with the bottom of the slide.</summary>
    internal const int LineCount = 7;

    private const float NumberSize = 8f;

    private static readonly SolidPaint s_black = new(new ColorF(0, 0, 0, 1));

    // A width of 0 is one pixel of the device.
    private static readonly StrokeStyle s_frame = new(0);

    // Measured in PowerPoint.
    private static readonly StrokeStyle s_line = new(0.96f);

    internal static void DrawFrame(DisplayListBuilder builder, RectangleF slide)
    {
        var outline = new PathBuilder()
            .MoveTo(new Vector2(slide.X, slide.Y))
            .LineTo(new Vector2(slide.Right, slide.Y))
            .LineTo(new Vector2(slide.Right, slide.Bottom))
            .LineTo(new Vector2(slide.X, slide.Bottom))
            .Close()
            .ToPath();
        builder.StrokePath(builder.AddPath(outline), builder.AddStroke(s_frame), builder.AddPaint(s_black));
    }

    /// <summary>Draws the lines for notes in a rectangle that is as large as the slide.</summary>
    internal static void DrawLines(DisplayListBuilder builder, RectangleF area)
    {
        var lines = new PathBuilder();
        for (int i = 1; i <= LineCount; i++)
        {
            float y = area.Y + (area.Height * i / LineCount);
            _ = lines.MoveTo(new Vector2(area.X, y)).LineTo(new Vector2(area.Right, y));
        }

        builder.StrokePath(builder.AddPath(lines.ToPath()), builder.AddStroke(s_line), builder.AddPaint(s_black));
    }

    /// <summary>Draws the number of a slide in the middle of the band below it.</summary>
    internal static void DrawNumber(PageBuildState page, int number, RectangleF slide)
    {
        LayoutRunStyle style = CommentTextStyles.Create(page).Body with { SizePt = NumberSize };
        string digits = number.ToString(CultureInfo.InvariantCulture);

        // Wide enough for the digits of any number.
        TextLayoutInput input = CommentsAreaLayout.Input([CommentsAreaLayout.Line([(digits, style)], style, 0)], 100);
        TextLayout text = page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, SessionFonts.LayoutOptions(page.Options), page.CancellationToken);
        if (text.Lines.Count == 0)
        {
            return;
        }

        RectangleF line = text.Lines[0].Bounds;
        var position = new Vector2(
            slide.X + ((slide.Width - line.Width) / 2) - line.X,
            slide.Bottom + ((NumberHeight - line.Height) / 2) - line.Y);
        new CommentTextPainter(page).DrawText(text, position, 1);
    }
}
