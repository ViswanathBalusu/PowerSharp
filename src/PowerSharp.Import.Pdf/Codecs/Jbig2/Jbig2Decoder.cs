// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jpx;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>
/// Decodes the page of a JBIG2 stream as PDF embeds it (ISO 32000-2 section 7.4.7, ITU-T T.88 sections 7 and 8): the segments of the global stream first, then
/// those of the page.
/// </summary>
/// <remarks>
/// A segment that is invalid is left out and marks the page as damaged; what it would have drawn is missing. Not supported are the extended template of
/// amendment 2 and the colours of amendment 3 of T.88, which PDF does not have either. Rows below <see cref="Jbig2Work.MaxPixels"/> are dropped.
/// </remarks>
internal sealed class Jbig2Decoder
{
    private const uint UnknownHeight = 0xFFFFFFFF;

    private readonly Jbig2Work _work;
    private readonly Dictionary<uint, object> _results = [];
    private Jbig2Bitmap? _page;
    private bool _defaultPixel;
    private bool _growing;
    private int _maxRows;
    private long _endRow;

    private Jbig2Decoder(Jbig2Work work)
    {
        _work = work;
    }

    /// <summary>Decodes a stream.</summary>
    /// <param name="data">The stream.</param>
    /// <param name="globals">The global segments, or nothing.</param>
    /// <param name="work">The budget, which also says whether a limit was reached.</param>
    /// <param name="damaged">Whether something was invalid or missing.</param>
    /// <returns>The page, or <see langword="null"/> when there is none.</returns>
    public static Jbig2Bitmap? Decode(ReadOnlyMemory<byte> data, ReadOnlyMemory<byte> globals, Jbig2Work work, out bool damaged)
    {
        var decoder = new Jbig2Decoder(work);
        bool invalid = false;
        List<Jbig2Segment> segments = Jbig2Segments.Read(globals, work, ref invalid);
        _ = segments.RemoveAll(static segment => segment.Type is Jbig2SegmentType.EndOfFile or Jbig2SegmentType.EndOfPage);
        segments.AddRange(Jbig2Segments.Read(data, work, ref invalid));
        foreach (Jbig2Segment segment in segments)
        {
            if (segment.Type is Jbig2SegmentType.EndOfFile || (segment.Type == Jbig2SegmentType.EndOfPage && decoder._page is not null))
            {
                break;
            }

            invalid |= !decoder.Process(segment);
        }

        damaged = invalid;
        return decoder.Finish();
    }

    private Jbig2Bitmap? Finish()
    {
        if (_growing && _page is not null && _endRow > 0 && _endRow != _page.Height)
        {
            Resize((int)Math.Min(_endRow, _maxRows));
        }

        return _page is { Area: > 0 } ? _page : null;
    }

    private bool Process(Jbig2Segment segment)
    {
        switch (segment.Type)
        {
            case Jbig2SegmentType.SymbolDictionary:
                return Keep(segment, SymbolDictionary.Read(segment.Data, References<SymbolDictionary>(segment), References<HuffmanTable>(segment), _work));

            case Jbig2SegmentType.PatternDictionary:
                return Keep(segment, PatternDictionary.Read(segment.Data, _work));

            case Jbig2SegmentType.Tables:
                return Keep(segment, HuffmanTables.Read(segment.Data, _work));

            case Jbig2SegmentType.PageInformation:
                return StartPage(new Jbig2BitReader(segment.Data));

            case Jbig2SegmentType.EndOfStripe:
                var stripe = new Jbig2BitReader(segment.Data);
                _endRow = stripe.Read(32) + 1L;
                return !stripe.HasFailed;

            case Jbig2SegmentType.EndOfPage:
            case Jbig2SegmentType.Profiles:
                return true;

            case Jbig2SegmentType.Extension:
                // Bit 31 of the type tells that the page is not right without the extension (section 7.4.14).
                return segment.Data.Length > 0 && (segment.Data.Span[0] & 0x80) == 0;

            case Jbig2SegmentType.IntermediateText:
            case Jbig2SegmentType.Text:
            case Jbig2SegmentType.LosslessText:
            case Jbig2SegmentType.IntermediateHalftone:
            case Jbig2SegmentType.Halftone:
            case Jbig2SegmentType.LosslessHalftone:
            case Jbig2SegmentType.IntermediateGeneric:
            case Jbig2SegmentType.Generic:
            case Jbig2SegmentType.LosslessGeneric:
            case Jbig2SegmentType.IntermediateRefinement:
            case Jbig2SegmentType.Refinement:
            case Jbig2SegmentType.LosslessRefinement:
                return ProcessRegion(segment);

            default:
                return false;
        }
    }

    private bool Keep(Jbig2Segment segment, object? result)
    {
        if (result is null)
        {
            return false;
        }

        _results[segment.Number] = result;
        return true;
    }

    private List<T> References<T>(Jbig2Segment segment)
    {
        return [.. segment.References.Select(number => _results.GetValueOrDefault(number)).OfType<T>()];
    }

    // Section 7.4.8.
    private bool StartPage(Jbig2BitReader reader)
    {
        if (_page is not null)
        {
            return false;
        }

        long width = reader.Read(32);
        long height = reader.Read(32);
        _ = reader.Read(32);
        _ = reader.Read(32);
        uint flags = reader.Read(8);
        uint striping = reader.Read(16);
        if (reader.HasFailed || width == 0 || width > int.MaxValue)
        {
            return false;
        }

        _maxRows = (int)Math.Min(_work.MaxSide, _work.MaxPixels / width);
        _growing = height == UnknownHeight;
        if (_growing)
        {
            height = Math.Max(1, striping & 0x7FFF);
        }

        if (height > _maxRows)
        {
            _work.Refuse();
        }

        _page = _work.Create(width, Math.Min(height, _maxRows));
        _defaultPixel = (flags & 4) != 0;
        _page?.Fill(_defaultPixel);
        return _page is not null;
    }

    private void Resize(int height)
    {
        int before = _page!.Height;
        if (height <= before || _work.Pay((long)(height - before) * _page.Width))
        {
            _page.Resize(height);
            if (_defaultPixel)
            {
                _page.Fill(true, before);
            }
        }
    }

    private bool ProcessRegion(Jbig2Segment segment)
    {
        var reader = new Jbig2BitReader(segment.Data);
        long width = reader.Read(32);
        long height = reader.Read(32);
        long x = reader.ReadSigned();
        long y = reader.ReadSigned();
        uint flags = reader.Read(8);
        var combination = (Jbig2Operator)(flags & 7);
        bool immediate = ((int)segment.Type & 2) != 0;
        if (reader.HasFailed || combination > Jbig2Operator.Replace || (immediate && _page is null))
        {
            return false;
        }

        // The rows below the page need not be decoded, which only a generic region can leave out.
        long visible = immediate ? Math.Clamp((_growing ? _maxRows : _page!.Height) - y, 0, height) : height;
        bool damaged = false;
        Jbig2Bitmap? region = segment.Type switch
        {
            Jbig2SegmentType.IntermediateText or Jbig2SegmentType.Text or Jbig2SegmentType.LosslessText => ReadText(segment, reader, width, height, out damaged),
            Jbig2SegmentType.IntermediateHalftone or Jbig2SegmentType.Halftone or Jbig2SegmentType.LosslessHalftone =>
                References<PatternDictionary>(segment) is [{ } patterns] ? HalftoneRegion.Decode(reader, width, height, patterns, _work, out damaged) : null,
            Jbig2SegmentType.IntermediateGeneric or Jbig2SegmentType.Generic or Jbig2SegmentType.LosslessGeneric =>
                ReadGeneric(segment, reader, width, visible, out damaged),
            _ => ReadRefinement(segment, reader, width, height, x, y),
        };
        if (region is null)
        {
            return false;
        }

        if (!immediate)
        {
            _results[segment.Number] = region;
            return !damaged;
        }

        if (_growing && y + region.Height > _page!.Height)
        {
            Resize((int)Math.Min(y + region.Height, _maxRows));
        }

        _page!.Draw(region, x, y, combination);
        return !damaged;
    }

    // Section 7.4.6.
    private Jbig2Bitmap? ReadGeneric(Jbig2Segment segment, Jbig2BitReader reader, long width, long height, out bool damaged)
    {
        damaged = false;
        uint flags = reader.Read(8);
        bool mmr = (flags & 1) != 0;
        int template = (int)(flags >> 1) & 3;
        if (segment.HasUnknownLength)
        {
            height = Math.Min(height, new Jbig2BitReader(segment.Data[^4..]).Read(32));
        }

        if (mmr)
        {
            return GenericRegion.DecodeMmr(reader.Rest.Span, width, height, _work, out _, out damaged);
        }

        if ((flags & 0x10) != 0)
        {
            // The extended template of amendment 2.
            return null;
        }

        AdaptivePixel[] pixels = GenericRegion.ReadPixels(reader, GenericRegion.NominalPixels(template).Length);
        return reader.HasFailed
            ? null
            : GenericRegion.Decode(
                new MqDecoder(reader.Rest),
                new byte[GenericRegion.ContextCount],
                width,
                height,
                template,
                pixels,
                typicalPrediction: (flags & 8) != 0,
                null,
                _work);
    }

    // Section 7.4.7: refines an intermediate region, or the part of the page below the region.
    private Jbig2Bitmap? ReadRefinement(Jbig2Segment segment, Jbig2BitReader reader, long width, long height, long x, long y)
    {
        uint flags = reader.Read(8);
        int template = (int)(flags & 1);
        AdaptivePixel[] pixels = template == 0 ? GenericRegion.ReadPixels(reader, 2) : [];
        Jbig2Bitmap? reference;
        if (segment.References.Length == 0)
        {
            reference = _page is null ? null : _work.Create(width, height);
            reference?.Draw(_page!, -x, -y, Jbig2Operator.Replace);
        }
        else
        {
            reference = References<Jbig2Bitmap>(segment).FirstOrDefault();
            _ = _results.Remove(segment.References[0]);
        }

        return reader.HasFailed || reference is null
            ? null
            : RefinementRegion.Decode(
                new MqDecoder(reader.Rest),
                new byte[RefinementRegion.ContextCount],
                width,
                height,
                template,
                reference,
                0,
                0,
                pixels,
                typicalPrediction: (flags & 2) != 0,
                _work);
    }

    // Section 7.4.3.
    private Jbig2Bitmap? ReadText(Jbig2Segment segment, Jbig2BitReader reader, long width, long height, out bool damaged)
    {
        damaged = true;
        uint flags = reader.Read(16);
        bool huffman = (flags & 1) != 0;
        bool refines = (flags & 2) != 0;
        uint selections = huffman ? reader.Read(16) : 0;
        int refinementTemplate = (int)(flags >> 15) & 1;
        AdaptivePixel[] pixels = refines && refinementTemplate == 0 ? GenericRegion.ReadPixels(reader, 2) : [];
        long instances = reader.Read(32);
        List<Jbig2Bitmap> symbols = [];
        foreach (SymbolDictionary dictionary in References<SymbolDictionary>(segment))
        {
            if (!_work.Pay(dictionary.Symbols.Count * 8L))
            {
                return null;
            }

            symbols.AddRange(dictionary.Symbols);
        }

        // Bits 10 to 14 hold a signed number.
        int offset = (int)(flags >> 10) & 31;
        var parameters = new TextRegionParameters
        {
            Width = width,
            Height = height,
            Instances = instances,
            Symbols = symbols,
            Refines = refines,
            StripBits = (int)(flags >> 2) & 3,
            Corner = (ReferenceCorner)((flags >> 4) & 3),
            Transposed = (flags & 0x40) != 0,
            Operator = (Jbig2Operator)((flags >> 7) & 3),
            DefaultPixel = (flags & 0x200) != 0,
            OffsetS = offset >= 16 ? offset - 32 : offset,
            RefinementTemplate = refinementTemplate,
            RefinementPixels = pixels,
            RefinementContexts = new byte[RefinementRegion.ContextCount],
        };
        if (reader.HasFailed)
        {
            return null;
        }

        if (!huffman)
        {
            return TextRegion.Decode(parameters, new MqDecoder(reader.Rest), new TextContexts(HuffmanTables.BitsFor(symbols.Count)), _work, out damaged);
        }

        // The tables in the order of section 7.4.3.1.6; the codes of the identifiers come next in the data.
        var custom = new TableSelector(References<HuffmanTable>(segment));
        HuffmanTable firstS = custom.Select(selections & 3, 6, 7);
        HuffmanTable deltaS = custom.Select((selections >> 2) & 3, 8, 9, 10);
        HuffmanTable deltaT = custom.Select((selections >> 4) & 3, 11, 12, 13);
        HuffmanTable refinementWidth = custom.Select((selections >> 6) & 3, 14, 15);
        HuffmanTable refinementHeight = custom.Select((selections >> 8) & 3, 14, 15);
        HuffmanTable refinementX = custom.Select((selections >> 10) & 3, 14, 15);
        HuffmanTable refinementY = custom.Select((selections >> 12) & 3, 14, 15);
        HuffmanTable refinementSize = custom.Select(((selections >> 14) & 1) * 3, 1);
        if (custom.IsMissing || HuffmanTables.ReadSymbolIds(reader, symbols.Count) is not { } ids)
        {
            return null;
        }

        var tables = new TextHuffmanTables(ids, firstS, deltaS, deltaT, refinementWidth, refinementHeight, refinementX, refinementY, refinementSize);
        return TextRegion.Decode(parameters, reader, tables, _work, out damaged);
    }
}
