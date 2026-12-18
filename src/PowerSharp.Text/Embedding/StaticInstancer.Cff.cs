// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.Variations;
using DictWriter = PowerSharp.Text.Embedding.CffSubsetWriter.DictWriter;
using GlyphBox = PowerSharp.Text.Embedding.TrueTypeSubsetWriter.GlyphBox;

namespace PowerSharp.Text.Embedding;

/// <content>The outlines of a <c>CFF2</c> face at an instance, written as a CID-keyed <c>CFF </c> table.</content>
public static partial class StaticInstancer
{
    // The first SID after the 391 standard strings (TN5176, Appendix A): "Adobe" and "Identity" are the first two strings of the String INDEX.
    private const int AdobeSid = 391;
    private const int IdentitySid = 392;
    private const byte RMoveToOperator = 21;
    private const byte RLineToOperator = 5;
    private const byte RRCurveToOperator = 8;
    private const byte EndCharOperator = 14;

    /// <summary>
    /// Writes the <c>CFF </c> table of the instance of a <c>CFF2</c> face (TN5176): CID-keyed with <c>ROS</c> Adobe-Identity-0, CID equal
    /// to glyph ID, one Font DICT with the <c>FontMatrix</c> of the <c>CFF2</c> table, no subroutines and no hints; each charstring draws the
    /// outline of the glyph at the instance with the exact 16.16 differences of its points. Fills in the control box of every glyph.
    /// </summary>
    private static byte[] WriteCff(FontFace face, in VariationCoordinates coordinates, int[] advances, GlyphBox[] boxes, DiagnosticsReporter silent)
    {
        Cff2Table? cff2;
        try
        {
            cff2 = Cff2Table.Load(face.Directory, silent);
        }
        catch (CorruptDocumentException)
        {
            // The face reported PS1201 when it read the table; its glyphs are empty there and here.
            cff2 = null;
        }

        int count = face.GlyphCount;
        CharstringVariations? variations = cff2?.CreateVariations(coordinates.Normalized);
        var charstrings = new ReadOnlyMemory<byte>[count];
        var path = new CharstringPath();
        long total = 0;
        for (int glyph = 0; glyph < count; glyph++)
        {
            path.Clear();
            bool drawn = cff2 is not null && glyph < cff2.GlyphCount && cff2.Interpret(glyph, path, variations) == CharstringError.None;
            if (!drawn)
            {
                path.Clear();
            }

            charstrings[glyph] = Charstring(path, advances[glyph], out boxes[glyph]);
            total += charstrings[glyph].Length;
            CheckSize(face, total);
        }

        ReadOnlySpan<double> matrix = cff2 is not null ? cff2.FontMatrix : [0.001, 0, 0, 0.001, 0, 0];
        return BuildCff(InstanceName(face, coordinates), count, charstrings, matrix, TrueTypeSubsetWriter.SubsetBounds.Of(boxes));
    }

    /// <summary>Writes a Type 2 charstring (TN5177) for a path: the width when it is not 0, the contours, <c>endchar</c>.</summary>
    private static byte[] Charstring(CharstringPath path, int width, out GlyphBox box)
    {
        var output = new List<byte>(8 + (path.Coordinates.Length * 3));
        bool widthPending = width != 0;
        ReadOnlySpan<int> coordinates = path.Coordinates;
        long x = 0;
        long y = 0;
        long minX = long.MaxValue;
        long minY = long.MaxValue;
        long maxX = long.MinValue;
        long maxY = long.MinValue;
        int c = 0;
        foreach (byte verb in path.Verbs)
        {
            if (verb == CharstringPath.CloseVerb)
            {
                // Type 2 closes every contour at the next rmoveto and at endchar.
                continue;
            }

            if (widthPending)
            {
                // The width leads the first stack-clearing operator; nominalWidthX is 0.
                AddCharstringNumber(output, (long)Math.Min(width, short.MaxValue) << 16);
                widthPending = false;
            }

            int operands = verb == CharstringPath.CubicVerb ? 6 : 2;
            for (int k = 0; k < operands; k += 2)
            {
                AddCharstringNumber(output, coordinates[c + k] - x);
                AddCharstringNumber(output, coordinates[c + k + 1] - y);
                x = coordinates[c + k];
                y = coordinates[c + k + 1];
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }

            c += operands;
            output.Add(verb switch
            {
                CharstringPath.MoveVerb => RMoveToOperator,
                CharstringPath.LineVerb => RLineToOperator,
                _ => RRCurveToOperator,
            });
        }

        if (widthPending)
        {
            AddCharstringNumber(output, (long)Math.Min(width, short.MaxValue) << 16);
        }

        output.Add(EndCharOperator);
        if (output.Count > CffSubsetWriter.MaxCharstringLength)
        {
            throw new InvalidOperationException("A glyph of the instance draws an outline longer than a charstring can hold, so the instance cannot be written with CFF outlines.");
        }

        box = minX <= maxX
            ? new GlyphBox(true, ClampToInt16(FloorFixed(minX)), ClampToInt16(FloorFixed(minY)), ClampToInt16(CeilingFixed(maxX)), ClampToInt16(CeilingFixed(maxY)))
            : default;
        return [.. output];
    }

    private static long FloorFixed(long value)
    {
        return value >> 16;
    }

    private static long CeilingFixed(long value)
    {
        return -((-value) >> 16);
    }

    /// <summary>Writes a Type 2 number (TN5177, section 3.2): an integer in its shortest form, else 16.16 fixed point after 255.</summary>
    private static void AddCharstringNumber(List<byte> output, long value)
    {
        if (value is < int.MinValue or > int.MaxValue)
        {
            throw new InvalidOperationException("A coordinate difference of the instance does not fit a charstring number, so the instance cannot be written with CFF outlines.");
        }

        if ((value & 0xFFFF) == 0)
        {
            int integer = (int)(value >> 16);
            if (integer is >= -107 and <= 107)
            {
                output.Add((byte)(integer + 139));
                return;
            }

            if (integer is >= 108 and <= 1131)
            {
                int v = integer - 108;
                output.Add((byte)((v >> 8) + 247));
                output.Add((byte)v);
                return;
            }

            if (integer is >= -1131 and <= -108)
            {
                int v = -integer - 108;
                output.Add((byte)((v >> 8) + 251));
                output.Add((byte)v);
                return;
            }

            if (integer is >= short.MinValue and <= short.MaxValue)
            {
                output.Add(28);
                output.Add((byte)(integer >> 8));
                output.Add((byte)integer);
                return;
            }
        }

        output.Add(255);
        output.Add((byte)(value >> 24));
        output.Add((byte)(value >> 16));
        output.Add((byte)(value >> 8));
        output.Add((byte)value);
    }

    /// <summary>The PostScript name of the instance: that of the named instance at the location, else that of the face, made printable.</summary>
    private static string InstanceName(FontFace face, in VariationCoordinates coordinates)
    {
        string? name = null;
        foreach (NamedInstance instance in face.NamedInstances)
        {
            if (instance.Coordinates == coordinates && !string.IsNullOrEmpty(instance.PostScriptName))
            {
                name = instance.PostScriptName;
                break;
            }
        }

        name ??= face.PostScriptName;
        var builder = new StringBuilder(Math.Min(name?.Length ?? 0, 63));
        foreach (char ch in name ?? string.Empty)
        {
            // PostScript names: printable ASCII without the delimiters [](){}<>/% (TN5176, section 7), at most 63 characters.
            if (ch is > ' ' and < (char)0x7F and not ('[' or ']' or '(' or ')' or '{' or '}' or '<' or '>' or '/' or '%') && builder.Length < 63)
            {
                builder.Append(ch);
            }
        }

        return builder.Length > 0 ? builder.ToString() : "Instance";
    }

    /// <summary>Lays out the <c>CFF </c> table: header, Name, Top DICT, String and Global Subr INDEXes, charset, FDSelect, CharStrings, FDArray and Private DICT.</summary>
    private static byte[] BuildCff(string name, int count, ReadOnlyMemory<byte>[] charstrings, ReadOnlySpan<double> matrix, TrueTypeSubsetWriter.SubsetBounds bounds)
    {
        byte[] header = [1, 0, 4, 4];
        byte[] names = CffIndexOfArrays([Encoding.ASCII.GetBytes(name)]);
        byte[] strings = CffIndexOfArrays(["Adobe"u8.ToArray(), "Identity"u8.ToArray()]);
        byte[] globals = [0, 0];

        // charset: CID = glyph ID; format 2 covers glyphs 1 to count - 1 in one range (TN5176, section 13).
        byte[] charset = count > 1 ? [2, 0, 1, (byte)((count - 2) >> 8), (byte)(count - 2)] : [0];

        // FDSelect format 3: every glyph uses Font DICT 0 (TN5176, section 19).
        byte[] fdSelect = [3, 0, 1, 0, 0, 0, (byte)(count >> 8), (byte)count];
        byte[] charStrings = CffIndex(charstrings);
        byte[] privateDict = new DictWriter().Number(0).Operator(CffDict.NominalWidthX).ToArray();

        int topLength = TopDict(count, bounds, 0, 0, 0, 0).Length;
        int position = header.Length + names.Length + IndexLength(topLength) + strings.Length + globals.Length;
        int charsetOffset = position;
        position += charset.Length;
        int fdSelectOffset = position;
        position += fdSelect.Length;
        int charStringsOffset = position;
        position += charStrings.Length;
        int fdArrayOffset = position;
        position += CffIndex([FontDict(matrix, privateDict.Length, 0)]).Length;
        int privateOffset = position;
        byte[] fdArray = CffIndex([FontDict(matrix, privateDict.Length, privateOffset)]);
        byte[] top = CffIndex([TopDict(count, bounds, charsetOffset, fdSelectOffset, charStringsOffset, fdArrayOffset)]);

        byte[] output = new byte[position + privateDict.Length];
        int at = 0;
        foreach (byte[] part in (byte[][])[header, names, top, strings, globals, charset, fdSelect, charStrings, fdArray, privateDict])
        {
            part.CopyTo(output, at);
            at += part.Length;
        }

        return output;
    }

    private static byte[] TopDict(int count, TrueTypeSubsetWriter.SubsetBounds bounds, int charset, int fdSelect, int charStrings, int fdArray)
    {
        var dict = new DictWriter();
        dict.Number(AdobeSid).Number(IdentitySid).Number(0).Operator(CffDict.Ros);
        dict.Number(bounds.XMin).Number(bounds.YMin).Number(bounds.XMax).Number(bounds.YMax).Operator(CffDict.FontBBox);
        dict.Number(count).Operator(CffDict.CidCount);
        dict.Fixed(charset).Operator(CffDict.Charset);
        dict.Fixed(charStrings).Operator(CffDict.CharStrings);
        dict.Fixed(fdArray).Operator(CffDict.FdArray);
        dict.Fixed(fdSelect).Operator(CffDict.FdSelect);
        return dict.ToArray();
    }

    // The FontMatrix of the CFF2 Top DICT goes to the Font DICT, as the CID-keyed subsets of CffSubsetWriter write it.
    private static byte[] FontDict(ReadOnlySpan<double> matrix, int privateLength, int privateOffset)
    {
        var dict = new DictWriter();
        foreach (double value in matrix)
        {
            dict.Number(value);
        }

        dict.Operator(CffDict.FontMatrix);
        dict.Fixed(privateLength).Fixed(privateOffset).Operator(CffDict.Private);
        return dict.ToArray();
    }

    private static int IndexLength(int itemLength)
    {
        return 3 + (2 * OffsetSize(itemLength + 1L)) + itemLength;
    }

    private static int OffsetSize(long lastOffset)
    {
        return lastOffset <= 0xFF ? 1 : lastOffset <= 0xFFFF ? 2 : lastOffset <= 0xFFFFFF ? 3 : 4;
    }

    /// <summary>Writes a CFF INDEX (TN5176, section 5) with the smallest offset size.</summary>
    private static byte[] CffIndex(ReadOnlyMemory<byte>[] items)
    {
        if (items.Length == 0)
        {
            return [0, 0];
        }

        long total = 0;
        foreach (ReadOnlyMemory<byte> item in items)
        {
            total += item.Length;
        }

        int offSize = OffsetSize(total + 1);
        long length = 3 + ((items.Length + 1L) * offSize) + total;
        if (length > int.MaxValue - 64)
        {
            throw new InvalidOperationException("The CFF table of the instance would be larger than a CFF INDEX can hold.");
        }

        byte[] index = new byte[length];
        BinaryPrimitives.WriteUInt16BigEndian(index, (ushort)items.Length);
        index[2] = (byte)offSize;
        int dataStart = 3 + ((items.Length + 1) * offSize);
        int offset = 1;
        int position = dataStart;
        for (int i = 0; i <= items.Length; i++)
        {
            for (int b = 0; b < offSize; b++)
            {
                index[3 + (i * offSize) + b] = (byte)(offset >> (8 * (offSize - 1 - b)));
            }

            if (i < items.Length)
            {
                items[i].Span.CopyTo(index.AsSpan(position));
                position += items[i].Length;
                offset += items[i].Length;
            }
        }

        return index;
    }

    private static byte[] CffIndexOfArrays(byte[][] items)
    {
        var memories = new ReadOnlyMemory<byte>[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            memories[i] = items[i];
        }

        return CffIndex(memories);
    }
}
