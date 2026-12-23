// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>The types of segments (ITU-T T.88 section 7.3).</summary>
internal enum Jbig2SegmentType
{
    /// <summary>Symbol dictionary.</summary>
    SymbolDictionary = 0,

    /// <summary>Intermediate text region.</summary>
    IntermediateText = 4,

    /// <summary>Immediate text region.</summary>
    Text = 6,

    /// <summary>Immediate lossless text region.</summary>
    LosslessText = 7,

    /// <summary>Pattern dictionary.</summary>
    PatternDictionary = 16,

    /// <summary>Intermediate halftone region.</summary>
    IntermediateHalftone = 20,

    /// <summary>Immediate halftone region.</summary>
    Halftone = 22,

    /// <summary>Immediate lossless halftone region.</summary>
    LosslessHalftone = 23,

    /// <summary>Intermediate generic region.</summary>
    IntermediateGeneric = 36,

    /// <summary>Immediate generic region.</summary>
    Generic = 38,

    /// <summary>Immediate lossless generic region.</summary>
    LosslessGeneric = 39,

    /// <summary>Intermediate generic refinement region.</summary>
    IntermediateRefinement = 40,

    /// <summary>Immediate generic refinement region.</summary>
    Refinement = 42,

    /// <summary>Immediate lossless generic refinement region.</summary>
    LosslessRefinement = 43,

    /// <summary>Page information.</summary>
    PageInformation = 48,

    /// <summary>End of page.</summary>
    EndOfPage = 49,

    /// <summary>End of stripe.</summary>
    EndOfStripe = 50,

    /// <summary>End of file.</summary>
    EndOfFile = 51,

    /// <summary>Profiles.</summary>
    Profiles = 52,

    /// <summary>Code table.</summary>
    Tables = 53,

    /// <summary>Extension.</summary>
    Extension = 62,
}

/// <summary>A segment: its header (ITU-T T.88 section 7.2) and its data.</summary>
/// <param name="Number">The number.</param>
/// <param name="Type">The type; other values than those of the enumeration are reserved.</param>
/// <param name="Page">The page that the segment belongs to; 0 for none.</param>
/// <param name="References">The numbers of the segments that this one refers to.</param>
/// <param name="Data">The data.</param>
/// <param name="HasUnknownLength">Whether the header does not give the length, so the data ends with a count of rows (section 7.4.6.4).</param>
internal sealed record Jbig2Segment(uint Number, Jbig2SegmentType Type, uint Page, uint[] References, ReadOnlyMemory<byte> Data, bool HasUnknownLength);

/// <summary>Reads the segments of a stream in the embedded organization (section D.3), where each header is followed by its data and there is no file header.</summary>
internal static class Jbig2Segments
{
    private const uint UnknownLength = 0xFFFFFFFF;

    // The seventeen bytes of the region information and the flags of the generic region, whose lowest bit is the coding.
    private const int GenericFlagsOffset = 17;

    /// <summary>Reads segments.</summary>
    /// <param name="data">The stream.</param>
    /// <param name="work">Pays for the segments.</param>
    /// <param name="damaged">Becomes true when a header is invalid or the data ends early; the segments before it are returned.</param>
    /// <returns>The segments in their order.</returns>
    public static List<Jbig2Segment> Read(ReadOnlyMemory<byte> data, Jbig2Work work, ref bool damaged)
    {
        List<Jbig2Segment> segments = [];
        while (!data.IsEmpty)
        {
            if (!work.Pay(Jbig2Work.ObjectPrice) || ReadOne(ref data, ref damaged) is not { } segment)
            {
                damaged = true;
                break;
            }

            segments.Add(segment);
        }

        return segments;
    }

    private static Jbig2Segment? ReadOne(ref ReadOnlyMemory<byte> data, ref bool damaged)
    {
        var reader = new Jbig2BitReader(data);
        uint number = reader.Read(32);
        uint flags = reader.Read(8);
        long count = reader.Read(3);
        if (count == 7)
        {
            // The long form: 29 bits of count, and a retention bit for every reference and for the segment itself.
            count = reader.Read(29);
            _ = reader.Take((count + 8) >> 3);
        }
        else
        {
            if (count > 4)
            {
                return null;
            }

            _ = reader.Read(5);
        }

        int size = number <= 256 ? 1 : number <= 65536 ? 2 : 4;
        if (reader.HasFailed || count * size > reader.Rest.Length)
        {
            return null;
        }

        uint[] references = new uint[count];
        for (int i = 0; i < references.Length; i++)
        {
            references[i] = reader.Read(size << 3);
        }

        uint page = reader.Read((flags & 0x40) != 0 ? 32 : 8);
        uint length = reader.Read(32);
        if (reader.HasFailed)
        {
            return null;
        }

        var type = (Jbig2SegmentType)(flags & 0x3F);
        ReadOnlyMemory<byte> rest = reader.Rest;
        bool unknown = length == UnknownLength && type is Jbig2SegmentType.Generic or Jbig2SegmentType.LosslessGeneric;
        long end = unknown ? FindEnd(rest.Span) : length;
        if (end < 0 || end > rest.Length)
        {
            damaged = true;
            end = rest.Length;
            unknown = false;
        }

        data = rest[(int)end..];
        return new Jbig2Segment(number, type, page, references, rest[..(int)end], unknown);
    }

    // Section 7.2.7: the data ends with FF AC or, with MMR, 00 00, and a count of rows of four bytes.
    private static long FindEnd(ReadOnlySpan<byte> data)
    {
        if (data.Length <= GenericFlagsOffset)
        {
            return -1;
        }

        ReadOnlySpan<byte> mark = (data[GenericFlagsOffset] & 1) != 0 ? [0x00, 0x00] : [0xFF, 0xAC];
        int start = GenericFlagsOffset + 1;
        int index = data[start..].IndexOf(mark);
        return index < 0 ? -1 : (long)start + index + mark.Length + 4;
    }
}
