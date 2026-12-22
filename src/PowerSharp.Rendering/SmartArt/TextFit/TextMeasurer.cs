// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.SmartArt.TextFit;

/// <summary>A paragraph that a shape shows.</summary>
/// <param name="Source">The paragraph as the text layout sees it.</param>
/// <param name="Point">The data point it comes from.</param>
/// <param name="Index">Its index in the text of the point.</param>
/// <param name="Level">The level in the drawing, from 0.</param>
/// <param name="HasBullet">Whether it has a bullet and the secondary font size.</param>
internal sealed record ShownParagraph(LayoutParagraph Source, SmartArtPoint Point, int Index, int Level, bool HasBullet);

/// <summary>
/// Measures the text of shapes: the part of text fitting that the sizes of a layout need (spec 18 section 6.7, FR-SMA-191). Vertical and turned text are measured
/// as horizontal text.
/// </summary>
internal sealed class TextMeasurer(Func<IFontProvider> fonts, ConstraintSolver solver, CancellationToken cancellationToken)
{
    /// <summary>The line spacing of the text of a diagram, as a fraction.</summary>
    internal const double LineSpacing = 0.9;

    // What PowerPoint lays out on slides has lines of 1.2 times the font size (spec 12 section 6.11.2); in its diagrams lines are as high as the font says.
    private const double SlideLineHeight = 1.2;

    // Rounding to whole EMU must not decide whether a line fits.
    private const float TolerancePt = 0.05f;

    private const float Unlimited = 1_000_000;

    private readonly Dictionary<LayoutItem, IReadOnlyList<ShownParagraph>> _paragraphs = [];
    private readonly Dictionary<(int Item, float Width, float Primary, float Secondary), (float Height, bool Broken)> _measured = [];

    /// <summary>Gets the paragraphs that an item shows; none for an item without the text algorithm.</summary>
    internal IReadOnlyList<ShownParagraph> GetParagraphs(LayoutItem item)
    {
        if (!_paragraphs.TryGetValue(item, out IReadOnlyList<ShownParagraph>? paragraphs))
        {
            _paragraphs.Add(item, paragraphs = Build(item));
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

        (width, height) = ShapeTurn.Fit(width, height, item.Instance.Shape?.Rotation.Degrees ?? 0);
        ShapeGeometry? geometry = OutputGeometry.Get(item, adjustments);
        RectangleF rectangle = TextRectangleProvider.Get(geometry, LayoutUnits.ToLength(width), LayoutUnits.ToLength(height), cancellationToken: cancellationToken);
        float left = Margin(item, ConstraintType.LeftMargin);
        float right = Margin(item, ConstraintType.RightMargin);
        float available = rectangle.Width - left - right;
        if (available <= 0)
        {
            return double.PositiveInfinity;
        }

        (float needed, bool broken) = Measure(
            item, available, (float)solver.Get(item, ConstraintType.PrimaryFontSize), (float)solver.Get(item, ConstraintType.SecondaryFontSize));
        float excess = needed + Margin(item, ConstraintType.TopMargin) + Margin(item, ConstraintType.BottomMargin) - rectangle.Height;
        return broken ? double.PositiveInfinity : excess > TolerancePt ? excess : Math.Min(excess, 0);
    }

    /// <summary>Gets a margin in points.</summary>
    internal float Margin(LayoutItem item, ConstraintType type)
    {
        return (float)Math.Max(0, solver.Get(item, type));
    }

    /// <summary>Gets the indent of a bulleted level: a multiple of 4.5 pt that grows with the font size, as PowerPoint writes it.</summary>
    internal static float GetIndent(double sizePt)
    {
        return 4.5f * (sizePt < 12 ? 1 : sizePt < 16 ? 2 : sizePt < 20 ? 3 : sizePt < 28 ? 4 : 5);
    }

    /// <summary>Gets the space after a paragraph as a fraction of its lines.</summary>
    internal static double GetSpaceAfter(LayoutItem item, bool hasBullet)
    {
        double percent = hasBullet
            ? item.Parameters.GetDouble(ParameterId.LineSpacingAfterChildParagraph, 15)
            : item.Parameters.GetDouble(ParameterId.LineSpacingAfterParentParagraph, 35);
        return double.IsFinite(percent) ? Math.Clamp(percent, 0, 1000) / 100 : 0;
    }

    private (float Height, bool Broken) Measure(LayoutItem item, float width, float primary, float secondary)
    {
        width = MathF.Round(width, 2);
        if (_measured.TryGetValue((item.Index, width, primary, secondary), out (float Height, bool Broken) known))
        {
            return known;
        }

        bool keepsSizes = item.Custom?.CustomText == true;
        LayoutParagraph[] paragraphs = [.. GetParagraphs(item).Select(paragraph => Format(item, paragraph, paragraph.HasBullet ? secondary : primary, keepsSizes))];
        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(width, Unlimited),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 },
            Paragraphs = paragraphs,
        };
        TextLayout layout = TextLayoutEngine.Layout(input, fonts(), cancellationToken: cancellationToken);
        (float, bool) result = (layout.ContentBounds.Height, layout.Lines.Any(static line => line.EndReason == LineEndReason.Emergency));
        _measured.Add((item.Index, width, primary, secondary), result);
        return result;
    }

    private LayoutParagraph Format(LayoutItem item, ShownParagraph paragraph, float size, bool keepsSizes)
    {
        float indent = paragraph.HasBullet ? GetIndent(size) : 0;
        LayoutParagraph source = paragraph.Source;
        LayoutRunStyle end = Resize(source.EndStyle);
        double lineHeight = GetLineHeight(source.Inlines.Count > 0 ? source.Inlines[0].Style : end) / SlideLineHeight;
        return source with
        {
            Style = new LayoutParagraphStyle
            {
                Level = paragraph.Level,
                MarginLeftPt = indent * paragraph.Level,
                IndentPt = -indent,
                LineSpacing = new LayoutSpacing(IsPoints: false, (float)(LineSpacing * lineHeight)),
                SpaceAfter = new LayoutSpacing(IsPoints: false, (float)(GetSpaceAfter(item, paragraph.HasBullet) * lineHeight)),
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

    private static List<ShownParagraph> Build(LayoutItem item)
    {
        if (item.Algorithm != AlgorithmType.Text || item.Instance.PresentationOf.Count == 0)
        {
            return [];
        }

        IReadOnlyList<SmartArtPoint> points = item.Instance.PresentationOf;
        int[] depths = [.. points.Select(DepthOf)];
        int top = depths.Min();
        int firstBullet = Math.Max(1, item.Parameters.GetInteger(ParameterId.StartBulletLevel, 2));
        var builder = new TextLayoutInputBuilder();
        var paragraphs = new List<ShownParagraph>();
        for (int i = 0; i < points.Count; i++)
        {
            // Level 1 is the first that the shape shows. A shape whose first level has bullets starts at the second level of the text.
            int level = depths[i] - top;
            bool hasBullet = level + 1 >= firstBullet;
            int shown = Math.Min(8, level + (firstBullet == 1 ? 1 : 0));
            IReadOnlyList<LayoutParagraph> source = builder.Build(points[i].TextOrEmpty, new SizeF(1000, 1000)).Paragraphs;
            for (int j = 0; j < source.Count; j++)
            {
                paragraphs.Add(new ShownParagraph(source[j], points[i], j, shown, hasBullet));
            }
        }

        return paragraphs;

        static int DepthOf(SmartArtPoint point)
        {
            int depth = 0;
            for (SmartArtNode? node = point.IsNode ? point.Node.ParentNode : null; node is not null; node = node.ParentNode)
            {
                depth++;
            }

            return depth;
        }
    }
}
