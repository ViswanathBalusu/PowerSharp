// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jpx;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>
/// A symbol dictionary (ITU-T T.88 sections 6.5 and 7.4.2): the bitmaps that text regions and later dictionaries use, and the contexts that a later dictionary
/// may start from.
/// </summary>
internal sealed class SymbolDictionary
{
    private readonly byte[]? _genericContexts;
    private readonly byte[]? _refinementContexts;

    private SymbolDictionary(IReadOnlyList<Jbig2Bitmap> symbols, byte[]? genericContexts, byte[]? refinementContexts)
    {
        Symbols = symbols;
        _genericContexts = genericContexts;
        _refinementContexts = refinementContexts;
    }

    /// <summary>Gets the exported symbols.</summary>
    public IReadOnlyList<Jbig2Bitmap> Symbols { get; }

    /// <summary>Decodes the data of a symbol dictionary segment.</summary>
    /// <param name="data">The data.</param>
    /// <param name="dictionaries">The dictionaries that the segment refers to, in order.</param>
    /// <param name="tables">The Huffman tables that the segment refers to, in order.</param>
    /// <param name="work">Pays for the symbols.</param>
    /// <returns>The dictionary, or <see langword="null"/> when the data is invalid or a limit is reached.</returns>
    public static SymbolDictionary? Read(ReadOnlyMemory<byte> data, IReadOnlyList<SymbolDictionary> dictionaries, IReadOnlyList<HuffmanTable> tables, Jbig2Work work)
    {
        var reader = new Jbig2BitReader(data);
        uint flags = reader.Read(16);
        bool huffman = (flags & 1) != 0;
        bool aggregates = (flags & 2) != 0;
        int template = (int)(flags >> 10) & 3;
        int refinementTemplate = (int)(flags >> 12) & 1;
        AdaptivePixel[] pixels = huffman ? [] : GenericRegion.ReadPixels(reader, GenericRegion.NominalPixels(template).Length);
        AdaptivePixel[] refinementPixels = aggregates && refinementTemplate == 0 ? GenericRegion.ReadPixels(reader, 2) : [];
        long exported = reader.Read(32);
        long added = reader.Read(32);

        List<Jbig2Bitmap> symbols = [];
        foreach (SymbolDictionary dictionary in dictionaries)
        {
            if (!work.Pay(dictionary.Symbols.Count))
            {
                return null;
            }

            symbols.AddRange(dictionary.Symbols);
        }

        long total = symbols.Count + added;
        if (reader.HasFailed || exported > total || !work.Pay(added * Jbig2Work.ObjectPrice) || total > int.MaxValue)
        {
            return null;
        }

        // The tables in the order of section 7.4.2.1.6.
        var custom = new TableSelector(tables);
        HuffmanTable? heights = huffman ? custom.Select((flags >> 2) & 3, 4, 5) : null;
        HuffmanTable? widths = huffman ? custom.Select((flags >> 4) & 3, 2, 3) : null;
        HuffmanTable? sizes = huffman ? custom.Select((flags >> 6 & 1) * 3, 1) : null;
        HuffmanTable? counts = huffman ? custom.Select((flags >> 7 & 1) * 3, 1) : null;
        if (custom.IsMissing)
        {
            return null;
        }

        byte[] genericContexts = new byte[GenericRegion.ContextCount];
        byte[] refinementContexts = new byte[RefinementRegion.ContextCount];
        if ((flags & 0x100) != 0)
        {
            if (dictionaries.Count == 0 || dictionaries[^1] is not { _genericContexts: { } generic, _refinementContexts: { } refinement })
            {
                return null;
            }

            generic.CopyTo(genericContexts, 0);
            refinement.CopyTo(refinementContexts, 0);
        }

        int idBits = HuffmanTables.BitsFor(total);
        var reading = new Reading
        {
            Work = work,
            Symbols = symbols,
            Total = (int)total,
            Template = template,
            Pixels = pixels,
            Aggregates = aggregates,
            RefinementTemplate = refinementTemplate,
            RefinementPixels = refinementPixels,
            GenericContexts = genericContexts,
            RefinementContexts = refinementContexts,
        };
        bool complete = huffman
            ? reading.DecodeHuffman(reader, heights!, widths!, sizes!, counts!, Math.Max(1, idBits))
            : reading.DecodeArithmetic(new MqDecoder(reader.Rest), idBits);
        if (!complete || reading.Exported.Count != exported)
        {
            return null;
        }

        bool retains = (flags & 0x200) != 0;
        return new SymbolDictionary(reading.Exported, retains ? genericContexts : null, retains ? refinementContexts : null);
    }

    // One run of the decoding procedure of section 6.5.5.
    private sealed class Reading
    {
        public required Jbig2Work Work { get; init; }

        // The input symbols and the new ones.
        public required List<Jbig2Bitmap> Symbols { get; init; }

        public required int Total { get; init; }

        public required int Template { get; init; }

        public required AdaptivePixel[] Pixels { get; init; }

        public required bool Aggregates { get; init; }

        public required int RefinementTemplate { get; init; }

        public required AdaptivePixel[] RefinementPixels { get; init; }

        public required byte[] GenericContexts { get; init; }

        public required byte[] RefinementContexts { get; init; }

        public List<Jbig2Bitmap> Exported { get; } = [];

        public bool DecodeArithmetic(MqDecoder decoder, int idBits)
        {
            var heights = new IntegerDecoder();
            var widths = new IntegerDecoder();
            var counts = new IntegerDecoder();
            var exports = new IntegerDecoder();
            TextContexts? text = Aggregates ? new TextContexts(idBits) : null;
            long height = 0;
            while (Symbols.Count < Total)
            {
                if (!Work.Pay(Jbig2Work.InstancePrice) || heights.Decode(decoder) is not { } deltaHeight)
                {
                    return false;
                }

                height += deltaHeight;
                long width = 0;
                while (widths.Decode(decoder) is { } deltaWidth)
                {
                    width += deltaWidth;
                    if (Symbols.Count == Total || Symbol() is not { } symbol)
                    {
                        return false;
                    }

                    Symbols.Add(symbol);
                }

                Jbig2Bitmap? Symbol()
                {
                    return text is null
                        ? GenericRegion.Decode(decoder, GenericContexts, width, height, Template, Pixels, typicalPrediction: false, null, Work)
                        : counts.Decode(decoder) is not { } count
                        ? null
                        : count == 1
                        ? RefineOne(text.SymbolId.Decode(decoder), text.RefinementX.Decode(decoder), text.RefinementY.Decode(decoder), decoder, width, height)
                        : Whole(TextRegion.Decode(Aggregation(width, height, count), decoder, text, Work, out bool damaged), damaged);
                }
            }

            return Export(() => exports.Decode(decoder));
        }

        public bool DecodeHuffman(Jbig2BitReader reader, HuffmanTable heights, HuffmanTable widths, HuffmanTable sizes, HuffmanTable counts, int idBits)
        {
            // Tables 17 and 18, and the codes of equal length of section 6.5.8.2.3.
            TextHuffmanTables? text = null;
            if (Aggregates)
            {
                var ids = new HuffmanLine[Total];
                Array.Fill(ids, new HuffmanLine(idBits, 0, 0));
                HuffmanTable offsets = HuffmanTables.Standard(15);
                text = new TextHuffmanTables(
                    new HuffmanTable(ids),
                    HuffmanTables.Standard(6),
                    HuffmanTables.Standard(8),
                    HuffmanTables.Standard(11),
                    offsets,
                    offsets,
                    offsets,
                    offsets,
                    HuffmanTables.Standard(1));
            }

            long height = 0;
            while (Symbols.Count < Total)
            {
                if (!Work.Pay(Jbig2Work.InstancePrice) || heights.Decode(reader) is not { } deltaHeight)
                {
                    return false;
                }

                height += deltaHeight;
                long width = 0;
                long totalWidth = 0;
                List<long> classWidths = [];
                while (widths.Decode(reader) is { } deltaWidth)
                {
                    width += deltaWidth;
                    totalWidth += width;
                    if (width < 0 || totalWidth > int.MaxValue || Symbols.Count + classWidths.Count == Total)
                    {
                        return false;
                    }

                    if (text is null)
                    {
                        classWidths.Add(width);
                    }
                    else if (Symbol() is { } symbol)
                    {
                        Symbols.Add(symbol);
                    }
                    else
                    {
                        return false;
                    }
                }

                if (reader.HasFailed || (text is null && !ReadClass(reader, sizes, classWidths, totalWidth, height)))
                {
                    return false;
                }

                Jbig2Bitmap? Symbol()
                {
                    if (counts.Decode(reader) is not { } count)
                    {
                        return null;
                    }

                    if (count != 1)
                    {
                        return Whole(TextRegion.Decode(Aggregation(width, height, count), reader, text, Work, out bool damaged), damaged);
                    }

                    int id = text.SymbolIds.DecodeLine(reader);
                    long? x = text.RefinementX.Decode(reader);
                    long? y = text.RefinementY.Decode(reader);
                    return TextRegion.BeginRefinement(reader, text.RefinementSize) is { } decoder ? RefineOne(id, x, y, decoder, width, height) : null;
                }
            }

            return Export(() => HuffmanTables.Standard(1).Decode(reader));
        }

        // Section 6.5.9: the symbols of one height in one bitmap.
        private bool ReadClass(Jbig2BitReader reader, HuffmanTable sizes, List<long> widths, long totalWidth, long height)
        {
            if (sizes.Decode(reader) is not { } size)
            {
                return false;
            }

            reader.Align();
            Jbig2Bitmap? all;
            if (size == 0)
            {
                all = Work.Create(totalWidth, height);
                if (all is null)
                {
                    return false;
                }

                ReadOnlySpan<byte> rows = reader.Take((long)all.Stride * all.Height).Span;
                if (reader.HasFailed)
                {
                    return false;
                }

                for (int y = 0; y < all.Height; y++)
                {
                    rows.Slice(y * all.Stride, all.Stride).CopyTo(all.Row(y));
                }
            }
            else
            {
                all = GenericRegion.DecodeMmr(reader.Take(size).Span, totalWidth, height, Work, out _, out bool damaged);
                if (damaged || reader.HasFailed)
                {
                    return false;
                }
            }

            long x = 0;
            foreach (long width in widths)
            {
                if (all is null || Work.Create(width, height) is not { } symbol)
                {
                    return false;
                }

                symbol.Draw(all, -x, 0, Jbig2Operator.Replace);
                Symbols.Add(symbol);
                x += width;
            }

            return true;
        }

        private static Jbig2Bitmap? Whole(Jbig2Bitmap? region, bool damaged)
        {
            return damaged ? null : region;
        }

        private Jbig2Bitmap? RefineOne(int id, long? x, long? y, MqDecoder decoder, long width, long height)
        {
            return (uint)id >= (uint)Symbols.Count || x is not { } offsetX || y is not { } offsetY
                ? null
                : RefinementRegion.Decode(
                    decoder,
                    RefinementContexts,
                    width,
                    height,
                    RefinementTemplate,
                    Symbols[id],
                    offsetX,
                    offsetY,
                    RefinementPixels,
                    typicalPrediction: false,
                    Work);
        }

        private TextRegionParameters Aggregation(long width, long height, long count)
        {
            return new TextRegionParameters
            {
                Width = width,
                Height = height,
                Instances = count,
                Symbols = Symbols,
                Refines = true,
                RefinementTemplate = RefinementTemplate,
                RefinementPixels = RefinementPixels,
                RefinementContexts = RefinementContexts,
            };
        }

        // Section 6.5.10: runs of symbols that are not exported and that are, in turn.
        private bool Export(Func<long?> run)
        {
            bool exports = false;
            int index = 0;
            int emptyRuns = 0;
            while (index < Total)
            {
                if (run() is not { } length || length < 0 || length > Total - index || !Work.Pay(1))
                {
                    return false;
                }

                // Two empty runs in a row would never have to end.
                emptyRuns = length == 0 ? emptyRuns + 1 : 0;
                if (emptyRuns > 2)
                {
                    return false;
                }

                if (exports)
                {
                    Exported.AddRange(Symbols.Skip(index).Take((int)length));
                }

                index += (int)length;
                exports = !exports;
            }

            return true;
        }
    }
}

/// <summary>Picks the standard and the own Huffman tables of a segment; the own ones are used in the order in which the segment refers to them.</summary>
/// <param name="tables">The tables that the segment refers to.</param>
internal sealed class TableSelector(IReadOnlyList<HuffmanTable> tables)
{
    private int _next;

    /// <summary>Gets a value that tells whether a selection had no table.</summary>
    public bool IsMissing { get; private set; }

    /// <summary>Gets the table of a selection field.</summary>
    /// <param name="selection">The value of the field; 3 stands for an own table.</param>
    /// <param name="standard">The numbers of the standard tables for the values from 0 on.</param>
    /// <returns>The table; table B.1 when there is none, and <see cref="IsMissing"/> becomes true.</returns>
    public HuffmanTable Select(uint selection, params ReadOnlySpan<int> standard)
    {
        if (selection == 3 && _next < tables.Count)
        {
            return tables[_next++];
        }

        if (selection < standard.Length)
        {
            return HuffmanTables.Standard(standard[(int)selection]);
        }

        IsMissing = true;
        return HuffmanTables.Standard(1);
    }
}
