// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Diffing;

/// <summary>How a slide of the before deck was matched to a slide of the after deck (spec 40 FR-ENH-002).</summary>
internal enum SlideMatchMethod
{
    /// <summary>Both slides have the same slide ID (<c>p:sldId@id</c>).</summary>
    Id,

    /// <summary>Both slides have the same creation ID (<c>p14:creationId</c>), which no other unmatched slide of either deck has.</summary>
    CreationId,

    /// <summary>The content similarity of the slides met the threshold and the assignment chose the pair.</summary>
    Similarity,
}

/// <summary>The limit of FR-ENH-405 that made slide matching fall back to IDs only.</summary>
internal enum SlideMatchLimit
{
    /// <summary>No limit was hit; similarity matching ran when slides were left.</summary>
    None,

    /// <summary>A deck has more slides than the limit.</summary>
    SlidesPerDeck,

    /// <summary>The unmatched slides of the two decks give more similarity cells (rows times columns) than the limit.</summary>
    SimilarityCells,
}

/// <summary>A matched pair of slides.</summary>
/// <param name="BeforeIndex">The zero-based index of the slide in the before deck.</param>
/// <param name="AfterIndex">The zero-based index of the slide in the after deck.</param>
/// <param name="Method">How the pair was matched.</param>
/// <param name="Score">The similarity score of a <see cref="SlideMatchMethod.Similarity"/> pair; 1 for a pair matched by an ID, which is not scored.</param>
internal readonly record struct SlideMatch(int BeforeIndex, int AfterIndex, SlideMatchMethod Method, double Score);

/// <summary>
/// The result of slide matching: the pairs, the slides of each deck that have no partner, the pairs whose relative order changed and the
/// slide-level <see cref="DiffChange"/> entries.
/// </summary>
internal sealed class SlideMatchResult
{
    internal SlideMatchResult(
        IReadOnlyList<Slide> before,
        IReadOnlyList<Slide> after,
        SlideMatch[] matches,
        int[] afterOfBefore,
        int[] beforeOfAfter,
        bool[] movedAfter,
        SlideMatchLimit limit,
        DiffChange[] changes)
    {
        Before = before;
        After = after;
        Matches = new ReadOnlyCollection<SlideMatch>(matches);
        AfterOfBefore = new ReadOnlyCollection<int>(afterOfBefore);
        BeforeOfAfter = new ReadOnlyCollection<int>(beforeOfAfter);
        MovedAfter = new ReadOnlyCollection<bool>(movedAfter);
        Limit = limit;
        Changes = new ReadOnlyCollection<DiffChange>(changes);
    }

    /// <summary>Gets the slides of the before deck, in order, as they were when matching ran.</summary>
    internal IReadOnlyList<Slide> Before { get; }

    /// <summary>Gets the slides of the after deck, in order, as they were when matching ran.</summary>
    internal IReadOnlyList<Slide> After { get; }

    /// <summary>Gets the matched pairs in the order of the after deck.</summary>
    internal IReadOnlyList<SlideMatch> Matches { get; }

    /// <summary>Gets, for each before slide, the index of its partner in the after deck, or -1 when it was removed.</summary>
    internal IReadOnlyList<int> AfterOfBefore { get; }

    /// <summary>Gets, for each after slide, the index of its partner in the before deck, or -1 when it was added.</summary>
    internal IReadOnlyList<int> BeforeOfAfter { get; }

    /// <summary>Gets, for each after slide, whether it is matched and its relative order among the matched slides changed.</summary>
    internal IReadOnlyList<bool> MovedAfter { get; }

    /// <summary>Gets the limit that made matching skip the similarity stage, or <see cref="SlideMatchLimit.None"/>.</summary>
    internal SlideMatchLimit Limit { get; }

    /// <summary>
    /// Gets the slide changes: <see cref="DiffChangeKind.Added"/> and <see cref="DiffChangeKind.Moved"/> in the order of the after deck,
    /// then <see cref="DiffChangeKind.Removed"/> in the order of the before deck.
    /// </summary>
    internal IReadOnlyList<DiffChange> Changes { get; }
}

/// <summary>
/// Matches the slides of two decks (spec 40 FR-ENH-002, section 6): by slide ID, then by creation ID, then by content similarity with a
/// Hungarian assignment over the slides that are left, accepting pairs whose score meets <see cref="DiffOptions.SimilarityThreshold"/>.
/// Slides without a partner are <see cref="DiffChangeKind.Added"/> or <see cref="DiffChangeKind.Removed"/>; matched slides whose relative
/// order changed are <see cref="DiffChangeKind.Moved"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stages.</b> (1) Slides with the same <see cref="Slide.Id"/> match, unless both have a creation ID and the creation IDs differ: then they
/// are different slides that happen to share a number, as in two decks built independently, and they go on to the next stages.
/// (2) Of the slides left, slides with the same <see cref="SlideBase.CreationId"/> match when that creation ID belongs to exactly one unmatched
/// slide of each deck; a creation ID shared by several slides (a copy that kept it) identifies none of them, and they go on to similarity.
/// (3) The slides left are compared pairwise with <see cref="Similarity"/>; a pair is a candidate when its score meets the threshold. The
/// candidates split into connected components (slides linked by candidate pairs), and the Hungarian method finds, in each component, the
/// assignment with the largest total score. Only candidate pairs are accepted.
/// </para>
/// <para>
/// <b>Features of a slide.</b> The text is the agent text (spec 11 section 6.5) of every shape of the slide that hosts a text body, nested
/// shapes included, in document order; each body gives its own shingles. The kind and style tokens are the kind of every shape with its
/// placeholder type. The geometry is the occupancy of the shape boxes over the slide area; the shape model has no frames yet (S09.02,
/// S09.06), so every slide has an empty grid and the geometry part is 1 for every pair until the frames exist.
/// </para>
/// <para>
/// <b>Moves.</b> The matched pairs are read in before order; the longest run of them whose after indices increase keeps its relative order,
/// and every other matched after slide is moved. The run is found by patience sorting, which on a tie keeps the run that ends with the
/// smallest after indices, so a swap of two neighbours reports the slide that went down as moved.
/// </para>
/// <para>
/// <b>Limits (FR-ENH-405).</b> When a deck has more slides than the slide limit, or the slides left after the ID stages give more cells
/// (rows times columns) than the cell limit, the similarity stage is skipped: matching falls back to the IDs, the slides left are added or
/// removed, and <see cref="SlideMatchResult.Limit"/> names the limit for the warning of the diff engine (T40.01.06).
/// </para>
/// <para>
/// <b>Determinism and cost.</b> Dictionaries serve lookups only and are never enumerated; slides, pairs, components and changes are visited
/// in document order, scores are scaled to integers before the assignment, and the assignment breaks ties by index. For <i>B</i> and
/// <i>A</i> slides, the ID stages take O(<i>B</i> + <i>A</i>) expected time. The similarity stage takes O(<i>T</i> log <i>T</i>) to build the
/// features of the <i>R</i> and <i>C</i> slides left from their <i>T</i> words, O(<i>R</i>·<i>C</i>) to score the pairs (the geometry and kind
/// parts are bounded bit and token operations, and the text part, a merge of the two sorted shingle sets, runs only for pairs that pass the
/// size filter of <see cref="Similarity.TryScore"/>), and O(Σ <i>r</i>ₖ²·<i>c</i>ₖ) for the assignments of the components, at most
/// O(min(<i>R</i>, <i>C</i>)²·max(<i>R</i>, <i>C</i>)). The cell limit bounds <i>R</i>·<i>C</i> (1,000,000 by default), and with it every
/// term. The moves take O(<i>M</i> log <i>M</i>) for <i>M</i> pairs. Nothing in either deck is changed.
/// </para>
/// </remarks>
internal static class SlideMatcher
{
    /// <summary>The default largest number of slides in a deck for similarity matching (FR-ENH-405).</summary>
    internal const int DefaultMaxSlidesPerDeck = 2_000;

    /// <summary>The default largest number of similarity cells (FR-ENH-405).</summary>
    internal const long DefaultMaxSimilarityCells = 1_000_000;

    // Scores from 0 to 1 become integers from 1 to 2^30 + 1 for the assignment; non-candidates weigh 0, so a candidate always counts.
    private const double WeightScale = 1 << 30;

    /// <summary>Matches the slides of two decks with the default limits.</summary>
    /// <param name="before">The before deck.</param>
    /// <param name="after">The after deck.</param>
    /// <param name="options">The diff options: the similarity threshold and the case sensitivity of text.</param>
    /// <returns>The result.</returns>
    internal static SlideMatchResult Match(Presentation before, Presentation after, DiffOptions options)
    {
        return Match(before, after, options, DefaultMaxSlidesPerDeck, DefaultMaxSimilarityCells);
    }

    /// <summary>Matches the slides of two decks.</summary>
    /// <param name="before">The before deck.</param>
    /// <param name="after">The after deck.</param>
    /// <param name="options">The diff options: the similarity threshold and the case sensitivity of text.</param>
    /// <param name="maxSlidesPerDeck">The largest number of slides in a deck for which the similarity stage runs.</param>
    /// <param name="maxSimilarityCells">The largest number of unmatched before slides times unmatched after slides for which it runs.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is negative.</exception>
    internal static SlideMatchResult Match(Presentation before, Presentation after, DiffOptions options, int maxSlidesPerDeck, long maxSimilarityCells)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(maxSlidesPerDeck);
        ArgumentOutOfRangeException.ThrowIfNegative(maxSimilarityCells);

        Slide[] beforeSlides = [.. before.Slides];
        Slide[] afterSlides = [.. after.Slides];
        var state = new MatchState(beforeSlides.Length, afterSlides.Length);

        MatchByIds(beforeSlides, afterSlides, state);
        MatchByCreationIds(beforeSlides, afterSlides, state);

        SlideMatchLimit limit = SlideMatchLimit.None;
        if (beforeSlides.Length > maxSlidesPerDeck || afterSlides.Length > maxSlidesPerDeck)
        {
            limit = SlideMatchLimit.SlidesPerDeck;
        }
        else
        {
            int[] rows = Unmatched(state.AfterOfBefore);
            int[] columns = Unmatched(state.BeforeOfAfter);
            if ((long)rows.Length * columns.Length > maxSimilarityCells)
            {
                limit = SlideMatchLimit.SimilarityCells;
            }
            else if (rows.Length > 0 && columns.Length > 0)
            {
                MatchBySimilarity(before, after, beforeSlides, afterSlides, rows, columns, options, state);
            }
        }

        bool[] moved = FindMoves(state.BeforeOfAfter, state.AfterOfBefore);
        return new SlideMatchResult(
            beforeSlides,
            afterSlides,
            state.CollectMatches(),
            state.AfterOfBefore,
            state.BeforeOfAfter,
            moved,
            limit,
            CreateChanges(beforeSlides, afterSlides, state, moved));
    }

    private static void MatchByIds(Slide[] before, Slide[] after, MatchState state)
    {
        // Slide IDs are unique in a deck (INV-DOM-2); should a damaged deck repeat one, its first slide keeps it.
        var afterById = new Dictionary<uint, int>(after.Length);
        for (int j = 0; j < after.Length; j++)
        {
            afterById.TryAdd(after[j].Id, j);
        }

        for (int i = 0; i < before.Length; i++)
        {
            if (afterById.TryGetValue(before[i].Id, out int j)
                && state.BeforeOfAfter[j] < 0
                && !(before[i].CreationId is uint beforeCreation && after[j].CreationId is uint afterCreation && beforeCreation != afterCreation))
            {
                state.Pair(i, j, SlideMatchMethod.Id, 1.0);
            }
        }
    }

    private static void MatchByCreationIds(Slide[] before, Slide[] after, MatchState state)
    {
        // For each creation ID of an unmatched after slide: the index of that slide, or -1 when several unmatched after slides have it.
        var afterByCreation = new Dictionary<uint, int>();
        for (int j = 0; j < after.Length; j++)
        {
            if (state.BeforeOfAfter[j] < 0 && after[j].CreationId is uint creation)
            {
                afterByCreation[creation] = afterByCreation.ContainsKey(creation) ? -1 : j;
            }
        }

        // The same for the unmatched before slides.
        var beforeByCreation = new Dictionary<uint, int>();
        for (int i = 0; i < before.Length; i++)
        {
            if (state.AfterOfBefore[i] < 0 && before[i].CreationId is uint creation)
            {
                beforeByCreation[creation] = beforeByCreation.ContainsKey(creation) ? -1 : i;
            }
        }

        for (int i = 0; i < before.Length; i++)
        {
            if (state.AfterOfBefore[i] < 0
                && before[i].CreationId is uint creation
                && beforeByCreation[creation] == i
                && afterByCreation.TryGetValue(creation, out int j)
                && j >= 0)
            {
                state.Pair(i, j, SlideMatchMethod.CreationId, 1.0);
            }
        }
    }

    private static void MatchBySimilarity(
        Presentation beforeDeck,
        Presentation afterDeck,
        Slide[] before,
        Slide[] after,
        int[] rows,
        int[] columns,
        DiffOptions options,
        MatchState state)
    {
        Similarity.Features[] rowFeatures = ExtractFeatures(beforeDeck, before, rows, options.CaseSensitive);
        Similarity.Features[] columnFeatures = ExtractFeatures(afterDeck, after, columns, options.CaseSensitive);

        // The candidate pairs in row-major order, and the components they link: rows are nodes 0..R-1, columns R..R+C-1.
        var candidates = new List<Candidate>();
        var components = new DisjointSets(rows.Length + columns.Length);
        for (int r = 0; r < rows.Length; r++)
        {
            for (int c = 0; c < columns.Length; c++)
            {
                if (Similarity.TryScore(rowFeatures[r], columnFeatures[c], options.SimilarityThreshold, out double score))
                {
                    candidates.Add(new Candidate(r, c, score));
                    components.Union(r, rows.Length + c);
                }
            }
        }

        foreach ((int r, int c, double score) in Assign(candidates, components, rows.Length, columns.Length))
        {
            state.Pair(rows[r], columns[c], SlideMatchMethod.Similarity, score);
        }
    }

    /// <summary>
    /// Chooses among candidate pairs the assignment with the largest total score, component by component (also used by
    /// <see cref="ShapeMatcher"/>).
    /// </summary>
    /// <param name="candidates">The candidate pairs in row-major order, all with scores that meet the threshold.</param>
    /// <param name="components">The sets over rows 0 to R-1 and columns R to R+C-1 that the candidates link.</param>
    /// <param name="rowCount">R.</param>
    /// <param name="columnCount">C.</param>
    /// <returns>The chosen pairs, component by component.</returns>
    internal static List<Candidate> Assign(List<Candidate> candidates, DisjointSets components, int rowCount, int columnCount)
    {
        var chosen = new List<Candidate>();
        foreach (Component component in Component.Collect(candidates, components, rowCount, columnCount))
        {
            AssignComponent(component, chosen);
        }

        return chosen;
    }

    private static void AssignComponent(Component component, List<Candidate> chosen)
    {
        int height = component.Rows.Count;
        int width = component.Columns.Count;
        long[] weights = new long[height * width];
        foreach (Candidate candidate in component.Candidates)
        {
            int cell = (component.LocalRow(candidate.Row) * width) + component.LocalColumn(candidate.Column);
            weights[cell] = (long)Math.Round(candidate.Score * WeightScale, MidpointRounding.ToEven) + 1;
        }

        int[] assignment = HungarianAssignment.Maximize(weights, height, width);
        for (int r = 0; r < height; r++)
        {
            int c = assignment[r];
            if (c >= 0 && weights[(r * width) + c] > 0)
            {
                int row = component.Rows[r];
                int column = component.Columns[c];
                chosen.Add(new Candidate(row, column, component.ScoreOf(row, column)));
            }
        }
    }

    private static Similarity.Features[] ExtractFeatures(Presentation deck, Slide[] slides, int[] indices, bool caseSensitive)
    {
        SlideSize size = deck.SlideSize;
        var features = new Similarity.Features[indices.Length];
        for (int k = 0; k < indices.Length; k++)
        {
            var builder = new Similarity.FeatureBuilder(caseSensitive, size.Width.Emu, size.Height.Emu);
            foreach (Shape shape in slides[indices[k]].Shapes.Descendants())
            {
                builder.AddKindToken(KindToken(shape));
                AddShapeText(builder, shape);

                // The shape boxes join the grid here once shapes have frames (S09.02, S09.06).
            }

            features[k] = builder.Build();
        }

        return features;
    }

    /// <summary>Adds the text a shape itself shows: its text body or the cells of its table, not the text of nested shapes.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="shape">The shape.</param>
    internal static void AddShapeText(Similarity.FeatureBuilder builder, Shape shape)
    {
        if (shape is ITextBodyOwner { TextBody: { } body })
        {
            builder.AddText(AgentText.GetText(body));
        }
        else if (shape is Table table)
        {
            // The text that the table shows: its cells row by row, without the continuation cells of merged areas.
            foreach (TableCell cell in TableText.CellsWithText(table, includeContinuations: false))
            {
                builder.AddText(AgentText.GetText(cell.TextBody!));
            }
        }
    }

    /// <summary>Gets the kind of a shape and the type of its placeholder (0 for none) in one token.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The token.</returns>
    internal static int KindToken(Shape shape)
    {
        int placeholder = shape.Placeholder is { } declared ? (int)declared.Type + 1 : 0;
        return (((int)shape.Kind + 1) << 16) | (placeholder & 0xFFFF);
    }

    private static int[] Unmatched(int[] partners)
    {
        int count = 0;
        foreach (int partner in partners)
        {
            if (partner < 0)
            {
                count++;
            }
        }

        int[] indices = new int[count];
        int next = 0;
        for (int k = 0; k < partners.Length; k++)
        {
            if (partners[k] < 0)
            {
                indices[next++] = k;
            }
        }

        return indices;
    }

    // Marks the matched after slides outside the longest run of pairs (in before order) whose after indices increase.
    private static bool[] FindMoves(int[] beforeOfAfter, int[] afterOfBefore)
    {
        var sequence = new List<int>();
        foreach (int j in afterOfBefore)
        {
            if (j >= 0)
            {
                sequence.Add(j);
            }
        }

        bool[] moved = new bool[beforeOfAfter.Length];
        foreach (int j in OutOfOrder(sequence))
        {
            moved[j] = true;
        }

        return moved;
    }

    /// <summary>
    /// Gets the values of a sequence of distinct numbers that lie outside its longest increasing run; on a tie the run that ends with the
    /// smallest numbers is kept (also used by <see cref="ShapeMatcher"/>).
    /// </summary>
    /// <param name="sequence">The after positions of pairs, in before order.</param>
    /// <returns>The positions that moved, ascending.</returns>
    internal static SortedSet<int> OutOfOrder(List<int> sequence)
    {
        // Patience sorting: tails[k] is the position in the sequence of the smallest tail of an increasing run of length k + 1.
        int[] tails = new int[sequence.Count];
        int[] previous = new int[sequence.Count];
        int length = 0;
        for (int k = 0; k < sequence.Count; k++)
        {
            int low = 0;
            int high = length;
            while (low < high)
            {
                int middle = (low + high) >>> 1;
                if (sequence[tails[middle]] < sequence[k])
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            previous[k] = low > 0 ? tails[low - 1] : -1;
            tails[low] = k;
            if (low == length)
            {
                length++;
            }
        }

        var moved = new SortedSet<int>(sequence);
        for (int k = length > 0 ? tails[length - 1] : -1; k >= 0; k = previous[k])
        {
            moved.Remove(sequence[k]);
        }

        return moved;
    }

    private static DiffChange[] CreateChanges(Slide[] before, Slide[] after, MatchState state, bool[] moved)
    {
        var changes = new List<DiffChange>();
        for (int j = 0; j < after.Length; j++)
        {
            int i = state.BeforeOfAfter[j];
            if (i < 0)
            {
                changes.Add(DiffChange.Added(DiffElementKind.Slide, ElementRef.Of(after[j])));
            }
            else if (moved[j])
            {
                using var beforeIndex = JsonDocument.Parse(i.ToString(CultureInfo.InvariantCulture));
                using var afterIndex = JsonDocument.Parse(j.ToString(CultureInfo.InvariantCulture));
                changes.Add(DiffChange.Moved(DiffElementKind.Slide, ElementRef.Of(before[i]), ElementRef.Of(after[j]), beforeIndex.RootElement, afterIndex.RootElement));
            }
        }

        for (int i = 0; i < before.Length; i++)
        {
            if (state.AfterOfBefore[i] < 0)
            {
                changes.Add(DiffChange.Removed(DiffElementKind.Slide, ElementRef.Of(before[i])));
            }
        }

        return [.. changes];
    }

    /// <summary>A pair that meets the threshold.</summary>
    internal readonly record struct Candidate(int Row, int Column, double Score);

    // The partners found so far, with the method and score of each pair indexed by the after slide.
    private sealed class MatchState
    {
        internal MatchState(int beforeCount, int afterCount)
        {
            AfterOfBefore = new int[beforeCount];
            BeforeOfAfter = new int[afterCount];
            Methods = new SlideMatchMethod[afterCount];
            Scores = new double[afterCount];
            AfterOfBefore.AsSpan().Fill(-1);
            BeforeOfAfter.AsSpan().Fill(-1);
        }

        internal int[] AfterOfBefore { get; }

        internal int[] BeforeOfAfter { get; }

        private SlideMatchMethod[] Methods { get; }

        private double[] Scores { get; }

        internal void Pair(int beforeIndex, int afterIndex, SlideMatchMethod method, double score)
        {
            AfterOfBefore[beforeIndex] = afterIndex;
            BeforeOfAfter[afterIndex] = beforeIndex;
            Methods[afterIndex] = method;
            Scores[afterIndex] = score;
        }

        internal SlideMatch[] CollectMatches()
        {
            var matches = new List<SlideMatch>();
            for (int j = 0; j < BeforeOfAfter.Length; j++)
            {
                if (BeforeOfAfter[j] >= 0)
                {
                    matches.Add(new SlideMatch(BeforeOfAfter[j], j, Methods[j], Scores[j]));
                }
            }

            return [.. matches];
        }
    }

    // Union-find with path halving and union by index (the smaller root wins), so the roots do not depend on the order of unions.
    internal sealed class DisjointSets
    {
        private readonly int[] _parent;

        internal DisjointSets(int count)
        {
            _parent = new int[count];
            for (int k = 0; k < count; k++)
            {
                _parent[k] = k;
            }
        }

        internal int Find(int node)
        {
            while (_parent[node] != node)
            {
                _parent[node] = _parent[_parent[node]];
                node = _parent[node];
            }

            return node;
        }

        internal void Union(int a, int b)
        {
            int rootA = Find(a);
            int rootB = Find(b);
            if (rootA < rootB)
            {
                _parent[rootB] = rootA;
            }
            else if (rootB < rootA)
            {
                _parent[rootA] = rootB;
            }
        }
    }

    // The rows, columns and candidates of one connected component, with the local index of each row and column.
    private sealed class Component
    {
        private readonly Dictionary<int, int> _localRows = [];
        private readonly Dictionary<int, int> _localColumns = [];
        private readonly Dictionary<(int Row, int Column), double> _scores = [];

        internal List<int> Rows { get; } = [];

        internal List<int> Columns { get; } = [];

        internal List<Candidate> Candidates { get; } = [];

        // The components in the order of their first row; rows, columns and candidates ascending within each.
        internal static List<Component> Collect(List<Candidate> candidates, DisjointSets sets, int rowCount, int columnCount)
        {
            var byRoot = new Dictionary<int, Component>();
            var ordered = new List<Component>();
            bool[] seenRow = new bool[rowCount];
            bool[] seenColumn = new bool[columnCount];
            foreach (Candidate candidate in candidates)
            {
                int root = sets.Find(candidate.Row);
                if (!byRoot.TryGetValue(root, out Component? component))
                {
                    component = new Component();
                    byRoot.Add(root, component);
                    ordered.Add(component);
                }

                component.Candidates.Add(candidate);
                component._scores.Add((candidate.Row, candidate.Column), candidate.Score);
                if (!seenRow[candidate.Row])
                {
                    seenRow[candidate.Row] = true;
                    component.Rows.Add(candidate.Row);
                }

                if (!seenColumn[candidate.Column])
                {
                    seenColumn[candidate.Column] = true;
                    component.Columns.Add(candidate.Column);
                }
            }

            foreach (Component component in ordered)
            {
                component.Columns.Sort();
                for (int k = 0; k < component.Rows.Count; k++)
                {
                    component._localRows.Add(component.Rows[k], k);
                }

                for (int k = 0; k < component.Columns.Count; k++)
                {
                    component._localColumns.Add(component.Columns[k], k);
                }
            }

            return ordered;
        }

        internal int LocalRow(int row)
        {
            return _localRows[row];
        }

        internal int LocalColumn(int column)
        {
            return _localColumns[column];
        }

        internal double ScoreOf(int row, int column)
        {
            return _scores[(row, column)];
        }
    }
}
