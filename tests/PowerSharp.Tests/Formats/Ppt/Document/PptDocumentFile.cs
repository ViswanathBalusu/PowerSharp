// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>
/// Writes the records of [MS-PPT] byte by byte for the tests of the document container (T22.03.02 to T22.03.04): the header is
/// <c>recVer</c> and <c>recInstance</c> in the first <c>uint16</c>, <c>recType</c> and <c>recLen</c>; the record type numbers are literals of
/// the tests, never taken from the code under test.
/// </summary>
internal static class PptRecords
{
    internal const ushort DocumentType = 0x03E8;
    internal const ushort SlideType = 0x03EE;
    internal const ushort SlideAtomType = 0x03EF;
    internal const ushort NotesType = 0x03F0;
    internal const ushort NotesAtomType = 0x03F1;
    internal const ushort EnvironmentType = 0x03F2;
    internal const ushort SlidePersistAtomType = 0x03F3;
    internal const ushort MainMasterType = 0x03F8;
    internal const ushort CStringType = 0x0FBA;

    internal static byte[] Record(ushort type, byte version, ushort instance, byte[] body)
    {
        byte[] bytes = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)(version | (instance << 4)));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)body.Length);
        body.CopyTo(bytes, 8);
        return bytes;
    }

    internal static byte[] Atom(ushort type, byte[] body, ushort instance = 0)
    {
        return Record(type, 0, instance, body);
    }

    internal static byte[] Container(ushort type, ushort instance, params byte[][] children)
    {
        return Record(type, 0xF, instance, Join(children));
    }

    internal static byte[] Join(params byte[][] parts)
    {
        return [.. parts.SelectMany(static p => p)];
    }

    internal static byte[] U32(params uint[] values)
    {
        byte[] bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), values[i]);
        }

        return bytes;
    }

    internal static byte[] CString(ushort instance, string text)
    {
        return Record(CStringType, 0, instance, Encoding.Unicode.GetBytes(text));
    }
}

/// <summary>
/// A <c>PowerPoint Document</c> stream that holds a document container (persist 1), other persist objects, a persist directory and one
/// user edit, with the reader and the persist object store over it. The offset of every object is the position at which it was written.
/// </summary>
internal sealed class PptDocumentFile
{
    private const ushort PersistDirectoryType = 0x1772;
    private const ushort UserEditType = 0x0FF5;

    public PptDocumentFile(byte[] document, params (uint PersistId, byte[] Record)[] objects)
    {
        var stream = new List<byte>();
        var entries = new List<byte>();
        AddObject(stream, entries, 1, document);
        foreach ((uint persistId, byte[] record) in objects)
        {
            AddObject(stream, entries, persistId, record);
        }

        byte[] directory = PptRecords.Record(PersistDirectoryType, 0, 0, [.. entries]);
        int directoryOffset = stream.Count;
        stream.AddRange(directory);
        int editOffset = stream.Count;
        stream.AddRange(UserEdit(directoryOffset));
        Stream = [.. stream];
        Sink = new CollectingDiagnosticsSink();
        Reporter = new DiagnosticsReporter(Sink);
        Reader = new RecordReader(new ReadOnlySequence<byte>(Stream), Reporter, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(
            PersistDirectory.TryBuild(Reader, editOffset, false, Reporter, null, CancellationToken.None, out PersistDirectory? built, out PersistDirectoryError error),
            error.ToString());
        Store = new PersistObjectStore(Reader, built!, Reporter);
    }

    public byte[] Stream { get; }

    public CollectingDiagnosticsSink Sink { get; }

    public DiagnosticsReporter Reporter { get; }

    public RecordReader Reader { get; }

    public PersistObjectStore Store { get; }

    public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

    public System.IO.Stream Open()
    {
        return new MemoryStream(Stream, writable: false);
    }

    private static void AddObject(List<byte> stream, List<byte> entries, uint persistId, byte[] record)
    {
        entries.AddRange(PptRecords.U32(persistId | (1u << 20), (uint)stream.Count));
        stream.AddRange(record);
    }

    private static byte[] UserEdit(int offsetPersistDirectory)
    {
        byte[] body = new byte[0x1C];
        Span<byte> span = body;
        BinaryPrimitives.WriteUInt32LittleEndian(span, 0x100);
        span[7] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)offsetPersistDirectory);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(span[24..], 1);
        return PptRecords.Record(UserEditType, 0, 0, body);
    }
}
