// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>The record sets of one metafile and their shared state.</summary>
internal sealed class EmfCanvas
{
    /// <summary>Creates a canvas; nothing is written yet.</summary>
    /// <param name="mode">Which record sets the file has.</param>
    public EmfCanvas(EmfMode mode)
    {
        Records = new EmfRecordWriter();
        HasGdi = mode != EmfMode.EmfPlusOnly;
        if (mode != EmfMode.GdiOnly)
        {
            Plus = new EmfPlusCommentWriter(Records);
            Objects = new EmfPlusObjectTable(Plus);
        }

        State = new EmfStateWriter(Records, Plus, HasGdi);
    }

    /// <summary>Gets the writer of all records.</summary>
    public EmfRecordWriter Records { get; }

    /// <summary>Gets the writer of EMF+ records, or <see langword="null"/> for a file without them.</summary>
    public EmfPlusCommentWriter? Plus { get; }

    /// <summary>Gets the objects of the EMF+ records.</summary>
    public EmfPlusObjectTable? Objects { get; }

    /// <summary>Gets whether the file has GDI records.</summary>
    public bool HasGdi { get; }

    /// <summary>Gets the graphics state.</summary>
    public EmfStateWriter State { get; }

    /// <summary>Gives the memory of the file back once it is written; the canvas is not used afterwards.</summary>
    public void Release()
    {
        Plus?.Release();
        Records.Data.Release();
    }

    /// <summary>Gets the entry of an EMF+ object.</summary>
    public ushort Use(EmfPlusObjectType type, ReadOnlySpan<byte> content)
    {
        return (ushort)Objects!.Use(type, content);
    }
}
