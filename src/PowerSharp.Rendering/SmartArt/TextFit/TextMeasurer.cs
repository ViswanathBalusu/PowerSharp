// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.SmartArt.TextFit;

/// <summary>
/// Measures the text of shapes: the part of text fitting that the sizes of a layout need (spec 18 section 6.7, FR-SMA-191).
/// </summary>
internal sealed class TextMeasurer(Func<IFontProvider> fonts, ConstraintSolver solver, CancellationToken cancellationToken)
{
    // What PowerPoint lays out on slides has lines of 1.2 times the font size (spec 12 section 6.11.2); in its diagrams lines are as high as the font says.
    private const double SlideLineHeight = 1.2;

    // Rounding to whole EMU must not decide whether a line fits.
    private const float TolerancePt = 0.05f;

    private const float Unlimited = 1_000_000;

    private readonly Dictionary<LayoutItem, IReadOnlyList<ShownParagraph>> _paragraphs = [];
    private readonly Dictionary<(int Item, float Width, float Primary, float Secondary), (float Height, bool Broken)> _measured = [];

    // What is known about a text of one size, by width, for texts whose lines are all alike.
    private readonly Dictionary<(int Item, float Primary, float Secondary), SortedList<float, KnownWidth>> _widths = [];

    /// <summary>Gets the paragraphs that an item shows.</summary>
    internal IReadOnlyList<ShownParagraph> GetParagraphs(LayoutItem item)
    {
        if (!_paragraphs.TryGetValue(item, out IReadOnlyList<ShownParagraph>? paragraphs))
        {
            _paragraphs.Add(item, paragraphs = ChildTextComposer.Compose(item));
        }

        return paragraphs;
    }

    /// <summary>Whether the item shows any text.</summary>
    internal bool HasText(LayoutItem item)
    {
        return GetParagraphs(item).Any(static paragraph => paragraph.Source.Inlines.Count > 0);
    }

    /// <summary>Gets how much too high the text is, in points: 0 or the negative rest of the height when it fits, and infinity when a word is broken or there is no width.</summary>
    /// <param name="item">The item.</param>
    /// <param name="width">The width of its box in millimeters.</param>
    /// <param name="height">The height of its box.</param>
    /// <param name="adjustments">The adjustments of the geometry that the layout decided.</param>
    internal double GetOverflow(LayoutItem item, double width, double height, IReadOnlyList<double>? adjustments = null)
    {
        if (!HasText(item))
        {
            return 0;
        }

        double rotation = item.Instance.Shape?.Rotation.Degrees ?? 0;
        (width, height) = ShapeTurn.Fit(width, height, rotation);
        RectangleF rectangle = GetRectangle(OutputGeometry.Get(item, adjustments), LayoutUnits.ToLength(width), LayoutUnits.ToLength(height));
        TextMargins margins = GetMargins(item);
        (float across, float down) = Math.Abs(TextAlgorithm.GetTurn(item, rotation)) == 90 ? (rectangle.Height, rectangle.Width) : (rectangle.Width, rectangle.Height);
        across -= margins.Left + margins.Right;
        down -= margins.Top + margins.Bottom;
        (float available, float room) = TextAlgorithm.IsVertical(item) ? (down, across) : (across, down);
        if (available <= 0)
        {
            return double.PositiveInfinity;
        }

        (float needed, bool broken) = Measure(
            item, available, (float)solver.Get(item, ConstraintType.PrimaryFontSize), (float)solver.Get(item, ConstraintType.SecondaryFontSize));
        float excess = needed - room;
        return broken ? double.PositiveInfinity : excess > TolerancePt ? excess : Math.Min(excess, 0);
    }

    /// <summary>Gets the text rectangle of a geometry in points.</summary>
    internal RectangleF GetRectangle(ShapeGeometry? geometry, Length width, Length height)
    {
        return TextRectangleProvider.Get(geometry, width, height, cancellationToken: cancellationToken);
    }

    /// <summary>Gets the font sizes that the constraints give an item, for paragraphs without and with a bullet.</summary>
    internal (double Primary, double Secondary) GetSizes(LayoutItem item)
    {
        return (solver.Get(item, ConstraintType.PrimaryFontSize), solver.Get(item, ConstraintType.SecondaryFontSize));
    }

    /// <summary>Gets the margins of an item.</summary>
    internal TextMargins GetMargins(LayoutItem item)
    {
        return new TextMargins(Margin(item, ConstraintType.LeftMargin), Margin(item, ConstraintType.TopMargin), Margin(item, ConstraintType.RightMargin), Margin(item, ConstraintType.BottomMargin));
    }
    private float Margin(LayoutItem item, ConstraintType type)
    {
        return (float)Math.Max(0, solver.Get(item, type));
    }

    /// <summary>Gets the height of the text of an item in lines of a width, and whether a word had to be broken; the height says nothing then.</summary>
    /// <remarks>
    /// The search for a scale asks for the same text in many widths. In wider lines a text never needs more of them, and no word is broken that is whole in narrower ones. So a width between two that give the same height
    /// gives it too, and so does one above a width in which every paragraph has one line; and below a width that breaks a word, one is broken.
    /// </remarks>
    internal (float Height, bool Broken) Measure(LayoutItem item, float width, float primary, float secondary)
    {
        width = MathF.Round(width, 2);
        if (_measured.TryGetValue((item.Index, width, primary, secondary), out (float Height, bool Broken) known))
        {
            return known;
        }

        bool keepsSizes = item.Custom?.CustomText == true;
        IReadOnlyList<ShownParagraph> shown = GetParagraphs(item);
        SortedList<float, KnownWidth>? widths = null;
        if (!keepsSizes && shown.All(static paragraph => paragraph.Source.Inlines.Count <= 1))
        {
            if (!_widths.TryGetValue((item.Index, primary, secondary), out widths))
            {
                _widths.Add((item.Index, primary, secondary), widths = []);
            }

            if (FindBetween(widths, width) is { } same)
            {
                return same;
            }
        }

        bool hasBullets = shown.Any(static paragraph => paragraph.HasBullet);
        LayoutParagraph[] paragraphs = [.. shown.Select(paragraph => Format(item, paragraph, hasBullets, paragraph.HasBullet ? secondary : primary, keepsSizes))];
        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(width, Unlimited),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 },
            Paragraphs = paragraphs,
        };
        TextLayout layout = TextLayoutEngine.Layout(input, fonts(), cancellationToken: cancellationToken);
        (float, bool) result = (layout.ContentBounds.Height, layout.Lines.Any(static line => line.EndReason == LineEndReason.Emergency));
        _measured.Add((item.Index, width, primary, secondary), result);
        widths?.Add(width, new KnownWidth(result.Item1, result.Item2, layout.Lines.Count <= shown.Count));
        return result;
    }

    private static (float Height, bool Broken)? FindBetween(SortedList<float, KnownWidth> widths, float width)
    {
        int next = 0;
        while (next < widths.Count && widths.GetKeyAtIndex(next) < width)
        {
            next++;
        }

        if (next < widths.Count && widths.GetValueAtIndex(next) is { Broken: true } wider)
        {
            return (wider.Height, true);
        }

        if (next > 0 && widths.GetValueAtIndex(next - 1) is { Broken: false } narrower
            && (narrower.IsShortest || (next < widths.Count && widths.GetValueAtIndex(next).Height == narrower.Height)))
        {
            return (narrower.Height, false);
        }

        return null;
    }

    private LayoutParagraph Format(LayoutItem item, ShownParagraph paragraph, bool hasBullets, float size, bool keepsSizes)
    {
        LayoutParagraph source = paragraph.Source;
        LayoutRunStyle end = Resize(source.EndStyle);
        double lineHeight = GetLineHeight(source.Inlines.Count > 0 ? source.Inlines[0].Style : end) / SlideLineHeight;
        LayoutParagraphStyle style = TextAlgorithm.GetStyle(item, paragraph, hasBullets, size);
        return source with
        {
            Style = style with
            {
                LineSpacing = new LayoutSpacing(IsPoints: false, (float)(style.LineSpacing.Value * lineHeight)),
                SpaceAfter = new LayoutSpacing(IsPoints: false, (float)(style.SpaceAfter.Value * lineHeight)),
            },
            Inlines = [.. source.Inlines.Select(inline => inline with { Style = Resize(inline.Style) })],
            EndStyle = end,
            Bullet = paragraph.HasBullet ? new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "\u2022", LogicalText = "\u2022", Style = end } : null,
        };

        LayoutRunStyle Resize(LayoutRunStyle style)
        {
            return keepsSizes ? style : style with { SizePt = size };
        }
    }

    // The height of a line as a part of the font size.
    private double GetLineHeight(LayoutRunStyle style)
    {
        FontMetrics? metrics = fonts().Resolve(new FontRequest(style.Fonts.Latin.Typeface, style.Bold, style.Italic)).Face?.Metrics;
        double height = metrics is { UnitsPerEm: > 0 } ? (metrics.Ascender + Math.Abs((double)metrics.Descender) + metrics.LineGap) / metrics.UnitsPerEm : 0;
        return height is > 0.5 and < 5 ? height : SlideLineHeight;
    }

    /// <summary>What a text needs in lines of one width.</summary>
    /// <param name="Height">The height.</param>
    /// <param name="Broken">Whether a word had to be broken.</param>
    /// <param name="IsShortest">Whether every paragraph has one line only.</param>
    private readonly record struct KnownWidth(float Height, bool Broken, bool IsShortest);
}
