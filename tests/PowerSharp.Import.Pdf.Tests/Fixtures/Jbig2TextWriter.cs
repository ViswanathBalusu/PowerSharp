// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>A symbol of a text region at the place of its top left pixel.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="X">The column.</param>
/// <param name="Y">The row.</param>
/// <param name="Refined">The bitmap that is drawn instead of the symbol, or <see langword="null"/>.</param>
/// <param name="ShiftX">The column of the symbol in the refined bitmap.</param>
/// <param name="ShiftY">The row of the symbol in the refined bitmap.</param>
internal sealed record TextInstance(int Id, int X, int Y, Picture? Refined = null, int ShiftX = 0, int ShiftY = 0);

/// <summary>Codes the instances of a text region (ITU-T T.88 section 6.4) from the places where they shall appear.</summary>
internal sealed class Jbig2TextWriter
{
    // The tables of the arithmetic procedures when Huffman codes are used, by default the first choice of each selection field.
    private readonly Dictionary<string, string> _tables = new()
    {
        ["IAFS"] = HuffmanEncoder.Tables[6],
        ["IADS"] = HuffmanEncoder.Tables[8],
        ["IADT"] = HuffmanEncoder.Tables[11],
        ["IARDW"] = HuffmanEncoder.Tables[15],
        ["IARDH"] = HuffmanEncoder.Tables[15],
        ["IARDX"] = HuffmanEncoder.Tables[15],
        ["IARDY"] = HuffmanEncoder.Tables[15],
        ["SIZE"] = HuffmanEncoder.Tables[1],
    };

    private readonly MqEncoder? _encoder;
    private readonly IntegerEncoder? _integers;
    private readonly HuffmanEncoder? _huffman;

    public Jbig2TextWriter(MqEncoder encoder, IntegerEncoder integers)
    {
        _encoder = encoder;
        _integers = integers;
    }

    public Jbig2TextWriter(HuffmanEncoder huffman, params (string Procedure, string Table)[] tables)
    {
        _huffman = huffman;
        foreach ((string procedure, string table) in tables)
        {
            _tables[procedure] = table;
        }
    }

    public required IReadOnlyList<Picture> Symbols { get; init; }

    public required int IdBits { get; init; }

    public MqContext[] RefinementContexts { get; init; } = Jbig2Encoder.Contexts(1 << 13);

    public bool Refines { get; init; }

    public int RefinementTemplate { get; init; }

    public int StripBits { get; init; }

    public bool Right { get; init; }

    public bool Bottom { get; init; }

    public bool Transposed { get; init; }

    public int OffsetS { get; init; }

    public void Write(IEnumerable<TextInstance> instances)
    {
        // Each instance with the S coordinates of its first and its last pixel and the T coordinate of its corner.
        List<IGrouping<int, (TextInstance Instance, int Start, int End, int T)>> strips = [.. instances.Select(instance =>
        {
            Picture picture = instance.Refined ?? Symbols[instance.Id];
            int start = Transposed ? instance.Y : instance.X;
            int length = Transposed ? picture.Height : picture.Width;
            int t = Transposed ? instance.X + (Right ? picture.Width - 1 : 0) : instance.Y + (Bottom ? picture.Height - 1 : 0);
            return (Instance: instance, Start: start, End: start + length - 1, T: t);
        }).GroupBy(item => item.T >> StripBits).OrderBy(static strip => strip.Key)];

        Value("IADT", 1);
        int before = -1;
        int first = 0;
        foreach (IGrouping<int, (TextInstance Instance, int Start, int End, int T)> strip in strips)
        {
            Value("IADT", strip.Key - before);
            before = strip.Key;
            int? end = null;
            foreach ((TextInstance instance, int start, int last, int t) in strip)
            {
                if (end is null)
                {
                    Value("IAFS", start - first);
                    first = start;
                }
                else
                {
                    Value("IADS", start - end.Value - OffsetS);
                }

                end = last;
                if (StripBits > 0)
                {
                    int inside = t & ((1 << StripBits) - 1);
                    _huffman?.Bits(inside, StripBits);
                    _integers?.Encode("IAIT", inside);
                }

                _huffman?.Bits(instance.Id, IdBits);
                _integers?.EncodeId(instance.Id, IdBits);
                if (Refines)
                {
                    _huffman?.Bits(instance.Refined is null ? 0 : 1, 1);
                    _integers?.Encode("IARI", instance.Refined is null ? 0 : 1);
                }

                if (instance.Refined is { } refined)
                {
                    Refine(refined, Symbols[instance.Id], instance.ShiftX, instance.ShiftY);
                }
            }

            Value("IADS", null);
        }
    }

    private void Refine(Picture refined, Picture symbol, int shiftX, int shiftY)
    {
        int width = refined.Width - symbol.Width;
        int height = refined.Height - symbol.Height;
        Value("IARDW", width);
        Value("IARDH", height);
        Value("IARDX", shiftX - (int)Math.Floor(width / 2.0));
        Value("IARDY", shiftY - (int)Math.Floor(height / 2.0));
        MqEncoder encoder = _encoder ?? new MqEncoder();
        Jbig2Encoder.Refinement(encoder, RefinementContexts, refined, symbol, shiftX, shiftY, RefinementTemplate);
        if (_huffman is not null)
        {
            byte[] data = encoder.Finish();
            Value("SIZE", data.Length);
            _huffman.Bytes(data);
        }
    }

    private void Value(string procedure, int? value)
    {
        _huffman?.Encode(_tables[procedure], value);
        _integers?.Encode(procedure, value);
    }
}
