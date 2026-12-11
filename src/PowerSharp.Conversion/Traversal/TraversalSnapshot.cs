// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes;

namespace PowerSharp.Conversion;

/// <summary>
/// The mechanics of the mutation rule of the traversal (FR-LOW-082): a collection is copied when the enumeration reaches it, and an
/// element of the copy is visited only if it is still in the live collection, still under the page it was found on, and that page
/// is still part of the presentation, at the moment the enumeration reaches the element. Nothing here throws for a change made by
/// the caller; it reads the model only through its public, index-based members and never through its enumerators, which do throw
/// when their collection changes.
/// </summary>
internal static class TraversalSnapshot
{
    /// <summary>Copies the elements of <paramref name="source"/>, in order.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="source">The live collection.</param>
    /// <returns>The copy; it does not change when <paramref name="source"/> does.</returns>
    internal static T[] Take<T>(IReadOnlyList<T> source)
    {
        int count = source.Count;
        if (count == 0)
        {
            return [];
        }

        var copy = new T[count];
        for (int i = 0; i < count; i++)
        {
            copy[i] = source[i];
        }

        return copy;
    }

    /// <summary>
    /// Finds the current position of <paramref name="item"/> in <paramref name="live"/> by reference. The search starts at
    /// <paramref name="hint"/>, the position of the element visited before, so that the usual cases (nothing changed, the previous
    /// element was removed, a few elements were inserted before this one) cost one or two reads and a mass removal stays linear.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="live">The live collection.</param>
    /// <param name="item">The element of the copy.</param>
    /// <param name="hint">Where to start; any value is allowed.</param>
    /// <returns>The current zero-based position, or -1 when the element is no longer in the collection.</returns>
    internal static int Locate<T>(IReadOnlyList<T> live, T item, int hint)
        where T : class
    {
        int count = live.Count;
        int start = Math.Clamp(hint, 0, count);
        for (int i = start; i < count; i++)
        {
            if (ReferenceEquals(live[i], item))
            {
                return i;
            }
        }

        for (int i = 0; i < start; i++)
        {
            if (ReferenceEquals(live[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Returns whether <paramref name="shape"/> is still held by the shape tree of <paramref name="page"/>, directly or through
    /// groups that are themselves still held. A shape or group that was removed has no parent, so the walk ends without meeting
    /// the page.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <param name="page">The page the shape was found on.</param>
    /// <returns><see langword="true"/> when the page is an ancestor of the shape.</returns>
    internal static bool IsUnder(Shape shape, SlideBase page)
    {
        ModelNode? node = shape.Parent;
        while (node is not null)
        {
            if (ReferenceEquals(node, page))
            {
                return true;
            }

            node = node.Parent;
        }

        return false;
    }
}

/// <summary>
/// What must still hold for a page of a presentation-wide enumeration to count as part of the presentation: the node that is
/// attached to the presentation (the slide itself, the slide of a notes slide, the layout, the master). A page enumerated on its
/// own has no anchor and is always present: a detached page can be enumerated like any other.
/// </summary>
/// <param name="Presentation">The presentation that the enumeration walks, or <see langword="null"/> for a page on its own.</param>
/// <param name="Node">The node whose <see cref="ModelNode.Presentation"/> must still be <paramref name="Presentation"/>.</param>
internal readonly record struct PageAnchor(Presentation? Presentation, ModelNode? Node)
{
    /// <summary>Gets the anchor of a page that is enumerated on its own.</summary>
    internal static PageAnchor None => default;

    /// <summary>
    /// Gets a value indicating whether the page is still part of the presentation: <see cref="ModelNode.Presentation"/> is
    /// <see langword="null"/> as soon as the node or one of its ancestors is removed.
    /// </summary>
    internal bool IsPresent => Presentation is null || ReferenceEquals(Node!.Presentation, Presentation);
}

/// <summary>A page of a presentation-wide enumeration together with the anchor that tells whether it is still present.</summary>
/// <param name="Page">The slide, notes slide, layout or master.</param>
/// <param name="Anchor">The anchor of the page.</param>
internal readonly record struct PageVisit(SlideBase Page, PageAnchor Anchor);

/// <summary>A paragraph item together with the anchor of its page, for the enumeration of runs.</summary>
/// <param name="Item">The paragraph item.</param>
/// <param name="Anchor">The anchor of the page that holds the shape of the paragraph.</param>
internal readonly record struct ParagraphVisit(ParagraphItem Item, PageAnchor Anchor);
