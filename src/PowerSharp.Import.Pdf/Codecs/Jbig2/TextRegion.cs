// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Codecs.Jpx;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>The corner of a symbol that its coordinates place (ITU-T T.88 section 7.4.3.1.1).</summary>
internal enum ReferenceCorner
{
    /// <summary>The bottom left corner.</summary>
    BottomLeft = 0,

    /// <summary>The top left corner.</summary>
    TopLeft = 1,

    /// <summary>The bottom right corner.</summary>
    BottomRight = 2,

    /// <summary>The top right corner.</summary>
    TopRight = 3,
}

/// <summary>The Huffman tables of a text region (section 7.4.3.1.6) and of the identifiers of its symbols.</summary>
/// <param name="SymbolIds">The codes of the identifiers.</param>
/// <param name="FirstS">The first S coordinate of a strip.</param>
/// <param name="DeltaS">The distance to the next instance.</param>
/// <param name="DeltaT">The distance to the next strip.</param>
/// <param name="RefinementWidth">The change of the width.</param>
/// <param name="RefinementHeight">The change of the height.</param>
/// <param name="RefinementX">The horizontal offset.</param>
/// <param name="RefinementY">The vertical offset.</param>
/// <param name="RefinementSize">The number of bytes of a refined bitmap.</param>
internal sealed record TextHuffmanTables(
    HuffmanTable SymbolIds,
    HuffmanTable FirstS,
    HuffmanTable DeltaS,
    HuffmanTable DeltaT,
    HuffmanTable RefinementWidth,
    HuffmanTable RefinementHeight,
    HuffmanTable RefinementX,
    HuffmanTable RefinementY,
    HuffmanTable RefinementSize);

/// <summary>The arithmetic contexts of a text region. A symbol dictionary keeps one set for all the symbols that it builds from others.</summary>
/// <param name="symbolIdBits">The number of bits of a symbol identifier.</param>
internal sealed class TextContexts(int symbolIdBits)
{
    /// <summary>Gets the decoder of the distance between strips (IADT).</summary>
    public IntegerDecoder DeltaT { get; } = new();

    /// <summary>Gets the decoder of the first S coordinate (IAFS).</summary>
    public IntegerDecoder FirstS { get; } = new();

    /// <summary>Gets the decoder of the distance between instances (IADS).</summary>
    public IntegerDecoder DeltaS { get; } = new();

    /// <summary>Gets the decoder of the T coordinate inside a strip (IAIT).</summary>
    public IntegerDecoder InstanceT { get; } = new();

    /// <summary>Gets the decoder that tells whether an instance is refined (IARI).</summary>
    public IntegerDecoder IsRefined { get; } = new();

    /// <summary>Gets the decoder of the change of the width (IARDW).</summary>
    public IntegerDecoder RefinementWidth { get; } = new();

    /// <summary>Gets the decoder of the change of the height (IARDH).</summary>
    public IntegerDecoder RefinementHeight { get; } = new();

    /// <summary>Gets the decoder of the horizontal offset (IARDX).</summary>
    public IntegerDecoder RefinementX { get; } = new();

    /// <summary>Gets the decoder of the vertical offset (IARDY).</summary>
    public IntegerDecoder RefinementY { get; } = new();

    /// <summary>Gets the decoder of the symbol identifiers (IAID).</summary>
    public SymbolIdDecoder SymbolId { get; } = new(symbolIdBits);
}

/// <summary>The parameters of the text region decoding procedure (ITU-T T.88 table 9).</summary>
internal sealed record TextRegionParameters
{
    /// <summary>Gets the width of the region.</summary>
    public required long Width { get; init; }

    /// <summary>Gets the height of the region.</summary>
    public required long Height { get; init; }

    /// <summary>Gets the number of instances.</summary>
    public required long Instances { get; init; }

    /// <summary>Gets the symbols that may be drawn.</summary>
    public required IReadOnlyList<Jbig2Bitmap> Symbols { get; init; }

    /// <summary>Gets a value that tells whether instances may be refined.</summary>
    public bool Refines { get; init; }

    /// <summary>Gets the logarithm of the height of a strip.</summary>
    public int StripBits { get; init; }

    /// <summary>Gets the corner that the coordinates place.</summary>
    public ReferenceCorner Corner { get; init; } = ReferenceCorner.TopLeft;

    /// <summary>Gets a value that tells whether the text runs from top to bottom.</summary>
    public bool Transposed { get; init; }

    /// <summary>Gets the operator that draws the instances.</summary>
    public Jbig2Operator Operator { get; init; }

    /// <summary>Gets a value that tells whether the region is black before the instances are drawn.</summary>
    public bool DefaultPixel { get; init; }

    /// <summary>Gets the distance that is added between instances.</summary>
    public int OffsetS { get; init; }

    /// <summary>Gets the template of refinements.</summary>
    public int RefinementTemplate { get; init; }

    /// <summary>Gets the adaptive pixels of refinements: two for template 0, none for template 1.</summary>
    public AdaptivePixel[] RefinementPixels { get; init; } = [];

    /// <summary>Gets the contexts of refinements.</summary>
    public required byte[] RefinementContexts { get; init; }
}

/// <summary>The text region decoding procedure (ITU-T T.88 section 6.4): draws the symbols of dictionaries at coded places.</summary>
internal static class TextRegion
{
    /// <summary>Decodes a region that is coded arithmetically.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="decoder">The arithmetic decoder.</param>
    /// <param name="contexts">The contexts.</param>
    /// <param name="work">Pays for the bitmaps and the instances.</param>
    /// <param name="damaged">Whether the data was invalid; the instances from there on are missing.</param>
    /// <returns>The region, or <see langword="null"/> when it is too large.</returns>
    public static Jbig2Bitmap? Decode(TextRegionParameters parameters, MqDecoder decoder, TextContexts contexts, Jbig2Work work, out bool damaged)
    {
        return Decode(parameters, new Source(decoder, contexts, null, null), work, out damaged);
    }

    /// <summary>Decodes a region that is coded with Huffman codes.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="tables">The tables.</param>
    /// <param name="work">Pays for the bitmaps and the instances.</param>
    /// <param name="damaged">Whether the data was invalid; the instances from there on are missing.</param>
    /// <returns>The region, or <see langword="null"/> when it is too large.</returns>
    public static Jbig2Bitmap? Decode(TextRegionParameters parameters, Jbig2BitReader reader, TextHuffmanTables tables, Jbig2Work work, out bool damaged)
    {
        return Decode(parameters, new Source(null, null, reader, tables), work, out damaged);
    }

    private static Jbig2Bitmap? Decode(TextRegionParameters parameters, Source source, Jbig2Work work, out bool damaged)
    {
        damaged = true;
        if (work.Create(parameters.Width, parameters.Height) is not { } region)
        {
            return null;
        }

        region.Fill(parameters.DefaultPixel);
        if (source.DeltaT() is not { } initial)
        {
            return region;
        }

        long stripT = -(initial << parameters.StripBits);
        long firstS = 0;
        long drawn = 0;
        while (drawn < parameters.Instances)
        {
            if (source.DeltaT() is not { } deltaT || source.FirstS() is not { } deltaFirst)
            {
                return region;
            }

            stripT += deltaT << parameters.StripBits;
            firstS += deltaFirst;
            long s = firstS;
            while (true)
            {
                if (drawn == parameters.Instances || !DrawInstance(parameters, source, region, stripT, ref s, work))
                {
                    return region;
                }

                drawn++;
                if (source.DeltaS() is not { } deltaS)
                {
                    if (source.HasFailed)
                    {
                        return region;
                    }

                    break;
                }

                s += deltaS + parameters.OffsetS;
            }
        }

        damaged = false;
        return region;
    }

    private static bool DrawInstance(TextRegionParameters parameters, Source source, Jbig2Bitmap region, long stripT, ref long s, Jbig2Work work)
    {
        long t = stripT + source.InstanceT(parameters.StripBits);
        int id = source.SymbolId();
        if (source.HasFailed || (uint)id >= (uint)parameters.Symbols.Count)
        {
            return false;
        }

        Jbig2Bitmap symbol = parameters.Symbols[id];
        if (parameters.Refines && source.IsRefined())
        {
            if (Refine(parameters, source, symbol, work) is not { } refined)
            {
                return false;
            }

            symbol = refined;
        }

        if (source.HasFailed || !work.Pay(Jbig2Work.InstancePrice + symbol.Area))
        {
            return false;
        }

        // Steps 3 c) vi to x: the coordinate moves over the symbol before it is drawn when the corner is at its far side, and afterwards otherwise.
        bool right = parameters.Corner is ReferenceCorner.TopRight or ReferenceCorner.BottomRight;
        bool bottom = parameters.Corner is ReferenceCorner.BottomLeft or ReferenceCorner.BottomRight;
        bool far = parameters.Transposed ? bottom : right;
        int advance = (parameters.Transposed ? symbol.Height : symbol.Width) - 1;
        if (far)
        {
            s += advance;
        }

        (long x, long y) = parameters.Transposed ? (t, s) : (s, t);
        region.Draw(symbol, right ? x - symbol.Width + 1 : x, bottom ? y - symbol.Height + 1 : y, parameters.Operator);
        if (!far)
        {
            s += advance;
        }

        // A coordinate that far away cannot come back within the instances that the budget allows, so nothing overflows.
        return Math.Abs(s) < 1L << 60;
    }

    // Section 6.4.11 with a refinement.
    private static Jbig2Bitmap? Refine(TextRegionParameters parameters, Source source, Jbig2Bitmap symbol, Jbig2Work work)
    {
        if (source.RefinementWidth() is not { } deltaWidth
            || source.RefinementHeight() is not { } deltaHeight
            || source.RefinementX() is not { } deltaX
            || source.RefinementY() is not { } deltaY)
        {
            return null;
        }

        if (source.BeginRefinement() is not { } decoder)
        {
            return null;
        }

        return RefinementRegion.Decode(
            decoder,
            parameters.RefinementContexts,
            symbol.Width + deltaWidth,
            symbol.Height + deltaHeight,
            parameters.RefinementTemplate,
            symbol,
            (deltaWidth >> 1) + deltaX,
            (deltaHeight >> 1) + deltaY,
            parameters.RefinementPixels,
            typicalPrediction: false,
            work);
    }

    // The values of a region from either coder; a null is the out-of-band value or a failure.
    private sealed class Source(MqDecoder? decoder, TextContexts? contexts, Jbig2BitReader? reader, TextHuffmanTables? tables)
    {
        public bool HasFailed => reader is { HasFailed: true };

        public long? DeltaT()
        {
            return Value(contexts?.DeltaT, tables?.DeltaT);
        }

        public long? FirstS()
        {
            return Value(contexts?.FirstS, tables?.FirstS);
        }

        public long? DeltaS()
        {
            return Value(contexts?.DeltaS, tables?.DeltaS);
        }

        public long InstanceT(int stripBits)
        {
            return stripBits == 0 ? 0 : reader is not null ? reader.Read(stripBits) : contexts!.InstanceT.Decode(decoder!) ?? 0;
        }

        public int SymbolId()
        {
            return reader is not null ? tables!.SymbolIds.DecodeLine(reader) : contexts!.SymbolId.Decode(decoder!);
        }

        public bool IsRefined()
        {
            return reader is not null ? reader.Read(1) != 0 : contexts!.IsRefined.Decode(decoder!) is not (null or 0);
        }

        public long? RefinementWidth()
        {
            return Value(contexts?.RefinementWidth, tables?.RefinementWidth);
        }

        public long? RefinementHeight()
        {
            return Value(contexts?.RefinementHeight, tables?.RefinementHeight);
        }

        public long? RefinementX()
        {
            return Value(contexts?.RefinementX, tables?.RefinementX);
        }

        public long? RefinementY()
        {
            return Value(contexts?.RefinementY, tables?.RefinementY);
        }

        // With Huffman codes the refined bitmap is a segment of its own for the arithmetic decoder, with its size in front of it.
        public MqDecoder? BeginRefinement()
        {
            return reader is null ? decoder : TextRegion.BeginRefinement(reader, tables!.RefinementSize);
        }

        private long? Value(IntegerDecoder? integers, HuffmanTable? table)
        {
            return reader is not null ? table!.Decode(reader) : integers!.Decode(decoder!);
        }
    }

    /// <summary>Starts the arithmetic decoder for a refined bitmap between Huffman codes and moves the reader behind it (section 6.4.11, steps 5 and 7).</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="sizes">The table of the size in bytes.</param>
    /// <returns>The decoder, or <see langword="null"/> when the data is invalid.</returns>
    internal static MqDecoder? BeginRefinement(Jbig2BitReader reader, HuffmanTable sizes)
    {
        long? size = sizes.Decode(reader);
        reader.Align();
        ReadOnlyMemory<byte> data = size is { } count ? reader.Take(count) : default;
        return size is null || reader.HasFailed ? null : new MqDecoder(data);
    }
}
