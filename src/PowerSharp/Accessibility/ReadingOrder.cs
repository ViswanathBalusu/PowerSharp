// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Accessibility;

/// <summary>
/// The visual reading order of a slide (spec 40 section 6, FR-ENH-221), which the lint rule PSL3811 compares with the shape tree and <c>fixReadingOrder</c> gives to it: the title placeholder,
/// then rows from top to bottom, and in a row the shapes from left to right, or from right to left on a slide whose text runs that way.
/// </summary>
/// <remarks>
/// <para>
/// <b>What takes part.</b> A shape is left out when a reader would not meet it in sequence: a hidden shape or a shape inside a hidden group, a decorative shape, a connector, ink, a shape without
/// an area, a date, footer, slide number or header placeholder, an empty placeholder, and an auto shape or text box that holds no text and has no alternative text.
/// </para>
/// <para>
/// <b>Groups.</b> Reading goes through a group before it goes on, so a group is one item of its siblings, at the place of what it shows, and its shapes are ordered among themselves.
/// </para>
/// </remarks>
internal static class ReadingOrder
{
    /// <summary>How much of the lower one of two shapes must stand beside the first shape of a row to be in it, in percent.</summary>
    internal const double RowOverlapPercent = 50;

    /// <summary>Whether a shape is the title placeholder, which is read first.</summary>
    internal static bool IsTitle(Shape shape)
    {
        return shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.CenteredTitle };
    }

    /// <summary>
    /// Whether the rows of a slide are read from right to left: in a presentation that is right to left, and on a slide where more letters belong to scripts that are written from right to left than to
    /// others. The letters decide and not the language tags, which often name the language of the program.
    /// </summary>
    internal static bool IsRightToLeft(Slide slide)
    {
        if (slide.Presentation?.Settings.EffectiveRightToLeft == true)
        {
            return true;
        }

        long balance = 0;
        foreach (Shape shape in ContentRules.Shapes(slide))
        {
            foreach (TextBody body in ContentRules.Bodies(shape))
            {
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    foreach (InlineItem item in paragraph.Items)
                    {
                        if (item is Run run)
                        {
                            balance += Balance(run.Text);
                        }
                    }
                }
            }
        }

        return balance > 0;
    }

    /// <summary>Gets the shapes of a slide that take part and are no groups, in the order of the shape tree, with their places.</summary>
    internal static void Collect(Slide slide, List<Shape> shapes, List<ReadingBox> boxes, CancellationToken cancellationToken)
    {
        Collect(slide.Shapes.Shapes, null, shapes, boxes, cancellationToken);
    }

    /// <summary>Gets the shapes of a slide that take part and are no groups, in visual order.</summary>
    internal static IReadOnlyList<Shape> Compute(Slide slide, CancellationToken cancellationToken = default)
    {
        var orders = new Dictionary<ShapeCollection, Shape[]>(ReferenceEqualityComparer.Instance);
        bool rightToLeft = IsRightToLeft(slide);
        Arrange(slide.Shapes.Shapes);
        var shapes = new List<Shape>();
        Collect(slide.Shapes.Shapes, orders, shapes, [], cancellationToken);
        return shapes;

        void Arrange(ShapeCollection siblings)
        {
            orders[siblings] = VisualOrder(siblings, rightToLeft, cancellationToken);
            foreach (Shape shape in siblings)
            {
                if (shape is GroupShape { IsHidden: false } group)
                {
                    Arrange(group.Shapes);
                }
            }
        }
    }

    /// <summary>
    /// Works out how the shape tree gets the visual order without changing what the slide looks like: a shape does not pass one that it overlaps. The slide is not changed.
    /// </summary>
    internal static ReadingOrderPlan Plan(Slide slide, CancellationToken cancellationToken = default)
    {
        var orders = new Dictionary<ShapeCollection, Shape[]>(ReferenceEqualityComparer.Instance);
        var changes = new List<(ShapeCollection Siblings, Shape[] Order)>();
        var blocked = new List<BlockedShape>();
        bool rightToLeft = IsRightToLeft(slide);
        Arrange(slide.Shapes.Shapes);
        return new ReadingOrderPlan(changes, blocked, Measure(slide, null, rightToLeft, cancellationToken), Measure(slide, orders, rightToLeft, cancellationToken));

        void Arrange(ShapeCollection siblings)
        {
            Shape[] order = Reorder(siblings, VisualOrder(siblings, rightToLeft, cancellationToken), blocked, cancellationToken);
            orders[siblings] = order;
            for (int i = 0; i < order.Length; i++)
            {
                if (!ReferenceEquals(order[i], siblings[i]))
                {
                    changes.Add((siblings, order));
                    break;
                }
            }

            foreach (Shape shape in siblings)
            {
                if (shape is GroupShape { IsHidden: false } group)
                {
                    Arrange(group.Shapes);
                }
            }
        }
    }

    // The share of the pairs of shapes that are read in another order than seen, in percent, for the tree or for a new order of it.
    private static double Measure(Slide slide, Dictionary<ShapeCollection, Shape[]>? orders, bool rightToLeft, CancellationToken cancellationToken)
    {
        List<Shape> shapes = [];
        List<ReadingBox> boxes = [];
        Collect(slide.Shapes.Shapes, orders, shapes, boxes, cancellationToken);
        (long misordered, long comparable) = VisualReadingOrder.Arrange([.. boxes], rightToLeft, RowOverlapPercent, cancellationToken, shapes.FindIndex(IsTitle)).CountMisorderedPairs(cancellationToken);
        return comparable == 0 ? 0 : 100.0 * misordered / comparable;
    }

    private static void Collect(
        ShapeCollection siblings, Dictionary<ShapeCollection, Shape[]>? orders, List<Shape> shapes, List<ReadingBox> boxes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (Shape shape in (IEnumerable<Shape>?)orders?.GetValueOrDefault(siblings) ?? siblings)
        {
            if (shape.IsHidden)
            {
                continue;
            }

            if (shape is GroupShape group)
            {
                Collect(group.Shapes, orders, shapes, boxes, cancellationToken);
            }
            else if (PlaceOf(shape) is { } box)
            {
                shapes.Add(shape);
                boxes.Add(box);
            }
        }
    }

    // The items of a collection that take part, in visual order.
    private static Shape[] VisualOrder(ShapeCollection siblings, bool rightToLeft, CancellationToken cancellationToken)
    {
        var items = new List<Shape>();
        var boxes = new List<ReadingBox>();
        foreach (Shape shape in siblings)
        {
            if (PlaceOf(shape) is { } box)
            {
                items.Add(shape);
                boxes.Add(box);
            }
        }

        int[] sequence = VisualReadingOrder.Arrange([.. boxes], rightToLeft, RowOverlapPercent, cancellationToken, items.FindIndex(IsTitle)).Sequence;
        return Array.ConvertAll(sequence, index => items[index]);
    }

    // Where a reader sees a shape, or null when it takes no part. A group is where the shapes in it are.
    private static ReadingBox? PlaceOf(Shape shape)
    {
        if (shape.IsHidden)
        {
            return null;
        }

        if (shape is GroupShape group)
        {
            ReadingBox? union = null;
            foreach (Shape child in group.Shapes)
            {
                if (PlaceOf(child) is { } box)
                {
                    union = union is { } whole
                        ? new ReadingBox(Math.Min(whole.Left, box.Left), Math.Min(whole.Top, box.Top), Math.Max(whole.Right, box.Right), Math.Max(whole.Bottom, box.Bottom))
                        : box;
                }
            }

            return union;
        }

        if (!TakesPart(shape))
        {
            return null;
        }

        Rect2D bounds = shape.GetSlideBounds();
        return bounds.IsEmpty ? null : new ReadingBox(bounds.Left.Emu, bounds.Top.Emu, bounds.Right.Emu, bounds.Bottom.Emu);
    }

    // Puts the shapes that take part into the wanted order. Every shape stays in front of those behind it that it overlaps; the shapes that take no part stay behind the one that they followed.
    private static Shape[] Reorder(ShapeCollection siblings, Shape[] wanted, List<BlockedShape> blocked, CancellationToken cancellationToken)
    {
        int count = siblings.Count;
        var order = new List<Shape>(count);
        if (wanted.Length < 2)
        {
            order.AddRange(siblings);
            return [.. order];
        }

        var indexes = new Dictionary<Shape, int>(count, ReferenceEqualityComparer.Instance);
        var bounds = new Rect2D[count];
        for (int i = 0; i < count; i++)
        {
            indexes.Add(siblings[i], i);
            bounds[i] = VisualBounds(siblings[i]);
        }

        bool[] takesPart = new bool[count];
        foreach (Shape shape in wanted)
        {
            takesPart[indexes[shape]] = true;
        }

        bool[] placed = new bool[count];
        bool[] needed = new bool[count];
        PlaceFollowers(0);
        foreach (Shape shape in wanted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int index = indexes[shape];
            if (!placed[index])
            {
                PlaceWithThoseBehind(index);
            }

            PlaceFollowers(index + 1);
        }

        for (int i = 0; i < count; i++)
        {
            if (!placed[i])
            {
                Place(i);
            }
        }

        return [.. order];

        void Place(int index)
        {
            placed[index] = true;
            order.Add(siblings[index]);
        }

        // The shapes from a position on that take no part, unless one that they are in front of is not placed yet.
        void PlaceFollowers(int start)
        {
            for (int i = start; i < count && !takesPart[i]; i++)
            {
                if (!placed[i] && !IsBlocked(i))
                {
                    Place(i);
                }
            }
        }

        bool IsBlocked(int index)
        {
            for (int j = 0; j < index; j++)
            {
                if (!placed[j] && Overlap(j, index))
                {
                    return true;
                }
            }

            return false;
        }

        void PlaceWithThoseBehind(int index)
        {
            Array.Clear(needed);
            needed[index] = true;
            for (int i = index; i >= 0; i--)
            {
                for (int j = 0; needed[i] && j < i; j++)
                {
                    needed[j] |= !placed[j] && Overlap(j, i);
                }
            }

            // A shape that takes part and is behind this one is read before it, although it should come later.
            for (int i = 0; i <= index; i++)
            {
                if (needed[i])
                {
                    Place(i);
                    if (i < index && takesPart[i])
                    {
                        blocked.Add(new BlockedShape(siblings[index], siblings[i]));
                    }
                }
            }
        }

        bool Overlap(int a, int b)
        {
            return !siblings[a].IsHidden && !siblings[b].IsHidden && ShapeCollection.Overlaps(bounds[a], bounds[b]);
        }
    }

    private static Rect2D VisualBounds(Shape shape)
    {
        Rect2D bounds = shape.GetSlideBounds(BoundsKind.Visual);
        if (shape is GroupShape group)
        {
            foreach (Shape child in group.Shapes)
            {
                Rect2D inner = VisualBounds(child);
                bounds = child.IsHidden ? bounds : Rect2D.FromEdges(
                    Length.Min(bounds.Left, inner.Left), Length.Min(bounds.Top, inner.Top),
                    Length.Max(bounds.Right, inner.Right), Length.Max(bounds.Bottom, inner.Bottom));
            }
        }

        return bounds;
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

        // Only a shape that can hold a text body tells whether it holds text.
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

    /// <summary>Whether a body has something to read: a character that is seen, an equation or an item that the library only keeps.</summary>
    internal static bool HasText(TextBody? body)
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

    // The letters of scripts that are written from right to left less the others.
    private static long Balance(string text)
    {
        long balance = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsLetter(rune))
            {
                balance += CoreUnicode.GetScript(rune.Value) is UnicodeScript.Arabic or UnicodeScript.Hebrew or UnicodeScript.Syriac or UnicodeScript.Thaana or UnicodeScript.Nko
                    or UnicodeScript.Samaritan or UnicodeScript.Mandaic or UnicodeScript.Adlam or UnicodeScript.HanifiRohingya or UnicodeScript.MendeKikakui or UnicodeScript.Yezidi
                    ? 1 : -1;
            }
        }

        return balance;
    }
}

/// <summary>A shape that cannot be read before another one, because it is drawn over it.</summary>
/// <param name="Shape">The shape that should be read first.</param>
/// <param name="Behind">The shape that stays behind it, and so is read before it.</param>
internal readonly record struct BlockedShape(Shape Shape, Shape Behind);

/// <summary>How the shapes of a slide get the visual reading order.</summary>
/// <param name="Changes">The collections of the tree that change, each with its shapes from the back to the front.</param>
/// <param name="Blocked">The shapes that keep a wrong place.</param>
/// <param name="MisorderedPercentBefore">The share of the pairs of shapes that are read in another order than seen, in percent, as PSL3811 counts it.</param>
/// <param name="MisorderedPercentAfter">The same after the changes.</param>
internal sealed record ReadingOrderPlan(
    IReadOnlyList<(ShapeCollection Siblings, Shape[] Order)> Changes, IReadOnlyList<BlockedShape> Blocked, double MisorderedPercentBefore, double MisorderedPercentAfter)
{
    /// <summary>Gets the shapes that have to move, as few as possible: the others keep their order.</summary>
    internal IReadOnlyList<Shape> Moved()
    {
        var moved = new List<Shape>();
        foreach ((ShapeCollection siblings, Shape[] order) in Changes)
        {
            moved.AddRange(MovedIn(siblings, order));
        }

        return moved;
    }

    /// <summary>Changes the shape tree.</summary>
    internal void Apply()
    {
        foreach ((ShapeCollection siblings, Shape[] order) in Changes)
        {
            var moving = new HashSet<Shape>(MovedIn(siblings, order), ReferenceEqualityComparer.Instance);

            // From the back to the front, each shape goes directly in front of the one that it follows, which has its place by then.
            for (int i = 0; i < order.Length; i++)
            {
                if (moving.Contains(order[i]))
                {
                    int from = siblings.IndexOf(order[i]);
                    int behind = i == 0 ? -1 : siblings.IndexOf(order[i - 1]);
                    siblings.Move(from, from < behind ? behind : behind + 1);
                }
            }
        }
    }

    // All but a longest run of shapes that are in the same order before and after.
    private static List<Shape> MovedIn(ShapeCollection siblings, Shape[] order)
    {
        var before = new Dictionary<Shape, int>(order.Length, ReferenceEqualityComparer.Instance);
        for (int i = 0; i < order.Length; i++)
        {
            before.Add(siblings[i], i);
        }

        // Patience sorting: ends[k] is where the run of k + 1 shapes ends that ends the furthest back.
        var ends = new List<int>();
        int[] previous = new int[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            int low = 0;
            int high = ends.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                (low, high) = before[order[ends[middle]]] < before[order[i]] ? (middle + 1, high) : (low, middle);
            }

            previous[i] = low == 0 ? -1 : ends[low - 1];
            if (low == ends.Count)
            {
                ends.Add(i);
            }
            else
            {
                ends[low] = i;
            }
        }

        bool[] stays = new bool[order.Length];
        for (int i = ends.Count == 0 ? -1 : ends[^1]; i >= 0; i = previous[i])
        {
            stays[i] = true;
        }

        var moved = new List<Shape>();
        for (int i = 0; i < order.Length; i++)
        {
            if (!stays[i])
            {
                moved.Add(order[i]);
            }
        }

        return moved;
    }
}
