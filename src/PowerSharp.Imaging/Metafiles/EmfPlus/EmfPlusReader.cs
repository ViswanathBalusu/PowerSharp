// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>One EMF+ record. An object record has its object and no data.</summary>
internal readonly record struct EmfPlusRecord(ushort Type, ushort Flags, byte[] Data, object? Object, int Offset);

/// <summary>
/// Reads the EMF+ records out of the comments of an enhanced metafile and puts objects that are cut into several records together (FR-IMG-450).
/// All of it happens before anything is drawn, so that damage in a dual metafile can still switch to the EMF records (FR-IMG-452).
/// </summary>
/// <remarks>
/// [MS-EMFPLUS] section 2.3.5.1 shows the total size of a continued object before the size of the data, and the continue flag clear in the last
/// part. Files written by GDI+ have the total size as the first field of the data and the flag in every part, which is what is read here.
/// </remarks>
internal sealed class EmfPlusReader
{
    internal const ushort Header = 0x4001;
    internal const ushort ObjectRecord = 0x4008;
    internal const ushort DrawString = 0x401C;

    private const int HeaderBytes = 12;

    private readonly MetafileSession _session;
    private readonly List<EmfPlusRecord> _records = [];
    private readonly Dictionary<int, Range> _comments = [];
    private List<byte>? _parts;
    private uint _total;
    private int _partKind;

    internal EmfPlusReader(MetafileSession session)
    {
        _session = session;
    }

    internal bool HasHeader { get; private set; }

    /// <summary>Gets a value that tells whether the metafile has EMF records with the same content.</summary>
    internal bool IsDual { get; private set; }

    /// <summary>Gets a value that tells whether a record or an object could not be read, or has text that only the EMF records can show.</summary>
    internal bool IsDamaged { get; private set; }

    /// <summary>Gets a value that tells whether the reference device is a screen.</summary>
    internal bool IsVideo { get; private set; }

    internal float DpiX { get; private set; } = 96;

    internal float DpiY { get; private set; } = 96;

    /// <summary>Gets the records of the comment at an offset.</summary>
    internal ReadOnlySpan<EmfPlusRecord> GetRecords(int offset)
    {
        return _comments.TryGetValue(offset, out Range range) ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_records)[range] : [];
    }

    /// <summary>Reads the records of a comment.</summary>
    /// <param name="comment">The comment record.</param>
    /// <param name="start">Where the EMF+ records start in it.</param>
    /// <param name="length">The length of the EMF+ records.</param>
    /// <param name="offset">The offset of the comment in the file.</param>
    internal void Read(ReadOnlySpan<byte> comment, int start, int length, int offset)
    {
        int first = _records.Count;
        ReadOnlySpan<byte> data = comment.Slice(start, length);
        while (data.Length >= HeaderBytes)
        {
            var cursor = new MetafileCursor(data);
            ushort type = cursor.U16();
            ushort flags = cursor.U16();
            uint size = cursor.U32();
            uint dataSize = cursor.U32();
            int at = offset + start + length - data.Length;
            if (size < HeaderBytes || size > (uint)data.Length || dataSize > size - HeaderBytes)
            {
                IsDamaged = true;
                _session.Malformed(at);
                break;
            }

            if (!_session.CountRecord(at))
            {
                break;
            }

            Add(type, flags, data.Slice(HeaderBytes, (int)dataSize), at);
            data = data[(int)size..];
        }

        _comments[offset] = first.._records.Count;
    }

    private void Add(ushort type, ushort flags, ReadOnlySpan<byte> data, int offset)
    {
        if (type != ObjectRecord)
        {
            _parts = null;
            if (type == Header)
            {
                ReadHeader(flags, data);
            }

            IsDamaged |= type == DrawString;
            _records.Add(new EmfPlusRecord(type, flags, data.ToArray(), null, offset));
            return;
        }

        const int Continued = 0x8000;
        int kind = flags & 0x7FFF;
        if ((flags & Continued) != 0)
        {
            var cursor = new MetafileCursor(data);
            uint total = cursor.U32();
            if (cursor.Failed || (_parts is not null && (total != _total || kind != _partKind)))
            {
                IsDamaged = true;
                _session.Malformed(offset);
                _parts = null;
                return;
            }

            _parts ??= [];
            _total = total;
            _partKind = kind;
            _parts.AddRange(data[4..]);
            if (_parts.Count < total)
            {
                return;
            }

            data = _parts.ToArray().AsSpan(0, (int)total);
        }

        _parts = null;
        object? value = (kind & 0xFF) < EmfPlusPlayer.MaxObjects ? EmfPlusObjects.Read(kind >> 8, data) : null;
        if (value is null)
        {
            IsDamaged = true;
            _session.Malformed(offset);
        }

        _records.Add(new EmfPlusRecord(ObjectRecord, (ushort)kind, [], value, offset));
    }

    private void ReadHeader(ushort flags, ReadOnlySpan<byte> data)
    {
        var cursor = new MetafileCursor(data);
        cursor.Skip(4);
        uint device = cursor.U32();
        uint dpiX = cursor.U32();
        uint dpiY = cursor.U32();
        HasHeader = true;
        IsDual = (flags & 1) != 0;
        IsVideo = (device & 1) != 0;
        if (cursor.Failed)
        {
            IsDamaged = true;
            return;
        }

        DpiX = dpiX is > 0 and < 100_000 ? dpiX : DpiX;
        DpiY = dpiY is > 0 and < 100_000 ? dpiY : DpiY;
    }
}
