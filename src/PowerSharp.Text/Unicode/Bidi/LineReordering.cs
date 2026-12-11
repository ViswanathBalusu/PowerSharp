// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Text.Unicode;

/// <summary>What rule L1 and the reordering need to know about a UTF-16 code unit besides its level.</summary>
[Flags]
internal enum BidiLineKind : byte
{
    /// <summary>Any other character.</summary>
    None = 0,

    /// <summary>A segment separator or a paragraph separator (class S or B): rule L1 resets it and the white space before it.</summary>
    Separator = 1,

    /// <summary>White space, an isolate formatting character or a character that rule X9 removes: rule L1 resets it at the end of a line or before a separator.</summary>
    Trailing = 2,

    /// <summary>The low surrogate of a valid pair, which stays after its high surrogate when the pair is reordered.</summary>
    LowSurrogate = 4,
}

/// <summary>
/// The per-line rules of UAX #9: rule L1, which resets white space at the end of the line and separators to the paragraph level,
/// and rule L2, which gives the visual order of a line (chapter 12 section 3.4, FR-LYT-102), with the mirroring data of rule L4.
/// </summary>
/// <remarks>
/// <para>
/// Rule L2 reverses, from the highest level of the line down to the lowest odd level, every maximal sequence of characters at that
/// level or higher. This is done in time and space linear in the line, without recursion: the line is cut into runs of one level,
/// the runs are nested into a tree by their levels (a node holds the runs and nested nodes at its level or above), and the visual
/// order is a walk of the tree in which the children of a node at an odd level are visited from the last to the first, and the
/// characters of a run at an odd level from the last to the first. The tree has at most 127 levels of depth.
/// </para>
/// <para>
/// Code points are never split: the two code units of a surrogate pair are placed in logical order whatever the level. The
/// characters that rule X9 removes are placed like any other character; a caller that does not want them drops them from the result.
/// </para>
/// </remarks>
internal static class LineReordering
{
    /// <summary>The longest line that is reordered with memory on the stack.</summary>
    private const int StackLimit = 128;

    /// <summary>The most nodes of the nesting stack: one per level 0 to 126 and the root.</summary>
    private const int MaxDepth = 130;

    /// <summary>Gets what rules L1 and L2 need to know about a character of a Bidi_Class.</summary>
    /// <param name="bidiClass">The original Bidi_Class of the character, not the type after the weak and neutral rules.</param>
    /// <returns>The kind of the character, without <see cref="BidiLineKind.LowSurrogate"/>.</returns>
    public static BidiLineKind GetKind(UcdBidiClass bidiClass)
    {
        if (bidiClass is UcdBidiClass.SegmentSeparator or UcdBidiClass.ParagraphSeparator)
        {
            return BidiLineKind.Separator;
        }

        return bidiClass == UcdBidiClass.WhiteSpace || bidiClass == UcdBidiClass.PopDirectionalIsolate
            || ExplicitLevels.IsIsolateInitiator(bidiClass) || ExplicitLevels.IsRemovedByX9(bidiClass)
            ? BidiLineKind.Trailing
            : BidiLineKind.None;
    }

    /// <summary>
    /// Applies rule L1 to the levels of one line: segment and paragraph separators, and every sequence of white space and isolate
    /// formatting characters before a separator or at the end of the line, take the paragraph level.
    /// </summary>
    /// <param name="kinds">The kind of each character of the line.</param>
    /// <param name="paragraphLevel">The paragraph embedding level.</param>
    /// <param name="levels">The levels of the line after rules I1 and I2, one per entry of <paramref name="kinds"/>; changed in place.</param>
    /// <remarks>The characters that rule X9 removes do not interrupt such a sequence.</remarks>
    public static void ApplyL1(ReadOnlySpan<BidiLineKind> kinds, byte paragraphLevel, Span<byte> levels)
    {
        bool reset = true;
        for (int i = kinds.Length - 1; i >= 0; i--)
        {
            BidiLineKind kind = kinds[i];
            if ((kind & BidiLineKind.Separator) != 0)
            {
                levels[i] = paragraphLevel;
                reset = true;
            }
            else if ((kind & BidiLineKind.Trailing) != 0)
            {
                if (reset)
                {
                    levels[i] = paragraphLevel;
                }
            }
            else
            {
                reset = false;
            }
        }
    }

    /// <summary>Gets the code point that rule L4 shows instead of a character at an odd level.</summary>
    /// <param name="codePoint">The code point of a character that the line shows right to left.</param>
    /// <param name="mirrored">Receives the Bidi_Mirroring_Glyph of the code point.</param>
    /// <returns>
    /// <see langword="true"/> when the character has a mirroring glyph; a character with Bidi_Mirrored but no mirroring glyph is
    /// shown mirrored by the font (the <c>rtlm</c> feature) or by reflecting its outline.
    /// </returns>
    public static bool TryGetMirror(int codePoint, out int mirrored)
    {
        return UnicodeData.TryGetBidiMirroringGlyph(codePoint, out mirrored);
    }

    /// <summary>Gets the visual order of one line by rule L2.</summary>
    /// <param name="levels">The levels of the line after rule L1, one per character.</param>
    /// <param name="kinds">The kind of each character of the line, parallel to <paramref name="levels"/>.</param>
    /// <param name="origin">The number that is added to each index in the result.</param>
    /// <param name="visualToLogical">
    /// Receives, for each visual position from left to right, <paramref name="origin"/> plus the index of the character shown there;
    /// at least as long as <paramref name="levels"/>.
    /// </param>
    public static void Reorder(ReadOnlySpan<byte> levels, ReadOnlySpan<BidiLineKind> kinds, int origin, Span<int> visualToLogical)
    {
        int length = levels.Length;
        int runCount = 0;
        int lowestOdd = int.MaxValue;
        int previous = -1;
        for (int i = 0; i < length; i++)
        {
            int level = levels[i];
            if (level != previous)
            {
                runCount++;
                previous = level;
                if ((level & 1) != 0 && level < lowestOdd)
                {
                    lowestOdd = level;
                }
            }
        }

        if (lowestOdd == int.MaxValue)
        {
            // Every level is even: L2 reverses nothing.
            for (int i = 0; i < length; i++)
            {
                visualToLogical[i] = origin + i;
            }

            return;
        }

        int[]? rented = null;
        int needed = (9 * runCount) + 6;
        Span<int> memory = length <= StackLimit
            ? stackalloc int[needed]
            : (rented = ArrayPool<int>.Shared.Rent(needed));
        try
        {
            ReorderRuns(levels, kinds, origin, lowestOdd, runCount, memory, visualToLogical);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    private static void ReorderRuns(ReadOnlySpan<byte> levels, ReadOnlySpan<BidiLineKind> kinds, int origin, int lowestOdd, int runCount, Span<int> memory, Span<int> output)
    {
        // The runs; the start of the run after the last one is the length of the line.
        Span<int> runStart = memory[..(runCount + 1)];
        Span<int> runLevel = memory.Slice(runCount + 1, runCount);
        int run = -1;
        int previous = -1;
        for (int i = 0; i < levels.Length; i++)
        {
            if (levels[i] != previous)
            {
                previous = levels[i];
                run++;
                runStart[run] = i;
                runLevel[run] = previous;
            }
        }

        runStart[runCount] = levels.Length;

        // The tree: elements 0 to runCount - 1 are runs, runCount + j is node j; node 0 is the root, which is never reversed.
        int elements = (2 * runCount) + 1;
        int nodes = runCount + 1;
        var tree = new RunTree(
            memory.Slice((2 * runCount) + 1, elements),
            memory.Slice((4 * runCount) + 2, elements),
            memory.Slice((6 * runCount) + 3, nodes),
            memory.Slice((7 * runCount) + 4, nodes),
            memory.Slice((8 * runCount) + 5, nodes));
        BuildTree(runLevel, lowestOdd, runCount, tree);
        Walk(runStart, runLevel, kinds, origin, runCount, tree, output);
    }

    /// <summary>Nests the runs by their levels: every run at a level of the lowest odd level or above goes into the node of its level.</summary>
    private static void BuildTree(ReadOnlySpan<int> runLevel, int lowestOdd, int runCount, RunTree tree)
    {
        Span<int> stack = stackalloc int[MaxDepth];
        int top = 0;
        int nodeCount = 1;
        stack[0] = 0;
        for (int r = 0; r < runCount; r++)
        {
            int level = runLevel[r];
            if (level < lowestOdd)
            {
                top = 0;
                tree.Append(0, r);
                continue;
            }

            // Close the nodes above this level; the last one closed is the child of the node that stays open.
            int closed = -1;
            while (top > 0 && tree.Level(stack[top]) > level)
            {
                closed = stack[top--];
            }

            if (top > 0 && tree.Level(stack[top]) == level)
            {
                tree.Append(stack[top], r);
                continue;
            }

            // A new node at this level. The node that was closed last lies in it, as its first element: the node of this
            // level starts where the closed one did.
            int node = nodeCount++;
            tree.SetLevel(node, level);
            int parent = stack[top];
            if (closed >= 0)
            {
                tree.Remove(parent, runCount + closed);
                tree.Append(node, runCount + closed);
            }

            tree.Append(node, r);
            tree.Append(parent, runCount + node);
            stack[++top] = node;
        }
    }

    /// <summary>Writes the visual order: a walk of the tree with an explicit stack, in reverse at odd levels.</summary>
    private static void Walk(ReadOnlySpan<int> runStart, ReadOnlySpan<int> runLevel, ReadOnlySpan<BidiLineKind> kinds, int origin, int runCount, RunTree tree, Span<int> output)
    {
        Span<int> nodeStack = stackalloc int[MaxDepth];
        Span<int> cursors = stackalloc int[MaxDepth];
        int depth = 0;
        int count = 0;
        nodeStack[0] = 0;
        cursors[0] = tree.First(0);
        while (depth >= 0)
        {
            int node = nodeStack[depth];
            int element = cursors[depth];
            if (element < 0)
            {
                depth--;
                continue;
            }

            bool reversed = (tree.Level(node) & 1) != 0;
            cursors[depth] = reversed ? tree.Previous(element) : tree.Next(element);
            if (element >= runCount)
            {
                int child = element - runCount;
                depth++;
                nodeStack[depth] = child;
                cursors[depth] = (tree.Level(child) & 1) != 0 ? tree.Last(child) : tree.First(child);
                continue;
            }

            int start = runStart[element];
            int end = runStart[element + 1];
            if ((runLevel[element] & 1) == 0)
            {
                for (int i = start; i < end; i++)
                {
                    output[count++] = origin + i;
                }

                continue;
            }

            // A run at an odd level goes from its end to its start; a surrogate pair keeps its order.
            for (int i = end - 1; i >= start; i--)
            {
                if ((kinds[i] & BidiLineKind.LowSurrogate) != 0 && i > start)
                {
                    output[count++] = origin + i - 1;
                    output[count++] = origin + i;
                    i--;
                }
                else
                {
                    output[count++] = origin + i;
                }
            }
        }
    }

    /// <summary>The nesting of the runs of a line: ordered children per node, as doubly linked lists in spans.</summary>
    private readonly ref struct RunTree
    {
        private readonly Span<int> _next;
        private readonly Span<int> _previous;
        private readonly Span<int> _level;
        private readonly Span<int> _first;
        private readonly Span<int> _last;

        public RunTree(Span<int> next, Span<int> previous, Span<int> level, Span<int> first, Span<int> last)
        {
            _next = next;
            _previous = previous;
            _level = level;
            _first = first;
            _last = last;
            _next.Fill(-1);
            _previous.Fill(-1);
            _first.Fill(-1);
            _last.Fill(-1);
            _level.Clear();
        }

        public int Level(int node)
        {
            return _level[node];
        }

        public void SetLevel(int node, int level)
        {
            _level[node] = level;
        }

        public int First(int node)
        {
            return _first[node];
        }

        public int Last(int node)
        {
            return _last[node];
        }

        public int Next(int element)
        {
            return _next[element];
        }

        public int Previous(int element)
        {
            return _previous[element];
        }

        /// <summary>Adds an element at the end of the children of a node.</summary>
        public void Append(int node, int element)
        {
            int tail = _last[node];
            _previous[element] = tail;
            _next[element] = -1;
            if (tail >= 0)
            {
                _next[tail] = element;
            }
            else
            {
                _first[node] = element;
            }

            _last[node] = element;
        }

        /// <summary>Takes an element out of the children of a node.</summary>
        public void Remove(int node, int element)
        {
            int before = _previous[element];
            int after = _next[element];
            if (before >= 0)
            {
                _next[before] = after;
            }
            else
            {
                _first[node] = after;
            }

            if (after >= 0)
            {
                _previous[after] = before;
            }
            else
            {
                _last[node] = before;
            }
        }
    }
}
