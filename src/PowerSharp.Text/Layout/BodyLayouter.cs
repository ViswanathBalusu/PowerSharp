// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The work of <see cref="TextLayoutEngine"/> on one body (chapter 12 section 6.11.1): itemize, shape, place the bullet, break, measure, stack,
/// anchor, align and position the lines. Positions are sums in double precision that are rounded once for each glyph (RR-LYT-002).
/// </summary>
internal sealed class BodyLayouter
{
    private readonly TextLayoutInput _input;
    private readonly TextLayoutOptions _options;
    private readonly LayoutCompatibility _profile;
    private readonly DiagnosticsReporter _reporter;
    private readonly Itemizer _itemizer;
    private readonly ParagraphShaper _shaper;
    private readonly BulletLayout _bulletLayout;
    private readonly LineBreaker _breaker;
    private readonly float _fontScale = 1;
    private readonly float _reduction;
    private readonly TextArea _area;
    private readonly float _width;
    private readonly double _height;

    private readonly List<LayoutLine> _lines = [];
    private readonly List<TextLayout.LineContent> _content = [];
    private readonly List<PositionedGlyphRun> _runs = [];
    private readonly List<PositionedBullet> _bullets = [];
    private readonly List<PositionedInlineObject> _objects = [];

    internal BodyLayouter(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions options)
    {
        _input = input;
        _options = options;
        _profile = options.Compatibility;
        var provider = fonts as FontProvider;
        _reporter = provider?.Reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
        _itemizer = new Itemizer(fonts, new FontResolver(provider?.Options, _reporter), new FontFallback(provider?.Options, _reporter));
        _shaper = new ParagraphShaper(fonts, _reporter, options.DisableLigatures, _profile);
        _bulletLayout = new BulletLayout(_itemizer, _shaper);
        _breaker = new LineBreaker(_shaper, _reporter);
        if (input.Box.Autofit is { Kind: LayoutAutofitKind.Normal } autofit)
        {
            _fontScale = autofit.FontScale;
            _reduction = autofit.LineSpacingReduction;
        }

        _area = TextArea.Get(input.TextRectangle, input.Box);
        bool horizontal = input.Box.VerticalType == LayoutVerticalType.Horizontal;
        _width = (float)(horizontal ? _area.WidthPt : _area.HeightPt);
        _height = horizontal ? _area.HeightPt : _area.WidthPt;
    }

    internal TextLayout Layout(CancellationToken cancellationToken)
    {
        List<FlowLine> lines = Measure(cancellationToken);
        double height = Stack(lines);
        double top = TextBoxLayout.GetTop(_input.Box.Anchor, _height, height, _profile);

        // The block that anchorCtr centers is a column of its own width.
        double narrowed = _input.Box.AnchorCenter && lines.Count > 0 ? _width - TextBoxLayout.GetBlockWidth(lines, _width, _profile) : 0;
        foreach (FlowLine line in lines)
        {
            Place(line, top + line.TopPt, narrowed / 2, narrowed);
        }

        return new TextLayout([.. _lines], [.. _content], [.. _runs], [.. _bullets], [.. _objects], GetBounds(top, height), FrameTransform.Create(_area, _input.Box.VerticalType));
    }

    /// <summary>Breaks the paragraphs into lines and computes the heights and spaces.</summary>
    private List<FlowLine> Measure(CancellationToken cancellationToken)
    {
        TextBoxSettings box = _input.Box;
        var result = new List<FlowLine>();
        for (int index = 0; index < _input.Paragraphs.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LayoutParagraph source = _input.Paragraphs[index];
            BulletBox? bullet = _bulletLayout.Layout(source, _fontScale, _profile.Rules, box.VerticalType);
            BrokenParagraph paragraph = Break(source, bullet);
            for (int i = 0; i < paragraph.Lines.Count; i++)
            {
                if (result.Count == TextLimits.MaxLinesPerBody)
                {
                    _reporter.ThrowLimitExceeded(TextLimits.LayoutMaxLinesPerBodyId, TextLimits.MaxLinesPerBody, (long)result.Count + 1);
                }

                BrokenLine line = paragraph.Lines[i];
                LineMetrics metrics = Measure(paragraph, line);
                double before = i == 0 ? ParagraphSpacing.GetBefore(source.Style, metrics, _fontScale, index == 0, box.SpaceFirstLastParagraph, _profile) : 0;
                double after = i == paragraph.Lines.Count - 1
                    ? ParagraphSpacing.GetAfter(source.Style, metrics, _fontScale, index == _input.Paragraphs.Count - 1, box.SpaceFirstLastParagraph, _profile)
                    : 0;
                result.Add(new FlowLine(index, paragraph, line, metrics, before, after, i == 0 ? bullet : null));
            }
        }

        return result;
    }

    /// <summary>Stacks the lines from 0 and returns the height of the block.</summary>
    private static double Stack(List<FlowLine> lines)
    {
        double top = 0;
        double bottom = 0;
        foreach (FlowLine line in lines)
        {
            top += line.BeforePt;
            line.TopPt = top;
            bottom = line.BottomPt + line.AfterPt;
            top += line.Metrics.HeightPt;
            top += line.AfterPt;
        }

        return bottom;
    }

    /// <summary>Aligns a line and gives it, its glyphs and its bullet their places.</summary>
    /// <param name="flow">The line.</param>
    /// <param name="top">The top of the line box in the frame.</param>
    /// <param name="shift">How far the column of the line is right of the frame.</param>
    /// <param name="narrowed">How much narrower than the text area the column is.</param>
    private void Place(FlowLine flow, double top, double shift, double narrowed)
    {
        BrokenParagraph paragraph = flow.Paragraph;
        LineMetrics metrics = flow.Metrics;
        LayoutParagraphStyle style = paragraph.Paragraph.Source.Style;
        BrokenLine line = narrowed == 0 ? flow.Line : flow.Line with { Area = flow.Line.Area with { EndPt = (float)(flow.Line.Area.EndPt - narrowed) } };
        AlignedLine aligned = LineAligner.Align(paragraph, line, (float)(_width - narrowed), _profile);
        if (shift != 0)
        {
            aligned = aligned with { LeftPt = aligned.LeftPt + shift, Clusters = Array.ConvertAll(aligned.Clusters, c => c with { LeftPt = c.LeftPt + shift }) };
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
            line.Reason));
        _content.Add(new TextLayout.LineContent(paragraph, line, aligned));
        Emit(paragraph, line, aligned, metrics, style.FontAlignment, 0, top, flow.ParagraphIndex, _runs);
        if (flow.Bullet is { } bullet)
        {
            double left = style.RightToLeft ? _width - narrowed - bullet.StartPt - bullet.WidthPt : bullet.StartPt;
            AddBullet(bullet, metrics, style, left + shift, top, flow.ParagraphIndex, _lines.Count - 1);
        }
    }
    private BrokenParagraph Break(LayoutParagraph source, BulletBox? bullet)
    {
        ItemizedParagraph itemized = _itemizer.Itemize(source, _input.Box.VerticalType, _input.Transform);
        LineAreas areas = Indents.Create(source.Style, _width, bullet, _profile.Rules);
        bool wrap = _input.Box.Wrap;
        var settings = new LineBreakSettings(areas, wrap, source.Style.HangingPunctuation, _profile.LineBreakBehavior, new TabLayout(itemized, areas, wrap, _profile.Rules));
        return _breaker.Break(_shaper.Shape(itemized, _fontScale), LineBreakOpportunities.Create(itemized, _input.Kinsoku, _profile.LineBreakBehavior), settings);
    }

    /// <summary>Computes the metrics of a line from its items, with the white space at its end; an empty line has those of its break or paragraph mark.</summary>
    private LineMetrics Measure(BrokenParagraph paragraph, BrokenLine line)
    {
        ItemizedParagraph itemized = paragraph.Paragraph;
        var segments = new List<LineSegmentMetrics>();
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
        return LineMetrics.Compute([.. segments], style.LineSpacing, _reduction, style.FontAlignment, _profile, end);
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
        int next = 0;
        int lineIndex = _lines.Count - 1;
        foreach (VisualSegment segment in aligned.Segments)
        {
            ReadOnlySpan<PlacedCluster> clusters = aligned.Clusters.AsSpan(next, segment.IsHyphen ? 1 : segment.ClusterCount);
            next += clusters.Length;
            LayoutItem item = paragraph.Paragraph.Items[paragraph.Clusters[segment.IsHyphen ? segment.FirstCluster - 1 : segment.FirstCluster].ItemIndex];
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
            ShapedText? glyphs = segment.IsHyphen ? line.Hyphen!.Glyphs : piece!.Glyphs;
            if (glyphs is null || glyphs.GlyphCount == 0)
            {
                continue;
            }

            if (item.Orientation is LayoutItemOrientation.Upright or LayoutItemOrientation.HorizontalInVertical)
            {
                // Upright glyphs of vertical text stand on the center line of the column, whatever their size.
                baseline = top + metrics.BaselinePt + ((metrics.DescentPt - metrics.AscentPt) / 2);
            }

            baseline -= BaselineShift.GetRisePt(item.Style, _fontScale);
            if (CreateRun(paragraph, item, glyphs, piece?.Synthetic ?? default, segment, clusters, shift, baseline, metrics) is { } run)
            {
                runs.Add(run with { ParagraphIndex = paragraphIndex, LineIndex = lineIndex });
            }
        }
    }

    private PositionedGlyphRun? CreateRun(BrokenParagraph paragraph, LayoutItem item, ShapedText glyphs, SyntheticSelection synthetic, VisualSegment segment, ReadOnlySpan<PlacedCluster> placed, double shift, double baseline, LineMetrics metrics)
    {
        float emSize = ParagraphShaper.GetEmSize(item, _fontScale);
        double unit = (double)emSize / glyphs.Face.UnitsPerEm;
        bool isCell = item.Orientation == LayoutItemOrientation.HorizontalInVertical;
        bool isRightToLeft = segment.IsRightToLeft;
        var ids = new List<uint>();
        var pens = new List<double>();
        var offsets = new List<PointF>();
        var sources = new List<GlyphCluster>();
        double end = 0;
        int textStart = segment.IsHyphen ? 0 : paragraph.Clusters[segment.FirstCluster].Start;
        foreach (PlacedCluster place in placed)
        {
            LayoutCluster cluster = segment.IsHyphen ? new LayoutCluster(0, 1, 0, 0, 0, glyphs.GlyphCount, 0, 0, LayoutClusterKind.Text, false) : paragraph.Clusters[place.Index];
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
            double cell = isCell ? TateChuYoko.GetBaseline(glyphs.Face, emSize, place.AdvancePt) : 0;
            for (int i = cluster.GlyphStart; i < cluster.GlyphStart + cluster.GlyphCount; i++)
            {
                GlyphPosition position = glyphs.Positions[i];
                ids.Add(glyphs.GlyphIds[i]);
                pens.Add(pen);
                sources.Add(new GlyphCluster(cluster.Start - textStart, cluster.Length));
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

        float[] advances = new float[ids.Count];
        for (int i = 0; i < advances.Length; i++)
        {
            advances[i] = (float)((i + 1 < advances.Length ? pens[i + 1] : end) - pens[i]);
        }

        int textLength = segment.IsHyphen ? 1 : paragraph.Clusters[segment.FirstCluster + segment.ClusterCount - 1].End - textStart;
        string language = item.Style.Language;
        var run = GlyphRun.Create(
            glyphs.Face,
            emSize,
            [.. ids],
            GlyphPositions.Create(advances, [.. offsets]),
            new PointF((float)pens[0], (float)baseline),
            GlyphOrientation.Horizontal,
            segment.Level,
            LanguageTag.IsWellFormed(language) ? language : null,
            segment.IsHyphen ? "-" : paragraph.Paragraph.Text.Substring(textStart, textLength),
            [.. sources],
            new VerticalGlyphForm[ids.Count],
            synthetic.Style);
        (int start, int length) = segment.IsHyphen
            ? paragraph.Paragraph.GetModelRange(paragraph.Clusters[segment.FirstCluster - 1].Start, 1)
            : paragraph.Paragraph.GetModelRange(textStart, textLength);
        return new PositionedGlyphRun(run, 0, 0, start, length, item.Style)
        {
            IsUpright = glyphs.IsVertical || isCell,
            Coordinates = synthetic.Coordinates,
            HeightTransforms = item.Style.NormalizeHeight ? GetHeights(glyphs.Face, ids, emSize, metrics) : null,
        };

        double GetAdvance(int index)
        {
            GlyphPosition position = glyphs.Positions[index];
            return synthetic.Widen((float)((glyphs.IsVertical ? -position.YAdvance : position.XAdvance) * unit), emSize);
        }
    }

    private GlyphHeightTransform[] GetHeights(FontFace face, List<uint> glyphs, float emSize, LineMetrics metrics)
    {
        var result = new GlyphHeightTransform[glyphs.Count];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = NormalizeHeight.Get(face, (ushort)glyphs[i], emSize, (float)metrics.AscentPt, _profile.Rules);
        }

        return result;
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
