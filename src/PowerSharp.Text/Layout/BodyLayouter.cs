// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The work of <see cref="TextLayoutEngine"/> on one body (chapter 12 section 6.11.1): itemize, shape, place the bullet, break, measure, stack,
/// anchor, align and position the lines. Positions are sums in double precision that are rounded once for each glyph (RR-LYT-002).
/// </summary>
internal sealed class BodyLayouter
{
    // The forms of the glyphs, which are all upright, for runs up to this length. Never changed.
    private static readonly VerticalGlyphForm[] s_upright = new VerticalGlyphForm[1024];

    private readonly TextLayoutInput _input;
    private readonly TextLayoutOptions _options;
    private readonly LayoutCompatibility _profile;
    private readonly DiagnosticsReporter _reporter;
    private readonly Itemizer _itemizer;
    private readonly ParagraphShaper _shaper;
    private readonly BulletLayout _bulletLayout;
    private readonly LineBreaker _breaker;
    private readonly bool _wrap;
    private readonly SizeF _rectangle;
    private readonly TextArea _area;
    private readonly ColumnGrid _grid;
    private readonly float _width;
    private readonly double _height;
    private readonly ItemizedParagraph?[] _itemized;
    private readonly LineBreakOpportunities?[] _opportunities;
    private readonly List<AutofitTrial> _trials = [];
    private float _fontScale;
    private float _reduction;

    private readonly List<LayoutLine> _lines;
    private readonly List<TextLayout.LineContent> _content;
    private readonly List<PositionedGlyphRun> _runs;
    private readonly List<PositionedBullet> _bullets = [];
    private readonly List<PositionedInlineObject> _objects = [];

    /// <summary>Initializes the layout of a body.</summary>
    /// <param name="input">The text, its formatting and the box.</param>
    /// <param name="fonts">The provider of the fonts.</param>
    /// <param name="options">The options.</param>
    /// <param name="isSilent">Whether nothing is reported, because the same text was laid out before.</param>
    internal BodyLayouter(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions options, bool isSilent = false)
    {
        _input = input;
        _options = options;
        _profile = options.Compatibility;
        var provider = fonts as FontProvider;
        _reporter = (isSilent ? null : provider?.Reporter) ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
        _itemizer = new Itemizer(fonts, provider?.Resolver ?? new FontResolver(null, _reporter), provider?.Fallback ?? new FontFallback(null, _reporter));
        _shaper = new ParagraphShaper(fonts, _reporter, options.DisableLigatures, _profile);
        _bulletLayout = new BulletLayout(_itemizer, _shaper);
        _breaker = new LineBreaker(_shaper, _reporter);
        TextBoxSettings box = input.Box;
        (_fontScale, _reduction) = AutofitScaling.GetEffective(box.Autofit);
        _rectangle = FrameTransform.GetRectangle(input.TextRectangle, box);
        _area = TextArea.Get(_rectangle, box);
        bool horizontal = VerticalLayout.IsHorizontal(box.VerticalType);
        _grid = ColumnGrid.Create(box, horizontal ? _area.WidthPt : _area.HeightPt);
        _width = (float)_grid.WidthPt;
        _height = horizontal ? _area.HeightPt : _area.WidthPt;

        // Columns always have their width.
        _wrap = box.Wrap || _grid.Count > 1;
        _itemized = new ItemizedParagraph?[input.Paragraphs.Count];
        _opportunities = new LineBreakOpportunities?[input.Paragraphs.Count];
        _lines = new List<LayoutLine>(input.Paragraphs.Count);
        _content = new List<TextLayout.LineContent>(input.Paragraphs.Count);
        _runs = new List<PositionedGlyphRun>(input.Paragraphs.Count);
    }

    internal TextLayout Layout(CancellationToken cancellationToken)
    {
        TextBoxSettings box = _input.Box;
        AutofitResult? autofit = null;
        if (box.Autofit.Kind == LayoutAutofitKind.Normal)
        {
            if (box.Autofit.IsStale && _options.RecomputeDirtyAutofit)
            {
                Shrink(cancellationToken);
            }

            autofit = new AutofitResult(LayoutAutofitKind.Normal, _fontScale, _reduction);
        }

        List<FlowLine> lines = Measure(_breaker, cancellationToken);
        if (box.Autofit.Kind == LayoutAutofitKind.Shape)
        {
            autofit = ShapeAutofit.Compute(_input, lines, _grid, _wrap, _profile);
        }

        double excessWidth = 0;
        foreach (FlowLine line in lines)
        {
            excessWidth = Math.Max(excessWidth, Overflow.GetExcessWidth(line.Line));
        }

        int fitting = ColumnLayout.Fill(lines, _grid.Count, _height).LineCount;
        ColumnFill all = ColumnLayout.FillAll(lines, _grid.Count, _height);
        double excess = all.HeightPt - _height;
        excess = excess > ColumnLayout.Tolerance ? excess : 0;
        double height = all.HeightPt;
        int hidden = 0;
        int hiddenParagraph = -1;
        int hiddenOffset = -1;
        int overflowing = excess > 0
            ? lines[Math.Min(lines.Count - 1, fitting)].ParagraphIndex
            : excessWidth > 0 ? lines.Find(static line => Overflow.GetExcessWidth(line.Line) > 0)!.ParagraphIndex : -1;
        LayoutTrace trace = CreateTrace(lines, overflowing);
        if (box.VerticalOverflow != LayoutVerticalOverflow.Overflow && excess > 0)
        {
            ColumnFill visible = ColumnLayout.Fill(lines, _grid.Count, _height);
            height = visible.HeightPt;
            hidden = lines.Count - visible.LineCount;
            if (hidden > 0)
            {
                FlowLine first = lines[visible.LineCount];
                lines.RemoveRange(visible.LineCount, hidden);
                (hiddenParagraph, hiddenOffset) = (first.ParagraphIndex, first.Paragraph.Paragraph.GetModelRange(first.Line.Start, 0).Offset);
                if (box.VerticalOverflow == LayoutVerticalOverflow.Ellipsis && AddEllipsis(lines, first) is { } cut)
                {
                    (hiddenParagraph, hiddenOffset) = cut;
                }
            }
        }

        Matrix3x2 frame = FrameTransform.Create(_area, box.VerticalType);
        var overflow = new OverflowInfo(excess == 0 && excessWidth == 0, (float)excess, (float)excessWidth, hidden, hiddenParagraph, hiddenOffset, Overflow.GetClip(box, _rectangle, frame));
        double top = TextBoxLayout.GetTop(box.Anchor, _height, height, _profile);
        bool backwards = VerticalLayout.StacksBackwards(box.VerticalType);
        if (backwards)
        {
            // The first line is at the bottom of the frame.
            top = _height - height - top;
        }

        // The block that anchorCtr centers is a column of its own width.
        double narrowed = box.AnchorCenter && _grid.Count == 1 && lines.Count > 0 ? _width - TextBoxLayout.GetBlockWidth(lines, _width, _profile) : 0;
        for (int i = 0; i < lines.Count; i++)
        {
            FlowLine line = lines[i];

            // Each line keeps its spaces on their sides: that before it is towards the top of the frame.
            double y = backwards ? height - line.TopPt - line.Metrics.HeightPt - line.AfterPt + line.GapPt : line.TopPt;
            Place(line, top + y, _grid.GetLeft(line.Column, box.RightToLeftColumns) + (narrowed / 2), narrowed, GetEndReason(line, i + 1 < lines.Count ? lines[i + 1] : null));
        }

        return new TextLayout(
            [.. _lines],
            [.. _content],
            [.. _runs],
            [.. _bullets],
            [.. _objects],
            GetColumns(lines),
            GetBounds(top, height),
            FrameTransform.Rotate(frame, _rectangle, _input.TextRectangle, box),
            overflow,
            autofit,
            trace)
        {
            FrameEdges = GetFrameEdges(),
        };
    }

    // The insets lie outside the text area, at which the frame of the lines starts.
    private (float Start, float End) GetFrameEdges()
    {
        TextBoxSettings box = _input.Box;
        if (VerticalLayout.IsHorizontal(box.VerticalType))
        {
            return (-box.InsetLeftPt, (float)_area.WidthPt + box.InsetRightPt);
        }

        (float start, float end) = box.VerticalType == LayoutVerticalType.Vertical270 ? (box.InsetBottomPt, box.InsetTopPt) : (box.InsetTopPt, box.InsetBottomPt);
        return (-start, (float)_area.HeightPt + end);
    }

    private LayoutTrace CreateTrace(List<FlowLine> lines, int overflowing)
    {
        var bullets = new List<(int, ItemizedParagraph)>();
        foreach (FlowLine line in lines)
        {
            if (line.Bullet?.Label is { } label)
            {
                bullets.Add((line.ParagraphIndex, label.Paragraph));
            }
        }

        bool horizontal = VerticalLayout.IsHorizontal(_input.Box.VerticalType);
        return new LayoutTrace(Array.ConvertAll(_itemized, static paragraph => paragraph!), bullets, new SizeF((float)(horizontal ? _area.WidthPt : _area.HeightPt), (float)_height), overflowing, _trials);
    }

    /// <summary>Finds the font scale and the reduction of changed text with normal autofit.</summary>
    private void Shrink(CancellationToken cancellationToken)
    {
        // The trials do not report what the result may not have.
        var breaker = new LineBreaker(_shaper);
        (_fontScale, _reduction, bool fits) = NormalAutofitSearch.Find((scale, reduction) =>
        {
            _fontScale = scale;
            _reduction = reduction;
            bool within = ColumnLayout.Fill(Measure(breaker, cancellationToken), _grid.Count, _height) is { IsWithin: true } fill && fill.HeightPt <= _height + ColumnLayout.Tolerance;
            _trials.Add(new AutofitTrial(scale, reduction, within));
            return within;
        });
        if (!fits)
        {
            _reporter.Report(DiagnosticDescriptors.NormalAutofitReachedItsMinimumScale);
        }
    }

    /// <summary>Ends the last line with an ellipsis that looks like the first hidden text.</summary>
    /// <param name="lines">The lines that are shown.</param>
    /// <param name="hidden">The first line that is not.</param>
    /// <returns>The paragraph and the offset of the first hidden character when the last line was cut, else <see langword="null"/>.</returns>
    private (int Paragraph, int Offset)? AddEllipsis(List<FlowLine> lines, FlowLine hidden)
    {
        ItemizedParagraph next = hidden.Paragraph.Paragraph;
        LayoutRunStyle style = hidden.Line.FirstCluster < hidden.Line.EndCluster
            ? next.Items[hidden.Paragraph.Clusters[hidden.Line.FirstCluster].ItemIndex].Style
            : next.Source.EndStyle;
        var source = new LayoutParagraph(new LayoutParagraphStyle(), [new LayoutInline.Text(Overflow.EllipsisText, style, 0, Overflow.EllipsisText.Length)], style, null, 0);
        ItemizedParagraph itemized = _itemizer.Itemize(source, _input.Box.VerticalType);
        var clusters = new List<LayoutCluster>();
        LayoutItem item = itemized.Items[0];
        ShapedPiece piece = _shaper.ShapePiece(itemized, 0, 0, item.Start, item.End, _fontScale, clusters);
        if (piece.Glyphs is not { } glyphs)
        {
            return null;
        }

        float advance = 0;
        foreach (LayoutCluster cluster in clusters)
        {
            advance += cluster.AdvancePt;
        }

        FlowLine last = lines[^1];
        ItemizedParagraph paragraph = last.Paragraph.Paragraph;
        var ellipsis = new LineHyphen(glyphs, advance) { Text = Overflow.EllipsisText, Item = item, Synthetic = piece.Synthetic };
        BrokenLine line = Overflow.AddEllipsis(last.Paragraph, last.Line, ellipsis, _wrap, _opportunities[last.ParagraphIndex]!);
        lines[^1] = last with { Line = line, TopPt = last.TopPt, Column = last.Column, GapPt = last.GapPt };
        return line.EndCluster < last.Line.EndCluster ? (last.ParagraphIndex, paragraph.GetModelRange(line.End, 0).Offset) : null;
    }

    /// <summary>Breaks the paragraphs into lines and computes the heights and spaces.</summary>
    private List<FlowLine> Measure(LineBreaker breaker, CancellationToken cancellationToken)
    {
        TextBoxSettings box = _input.Box;
        var result = new List<FlowLine>(_input.Paragraphs.Count);
        for (int index = 0; index < _input.Paragraphs.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LayoutParagraph source = _input.Paragraphs[index];
            BulletBox? bullet = _bulletLayout.Layout(source, _fontScale, _profile.Rules, box.VerticalType);
            BrokenParagraph paragraph = Break(breaker, index, bullet);
            for (int i = 0; i < paragraph.Lines.Count; i++)
            {
                if (result.Count == TextLimits.MaxLinesPerBody)
                {
                    _reporter.ThrowLimitExceeded(TextLimits.LayoutMaxLinesPerBodyId, TextLimits.MaxLinesPerBody, (long)result.Count + 1);
                }

                BrokenLine line = paragraph.Lines[i];
                LineMetrics metrics = Measure(paragraph, line);
                double before = i == 0 ? ParagraphSpacing.GetBefore(source.Style, metrics, index == 0, box.SpaceFirstLastParagraph, _profile) : 0;
                double after = i == paragraph.Lines.Count - 1
                    ? ParagraphSpacing.GetAfter(source.Style, metrics, index == _input.Paragraphs.Count - 1, box.SpaceFirstLastParagraph, _profile)
                    : 0;
                result.Add(new FlowLine(index, paragraph, line, metrics, before, after, i == 0 ? bullet : null));
            }
        }

        return result;
    }

    /// <summary>Aligns a line and gives it, its glyphs and its bullet their places.</summary>
    /// <param name="flow">The line.</param>
    /// <param name="top">The top of the line box in the frame.</param>
    /// <param name="shift">How far the column of the line is right of the frame.</param>
    /// <param name="narrowed">How much narrower than the text area the column is.</param>
    /// <param name="reason">Why the line ends.</param>
    private void Place(FlowLine flow, double top, double shift, double narrowed, LineEndReason reason)
    {
        BrokenParagraph paragraph = flow.Paragraph;
        LineMetrics metrics = flow.Metrics;
        LayoutParagraphStyle style = paragraph.Paragraph.Source.Style;
        BrokenLine line = narrowed == 0 ? flow.Line : flow.Line with { Area = flow.Line.Area with { EndPt = (float)(flow.Line.Area.EndPt - narrowed) } };
        AlignedLine aligned = LineAligner.Align(paragraph, line, (float)(_width - narrowed), _profile, _options.IsHighQualityJustification);

        // Measured in PowerPoint: the bullet goes with its line, as far before the text as at the start of the line.
        double moved = style.RightToLeft
            ? aligned.LeftPt + aligned.WidthPt - (_width - narrowed - line.Area.StartPt)
            : aligned.LeftPt - line.Area.StartPt;
        if (shift != 0)
        {
            aligned = aligned.Shift(shift);
        }

        (int start, int length) = paragraph.Paragraph.GetModelRange(line.Start, line.End - line.Start);
        _lines.Add(new LayoutLine(
            flow.ParagraphIndex,
            start,
            length,
            new RectangleF((float)aligned.LeftPt, (float)top, (float)aligned.WidthPt, (float)metrics.HeightPt),
            (float)(top + metrics.BaselinePt),
            (float)metrics.AscentPt,
            (float)metrics.DescentPt,
            reason)
        {
            JustificationRatio = line.WidthPt > 0 && aligned.WidthPt != line.WidthPt ? (float)(aligned.WidthPt / line.WidthPt) : 1,
        });
        _content.Add(new TextLayout.LineContent(paragraph, line, aligned));
        Emit(paragraph, line, aligned, metrics, style.FontAlignment, 0, top, flow.ParagraphIndex, _runs);
        if (flow.Bullet is { } bullet)
        {
            double left = style.RightToLeft ? _width - narrowed - bullet.StartPt - bullet.WidthPt : bullet.StartPt;
            AddBullet(bullet, metrics, style, left + moved + shift, top, flow.ParagraphIndex, _lines.Count - 1);
        }
    }

    /// <summary>Gets why a line ends, with what only the columns and the tabs tell (FR-LYT-313).</summary>
    private static LineEndReason GetEndReason(FlowLine line, FlowLine? next)
    {
        if (line.Line.Reason != LineEndReason.Opportunity)
        {
            return line.Line.Reason;
        }

        if (next is not null && next.Column != line.Column)
        {
            return LineEndReason.ColumnEnd;
        }

        // PowerPoint moves a tab to the next line; the rules of Unicode leave it at the end of its line.
        List<LayoutCluster> clusters = line.Paragraph.Clusters;
        int end = line.Line.EndCluster;
        return clusters[end - 1].Kind == LayoutClusterKind.Tab || (end < clusters.Count && clusters[end].Kind == LayoutClusterKind.Tab) ? LineEndReason.Tab : LineEndReason.Opportunity;
    }

    private BrokenParagraph Break(LineBreaker breaker, int index, BulletBox? bullet)
    {
        LayoutParagraph source = _input.Paragraphs[index];
        ItemizedParagraph itemized = _itemized[index] ??= _itemizer.Itemize(source, _input.Box.VerticalType, _input.Transform);
        LineAreas areas = Indents.Create(source.Style, _width, bullet, _profile.Rules);
        var settings = new LineBreakSettings(areas, _wrap, source.Style.HangingPunctuation, _profile.LineBreakBehavior, new TabLayout(itemized, areas, _wrap, _profile.Rules))
        {
            BreakWords = _options.BreakWords,
            IsOptimal = _options.IsOptimalLineBreaking,
        };
        LineBreakOpportunities opportunities = _opportunities[index] ??= LineBreakOpportunities.Create(itemized, _input.Kinsoku, _profile.LineBreakBehavior);
        return breaker.Break(_shaper.Shape(itemized, _fontScale), opportunities, settings);
    }

    /// <summary>Computes the metrics of a line from its items, with the white space at its end; an empty line has those of its break or paragraph mark.</summary>
    private LineMetrics Measure(BrokenParagraph paragraph, BrokenLine line)
    {
        ItemizedParagraph itemized = paragraph.Paragraph;
        var segments = new PooledBuffer<LineSegmentMetrics>(1);
        try
        {
            return Measure(paragraph, line, itemized, ref segments);
        }
        finally
        {
            segments.Dispose();
        }
    }

    private LineMetrics Measure(BrokenParagraph paragraph, BrokenLine line, ItemizedParagraph itemized, ref PooledBuffer<LineSegmentMetrics> segments)
    {
        LayoutItem? mark = null;
        int previous = -1;
        for (int i = line.FirstCluster; i < line.EndCluster; i++)
        {
            int index = paragraph.Clusters[i].ItemIndex;
            if (index == previous)
            {
                continue;
            }

            previous = index;
            LayoutItem item = itemized.Items[index];
            if (item.Kind == LayoutItemKind.Break)
            {
                mark = item;
            }
            else
            {
                segments.Add(LineSegmentMetrics.Get(item, _fontScale));
            }
        }

        if (line.Reason == LineEndReason.ParagraphEnd && mark is null && (segments.Count == 0 || itemized.Source.HasEndStyle))
        {
            mark = itemized.EndItem;
        }

        LineSegmentMetrics? end = mark is null ? null : LineSegmentMetrics.Get(mark, _fontScale);
        if (segments.Count == 0)
        {
            segments.Add(end ?? LineSegmentMetrics.Get(itemized.EndItem, _fontScale));
            end = null;
        }

        LayoutParagraphStyle style = itemized.Source.Style;
        return LineMetrics.Compute(segments.Span, style.LineSpacing, _reduction, style.FontAlignment, _profile, end, VerticalLayout.IsStacked(_input.Box.VerticalType));
    }

    private void AddBullet(BulletBox bullet, LineMetrics metrics, LayoutParagraphStyle style, double left, double top, int paragraphIndex, int lineIndex)
    {
        double baseline = top + metrics.BaselinePt;
        if (bullet.Label is not { } label)
        {
            var picture = new RectangleF((float)left, (float)(baseline - bullet.HeightPt), bullet.WidthPt, bullet.HeightPt);
            _bullets.Add(new PositionedBullet(paragraphIndex, lineIndex, picture, bullet.StyleKey, bullet.PictureId, []));
            return;
        }

        var area = new LineArea(0, bullet.WidthPt);
        BrokenParagraph broken = _breaker.Break(label, LineBreakOpportunities.Create(label.Paragraph, null, _profile.LineBreakBehavior), new LineBreakSettings(new LineAreas(area, area), Wrap: false, HangingPunctuation: false));
        var runs = new List<PositionedGlyphRun>();
        BrokenLine line = broken.Lines[0];
        AlignedLine aligned = LineAligner.Align(broken, line, bullet.WidthPt, _profile);
        Emit(broken, line, aligned, metrics, style.FontAlignment, left - aligned.LeftPt, top, paragraphIndex, runs);
        var bounds = new RectangleF((float)left, (float)top, bullet.WidthPt, (float)metrics.HeightPt);
        _bullets.Add(new PositionedBullet(paragraphIndex, lineIndex, bounds, bullet.StyleKey, bullet.PictureId, runs.AsReadOnly()));
    }

    /// <summary>Positions the glyphs and inline objects of a line.</summary>
    private void Emit(BrokenParagraph paragraph, BrokenLine line, AlignedLine aligned, LineMetrics metrics, LayoutFontAlignment alignment, double shift, double top, int paragraphIndex, List<PositionedGlyphRun> runs)
    {
        PlacedCluster[] places = ArrayPool<PlacedCluster>.Shared.Rent(aligned.ClusterCount);
        try
        {
            aligned.Place(places);
            Emit(paragraph, line, aligned, places, metrics, alignment, shift, top, paragraphIndex, runs);
        }
        finally
        {
            ArrayPool<PlacedCluster>.Shared.Return(places);
        }
    }

    private void Emit(BrokenParagraph paragraph, BrokenLine line, AlignedLine aligned, PlacedCluster[] places, LineMetrics metrics, LayoutFontAlignment alignment, double shift, double top, int paragraphIndex, List<PositionedGlyphRun> runs)
    {
        int next = 0;
        int lineIndex = _lines.Count - 1;
        foreach (VisualSegment segment in aligned.Segments)
        {
            ReadOnlySpan<PlacedCluster> clusters = places.AsSpan(next, segment.IsHyphen ? 1 : segment.ClusterCount);
            next += clusters.Length;
            LineHyphen? hyphen = segment.IsHyphen ? line.Hyphen : null;
            LayoutItem item = hyphen?.Item ?? paragraph.Paragraph.Items[paragraph.Clusters[segment.IsHyphen ? segment.FirstCluster - 1 : segment.FirstCluster].ItemIndex];
            double baseline = top + metrics.BaselinePt
                + LineMetrics.GetBaselineOffset(LineSegmentMetrics.Get(item, _fontScale), alignment, _profile)
                + LineMetrics.GetScriptBaselineOffset(item, _fontScale, _profile);
            if (item.InlineObject is { } inline)
            {
                // Objects always stand on the baseline (FR-LYT-207).
                _objects.Add(InlineObjects.Place(inline, clusters[0].LeftPt + shift, top + metrics.BaselinePt, _fontScale, paragraphIndex, lineIndex));
                continue;
            }

            ShapedPiece? piece = segment.IsHyphen ? null : paragraph.Pieces[segment.PieceIndex];
            ShapedText? glyphs = hyphen is null ? piece!.Glyphs : hyphen.Glyphs;
            if (glyphs is null || glyphs.GlyphCount == 0)
            {
                continue;
            }

            if (item.Orientation is LayoutItemOrientation.Upright or LayoutItemOrientation.HorizontalInVertical or LayoutItemOrientation.Stacked)
            {
                // Upright glyphs of vertical text stand on the center line of the column, whatever their size.
                baseline = top + metrics.BaselinePt + ((metrics.DescentPt - metrics.AscentPt) / 2);
            }

            else if (item.Orientation == LayoutItemOrientation.Sideways && _profile.Rules == TextLayoutRules.PowerPoint)
            {
                // PowerPoint centers every font on that line, not on a common baseline.
                baseline = top + metrics.BaselinePt + ((metrics.DescentPt - metrics.AscentPt) / 2) + VerticalLayout.GetCenterToBaseline(item, _fontScale);
            }

            baseline -= BaselineShift.GetRisePt(item.Style, _fontScale);
            if (CreateRun(paragraph, line, item, glyphs, piece?.Synthetic ?? hyphen!.Synthetic, segment, clusters, shift, baseline, metrics, paragraphIndex, lineIndex) is { } run)
            {
                runs.Add(run);
            }
        }
    }

    private PositionedGlyphRun? CreateRun(BrokenParagraph paragraph, BrokenLine line, LayoutItem item, ShapedText glyphs, SyntheticSelection synthetic, VisualSegment segment, ReadOnlySpan<PlacedCluster> placed, double shift, double baseline, LineMetrics metrics, int paragraphIndex, int lineIndex)
    {
        int capacity = placed.Length == 1 ? 4 : Math.Min(glyphs.GlyphCount, 4096);
        var ids = new PooledBuffer<uint>(capacity);
        var pens = new PooledBuffer<double>(capacity);
        var offsets = new PooledBuffer<PointF>(capacity);
        var sources = new PooledBuffer<GlyphCluster>(capacity);
        var advances = new PooledBuffer<float>(capacity);
        try
        {
            return CreateRun(paragraph, line, item, glyphs, synthetic, segment, placed, shift, baseline, metrics, paragraphIndex, lineIndex, ref ids, ref pens, ref offsets, ref sources, ref advances);
        }
        finally
        {
            ids.Dispose();
            pens.Dispose();
            offsets.Dispose();
            sources.Dispose();
            advances.Dispose();
        }
    }

    private PositionedGlyphRun? CreateRun(
        BrokenParagraph paragraph,
        BrokenLine line,
        LayoutItem item,
        ShapedText glyphs,
        SyntheticSelection synthetic,
        VisualSegment segment,
        ReadOnlySpan<PlacedCluster> placed,
        double shift,
        double baseline,
        LineMetrics metrics,
        int paragraphIndex,
        int lineIndex,
        ref PooledBuffer<uint> ids,
        ref PooledBuffer<double> pens,
        ref PooledBuffer<PointF> offsets,
        ref PooledBuffer<GlyphCluster> sources,
        ref PooledBuffer<float> advances)
    {
        float emSize = ParagraphShaper.GetEmSize(item, _fontScale);
        double unit = (double)emSize / glyphs.Face.UnitsPerEm;
        bool isStacked = item.Orientation == LayoutItemOrientation.Stacked;
        bool isCell = isStacked || item.Orientation == LayoutItemOrientation.HorizontalInVertical;
        bool isRightToLeft = segment.IsRightToLeft;
        double end = 0;
        int textStart = segment.IsHyphen ? 0 : paragraph.Clusters[segment.FirstCluster].Start;
        int textLength = segment.IsHyphen ? 1 : paragraph.Clusters[segment.FirstCluster + segment.ClusterCount - 1].End - textStart;
        (string text, int runStart) = segment.IsHyphen ? (line.Hyphen!.Text, 0) : paragraph.Paragraph.GetRunText(textStart, textLength);
        foreach (PlacedCluster place in placed)
        {
            LayoutCluster cluster = segment.IsHyphen ? new LayoutCluster(0, 1, 0, 0, 0, glyphs.GlyphCount, 0, 0, LayoutClusterKind.Text, false) : paragraph.Clusters[place.Index];
            (int sourceStart, int sourceLength) = segment.IsHyphen ? (0, cluster.Length) : paragraph.Paragraph.GetRunRange(cluster.Start, cluster.Length);
            var source = new GlyphCluster(sourceStart - runStart, sourceLength);
            double natural = 0;
            for (int i = cluster.GlyphStart; i < cluster.GlyphStart + cluster.GlyphCount; i++)
            {
                natural += GetAdvance(i);
            }

            double pen = place.LeftPt + shift;
            end = pen + place.AdvancePt;

            // Character spacing and justification follow the cluster, which is on its left in right-to-left text.
            pen += isRightToLeft && !isCell ? place.AdvancePt - natural : 0;
            double across = -natural / 2;
            double cell = isStacked ? VerticalLayout.GetCellBaseline(glyphs.Face, emSize, _profile) : isCell ? TateChuYoko.GetBaseline(glyphs.Face, emSize, place.AdvancePt) : 0;
            for (int i = cluster.GlyphStart; i < cluster.GlyphStart + cluster.GlyphCount; i++)
            {
                GlyphPosition position = glyphs.Positions[i];
                ids.Add(glyphs.GlyphIds[i]);
                pens.Add(pen);
                sources.Add(source);
                if (isCell)
                {
                    // The digits run across the line, from its upper side, which is the right side of the column, to the lower one.
                    offsets.Add(new PointF((float)(cell - (position.YOffset * unit)), (float)-(across + (position.XOffset * unit))));
                    across += GetAdvance(i);
                    continue;
                }

                offsets.Add(glyphs.IsVertical
                    ? new PointF((float)(-position.YOffset * unit), (float)(-position.XOffset * unit))
                    : new PointF((float)(position.XOffset * unit), (float)(-position.YOffset * unit)));
                pen += GetAdvance(i);
            }
        }

        if (ids.Count == 0)
        {
            return null;
        }

        ReadOnlySpan<double> starts = pens.Span;
        for (int i = 0; i < starts.Length; i++)
        {
            advances.Add((float)((i + 1 < starts.Length ? starts[i + 1] : end) - starts[i]));
        }

        string language = item.Style.Language;
        var run = GlyphRun.Create(
            glyphs.Face,
            emSize,
            ids.Span,
            GlyphPositions.Create(advances.Span, offsets.Span),
            new PointF((float)starts[0], (float)baseline),
            GlyphOrientation.Horizontal,
            segment.Level,
            LanguageTag.IsWellFormed(language) ? language : null,
            text,
            sources.Span,
            ids.Count <= s_upright.Length ? s_upright.AsSpan(0, ids.Count) : new VerticalGlyphForm[ids.Count],
            synthetic.Style);
        (int start, int length) = segment.IsHyphen
            ? line.Hyphen!.Item is null ? paragraph.Paragraph.GetModelRange(paragraph.Clusters[segment.FirstCluster - 1].Start, 1) : paragraph.Paragraph.GetModelRange(line.End, 0)
            : paragraph.Paragraph.GetModelRange(textStart, textLength);
        return new PositionedGlyphRun(run, paragraphIndex, lineIndex, start, length, item.Style)
        {
            IsUpright = glyphs.IsVertical || isCell,
            HasVerticalMetrics = glyphs.IsVertical && !isCell,
            Coordinates = synthetic.Coordinates,
            HeightTransforms = item.Style.NormalizeHeight ? GetHeights(glyphs.Face, ids.Span, emSize, metrics) : null,
        };

        double GetAdvance(int index)
        {
            GlyphPosition position = glyphs.Positions[index];
            return synthetic.Widen((float)((glyphs.IsVertical ? -position.YAdvance : position.XAdvance) * unit), emSize);
        }
    }

    private GlyphHeightTransform[] GetHeights(FontFace face, ReadOnlySpan<uint> glyphs, float emSize, LineMetrics metrics)
    {
        var result = new GlyphHeightTransform[glyphs.Length];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = NormalizeHeight.Get(face, (ushort)glyphs[i], emSize, (float)metrics.AscentPt, _profile.Rules);
        }

        return result;
    }

    private LayoutColumn[] GetColumns(List<FlowLine> lines)
    {
        var result = new List<LayoutColumn>();
        int first = 0;
        for (int i = 1; i <= lines.Count; i++)
        {
            if (i == lines.Count || lines[i].Column != lines[first].Column)
            {
                double left = _grid.GetLeft(lines[first].Column, _input.Box.RightToLeftColumns);
                result.Add(new LayoutColumn(first, i - first, new RectangleF((float)left, 0, _width, (float)_height)));
                first = i;
            }
        }

        return [.. result];
    }

    private RectangleF GetBounds(double top, double height)
    {
        if (_lines.Count == 0)
        {
            return default;
        }

        float left = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        foreach (LayoutLine line in _lines)
        {
            left = Math.Min(left, line.Bounds.Left);
            right = Math.Max(right, line.Bounds.Right);
        }

        foreach (PositionedBullet bullet in _bullets)
        {
            left = Math.Min(left, bullet.Bounds.Left);
            right = Math.Max(right, bullet.Bounds.Right);
        }

        return new RectangleF(left, (float)top, right - left, (float)height);
    }
}
#pragma warning restore PSR003
