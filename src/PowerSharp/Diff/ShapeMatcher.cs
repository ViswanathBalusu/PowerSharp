// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Diffing;

/// <summary>How a shape of the before slide was matched to a shape of the after slide (spec 40 FR-ENH-002).</summary>
internal enum ShapeMatchMethod
{
    /// <summary>Both shapes have the same shape ID (<c>p:cNvPr@id</c>).</summary>
    Id,

    /// <summary>Both shapes have the same creation ID (<c>a16:creationId</c>), which no other unmatched shape of either slide has.</summary>
    CreationId,

    /// <summary>The content similarity of the shapes met the threshold and the assignment chose the pair.</summary>
    Similarity,
}

/// <summary>The limit of FR-ENH-405 that made shape matching fall back to IDs only.</summary>
internal enum ShapeMatchLimit
{
    /// <summary>No limit was hit.</summary>
    None,

    /// <summary>A slide of the pair has more shapes than the limit.</summary>
    ShapesPerSlide,

    /// <summary>The unmatched shapes of the two slides give more similarity cells than the limit.</summary>
    SimilarityCells,
}

/// <summary>A matched pair of shapes.</summary>
/// <param name="BeforeIndex">The index of the shape in <see cref="ShapeMatchResult.Before"/>.</param>
/// <param name="AfterIndex">The index of the shape in <see cref="ShapeMatchResult.After"/>.</param>
/// <param name="Method">How the pair was matched.</param>
/// <param name="Score">The similarity score of a <see cref="ShapeMatchMethod.Similarity"/> pair; 1 for a pair matched by an ID.</param>
internal readonly record struct ShapeMatch(int BeforeIndex, int AfterIndex, ShapeMatchMethod Method, double Score);

/// <summary>The result of matching the shapes of a slide pair.</summary>
internal sealed class ShapeMatchResult
{
    internal ShapeMatchResult(Shape[] before, Shape[] after, ShapeMatch[] matches, bool[] movedAfter, ShapeMatchLimit limit, DiffChange[] changes)
    {
        Before = new ReadOnlyCollection<Shape>(before);
        After = new ReadOnlyCollection<Shape>(after);
        Matches = new ReadOnlyCollection<ShapeMatch>(matches);
        MovedAfter = new ReadOnlyCollection<bool>(movedAfter);
        Limit = limit;
        Changes = new ReadOnlyCollection<DiffChange>(changes);
    }

    /// <summary>Gets the shapes of the before slide, groups before their members, in document order.</summary>
    internal IReadOnlyList<Shape> Before { get; }

    /// <summary>Gets the shapes of the after slide, groups before their members, in document order.</summary>
    internal IReadOnlyList<Shape> After { get; }

    /// <summary>Gets the matched pairs in the order of the after slide.</summary>
    internal IReadOnlyList<ShapeMatch> Matches { get; }

    /// <summary>Gets, for each after shape, whether it is matched and changed its group or its z-order among its siblings.</summary>
    internal IReadOnlyList<bool> MovedAfter { get; }

    /// <summary>Gets the limit that made matching skip the similarity stage, or <see cref="ShapeMatchLimit.None"/>.</summary>
    internal ShapeMatchLimit Limit { get; }

    /// <summary>
    /// Gets the changes: <see cref="DiffChangeKind.Added"/> and <see cref="DiffChangeKind.Moved"/> in the order of the after slide, then
    /// <see cref="DiffChangeKind.Removed"/> in the order of the before slide. Each shape without a partner has its own change, also inside
    /// an added or removed group. The values of a move are <c>{"parent": group ID or null, "index": z-order among the siblings}</c>.
    /// </summary>
    internal IReadOnlyList<DiffChange> Changes { get; }
}

/// <summary>
/// Matches the shapes of a matched slide pair (spec 40 FR-ENH-002, section 6): by shape ID, then by creation ID, then by content similarity
/// with a Hungarian assignment. The whole shape trees are matched at once, so a shape that changed its group keeps its partner and is one
/// <see cref="DiffChangeKind.Moved"/> change, as is a shape whose z-order among the siblings it kept changed.
/// </summary>
/// <remarks>
/// Shapes with the same ID but different creation IDs are not the same shape. The similarity of two shapes weighs the word shingles of their
/// text (a group has the text of its members), the intersection over union of their frames on the slide and the equality of kind and
/// placeholder type (<see cref="Similarity"/>). A group is only compared with a group: a group and its only member have the same text and
/// frame. Nothing in either slide is changed.
/// </remarks>
internal static class ShapeMatcher
{
    /// <summary>The default largest number of shapes of a slide for similarity matching (FR-ENH-405).</summary>
    internal const int DefaultMaxShapesPerSlide = 10_000;

    /// <summary>Matches the shapes of two slides with the default limits.</summary>
    /// <param name="before">The before slide.</param>
    /// <param name="after">The after slide.</param>
    /// <param name="options">The diff options: the similarity threshold and the case sensitivity of text.</param>
    /// <returns>The result.</returns>
    internal static ShapeMatchResult Match(SlideBase before, SlideBase after, DiffOptions options)
    {
        return Match(before, after, options, DefaultMaxShapesPerSlide, SlideMatcher.DefaultMaxSimilarityCells);
    }

    /// <summary>Matches the shapes of two slides.</summary>
    /// <param name="before">The before slide.</param>
    /// <param name="after">The after slide.</param>
    /// <param name="options">The diff options.</param>
    /// <param name="maxShapesPerSlide">The largest number of shapes of either slide for which the similarity stage runs.</param>
    /// <param name="maxSimilarityCells">The largest number of unmatched before shapes times unmatched after shapes for which it runs.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is negative.</exception>
    internal static ShapeMatchResult Match(SlideBase before, SlideBase after, DiffOptions options, int maxShapesPerSlide, long maxSimilarityCells)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(maxShapesPerSlide);
        ArgumentOutOfRangeException.ThrowIfNegative(maxSimilarityCells);

        Shape[] beforeShapes = [.. before.Shapes.Descendants()];
        Shape[] afterShapes = [.. after.Shapes.Descendants()];
        var state = new State(beforeShapes.Length, afterShapes.Length);

        MatchByIds(beforeShapes, afterShapes, state);
        MatchByCreationIds(beforeShapes, afterShapes, state);

        ShapeMatchLimit limit = ShapeMatchLimit.None;
        if (beforeShapes.Length > maxShapesPerSlide || afterShapes.Length > maxShapesPerSlide)
        {
            limit = ShapeMatchLimit.ShapesPerSlide;
        }
        else
        {
            int[] rows = Unmatched(state.AfterOfBefore);
            int[] columns = Unmatched(state.BeforeOfAfter);
            if ((long)rows.Length * columns.Length > maxSimilarityCells)
            {
                limit = ShapeMatchLimit.SimilarityCells;
            }
            else if (rows.Length > 0 && columns.Length > 0)
            {
                MatchBySimilarity(beforeShapes, afterShapes, rows, columns, options, state);
            }
        }

        bool[] moved = FindMoves(beforeShapes, afterShapes, state);
        var matches = new List<ShapeMatch>();
        for (int j = 0; j < afterShapes.Length; j++)
        {
            int i = state.BeforeOfAfter[j];
            if (i >= 0)
            {
                matches.Add(new ShapeMatch(i, j, state.Methods[j], state.Scores[j]));
            }
        }

        return new ShapeMatchResult(beforeShapes, afterShapes, [.. matches], moved, limit, CreateChanges(beforeShapes, afterShapes, state, moved));
    }

    private static void MatchByIds(Shape[] before, Shape[] after, State state)
    {
        // Shape IDs are unique on a slide; should a damaged one repeat an ID, its first shape keeps it.
        var afterById = new Dictionary<uint, int>(after.Length);
        for (int j = 0; j < after.Length; j++)
        {
            afterById.TryAdd(after[j].Id, j);
        }

        for (int i = 0; i < before.Length; i++)
        {
            if (afterById.TryGetValue(before[i].Id, out int j)
                && state.BeforeOfAfter[j] < 0
                && !(before[i].CreationId is Guid old && after[j].CreationId is Guid current && old != current))
            {
                state.Pair(i, j, ShapeMatchMethod.Id, 1.0);
            }
        }
    }

    private static void MatchByCreationIds(Shape[] before, Shape[] after, State state)
    {
        Dictionary<Guid, int> beforeByCreation = UniqueCreationIds(before, state.AfterOfBefore);
        Dictionary<Guid, int> afterByCreation = UniqueCreationIds(after, state.BeforeOfAfter);
        for (int i = 0; i < before.Length; i++)
        {
            if (state.AfterOfBefore[i] < 0
                && before[i].CreationId is Guid creation
                && beforeByCreation[creation] == i
                && afterByCreation.TryGetValue(creation, out int j)
                && j >= 0)
            {
                state.Pair(i, j, ShapeMatchMethod.CreationId, 1.0);
            }
        }
    }

    // For each creation ID of an unmatched shape: the index of that shape, or -1 when several unmatched shapes have it.
    private static Dictionary<Guid, int> UniqueCreationIds(Shape[] shapes, int[] partners)
    {
        var byCreation = new Dictionary<Guid, int>();
        for (int k = 0; k < shapes.Length; k++)
        {
            if (partners[k] < 0 && shapes[k].CreationId is Guid creation)
            {
                byCreation[creation] = byCreation.ContainsKey(creation) ? -1 : k;
            }
        }

        return byCreation;
    }

    private static void MatchBySimilarity(Shape[] before, Shape[] after, int[] rows, int[] columns, DiffOptions options, State state)
    {
        (Similarity.Features Features, Rect2D Frame, bool IsGroup)[] left = Extract(before, rows, options.CaseSensitive);
        (Similarity.Features Features, Rect2D Frame, bool IsGroup)[] right = Extract(after, columns, options.CaseSensitive);

        var candidates = new List<SlideMatcher.Candidate>();
        var components = new SlideMatcher.DisjointSets(rows.Length + columns.Length);
        for (int r = 0; r < rows.Length; r++)
        {
            for (int c = 0; c < columns.Length; c++)
            {
                if (left[r].IsGroup != right[c].IsGroup)
                {
                    continue;
                }

                double geometry = IntersectionOverUnion(left[r].Frame, right[c].Frame);
                double kind = Similarity.MultisetJaccard(left[r].Features.KindTokens, right[c].Features.KindTokens);
                if (!Similarity.MeetsThreshold(Similarity.Combine(1.0, geometry, kind), options.SimilarityThreshold))
                {
                    continue;
                }

                double text = Similarity.Jaccard(left[r].Features.Shingles, right[c].Features.Shingles);
                double score = Similarity.Combine(text, geometry, kind);
                if (Similarity.MeetsThreshold(score, options.SimilarityThreshold))
                {
                    candidates.Add(new SlideMatcher.Candidate(r, c, score));
                    components.Union(r, rows.Length + c);
                }
            }
        }

        foreach ((int r, int c, double score) in SlideMatcher.Assign(candidates, components, rows.Length, columns.Length))
        {
            state.Pair(rows[r], columns[c], ShapeMatchMethod.Similarity, score);
        }
    }

    private static (Similarity.Features Features, Rect2D Frame, bool IsGroup)[] Extract(Shape[] shapes, int[] indices, bool caseSensitive)
    {
        var result = new (Similarity.Features, Rect2D, bool)[indices.Length];
        for (int k = 0; k < indices.Length; k++)
        {
            Shape shape = shapes[indices[k]];

            // Geometry is compared as exact frames, not on the grid of the builder, which is too coarse for small shapes.
            var builder = new Similarity.FeatureBuilder(caseSensitive, 0, 0);
            builder.AddKindToken(SlideMatcher.KindToken(shape));
            AddText(builder, shape);
            result[k] = (builder.Build(), ShapeBounds.Get(shape, BoundsKind.Frame), shape is GroupShape);
        }

        return result;
    }

    private static void AddText(Similarity.FeatureBuilder builder, Shape shape)
    {
        if (shape is GroupShape group)
        {
            foreach (Shape member in group.Shapes)
            {
                AddText(builder, member);
            }
        }
        else
        {
            SlideMatcher.AddShapeText(builder, shape);
        }
    }

    // Lines have a frame without area: two such frames overlap fully when they are equal and not at all otherwise.
    private static double IntersectionOverUnion(Rect2D a, Rect2D b)
    {
        if (a == b)
        {
            return 1.0;
        }

        double width = Math.Max(0.0, Math.Min(a.Right.Emu, b.Right.Emu) - (double)Math.Max(a.Left.Emu, b.Left.Emu));
        double height = Math.Max(0.0, Math.Min(a.Bottom.Emu, b.Bottom.Emu) - (double)Math.Max(a.Top.Emu, b.Top.Emu));
        double common = width * height;
        double either = ((double)a.Width.Emu * a.Height.Emu) + ((double)b.Width.Emu * b.Height.Emu) - common;
        return either > 0 ? common / either : 0.0;
    }

    private static int[] Unmatched(int[] partners)
    {
        var indices = new List<int>();
        for (int k = 0; k < partners.Length; k++)
        {
            if (partners[k] < 0)
            {
                indices.Add(k);
            }
        }

        return [.. indices];
    }

    // A pair moved when the after parent is not the partner of the before parent, or else when it left the longest run of siblings that kept
    // their order.
    private static bool[] FindMoves(Shape[] before, Shape[] after, State state)
    {
        var afterIndex = new Dictionary<Shape, int>(after.Length, ReferenceEqualityComparer.Instance);
        for (int j = 0; j < after.Length; j++)
        {
            afterIndex.Add(after[j], j);
        }

        bool[] moved = new bool[after.Length];

        // The siblings that stayed, per parent of the after slide (-1 for the slide), as after positions in before order.
        var stayed = new Dictionary<int, List<int>>();
        var parents = new List<int>();
        var beforeIndex = new Dictionary<Shape, int>(before.Length, ReferenceEqualityComparer.Instance);
        for (int i = 0; i < before.Length; i++)
        {
            beforeIndex.Add(before[i], i);
            int j = state.AfterOfBefore[i];
            if (j < 0)
            {
                continue;
            }

            int parent = after[j].ParentGroup is { } group ? afterIndex[group] : -1;
            bool sameParent = before[i].ParentGroup is { } old
                ? parent >= 0 && state.AfterOfBefore[beforeIndex[old]] == parent
                : parent < 0;
            if (!sameParent)
            {
                moved[j] = true;
                continue;
            }

            if (!stayed.TryGetValue(parent, out List<int>? sequence))
            {
                sequence = [];
                stayed.Add(parent, sequence);
                parents.Add(parent);
            }

            sequence.Add(j);
        }

        foreach (int parent in parents)
        {
            foreach (int j in SlideMatcher.OutOfOrder(stayed[parent]))
            {
                moved[j] = true;
            }
        }

        return moved;
    }

    private static DiffChange[] CreateChanges(Shape[] before, Shape[] after, State state, bool[] moved)
    {
        var changes = new List<DiffChange>();
        for (int j = 0; j < after.Length; j++)
        {
            int i = state.BeforeOfAfter[j];
            if (i < 0)
            {
                changes.Add(DiffChange.Added(DiffElementKind.Shape, ElementRef.Of(after[j])));
            }
            else if (moved[j])
            {
                using JsonDocument old = Position(before[i]);
                using JsonDocument current = Position(after[j]);
                changes.Add(DiffChange.Moved(DiffElementKind.Shape, ElementRef.Of(before[i]), ElementRef.Of(after[j]), old.RootElement, current.RootElement));
            }
        }

        for (int i = 0; i < before.Length; i++)
        {
            if (state.AfterOfBefore[i] < 0)
            {
                changes.Add(DiffChange.Removed(DiffElementKind.Shape, ElementRef.Of(before[i])));
            }
        }

        return [.. changes];
    }

    private static JsonDocument Position(Shape shape)
    {
        string parent = shape.ParentGroup?.Id.ToString(CultureInfo.InvariantCulture) ?? "null";
        return JsonDocument.Parse(string.Create(CultureInfo.InvariantCulture, $"{{\"parent\":{parent},\"index\":{shape.ZIndex}}}"));
    }

    private sealed class State
    {
        internal State(int beforeCount, int afterCount)
        {
            AfterOfBefore = new int[beforeCount];
            BeforeOfAfter = new int[afterCount];
            Methods = new ShapeMatchMethod[afterCount];
            Scores = new double[afterCount];
            AfterOfBefore.AsSpan().Fill(-1);
            BeforeOfAfter.AsSpan().Fill(-1);
        }

        internal int[] AfterOfBefore { get; }

        internal int[] BeforeOfAfter { get; }

        internal ShapeMatchMethod[] Methods { get; }

        internal double[] Scores { get; }

        internal void Pair(int beforeIndex, int afterIndex, ShapeMatchMethod method, double score)
        {
            AfterOfBefore[beforeIndex] = afterIndex;
            BeforeOfAfter[afterIndex] = beforeIndex;
            Methods[afterIndex] = method;
            Scores[afterIndex] = score;
        }
    }
}
