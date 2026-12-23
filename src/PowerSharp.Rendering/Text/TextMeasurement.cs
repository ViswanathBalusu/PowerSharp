// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>A box in the two coordinate systems of a <see cref="TextMeasurement"/>.</summary>
/// <param name="Frame">The box in points from the top left corner of the text rectangle, before the shape is turned.</param>
/// <param name="Slide">The upright box around it in points on the slide.</param>
public readonly record struct MeasuredBox(RectangleF Frame, RectangleF Slide)
{
    /// <summary>Gets <see cref="Slide"/> in EMU.</summary>
    public Rect2D SlideBounds => new(Length.FromPoints(Slide.X), Length.FromPoints(Slide.Y), Length.FromPoints(Slide.Width), Length.FromPoints(Slide.Height));
}

/// <summary>A point in the two coordinate systems of a <see cref="TextMeasurement"/>.</summary>
/// <param name="Frame">The point in points from the top left corner of the text rectangle, before the shape is turned.</param>
/// <param name="Slide">The point in points on the slide.</param>
public readonly record struct MeasuredPoint(PointF Frame, PointF Slide)
{
    /// <summary>Gets <see cref="Slide"/> in EMU.</summary>
    public Point2D SlidePosition => new(Length.FromPoints(Slide.X), Length.FromPoints(Slide.Y));
}

/// <summary>A part of a run (or of a field, line break or equation) that is seen in one piece on one line.</summary>
/// <param name="LineIndex">The index of the line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="ItemIndex">The index of the run in <see cref="Paragraph.Items"/>.</param>
/// <param name="Start">The offset of its first character in the text of the paragraph.</param>
/// <param name="Length">The number of UTF-16 code units.</param>
/// <param name="Bounds">The box, as high as the line.</param>
/// <param name="Baseline">The left end of its baseline; of upright characters in vertical text, that of the line on which they are centered.</param>
public sealed record RunMeasurement(int LineIndex, int ItemIndex, int Start, int Length, MeasuredBox Bounds, MeasuredPoint Baseline);

/// <summary>The measurements of a paragraph.</summary>
/// <param name="ParagraphIndex">The index in <see cref="TextBody.Paragraphs"/>.</param>
/// <param name="LineCount">The number of its lines that are shown.</param>
/// <param name="Bounds">The box around its lines, or <see langword="null"/> when none is shown.</param>
/// <param name="Runs">The parts of its runs, line by line from left to right.</param>
public sealed record ParagraphMeasurement(int ParagraphIndex, int LineCount, MeasuredBox? Bounds, IReadOnlyList<RunMeasurement> Runs);

/// <summary>Where the text of a body is, as it is rendered (chapter 12 section 6.16, FR-LYT-310).</summary>
/// <param name="Paragraphs">The paragraphs, one for each of the body.</param>
/// <param name="Bounds">The box of all text with its bullets, from the top of the first line to the end of the last one.</param>
/// <param name="Overflow">Whether the text fits, and what is hidden or clipped.</param>
/// <param name="Autofit">What the autofit gave, or <see langword="null"/> when the body has none.</param>
/// <param name="FrameToSlide">The matrix from points in the text rectangle to points on the slide.</param>
/// <param name="Layout">The layout with every glyph. Its own frame leads to the text rectangle by <see cref="TextLayout.FrameTransform"/>.</param>
public sealed record TextMeasurement(IReadOnlyList<ParagraphMeasurement> Paragraphs, MeasuredBox Bounds, OverflowInfo Overflow, AutofitResult? Autofit, Matrix3x2 FrameToSlide, TextLayout Layout);

/// <summary>A text body that is laid out where the slide shows it.</summary>
/// <param name="Body">The body.</param>
/// <param name="Input">What was laid out.</param>
/// <param name="Layout">The layout.</param>
/// <param name="FrameToSlide">The matrix from points in the text rectangle to points on the slide.</param>
internal sealed record PlacedText(TextBody Body, TextLayoutInput Input, TextLayout Layout, Matrix3x2 FrameToSlide)
{
    /// <summary>Lays a body out in its shape or cell; <see langword="null"/> when no shape with a size and no cell shows it.</summary>
    internal static PlacedText? TryCreate(TextBody body, IFontProvider fonts, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (TextFrame.Of(body, cancellationToken) is not { } frame)
        {
            return null;
        }

        PointF corner = frame.Corner;
        Shape? shape = frame.Shape;
        if (body.Owner is TableCell { Row.Parent: Table table } cell)
        {
            // The rows are as high as their text makes them, which the declared heights do not tell.
            shape = table;
            if (cell.GetBounds(RenderingLayoutServices.Create(fonts), cancellationToken) is { } bounds)
            {
                corner = new PointF((float)bounds.OffsetX.ToPoints(), (float)bounds.OffsetY.ToPoints());
                frame = frame with { TextRectangle = new SizeF((float)bounds.Width.ToPoints(), (float)bounds.Height.ToPoints()) };
            }
        }

        ShapeTransform transform = shape!.GetLocalToSlideTransform();
        var matrix = new Matrix3x2(
            (float)transform.M11,
            (float)transform.M12,
            (float)transform.M21,
            (float)transform.M22,
            (float)(transform.M31 / Primitives.Length.EmuPerPoint),
            (float)(transform.M32 / Primitives.Length.EmuPerPoint));
        TextLayoutInput input = frame.BuildInput(new MathInlineObjectProvider(fonts));
        return new PlacedText(
            body,
            input,
            TextLayoutEngine.Layout(input, fonts, cancellationToken: cancellationToken),
            TextBoxPlacement.Create(matrix, new RectangleF(corner.X, corner.Y, frame.TextRectangle.Width, frame.TextRectangle.Height)).RectangleTransform);
    }

    /// <summary>Lays a body out.</summary>
    /// <exception cref="InvalidOperationException">No shape with a size and no table cell shows the body.</exception>
    internal static PlacedText Create(TextBody body, MeasureOptions? options, CancellationToken cancellationToken)
    {
        return TryCreate(body, SharedFonts.For(body.Presentation, options?.Fonts), cancellationToken) ?? throw FitHelpers.NoArea();
    }

    /// <summary>Measures the text.</summary>
    internal TextMeasurement Measure()
    {
        var paragraphs = new ParagraphMeasurement[Body.Paragraphs.Count];
        int line = 0;
        for (int i = 0; i < paragraphs.Length; i++)
        {
            int first = line;
            RectangleF? bounds = null;
            var runs = new List<RunMeasurement>();
            for (; line < Layout.Lines.Count && Layout.Lines[line].ParagraphIndex == i; line++)
            {
                RectangleF box = Layout.Lines[line].Bounds;
                bounds = bounds is { } before ? VisualBounds.Unite(before, box) : box;
                AddRuns(Body.Paragraphs[i], line, runs);
            }

            paragraphs[i] = new ParagraphMeasurement(i, line - first, bounds is { } all ? Convert(all) : null, runs.AsReadOnly());
        }

        return new TextMeasurement(paragraphs, Convert(Layout.ContentBounds), Layout.Overflow, Layout.Autofit, FrameToSlide, Layout);
    }

    private void AddRuns(Paragraph paragraph, int line, List<RunMeasurement> runs)
    {
        IReadOnlyList<TextClusterBox> boxes = Layout.GetClusterBoxes(line);
        for (int i = 0; i < boxes.Count;)
        {
            TextClusterBox box = boxes[i];
            int item = FindItem(paragraph, box.Start);
            int end = box.Start + box.Length;
            int next = i + 1;
            for (; next < boxes.Count && FindItem(paragraph, boxes[next].Start) == item; next++)
            {
                end = Math.Max(end, boxes[next].Start + boxes[next].Length);
                box = box with { Start = Math.Min(box.Start, boxes[next].Start), Right = boxes[next].Right };
            }

            LayoutLine at = Layout.Lines[line];
            runs.Add(new RunMeasurement(
                line,
                item,
                box.Start,
                end - box.Start,
                Convert(new RectangleF(box.Left, at.Bounds.Top, box.Right - box.Left, at.Bounds.Height)),
                Convert(new PointF(box.Left, GetBaseline(line, box)))));
            i = next;
        }
    }

    // Superscript has a baseline of its own, which its glyphs tell.
    private float GetBaseline(int line, TextClusterBox box)
    {
        foreach (PositionedGlyphRun run in Layout.GlyphRuns)
        {
            if (run.LineIndex == line && run.Run.Origin.X >= box.Left - 0.01f && run.Run.Origin.X < box.Right)
            {
                return run.Run.Origin.Y;
            }
        }

        return Layout.Lines[line].BaselinePt;
    }

    private static int FindItem(Paragraph paragraph, int offset)
    {
        int end = 0;
        int last = -1;
        for (int i = 0; i < paragraph.Items.Count; i++)
        {
            int length = paragraph.Items[i].AgentLength;
            if (length == 0)
            {
                // A field whose cached text is empty shows its value at the offset of the item after it.
                last = paragraph.Items[i] is TextField ? i : last;
                continue;
            }

            end += length;
            last = i;
            if (offset < end)
            {
                return i;
            }
        }

        return last;
    }

    private MeasuredBox Convert(RectangleF box)
    {
        return new MeasuredBox(GetBounds(box, Layout.FrameTransform), GetBounds(box, Layout.FrameTransform * FrameToSlide));
    }

    private MeasuredPoint Convert(PointF point)
    {
        var frame = Vector2.Transform(new Vector2(point.X, point.Y), Layout.FrameTransform);
        var slide = Vector2.Transform(frame, FrameToSlide);
        return new MeasuredPoint(new PointF(frame.X, frame.Y), new PointF(slide.X, slide.Y));
    }

    private static RectangleF GetBounds(RectangleF box, Matrix3x2 transform)
    {
        var a = Vector2.Transform(new Vector2(box.Left, box.Top), transform);
        var b = Vector2.Transform(new Vector2(box.Right, box.Top), transform);
        var c = Vector2.Transform(new Vector2(box.Left, box.Bottom), transform);
        var d = Vector2.Transform(new Vector2(box.Right, box.Bottom), transform);
        var low = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        Vector2 size = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d)) - low;
        return new RectangleF(low.X, low.Y, size.X, size.Y);
    }
}
#pragma warning restore PSR003
