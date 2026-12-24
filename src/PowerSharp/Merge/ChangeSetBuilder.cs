// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;

namespace PowerSharp.Diffing;

/// <summary>
/// What one side of a merge did to the base (spec 40 FR-ENH-006, T40.04.02): the pairs of pages, which key the changes by the element of the base, and the changes of the diff, which name them for a reader.
/// </summary>
internal sealed class ChangeSet
{
    private readonly Dictionary<SlideBase, SlideBase> _sideOf = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideBase> _paired = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideBase> _moved = new(ReferenceEqualityComparer.Instance);
    private readonly DiffLimits _limits;
    private readonly DiffOptions _options;

    internal ChangeSet(Presentation ancestor, Presentation side, DiffOptions options)
    {
        _options = options;
        Diff = DiffEngine.Compare(ancestor, side, options);

        // The diff reported what is over a limit.
        _limits = new DiffLimits(options.Limits, null);
        SlideMatchResult slides = _limits.Match(ancestor, side, options);
        foreach (SlideMatch match in slides.Matches)
        {
            Pair(slides.Before[match.BeforeIndex], slides.After[match.AfterIndex]);
            if (slides.MovedAfter[match.AfterIndex])
            {
                _ = _moved.Add(slides.Before[match.BeforeIndex]);
            }
        }

        SlideMaster[] masters = [.. ancestor.Masters];
        SlideMaster[] others = [.. side.Masters];
        foreach ((SlideMaster was, SlideMaster now) in PairsOf(masters, others, static master => master.Id))
        {
            Pair(was, now);
            foreach ((SlideLayout old, SlideLayout young) in PairsOf([.. was.Layouts], [.. now.Layouts], static layout => layout.Id))
            {
                Pair(old, young);
            }
        }
    }

    /// <summary>Gets the changes for a reader.</summary>
    public DeckDiff Diff { get; }

    /// <summary>Gets the page of the side for one of the base, or <see langword="null"/> when the side removed it.</summary>
    public T? Find<T>(T page)
        where T : SlideBase
    {
        return _sideOf.GetValueOrDefault(page) as T;
    }

    /// <summary>Whether a page of the side is one of the base.</summary>
    public bool IsPaired(SlideBase page)
    {
        return _paired.Contains(page);
    }

    /// <summary>Whether the side moved a slide of the base to another place among the slides that both have.</summary>
    public bool IsMoved(Slide slide)
    {
        return _moved.Contains(slide);
    }

    /// <summary>Pairs the shapes of a page of the base with those of the side.</summary>
    public ShapePairs Shapes(SlideBase ancestor, SlideBase side)
    {
        return new ShapePairs(_limits.Match(ancestor, side, _options));
    }

    private void Pair(SlideBase ancestor, SlideBase side)
    {
        _sideOf.Add(ancestor, side);
        _ = _paired.Add(side);
    }

    private static IEnumerable<(T Before, T After)> PairsOf<T>(T[] before, T[] after, Func<T, uint> idOf)
        where T : SlideBase
    {
        int[] pairs = DiffEngine.PairPages(before, after, idOf);
        for (int i = 0; i < pairs.Length; i++)
        {
            if (pairs[i] >= 0)
            {
                yield return (before[pairs[i]], after[i]);
            }
        }
    }
}

/// <summary>The shapes of a page of the base with those of a side.</summary>
internal sealed class ShapePairs
{
    private readonly Dictionary<Shape, Shape> _sideOf = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, Shape> _baseOf = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Shape> _moved = new(ReferenceEqualityComparer.Instance);

    internal ShapePairs(ShapeMatchResult result)
    {
        Base = result.Before;
        Side = result.After;
        foreach (ShapeMatch match in result.Matches)
        {
            Shape was = result.Before[match.BeforeIndex];
            Shape now = result.After[match.AfterIndex];
            _sideOf.Add(was, now);
            _baseOf.Add(now, was);
            if (result.MovedAfter[match.AfterIndex])
            {
                _ = _moved.Add(was);
            }
        }
    }

    /// <summary>Gets the shapes of the base, a group before its members.</summary>
    public IReadOnlyList<Shape> Base { get; }

    /// <summary>Gets the shapes of the side, a group before its members.</summary>
    public IReadOnlyList<Shape> Side { get; }

    /// <summary>Gets the shape of the side, or <see langword="null"/> when it removed the shape.</summary>
    public Shape? SideOf(Shape ancestor)
    {
        return _sideOf.GetValueOrDefault(ancestor);
    }

    /// <summary>Gets the shape of the base, or <see langword="null"/> when the side added the shape.</summary>
    public Shape? BaseOf(Shape side)
    {
        return _baseOf.GetValueOrDefault(side);
    }

    /// <summary>Whether the side moved a shape of the base in the z-order or into another group.</summary>
    public bool IsMoved(Shape ancestor)
    {
        return _moved.Contains(ancestor);
    }
}

/// <summary>Leaves out the changes of a side that did not come into the merged deck.</summary>
internal static class ChangeSetBuilder
{
    /// <summary>Gets the changes of a side that the merged deck has.</summary>
    /// <param name="changes">The changes of the side against the base.</param>
    /// <param name="conflicts">The conflicts.</param>
    /// <param name="isOurs">Whether the side is ours.</param>
    public static IReadOnlyList<DiffChange> Applied(DeckDiff changes, IReadOnlyList<MergeConflict> conflicts, bool isOurs)
    {
        MergeResolution lost = isOurs ? MergeResolution.Theirs : MergeResolution.Ours;
        MergeConflict[] against = [.. conflicts.Where(conflict => conflict.Resolution == lost)];
        return Array.AsReadOnly([.. changes.Changes.Where(change => !against.Any(conflict => IsAbout(conflict, change, isOurs)))]);
    }

    private static bool IsAbout(MergeConflict conflict, DiffChange change, bool isOurs)
    {
        ElementRef? side = isOurs ? conflict.OursRef : conflict.TheirsRef;
        bool isWhole = conflict.Property is MergeConflict.Content or MergeConflict.Existence;
        string? value = (isOurs ? conflict.OursValue : conflict.TheirsValue).ToString();
        if (change.ElementKind == DiffElementKind.Theme)
        {
            // A diff has the themes with the deck, by the index of their masters.
            return conflict.ElementKind == DiffElementKind.Theme
                && (isWhole || (change.PropertyPath!.EndsWith("." + conflict.Property, StringComparison.Ordinal) && change.AfterValue?.ToString() == value));
        }

        if (conflict is { ElementKind: DiffElementKind.Layout, Property: "name" } && change is { ElementKind: DiffElementKind.Slide, PropertyPath: "layout" })
        {
            // And the name of a layout with each slide that uses it.
            return change.AfterValue?.ToString() == value;
        }

        return (Contains(conflict.BaseRef, change.BeforeRef, isWhole) || Contains(side, change.AfterRef, isWhole))
            && (isWhole || change.PropertyPath is not { } path || path.StartsWith(conflict.Property, StringComparison.Ordinal) || conflict.Property.StartsWith(path, StringComparison.Ordinal));
    }

    private static bool Contains(ElementRef? element, ElementRef? inside, bool withDescendants)
    {
        if (element is null || inside is null)
        {
            return false;
        }

        for (ElementRef? at = inside.Range is null ? inside : inside.WithRange(null); at is not null; at = at.Parent)
        {
            if (at.Equals(element))
            {
                return true;
            }

            if (!withDescendants)
            {
                return false;
            }
        }

        return false;
    }
}
