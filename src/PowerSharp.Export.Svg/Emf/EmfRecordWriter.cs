// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>Writes the records of an enhanced metafile one after the other and counts them ([MS-EMF] section 2.3, spec 29 FR-SVG-110).</summary>
/// <remarks>
/// A record is its type, its size and its data, padded with zeros to a multiple of four bytes. The number of object handles counts the reserved handle 0; a
/// new object gets the lowest handle that is free, so the numbers depend on the drawing only.
/// </remarks>
internal sealed class EmfRecordWriter
{
    private readonly SortedSet<uint> _freeHandles = [];
    private uint _nextHandle = 1;
    private int _start = -1;

    /// <summary>Gets the buffer that receives the data of the open record.</summary>
    public EmfBuffer Data { get; } = new(64 * 1024);

    /// <summary>Gets the number of records.</summary>
    public int Records { get; private set; }

    /// <summary>Gets the number of records other than comments, the header and the end.</summary>
    public int GdiRecords { get; private set; }

    /// <summary>Gets the size of the object table, the reserved entry 0 included.</summary>
    public int Handles => (int)_nextHandle;

    /// <summary>Gets or sets what runs before a record that is not a comment: the EMF+ records that wait are written first.</summary>
    public Action? BeforeRecord { get; set; }

    /// <summary>Starts a record.</summary>
    /// <param name="type">Its type.</param>
    /// <returns>The buffer for its data.</returns>
    public EmfBuffer Begin(EmfRecordType type)
    {
        if (_start >= 0)
        {
            throw new InvalidOperationException("The record before is still open.");
        }

        if (type != EmfRecordType.Comment)
        {
            BeforeRecord?.Invoke();
            if (type is not (EmfRecordType.Header or EmfRecordType.Eof))
            {
                GdiRecords++;
            }
        }

        _start = Data.Length;
        Data.U32((uint)type);
        Data.U32(0);
        return Data;
    }

    /// <summary>Ends the open record: pads it and writes its size.</summary>
    public void End()
    {
        if (_start < 0)
        {
            throw new InvalidOperationException("No record is open.");
        }

        Data.Align(_start);
        Data.Patch(_start + 4, (uint)(Data.Length - _start));
        _start = -1;
        Records++;
    }

    /// <summary>Gets the position in the open record, which offsets inside of it count from.</summary>
    public int Position => Data.Length - _start;

    /// <summary>Writes a record without data.</summary>
    public void Write(EmfRecordType type)
    {
        _ = Begin(type);
        End();
    }

    /// <summary>Writes a record with one value.</summary>
    public void Write(EmfRecordType type, uint value)
    {
        Begin(type).U32(value);
        End();
    }

    /// <summary>Takes the lowest free object handle.</summary>
    public uint TakeHandle()
    {
        if (_freeHandles.Count == 0)
        {
            return _nextHandle++;
        }

        uint handle = _freeHandles.Min;
        _ = _freeHandles.Remove(handle);
        return handle;
    }

    /// <summary>Deletes the object of a handle, which can then be used again.</summary>
    public void DeleteObject(uint handle)
    {
        Write(EmfRecordType.DeleteObject, handle);
        _ = _freeHandles.Add(handle);
    }

    /// <summary>Writes a bounds field that says nothing: [MS-EMF] section 2.2.19 has an inclusive rectangle, and this one is empty.</summary>
    public void EmptyBounds()
    {
        Data.I32(0);
        Data.I32(0);
        Data.I32(-1);
        Data.I32(-1);
    }
}
