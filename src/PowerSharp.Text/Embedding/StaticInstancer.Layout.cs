// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Embedding;

/// <content>The layout tables of an instance: <c>GDEF</c> and <c>GPOS</c> variation deltas folded in, feature variations applied.</content>
public static partial class StaticInstancer
{
    private const int GposExtension = 9;

    /// <summary>Adds the <c>GDEF</c>, <c>GPOS</c> and <c>GSUB</c> tables of the instance that differ from those of the face.</summary>
    private static void AddLayoutTables(FontFace face, in VariationCoordinates coordinates, Dictionary<uint, ReadOnlyMemory<byte>> tables)
    {
        SfntDirectory directory = face.Directory;
        ItemVariationInstance? deltas = null;
        if (face.Gdef is { ItemVariationStorePosition: >= 0 } gdef && ItemVariationStore.Parse(gdef.Data, gdef.ItemVariationStorePosition) is { } store)
        {
            deltas = store.CreateInstance(coordinates.Normalized);
        }

        short[] location = new short[coordinates.Normalized.Length];
        for (int i = 0; i < location.Length; i++)
        {
            location[i] = (short)Math.Clamp(coordinates.Normalized[i], short.MinValue, short.MaxValue);
        }

        ReadOnlyMemory<byte> gdefSource = Table(directory, SfntTag.Gdef);
        if (gdefSource.Length >= 18 && U16(gdefSource.Span, 0) == 1 && U16(gdefSource.Span, 2) >= 3)
        {
            byte[] table = gdefSource.ToArray();
            var patcher = new DeltaPatcher(table, deltas);
            patcher.PatchCarets();

            // The deltas are folded in; the store goes (OpenType 1.9.1, "GDEF": a null itemVarStoreOffset).
            BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(14), 0);
            patcher.Report(face, "GDEF");
            tables[SfntTag.Gdef] = table;
        }

        ReadOnlyMemory<byte> gposSource = Table(directory, SfntTag.Gpos);
        if (gposSource.Length >= 10 && U16(gposSource.Span, 0) == 1)
        {
            byte[] table = gposSource.ToArray();
            var patcher = new DeltaPatcher(table, deltas);
            patcher.PatchPositioning();
            patcher.Report(face, "GPOS");
            ApplyFeatureVariations(face, "GPOS", ref table, face.Gpos?.FeatureVariations, location);
            tables[SfntTag.Gpos] = table;
        }

        ReadOnlyMemory<byte> gsubSource = Table(directory, SfntTag.Gsub);
        if (gsubSource.Length >= 14 && U16(gsubSource.Span, 0) == 1 && U16(gsubSource.Span, 2) >= 1)
        {
            byte[] table = gsubSource.ToArray();
            ApplyFeatureVariations(face, "GSUB", ref table, face.Gsub?.FeatureVariations, location);
            tables[SfntTag.Gsub] = table;
        }
    }

    /// <summary>
    /// Applies the feature variations of a <c>GSUB</c> or <c>GPOS</c> table at the instance: the features that the first matching record
    /// substitutes point at their alternate feature tables, and the feature variations offset is set to null.
    /// </summary>
    private static void ApplyFeatureVariations(FontFace face, string tag, ref byte[] table, FeatureVariations? variations, short[] location)
    {
        if (table.Length < 14 || U16(table, 2) < 1)
        {
            return;
        }

        int featureList = U16(table, 6);
        int match = variations?.FindMatch(location) ?? -1;
        if (match >= 0 && featureList != 0)
        {
            int featureCount = featureList + 2 <= table.Length ? U16(table, featureList) : 0;
            var appended = new List<byte>();
            foreach (FeatureSubstitution substitution in variations!.GetRecord(match).Substitutions)
            {
                int field = featureList + 2 + (6 * substitution.FeatureIndex) + 4;
                if (substitution.FeatureIndex >= featureCount || field + 2 > table.Length)
                {
                    continue;
                }

                long offset = substitution.Feature.Position - featureList;
                if (offset is > 0 and <= ushort.MaxValue)
                {
                    Put16(table, field, (int)offset);
                    continue;
                }

                // The alternate table lies before the feature list or too far after it: a copy at the end of the table, when it is in reach.
                long copy = ((table.Length + 1L) & ~1L) + appended.Count;
                if (copy - featureList > ushort.MaxValue)
                {
                    face.ReportLayoutFault(tag, string.Create(CultureInfo.InvariantCulture, $"The alternate feature table of feature {substitution.FeatureIndex} that the static instance selects is out of reach of the feature list; the feature keeps its default lookups."));
                    continue;
                }

                IReadOnlyList<ushort> lookups = substitution.Feature.LookupIndices;
                AddU16(appended, 0);
                AddU16(appended, lookups.Count);
                foreach (ushort lookup in lookups)
                {
                    AddU16(appended, lookup);
                }

                Put16(table, field, (int)(copy - featureList));
            }

            if (appended.Count > 0)
            {
                int start = (table.Length + 1) & ~1;
                byte[] grown = new byte[start + appended.Count];
                table.CopyTo(grown, 0);
                appended.CopyTo(grown, start);
                table = grown;
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(10), 0);
    }

    /// <summary>
    /// Folds the deltas of variation-index tables into the values they adjust, in a copy of <c>GDEF</c> or <c>GPOS</c>: the rounded delta
    /// at the instance is added to the value and the offset of the table is set to null, so that a value shared by several paths moves once.
    /// Every read is bounds-checked, every subtable is visited once, and extension subtables are followed one level.
    /// </summary>
    private sealed class DeltaPatcher
    {
        private readonly byte[] _table;
        private readonly ItemVariationInstance? _deltas;
        private readonly HashSet<long> _visited = [];
        private int _unapplied;

        public DeltaPatcher(byte[] table, ItemVariationInstance? deltas)
        {
            _table = table;
            _deltas = deltas;
        }

        /// <summary>Reports PS1202 when deltas could not be applied.</summary>
        public void Report(FontFace face, string tag)
        {
            if (_unapplied > 0)
            {
                face.ReportLayoutFault(tag, string.Create(CultureInfo.InvariantCulture, $"{_unapplied} variation-index tables adjust a value that their value record does not have, so the static instance cannot apply them; their deltas are dropped."));
            }
        }

        /// <summary>Patches the format 3 ligature carets of <c>GDEF</c>.</summary>
        public void PatchCarets()
        {
            long caretList = Offset(0, 8);
            if (caretList < 0 || !Fits(caretList, 4))
            {
                return;
            }

            int ligatures = U16At(caretList + 2);
            for (int i = 0; i < ligatures && Fits(caretList + 4 + (2L * i), 2); i++)
            {
                long ligature = Offset(caretList, caretList + 4 + (2L * i));
                if (ligature < 0 || !Fits(ligature, 2) || !_visited.Add(ligature))
                {
                    continue;
                }

                int carets = U16At(ligature);
                for (int k = 0; k < carets && Fits(ligature + 2 + (2L * k), 2); k++)
                {
                    long caret = Offset(ligature, ligature + 2 + (2L * k));
                    if (caret >= 0 && Fits(caret, 6) && U16At(caret) == 3)
                    {
                        ApplyDevice(caret + 2, Offset(caret, caret + 4), caret + 4);
                    }
                }
            }
        }

        /// <summary>Patches the value records and anchors of every <c>GPOS</c> lookup.</summary>
        public void PatchPositioning()
        {
            long lookupList = Offset(0, 8);
            if (lookupList < 0 || !Fits(lookupList, 2))
            {
                return;
            }

            int lookups = U16At(lookupList);
            for (int i = 0; i < lookups && Fits(lookupList + 2 + (2L * i), 2); i++)
            {
                long lookup = Offset(lookupList, lookupList + 2 + (2L * i));
                if (lookup < 0 || !Fits(lookup, 6) || !_visited.Add(lookup))
                {
                    continue;
                }

                int type = U16At(lookup);
                int subtables = U16At(lookup + 4);
                for (int k = 0; k < subtables && Fits(lookup + 6 + (2L * k), 2); k++)
                {
                    long subtable = Offset(lookup, lookup + 6 + (2L * k));
                    int subtableType = type;
                    if (subtable >= 0 && type == GposExtension && Fits(subtable, 8) && U16At(subtable) == 1)
                    {
                        subtableType = U16At(subtable + 2);
                        uint target = BinaryPrimitives.ReadUInt32BigEndian(_table.AsSpan((int)subtable + 4));
                        subtable = target == 0 ? -1 : subtable + target;
                    }

                    if (subtable >= 0 && Fits(subtable, 2) && _visited.Add(subtable))
                    {
                        PatchSubtable(subtableType, subtable);
                    }
                }
            }
        }

        private void PatchSubtable(int type, long subtable)
        {
            int format = U16At(subtable);
            switch (type)
            {
                case 1 when format == 1 && Fits(subtable, 6):
                    PatchValue(subtable + 6, U16At(subtable + 4), subtable);
                    break;
                case 1 when format == 2 && Fits(subtable, 8):
                    {
                        int valueFormat = U16At(subtable + 4);
                        int size = ValueRecordSize(valueFormat);
                        int count = U16At(subtable + 6);
                        for (int i = 0; i < count && Fits(subtable + 8 + ((long)i * size), size); i++)
                        {
                            PatchValue(subtable + 8 + ((long)i * size), valueFormat, subtable);
                        }

                        break;
                    }

                case 2 when format == 1 && Fits(subtable, 10):
                    PatchPairSets(subtable);
                    break;
                case 2 when format == 2 && Fits(subtable, 16):
                    {
                        int format1 = U16At(subtable + 4);
                        int format2 = U16At(subtable + 6);
                        int size1 = ValueRecordSize(format1);
                        int size = size1 + ValueRecordSize(format2);
                        long records = (long)U16At(subtable + 12) * U16At(subtable + 14);
                        for (long i = 0; i < records && size > 0 && Fits(subtable + 16 + (i * size), size); i++)
                        {
                            long record = subtable + 16 + (i * size);
                            PatchValue(record, format1, subtable);
                            PatchValue(record + size1, format2, subtable);
                        }

                        break;
                    }

                case 3 when format == 1 && Fits(subtable, 6):
                    {
                        int count = U16At(subtable + 4);
                        for (int i = 0; i < count && Fits(subtable + 6 + (4L * i), 4); i++)
                        {
                            PatchAnchor(Offset(subtable, subtable + 6 + (4L * i)));
                            PatchAnchor(Offset(subtable, subtable + 8 + (4L * i)));
                        }

                        break;
                    }

                case 4 or 6 when format == 1 && Fits(subtable, 12):
                    {
                        int classes = U16At(subtable + 6);
                        PatchMarkArray(Offset(subtable, subtable + 8));
                        PatchAnchorMatrix(Offset(subtable, subtable + 10), classes);
                        break;
                    }

                case 5 when format == 1 && Fits(subtable, 12):
                    {
                        int classes = U16At(subtable + 6);
                        PatchMarkArray(Offset(subtable, subtable + 8));
                        long ligatures = Offset(subtable, subtable + 10);
                        if (ligatures >= 0 && Fits(ligatures, 2))
                        {
                            int count = U16At(ligatures);
                            for (int i = 0; i < count && Fits(ligatures + 2 + (2L * i), 2); i++)
                            {
                                PatchAnchorMatrix(Offset(ligatures, ligatures + 2 + (2L * i)), classes);
                            }
                        }

                        break;
                    }

                default:
                    // Contextual lookups (types 7 and 8) hold no values; unknown formats are left as they are.
                    break;
            }
        }

        private void PatchPairSets(long subtable)
        {
            int format1 = U16At(subtable + 4);
            int format2 = U16At(subtable + 6);
            int size1 = ValueRecordSize(format1);
            int size = 2 + size1 + ValueRecordSize(format2);
            int sets = U16At(subtable + 8);
            for (int i = 0; i < sets && Fits(subtable + 10 + (2L * i), 2); i++)
            {
                long set = Offset(subtable, subtable + 10 + (2L * i));
                if (set < 0 || !Fits(set, 2) || !_visited.Add(set))
                {
                    continue;
                }

                // The devices of a pair value record count from the PairSet table (OpenType 1.9.1, "Pair adjustment positioning format 1").
                int pairs = U16At(set);
                for (int k = 0; k < pairs && Fits(set + 2 + ((long)k * size), size); k++)
                {
                    long record = set + 2 + ((long)k * size) + 2;
                    PatchValue(record, format1, set);
                    PatchValue(record + size1, format2, set);
                }
            }
        }

        // MarkArray: markCount, then (markClass, markAnchor offset) records; the anchors count from the MarkArray.
        private void PatchMarkArray(long array)
        {
            if (array < 0 || !Fits(array, 2) || !_visited.Add(array))
            {
                return;
            }

            int count = U16At(array);
            for (int i = 0; i < count && Fits(array + 2 + (4L * i), 4); i++)
            {
                PatchAnchor(Offset(array, array + 4 + (4L * i)));
            }
        }

        // BaseArray, Mark2Array and LigatureAttach: a count, then records of one anchor offset per mark class, counted from the array.
        private void PatchAnchorMatrix(long array, int classes)
        {
            if (array < 0 || !Fits(array, 2) || !_visited.Add(array))
            {
                return;
            }

            long anchors = (long)U16At(array) * classes;
            for (long i = 0; i < anchors && Fits(array + 2 + (2 * i), 2); i++)
            {
                PatchAnchor(Offset(array, array + 2 + (2 * i)));
            }
        }

        // Anchor format 3: x, y, then the device offsets of x and y, counted from the anchor.
        private void PatchAnchor(long anchor)
        {
            if (anchor < 0 || !Fits(anchor, 10) || U16At(anchor) != 3 || !_visited.Add(anchor))
            {
                return;
            }

            ApplyDevice(anchor + 2, Offset(anchor, anchor + 6), anchor + 6);
            ApplyDevice(anchor + 4, Offset(anchor, anchor + 8), anchor + 8);
        }

        // A value record: the values whose format bits are set in order, then the device offsets, counted from the parent table.
        private void PatchValue(long record, int format, long parent)
        {
            if (!Fits(record, ValueRecordSize(format)))
            {
                return;
            }

            long[] fields = [-1, -1, -1, -1];
            long cursor = record;
            for (int bit = 0; bit < 4; bit++)
            {
                if ((format & (1 << bit)) != 0)
                {
                    fields[bit] = cursor;
                    cursor += 2;
                }
            }

            for (int bit = 0; bit < 4; bit++)
            {
                if ((format & (0x10 << bit)) == 0)
                {
                    continue;
                }

                long device = Offset(parent, cursor);
                if (fields[bit] >= 0)
                {
                    ApplyDevice(fields[bit], device, cursor);
                }
                else if (IsVariationIndex(device))
                {
                    _unapplied++;
                }

                cursor += 2;
            }
        }

        /// <summary>Adds the delta of a variation-index table to a value and sets its offset to null; device tables of other formats stay.</summary>
        private void ApplyDevice(long value, long device, long offsetField)
        {
            if (!IsVariationIndex(device))
            {
                return;
            }

            int delta = _deltas?.GetRoundedDelta(U16At(device), U16At(device + 2)) ?? 0;
            Put16(_table, (int)value, ClampToInt16((long)BinaryPrimitives.ReadInt16BigEndian(_table.AsSpan((int)value)) + delta));
            Put16(_table, (int)offsetField, 0);
        }

        private bool IsVariationIndex(long device)
        {
            return device >= 0 && Fits(device, 6) && U16At(device + 4) == DeviceTable.VariationIndexFormat;
        }

        private static int ValueRecordSize(int format)
        {
            return 2 * int.PopCount(format & 0xFF);
        }

        private bool Fits(long position, long length)
        {
            return position >= 0 && length >= 0 && position + length <= _table.Length;
        }

        private int U16At(long position)
        {
            return Fits(position, 2) ? BinaryPrimitives.ReadUInt16BigEndian(_table.AsSpan((int)position)) : 0;
        }

        private long Offset(long basePosition, long field)
        {
            int offset = U16At(field);
            return offset == 0 ? -1 : basePosition + offset;
        }
    }
}
