// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>
/// Writes EMF+ records into comment records ([MS-EMF] section 2.3.3.2, [MS-EMFPLUS] section 2.3; spec 29 FR-SVG-113, FR-SVG-131). Records gather until a
/// record of another kind follows or the comment is full.
/// </summary>
internal sealed class EmfPlusCommentWriter
{
    /// <summary>The version of the records and objects: the signature of EMF+ and GDI+ 1.1.</summary>
    public const uint Version = 0xDBC01002;

    /// <summary>The largest record of an object; a larger object is cut into several.</summary>
    public const int MaxObjectBytes = 65_520;

    /// <summary>A comment that has this many bytes gets no more records.</summary>
    public const int FullComment = 65_520;

    private const uint Identifier = 0x2B464D45;
    private const ushort Continued = 0x8000;
    private const int HeaderBytes = 12;

    // The part of an object in a continued record, after the header and the total size.
    private const int PartBytes = MaxObjectBytes - HeaderBytes - 4;

    private readonly EmfRecordWriter _writer;
    private readonly EmfBuffer _pending = new(4096);
    private int _start = -1;

    /// <summary>Creates a writer.</summary>
    /// <param name="writer">Receives the comments; its other records are preceded by the ones that wait here.</param>
    public EmfPlusCommentWriter(EmfRecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
        writer.BeforeRecord = Flush;
    }

    /// <summary>Gets the number of EMF+ records.</summary>
    public int Records { get; private set; }

    /// <summary>Writes the header, which is the first record.</summary>
    /// <param name="dual">Whether EMF records with the same content follow.</param>
    /// <param name="dpi">The resolution of the reference device.</param>
    public void Header(bool dual, int dpi)
    {
        EmfBuffer data = Begin(EmfPlusRecordType.Header, dual ? (ushort)1 : (ushort)0);
        data.U32(Version);

        // The reference device is a screen.
        data.U32(1);
        data.U32((uint)dpi);
        data.U32((uint)dpi);
        End();
        Flush();
    }

    /// <summary>Starts a record.</summary>
    /// <param name="type">Its type.</param>
    /// <param name="flags">Its flags.</param>
    /// <returns>The buffer for its data.</returns>
    public EmfBuffer Begin(EmfPlusRecordType type, ushort flags = 0)
    {
        if (_start >= 0)
        {
            throw new InvalidOperationException("The record before is still open.");
        }

        _start = _pending.Length;
        _pending.U16((ushort)type);
        _pending.U16(flags);
        _pending.U32(0);
        _pending.U32(0);
        return _pending;
    }

    /// <summary>Ends the open record.</summary>
    public void End()
    {
        if (_start < 0)
        {
            throw new InvalidOperationException("No record is open.");
        }

        _pending.Align(_start);
        int size = _pending.Length - _start;
        _pending.Patch(_start + 4, (uint)size);
        _pending.Patch(_start + 8, (uint)(size - HeaderBytes));
        _start = -1;
        Records++;
        if (_pending.Length >= FullComment)
        {
            Flush();
        }
    }

    /// <summary>Writes a record without data.</summary>
    public void Write(EmfPlusRecordType type, ushort flags = 0)
    {
        _ = Begin(type, flags);
        End();
    }

    /// <summary>Writes a record with one value.</summary>
    public void Write(EmfPlusRecordType type, ushort flags, uint value)
    {
        Begin(type, flags).U32(value);
        End();
    }

    /// <summary>Writes an object into an entry of the object table.</summary>
    /// <param name="type">The kind of the object.</param>
    /// <param name="index">The entry.</param>
    /// <param name="content">The object; its length is a multiple of four.</param>
    /// <remarks>
    /// The parts of an object that is cut have the continue flag, the last one too, and start with the total size: [MS-EMFPLUS] section 2.3.5.1 shows
    /// another order and no flag on the last part, but the files of GDI+ are like this (spec 14 FR-IMG-450).
    /// </remarks>
    public void Object(EmfPlusObjectType type, int index, ReadOnlySpan<byte> content)
    {
        ushort flags = (ushort)(((int)type << 8) | index);
        if (content.Length + HeaderBytes <= MaxObjectBytes)
        {
            Begin(EmfPlusRecordType.Object, flags).Bytes(content);
            End();
            return;
        }

        for (int at = 0; at < content.Length; at += PartBytes)
        {
            EmfBuffer data = Begin(EmfPlusRecordType.Object, (ushort)(flags | Continued));
            data.U32((uint)content.Length);
            data.Bytes(content[at..Math.Min(at + PartBytes, content.Length)]);
            End();
        }
    }

    /// <summary>Gives the memory of the waiting records back, after the last page record.</summary>
    public void Release()
    {
        _pending.Release();
    }

    /// <summary>Writes the records that wait as a comment.</summary>
    public void Flush()
    {
        if (_pending.Length == 0)
        {
            return;
        }

        if (_start >= 0)
        {
            throw new InvalidOperationException("An EMF+ record is still open.");
        }

        EmfBuffer data = _writer.Begin(EmfRecordType.Comment);
        data.U32((uint)(_pending.Length + 4));
        data.U32(Identifier);
        data.Bytes(_pending.Written);
        _writer.End();
        _pending.Clear();
    }
}
