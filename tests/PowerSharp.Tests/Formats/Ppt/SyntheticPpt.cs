// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Builds small PPT files byte by byte for the tests of the reader front (T22.24.01 to T22.24.03): the <c>PowerPoint Document</c> stream
/// from the layouts of [MS-PPT] 2.3.1, 2.3.2 and 2.3.3 (the offset of every record is the position at which the builder wrote it, never
/// worked out by the code under test), the <c>Current User</c> stream, and the compound file around them.
/// </summary>
internal static class SyntheticPpt
{
    internal const ushort DocumentType = 0x03E8;
    internal const ushort SlideType = 0x03EE;
    internal const ushort UserEditType = 0x0FF5;
    internal const ushort PersistDirectoryType = 0x1772;
    internal const ushort AtomType = 0x0FA0;

    /// <summary>A valid presentation stream: the document (persist 1) and a number of slides (persist 2...), one user edit.</summary>
    internal sealed record Document(byte[] Stream, int EditOffset, int DocumentOffset);

    /// <summary>Writes a stream record by record; every method returns the offset of the record it wrote.</summary>
    internal sealed class StreamBuilder
    {
        private readonly List<byte> _bytes = [];

        public int Position => _bytes.Count;

        public int Record(ushort type, byte version, ushort instance, byte[] body, uint? recLen = null)
        {
            int at = Position;
            byte[] header = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)(version | (instance << 4)));
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), type);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), recLen ?? (uint)body.Length);
            _bytes.AddRange(header);
            _bytes.AddRange(body);
            return at;
        }

        public int Container(ushort type, byte[]? body = null)
        {
            return Record(type, 0xF, 0, body ?? []);
        }

        public int Atoms(int count)
        {
            int at = Position;
            for (int i = 0; i < count; i++)
            {
                _ = Record(AtomType, 0, 0, []);
            }

            return at;
        }

        public int Directory(params (uint PersistId, int Offset)[] entries)
        {
            var body = new List<byte>();
            foreach ((uint persistId, int offset) in entries)
            {
                body.AddRange(UInt32(persistId | (1u << 20)));
                body.AddRange(UInt32((uint)offset));
            }

            return Record(PersistDirectoryType, 0, 0, [.. body]);
        }

        public int UserEdit(int offsetLastEdit, int offsetPersistDirectory, uint docPersistIdRef = 1)
        {
            byte[] body = new byte[0x1C];
            Span<byte> span = body;
            BinaryPrimitives.WriteUInt32LittleEndian(span, 0x100);
            span[7] = 3;
            BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)offsetLastEdit);
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)offsetPersistDirectory);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], docPersistIdRef);
            BinaryPrimitives.WriteUInt32LittleEndian(span[20..], 10);
            BinaryPrimitives.WriteUInt16LittleEndian(span[24..], 1);
            return Record(UserEditType, 0, 0, body);
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }

        private static byte[] UInt32(uint value)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            return bytes;
        }
    }

    /// <summary>A presentation stream with the document container, <paramref name="slides"/> slide containers and one user edit.</summary>
    internal static Document Presentation(int slides = 1, int padTo = 0)
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        var entries = new List<(uint, int)> { (1, document) };
        for (int i = 0; i < slides; i++)
        {
            entries.Add(((uint)(2 + i), b.Container(SlideType)));
        }

        int directory = b.Directory([.. entries]);
        int edit = b.UserEdit(0, directory);
        byte[] stream = b.ToArray();
        if (stream.Length < padTo)
        {
            Array.Resize(ref stream, padTo);
        }

        return new Document(stream, edit, document);
    }

    /// <summary>A presentation stream whose newest edit names a document persist object that is a slide, not a document container.</summary>
    internal static Document PresentationWithoutDocumentContainer()
    {
        var b = new StreamBuilder();
        int slide = b.Container(SlideType);
        int directory = b.Directory((1, slide));
        int edit = b.UserEdit(0, directory);
        return new Document(b.ToArray(), edit, slide);
    }

    /// <summary>The PowerPoint 95 shape: a document container that starts the stream, and no user edit.</summary>
    internal static byte[] PowerPoint95Stream(int bodyBytes)
    {
        var b = new StreamBuilder();
        _ = b.Container(DocumentType, new byte[bodyBytes]);
        return b.ToArray();
    }

    /// <summary>The <c>Current User</c> stream of a plain presentation without a user name: 28 bytes of fields and <c>relVersion</c>.</summary>
    internal static byte[] CurrentUser(long offsetToCurrentEdit)
    {
        byte[] bytes = new byte[32];
        Span<byte> span = bytes;
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 24);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], 0xE391C05F);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], (uint)offsetToCurrentEdit);
        BinaryPrimitives.WriteUInt16LittleEndian(span[22..], 0x03F4);
        span[24] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], 8);
        return bytes;
    }

    /// <summary>A compound file with the given streams, as the writer of the packaging layer writes it.</summary>
    internal static byte[] Cfb(byte[]? document, byte[]? currentUser)
    {
        var file = CompoundFile.Create();
        if (document is not null)
        {
            file.Root.AddStream("PowerPoint Document").SetContent(document);
        }

        if (currentUser is not null)
        {
            file.Root.AddStream("Current User").SetContent(currentUser);
        }

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    /// <summary>A scope with a collecting sink.</summary>
    internal static OperationScope Scope(out CollectingDiagnosticsSink sink, ResourceLimits? limits = null, CancellationToken cancellation = default)
    {
        sink = new CollectingDiagnosticsSink();
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancellation);
    }
}
