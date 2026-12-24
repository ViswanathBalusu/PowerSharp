// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL3811 (spec 38 section 7, T38.04.04, WCAG 1.3.2): the order in which a screen reader goes through the shapes of a slide differs from
/// the order in which a sighted reader goes through them. <see cref="All"/> is what the core lint module registers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading order</b> is the order of the shape tree: z-order from the back to the front, and the shapes of a group right after the group
/// (<c>ShapeTree.Descendants</c>), which is how a screen reader goes through a slide. The groups themselves are containers and take no part;
/// their shapes do, at their position on the slide (<see cref="Shape.GetSlideBounds"/>, which applies the transforms of every group around
/// the shape).
/// </para>
/// <para>
/// <b>Visual order</b> is that of <see cref="VisualReadingOrder"/>: the title placeholder comes first wherever it is (FR-ENH-221), as in the
/// layout Picture with Caption, whose picture is left of the title; the shapes are grouped into rows, the rows go from top to bottom, and the
/// shapes of a row go from left to right, or from right to left when the presentation is right to left (<c>p:presentation@rtl</c>,
/// <see cref="PresentationSettings.EffectiveRightToLeft"/>). The deck setting is the only direction the rule looks at: it does not guess
/// the direction of a slide from its text.
/// </para>
/// <para>
/// <b>What takes part.</b> A shape is left out when a reader would not meet it in sequence: a hidden shape or a shape inside a hidden group,
/// a decorative shape (<see cref="Shape.IsDecorative"/>), a connector, ink and ink actions (strokes are drawn in the order of the pen), a
/// shape without an area (a width or height of 0, which includes a placeholder that has no frame of its own yet), a date, footer, slide
/// number or header placeholder, an empty placeholder, and an auto shape or text box that holds no text and has no alternative text. Every
/// other shape takes part: text, pictures, tables, charts, SmartArt, media and the rest. A shape whose kind cannot hold a text body in the
/// model yet (auto shapes, until the text chapter hooks them up) has a text state that is unknown, so it takes part; once it can hold text,
/// an empty one is left out. Text counts as in PSL3801 to PSL3803: a character other than white space and the zero-width characters
/// U+200B, U+2060 and U+FEFF in a run or in the cached text of a field, or a math or preserved item.
/// </para>
/// <para>
/// <b>The measure</b> is the share of misordered pairs, as Kendall's tau distance: of all pairs of shapes that are not in the same visual
/// place, the percentage whose order of reading differs from their visual order. Shapes with the same row and the same rectangle are in
/// the same visual place, and a pair of them is neither right nor wrong. The measure is 0 when reading follows the picture and 100 when it
/// is exactly reversed, and it is a pure function of the rectangles and the order in the tree. It is counted in O(n log n) with a Fenwick
/// tree, so a slide of thousands of shapes costs milliseconds. The rule reports when the measure is more than
/// <c>maxMisorderedPercent</c> (default 10; the spec gives no default): a single title read last on a slide of fewer than 20 shapes is
/// reported, and one swap of neighbours is not on a slide of 5 or more shapes. Columns read one after the other (two columns of three
/// shapes each, read column by column, are 20%) are reported too, because the visual order goes row by row; raise the threshold for a
/// deck that is meant to be read by column.
/// </para>
/// <para>
/// <b>Suggested order:</b> the value <c>suggestedOrder</c> lists the IDs of the shapes that take part in the visual order, separated by
/// spaces, cut after 64 characters with an ellipsis as every text value is (FR-DIA-007). No operation is suggested: the one that moves shapes
/// in the z-order is <c>setZOrder</c> with <c>moveTo</c> (T09.14.03, chapter 09), and it does not exist yet. The task that adds it adds the
/// suggestion here (the rule is not in the list of FR-AIX-052).
/// </para>
/// </remarks>
internal sealed class ReadingOrderRule : ILintRule
{
    /// <summary>The name of the threshold for the share of misordered pairs, in percent.</summary>
    internal const string MaxMisorderedPercent = "maxMisorderedPercent";

    /// <summary>The name of the threshold for the vertical overlap that puts shapes into one row, in percent.</summary>
    internal const string RowOverlapPercent = "rowOverlapPercent";

    /// <summary>The default of <see cref="MaxMisorderedPercent"/>.</summary>
    internal const double DefaultMaxMisorderedPercent = 10;

    /// <summary>The default of <see cref="RowOverlapPercent"/>.</summary>
    internal const double DefaultRowOverlapPercent = 50;

    private const int CancellationInterval = 1024;

    private static readonly LintRuleDescriptor s_descriptor = new(
        "PSL3811",
        LintRuleTarget.Slide,
        [
            new LintThreshold(
                MaxMisorderedPercent,
                DefaultMaxMisorderedPercent,
                0,
                100,
                "The largest share of pairs of shapes, in percent, whose reading order differs from their visual order, that is not reported."),
            new LintThreshold(
                RowOverlapPercent,
                DefaultRowOverlapPercent,
                1,
                100,
                "How much of the smaller of two shapes must lie within the vertical extent of the first shape of a row, in percent, for the two to be in one row."),
        ]);

    private ReadingOrderRule()
    {
    }

    /// <summary>Gets the rules of this file.</summary>
    internal static ILintRule[] All { get; } = [new ReadingOrderRule()];

    /// <inheritdoc/>
    public LintRuleDescriptor Descriptor => s_descriptor;

    /// <inheritdoc/>
    public void Check(LintContext context)
    {
        Slide slide = context.Slide;
        var target = ElementRef.Of(slide);
        if (!context.IsInScope(target))
        {
            return;
        }

        List<Shape> shapes = [];
        List<ReadingBox> boxes = [];
        Collect(slide, shapes, boxes, context.CancellationToken);
        if (shapes.Count < 2)
        {
            return;
        }

        bool rightToLeft = context.Presentation.Settings.EffectiveRightToLeft;
        int title = shapes.FindIndex(IsTitle);
        var order = VisualReadingOrder.Arrange(boxes.ToArray(), rightToLeft, context.GetThreshold(RowOverlapPercent), context.CancellationToken, title);
        (long misordered, long comparable) = order.CountMisorderedPairs(context.CancellationToken);
        if (comparable == 0)
        {
            return;
        }

        double percent = 100.0 * misordered / comparable;
        if (!(percent > context.GetThreshold(MaxMisorderedPercent)))
        {
            return;
        }

        context.Report(
            target,
            "Read in the order of the shape tree, {misorderedPairs} of {comparablePairs} pairs of the {shapes} shapes are out of visual order ({misorderedPercent}%, limit {maxMisorderedPercent}%). "
            + "Visual order is " + (title < 0 ? "" : "the title, then ") + "rows from top to bottom, each from {direction}. Suggested reading order, as shape IDs: {suggestedOrder}.",
            [
                new LintValue("shapes", shapes.Count),
                new LintValue("comparablePairs", comparable),
                new LintValue("misorderedPairs", misordered),
                new LintValue("misorderedPercent", Math.Round(percent, 2, MidpointRounding.AwayFromZero)),
                new LintValue("direction", rightToLeft ? "right to left" : "left to right"),
                new LintValue("suggestedOrder", SuggestedOrder(shapes, order.Sequence)),
            ]);
    }

    /// <summary>Whether a shape is the title placeholder, which is read first.</summary>
    internal static bool IsTitle(Shape shape)
    {
        return shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.CenteredTitle };
    }

    private static string SuggestedOrder(List<Shape> shapes, int[] sequence)
    {
        // A text value is cut after 64 characters anyway: stop once more than that is written, so that a slide of thousands of shapes does not
        // build a long string only to throw most of it away.
        var builder = new StringBuilder();
        foreach (int index in sequence)
        {
            if (builder.Length > MessageText.MaxValueLength)
            {
                break;
            }

            if (builder.Length > 0)
            {
                _ = builder.Append(' ');
            }

            _ = builder.Append(shapes[index].Id.ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static void Collect(Slide slide, List<Shape> shapes, List<ReadingBox> boxes, CancellationToken cancellationToken)
    {
        // A group comes before its shapes, so a hidden group is known when its shapes are met.
        var hiddenGroups = new HashSet<GroupShape>(ReferenceEqualityComparer.Instance);
        int count = 0;
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            if (++count % CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            bool hidden = shape.IsHidden || (shape.ParentGroup is { } parent && hiddenGroups.Contains(parent));
            if (shape is GroupShape group)
            {
                if (hidden)
                {
                    _ = hiddenGroups.Add(group);
                }

                continue;
            }

            if (hidden || !TakesPart(shape))
            {
                continue;
            }

            Rect2D bounds = shape.GetSlideBounds();
            if (bounds.IsEmpty)
            {
                continue;
            }

            shapes.Add(shape);
            boxes.Add(new ReadingBox(bounds.Left.Emu, bounds.Top.Emu, bounds.Right.Emu, bounds.Bottom.Emu));
        }
    }

    private static bool TakesPart(Shape shape)
    {
        if (shape.IsDecorative || shape.Kind is ShapeKind.Connector or ShapeKind.Ink or ShapeKind.InkActions or ShapeKind.Group)
        {
            return false;
        }

        if (shape.Placeholder is { Type: PlaceholderType.DateTime or PlaceholderType.SlideNumber or PlaceholderType.Footer or PlaceholderType.Header })
        {
            return false;
        }

        // Only a shape that can hold a text body tells whether it holds text; see the remarks.
        if (shape is not ITextBodyOwner owner || HasText(owner.TextBody))
        {
            return true;
        }

        if (shape.Placeholder is not null)
        {
            return false;
        }

        return shape.Kind is not (ShapeKind.AutoShape or ShapeKind.TextBox)
            || !string.IsNullOrWhiteSpace(shape.AltText)
            || !string.IsNullOrWhiteSpace(shape.AltTextTitle);
    }

    private static bool HasText(TextBody? body)
    {
        if (body is null)
        {
            return false;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run run when HasVisibleCharacter(run.Text):
                    case TextField field when HasVisibleCharacter(field.CachedText):
                    case MathItem:
                    case PreservedInline:
                        return true;
                    default:
                        break;
                }
            }
        }

        return false;
    }

    private static bool HasVisibleCharacter(string text)
    {
        foreach (char c in text)
        {
            if (!(char.IsWhiteSpace(c) || c is '\u200B' or '\u2060' or '\uFEFF'))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>An upright rectangle on the slide in EMU, with <c>Left &lt; Right</c> and <c>Top &lt; Bottom</c>: what the visual order sees of a shape.</summary>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Right">The right edge.</param>
/// <param name="Bottom">The bottom edge.</param>
internal readonly record struct ReadingBox(long Left, long Top, long Right, long Bottom)
{
    /// <summary>Gets the width, which is positive.</summary>
    internal long Width => Right - Left;

    /// <summary>Gets the height, which is positive.</summary>
    internal long Height => Bottom - Top;
}

/// <summary>
/// The visual reading order of the rectangles of a slide: rows from top to bottom, and within a row from left to right, or from right to
/// left (spec 40 section 6, FR-ENH-221 and FR-SCN-408 describe the same order for the fix and for tagged output). It is a total order that
/// depends on the rectangles only, never on the order in which they are given, except among identical rectangles, which are not told apart.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rows.</b> A comparison with a tolerance is not transitive, so it is never used as the comparer of a sort. The rectangles are first
/// sorted by the total order (top, left, height, width), and then swept once: the first rectangle starts a row and is its <i>anchor</i>; the
/// next rectangle belongs to the row when its vertical extent overlaps that of the anchor by more than 0 and by at least
/// <c>rowOverlapPercent</c> of the smaller of the two heights (spec 40: 50%); otherwise it starts the next row and becomes its anchor. A
/// row is therefore decided by its first, top-most shape, and a tall shape next to a column of short ones joins the first of them, and
/// the others join it too when their extent lies within the tall one's.
/// </para>
/// <para>
/// <b>Within a row</b> the shapes are sorted by the left edge (for right to left, by the right edge, largest first), then by top, height
/// and width. Two rectangles that are equal in the row and in all four edges are in the same <i>visual place</i>: they share a rank and
/// <see cref="CountMisorderedPairs"/> does not count the pair. Their order in <see cref="Sequence"/> is the order in which they were given.
/// </para>
/// </remarks>
internal sealed class VisualReadingOrder
{
    private const int CancellationInterval = 4096;

    private VisualReadingOrder(int[] sequence, int[] rank, int rankCount)
    {
        Sequence = sequence;
        Rank = rank;
        RankCount = rankCount;
    }

    /// <summary>Gets the indices of the rectangles in visual order; rectangles in the same visual place keep the order they were given in.</summary>
    internal int[] Sequence { get; }

    /// <summary>Gets, for each rectangle, the number of its visual place in visual order, from 0, the same for rectangles in one place.</summary>
    internal int[] Rank { get; }

    /// <summary>Gets the number of visual places.</summary>
    internal int RankCount { get; }

    /// <summary>Arranges rectangles in visual order.</summary>
    /// <param name="boxes">The rectangles, each with a positive width and height, in reading order.</param>
    /// <param name="rightToLeft">Whether a row goes from right to left.</param>
    /// <param name="rowOverlapPercent">The share of the smaller height, in percent, that must overlap the first rectangle of a row, from 1 to 100.</param>
    /// <param name="cancellationToken">The token that stops a long run.</param>
    /// <param name="first">The index of the rectangle that comes before all others, the title of the slide, or -1 for none. It still takes part in the rows.</param>
    /// <returns>The order.</returns>
    internal static VisualReadingOrder Arrange(ReadingBox[] boxes, bool rightToLeft, double rowOverlapPercent, CancellationToken cancellationToken, int first = -1)
    {
        int count = boxes.Length;
        int[] byTop = Indices(count);
        Array.Sort(
            byTop,
            (a, b) =>
            {
                ReadingBox x = boxes[a];
                ReadingBox y = boxes[b];
                int result = x.Top.CompareTo(y.Top);
                result = result != 0 ? result : x.Left.CompareTo(y.Left);
                result = result != 0 ? result : x.Height.CompareTo(y.Height);
                result = result != 0 ? result : x.Width.CompareTo(y.Width);
                return result != 0 ? result : a.CompareTo(b);
            });

        int[] row = new int[count];
        int rowId = -1;
        long anchorTop = 0;
        long anchorBottom = 0;
        for (int k = 0; k < count; k++)
        {
            if (k % CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            int index = byTop[k];
            ReadingBox box = boxes[index];
            if (rowId < 0 || !SharesRow(anchorTop, anchorBottom, box, rowOverlapPercent))
            {
                rowId++;
                anchorTop = box.Top;
                anchorBottom = box.Bottom;
            }

            row[index] = rowId;
        }

        int[] sequence = Indices(count);
        Array.Sort(
            sequence,
            (a, b) =>
            {
                int result = (b == first).CompareTo(a == first);
                result = result != 0 ? result : row[a].CompareTo(row[b]);
                if (result != 0)
                {
                    return result;
                }

                ReadingBox x = boxes[a];
                ReadingBox y = boxes[b];
                result = rightToLeft ? y.Right.CompareTo(x.Right) : x.Left.CompareTo(y.Left);
                result = result != 0 ? result : x.Top.CompareTo(y.Top);
                result = result != 0 ? result : x.Height.CompareTo(y.Height);
                result = result != 0 ? result : x.Width.CompareTo(y.Width);
                return result != 0 ? result : a.CompareTo(b);
            });

        int[] rank = new int[count];
        int rankCount = 0;
        for (int k = 0; k < count; k++)
        {
            int index = sequence[k];
            if (k > 0)
            {
                int previous = sequence[k - 1];
                if (previous == first || row[index] != row[previous] || boxes[index] != boxes[previous])
                {
                    rankCount++;
                }
            }

            rank[index] = rankCount;
        }

        return new VisualReadingOrder(sequence, rank, count == 0 ? 0 : rankCount + 1);
    }

    /// <summary>
    /// Counts the pairs of rectangles whose reading order (the order of the indices) differs from their visual order, and the pairs that
    /// are in different visual places.
    /// </summary>
    /// <param name="cancellationToken">The token that stops a long run.</param>
    /// <returns>The misordered pairs, and the pairs that can be misordered: all pairs less those in one visual place.</returns>
    internal (long Misordered, long Comparable) CountMisorderedPairs(CancellationToken cancellationToken)
    {
        int count = Rank.Length;
        int[] fenwick = new int[RankCount + 1];
        int[] sizes = new int[RankCount];
        long misordered = 0;
        for (int j = 0; j < count; j++)
        {
            if (j % CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            int rank = Rank[j];
            sizes[rank]++;

            // The earlier shapes whose visual place is after this one's: all earlier ones less those at or before it.
            int atOrBefore = 0;
            for (int i = rank + 1; i > 0; i -= i & -i)
            {
                atOrBefore += fenwick[i];
            }

            misordered += j - atOrBefore;
            for (int i = rank + 1; i <= RankCount; i += i & -i)
            {
                fenwick[i]++;
            }
        }

        long comparable = (long)count * (count - 1) / 2;
        foreach (int size in sizes)
        {
            comparable -= (long)size * (size - 1) / 2;
        }

        return (misordered, comparable);
    }

    private static int[] Indices(int count)
    {
        int[] indices = new int[count];
        for (int i = 0; i < count; i++)
        {
            indices[i] = i;
        }

        return indices;
    }

    private static bool SharesRow(long anchorTop, long anchorBottom, ReadingBox box, double rowOverlapPercent)
    {
        // The rectangles are swept by top edge, so this one does not start above the anchor.
        long overlap = Math.Min(anchorBottom, box.Bottom) - box.Top;
        if (overlap <= 0)
        {
            return false;
        }

        long smaller = Math.Min(anchorBottom - anchorTop, box.Height);
        return overlap >= smaller * (rowOverlapPercent / 100.0);
    }
}
