// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Imaging.Metafiles.Emf;
using PowerSharp.Imaging.Metafiles.Wmf;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>What a bitmap record is in a transparency idiom.</summary>
internal enum RopIdiomRole
{
    /// <summary>The first SRCINVERT blit; it draws nothing.</summary>
    First,

    /// <summary>The SRCAND blit; its bitmap is the mask and it draws nothing.</summary>
    Mask,

    /// <summary>The second SRCINVERT blit; its bitmap is drawn where the mask is black.</summary>
    Last,
}

/// <summary>
/// Finds the transparent blit of GDI, which old applications record (FR-IMG-402, spec 14 section 6.7.7): a bitmap is drawn with SRCINVERT, a
/// mask with SRCAND and the same bitmap with SRCINVERT again, all on one destination. The result is the bitmap where the mask is black and the
/// destination elsewhere, which a masked image draws; the three records drawn one by one would need a blend mode that no format has.
/// </summary>
/// <remarks>Between the three records only records that set colors, modes or objects may stand.</remarks>
internal sealed class RopIdiomDetector
{
    private const byte Invert = 0x66;
    private const byte And = 0x88;

    private readonly Dictionary<long, RopIdiomRole> _roles = [];
    private Blit? _first;
    private Blit? _mask;

    private RopIdiomDetector()
    {
    }

    /// <summary>Gets the mask that the second record stored for the third one.</summary>
    internal (byte[] Info, byte[] Bits, uint Usage, BlitPlacement Placement)? Mask { get; set; }

    /// <summary>Finds the idioms of an enhanced metafile, or returns <see langword="null"/>.</summary>
    internal static RopIdiomDetector? Find(ReadOnlySpan<byte> data)
    {
        var detector = new RopIdiomDetector();
        var reader = new EmfRecordReader(data);
        for (int count = 0; count < 1 << 20; count++)
        {
            EmfReadResult result = reader.Read();
            if (result is EmfReadResult.End or EmfReadResult.Damaged || reader.Type == EmfRecordReader.EndOfFile)
            {
                break;
            }

            ReadOnlySpan<byte> record = reader.Record;

            // BitBlt and StretchBlt have the destination at 24 and the operation at 40; StretchDIBits at 24 and 68, with the size at 72.
            (int operation, int size) = reader.Type switch
            {
                76 or 77 => (40, 32),
                81 => (68, 72),
                _ => (0, 0),
            };
            if (operation != 0 && record.Length >= Math.Max(size + 8, operation + 4))
            {
                byte[] destination = [.. record.Slice(24, 8), .. record.Slice(size, 8)];
                detector.Add(reader.Type, record[(operation + 2)..][0], destination, record, reader.Offset);
            }
            else if (reader.Type is not (13 or 18 or 20 or 21 or 23 or 24 or 25 or 33 or 37 or 38 or 39 or 40 or 70 or 98))
            {
                detector.Reset();
            }
        }

        return detector._roles.Count == 0 ? null : detector;
    }

    /// <summary>Finds the idioms of a Windows metafile, or returns <see langword="null"/>.</summary>
    internal static RopIdiomDetector? Find(ReadOnlySpan<byte> data, int start)
    {
        var detector = new RopIdiomDetector();
        var reader = new WmfReader(data, start);
        for (int count = 0; count < 1 << 20 && reader.Read(out _); count++)
        {
            ReadOnlySpan<byte> parameters = reader.Parameters;

            // The offsets of the destination (size and origin) behind the operation and the source fields.
            int destination = reader.Function switch
            {
                0x0940 or 0x0922 => 8,
                0x0B41 or 0x0B23 => 12,
                0x0F43 => 14,
                _ => 0,
            };
            if (destination != 0 && parameters.Length >= destination + 8)
            {
                detector.Add(reader.Function, parameters[2], parameters.Slice(destination, 8).ToArray(), parameters, reader.Offset);
            }
            else if (reader.Function is not (0x012D or 0x0209 or 0x0201 or 0x0102 or 0x0107 or 0x0104 or 0x020D or 0x02FC or 0x01F0 or 0x001E or 0x0626))
            {
                detector.Reset();
            }
        }

        return detector._roles.Count == 0 ? null : detector;
    }

    /// <summary>Gets the role of the record at an offset.</summary>
    internal bool TryGetRole(long offset, out RopIdiomRole role)
    {
        return _roles.TryGetValue(offset, out role);
    }

    private void Reset()
    {
        _first = null;
        _mask = null;
    }

    private void Add(uint type, byte operation, byte[] destination, ReadOnlySpan<byte> record, long offset)
    {
        if (operation == And && _first is { } first && _mask is null && first.Type == type && first.Destination.AsSpan().SequenceEqual(destination))
        {
            _mask = new Blit(type, destination, [], offset);
            return;
        }

        if (operation == Invert && _first is { } start && _mask is { } mask && start.Type == type && record.SequenceEqual(start.Record))
        {
            _roles[start.Offset] = RopIdiomRole.First;
            _roles[mask.Offset] = RopIdiomRole.Mask;
            _roles[offset] = RopIdiomRole.Last;
            Reset();
            return;
        }

        Reset();
        if (operation == Invert)
        {
            _first = new Blit(type, destination, record.ToArray(), offset);
        }
    }

    private sealed record Blit(uint Type, byte[] Destination, byte[] Record, long Offset);
}
