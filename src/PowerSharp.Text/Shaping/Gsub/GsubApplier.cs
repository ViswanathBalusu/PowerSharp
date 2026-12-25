// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The substitution stage of shaping (chapter 12 section 6.10.1, step 5; FR-LYT-142): applies the GSUB lookups of a
/// <see cref="FeaturePlan"/>, stage by stage and within a stage in lookup-list order, each with its lookup flags and mark filtering set.
/// </summary>
/// <remarks>
/// <para>
/// A lookup makes one pass over the buffer. At each glyph that carries the lookup's mask and that its flags do not ignore, the first
/// subtable that applies does so once and the pass goes on after what it consumed; a glyph where none applies is kept. Reverse chained
/// single substitutions (type 8) pass from the last glyph to the first and substitute in place. Extension subtables (type 7) were
/// resolved to their targets when the table was parsed.
/// </para>
/// <list type="bullet">
/// <item><description>Type 1 replaces the glyph (format 1 adds the delta modulo 65536, format 2 takes the substitute of its coverage index).</description></item>
/// <item><description>Type 2 replaces the glyph with its sequence; the glyphs share its cluster and record their index in the sequence. An empty sequence deletes the glyph and joins its cluster to a neighbour.</description></item>
/// <item><description>Type 3 replaces the glyph with its first alternate, the one feature value 1 selects; other values come with T12.04.06.</description></item>
/// <item><description>Type 4 tries the ligatures of the glyph's set in order and forms the first whose components follow (see <see cref="ContextMatcher"/> for the glyphs matching passes over).</description></item>
/// <item><description>Types 5 and 6 apply the lookup records of the first matching rule (<see cref="ContextMatcher.ApplyContext"/>), nesting up to <c>Shaping.MaxNestingLevel</c> levels; type 8 is never applied nested.</description></item>
/// </list>
/// <para>
/// A ligature takes the clusters of all the glyphs from its first to its last component. Marks that lay between the components stay after
/// the ligature, in order, and record which component they follow (<see cref="GlyphInfo.LigatureId"/>,
/// <see cref="GlyphInfo.LigatureComponent"/>), so that mark-to-ligature positioning attaches them to it; marks attached to the components
/// of a ligature the new one absorbs are renumbered to its components. A ligature of a base and marks only stays a base glyph, and a
/// ligature of marks only stays a mark of the ligature it belonged to.
/// </para>
/// <para>
/// Every substituted glyph takes its <c>GDEF</c> class when the face has glyph classes; otherwise a ligature becomes a ligature glyph and
/// the glyphs of a multiple substitution of a ligature become base glyphs. Substitution stops, leaving the glyphs as they are, when the
/// buffer would pass <c>Shaping.MaxBufferFactor</c> glyphs or shaping <c>Shaping.MaxOperationsFactor</c> operations
/// (<see cref="ShapingBuffer.LimitExceeded"/>). Ligatures and contextual matches record the glyphs they looked at for the safe-to-break
/// flags (<see cref="SafeToBreak"/>).
/// </para>
/// </remarks>
internal sealed class GsubApplier : ILookupRecursion
{
    private const int MinimumPositions = 16;

    private readonly ShapingBuffer _buffer;
    private readonly GsubTable _gsub;
    private readonly GdefTable? _gdef;
    private readonly bool _hasGlyphClasses;
    private readonly ContextMatcher _matcher;

    /// <summary>Initializes an applier.</summary>
    /// <param name="buffer">The buffer, mapped; <see cref="SetGlyphClasses"/> has run on it.</param>
    /// <param name="gsub">The GSUB table of the face.</param>
    /// <param name="gdef">The GDEF table of the face, or <see langword="null"/>.</param>
    public GsubApplier(ShapingBuffer buffer, GsubTable gsub, GdefTable? gdef)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(gsub);
        _buffer = buffer;
        _gsub = gsub;
        _gdef = gdef;
        _hasGlyphClasses = gdef?.GlyphClasses is not null;
        _matcher = new ContextMatcher(buffer, this, true);
    }

    /// <summary>Runs the substitution stage: sets the glyph classes, then applies every GSUB stage of the plan in order.</summary>
    /// <param name="buffer">The mapped and mirrored buffer.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan of the item.</param>
    public static void Substitute(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(plan);
        GdefTable? gdef = face.Gdef;
        SetGlyphClasses(buffer, gdef);
        GsubApplier? applier = face.Gsub is { } gsub ? new GsubApplier(buffer, gsub, gdef) : null;
        foreach (FeatureStage stage in plan.SubstitutionStages)
        {
            applier?.ApplyStage(stage);

            // The work of a script shaper at a pause (the Indic final reordering) runs on a face without GSUB too.
            if (plan.GetGsubPause(stage.Index) is { } pause && !buffer.LimitExceeded)
            {
                pause(buffer, face, plan);
            }
        }
    }

    /// <summary>
    /// Gives every glyph the class that lookup flags test (<see cref="GlyphInfo.Class"/>): its <c>GDEF</c> class when the face has glyph
    /// classes, otherwise mark for a mark and base for any other glyph; and clears the ligature records.
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    /// <param name="gdef">The GDEF table, or <see langword="null"/>.</param>
    public static void SetGlyphClasses(ShapingBuffer buffer, GdefTable? gdef)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        bool hasGlyphClasses = gdef?.GlyphClasses is not null;
        foreach (ref GlyphInfo info in buffer.Info)
        {
            GlyphClass value = hasGlyphClasses
                ? gdef!.GetGlyphClass(info.GlyphId)
                : (info.Properties & GlyphProperties.Mark) != 0 ? GlyphClass.Mark : GlyphClass.Base;
            info.SetClass(value);
            info.LigatureId = 0;
            info.LigatureComponent = 0;
            info.ComponentCount = 0;
        }
    }

    /// <summary>Applies the lookups of one stage in order.</summary>
    /// <param name="stage">The stage.</param>
    public void ApplyStage(FeatureStage stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        foreach (PlannedLookup lookup in stage.Lookups)
        {
            if (_buffer.LimitExceeded)
            {
                return;
            }

            ApplyLookup(lookup.LookupIndex, lookup.Mask, lookup.ManualJoiners);
        }
    }

    /// <summary>Applies one lookup to the whole buffer.</summary>
    /// <param name="lookupIndex">The index of the lookup in the lookup list.</param>
    /// <param name="mask">The glyph mask the lookup applies to.</param>
    /// <param name="manualJoiners">Whether the lookup does not pass over joiners (<see cref="FeatureFlags.ManualJoiners"/>).</param>
    public void ApplyLookup(int lookupIndex, uint mask, bool manualJoiners = false)
    {
        if (_gsub.GetLookup(lookupIndex) is not { } lookup || _buffer.Count == 0)
        {
            return;
        }

        _matcher.LookupMask = mask;
        _matcher.ManualJoiners = manualJoiners;
        _matcher.Filter = LookupFlagFilter.For(lookup, _gdef);
        _matcher.NestingLevel = 0;
        if (lookup.LookupType == (int)GsubLookupType.ReverseChainedSingle)
        {
            ApplyBackward(lookup, mask);
        }
        else
        {
            ApplyForward(lookup, mask);
        }
    }

    /// <inheritdoc/>
    bool ILookupRecursion.Recurse(int lookupIndex)
    {
        // Reverse chained substitutions apply only from the feature plan, never nested.
        if (_gsub.GetLookup(lookupIndex) is not { } lookup || lookup.LookupType == (int)GsubLookupType.ReverseChainedSingle || _buffer.Index >= _buffer.Count)
        {
            return false;
        }

        _matcher.Filter = LookupFlagFilter.For(lookup, _gdef);
        return ApplyOnce(lookup);
    }

    private void ApplyForward(LayoutLookup lookup, uint mask)
    {
        ShapingBuffer buffer = _buffer;
        buffer.ClearOutput();
        while (buffer.Index < buffer.Count && !buffer.LimitExceeded)
        {
            ref GlyphInfo current = ref buffer.Current;
            if ((current.Mask & mask) != 0 && !_matcher.Filter.Ignores(current) && ApplyOnce(lookup))
            {
                continue;
            }

            buffer.NextGlyph();
        }

        buffer.SwapBuffers();
    }

    private void ApplyBackward(LayoutLookup lookup, uint mask)
    {
        ShapingBuffer buffer = _buffer;
        for (int i = buffer.Count - 1; i >= 0 && !buffer.LimitExceeded; i--)
        {
            buffer.Index = i;
            ref GlyphInfo current = ref buffer.Current;
            if ((current.Mask & mask) != 0 && !_matcher.Filter.Ignores(current))
            {
                ApplyOnce(lookup);
            }
        }

        buffer.Index = 0;
    }

    /// <summary>Applies the first subtable of a lookup that applies to the glyph at the cursor.</summary>
    private bool ApplyOnce(LayoutLookup lookup)
    {
        ushort glyph = _buffer.Current.GlyphId;
        for (int s = 0; s < lookup.SubtableCount; s++)
        {
            if (lookup.GetSubtable(s) is not { } subtable)
            {
                continue;
            }

            int coverageIndex = subtable.Coverage.IndexOf(glyph);
            if (coverageIndex < 0)
            {
                continue;
            }

            if (!_buffer.TryCountOperation())
            {
                return false;
            }

            bool applied = subtable switch
            {
                SingleSubstitutionSubtable single => ApplySingle(single, coverageIndex, glyph),
                SequenceSubstitutionSubtable sequence when sequence.LookupType == (int)GsubLookupType.Multiple => ApplyMultiple(sequence, coverageIndex),
                SequenceSubstitutionSubtable alternates => ApplyAlternate(alternates, coverageIndex),
                LigatureSubstitutionSubtable ligatures => ApplyLigature(ligatures, coverageIndex),
                SequenceContextSubtable context => _matcher.ApplyContext(context, coverageIndex),
                ReverseChainSubstitutionSubtable reverse => ApplyReverseChain(reverse, coverageIndex),
                _ => false,
            };
            if (applied)
            {
                return true;
            }
        }

        return false;
    }

    private bool ApplySingle(SingleSubstitutionSubtable subtable, int coverageIndex, ushort glyph)
    {
        ushort substitute;
        if (subtable.Format == 1)
        {
            substitute = unchecked((ushort)(glyph + subtable.DeltaGlyphId));
        }
        else if (coverageIndex < subtable.Substitutes.Count)
        {
            substitute = subtable.Substitutes[coverageIndex];
        }
        else
        {
            return false;
        }

        Replace(substitute);
        return true;
    }

    private bool ApplyMultiple(SequenceSubstitutionSubtable subtable, int coverageIndex)
    {
        if (coverageIndex >= subtable.Count)
        {
            return false;
        }

        ShapingBuffer buffer = _buffer;
        UInt16Array glyphs = subtable.GetGlyphs(coverageIndex);
        if (glyphs.Count == 0)
        {
            buffer.DeleteGlyph();
            return true;
        }

        if (glyphs.Count == 1)
        {
            // One glyph for one: a single substitution, not a multiplied glyph.
            Replace(glyphs[0]);
            return true;
        }

        if (!buffer.CanGrow(glyphs.Count - 1))
        {
            return false;
        }

        ref GlyphInfo current = ref buffer.Current;
        GlyphClass guess = current.Class == GlyphClass.Ligature ? GlyphClass.Base : GlyphClass.Unassigned;
        bool attached = current.LigatureId != 0;
        for (int i = 0; i < glyphs.Count; i++)
        {
            ref GlyphInfo written = ref buffer.OutputGlyph(glyphs[i]);

            // A glyph attached to a ligature keeps that attachment; any other records its index in the sequence.
            if (!attached)
            {
                written.LigatureId = 0;
                written.LigatureComponent = i;
            }

            SetSubstitutedClass(ref written, guess, GlyphProperties.Multiplied, GlyphProperties.None);
        }

        buffer.SkipGlyph();
        return true;
    }

    private bool ApplyAlternate(SequenceSubstitutionSubtable subtable, int coverageIndex)
    {
        if (coverageIndex >= subtable.Count)
        {
            return false;
        }

        UInt16Array alternates = subtable.GetGlyphs(coverageIndex);
        if (alternates.Count == 0)
        {
            return false;
        }

        Replace(alternates[0]);
        return true;
    }

    private bool ApplyLigature(LigatureSubstitutionSubtable subtable, int coverageIndex)
    {
        int count = subtable.GetLigatureCount(coverageIndex);
        int[]? positions = null;
        try
        {
            for (int k = 0; k < count; k++)
            {
                if (k > 0 && !_buffer.TryCountOperation())
                {
                    return false;
                }

                LigatureRecord ligature = subtable.GetLigature(coverageIndex, k);
                if (ligature.ComponentCount == 1)
                {
                    // A ligature of one component is a single substitution.
                    Replace(ligature.Glyph);
                    return true;
                }

                if (positions is null || positions.Length < ligature.ComponentCount)
                {
                    if (positions is not null)
                    {
                        ArrayPool<int>.Shared.Return(positions);
                    }

                    positions = ArrayPool<int>.Shared.Rent(Math.Max(ligature.ComponentCount, MinimumPositions));
                }

                _matcher.BeginWindow();
                bool matched = _matcher.MatchInput(SequencePattern.OfGlyphs(ligature.Components), positions, out int end, out int components);
                _matcher.EndWindow(matched);
                if (matched)
                {
                    Ligate(positions.AsSpan(0, ligature.ComponentCount), end, components, ligature.Glyph);
                    return true;
                }
            }

            return false;
        }
        finally
        {
            if (positions is not null)
            {
                ArrayPool<int>.Shared.Return(positions);
            }
        }
    }

    private bool ApplyReverseChain(ReverseChainSubstitutionSubtable subtable, int coverageIndex)
    {
        // Only from the feature plan: the pass runs in place, from the last glyph to the first.
        if (_matcher.NestingLevel != 0 || _buffer.HasOutput || coverageIndex >= subtable.Substitutes.Count)
        {
            return false;
        }

        ShapingBuffer buffer = _buffer;
        _matcher.BeginWindow();
        bool matched = _matcher.MatchBacktrack(SequencePattern.OfCoverages(subtable.BacktrackCoverages, 0))
            && _matcher.MatchLookahead(SequencePattern.OfCoverages(subtable.LookaheadCoverages, 0), buffer.Index + 1);
        _matcher.EndWindow(matched);
        if (!matched)
        {
            return false;
        }

        ref GlyphInfo current = ref buffer.Current;
        current.GlyphId = subtable.Substitutes[coverageIndex];
        SetSubstitutedClass(ref current, GlyphClass.Unassigned, GlyphProperties.None, GlyphProperties.None);
        return true;
    }

    /// <summary>Replaces the glyph at the cursor (single and alternate substitutions) and moves on.</summary>
    private void Replace(ushort glyph)
    {
        ref GlyphInfo written = ref _buffer.ReplaceGlyph(glyph);
        SetSubstitutedClass(ref written, GlyphClass.Unassigned, GlyphProperties.None, GlyphProperties.None);
    }

    /// <summary>
    /// Forms a ligature of the matched glyphs: the ligature replaces the first component, the glyphs between the components (marks the
    /// lookup flags passed over) follow it in order with their ligature components recorded, and the other components are consumed.
    /// </summary>
    /// <param name="positions">The indexes of the components in the input.</param>
    /// <param name="end">The index after the last component.</param>
    /// <param name="totalComponents">The number of components, counting those of absorbed ligatures.</param>
    /// <param name="ligatureGlyph">The ligature glyph.</param>
    private void Ligate(ReadOnlySpan<int> positions, int end, int totalComponents, ushort ligatureGlyph)
    {
        ShapingBuffer buffer = _buffer;
        buffer.MergeClusters(buffer.Index, end);
        Span<GlyphInfo> info = buffer.Info;

        // A base with marks stays a base, so later marks still attach to it; marks only stay a mark of the ligature they belonged to.
        bool baseLigature = info[positions[0]].Class == GlyphClass.Base;
        bool markLigature = info[positions[0]].Class == GlyphClass.Mark;
        for (int i = 1; i < positions.Length; i++)
        {
            if (info[positions[i]].Class != GlyphClass.Mark)
            {
                baseLigature = false;
                markLigature = false;
                break;
            }
        }

        bool isLigature = !baseLigature && !markLigature;
        int ligatureId = isLigature ? buffer.AllocateLigatureId() : 0;
        ref GlyphInfo first = ref buffer.Current;
        int lastLigatureId = first.LigatureId;
        int lastComponents = first.Components;
        int componentsSoFar = lastComponents;
        if (isLigature)
        {
            first.LigatureId = ligatureId;
            first.LigatureComponent = 0;
            first.ComponentCount = totalComponents;
        }

        ref GlyphInfo written = ref buffer.ReplaceGlyph(ligatureGlyph);
        SetSubstitutedClass(ref written, isLigature ? GlyphClass.Ligature : GlyphClass.Unassigned, GlyphProperties.Ligature, GlyphProperties.Multiplied);

        for (int i = 1; i < positions.Length; i++)
        {
            while (buffer.Index < positions[i])
            {
                if (isLigature)
                {
                    ref GlyphInfo mark = ref buffer.Current;
                    int component = mark.LigatureComponent == 0 ? lastComponents : mark.LigatureComponent;
                    mark.LigatureId = ligatureId;
                    mark.LigatureComponent = componentsSoFar - lastComponents + Math.Min(component, lastComponents);
                }

                buffer.NextGlyph();
            }

            ref GlyphInfo consumed = ref buffer.Current;
            lastLigatureId = consumed.LigatureId;
            lastComponents = consumed.Components;
            componentsSoFar += lastComponents;
            buffer.SkipGlyph();
        }

        if (markLigature || lastLigatureId == 0)
        {
            return;
        }

        // Marks after the last component that were attached to it, when it was a ligature, now attach to the new ligature.
        for (int i = buffer.Index; i < info.Length; i++)
        {
            ref GlyphInfo mark = ref info[i];
            if (mark.LigatureId != lastLigatureId || mark.LigatureComponent == 0)
            {
                break;
            }

            int component = mark.LigatureComponent;
            mark.LigatureId = ligatureId;
            mark.LigatureComponent = componentsSoFar - lastComponents + Math.Min(component, lastComponents);
        }
    }

    /// <summary>
    /// Updates the class and properties of a substituted glyph: its <c>GDEF</c> class when the face has glyph classes, else the guess when
    /// there is one, else the class it had.
    /// </summary>
    private void SetSubstitutedClass(ref GlyphInfo glyph, GlyphClass guess, GlyphProperties add, GlyphProperties remove)
    {
        glyph.Properties = (glyph.Properties | GlyphProperties.Substituted | GlyphProperties.SubstitutedLately | add) & ~remove;
        if (_hasGlyphClasses)
        {
            glyph.SetClass(_gdef!.GetGlyphClass(glyph.GlyphId));
        }
        else if (guess != GlyphClass.Unassigned)
        {
            glyph.SetClass(guess);
        }
    }
}
