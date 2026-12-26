// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>How a line is widened.</summary>
/// <param name="ExtraPt">The space after each cluster of the content in text order, or <see langword="null"/> when the line keeps its width.</param>
/// <param name="TotalPt">The sum of the space.</param>
/// <param name="IsCentered">Whether the line has no gap to open and stands in the middle instead.</param>
internal readonly record struct Justification(double[]? ExtraPt, double TotalPt, bool IsCentered = false)
{
    internal static Justification None => default;
}

/// <summary>
/// Widens lines to the available width (chapter 12 section 6.11.8, FR-LYT-203). In the PowerPoint profile spaces first grow to half an em, and
/// what is left is shared by all gaps that the alignment opens. With high quality the letters take a part first (<see cref="HighQualityJustifier"/>).
/// </summary>
internal static class Justifier
{
    private const char NoBreakSpace = '\u00A0';
    private const double Tolerance = 0.001;

    private enum TextClass
    {
        Other,
        Space,
        Ideograph,
        Complex,
        Arabic,
    }

    /// <summary>Computes the space that an alignment adds to a line.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="line">One of its lines.</param>
    /// <param name="profile">The compatibility profile.</param>
    /// <param name="isHighQuality">Whether the letters take a part of the space (FR-LYT-204).</param>
    internal static Justification Justify(BrokenParagraph paragraph, BrokenLine line, LayoutCompatibility profile, bool isHighQuality = false)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(profile);
        LayoutAlignment alignment = paragraph.Paragraph.Source.Style.Alignment;
        if (line.Hyphen?.Item is not null || !IsJustified(alignment, line, profile))
        {
            return Justification.None;
        }

        int first = line.FirstCluster;
        int last = line.ContentEndCluster - 1;
        double hanging = line.OverhangPt > 0 && last > first ? paragraph.Clusters[last].AdvancePt : 0;
        double extra = line.Area.WidthPt - (line.WidthPt - hanging);
        if (last < first || extra <= Tolerance)
        {
            return Justification.None;
        }

        // The text before the last tab stays at its stops.
        int start = line.Tabs.Count > 0 ? line.Tabs[^1].ClusterIndex + 1 : first;
        var classes = new TextClass[last - first + 1];
        bool complex = false;
        bool arabic = false;
        bool ideographs = false;
        for (int i = 0; i < classes.Length; i++)
        {
            classes[i] = Classify(paragraph, paragraph.Clusters[first + i]);
            complex |= classes[i] == TextClass.Complex;
            arabic |= classes[i] == TextClass.Arabic;
            ideographs |= classes[i] == TextClass.Ideograph;
        }

        double[] spaces = new double[classes.Length];
        int gaps = 0;
        bool spread = alignment == LayoutAlignment.ThaiDistributed && complex;
        double wanted = 0;
        double spaceWidth = 0;
        for (int i = start - first; i < classes.Length - 1; i++)
        {
            if (!IsGap(alignment, classes[i], classes[i + 1], complex && !arabic, profile))
            {
                spaces[i] = double.NaN;
                continue;
            }

            gaps++;
            if (classes[i] == TextClass.Space && !spread)
            {
                LayoutCluster cluster = paragraph.Clusters[first + i];
                double em = paragraph.Paragraph.Items[cluster.ItemIndex].GetEmSize(paragraph.FontScale);
                spaces[i] = Math.Max(0, (em * profile.JustifySpaceFill) - cluster.AdvancePt);
                wanted += spaces[i];
                spaceWidth += cluster.AdvancePt;
            }
        }

        if (gaps == 0)
        {
            return new Justification(null, 0, alignment == LayoutAlignment.Distributed && line.Reason == LineEndReason.ParagraphEnd);
        }

        // Where the alignment opens gaps between characters, the space is spread already.
        double[]? letters = null;
        double open = extra;
        if (isHighQuality && alignment != LayoutAlignment.Distributed && !spread && !ideographs)
        {
            letters = new double[classes.Length];
            open -= HighQualityJustifier.Take(paragraph, start, last + 1, extra - (spaceWidth * HighQualityJustifier.SpaceStretch), letters.AsSpan(start - first));
        }

        double part = wanted > open ? open / wanted : 1;
        double share = Math.Max(0, open - wanted) / gaps;
        for (int i = 0; i < spaces.Length; i++)
        {
            spaces[i] = i < start - first || i == spaces.Length - 1 || double.IsNaN(spaces[i]) ? 0 : (spaces[i] * part) + share;
            if (letters is not null)
            {
                spaces[i] += letters[i];
            }
        }

        return new Justification(spaces, extra);
    }

    private static bool IsJustified(LayoutAlignment alignment, BrokenLine line, LayoutCompatibility profile)
    {
        return alignment switch
        {
            LayoutAlignment.Distributed => true,
            LayoutAlignment.Justify or LayoutAlignment.JustifyLow or LayoutAlignment.ThaiDistributed => line.Reason switch
            {
                LineEndReason.ParagraphEnd => line.OverhangPt > 0 && profile.JustifyLastLineWithHangingPunctuation,
                LineEndReason.LineBreak => profile.JustifyLinesBeforeBreaks,
                _ => true,
            },
            _ => false,
        };
    }

    /// <summary>Tells whether an alignment opens the gap between two clusters.</summary>
    private static bool IsGap(LayoutAlignment alignment, TextClass before, TextClass after, bool complexLine, LayoutCompatibility profile)
    {
        bool space = before == TextClass.Space;
        switch (alignment)
        {
            case LayoutAlignment.Distributed:
                return space || profile.DistributeComplexScripts || before is not (TextClass.Complex or TextClass.Arabic);
            case LayoutAlignment.ThaiDistributed:
                return space || before == TextClass.Complex || (after == TextClass.Complex && before != TextClass.Arabic);
            case LayoutAlignment.JustifyLow when !profile.JustifyLowLikeJustify:
                return space && !complexLine;
            default:
                return space || before == TextClass.Ideograph || after == TextClass.Ideograph;
        }
    }

    /// <summary>Tells whether a cluster is text that no alignment but <see cref="LayoutAlignment.Distributed"/> spreads.</summary>
    internal static bool IsPlainText(BrokenParagraph paragraph, LayoutCluster cluster)
    {
        return cluster.Kind == LayoutClusterKind.Text && Classify(paragraph, cluster) == TextClass.Other;
    }

    private static TextClass Classify(BrokenParagraph paragraph, LayoutCluster cluster)
    {
        if (cluster.Length == 0 || cluster.Kind is LayoutClusterKind.Object or LayoutClusterKind.Tab or LayoutClusterKind.Break)
        {
            return TextClass.Other;
        }

        int codePoint = GraphemeEnumerator.Decode(paragraph.Paragraph.Text, cluster.Start, out _);
        if (LineBreakOpportunities.IsEastAsian(codePoint))
        {
            return TextClass.Ideograph;
        }

        if (cluster.Kind == LayoutClusterKind.Space || codePoint == NoBreakSpace)
        {
            return TextClass.Space;
        }

        LayoutItem item = paragraph.Paragraph.Items[cluster.ItemIndex];
        return item.Script switch
        {
            // Scripts whose letters join; PowerPoint stretches the joins, which needs kashida glyphs.
            UnicodeScript.Arabic or UnicodeScript.Syriac => TextClass.Arabic,
            _ => item.Slot == FontSlot.ComplexScript ? TextClass.Complex : TextClass.Other,
        };
    }
}
#pragma warning restore PSR003
