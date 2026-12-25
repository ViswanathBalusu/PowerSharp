// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>How GPOS attached a glyph to another (<see cref="GposApplier"/>).</summary>
internal enum GlyphAttachment : byte
{
    /// <summary>Not attached.</summary>
    None,

    /// <summary>A mark attached to a base, ligature component or mark (GPOS types 4 to 6): its offset is relative to that glyph.</summary>
    Mark,

    /// <summary>A glyph joined by cursive attachment (GPOS type 3): its cross-stream offset is relative to that glyph.</summary>
    Cursive,
}

/// <summary>
/// The GPOS part of the positioning stage of shaping (chapter 12 section 6.10.1, step 6; FR-LYT-143): applies the GPOS lookups of a
/// <see cref="FeaturePlan"/>, stage by stage and within a stage in lookup-list order, each with its lookup flags and mark filtering set,
/// to the positions the default advances started; then <see cref="Finish"/> zeroes the advances of marks and resolves attachments.
/// </summary>
/// <remarks>
/// <para>
/// A lookup makes one pass over the buffer, from the first glyph to the last. At each glyph that carries the lookup's mask and that its
/// flags do not ignore (<see cref="LookupFlagFilter"/>), the first subtable that applies does so once and the pass goes on after what it
/// consumed; a glyph where none applies is passed. Extension subtables (type 9) were resolved to their targets when the table was parsed.
/// Positions are in font units, y up, in logical order; <see cref="ShapingBuffer.ToShapedText"/> puts them in visual order.
/// </para>
/// <list type="bullet">
/// <item><description>Type 1 adds its value record to the glyph.</description></item>
/// <item><description>Type 2 finds the next glyph the flags do not ignore, which must carry the mask; format 1 looks the pair up in the pair set of the first glyph, format 2 in the class matrix (a pair that is not listed in format 1, or a class beyond the counts in format 2, lets the next subtable try). The two value records are added, and the pass goes on at the second glyph, or after it when its value format is not empty.</description></item>
/// <item><description>Type 3 joins the exit anchor of the previous glyph (as the flags see it) to the entry anchor of this one: along the text the advance of the earlier glyph (in logical order) ends at its exit, and the later glyph starts at its entry; across the text the glyph is attached to its neighbour, the last glyph of a chain staying on the baseline when the lookup has the <c>RightToLeft</c> flag and the first one otherwise. A chain is re-rooted when a glyph that was already attached gets a new parent.</description></item>
/// <item><description>Type 4 attaches a mark to the nearest earlier glyph that is not a mark or a default-ignorable character; of the glyphs of a multiple substitution only the first, unless the base coverage lists another.</description></item>
/// <item><description>Type 5 finds the ligature the same way and attaches the mark to the component it follows (<see cref="GlyphInfo.LigatureComponent"/>, recorded by substitution) when it belongs to that ligature, otherwise to the last component.</description></item>
/// <item><description>Type 6 attaches a mark to the previous glyph that the lookup's mark filtering set or mark attachment class does not skip, which must be a mark of the same base or of the same ligature component (or one of them a ligature of marks).</description></item>
/// <item><description>Types 7 and 8 apply the lookup records of the first matching rule (<see cref="ContextMatcher"/>, which passes over every default-ignorable character in GPOS), nesting up to <c>Shaping.MaxNestingLevel</c> levels.</description></item>
/// </list>
/// <para>
/// A mark's attachment sets its offset to the difference between the anchors of the glyph it attaches to and its own; an anchor that is
/// missing lets the next subtable try. Value records and anchors go through <see cref="AnchorResolver"/>: device tables are ignored and
/// variation-index deltas of the instance are applied.
/// </para>
/// <para>
/// GPOS works in the horizontal glyph coordinate system: for vertical text every glyph's offset is first made relative to its horizontal
/// origin (its vertical origin is half its horizontal advance across and <see cref="GlyphMetrics.OriginY"/> up) and made relative to the
/// vertical origin again by <see cref="Finish"/>. Value records adjust the x advance of horizontal text and the y advance of vertical
/// text (a positive <c>YAdvance</c> moves the pen further down).
/// </para>
/// <para>
/// Every subtable tried at a glyph counts as a shaping operation (<see cref="ShapingBuffer.TryCountOperation"/>); positioning stops,
/// leaving the positions reached, at <c>Shaping.MaxOperationsFactor</c> operations or when substitution already exceeded a limit. GPOS
/// never changes the glyphs, so the buffer cannot grow.
/// </para>
/// <para>
/// Pairs, cursive neighbours, the glyphs a mark attachment looked back over and contextual matches record their glyphs for the
/// safe-to-break flags (<see cref="SafeToBreak"/>, FR-LYT-150).
/// </para>
/// </remarks>
internal sealed class GposApplier : ILookupRecursion
{
    private const LayoutLookupFlags IgnoreClasses = LayoutLookupFlags.IgnoreBaseGlyphs | LayoutLookupFlags.IgnoreLigatures | LayoutLookupFlags.IgnoreMarks;

    private readonly ShapingBuffer _buffer;
    private readonly GposTable? _gpos;
    private readonly GdefTable? _gdef;
    private readonly ContextMatcher _matcher;
    private readonly AnchorResolver _anchors;
    private readonly int[] _parents;
    private readonly GlyphAttachment[] _attachments;
    private readonly int[] _previousBase;
    private readonly List<int> _path = [];
    private int[]? _originX;
    private int[]? _originY;
    private bool _anyAttachment;
    private bool _finished;

    /// <summary>Initializes an applier.</summary>
    /// <param name="buffer">The buffer, after substitution (every glyph has its <see cref="GlyphInfo.Class"/>), with the default advances set.</param>
    /// <param name="gpos">The GPOS table of the face, or <see langword="null"/>.</param>
    /// <param name="gdef">The GDEF table of the face, or <see langword="null"/>.</param>
    /// <param name="coordinates">The normalized variation coordinates of the instance in <c>F2DOT14</c> units; empty for the default instance.</param>
    public GposApplier(ShapingBuffer buffer, GposTable? gpos, GdefTable? gdef, ReadOnlySpan<int> coordinates = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        _buffer = buffer;
        _gpos = gpos;
        _gdef = gdef;
        _matcher = new ContextMatcher(buffer, this, false);
        _anchors = new AnchorResolver(ItemVariationDeltas.Create(gdef, coordinates));
        int count = buffer.Count;
        _parents = new int[count];
        _attachments = new GlyphAttachment[count];
        _previousBase = new int[count];
        Span<GlyphInfo> info = buffer.Info;
        int last = -1;
        for (int i = 0; i < count; i++)
        {
            _previousBase[i] = last;
            if (info[i].Class != GlyphClass.Mark && (info[i].Properties & GlyphProperties.DefaultIgnorable) == 0)
            {
                last = i;
            }
        }
    }

    /// <summary>
    /// Runs the GPOS features of the plan: for vertical text the offsets are first made relative to the horizontal origins, then every GPOS
    /// stage of the plan applies in order. <see cref="Finish"/> must follow, after any other positioning that changes advances.
    /// </summary>
    /// <param name="buffer">The substituted buffer with its default advances.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan of the item.</param>
    /// <param name="coordinates">The normalized variation coordinates of the instance; empty for the default instance.</param>
    /// <returns>The applier, for <see cref="Finish"/> and <see cref="IsAttached"/>.</returns>
    public static GposApplier Position(ShapingBuffer buffer, FontFace face, FeaturePlan plan, ReadOnlySpan<int> coordinates = default)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(plan);
        GposTable? gpos = face.Gpos;
        var applier = new GposApplier(buffer, gpos, face.Gdef, coordinates);
        if (gpos is null || buffer.Count == 0)
        {
            return applier;
        }

        if (buffer.IsVertical)
        {
            applier.UseHorizontalOrigins(face);
        }

        foreach (FeatureStage stage in plan.PositioningStages)
        {
            applier.ApplyStage(stage);
        }

        return applier;
    }

    /// <summary>Tells whether GPOS attached a glyph to another (a mark, or a glyph of a cursive chain other than its root).</summary>
    /// <param name="index">The index of the glyph in logical order.</param>
    /// <returns><see langword="true"/> when the glyph is attached.</returns>
    public bool IsAttached(int index)
    {
        return _parents[index] != 0;
    }

    /// <summary>Gets how a glyph is attached.</summary>
    /// <param name="index">The index of the glyph in logical order.</param>
    /// <returns>The attachment.</returns>
    public GlyphAttachment GetAttachment(int index)
    {
        return _parents[index] == 0 ? GlyphAttachment.None : _attachments[index];
    }

    /// <summary>Gets the glyph a glyph is attached to.</summary>
    /// <param name="index">The index of the glyph in logical order.</param>
    /// <returns>The index of the glyph it is attached to; -1 when it is not attached.</returns>
    public int GetParent(int index)
    {
        return _parents[index] - 1;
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

            ApplyLookup(lookup.LookupIndex, lookup.Mask);
        }
    }

    /// <summary>Applies one lookup to the whole buffer.</summary>
    /// <param name="lookupIndex">The index of the lookup in the lookup list.</param>
    /// <param name="mask">The glyph mask the lookup applies to.</param>
    public void ApplyLookup(int lookupIndex, uint mask)
    {
        ShapingBuffer buffer = _buffer;
        if (_gpos?.GetLookup(lookupIndex) is not { } lookup || buffer.Count == 0 || buffer.HasOutput)
        {
            return;
        }

        _matcher.LookupMask = mask;
        _matcher.Filter = LookupFlagFilter.For(lookup, _gdef);
        _matcher.NestingLevel = 0;
        buffer.Index = 0;
        while (buffer.Index < buffer.Count && !buffer.LimitExceeded)
        {
            int index = buffer.Index;
            ref GlyphInfo current = ref buffer.Current;
            if ((current.Mask & mask) != 0 && !_matcher.Filter.Ignores(current) && ApplyOnce(lookup))
            {
                // Every subtable moves past what it consumed; a context whose nested lookups rewound still moves on.
                if (buffer.Index <= index)
                {
                    buffer.Index = index + 1;
                }

                continue;
            }

            buffer.Index = index + 1;
        }

        buffer.Index = 0;
    }

    /// <summary>
    /// Zeroes the advances of marks: of the glyphs whose <see cref="GlyphInfo.Class"/> is mark (chapter 12 section 6.10.1, step 6). When
    /// it happens depends on the shaper (<see cref="MarkAdvances"/>).
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    public static void ZeroMarkAdvances(ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Span<GlyphInfo> info = buffer.Info;
        Span<GlyphPosition> positions = buffer.Positions;
        for (int i = 0; i < positions.Length; i++)
        {
            if (info[i].Class == GlyphClass.Mark)
            {
                positions[i] = positions[i] with { XAdvance = 0, YAdvance = 0 };
            }
        }
    }

    /// <summary>
    /// Finishes positioning, once every advance is final (chapter 12 section 6.10.1, step 6): adds to the offset of every attached glyph the offset of the glyph it is attached to and,
    /// for a mark, the advances between the two, and for vertical text makes the offsets relative to the vertical origins again. Calling it
    /// again has no effect.
    /// </summary>
    public void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Span<GlyphPosition> positions = _buffer.Positions;
        if (_anyAttachment)
        {
            PropagateAttachments(positions);
        }

        if (_originX is not null && _originY is not null)
        {
            for (int i = 0; i < positions.Length; i++)
            {
                GlyphPosition p = positions[i];
                positions[i] = p with { XOffset = AnchorResolver.Add(p.XOffset, _originX[i]), YOffset = AnchorResolver.Add(p.YOffset, _originY[i]) };
            }
        }
    }

    /// <inheritdoc/>
    bool ILookupRecursion.Recurse(int lookupIndex)
    {
        if (_gpos?.GetLookup(lookupIndex) is not { } lookup || _buffer.Index >= _buffer.Count)
        {
            return false;
        }

        _matcher.Filter = LookupFlagFilter.For(lookup, _gdef);
        return ApplyOnce(lookup);
    }

    private static int Clamp(long value)
    {
        return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }

    /// <summary>Makes every offset relative to the glyph's horizontal origin, remembering the vertical origins for <see cref="Finish"/>.</summary>
    private void UseHorizontalOrigins(FontFace face)
    {
        Span<GlyphInfo> info = _buffer.Info;
        Span<GlyphPosition> positions = _buffer.Positions;
        _originX = new int[info.Length];
        _originY = new int[info.Length];
        for (int i = 0; i < info.Length; i++)
        {
            ushort glyph = info[i].GlyphId;
            if (glyph >= face.GlyphCount)
            {
                continue;
            }

            _originX[i] = face.GetAdvance(glyph, false, _buffer.Coordinates) / 2;
            _originY[i] = face.GetGlyphMetrics(glyph, vertical: true).OriginY;
            GlyphPosition p = positions[i];
            positions[i] = p with { XOffset = Clamp((long)p.XOffset - _originX[i]), YOffset = Clamp((long)p.YOffset - _originY[i]) };
        }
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
                SinglePositioningSubtable single => ApplySingle(single, glyph),
                PairPositioningSubtable pair => ApplyPair(pair, glyph),
                CursivePositioningSubtable cursive => ApplyCursive(cursive, glyph),
                MarkAttachmentSubtable mark when mark.LookupType == (int)GposLookupType.MarkToBase => ApplyMarkToBase(mark, coverageIndex),
                MarkAttachmentSubtable mark => ApplyMarkToMark(mark, coverageIndex),
                MarkLigatureSubtable ligature => ApplyMarkToLigature(ligature, coverageIndex),
                SequenceContextSubtable context => _matcher.ApplyContext(context, coverageIndex),
                _ => false,
            };
            if (applied)
            {
                return true;
            }
        }

        return false;
    }

    private bool ApplySingle(SinglePositioningSubtable subtable, ushort glyph)
    {
        if (!subtable.TryGetValue(glyph, out ValueRecord value))
        {
            return false;
        }

        int index = _buffer.Index;
        AddValue(index, value);
        _buffer.Index = index + 1;
        return true;
    }

    private bool ApplyPair(PairPositioningSubtable subtable, ushort glyph)
    {
        int first = _buffer.Index;
        int second = NextGlyph(first, out int examined);
        if (second < 0 || !subtable.TryGetPair(glyph, _buffer.Info[second].GlyphId, out ValueRecord firstValue, out ValueRecord secondValue))
        {
            SafeToBreak.Mark(_buffer, first, examined + 1, false);
            return false;
        }

        SafeToBreak.Mark(_buffer, first, second + 1, true);
        AddValue(first, firstValue);
        AddValue(second, secondValue);

        // With an empty second value format the second glyph may start the next pair.
        _buffer.Index = ValueRecord.SizeOf(subtable.SecondValueFormat) != 0 ? second + 1 : second;
        return true;
    }

    private bool ApplyCursive(CursivePositioningSubtable subtable, ushort glyph)
    {
        ShapingBuffer buffer = _buffer;
        int j = buffer.Index;
        if (!subtable.TryGetAnchors(glyph, out AnchorTable entry, out _) || !entry.IsPresent)
        {
            return false;
        }

        int i = PreviousGlyph(j, out int examined);
        if (i < 0 || !subtable.TryGetAnchors(buffer.Info[i].GlyphId, out _, out AnchorTable exit) || !exit.IsPresent)
        {
            SafeToBreak.Mark(buffer, examined, j + 1, false);
            return false;
        }

        SafeToBreak.Mark(buffer, i, j + 1, true);
        (int exitX, int exitY) = _anchors.Resolve(exit);
        (int entryX, int entryY) = _anchors.Resolve(entry);
        Span<GlyphPosition> positions = buffer.Positions;
        bool vertical = buffer.IsVertical;
        bool reverse = buffer.Direction == TextDirection.RightToLeft;
        GlyphPosition earlier = positions[i];
        GlyphPosition later = positions[j];

        // Along the text: the pen moves from the earlier glyph's exit to the later glyph's entry, in visual order.
        if (!vertical)
        {
            if (!reverse)
            {
                earlier = earlier with { XAdvance = Clamp((long)exitX + earlier.XOffset) };
                long d = (long)entryX + later.XOffset;
                later = later with { XAdvance = Clamp(later.XAdvance - d), XOffset = Clamp(later.XOffset - d) };
            }
            else
            {
                long d = (long)exitX + earlier.XOffset;
                earlier = earlier with { XAdvance = Clamp(earlier.XAdvance - d), XOffset = Clamp(earlier.XOffset - d) };
                later = later with { XAdvance = Clamp((long)entryX + later.XOffset) };
            }
        }
        else if (!reverse)
        {
            earlier = earlier with { YAdvance = Clamp((long)exitY + earlier.YOffset) };
            long d = (long)entryY + later.YOffset;
            later = later with { YAdvance = Clamp(later.YAdvance - d), YOffset = Clamp(later.YOffset - d) };
        }
        else
        {
            long d = (long)exitY + earlier.YOffset;
            earlier = earlier with { YAdvance = Clamp(earlier.YAdvance - d), YOffset = Clamp(earlier.YOffset - d) };
            later = later with { YAdvance = Clamp((long)entryY + later.YOffset) };
        }

        positions[i] = earlier;
        positions[j] = later;

        // Across the text: the child aligns its anchor with its parent's; the root of the chain stays on the baseline.
        int child = i;
        int parent = j;
        long crossX = (long)entryX - exitX;
        long crossY = (long)entryY - exitY;
        if ((_matcher.Filter.Flags & LayoutLookupFlags.RightToLeft) == 0)
        {
            (child, parent) = (parent, child);
            crossX = -crossX;
            crossY = -crossY;
        }

        ReverseCursiveChain(child, parent);
        _parents[child] = parent + 1;
        _attachments[child] = GlyphAttachment.Cursive;
        _anyAttachment = true;
        SetCrossOffset(positions, child, vertical ? crossX : crossY);

        // A parent that was attached to its new child is separated from it, so the chain has no loop.
        if (_parents[parent] == child + 1)
        {
            _parents[parent] = 0;
            _attachments[parent] = GlyphAttachment.None;
            SetCrossOffset(positions, parent, 0);
        }

        buffer.Index = j + 1;
        return true;
    }

    /// <summary>
    /// Before a glyph of a cursive chain gets a new parent: walks its old chain towards the root, up to the new parent, and reverses every
    /// link, so that the glyphs that were attached above it now hang from it.
    /// </summary>
    private void ReverseCursiveChain(int child, int newParent)
    {
        List<int> path = _path;
        path.Clear();
        path.Add(child);
        int node = child;
        while (_parents[node] != 0 && _attachments[node] == GlyphAttachment.Cursive && path.Count <= _parents.Length)
        {
            int next = _parents[node] - 1;
            _parents[node] = 0;
            _attachments[node] = GlyphAttachment.None;
            if (next == newParent || next >= _parents.Length)
            {
                break;
            }

            path.Add(next);
            node = next;
        }

        if (path.Count < 2)
        {
            return;
        }

        Span<GlyphPosition> positions = _buffer.Positions;
        bool vertical = _buffer.IsVertical;
        for (int k = path.Count - 2; k >= 0; k--)
        {
            int from = path[k];
            int to = path[k + 1];
            GlyphPosition source = positions[from];
            SetCrossOffset(positions, to, -(long)(vertical ? source.XOffset : source.YOffset));
            _parents[to] = from + 1;
            _attachments[to] = GlyphAttachment.Cursive;
        }
    }

    private void SetCrossOffset(Span<GlyphPosition> positions, int index, long value)
    {
        GlyphPosition p = positions[index];
        positions[index] = _buffer.IsVertical ? p with { XOffset = Clamp(value) } : p with { YOffset = Clamp(value) };
    }

    private bool ApplyMarkToBase(MarkAttachmentSubtable subtable, int markIndex)
    {
        Span<GlyphInfo> info = _buffer.Info;
        int mark = _buffer.Index;
        int target = _previousBase[mark];
        int examined = target;
        while (target >= 0 && !AcceptsAsBase(info, target) && !subtable.BaseCoverage.Contains(info[target].GlyphId))
        {
            if (!_buffer.TryCountOperation())
            {
                return false;
            }

            target = _previousBase[target];
            examined = target;
        }

        int baseIndex = target < 0 ? -1 : subtable.BaseCoverage.IndexOf(info[target].GlyphId);
        bool applied = baseIndex >= 0 && AttachMark(subtable.Marks, markIndex, subtable.Bases, baseIndex, target);
        SafeToBreak.Mark(_buffer, examined < 0 ? 0 : examined, mark + 1, applied);
        return applied;
    }

    private bool ApplyMarkToLigature(MarkLigatureSubtable subtable, int markIndex)
    {
        int mark = _buffer.Index;
        bool applied = TryApplyMarkToLigature(subtable, markIndex, out int target);
        SafeToBreak.Mark(_buffer, Math.Max(target, 0), mark + 1, applied);
        return applied;
    }

    private bool TryApplyMarkToLigature(MarkLigatureSubtable subtable, int markIndex, out int target)
    {
        Span<GlyphInfo> info = _buffer.Info;
        int mark = _buffer.Index;
        target = _previousBase[mark];
        if (target < 0)
        {
            return false;
        }

        int ligatureIndex = subtable.LigatureCoverage.IndexOf(info[target].GlyphId);
        if (ligatureIndex < 0)
        {
            return false;
        }

        AnchorMatrix components = subtable.GetLigatureAnchors(ligatureIndex);
        int count = components.Rows;
        if (count == 0)
        {
            return false;
        }

        // A mark that substitution recorded as following a component of this ligature attaches to it; any other to the last component.
        ref readonly GlyphInfo ligature = ref info[target];
        ref readonly GlyphInfo current = ref info[mark];
        int component = ligature.LigatureId != 0 && ligature.LigatureId == current.LigatureId && current.LigatureComponent > 0
            ? Math.Min(count, current.LigatureComponent) - 1
            : count - 1;
        return AttachMark(subtable.Marks, markIndex, components, component, target);
    }

    private bool ApplyMarkToMark(MarkAttachmentSubtable subtable, int markIndex)
    {
        int mark = _buffer.Index;
        bool applied = TryApplyMarkToMark(subtable, markIndex, out int examined);
        SafeToBreak.Mark(_buffer, examined, mark + 1, applied);
        return applied;
    }

    private bool TryApplyMarkToMark(MarkAttachmentSubtable subtable, int markIndex, out int examined)
    {
        Span<GlyphInfo> info = _buffer.Info;
        int mark = _buffer.Index;

        // The previous glyph as the lookup's mark filtering set or attachment class sees it, whatever its ignore flags.
        LookupFlagFilter filter = _matcher.Filter;
        var marksOnly = new LookupFlagFilter(filter.Flags & ~IgnoreClasses, filter.MarkFilteringSet, _gdef);
        int target = -1;
        examined = mark;
        for (int k = mark - 1; k >= 0; k--)
        {
            examined = k;
            ref readonly GlyphInfo glyph = ref info[k];
            if (marksOnly.Ignores(glyph) || (glyph.Properties & GlyphProperties.DefaultIgnorable) != 0)
            {
                continue;
            }

            target = (glyph.Mask & _matcher.LookupMask) != 0 && glyph.Class == GlyphClass.Mark ? k : -1;
            break;
        }

        if (target < 0)
        {
            return false;
        }

        // Both marks must belong to the same base, or to the same component of a ligature, unless one of them is a ligature of marks.
        ref readonly GlyphInfo first = ref info[mark];
        ref readonly GlyphInfo second = ref info[target];
        bool sameBase = first.LigatureId == second.LigatureId
            ? first.LigatureId == 0 || first.LigatureComponent == second.LigatureComponent
            : (first.LigatureId > 0 && first.LigatureComponent == 0) || (second.LigatureId > 0 && second.LigatureComponent == 0);
        if (!sameBase)
        {
            return false;
        }

        int mark2Index = subtable.BaseCoverage.IndexOf(second.GlyphId);
        return mark2Index >= 0 && AttachMark(subtable.Marks, markIndex, subtable.Bases, mark2Index, target);
    }

    /// <summary>
    /// Tells whether a glyph may take marks: any glyph but one of a multiple substitution that directly follows the glyph before it in the
    /// same sequence (marks attach to the first glyph of the sequence).
    /// </summary>
    private static bool AcceptsAsBase(Span<GlyphInfo> info, int index)
    {
        ref readonly GlyphInfo glyph = ref info[index];
        if ((glyph.Properties & GlyphProperties.Multiplied) == 0 || glyph.LigatureComponent == 0 || index == 0)
        {
            return true;
        }

        ref readonly GlyphInfo previous = ref info[index - 1];
        return previous.Class == GlyphClass.Mark
            || (previous.Properties & GlyphProperties.Multiplied) == 0
            || previous.LigatureId != glyph.LigatureId
            || previous.LigatureComponent + 1 != glyph.LigatureComponent;
    }

    /// <summary>Attaches the mark at the cursor to a glyph by the anchors of its class, and moves on.</summary>
    private bool AttachMark(in MarkArray marks, int markIndex, in AnchorMatrix anchors, int row, int target)
    {
        if (!marks.TryGetMark(markIndex, out int markClass, out AnchorTable markAnchor) || !markAnchor.IsPresent)
        {
            return false;
        }

        AnchorTable targetAnchor = anchors.GetAnchor(row, markClass);
        if (!targetAnchor.IsPresent)
        {
            return false;
        }

        (int markX, int markY) = _anchors.Resolve(markAnchor);
        (int targetX, int targetY) = _anchors.Resolve(targetAnchor);
        int mark = _buffer.Index;
        ref GlyphPosition position = ref _buffer.Positions[mark];
        position = position with { XOffset = Clamp((long)targetX - markX), YOffset = Clamp((long)targetY - markY) };
        _parents[mark] = target + 1;
        _attachments[mark] = GlyphAttachment.Mark;
        _anyAttachment = true;
        _buffer.Index = mark + 1;
        return true;
    }

    /// <summary>Adds a value record to the position of a glyph.</summary>
    private void AddValue(int index, in ValueRecord value)
    {
        if (value.Format == ValueFormat.None)
        {
            return;
        }

        ValueAdjustment adjustment = _anchors.Resolve(value);
        ref GlyphPosition position = ref _buffer.Positions[index];
        GlyphPosition p = position;
        position = _buffer.IsVertical
            ? new GlyphPosition(p.XAdvance, Clamp((long)p.YAdvance - adjustment.YAdvance), AnchorResolver.Add(p.XOffset, adjustment.XPlacement), AnchorResolver.Add(p.YOffset, adjustment.YPlacement))
            : new GlyphPosition(AnchorResolver.Add(p.XAdvance, adjustment.XAdvance), p.YAdvance, AnchorResolver.Add(p.XOffset, adjustment.XPlacement), AnchorResolver.Add(p.YOffset, adjustment.YPlacement));
    }

    /// <summary>
    /// Finds the next glyph after <paramref name="from"/> that the lookup does not ignore; it must carry the mask. -1 when there is none.
    /// <paramref name="examined"/> is the last glyph looked at (<paramref name="from"/> when none was).
    /// </summary>
    private int NextGlyph(int from, out int examined)
    {
        Span<GlyphInfo> info = _buffer.Info;
        examined = from;
        for (int k = from + 1; k < info.Length; k++)
        {
            examined = k;
            SkipDecision skip = _matcher.MaySkip(info[k], false);
            if (skip == SkipDecision.No)
            {
                return (info[k].Mask & _matcher.LookupMask) != 0 ? k : -1;
            }
        }

        return -1;
    }

    /// <summary>
    /// Finds the previous glyph before <paramref name="from"/> that the lookup does not ignore; it must carry the mask. -1 when there is
    /// none. <paramref name="examined"/> is the earliest glyph looked at (<paramref name="from"/> when none was).
    /// </summary>
    private int PreviousGlyph(int from, out int examined)
    {
        Span<GlyphInfo> info = _buffer.Info;
        examined = from;
        for (int k = from - 1; k >= 0; k--)
        {
            examined = k;
            SkipDecision skip = _matcher.MaySkip(info[k], false);
            if (skip == SkipDecision.No)
            {
                return (info[k].Mask & _matcher.LookupMask) != 0 ? k : -1;
            }
        }

        return -1;
    }

    /// <summary>
    /// Resolves the attachments: every attached glyph, after the glyph it is attached to, adds that glyph's offset (both offsets for a mark,
    /// the cross-stream one for a cursive attachment), and a mark also the pen movement between the two. A loop, which the lookups never
    /// make, is cut where it closes.
    /// </summary>
    private void PropagateAttachments(Span<GlyphPosition> positions)
    {
        int count = positions.Length;
        long[] prefixX = new long[count + 1];
        long[] prefixY = new long[count + 1];
        for (int i = 0; i < count; i++)
        {
            prefixX[i + 1] = prefixX[i] + positions[i].XAdvance;
            prefixY[i + 1] = prefixY[i] + positions[i].YAdvance;
        }

        const byte Pending = 0;
        const byte Visiting = 1;
        const byte Done = 2;
        byte[] state = new byte[count];
        List<int> path = _path;
        bool vertical = _buffer.IsVertical;
        bool reverse = _buffer.Direction == TextDirection.RightToLeft;
        for (int start = 0; start < count; start++)
        {
            path.Clear();
            int node = start;
            while (node >= 0 && state[node] == Pending)
            {
                state[node] = Visiting;
                path.Add(node);
                int parent = _parents[node] - 1;
                node = parent < count ? parent : -1;
            }

            for (int k = path.Count - 1; k >= 0; k--)
            {
                int child = path[k];
                int parent = _parents[child] - 1;
                if (parent >= 0 && parent < count && state[parent] == Done)
                {
                    GlyphPosition c = positions[child];
                    GlyphPosition p = positions[parent];
                    if (_attachments[child] == GlyphAttachment.Cursive)
                    {
                        positions[child] = vertical
                            ? c with { XOffset = AnchorResolver.Add(c.XOffset, p.XOffset) }
                            : c with { YOffset = AnchorResolver.Add(c.YOffset, p.YOffset) };
                    }
                    else
                    {
                        // The pen moves from the parent to the child by the advances between them, in visual order.
                        long x = (long)c.XOffset + p.XOffset;
                        long y = (long)c.YOffset + p.YOffset;
                        if (reverse)
                        {
                            x += prefixX[child + 1] - prefixX[parent + 1];
                            y += prefixY[child + 1] - prefixY[parent + 1];
                        }
                        else
                        {
                            x -= prefixX[child] - prefixX[parent];
                            y -= prefixY[child] - prefixY[parent];
                        }

                        positions[child] = c with { XOffset = Clamp(x), YOffset = Clamp(y) };
                    }
                }

                state[child] = Done;
            }
        }
    }
}
