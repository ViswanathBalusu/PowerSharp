// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>The flags of <c>OfficeArtFSP</c> ([MS-ODRAW] 2.2.40).</summary>
[Flags]
internal enum OfficeArtShapeFlags : uint
{
    /// <summary>No flag.</summary>
    None = 0,

    /// <summary><c>fGroup</c>.</summary>
    Group = 0x001,

    /// <summary><c>fChild</c>.</summary>
    Child = 0x002,

    /// <summary><c>fPatriarch</c>.</summary>
    Patriarch = 0x004,

    /// <summary><c>fDeleted</c>.</summary>
    Deleted = 0x008,

    /// <summary><c>fOleShape</c>.</summary>
    OleShape = 0x010,

    /// <summary><c>fHaveMaster</c>.</summary>
    HaveMaster = 0x020,

    /// <summary><c>fFlipH</c>.</summary>
    FlipHorizontal = 0x040,

    /// <summary><c>fFlipV</c>.</summary>
    FlipVertical = 0x080,

    /// <summary><c>fConnector</c>.</summary>
    Connector = 0x100,

    /// <summary><c>fHaveAnchor</c>.</summary>
    HaveAnchor = 0x200,

    /// <summary><c>fBackground</c>.</summary>
    Background = 0x400,

    /// <summary><c>fHaveSpt</c>.</summary>
    HaveShapeType = 0x800,
}

/// <summary>One <c>OfficeArtSpContainer</c> with its records found and its property tables read.</summary>
/// <param name="Container">The record of the container.</param>
/// <param name="ShapeId">The <c>spid</c> as the file states it.</param>
/// <param name="ShapeType">The <c>MSOSPT</c> value of <c>rh.recInstance</c>.</param>
/// <param name="Flags">The flags of the shape.</param>
/// <param name="Properties">The merged property tables.</param>
internal sealed record OfficeArtShape(RecordEntry Container, uint ShapeId, ushort ShapeType, OfficeArtShapeFlags Flags, OfficeArtProperties Properties)
{
    /// <summary>The size of the body of <c>OfficeArtFSP</c>.</summary>
    internal const int ShapeAtomLength = 8;

    /// <summary>The <c>OfficeArtFSPGR</c> of a group shape.</summary>
    internal RecordEntry? GroupSpace { get; private init; }

    /// <summary>The <c>OfficeArtClientAnchor</c>.</summary>
    internal RecordEntry? ClientAnchor { get; private init; }

    /// <summary>The <c>OfficeArtChildAnchor</c>.</summary>
    internal RecordEntry? ChildAnchor { get; private init; }

    /// <summary>The <c>OfficeArtClientData</c>.</summary>
    internal RecordEntry? ClientData { get; private init; }

    /// <summary>The <c>OfficeArtClientTextbox</c>.</summary>
    internal RecordEntry? ClientTextbox { get; private init; }

    /// <summary>Tells whether a flag is set.</summary>
    /// <param name="flag">The flag.</param>
    /// <returns><see langword="true"/> when it is set.</returns>
    internal bool Is(OfficeArtShapeFlags flag)
    {
        return (Flags & flag) != 0;
    }

    /// <summary>Reads a shape container.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="container">The <c>OfficeArtSpContainer</c>.</param>
    /// <param name="reporter">Receives the problems of the property tables.</param>
    /// <returns>The shape; <see langword="null"/> when the container has no readable <c>OfficeArtFSP</c>.</returns>
    internal static OfficeArtShape? Read(RecordReader reader, in RecordEntry container, DiagnosticsReporter reporter)
    {
        RecordEntry? atom = null;
        RecordEntry? space = null;
        RecordEntry? client = null;
        RecordEntry? child = null;
        RecordEntry? data = null;
        RecordEntry? textbox = null;
        foreach (RecordEntry record in reader.Children(container))
        {
            switch ((RecordType)record.Header.Type)
            {
                case RecordType.OfficeArtFSP:
                    atom ??= record;
                    break;
                case RecordType.OfficeArtFSPGR:
                    space ??= record;
                    break;
                case RecordType.OfficeArtClientAnchor:
                    client ??= record;
                    break;
                case RecordType.OfficeArtChildAnchor:
                    child ??= record;
                    break;
                case RecordType.OfficeArtClientData:
                    data ??= record;
                    break;
                case RecordType.OfficeArtClientTextbox:
                    textbox ??= record;
                    break;
                default:
                    break;
            }
        }

        if (atom is not RecordEntry shape || !reader.TryGetBody(shape, ShapeAtomLength, out ReadOnlySequence<byte> body))
        {
            return null;
        }

        Span<byte> bytes = stackalloc byte[ShapeAtomLength];
        body.Slice(0, ShapeAtomLength).CopyTo(bytes);
        return new OfficeArtShape(
            container,
            BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            shape.Header.Instance,
            (OfficeArtShapeFlags)BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]),
            OfficeArtProperties.Read(reader, container, reporter))
        {
            GroupSpace = space,
            ClientAnchor = client,
            ChildAnchor = child,
            ClientData = data,
            ClientTextbox = textbox,
        };
    }
}
