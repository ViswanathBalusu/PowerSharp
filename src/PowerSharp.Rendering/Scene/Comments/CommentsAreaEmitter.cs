// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the area with the comments of a slide, as an artifact (FR-SCN-300, FR-SCN-303, FR-SCN-305).</summary>
internal sealed class CommentsAreaEmitter : IPageStage
{
    private static readonly ColorSpec s_background = ColorSpec.FromSrgb(0xF2, 0xF2, 0xF2);

    public void Run(PageBuildState page)
    {
        if (CommentsAreaLayout.Find(page.Snapshot, page.Request.Page) is not { } area || page.Request.Slide is not { } slide || page.Budget.IsCommandBudgetSpent())
        {
            return;
        }

        RectangleF bounds = CommentsAreaLayout.GetBounds(PageGeometry.GetSize(page.Request), area.Placement, area.Options);
        var layout = CommentsAreaLayout.Create(page, bounds, CommentCollector.Collect(slide, area.Options));
        DisplayListBuilder builder = page.Builder;
        using BuilderScope artifact = builder.Artifact(ArtifactKind.Layout);
        var rectangle = new PathBuilder()
            .MoveTo(new Vector2(bounds.X, bounds.Y))
            .LineTo(new Vector2(bounds.Right, bounds.Y))
            .LineTo(new Vector2(bounds.Right, bounds.Bottom))
            .LineTo(new Vector2(bounds.X, bounds.Bottom))
            .Close()
            .ToPath();
        builder.FillPath(builder.AddPath(rectangle), builder.AddPaint(new SolidPaint(page.Colors.Resolve(area.Options.Background ?? s_background))));
        var painter = new CommentTextPainter(page);
        foreach (CommentBlock block in layout.Blocks)
        {
            if (block.Number is { } number)
            {
                const float Radius = CommentsAreaLayout.BadgeSize / 2;
                painter.DrawBadge(number, new Vector2(bounds.X + CommentsAreaLayout.Padding + Radius, block.Top + Radius));
            }

            painter.DrawText(block.Text, new Vector2(block.Left, block.Top), block.LineCount);
        }
    }
}

/// <summary>Draws the texts and badges of comments.</summary>
internal sealed class CommentTextPainter
{
    // The circle of a cubic curve per quarter.
    private const float Kappa = 0.5522848f;

    // The middle of the digits above the baseline, in font sizes.
    private const float DigitMiddle = 0.36f;

    private const float MaxNumberWidth = CommentsAreaLayout.BadgeSize - 2;

    private static readonly SolidPaint s_badge = new(FromGray(0x40));
    private static readonly SolidPaint[] s_paints = [new(FromGray(0)), new(FromGray(0x59)), new(FromGray(0xFF))];

    private readonly PageBuildState _page;
    private readonly CommentTextStyles _styles;

    internal CommentTextPainter(PageBuildState page)
    {
        _page = page;
        _styles = CommentTextStyles.Create(page);
    }

    /// <summary>Draws lines of a text whose rectangle starts at a point.</summary>
    internal void DrawText(TextLayout text, Vector2 position, int lineCount, int firstLine = 0)
    {
        DisplayListBuilder builder = _page.Builder;
        using BuilderScope transform = builder.Transform(text.FrameTransform * Matrix3x2.CreateTranslation(position));
        foreach (PositionedGlyphRun run in text.GlyphRuns)
        {
            if (run.LineIndex >= firstLine && run.LineIndex < firstLine + lineCount && run.Run.GlyphCount > 0)
            {
                builder.DrawGlyphRun(builder.AddGlyphRun(run.Run), builder.AddPaint(s_paints[run.Style.StyleKey]));
            }
        }
    }

    /// <summary>Draws a dark circle with a white number in it.</summary>
    internal void DrawBadge(int number, Vector2 center)
    {
        const float Radius = CommentsAreaLayout.BadgeSize / 2;
        const float Control = Radius * Kappa;
        DisplayListBuilder builder = _page.Builder;
        var circle = new PathBuilder()
            .MoveTo(center + new Vector2(Radius, 0))
            .CubicTo(center + new Vector2(Radius, Control), center + new Vector2(Control, Radius), center + new Vector2(0, Radius))
            .CubicTo(center + new Vector2(-Control, Radius), center + new Vector2(-Radius, Control), center + new Vector2(-Radius, 0))
            .CubicTo(center + new Vector2(-Radius, -Control), center + new Vector2(-Control, -Radius), center + new Vector2(0, -Radius))
            .CubicTo(center + new Vector2(Control, -Radius), center + new Vector2(Radius, -Control), center + new Vector2(Radius, 0))
            .Close()
            .ToPath();
        builder.FillPath(builder.AddPath(circle), builder.AddPaint(s_badge));

        TextLayout text = Layout(number, _styles.Badge);
        if (text.Lines.Count == 0 || text.GlyphRuns.Count == 0)
        {
            return;
        }

        float width = text.Lines[0].Bounds.Width;
        float scale = Math.Min(1, MaxNumberWidth / Math.Max(width, 1));
        LayoutLine line = text.Lines[0];
        var middle = new Vector2(line.Bounds.X + (width / 2), line.BaselinePt - (DigitMiddle * _styles.Badge.SizePt));
        using BuilderScope transform = builder.Transform(Matrix3x2.CreateTranslation(-middle) * Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(center));
        DrawText(text, Vector2.Zero, 1);
    }

    private TextLayout Layout(int number, LayoutRunStyle style)
    {
        string digits = number.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // Wide enough for the digits of any number.
        TextLayoutInput input = CommentsAreaLayout.Input([CommentsAreaLayout.Line([(digits, style)], style, 0)], 100);
        return _page.Request.Caches.TextLayouts.GetOrLayout(input, _page.Snapshot.Fonts, SessionFonts.LayoutOptions(_page.Options), _page.CancellationToken);
    }

    private static ColorF FromGray(byte value)
    {
        return new ColorF(value / 255f, value / 255f, value / 255f, 1f);
    }
}
