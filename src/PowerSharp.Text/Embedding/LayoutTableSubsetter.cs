// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Subsets the layout tables of a face to the kept glyphs of a subset (chapter 12 section 6.18.3, step 3; FR-LYT-358): <c>GDEF</c>,
/// <c>GSUB</c>, <c>GPOS</c> and <c>kern</c>.
/// </summary>
/// <remarks>
/// <para>
/// Every lookup, feature, script and language system is kept, so lookup and feature indexes do not change and the feature records and
/// the lookups that context rules call still match. Each subtable is rebuilt from the validated structures of the readers with the
/// glyph IDs of the subset: entries whose glyphs were not kept are dropped, and a subtable that can no longer apply is left out of its
/// lookup. Class definitions keep their class values. Device tables (pixel deltas) are kept; variation-index tables, the item
/// variation store of <c>GDEF</c> and the feature variations of <c>GSUB</c> and <c>GPOS</c> are dropped, which is what the default
/// instance of a variable font uses. Structures the readers ignored as faulty (PS1202 at load) are left out.
/// </para>
/// <para>
/// A lookup refers to its subtables with 16-bit offsets; when the subtables of a table do not fit in them, every lookup is written as
/// an extension lookup (GSUB type 7, GPOS type 9) with 32-bit offsets. A table that still does not fit, which needs a single subtable
/// beyond 64 KiB, is left out of the subset with PS1202. <c>kern</c> is written as a Microsoft version 0 table of format 0 subtables
/// that hold the pairs of the kept glyphs of every horizontal subtable the reader uses, in the same order and with the same minimum and
/// override flags.
/// </para>
/// </remarks>
internal sealed class LayoutTableSubsetter
{
    private const int MaxKernPairsPerSubtable = (ushort.MaxValue - 14) / 6;

    /// <summary>
    /// The most glyph pairs whose kerning is looked up per <c>kern</c> subtable (4096 kept glyphs); the reader of <c>kern</c> looks
    /// pairs up and does not list them, so a larger subset keeps the table whole when glyph IDs are retained and leaves it out otherwise.
    /// </summary>
    private const long MaxKernProbes = 4096L * 4096;

    private readonly FontFace _face;
    private readonly SubsetGlyphMap _map;

    private LayoutTableSubsetter(FontFace face, SubsetGlyphMap map)
    {
        _face = face;
        _map = map;
    }

    /// <summary>Adds the subset <c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c> and <c>kern</c> tables of a face to the tables of a subset.</summary>
    /// <param name="face">The face.</param>
    /// <param name="map">The glyph mapping of the subset.</param>
    /// <param name="tables">The tables of the subset, by tag.</param>
    public static void AddTables(FontFace face, SubsetGlyphMap map, List<KeyValuePair<uint, ReadOnlyMemory<byte>>> tables)
    {
        var subsetter = new LayoutTableSubsetter(face, map);
        if (face.Gdef is { } gdef)
        {
            subsetter.Add(tables, SfntTag.Gdef, subsetter.SubsetGdef(gdef));
        }

        if (face.Gsub is { } gsub)
        {
            subsetter.Add(tables, SfntTag.Gsub, subsetter.SubsetLookupTable(gsub, isGsub: true));
        }

        if (face.Gpos is { } gpos)
        {
            subsetter.Add(tables, SfntTag.Gpos, subsetter.SubsetLookupTable(gpos, isGsub: false));
        }

        if (subsetter.SubsetKern() is { } kern)
        {
            tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(KernTable.Tag, kern));
        }
    }

    private void Add(List<KeyValuePair<uint, ReadOnlyMemory<byte>>> tables, uint tag, byte[]? table)
    {
        if (table is not null)
        {
            tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(tag, table));
            return;
        }

        FontFaults.ReportFault(_face.Reporter, _face.Directory.Source.Name, null, "face subset/" + SfntTag.ToText(tag), "The subset table would need offsets beyond 64 KiB; it is left out of the subset.");
    }

    // ---- GSUB and GPOS -------------------------------------------------------------------------------------------------------------

    private byte[]? SubsetLookupTable(OpenTypeLayoutTable table, bool isGsub)
    {
        if (!SubsetPacker.TryPack(ScriptListNode(table.Scripts), out byte[] scripts)
            || !SubsetPacker.TryPack(FeatureListNode(table.Features), out byte[] features))
        {
            return null;
        }

        var lookups = new LookupOutput[table.LookupCount];
        for (int i = 0; i < lookups.Length; i++)
        {
            LayoutLookup? lookup = table.GetLookup(i);
            if (lookup is null)
            {
                // The reader ignored the lookup; an empty lookup keeps the indexes of the others.
                lookups[i] = new LookupOutput(1, 0, -1, []);
                continue;
            }

            var subtables = new List<byte[]>(lookup.SubtableCount);
            for (int s = 0; s < lookup.SubtableCount; s++)
            {
                LookupSubtable? subtable = lookup.GetSubtable(s);
                SubsetNode? node = subtable is null ? null : isGsub ? GsubSubtable(subtable) : GposSubtable(table, subtable);
                if (node is null)
                {
                    continue;
                }

                if (!SubsetPacker.TryPack(node, out byte[] packed))
                {
                    return null;
                }

                subtables.Add(packed);
            }

            lookups[i] = new LookupOutput(lookup.LookupType, (int)lookup.Flags, lookup.MarkFilteringSet, [.. subtables]);
        }

        return AssembleLookupTable(scripts, features, lookups, table.ExtensionLookupType, extension: false)
            ?? AssembleLookupTable(scripts, features, lookups, table.ExtensionLookupType, extension: true);
    }

    private static byte[]? AssembleLookupTable(byte[] scripts, byte[] features, LookupOutput[] lookups, int extensionType, bool extension)
    {
        const int HeaderLength = 10;
        long position = HeaderLength;
        long scriptList = position;
        position += Even(scripts.Length);
        long featureList = position;
        position += Even(features.Length);
        long lookupList = position;
        position += 2 + (2L * lookups.Length);
        long[] lookupPositions = new long[lookups.Length];
        for (int i = 0; i < lookups.Length; i++)
        {
            LookupOutput lookup = lookups[i];
            lookupPositions[i] = position;
            position += 6 + (2L * lookup.Subtables.Length) + (lookup.MarkFilteringSet >= 0 ? 2 : 0) + (extension ? 8L * lookup.Subtables.Length : 0);
            if (lookupPositions[i] - lookupList > ushort.MaxValue)
            {
                return null;
            }
        }

        if (lookupList > ushort.MaxValue)
        {
            return null;
        }

        long subtableStart = position;
        foreach (LookupOutput lookup in lookups)
        {
            foreach (byte[] subtable in lookup.Subtables)
            {
                position += Even(subtable.Length);
            }
        }

        if (position > TableSource.MaxFileSize)
        {
            return null;
        }

        byte[] output = new byte[position];
        var writer = new SpanWriter(output);
        writer.U16At(0, 1);
        writer.U16At(2, 0);
        writer.U16At(4, (int)scriptList);
        writer.U16At(6, (int)featureList);
        writer.U16At(8, (int)lookupList);
        scripts.CopyTo(output, (int)scriptList);
        features.CopyTo(output, (int)featureList);
        writer.U16At(lookupList, lookups.Length);
        long next = subtableStart;
        for (int i = 0; i < lookups.Length; i++)
        {
            LookupOutput lookup = lookups[i];
            long at = lookupPositions[i];
            writer.U16At(lookupList + 2 + (2L * i), (int)(at - lookupList));
            bool wrap = extension && lookup.Subtables.Length > 0;
            int flags = lookup.MarkFilteringSet >= 0 ? lookup.Flags | 0x0010 : lookup.Flags & ~0x0010;
            writer.U16At(at, wrap ? extensionType : lookup.LookupType);
            writer.U16At(at + 2, flags);
            writer.U16At(at + 4, lookup.Subtables.Length);
            long records = at + 6 + (2L * lookup.Subtables.Length) + (lookup.MarkFilteringSet >= 0 ? 2 : 0);
            if (lookup.MarkFilteringSet >= 0)
            {
                writer.U16At(at + 6 + (2L * lookup.Subtables.Length), lookup.MarkFilteringSet);
            }

            for (int s = 0; s < lookup.Subtables.Length; s++)
            {
                byte[] subtable = lookup.Subtables[s];
                subtable.CopyTo(output, (int)next);
                if (wrap)
                {
                    long record = records + (8L * s);
                    writer.U16At(at + 6 + (2L * s), (int)(record - at));
                    writer.U16At(record, 1);
                    writer.U16At(record + 2, lookup.LookupType);
                    writer.U32At(record + 4, (uint)(next - record));
                }
                else
                {
                    long offset = next - at;
                    if (offset > ushort.MaxValue)
                    {
                        return null;
                    }

                    writer.U16At(at + 6 + (2L * s), (int)offset);
                }

                next += Even(subtable.Length);
            }
        }

        return output;
    }

    private static SubsetNode ScriptListNode(ScriptList scripts)
    {
        var records = new List<(uint Tag, SubsetNode Script)>(scripts.Count);
        for (int i = 0; i < scripts.Count; i++)
        {
            if (scripts.GetScript(i) is not { } script)
            {
                continue;
            }

            var languages = new List<(uint Tag, SubsetNode LangSys)>(script.LanguageCount);
            for (int l = 0; l < script.LanguageCount; l++)
            {
                if (script.GetLanguage(l) is { } language)
                {
                    languages.Add((script.GetLanguageTag(l), LangSysNode(language)));
                }
            }

            var node = new SubsetNode();
            node.Offset16(script.DefaultLanguage is { } defaultLanguage ? LangSysNode(defaultLanguage) : null);
            node.U16(languages.Count);
            foreach ((uint tag, SubsetNode langSys) in languages)
            {
                node.U32(tag).Offset16(langSys);
            }

            records.Add((scripts.GetTag(i), node));
        }

        var list = new SubsetNode();
        list.U16(records.Count);
        foreach ((uint tag, SubsetNode script) in records)
        {
            list.U32(tag).Offset16(script);
        }

        return list;
    }

    private static SubsetNode LangSysNode(LangSysTable language)
    {
        var node = new SubsetNode();
        node.U16(0).U16(language.RequiredFeatureIndex < 0 ? 0xFFFF : language.RequiredFeatureIndex).U16(language.FeatureIndices.Count);
        foreach (ushort index in language.FeatureIndices)
        {
            node.U16(index);
        }

        return node;
    }

    private static SubsetNode FeatureListNode(FeatureList features)
    {
        var list = new SubsetNode();
        list.U16(features.Count);
        for (int i = 0; i < features.Count; i++)
        {
            uint tag = features.GetTag(i);
            FeatureTable? feature = features.GetFeature(i);
            var node = new SubsetNode();
            node.Offset16(feature is null ? null : FeatureParametersNode(tag, feature));
            IReadOnlyList<ushort> indices = feature?.LookupIndices ?? [];
            node.U16(indices.Count);
            foreach (ushort index in indices)
            {
                node.U16(index);
            }

            list.U32(tag).Offset16(node);
        }

        return list;
    }

    private static SubsetNode? FeatureParametersNode(uint tag, FeatureTable feature)
    {
        if (feature.ParametersPosition == LayoutData.None)
        {
            return null;
        }

        char first = (char)(tag >> 24);
        char second = (char)((tag >> 16) & 0xFF);
        bool numbered = char.IsAsciiDigit((char)((tag >> 8) & 0xFF)) && char.IsAsciiDigit((char)(tag & 0xFF));
        if (tag == 0x73697A65 && feature.TryGetSizeParameters(out SizeFeatureParameters size))
        {
            return new SubsetNode().U16(size.DesignSize).U16(size.SubfamilyId).U16(size.SubfamilyNameId).U16(size.RangeStart).U16(size.RangeEnd);
        }

        if (numbered && first == 's' && second == 's' && feature.TryGetStylisticSetParameters(out ushort uiNameId))
        {
            return new SubsetNode().U16(0).U16(uiNameId);
        }

        if (numbered && first == 'c' && second == 'v' && feature.TryGetCharacterVariantParameters(out CharacterVariantParameters? variant) && variant is not null)
        {
            SubsetNode node = new SubsetNode().U16(0).U16(variant.LabelNameId).U16(variant.TooltipNameId).U16(variant.SampleTextNameId)
                .U16(variant.NamedParameterCount).U16(variant.FirstParameterLabelNameId).U16(variant.Characters.Count);
            foreach (int character in variant.Characters)
            {
                node.U24(character);
            }

            return node;
        }

        return null;
    }

    private SubsetNode? GsubSubtable(LookupSubtable subtable)
    {
        return subtable switch
        {
            SingleSubstitutionSubtable single => SingleSubstitution(single),
            SequenceSubstitutionSubtable sequence => SequenceSubstitution(sequence),
            LigatureSubstitutionSubtable ligature => LigatureSubstitution(ligature),
            SequenceContextSubtable context => SequenceContext(context),
            ReverseChainSubstitutionSubtable reverse => ReverseChainSubstitution(reverse),
            _ => null,
        };
    }

    private SubsetNode? GposSubtable(OpenTypeLayoutTable table, LookupSubtable subtable)
    {
        return subtable switch
        {
            SinglePositioningSubtable single => SinglePositioning(single),
            PairPositioningSubtable pair => pair.Format == 1 ? PairPositioningGlyphs(table.Context.Data, pair) : PairPositioningClasses(table.Context.Data, pair),
            CursivePositioningSubtable cursive => CursivePositioning(cursive),
            MarkAttachmentSubtable mark => MarkAttachment(mark),
            MarkLigatureSubtable ligature => MarkLigature(ligature),
            SequenceContextSubtable context => SequenceContext(context),
            _ => null,
        };
    }

    private SubsetNode? SingleSubstitution(SingleSubstitutionSubtable subtable)
    {
        var glyphs = new List<ushort>();
        var substitutes = new List<ushort>();
        foreach ((ushort glyph, ushort mapped, int _) in Covered(subtable.Coverage))
        {
            if (subtable.TrySubstitute(glyph, out ushort substitute) && _map.TryMap(substitute, out ushort mappedSubstitute))
            {
                glyphs.Add(mapped);
                substitutes.Add(mappedSubstitute);
            }
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        int delta = substitutes[0] - glyphs[0];
        bool constant = true;
        for (int i = 1; i < glyphs.Count && constant; i++)
        {
            constant = substitutes[i] - glyphs[i] == delta;
        }

        var node = new SubsetNode();
        if (constant)
        {
            return node.U16(1).Offset16(CoverageNode(glyphs)).U16(delta & 0xFFFF);
        }

        node.U16(2).Offset16(CoverageNode(glyphs)).U16(substitutes.Count);
        foreach (ushort substitute in substitutes)
        {
            node.U16(substitute);
        }

        return node;
    }

    private SubsetNode? SequenceSubstitution(SequenceSubstitutionSubtable subtable)
    {
        bool alternate = subtable.LookupType == (int)GsubLookupType.Alternate;
        var glyphs = new List<ushort>();
        var sequences = new List<SubsetNode>();
        foreach ((ushort _, ushort mapped, int index) in Covered(subtable.Coverage))
        {
            if (index >= subtable.Count)
            {
                continue;
            }

            UInt16Array outputs = subtable.GetGlyphs(index);
            var kept = new List<ushort>(outputs.Count);
            bool complete = true;
            for (int i = 0; i < outputs.Count; i++)
            {
                if (_map.TryMap(outputs[i], out ushort output))
                {
                    kept.Add(output);
                }
                else
                {
                    complete = false;
                }
            }

            // A multiple substitution needs its whole sequence; an alternate set keeps the alternates that are left.
            if (alternate ? kept.Count == 0 : !complete)
            {
                continue;
            }

            SubsetNode sequence = new SubsetNode().U16(kept.Count);
            foreach (ushort output in kept)
            {
                sequence.U16(output);
            }

            glyphs.Add(mapped);
            sequences.Add(sequence);
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        SubsetNode node = new SubsetNode().U16(1).Offset16(CoverageNode(glyphs)).U16(sequences.Count);
        foreach (SubsetNode sequence in sequences)
        {
            node.Offset16(sequence);
        }

        return node;
    }

    private SubsetNode? LigatureSubstitution(LigatureSubstitutionSubtable subtable)
    {
        var glyphs = new List<ushort>();
        var sets = new List<SubsetNode>();
        foreach ((ushort _, ushort mapped, int index) in Covered(subtable.Coverage))
        {
            var ligatures = new List<SubsetNode>();
            int count = subtable.GetLigatureCount(index);
            for (int i = 0; i < count; i++)
            {
                LigatureRecord ligature = subtable.GetLigature(index, i);
                if (!_map.TryMap(ligature.Glyph, out ushort ligatureGlyph) || !TryMapAll(ligature.Components, out ushort[] components))
                {
                    continue;
                }

                SubsetNode node = new SubsetNode().U16(ligatureGlyph).U16(components.Length + 1);
                foreach (ushort component in components)
                {
                    node.U16(component);
                }

                ligatures.Add(node);
            }

            if (ligatures.Count == 0)
            {
                continue;
            }

            SubsetNode set = new SubsetNode().U16(ligatures.Count);
            foreach (SubsetNode ligature in ligatures)
            {
                set.Offset16(ligature);
            }

            glyphs.Add(mapped);
            sets.Add(set);
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        SubsetNode root = new SubsetNode().U16(1).Offset16(CoverageNode(glyphs)).U16(sets.Count);
        foreach (SubsetNode set in sets)
        {
            root.Offset16(set);
        }

        return root;
    }

    private SubsetNode? ReverseChainSubstitution(ReverseChainSubstitutionSubtable subtable)
    {
        var glyphs = new List<ushort>();
        var substitutes = new List<ushort>();
        foreach ((ushort _, ushort mapped, int index) in Covered(subtable.Coverage))
        {
            if (index < subtable.Substitutes.Count && _map.TryMap(subtable.Substitutes[index], out ushort substitute))
            {
                glyphs.Add(mapped);
                substitutes.Add(substitute);
            }
        }

        if (glyphs.Count == 0 || !TryCoverageNodes(subtable.BacktrackCoverages, out SubsetNode[] backtrack) || !TryCoverageNodes(subtable.LookaheadCoverages, out SubsetNode[] lookahead))
        {
            return null;
        }

        SubsetNode node = new SubsetNode().U16(1).Offset16(CoverageNode(glyphs));
        OffsetArray(node, backtrack);
        OffsetArray(node, lookahead);
        node.U16(substitutes.Count);
        foreach (ushort substitute in substitutes)
        {
            node.U16(substitute);
        }

        return node;
    }

    private SubsetNode? SequenceContext(SequenceContextSubtable subtable)
    {
        return subtable.ContextFormat switch
        {
            SequenceContextFormat.Glyphs => ContextGlyphs(subtable),
            SequenceContextFormat.Classes => ContextClasses(subtable),
            _ => ContextCoverages(subtable),
        };
    }

    private SubsetNode? ContextGlyphs(SequenceContextSubtable subtable)
    {
        var glyphs = new List<ushort>();
        var sets = new List<SubsetNode>();
        foreach ((ushort _, ushort mapped, int index) in Covered(subtable.Coverage))
        {
            var rules = new List<SubsetNode>();
            int count = subtable.GetRuleCount(index);
            for (int r = 0; r < count; r++)
            {
                SequenceRule rule = subtable.GetRule(index, r);
                if (TryMapAll(rule.Backtrack, out ushort[] backtrack) && TryMapAll(rule.Input, out ushort[] input) && TryMapAll(rule.Lookahead, out ushort[] lookahead))
                {
                    rules.Add(RuleNode(subtable.IsChained, backtrack, input, lookahead, rule.LookupRecords));
                }
            }

            if (rules.Count == 0)
            {
                continue;
            }

            glyphs.Add(mapped);
            sets.Add(RuleSetNode(rules));
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        SubsetNode node = new SubsetNode().U16(1).Offset16(CoverageNode(glyphs)).U16(sets.Count);
        foreach (SubsetNode set in sets)
        {
            node.Offset16(set);
        }

        return node;
    }

    private SubsetNode? ContextClasses(SequenceContextSubtable subtable)
    {
        List<ushort> glyphs = CoveredGlyphs(subtable.Coverage);
        if (glyphs.Count == 0)
        {
            return null;
        }

        SubsetNode node = new SubsetNode().U16(2).Offset16(CoverageNode(glyphs));
        if (subtable.IsChained)
        {
            node.Offset16(ClassDefNode(subtable.BacktrackClasses)).Offset16(ClassDefNode(subtable.InputClasses)).Offset16(ClassDefNode(subtable.LookaheadClasses));
        }
        else
        {
            node.Offset16(ClassDefNode(subtable.InputClasses));
        }

        node.U16(subtable.RuleSetCount);
        for (int set = 0; set < subtable.RuleSetCount; set++)
        {
            int count = subtable.GetRuleCount(set);
            if (count == 0)
            {
                node.Offset16(null);
                continue;
            }

            var rules = new List<SubsetNode>(count);
            for (int r = 0; r < count; r++)
            {
                SequenceRule rule = subtable.GetRule(set, r);
                rules.Add(RuleNode(subtable.IsChained, rule.Backtrack.ToArray(), rule.Input.ToArray(), rule.Lookahead.ToArray(), rule.LookupRecords));
            }

            node.Offset16(RuleSetNode(rules));
        }

        return node;
    }

    private SubsetNode? ContextCoverages(SequenceContextSubtable subtable)
    {
        if (!TryCoverageNodes(subtable.InputCoverages, out SubsetNode[] input)
            || !TryCoverageNodes(subtable.BacktrackCoverages, out SubsetNode[] backtrack)
            || !TryCoverageNodes(subtable.LookaheadCoverages, out SubsetNode[] lookahead)
            || input.Length == 0)
        {
            return null;
        }

        SequenceLookupRecords records = subtable.LookupRecords;
        SubsetNode node = new SubsetNode().U16(3);
        if (subtable.IsChained)
        {
            OffsetArray(node, backtrack);
            OffsetArray(node, input);
            OffsetArray(node, lookahead);
            node.U16(records.Count);
        }
        else
        {
            node.U16(input.Length).U16(records.Count);
            foreach (SubsetNode coverage in input)
            {
                node.Offset16(coverage);
            }
        }

        LookupRecords(node, records);
        return node;
    }

    private static SubsetNode RuleNode(bool chained, ushort[] backtrack, ushort[] input, ushort[] lookahead, SequenceLookupRecords records)
    {
        var node = new SubsetNode();
        if (chained)
        {
            node.U16(backtrack.Length);
            foreach (ushort glyph in backtrack)
            {
                node.U16(glyph);
            }

            node.U16(input.Length + 1);
            foreach (ushort glyph in input)
            {
                node.U16(glyph);
            }

            node.U16(lookahead.Length);
            foreach (ushort glyph in lookahead)
            {
                node.U16(glyph);
            }

            node.U16(records.Count);
        }
        else
        {
            node.U16(input.Length + 1).U16(records.Count);
            foreach (ushort glyph in input)
            {
                node.U16(glyph);
            }
        }

        LookupRecords(node, records);
        return node;
    }

    private static SubsetNode RuleSetNode(List<SubsetNode> rules)
    {
        SubsetNode node = new SubsetNode().U16(rules.Count);
        foreach (SubsetNode rule in rules)
        {
            node.Offset16(rule);
        }

        return node;
    }

    private static void LookupRecords(SubsetNode node, SequenceLookupRecords records)
    {
        for (int i = 0; i < records.Count; i++)
        {
            SequenceLookupRecord record = records[i];
            node.U16(record.SequenceIndex).U16(record.LookupListIndex);
        }
    }

    private SubsetNode? SinglePositioning(SinglePositioningSubtable subtable)
    {
        var glyphs = new List<ushort>();
        var values = new List<ValueRecord>();
        foreach ((ushort glyph, ushort mapped, int _) in Covered(subtable.Coverage))
        {
            if (subtable.TryGetValue(glyph, out ValueRecord value))
            {
                glyphs.Add(mapped);
                values.Add(value);
            }
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        ValueFormat format = Defined(subtable.ValueFormat);
        SubsetNode node = new SubsetNode().U16(subtable.Format).Offset16(CoverageNode(glyphs)).U16((int)format);
        if (subtable.Format == 1)
        {
            Value(node, values[0], format);
            return node;
        }

        node.U16(values.Count);
        foreach (ValueRecord value in values)
        {
            Value(node, value, format);
        }

        return node;
    }

    private SubsetNode? PairPositioningGlyphs(ReadOnlyMemory<byte> table, PairPositioningSubtable subtable)
    {
        ReadOnlySpan<byte> data = table.Span;
        ValueFormat first = subtable.FirstValueFormat;
        ValueFormat second = subtable.SecondValueFormat;
        int size1 = ValueRecord.SizeOf(first);
        int recordSize = 2 + size1 + ValueRecord.SizeOf(second);
        var glyphs = new List<ushort>();
        var sets = new List<SubsetNode>();
        foreach ((ushort _, ushort mapped, int index) in Covered(subtable.Coverage))
        {
            if (index >= subtable.PairSetCount)
            {
                continue;
            }

            long set = LayoutData.Offset16(data, subtable.Position, subtable.Position + 10 + (index * 2L));
            int count = set == LayoutData.None ? 0 : LayoutData.U16(data, set);
            if (count == 0 || !LayoutData.Fits(data, set + 2, (long)count * recordSize))
            {
                continue;
            }

            var pairs = new List<(ushort Second, long Record)>();
            for (int k = 0; k < count; k++)
            {
                long record = set + 2 + ((long)k * recordSize);
                if (_map.TryMap(LayoutData.U16(data, record), out ushort secondGlyph))
                {
                    pairs.Add((secondGlyph, record));
                }
            }

            if (pairs.Count == 0)
            {
                continue;
            }

            pairs.Sort(static (left, right) => left.Second.CompareTo(right.Second));
            SubsetNode node = new SubsetNode().U16(pairs.Count);
            ushort previous = 0;
            int written = 0;
            foreach ((ushort secondGlyph, long record) in pairs)
            {
                if (written > 0 && secondGlyph == previous)
                {
                    // The first record of a glyph is the one a binary search finds in a well-formed set.
                    continue;
                }

                node.U16(secondGlyph);
                Value(node, ValueRecord.Read(table, record + 2, first, set), Defined(first));
                Value(node, ValueRecord.Read(table, record + 2 + size1, second, set), Defined(second));
                previous = secondGlyph;
                written++;
            }

            node.SetU16(0, written);
            glyphs.Add(mapped);
            sets.Add(node);
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        SubsetNode root = new SubsetNode().U16(1).Offset16(CoverageNode(glyphs)).U16((int)Defined(first)).U16((int)Defined(second)).U16(sets.Count);
        foreach (SubsetNode set in sets)
        {
            root.Offset16(set);
        }

        return root;
    }

    private SubsetNode? PairPositioningClasses(ReadOnlyMemory<byte> table, PairPositioningSubtable subtable)
    {
        List<ushort> glyphs = CoveredGlyphs(subtable.Coverage);
        if (glyphs.Count == 0)
        {
            return null;
        }

        ValueFormat first = subtable.FirstValueFormat;
        ValueFormat second = subtable.SecondValueFormat;
        int size1 = ValueRecord.SizeOf(first);
        int recordSize = size1 + ValueRecord.SizeOf(second);
        SubsetNode node = new SubsetNode().U16(2).Offset16(CoverageNode(glyphs)).U16((int)Defined(first)).U16((int)Defined(second))
            .Offset16(ClassDefNode(subtable.FirstClasses)).Offset16(ClassDefNode(subtable.SecondClasses))
            .U16(subtable.Class1Count).U16(subtable.Class2Count);
        for (int class1 = 0; class1 < subtable.Class1Count && recordSize > 0; class1++)
        {
            for (int class2 = 0; class2 < subtable.Class2Count; class2++)
            {
                long record = subtable.Position + 16 + ((((long)class1 * subtable.Class2Count) + class2) * recordSize);
                Value(node, ValueRecord.Read(table, record, first, subtable.Position), Defined(first));
                Value(node, ValueRecord.Read(table, record + size1, second, subtable.Position), Defined(second));
            }
        }

        return node;
    }

    private SubsetNode? CursivePositioning(CursivePositioningSubtable subtable)
    {
        var glyphs = new List<ushort>();
        var anchors = new List<(AnchorTable Entry, AnchorTable Exit)>();
        foreach ((ushort glyph, ushort mapped, int _) in Covered(subtable.Coverage))
        {
            if (subtable.TryGetAnchors(glyph, out AnchorTable entry, out AnchorTable exit))
            {
                glyphs.Add(mapped);
                anchors.Add((entry, exit));
            }
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        SubsetNode node = new SubsetNode().U16(1).Offset16(CoverageNode(glyphs)).U16(anchors.Count);
        foreach ((AnchorTable entry, AnchorTable exit) in anchors)
        {
            node.Offset16(AnchorNode(entry)).Offset16(AnchorNode(exit));
        }

        return node;
    }

    private SubsetNode? MarkAttachment(MarkAttachmentSubtable subtable)
    {
        if (!TryMarkArray(subtable.Coverage, subtable.Marks, out List<ushort> marks, out SubsetNode markArray))
        {
            return null;
        }

        var bases = new List<ushort>();
        SubsetNode baseArray = new SubsetNode().U16(0);
        foreach ((ushort _, ushort mapped, int index) in Covered(subtable.BaseCoverage))
        {
            if (index >= subtable.Bases.Rows)
            {
                continue;
            }

            bases.Add(mapped);
            for (int markClass = 0; markClass < subtable.MarkClassCount; markClass++)
            {
                baseArray.Offset16(AnchorNode(subtable.Bases.GetAnchor(index, markClass)));
            }
        }

        if (bases.Count == 0)
        {
            return null;
        }

        baseArray.SetU16(0, bases.Count);
        return new SubsetNode().U16(1).Offset16(CoverageNode(marks)).Offset16(CoverageNode(bases)).U16(subtable.MarkClassCount).Offset16(markArray).Offset16(baseArray);
    }

    private SubsetNode? MarkLigature(MarkLigatureSubtable subtable)
    {
        if (!TryMarkArray(subtable.Coverage, subtable.Marks, out List<ushort> marks, out SubsetNode markArray))
        {
            return null;
        }

        var ligatures = new List<ushort>();
        var attachments = new List<SubsetNode>();
        foreach ((ushort _, ushort mapped, int index) in Covered(subtable.LigatureCoverage))
        {
            if (index >= subtable.LigatureCount)
            {
                continue;
            }

            AnchorMatrix anchors = subtable.GetLigatureAnchors(index);
            SubsetNode attach = new SubsetNode().U16(anchors.Rows);
            for (int component = 0; component < anchors.Rows; component++)
            {
                for (int markClass = 0; markClass < subtable.MarkClassCount; markClass++)
                {
                    attach.Offset16(AnchorNode(anchors.GetAnchor(component, markClass)));
                }
            }

            ligatures.Add(mapped);
            attachments.Add(attach);
        }

        if (ligatures.Count == 0)
        {
            return null;
        }

        SubsetNode ligatureArray = new SubsetNode().U16(attachments.Count);
        foreach (SubsetNode attach in attachments)
        {
            ligatureArray.Offset16(attach);
        }

        return new SubsetNode().U16(1).Offset16(CoverageNode(marks)).Offset16(CoverageNode(ligatures)).U16(subtable.MarkClassCount).Offset16(markArray).Offset16(ligatureArray);
    }

    private bool TryMarkArray(CoverageTable coverage, MarkArray array, out List<ushort> marks, out SubsetNode node)
    {
        marks = [];
        node = new SubsetNode().U16(0);
        foreach ((ushort _, ushort mapped, int index) in Covered(coverage))
        {
            if (array.TryGetMark(index, out int markClass, out AnchorTable anchor))
            {
                marks.Add(mapped);
                node.U16(markClass).Offset16(AnchorNode(anchor));
            }
        }

        node.SetU16(0, marks.Count);
        return marks.Count > 0;
    }

    // ---- GDEF ----------------------------------------------------------------------------------------------------------------------

    private byte[]? SubsetGdef(GdefTable gdef)
    {
        bool markSets = gdef.MarkGlyphSetCount > 0;
        SubsetNode root = new SubsetNode().U16(1).U16(markSets ? 2 : 0);
        root.Offset16(gdef.GlyphClasses is { } classes ? ClassDefNode(classes) : null);
        root.Offset16(AttachListNode(gdef));
        root.Offset16(LigatureCaretListNode(gdef));
        root.Offset16(gdef.MarkAttachmentClasses is { } markClasses ? ClassDefNode(markClasses) : null);
        if (markSets)
        {
            SubsetNode sets = new SubsetNode().U16(1).U16(gdef.MarkGlyphSetCount);
            for (int i = 0; i < gdef.MarkGlyphSetCount; i++)
            {
                sets.Offset32(CoverageNode(gdef.GetMarkGlyphSet(i) is { } set ? CoveredGlyphs(set) : []));
            }

            root.Offset16(sets);
        }

        return SubsetPacker.TryPack(root, out byte[] packed) ? packed : null;
    }

    private SubsetNode? AttachListNode(GdefTable gdef)
    {
        var glyphs = new List<ushort>();
        var points = new List<SubsetNode>();
        IReadOnlyList<ushort> kept = _map.KeptGlyphs;
        for (int i = 0; i < kept.Count; i++)
        {
            UInt16Array indices = gdef.GetAttachmentPoints(kept[i]);
            if (indices.Count == 0)
            {
                continue;
            }

            SubsetNode node = new SubsetNode().U16(indices.Count);
            for (int p = 0; p < indices.Count; p++)
            {
                node.U16(indices[p]);
            }

            glyphs.Add(_map.SubsetIdOfKept(i));
            points.Add(node);
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        SubsetNode list = new SubsetNode().Offset16(CoverageNode(glyphs)).U16(points.Count);
        foreach (SubsetNode node in points)
        {
            list.Offset16(node);
        }

        return list;
    }

    private SubsetNode? LigatureCaretListNode(GdefTable gdef)
    {
        var glyphs = new List<ushort>();
        var carets = new List<SubsetNode>();
        IReadOnlyList<ushort> kept = _map.KeptGlyphs;
        for (int i = 0; i < kept.Count; i++)
        {
            int count = gdef.GetLigatureCaretCount(kept[i]);
            if (count == 0)
            {
                continue;
            }

            SubsetNode node = new SubsetNode().U16(count);
            for (int c = 0; c < count; c++)
            {
                CaretValue caret = gdef.GetLigatureCaret(kept[i], c);
                SubsetNode? device = caret.Format == 3 ? DeviceNode(caret.Device) : null;
                node.Offset16(caret.Format switch
                {
                    2 => new SubsetNode().U16(2).U16(caret.PointIndex),
                    3 when device is not null => new SubsetNode().U16(3).U16(caret.Coordinate).Offset16(device),
                    _ => new SubsetNode().U16(1).U16(caret.Coordinate),
                });
            }

            glyphs.Add(_map.SubsetIdOfKept(i));
            carets.Add(node);
        }

        if (glyphs.Count == 0)
        {
            return null;
        }

        SubsetNode list = new SubsetNode().Offset16(CoverageNode(glyphs)).U16(carets.Count);
        foreach (SubsetNode node in carets)
        {
            list.Offset16(node);
        }

        return list;
    }

    // ---- kern ----------------------------------------------------------------------------------------------------------------------

    private byte[]? SubsetKern()
    {
        var kern = KernTable.Load(_face.Directory, new DiagnosticsReporter(DiagnosticsSinks.Null));
        if (kern is null || kern.Subtables.Count == 0)
        {
            return null;
        }

        IReadOnlyList<ushort> kept = _map.KeptGlyphs;
        if ((long)kept.Count * kept.Count > MaxKernProbes)
        {
            if (_map.RetainsGlyphIds && _face.Directory.TryGetTable(KernTable.Tag, out ReadOnlyMemory<byte> whole))
            {
                // The glyph IDs do not change, so the pairs of glyphs that are left out are harmless.
                return whole.ToArray();
            }

            FontFaults.ReportFault(_face.Reporter, _face.Directory.Source.Name, null, "face subset/kern", "The kern table of a subset of more than 4096 glyphs is not subset; it is left out of the subset.");
            return null;
        }

        var subtables = new List<SubsetNode>();
        foreach (KernSubtable subtable in kern.Subtables)
        {
            bool additive = !subtable.IsMinimum && !subtable.IsOverride;
            int coverage = 0x0001 | (subtable.IsMinimum ? 0x0002 : 0) | (subtable.IsOverride ? 0x0008 : 0);
            var pairs = new List<(ushort Left, ushort Right, int Value)>();
            for (int left = 0; left < kept.Count; left++)
            {
                for (int right = 0; right < kept.Count; right++)
                {
                    if (subtable.TryGetValue(kept[left], kept[right], out int value) && (value != 0 || !additive))
                    {
                        pairs.Add((_map.SubsetIdOfKept(left), _map.SubsetIdOfKept(right), value));
                    }
                }
            }

            for (int start = 0; start < pairs.Count; start += MaxKernPairsPerSubtable)
            {
                int count = Math.Min(MaxKernPairsPerSubtable, pairs.Count - start);
                int searchRange = (1 << BitOperations.Log2((uint)count)) * 6;
                SubsetNode node = new SubsetNode().U16(0).U16(14 + (count * 6)).U16(coverage)
                    .U16(count).U16(searchRange).U16(BitOperations.Log2((uint)count)).U16((count * 6) - searchRange);
                for (int i = start; i < start + count; i++)
                {
                    node.U16(pairs[i].Left).U16(pairs[i].Right).U16(pairs[i].Value & 0xFFFF);
                }

                subtables.Add(node);
            }
        }

        if (subtables.Count == 0 || subtables.Count > ushort.MaxValue)
        {
            return null;
        }

        SubsetNode table = new SubsetNode().U16(0).U16(subtables.Count);
        foreach (SubsetNode subtable in subtables)
        {
            table.Bytes(subtable.Data);
        }

        return table.ToArray();
    }

    // ---- Shared structures ---------------------------------------------------------------------------------------------------------

    /// <summary>Lists the kept glyphs of a coverage with their subset IDs and coverage indexes, in ascending order of subset ID.</summary>
    private List<(ushort Glyph, ushort Mapped, int Index)> Covered(CoverageTable coverage)
    {
        var covered = new List<(ushort Glyph, ushort Mapped, int Index)>();
        IReadOnlyList<ushort> kept = _map.KeptGlyphs;
        if (kept.Count < coverage.GlyphCount)
        {
            for (int i = 0; i < kept.Count; i++)
            {
                int index = coverage.IndexOf(kept[i]);
                if (index >= 0)
                {
                    covered.Add((kept[i], _map.SubsetIdOfKept(i), index));
                }
            }

            return covered;
        }

        int previous = -1;
        foreach (ushort glyph in coverage.GetGlyphs())
        {
            if (glyph != previous && _map.TryMap(glyph, out ushort mapped))
            {
                covered.Add((glyph, mapped, coverage.IndexOf(glyph)));
            }

            previous = glyph;
        }

        covered.Sort(static (left, right) => left.Mapped.CompareTo(right.Mapped));
        return covered;
    }

    private List<ushort> CoveredGlyphs(CoverageTable coverage)
    {
        List<(ushort Glyph, ushort Mapped, int Index)> covered = Covered(coverage);
        var glyphs = new List<ushort>(covered.Count);
        foreach ((ushort _, ushort mapped, int _) in covered)
        {
            glyphs.Add(mapped);
        }

        return glyphs;
    }

    private bool TryCoverageNodes(IReadOnlyList<CoverageTable> coverages, out SubsetNode[] nodes)
    {
        nodes = new SubsetNode[coverages.Count];
        for (int i = 0; i < coverages.Count; i++)
        {
            List<ushort> glyphs = CoveredGlyphs(coverages[i]);
            if (glyphs.Count == 0)
            {
                // A position that no kept glyph can fill: the rule can never match.
                return false;
            }

            nodes[i] = CoverageNode(glyphs);
        }

        return true;
    }

    private bool TryMapAll(UInt16Array glyphs, out ushort[] mapped)
    {
        mapped = new ushort[glyphs.Count];
        for (int i = 0; i < mapped.Length; i++)
        {
            if (!_map.TryMap(glyphs[i], out mapped[i]))
            {
                return false;
            }
        }

        return true;
    }

    private SubsetNode ClassDefNode(ClassDefinition classes)
    {
        var entries = new List<(ushort Glyph, int Class)>();
        IReadOnlyList<ushort> kept = _map.KeptGlyphs;
        for (int i = 0; i < kept.Count; i++)
        {
            int value = classes.GetClass(kept[i]);
            if (value != 0)
            {
                entries.Add((_map.SubsetIdOfKept(i), value));
            }
        }

        if (entries.Count == 0)
        {
            return new SubsetNode().U16(2).U16(0);
        }

        int ranges = 1;
        for (int i = 1; i < entries.Count; i++)
        {
            if (entries[i].Glyph != entries[i - 1].Glyph + 1 || entries[i].Class != entries[i - 1].Class)
            {
                ranges++;
            }
        }

        int span = entries[^1].Glyph - entries[0].Glyph + 1;
        var node = new SubsetNode();
        if (6 + (2L * span) <= 4 + (6L * ranges))
        {
            node.U16(1).U16(entries[0].Glyph).U16(span);
            int next = 0;
            for (int glyph = entries[0].Glyph; glyph <= entries[^1].Glyph; glyph++)
            {
                if (entries[next].Glyph == glyph)
                {
                    node.U16(entries[next++].Class);
                }
                else
                {
                    node.U16(0);
                }
            }

            return node;
        }

        node.U16(2).U16(ranges);
        int start = 0;
        for (int i = 1; i <= entries.Count; i++)
        {
            if (i == entries.Count || entries[i].Glyph != entries[i - 1].Glyph + 1 || entries[i].Class != entries[i - 1].Class)
            {
                node.U16(entries[start].Glyph).U16(entries[i - 1].Glyph).U16(entries[start].Class);
                start = i;
            }
        }

        return node;
    }

    private static SubsetNode CoverageNode(List<ushort> glyphs)
    {
        int ranges = 0;
        for (int i = 0; i < glyphs.Count; i++)
        {
            if (i == 0 || glyphs[i] != glyphs[i - 1] + 1)
            {
                ranges++;
            }
        }

        var node = new SubsetNode();
        if (2L * glyphs.Count <= 6L * ranges)
        {
            node.U16(1).U16(glyphs.Count);
            foreach (ushort glyph in glyphs)
            {
                node.U16(glyph);
            }

            return node;
        }

        node.U16(2).U16(ranges);
        int start = 0;
        for (int i = 1; i <= glyphs.Count; i++)
        {
            if (i == glyphs.Count || glyphs[i] != glyphs[i - 1] + 1)
            {
                node.U16(glyphs[start]).U16(glyphs[i - 1]).U16(start);
                start = i;
            }
        }

        return node;
    }

    private static void OffsetArray(SubsetNode node, SubsetNode[] children)
    {
        node.U16(children.Length);
        foreach (SubsetNode child in children)
        {
            node.Offset16(child);
        }
    }

    private static ValueFormat Defined(ValueFormat format)
    {
        return format & (ValueFormat)0xFF;
    }

    private static void Value(SubsetNode node, in ValueRecord value, ValueFormat format)
    {
        if ((format & ValueFormat.XPlacement) != 0)
        {
            node.U16(value.XPlacement & 0xFFFF);
        }

        if ((format & ValueFormat.YPlacement) != 0)
        {
            node.U16(value.YPlacement & 0xFFFF);
        }

        if ((format & ValueFormat.XAdvance) != 0)
        {
            node.U16(value.XAdvance & 0xFFFF);
        }

        if ((format & ValueFormat.YAdvance) != 0)
        {
            node.U16(value.YAdvance & 0xFFFF);
        }

        if ((format & ValueFormat.XPlacementDevice) != 0)
        {
            node.Offset16(DeviceNode(value.XPlacementDevice));
        }

        if ((format & ValueFormat.YPlacementDevice) != 0)
        {
            node.Offset16(DeviceNode(value.YPlacementDevice));
        }

        if ((format & ValueFormat.XAdvanceDevice) != 0)
        {
            node.Offset16(DeviceNode(value.XAdvanceDevice));
        }

        if ((format & ValueFormat.YAdvanceDevice) != 0)
        {
            node.Offset16(DeviceNode(value.YAdvanceDevice));
        }
    }

    private static SubsetNode? AnchorNode(AnchorTable anchor)
    {
        switch (anchor.Format)
        {
            case 1:
                return new SubsetNode().U16(1).U16(anchor.X & 0xFFFF).U16(anchor.Y & 0xFFFF);
            case 2:
                return new SubsetNode().U16(2).U16(anchor.X & 0xFFFF).U16(anchor.Y & 0xFFFF).U16(anchor.AnchorPoint);
            case 3:
                SubsetNode? x = DeviceNode(anchor.XDevice);
                SubsetNode? y = DeviceNode(anchor.YDevice);
                return x is null && y is null
                    ? new SubsetNode().U16(1).U16(anchor.X & 0xFFFF).U16(anchor.Y & 0xFFFF)
                    : new SubsetNode().U16(3).U16(anchor.X & 0xFFFF).U16(anchor.Y & 0xFFFF).Offset16(x).Offset16(y);
            default:
                return null;
        }
    }

    /// <summary>Rewrites a device table from its deltas; a variation-index table (and an absent one) gives no table.</summary>
    private static SubsetNode? DeviceNode(DeviceTable device)
    {
        if (device.Kind != DeviceTableKind.Device)
        {
            return null;
        }

        int bits = 1 << device.DeltaFormat;
        int perWord = 16 / bits;
        int mask = (1 << bits) - 1;
        int count = device.EndSize - device.StartSize + 1;
        SubsetNode node = new SubsetNode().U16(device.StartSize).U16(device.EndSize).U16(device.DeltaFormat);
        for (int first = 0; first < count; first += perWord)
        {
            int word = 0;
            for (int k = 0; k < perWord && first + k < count; k++)
            {
                word |= (device.GetDelta(device.StartSize + first + k) & mask) << (16 - (bits * (k + 1)));
            }

            node.U16(word);
        }

        return node;
    }

    private static long Even(long length)
    {
        return (length + 1) & ~1L;
    }

    /// <summary>One lookup of a subset layout table: its type and flags and its packed subtables.</summary>
    private sealed record LookupOutput(int LookupType, int Flags, int MarkFilteringSet, byte[][] Subtables);

    /// <summary>Writes big-endian fields at absolute positions of a buffer.</summary>
    private readonly ref struct SpanWriter
    {
        private readonly Span<byte> _span;

        public SpanWriter(Span<byte> span)
        {
            _span = span;
        }

        public void U16At(long position, int value)
        {
            _span[(int)position] = (byte)(value >> 8);
            _span[(int)position + 1] = (byte)value;
        }

        public void U32At(long position, uint value)
        {
            U16At(position, (int)(value >> 16));
            U16At(position + 2, (int)(value & 0xFFFF));
        }
    }
}

/// <summary>The glyph mapping of a subset: which glyphs of the face are kept and the glyph ID each has in the subset (FR-LYT-359).</summary>
internal sealed class SubsetGlyphMap
{
    private readonly int[] _subsetIdByOriginal;
    private readonly ushort[] _kept;
    private readonly ushort[] _subsetIdOfKept;

    /// <summary>Initializes the mapping from the set of kept glyphs.</summary>
    /// <param name="keep">For each glyph of the face, whether it is kept; glyph 0 must be kept.</param>
    /// <param name="retainGlyphIds">Whether the kept glyphs keep their IDs; otherwise they are numbered in ascending original order.</param>
    public SubsetGlyphMap(bool[] keep, bool retainGlyphIds)
    {
        _subsetIdByOriginal = new int[keep.Length];
        var kept = new List<ushort>();
        for (int glyph = 0; glyph < keep.Length; glyph++)
        {
            if (keep[glyph])
            {
                _subsetIdByOriginal[glyph] = retainGlyphIds ? glyph : kept.Count;
                kept.Add((ushort)glyph);
            }
            else
            {
                _subsetIdByOriginal[glyph] = -1;
            }
        }

        _kept = [.. kept];
        _subsetIdOfKept = new ushort[_kept.Length];
        for (int i = 0; i < _kept.Length; i++)
        {
            _subsetIdOfKept[i] = (ushort)_subsetIdByOriginal[_kept[i]];
        }

        RetainsGlyphIds = retainGlyphIds;
        SubsetGlyphCount = retainGlyphIds ? _kept[^1] + 1 : _kept.Length;
        OriginalIdBySubset = new int[SubsetGlyphCount];
        Array.Fill(OriginalIdBySubset, -1);
        foreach (ushort glyph in _kept)
        {
            OriginalIdBySubset[_subsetIdByOriginal[glyph]] = glyph;
        }
    }

    /// <summary>Gets the original IDs of the kept glyphs, in ascending order.</summary>
    public IReadOnlyList<ushort> KeptGlyphs => _kept;

    /// <summary>Gets a value indicating whether the kept glyphs keep their IDs.</summary>
    public bool RetainsGlyphIds { get; }

    /// <summary>Gets the number of glyphs of the subset.</summary>
    public int SubsetGlyphCount { get; }

    /// <summary>Gets, for each glyph of the subset, its original ID or -1 for a placeholder.</summary>
    public int[] OriginalIdBySubset { get; }

    /// <summary>Gets, for each glyph of the face, its subset ID or -1 when it is not kept.</summary>
    public int[] SubsetIdByOriginal => _subsetIdByOriginal;

    /// <summary>Gets the subset ID of the kept glyph at an index of <see cref="KeptGlyphs"/>.</summary>
    /// <param name="keptIndex">The index in <see cref="KeptGlyphs"/>.</param>
    /// <returns>The subset ID.</returns>
    public ushort SubsetIdOfKept(int keptIndex)
    {
        return _subsetIdOfKept[keptIndex];
    }

    /// <summary>Maps an original glyph ID to its subset ID.</summary>
    /// <param name="glyph">The original glyph ID; any value.</param>
    /// <param name="mapped">The subset ID; 0 when the glyph is not kept.</param>
    /// <returns><see langword="true"/> when the glyph is kept.</returns>
    public bool TryMap(int glyph, out ushort mapped)
    {
        int found = (uint)glyph < (uint)_subsetIdByOriginal.Length ? _subsetIdByOriginal[glyph] : -1;
        mapped = found < 0 ? (ushort)0 : (ushort)found;
        return found >= 0;
    }
}

/// <summary>A structure of an OpenType table being written: big-endian fields and offsets to other structures, laid out by <see cref="SubsetPacker"/>.</summary>
internal sealed class SubsetNode
{
    private readonly List<byte> _bytes = new(16);
    private List<SubsetLink>? _links;

    /// <summary>Gets the bytes written so far; offsets are zero until the node is packed.</summary>
    public List<byte> Data => _bytes;

    /// <summary>Gets the offsets to other structures, or <see langword="null"/> for a node without any.</summary>
    public List<SubsetLink>? Links => _links;

    /// <summary>Writes a <c>uint8</c>.</summary>
    /// <param name="value">The value; the low 8 bits are written.</param>
    /// <returns>This node.</returns>
    public SubsetNode U8(int value)
    {
        _bytes.Add((byte)value);
        return this;
    }

    /// <summary>Writes a <c>uint16</c> or <c>int16</c>.</summary>
    /// <param name="value">The value; the low 16 bits are written.</param>
    /// <returns>This node.</returns>
    public SubsetNode U16(int value)
    {
        _bytes.Add((byte)(value >> 8));
        _bytes.Add((byte)value);
        return this;
    }

    /// <summary>Writes a <c>uint24</c>.</summary>
    /// <param name="value">The value; the low 24 bits are written.</param>
    /// <returns>This node.</returns>
    public SubsetNode U24(int value)
    {
        _bytes.Add((byte)(value >> 16));
        return U16(value & 0xFFFF);
    }

    /// <summary>Writes a <c>uint32</c>.</summary>
    /// <param name="value">The value.</param>
    /// <returns>This node.</returns>
    public SubsetNode U32(uint value)
    {
        U16((int)(value >> 16));
        return U16((int)(value & 0xFFFF));
    }

    /// <summary>Writes bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>This node.</returns>
    public SubsetNode Bytes(IEnumerable<byte> bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    /// <summary>Writes an <c>Offset16</c> to another structure, counted from the start of this one.</summary>
    /// <param name="child">The structure, or <see langword="null"/> for a null offset.</param>
    /// <returns>This node.</returns>
    public SubsetNode Offset16(SubsetNode? child)
    {
        if (child is not null)
        {
            (_links ??= []).Add(new SubsetLink(_bytes.Count, child, 2));
        }

        return U16(0);
    }

    /// <summary>Writes an <c>Offset32</c> to another structure, counted from the start of this one.</summary>
    /// <param name="child">The structure, or <see langword="null"/> for a null offset.</param>
    /// <returns>This node.</returns>
    public SubsetNode Offset32(SubsetNode? child)
    {
        if (child is not null)
        {
            (_links ??= []).Add(new SubsetLink(_bytes.Count, child, 4));
        }

        return U32(0);
    }

    /// <summary>Replaces a <c>uint16</c> written before.</summary>
    /// <param name="position">The position of the field in this node.</param>
    /// <param name="value">The value.</param>
    public void SetU16(int position, int value)
    {
        _bytes[position] = (byte)(value >> 8);
        _bytes[position + 1] = (byte)value;
    }

    /// <summary>Copies the bytes of a node without offsets.</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToArray()
    {
        return [.. _bytes];
    }
}

/// <summary>An offset field of a <see cref="SubsetNode"/>.</summary>
/// <param name="Position">The position of the field in its node.</param>
/// <param name="Child">The structure it points to.</param>
/// <param name="Size">2 for an <c>Offset16</c>, 4 for an <c>Offset32</c>.</param>
internal readonly record struct SubsetLink(int Position, SubsetNode Child, int Size);

/// <summary>
/// Lays out a tree of <see cref="SubsetNode"/> structures: each structure after its parent, depth first, at even positions, with
/// identical structures that have no offsets of their own stored once when an earlier copy lies after the parent that refers to it.
/// </summary>
internal static class SubsetPacker
{
    /// <summary>Lays out a tree and resolves its offsets.</summary>
    /// <param name="root">The root structure.</param>
    /// <param name="packed">The bytes, the root first.</param>
    /// <returns><see langword="false"/> when an offset does not fit its field.</returns>
    public static bool TryPack(SubsetNode root, out byte[] packed)
    {
        var output = new List<byte>(256);
        var positions = new Dictionary<SubsetNode, int>(ReferenceEqualityComparer.Instance);
        var leaves = new Dictionary<byte[], int>(ByteSequenceComparer.Instance);
        var order = new List<SubsetNode>();
        Place(root, output, positions, leaves, order);
        byte[] bytes = [.. output];
        foreach (SubsetNode node in order)
        {
            if (node.Links is null)
            {
                continue;
            }

            int start = positions[node];
            foreach (SubsetLink link in node.Links)
            {
                long offset = (long)positions[link.Child] - start;
                if (offset <= 0 || offset > (link.Size == 2 ? ushort.MaxValue : int.MaxValue))
                {
                    packed = [];
                    return false;
                }

                int at = start + link.Position;
                if (link.Size == 4)
                {
                    bytes[at++] = (byte)(offset >> 24);
                    bytes[at++] = (byte)(offset >> 16);
                }

                bytes[at] = (byte)(offset >> 8);
                bytes[at + 1] = (byte)offset;
            }
        }

        packed = bytes;
        return true;
    }

    private static void Place(SubsetNode node, List<byte> output, Dictionary<SubsetNode, int> positions, Dictionary<byte[], int> leaves, List<SubsetNode> order)
    {
        int start = output.Count;
        positions[node] = start;
        order.Add(node);
        output.AddRange(node.Data);
        if ((output.Count & 1) != 0)
        {
            output.Add(0);
        }

        if (node.Links is null)
        {
            return;
        }

        foreach (SubsetLink link in node.Links)
        {
            SubsetNode child = link.Child;
            if (positions.ContainsKey(child))
            {
                continue;
            }

            if (child.Links is null)
            {
                byte[] key = child.ToArray();
                if (leaves.TryGetValue(key, out int existing) && existing > start)
                {
                    positions[child] = existing;
                    continue;
                }

                leaves[key] = output.Count;
            }

            Place(child, output, positions, leaves, order);
        }
    }

    /// <summary>Compares byte arrays by content.</summary>
    private sealed class ByteSequenceComparer : IEqualityComparer<byte[]>
    {
        public static ByteSequenceComparer Instance { get; } = new();

        public bool Equals(byte[]? x, byte[]? y)
        {
            return x.AsSpan().SequenceEqual(y);
        }

        public int GetHashCode(byte[] obj)
        {
            var hash = default(HashCode);
            hash.AddBytes(obj);
            return hash.ToHashCode();
        }
    }
}
