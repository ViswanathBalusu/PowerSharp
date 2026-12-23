// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>The ascent and descent of a face in ems, both positive away from the baseline.</summary>
/// <param name="Ascent">The distance from the baseline to the top.</param>
/// <param name="Descent">The distance from the baseline to the bottom.</param>
internal readonly record struct FaceLineMetrics(double Ascent, double Descent)
{
    // Text without any face, whose glyphs are boxes.
    private static readonly FaceLineMetrics s_missing = new(0.8, 0.2);

    /// <summary>
    /// Gets the metrics of a face: the typographic ones with the line gap above when the face asks for them (<c>USE_TYPO_METRICS</c>), else
    /// those of Windows when both are positive, else those of <c>hhea</c>.
    /// </summary>
    internal static FaceLineMetrics Get(FontFace? face)
    {
        if (face is null)
        {
            return s_missing;
        }

        FontMetrics metrics = face.Metrics;
        double em = metrics.UnitsPerEm;
        FaceLineMetrics result = metrics.UseTypoMetrics
            ? new FaceLineMetrics((metrics.TypoAscender + metrics.TypoLineGap) / em, -metrics.TypoDescender / em)
            : metrics is { WinAscent: > 0, WinDescent: > 0 }
                ? new FaceLineMetrics(metrics.WinAscent / em, metrics.WinDescent / em)
                : new FaceLineMetrics(metrics.Ascender / em, -metrics.Descender / em);
        return result.Ascent + result.Descent > 0 && result.Ascent >= 0 && result.Descent >= 0 ? result : s_missing;
    }

    /// <summary>
    /// Gets the external leading of a face in ems, which the lines of chart titles have above their text: the line gap of <c>hhea</c> less what the metrics of Windows are higher than
    /// those of <c>hhea</c>, as the documentation of <c>OUTLINETEXTMETRIC</c> and <c>hhea</c> defines it. A face that asks for its typographic metrics has it in its ascent.
    /// </summary>
    internal static double GetExternalLeading(FontFace? face)
    {
        if (face?.Metrics is not { UseTypoMetrics: false, WinAscent: > 0, WinDescent: > 0 } metrics)
        {
            return 0;
        }

        return Math.Max(0.0, metrics.LineGap - (metrics.WinAscent + metrics.WinDescent - (metrics.Ascender - metrics.Descender))) / metrics.UnitsPerEm;
    }
}

/// <summary>What one segment gives to the height of its line.</summary>
/// <param name="SizePt">The font size before <see cref="Reduction"/> and without that of small capitals; 0 for an inline object.</param>
/// <param name="AscentPt">The ascent of the font or the object in points.</param>
/// <param name="DescentPt">The descent of the font or the object in points.</param>
internal readonly record struct LineSegmentMetrics(double SizePt, double AscentPt, double DescentPt)
{
    /// <summary>Gets the part of the size that superscript and subscript take of the line; 1 for other text, also for small capitals.</summary>
    internal double Reduction { get; init; } = 1;

    /// <summary>Gets the external leading of the font in points, which only the lines of chart titles have.</summary>
    internal double LeadingPt { get; init; }

    /// <summary>Gets what an item gives.</summary>
    /// <param name="item">The item.</param>
    /// <param name="fontScale">The font scale of the autofit.</param>
    internal static LineSegmentMetrics Get(LayoutItem item, float fontScale)
    {
        if (item.InlineObject is { } inlineObject)
        {
            return new LineSegmentMetrics(0, (double)inlineObject.Metrics.AscentPt * fontScale, (double)inlineObject.Metrics.DescentPt * fontScale);
        }

        return Get(item.Face, AutofitScaling.ScaleSize(item.Style.SizePt, fontScale)) with { Reduction = item.Style.BaselineShift == 0 ? 1 : Itemizer.SuperSubScale };
    }

    /// <summary>Gets what text of a face and size gives.</summary>
    internal static LineSegmentMetrics Get(FontFace? face, double size)
    {
        var metrics = FaceLineMetrics.Get(face);
        return new LineSegmentMetrics(size, metrics.Ascent * size, metrics.Descent * size) { LeadingPt = FaceLineMetrics.GetExternalLeading(face) * size };
    }
}

/// <summary>
/// The vertical metrics of a line (chapter 12 sections 6.11.2 and 6.11.9, FR-LYT-200, FR-LYT-205). All positions are in points down from the top
/// of the line box. Line boxes stack without gaps; glyphs can reach out of them when the spacing is small.
/// </summary>
/// <param name="HeightPt">The height of the line box: how far the next line is below this one.</param>
/// <param name="BaselinePt">The line on which segments stand: the baseline, or for another <c>fontAlgn</c> the line that aligns them.</param>
/// <param name="SingleHeightPt">The height that the line has at 100 % spacing: what percentages of paragraph spacing refer to.</param>
/// <param name="BottomPt">The end of the text when this is the last line of the body: spacing above 100 % does not count below the last baseline.</param>
/// <param name="AscentPt">How far the text reaches above <paramref name="BaselinePt"/>.</param>
/// <param name="DescentPt">How far the text reaches below <paramref name="BaselinePt"/>.</param>
internal readonly record struct LineMetrics(double HeightPt, double BaselinePt, double SingleHeightPt, double BottomPt, double AscentPt, double DescentPt)
{
    /// <summary>Computes the metrics of a line.</summary>
    /// <param name="segments">The segments of the line; a line without text has the segment of its break or paragraph mark.</param>
    /// <param name="spacing">The line spacing of the paragraph.</param>
    /// <param name="reduction">The reduction of percentage spacing by the autofit (<c>lnSpcReduction</c>), 0.2 for 20 %.</param>
    /// <param name="alignment">The <c>fontAlgn</c> of the paragraph.</param>
    /// <param name="profile">The compatibility profile.</param>
    /// <param name="endMark">The break or paragraph mark after the text, or <see langword="null"/>. Its font counts at the size of the text.</param>
    /// <param name="isStacked">Whether the characters stand in cells one below the other; the line is then as wide as the highest cell.</param>
    internal static LineMetrics Compute(ReadOnlySpan<LineSegmentMetrics> segments, LayoutSpacing spacing, float reduction, LayoutFontAlignment alignment, LayoutCompatibility profile, LineSegmentMetrics? endMark = null, bool isStacked = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        bool normalized = profile.LineMetrics == LineMetricsModel.NormalizedFontHeight;
        double size = 0;
        double ascent = 0;
        double descent = 0;
        double lastSize = 0;
        foreach (LineSegmentMetrics segment in segments)
        {
            if (segment.SizePt > 0)
            {
                Add(segment, segment.SizePt * segment.Reduction);
                lastSize = segment.SizePt;
            }
        }

        if (endMark is { SizePt: > 0 } mark && lastSize > 0 && profile.LineEndMarkHasMetrics)
        {
            Add(mark, lastSize * mark.Reduction);
        }

        if (normalized && size > 0 && !isStacked)
        {
            // Fonts that differ take more than the line has; they share it again.
            double height = size * profile.SingleLineHeight;
            descent *= height / (ascent + descent);
            ascent = height - descent;
        }

        foreach (LineSegmentMetrics segment in segments)
        {
            if (segment.SizePt <= 0)
            {
                ascent = Math.Max(ascent, segment.AscentPt);
                descent = Math.Max(descent, segment.DescentPt);
            }
        }

        double single = ascent + descent;
        double box = Math.Max(0, spacing.IsPoints ? spacing.Value : single * AutofitScaling.ReduceLineSpacing(spacing.Value, reduction));

        // How much of the line is below the line that the segments are aligned on.
        double below = isStacked ? single / 2 : alignment switch
        {
            LayoutFontAlignment.Top => single,
            LayoutFontAlignment.Center => single / 2,
            LayoutFontAlignment.Bottom => normalized ? descent / 2 : 0,
            _ => descent,
        };
        return normalized
            ? Place(box, single, below, profile.BaselineFraction)
            : new LineMetrics(box, box - below, single, box, single - below, below);

        void Add(LineSegmentMetrics segment, double at)
        {
            if (isStacked)
            {
                double half = (segment.AscentPt + segment.DescentPt) * at / segment.SizePt * profile.StackedCellHeight / 2;
                ascent = Math.Max(ascent, half);
                descent = Math.Max(descent, half);
                return;
            }

            double scale = normalized ? profile.SingleLineHeight * at / (segment.AscentPt + segment.DescentPt) : at / segment.SizePt;
            size = Math.Max(size, at);
            double leading = profile.LineMetrics == LineMetricsModel.FontHeightAndLeading ? segment.LeadingPt : 0;
            ascent = Math.Max(ascent, (segment.AscentPt + leading) * scale);
            descent = Math.Max(descent, segment.DescentPt * scale);
        }
    }

    /// <summary>Gets how far the baseline of a segment is below <see cref="BaselinePt"/>.</summary>
    /// <param name="segment">The segment.</param>
    /// <param name="alignment">The <c>fontAlgn</c> of the paragraph.</param>
    /// <param name="profile">The compatibility profile.</param>
    internal static double GetBaselineOffset(LineSegmentMetrics segment, LayoutFontAlignment alignment, LayoutCompatibility profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return alignment switch
        {
            LayoutFontAlignment.Top => segment.AscentPt,
            LayoutFontAlignment.Center => (segment.AscentPt - segment.DescentPt) / 2,

            // PowerPoint aligns the middles of the descents, not the bottoms.
            LayoutFontAlignment.Bottom => profile.LineMetrics == LineMetricsModel.NormalizedFontHeight ? -segment.DescentPt / 2 : -segment.DescentPt,
            _ => 0,
        };
    }

    /// <summary>
    /// Gets how far an item moves down so that the roman baseline that the <c>BASE</c> table of its face gives for its script is on the baseline
    /// of the line; 0 without a table, and in the PowerPoint profile, because PowerPoint does not read the table.
    /// </summary>
    internal static double GetScriptBaselineOffset(LayoutItem item, float fontScale, LayoutCompatibility profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.UseBaseTable || item.Kind != LayoutItemKind.Text || item.Face is not { } face)
        {
            return 0;
        }

        if (face.Base?.HorizontalAxis is not { } axis)
        {
            return 0;
        }

        Span<uint> scripts = stackalloc uint[ScriptTag.MaxOpenTypeTags];
        int count = ScriptTag.FromScript(item.Script).CopyOpenTypeTags(scripts);
        foreach (uint script in scripts[..count])
        {
            if (axis.FindScript(script, useDefault: false) is not null)
            {
                return GetRoman(axis, script);
            }
        }

        return GetRoman(axis, BaseTag.DefaultScript);

        double GetRoman(BaseAxis table, uint script)
        {
            return table.TryGetBaseline(script, BaseTag.Roman, out BaseCoordinate coordinate) ? (double)coordinate.Coordinate * item.GetEmSize(fontScale) / face.UnitsPerEm : 0;
        }
    }

    /// <summary>
    /// Places the text in a line box like PowerPoint: a fixed part of the box is above the baseline. A box of at most the single height keeps
    /// the descent inside when the text above allows it, a larger box only while a quarter of it is less than the descent.
    /// </summary>
    private static LineMetrics Place(double box, double single, double below, double fraction)
    {
        double rest = 1 - fraction;
        double baseline = (box * fraction) - Math.Max(0, below - (single * rest));
        if (box <= single || box * rest < below)
        {
            baseline = Math.Max(baseline, box - below);
        }

        return new LineMetrics(box, baseline, single, baseline + below, single - below, below);
    }
}

#pragma warning restore PSR003
