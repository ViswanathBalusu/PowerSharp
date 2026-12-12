// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// The <c>GSUB</c> closure of a glyph set (chapter 12 section 6.18.4, FR-LYT-358): the glyphs that substitutions can make from the
/// glyphs of a subset, so that shaping the used text with the subset gives the glyphs it gives with the whole font.
/// </summary>
/// <remarks>
/// <para>
/// Starting from the glyph set <c>G</c>, the closure repeats until <c>G</c> stops growing: for every lookup that a feature refers to
/// (a subset request names no scripts or languages, so every feature of every script counts) and every lookup that a context rule of
/// such a lookup calls, it adds the outputs of single, multiple, alternate, ligature and reverse chained single substitutions whose
/// inputs are all in <c>G</c>, and it follows context and chained context rules whose input sequences can be made of glyphs in
/// <c>G</c>. Backtrack and lookahead sequences are not checked, and a lookup that a rule calls is applied to all of <c>G</c>: the
/// closure may keep a glyph that the text cannot reach, never the other way around.
/// </para>
/// <para>
/// Each pass visits every reachable subtable once, so its cost is bounded by the size of the table and the glyph count. A chain of
/// substitutions whose lookups are in reverse order needs one pass per link; the closure stops after <see cref="MaxPasses"/> passes,
/// which no font that is not built against it approaches (chapter 12 section 8.2 catalogues no limit for this; the constant stands in
/// for one).
/// </para>
/// </remarks>
internal static class LayoutClosure
{
    /// <summary>The most passes over the lookups.</summary>
    public const int MaxPasses = 64;

    /// <summary>Adds the closure of a glyph set under a <c>GSUB</c> table to the set.</summary>
    /// <param name="gsub">The table.</param>
    /// <param name="keep">The glyph set: for each glyph of the face, whether it is in the set. Glyphs are added in place.</param>
    public static void Close(GsubTable gsub, bool[] keep)
    {
        ArgumentNullException.ThrowIfNull(gsub);
        ArgumentNullException.ThrowIfNull(keep);
        var state = new ClosureState(gsub, keep);
        FeatureList features = gsub.Features;
        for (int i = 0; i < features.Count; i++)
        {
            if (features.GetFeature(i) is { } feature)
            {
                foreach (ushort lookup in feature.LookupIndices)
                {
                    state.Reach(lookup);
                }
            }
        }

        for (int pass = 0; pass < MaxPasses && state.TakeChanged(); pass++)
        {
            for (int i = 0; i < gsub.LookupCount; i++)
            {
                if (!state.IsReached(i) || gsub.GetLookup(i) is not { } lookup)
                {
                    continue;
                }

                for (int s = 0; s < lookup.SubtableCount; s++)
                {
                    switch (lookup.GetSubtable(s))
                    {
                        case SingleSubstitutionSubtable single:
                            CloseSingle(single, state);
                            break;
                        case SequenceSubstitutionSubtable sequence:
                            CloseSequence(sequence, state);
                            break;
                        case LigatureSubstitutionSubtable ligature:
                            CloseLigature(ligature, state);
                            break;
                        case SequenceContextSubtable context:
                            CloseContext(context, state);
                            break;
                        case ReverseChainSubstitutionSubtable reverse:
                            CloseReverse(reverse, state);
                            break;
                    }
                }
            }
        }
    }

    private static void CloseSingle(SingleSubstitutionSubtable subtable, ClosureState state)
    {
        foreach (ushort glyph in state.Covered(subtable.Coverage))
        {
            if (subtable.TrySubstitute(glyph, out ushort substitute))
            {
                state.Add(substitute);
            }
        }
    }

    private static void CloseSequence(SequenceSubstitutionSubtable subtable, ClosureState state)
    {
        foreach (ushort glyph in state.Covered(subtable.Coverage))
        {
            if (subtable.TryGetGlyphs(glyph, out UInt16Array outputs))
            {
                for (int i = 0; i < outputs.Count; i++)
                {
                    state.Add(outputs[i]);
                }
            }
        }
    }

    private static void CloseLigature(LigatureSubstitutionSubtable subtable, ClosureState state)
    {
        foreach (ushort glyph in state.Covered(subtable.Coverage))
        {
            int index = subtable.Coverage.IndexOf(glyph);
            int count = subtable.GetLigatureCount(index);
            for (int i = 0; i < count; i++)
            {
                LigatureRecord ligature = subtable.GetLigature(index, i);
                if (state.ContainsAll(ligature.Components))
                {
                    state.Add(ligature.Glyph);
                }
            }
        }
    }

    private static void CloseReverse(ReverseChainSubstitutionSubtable subtable, ClosureState state)
    {
        foreach (ushort glyph in state.Covered(subtable.Coverage))
        {
            int index = subtable.Coverage.IndexOf(glyph);
            if (index >= 0 && index < subtable.Substitutes.Count)
            {
                state.Add(subtable.Substitutes[index]);
            }
        }
    }

    private static void CloseContext(SequenceContextSubtable subtable, ClosureState state)
    {
        switch (subtable.ContextFormat)
        {
            case SequenceContextFormat.Glyphs:
                foreach (ushort glyph in state.Covered(subtable.Coverage))
                {
                    int set = subtable.Coverage.IndexOf(glyph);
                    int count = subtable.GetRuleCount(set);
                    for (int r = 0; r < count; r++)
                    {
                        SequenceRule rule = subtable.GetRule(set, r);
                        if (state.ContainsAll(rule.Input))
                        {
                            state.Reach(rule.LookupRecords);
                        }
                    }
                }

                break;

            case SequenceContextFormat.Classes:
                ClassDefinition classes = subtable.InputClasses;
                bool[] present = state.ClassesPresent(classes);
                var firstClasses = new HashSet<int>();
                foreach (ushort glyph in state.Covered(subtable.Coverage))
                {
                    firstClasses.Add(classes.GetClass(glyph));
                }

                foreach (int set in firstClasses)
                {
                    int count = subtable.GetRuleCount(set);
                    for (int r = 0; r < count; r++)
                    {
                        SequenceRule rule = subtable.GetRule(set, r);
                        bool matches = true;
                        for (int i = 0; i < rule.Input.Count && matches; i++)
                        {
                            matches = rule.Input[i] < present.Length && present[rule.Input[i]];
                        }

                        if (matches)
                        {
                            state.Reach(rule.LookupRecords);
                        }
                    }
                }

                break;

            default:
                foreach (CoverageTable coverage in subtable.InputCoverages)
                {
                    if (!state.Intersects(coverage))
                    {
                        return;
                    }
                }

                state.Reach(subtable.LookupRecords);
                break;
        }
    }

    /// <summary>The glyph set of a closure, the lookups it has reached and whether the last pass changed either.</summary>
    private sealed class ClosureState
    {
        private readonly bool[] _keep;
        private readonly bool[] _reached;
        private readonly List<ushort> _kept = [];
        private bool _changed;

        public ClosureState(GsubTable gsub, bool[] keep)
        {
            _keep = keep;
            _reached = new bool[gsub.LookupCount];
            for (int glyph = 0; glyph < keep.Length; glyph++)
            {
                if (keep[glyph])
                {
                    _kept.Add((ushort)glyph);
                }
            }
        }

        public bool IsReached(int lookup)
        {
            return _reached[lookup];
        }

        public bool TakeChanged()
        {
            bool changed = _changed;
            _changed = false;
            return changed;
        }

        public void Reach(int lookup)
        {
            if (lookup < _reached.Length && !_reached[lookup])
            {
                _reached[lookup] = true;
                _changed = true;
            }
        }

        public void Reach(SequenceLookupRecords records)
        {
            for (int i = 0; i < records.Count; i++)
            {
                Reach(records[i].LookupListIndex);
            }
        }

        public void Add(ushort glyph)
        {
            if (glyph < _keep.Length && !_keep[glyph])
            {
                _keep[glyph] = true;
                _kept.Add(glyph);
                _changed = true;
            }
        }

        public bool ContainsAll(UInt16Array glyphs)
        {
            for (int i = 0; i < glyphs.Count; i++)
            {
                if (glyphs[i] >= _keep.Length || !_keep[glyphs[i]])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Lists the glyphs of the set that a coverage covers; the list is a copy, so glyphs may be added while it is read.</summary>
        public List<ushort> Covered(CoverageTable coverage)
        {
            var covered = new List<ushort>();
            if (_kept.Count < coverage.GlyphCount)
            {
                foreach (ushort glyph in _kept)
                {
                    if (coverage.Contains(glyph))
                    {
                        covered.Add(glyph);
                    }
                }

                return covered;
            }

            foreach (ushort glyph in coverage.GetGlyphs())
            {
                if (glyph < _keep.Length && _keep[glyph])
                {
                    covered.Add(glyph);
                }
            }

            return covered;
        }

        public bool Intersects(CoverageTable coverage)
        {
            if (_kept.Count < coverage.GlyphCount)
            {
                foreach (ushort glyph in _kept)
                {
                    if (coverage.Contains(glyph))
                    {
                        return true;
                    }
                }

                return false;
            }

            foreach (ushort glyph in coverage.GetGlyphs())
            {
                if (glyph < _keep.Length && _keep[glyph])
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Tells, for each class of a class definition, whether a glyph of the set has it.</summary>
        public bool[] ClassesPresent(ClassDefinition classes)
        {
            bool[] present = new bool[Math.Max(classes.MaxClass, 0) + 1];
            foreach (ushort glyph in _kept)
            {
                int value = classes.GetClass(glyph);
                if (value < present.Length)
                {
                    present[value] = true;
                }
            }

            return present;
        }
    }
}
