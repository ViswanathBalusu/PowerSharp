// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>Applies a lookup of the lookup list at the cursor of the buffer, for the sequence lookup records of a matched context.</summary>
internal interface ILookupRecursion
{
    /// <summary>
    /// Applies the first subtable of a lookup that applies at the cursor, once, with the lookup's own flags and the mask of the calling
    /// lookup; the caller counts the nesting level.
    /// </summary>
    /// <param name="lookupIndex">The index of the lookup in the lookup list.</param>
    /// <returns><see langword="true"/> when a subtable applied.</returns>
    bool Recurse(int lookupIndex);
}

/// <summary>
/// One sequence of a context rule to match glyph by glyph (OpenType 1.9.1, "Sequence context" and "Chained sequence context"): glyph IDs
/// (format 1), classes of a class definition (format 2) or coverage tables (format 3).
/// </summary>
internal readonly struct SequencePattern
{
    private readonly UInt16Array _values;
    private readonly ClassDefinition? _classes;
    private readonly IReadOnlyList<CoverageTable>? _coverages;
    private readonly int _first;

    private SequencePattern(UInt16Array values, ClassDefinition? classes, IReadOnlyList<CoverageTable>? coverages, int first, int count)
    {
        _values = values;
        _classes = classes;
        _coverages = coverages;
        _first = first;
        Count = count;
    }

    /// <summary>Gets the number of elements.</summary>
    public int Count { get; }

    /// <summary>Makes a sequence of glyph IDs.</summary>
    /// <param name="glyphs">The glyph IDs.</param>
    /// <returns>The sequence.</returns>
    public static SequencePattern OfGlyphs(UInt16Array glyphs)
    {
        return new SequencePattern(glyphs, null, null, 0, glyphs.Count);
    }

    /// <summary>Makes a sequence of classes.</summary>
    /// <param name="classes">The class values.</param>
    /// <param name="definition">The class definition the glyphs are classified by.</param>
    /// <returns>The sequence.</returns>
    public static SequencePattern OfClasses(UInt16Array classes, ClassDefinition definition)
    {
        return new SequencePattern(classes, definition, null, 0, classes.Count);
    }

    /// <summary>Makes a sequence of coverage tables.</summary>
    /// <param name="coverages">The coverage tables.</param>
    /// <param name="first">The first table of the sequence: 1 for an input sequence, whose first table the cursor glyph has matched already.</param>
    /// <returns>The sequence.</returns>
    public static SequencePattern OfCoverages(IReadOnlyList<CoverageTable> coverages, int first)
    {
        return new SequencePattern(default, null, coverages, first, Math.Max(coverages.Count - first, 0));
    }

    /// <summary>Tells whether a glyph matches an element.</summary>
    /// <param name="index">The index of the element, less than <see cref="Count"/>.</param>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns><see langword="true"/> when the glyph matches.</returns>
    public bool Matches(int index, ushort glyph)
    {
        if (_coverages is not null)
        {
            return _coverages[_first + index].Contains(glyph);
        }

        return _classes is not null ? _classes.GetClass(glyph) == _values[index] : _values[index] == glyph;
    }
}

/// <summary>
/// Matches the sequences of contextual lookups against a <see cref="ShapingBuffer"/> and applies their sequence lookup records (OpenType
/// 1.9.1, "Sequence context", "Chained sequence context" and "Lookup flags"; chapter 12 FR-LYT-142). Shared by GSUB (ligature
/// components and types 5, 6 and 8) and GPOS.
/// </summary>
/// <remarks>
/// <para>
/// A sequence is matched glyph by glyph from the cursor: forward through the input not read yet for input and lookahead sequences, backward
/// through the output written so far for backtrack sequences. A glyph the lookup flags ignore (<see cref="Filter"/>) is passed over. A
/// default-ignorable character is passed over too unless it matches the element itself, except a zero width non-joiner (U+200C) in an
/// input sequence of GSUB, which blocks the match (it exists to prevent ligatures), and the hidden characters (U+034F COMBINING GRAPHEME
/// JOINER, the Mongolian free variation selectors U+180B to U+180D and U+180F, tag characters U+E0020 to U+E007F), which take part in GSUB
/// matches. A glyph of an input sequence must carry the mask of the lookup (<see cref="LookupMask"/>); backtrack and lookahead glyphs need
/// not.
/// </para>
/// <para>
/// The glyphs of an input sequence must not belong to different components of an earlier ligature: when the first glyph is a mark
/// attached to a component of a ligature, the others must be attached to the same component, unless that ligature itself is ignored by
/// the lookup flags; when it is not, the others must not be attached to a component of another ligature.
/// </para>
/// <para>
/// Matched lookup records apply in their order, each at the current position of its sequence index, which follows the glyphs that earlier
/// records added or removed. Nesting stops at <c>Shaping.MaxNestingLevel</c> (64) levels; every rule tried and every nested lookup counts
/// as a shaping operation (<see cref="ShapingBuffer.TryCountOperation"/>).
/// </para>
/// <para>
/// The matcher keeps the window of glyphs a match looked at, from the earliest backtrack glyph to the last input or lookahead glyph
/// (<see cref="BeginWindow"/>, <see cref="EndWindow"/>), for the safe-to-break flags (<see cref="SafeToBreak"/>, FR-LYT-150): a rule ends
/// its window before its lookup records apply, so nested lookups record their own.
/// </para>
/// </remarks>
internal sealed class ContextMatcher
{
    /// <summary>The most nested contextual lookups: <c>Shaping.MaxNestingLevel</c> (chapter 12 section 8.2).</summary>
    public const int MaxNestingLevel = TextLimits.ShapingMaxNestingLevel;

    private const int ZeroWidthNonJoiner = 0x200C;
    private const int ZeroWidthJoiner = 0x200D;
    private const int MinimumPositions = 16;

    private readonly ShapingBuffer _buffer;
    private readonly ILookupRecursion _recursion;
    private readonly bool _substitution;
    private int _windowStart;
    private int _windowEnd;

    /// <summary>Initializes a matcher.</summary>
    /// <param name="buffer">The buffer.</param>
    /// <param name="recursion">Applies nested lookups.</param>
    /// <param name="substitution"><see langword="true"/> for GSUB, <see langword="false"/> for GPOS, which passes over every default-ignorable character.</param>
    public ContextMatcher(ShapingBuffer buffer, ILookupRecursion recursion, bool substitution)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(recursion);
        _buffer = buffer;
        _recursion = recursion;
        _substitution = substitution;
    }

    /// <summary>Gets or sets the mask of the lookup being applied: input glyphs must share a bit with it.</summary>
    public uint LookupMask { get; set; }

    /// <summary>Gets or sets a value indicating whether ZWJ and ZWNJ in an input sequence take part in the match (<see cref="FeatureFlags.ManualJoiners"/>).</summary>
    public bool ManualJoiners { get; set; }

    /// <summary>Gets or sets the flags of the lookup being applied (a nested lookup sets its own while it applies).</summary>
    public LookupFlagFilter Filter { get; set; }

    /// <summary>Gets or sets the nesting level: 0 for a lookup of the feature plan, one more for each nested lookup.</summary>
    public int NestingLevel { get; set; }

    /// <summary>Starts the window of a match at the glyph at the cursor (see <see cref="SafeToBreak"/>).</summary>
    public void BeginWindow()
    {
        _windowStart = _buffer.BacktrackLength;
        _windowEnd = _windowStart + 1;
    }

    /// <summary>Ends the window of a match: its glyphs after a cluster boundary become unsafe to concatenate, and to break when the match applies.</summary>
    /// <param name="applied"><see langword="true"/> when the match succeeded and its substitution or positioning applies.</param>
    public void EndWindow(bool applied)
    {
        SafeToBreak.Mark(_buffer, _windowStart, _windowEnd, applied);
    }

    /// <summary>Tells whether a sequence may pass over a glyph.</summary>
    /// <param name="info">The glyph.</param>
    /// <param name="context"><see langword="true"/> for a backtrack or lookahead sequence, <see langword="false"/> for an input sequence.</param>
    /// <returns>The decision.</returns>
    public SkipDecision MaySkip(in GlyphInfo info, bool context)
    {
        if (Filter.Ignores(info))
        {
            return SkipDecision.Yes;
        }

        if ((info.Properties & GlyphProperties.DefaultIgnorable) == 0)
        {
            return SkipDecision.No;
        }

        if (!_substitution)
        {
            return SkipDecision.Maybe;
        }

        int codePoint = info.CodePoint;
        if (ManualJoiners && codePoint == ZeroWidthJoiner && !context)
        {
            return SkipDecision.No;
        }

        return (codePoint == ZeroWidthNonJoiner && !context) || IsHidden(codePoint) ? SkipDecision.No : SkipDecision.Maybe;
    }

    /// <summary>
    /// Matches an input sequence after the glyph at the cursor, which the caller has matched.
    /// </summary>
    /// <param name="input">The elements after the first.</param>
    /// <param name="positions">Receives the indexes in <see cref="ShapingBuffer.Info"/> of the matched glyphs, the cursor first; at least <c>input.Count + 1</c> long.</param>
    /// <param name="end">The index after the last matched glyph.</param>
    /// <param name="components">The number of ligature components of the matched glyphs (<see cref="GlyphInfo.Components"/>).</param>
    /// <returns><see langword="true"/> when the sequence matches.</returns>
    public bool MatchInput(in SequencePattern input, Span<int> positions, out int end, out int components)
    {
        Span<GlyphInfo> info = _buffer.Info;
        int position = _buffer.Index;
        ref readonly GlyphInfo first = ref info[position];
        positions[0] = position;
        components = first.Components;
        end = position + 1;
        int firstLigatureId = first.LigatureId;
        int firstComponent = first.LigatureComponent;
        bool? ligatureBaseIgnored = null;
        int count = input.Count + 1;
        for (int i = 1; i < count; i++)
        {
            if (!Next(info, ref position, input, i - 1, count - i, false))
            {
                return false;
            }

            positions[i] = position;
            ref readonly GlyphInfo glyph = ref info[position];
            if (firstLigatureId != 0 && firstComponent != 0)
            {
                if (firstLigatureId != glyph.LigatureId || firstComponent != glyph.LigatureComponent)
                {
                    ligatureBaseIgnored ??= IsLigatureBaseIgnored(firstLigatureId);
                    if (!ligatureBaseIgnored.Value)
                    {
                        return false;
                    }
                }
            }
            else if (glyph.LigatureId != 0 && glyph.LigatureComponent != 0 && glyph.LigatureId != firstLigatureId)
            {
                return false;
            }

            components += glyph.Components;
        }

        end = position + 1;
        return true;
    }

    /// <summary>Matches a backtrack sequence, nearest glyph first, before the cursor.</summary>
    /// <param name="backtrack">The sequence.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    public bool MatchBacktrack(in SequencePattern backtrack)
    {
        int position = _buffer.BacktrackLength;
        for (int i = 0; i < backtrack.Count; i++)
        {
            if (!Previous(ref position, backtrack, i, backtrack.Count - i))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Matches a lookahead sequence after a matched input sequence.</summary>
    /// <param name="lookahead">The sequence.</param>
    /// <param name="end">The index after the last glyph of the input sequence.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    public bool MatchLookahead(in SequencePattern lookahead, int end)
    {
        Span<GlyphInfo> info = _buffer.Info;
        int position = end - 1;
        for (int i = 0; i < lookahead.Count; i++)
        {
            if (!Next(info, ref position, lookahead, i, lookahead.Count - i, true))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Applies a sequence context or chained sequence context subtable at the cursor (GSUB types 5 and 6, GPOS types 7 and 8): the first
    /// rule whose sequences match has its lookup records applied, and the cursor moves past the input sequence.
    /// </summary>
    /// <param name="subtable">The subtable.</param>
    /// <param name="coverageIndex">The coverage index of the glyph at the cursor, 0 or more.</param>
    /// <returns><see langword="true"/> when a rule matched.</returns>
    public bool ApplyContext(SequenceContextSubtable subtable, int coverageIndex)
    {
        ArgumentNullException.ThrowIfNull(subtable);
        switch (subtable.ContextFormat)
        {
            case SequenceContextFormat.Glyphs:
                return ApplyRuleSet(subtable, coverageIndex);
            case SequenceContextFormat.Classes:
                return ApplyRuleSet(subtable, subtable.InputClasses.GetClass(_buffer.Current.GlyphId));
            default:
                if (!_buffer.TryCountOperation())
                {
                    return false;
                }

                return ApplyRule(
                    SequencePattern.OfCoverages(subtable.BacktrackCoverages, 0),
                    SequencePattern.OfCoverages(subtable.InputCoverages, 1),
                    SequencePattern.OfCoverages(subtable.LookaheadCoverages, 0),
                    subtable.LookupRecords);
        }
    }

    /// <summary>Matches the sequences of one rule at the cursor and, when they match, applies its lookup records.</summary>
    /// <param name="backtrack">The backtrack sequence.</param>
    /// <param name="input">The input sequence after its first glyph.</param>
    /// <param name="lookahead">The lookahead sequence.</param>
    /// <param name="records">The lookup records.</param>
    /// <returns><see langword="true"/> when the rule matched.</returns>
    public bool ApplyRule(in SequencePattern backtrack, in SequencePattern input, in SequencePattern lookahead, SequenceLookupRecords records)
    {
        int count = input.Count + 1;
        int[] positions = ArrayPool<int>.Shared.Rent(Math.Max(count, MinimumPositions));
        try
        {
            BeginWindow();
            bool matched = MatchInput(input, positions, out int end, out _) && MatchLookahead(lookahead, end) && MatchBacktrack(backtrack);
            EndWindow(matched);
            if (!matched)
            {
                return false;
            }

            ApplyLookupRecords(records, ref positions, count, end);
            return true;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(positions);
        }
    }

    /// <summary>Applies the lookup of a sequence lookup record at the cursor, one nesting level deeper, within the limits.</summary>
    /// <param name="lookupIndex">The lookup index.</param>
    /// <returns><see langword="true"/> when it applied.</returns>
    public bool Recurse(int lookupIndex)
    {
        if (NestingLevel >= MaxNestingLevel || !_buffer.TryCountOperation())
        {
            return false;
        }

        LookupFlagFilter filter = Filter;
        NestingLevel++;
        try
        {
            return _recursion.Recurse(lookupIndex);
        }
        finally
        {
            NestingLevel--;
            Filter = filter;
        }
    }

    /// <summary>
    /// Applies the lookup records of a matched rule: each at the current position of its sequence index, adjusting the positions after it
    /// when a nested lookup changed the number of glyphs, then moves the cursor past the input sequence.
    /// </summary>
    /// <param name="records">The records.</param>
    /// <param name="positions">The matched positions (indexes in <see cref="ShapingBuffer.Info"/>), a pooled array the method may replace with a larger one.</param>
    /// <param name="count">The number of positions.</param>
    /// <param name="end">The index after the last glyph of the input sequence.</param>
    private void ApplyLookupRecords(SequenceLookupRecords records, ref int[] positions, int count, int end)
    {
        ShapingBuffer buffer = _buffer;

        // A record whose index is not a position of the input sequence as matched has no effect, as the parser reported (PS1202).
        int inputLength = count;

        // Positions count from the start of the output from here on: the glyphs written before the cursor plus those read after it.
        int delta = buffer.BacktrackLength - buffer.Index;
        int matchEnd = end + delta;
        for (int j = 0; j < count; j++)
        {
            positions[j] += delta;
        }

        for (int i = 0; i < records.Count && !buffer.LimitExceeded; i++)
        {
            SequenceLookupRecord record = records[i];
            int index = record.SequenceIndex;
            if (index >= inputLength || index >= count)
            {
                continue;
            }

            int length = buffer.BacktrackLength + buffer.LookaheadLength;

            // Earlier nested lookups may have removed the glyphs this record names.
            if (positions[index] >= length || !buffer.MoveTo(positions[index]))
            {
                continue;
            }

            if (!Recurse(record.LookupListIndex))
            {
                continue;
            }

            int change = buffer.BacktrackLength + buffer.LookaheadLength - length;
            if (change == 0)
            {
                continue;
            }

            matchEnd += change;
            if (matchEnd < positions[index])
            {
                // The nested lookup removed glyphs past the end of the sequence; the end never moves before the current position.
                change += positions[index] - matchEnd;
                matchEnd = positions[index];
            }

            int next = index + 1;
            if (change > 0)
            {
                EnsureCapacity(ref positions, count, count + change);
            }
            else
            {
                // Glyphs were removed: they were the positions after the current one, as many as there are.
                change = Math.Max(change, next - count);
                next -= change;
            }

            Array.Copy(positions, next, positions, next + change, count - next);
            next += change;
            count += change;

            // Glyphs added after the current position take the positions after it; the later positions move with them.
            for (int j = index + 1; j < next; j++)
            {
                positions[j] = positions[j - 1] + 1;
            }

            for (; next < count; next++)
            {
                positions[next] += change;
            }
        }

        buffer.MoveTo(Math.Min(matchEnd, buffer.BacktrackLength + buffer.LookaheadLength));
    }

    private static void EnsureCapacity(ref int[] positions, int count, int needed)
    {
        if (positions.Length >= needed)
        {
            return;
        }

        int[] larger = ArrayPool<int>.Shared.Rent(Math.Max(needed, positions.Length * 2));
        Array.Copy(positions, larger, count);
        ArrayPool<int>.Shared.Return(positions);
        positions = larger;
    }

    /// <summary>Tells whether a character is hidden: it takes part in GSUB matches although it is default-ignorable.</summary>
    private static bool IsHidden(int codePoint)
    {
        return codePoint is 0x034F or (>= 0x180B and <= 0x180D) or 0x180F or (>= 0xE0020 and <= 0xE007F);
    }

    private bool ApplyRuleSet(SequenceContextSubtable subtable, int ruleSet)
    {
        int rules = subtable.GetRuleCount(ruleSet);
        bool classes = subtable.ContextFormat == SequenceContextFormat.Classes;
        for (int r = 0; r < rules; r++)
        {
            if (!_buffer.TryCountOperation())
            {
                return false;
            }

            SequenceRule rule = subtable.GetRule(ruleSet, r);
            bool applied = classes
                ? ApplyRule(
                    SequencePattern.OfClasses(rule.Backtrack, subtable.BacktrackClasses),
                    SequencePattern.OfClasses(rule.Input, subtable.InputClasses),
                    SequencePattern.OfClasses(rule.Lookahead, subtable.LookaheadClasses),
                    rule.LookupRecords)
                : ApplyRule(SequencePattern.OfGlyphs(rule.Backtrack), SequencePattern.OfGlyphs(rule.Input), SequencePattern.OfGlyphs(rule.Lookahead), rule.LookupRecords);
            if (applied)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells whether the ligature that a mark is attached to is a glyph the lookup ignores: walks back through the output to the ligature
    /// glyph of that ID (component 0).
    /// </summary>
    private bool IsLigatureBaseIgnored(int ligatureId)
    {
        for (int j = _buffer.BacktrackLength; j > 0; j--)
        {
            ref readonly GlyphInfo glyph = ref _buffer.GetBacktrack(j - 1);
            if (glyph.LigatureId != ligatureId)
            {
                return false;
            }

            if (glyph.LigatureComponent == 0)
            {
                return MaySkip(glyph, false) == SkipDecision.Yes;
            }
        }

        return false;
    }

    /// <summary>Finds the next glyph after <paramref name="position"/> that matches an element, passing over skippable glyphs.</summary>
    private bool Next(Span<GlyphInfo> info, ref int position, in SequencePattern pattern, int element, int remaining, bool context)
    {
        int stop = info.Length - remaining;
        while (position < stop)
        {
            position++;
            _windowEnd = Math.Max(_windowEnd, _buffer.BacktrackLength + (position - _buffer.Index) + 1);
            ref readonly GlyphInfo glyph = ref info[position];
            SkipDecision skip = MaySkip(glyph, context);
            if (skip == SkipDecision.Yes)
            {
                continue;
            }

            if ((context || (glyph.Mask & LookupMask) != 0) && pattern.Matches(element, glyph.GlyphId))
            {
                return true;
            }

            if (skip == SkipDecision.No)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Finds the previous glyph before <paramref name="position"/> in the backtrack that matches an element.</summary>
    private bool Previous(ref int position, in SequencePattern pattern, int element, int remaining)
    {
        int stop = remaining - 1;
        while (position > stop)
        {
            position--;
            _windowStart = Math.Min(_windowStart, position);
            ref readonly GlyphInfo glyph = ref _buffer.GetBacktrack(position);
            SkipDecision skip = MaySkip(glyph, true);
            if (skip == SkipDecision.Yes)
            {
                continue;
            }

            if (pattern.Matches(element, glyph.GlyphId))
            {
                return true;
            }

            if (skip == SkipDecision.No)
            {
                return false;
            }
        }

        return false;
    }
}
