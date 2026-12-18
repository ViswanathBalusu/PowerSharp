// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="VbaStorageWriter"/> (T33.04.04; FR-VBA-091, FR-PPT-334): the <c>VbaProjectStg</c> persist object stores the project's
/// compound file as it is or as a <c>uint32</c> size and a ZLIB stream, and the <c>VBAInfoContainer</c> is read back by the reader of the
/// document information list. The expected headers and bodies are laid out byte by byte here from the record layout, and the compressed
/// body is inflated with the framework's ZLIB, not with the reader of the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-091")]
[Requirement("FR-PPT-334")]
public sealed class VbaStorageWriterTests
{
    private const int HeaderLength = 8;
    private const ushort StorageType = 0x1011;
    private const ushort InfoType = 0x03FF;
    private const ushort InfoAtomType = 0x0400;
    private const ushort ListType = 0x07D0;

    // ---- the storage object ----

    [TestMethod]
    public void WriteStorageObject_Uncompressed_IsOneRecordWithTheStorageAsItsBody()
    {
        byte[] storage = Sample(300);
        (RecordWriter writer, MemoryStream bytes) = NewWriter();

        VbaStorageWriter.WriteStorageObject(writer, storage, compress: false);

        byte[] actual = bytes.ToArray();
        Assert.AreEqual(HeaderLength + storage.Length, actual.Length);
        Assert.AreEqual((ushort)0x0000, BinaryPrimitives.ReadUInt16LittleEndian(actual), "recVer 0 and recInstance 0.");
        Assert.AreEqual(StorageType, BinaryPrimitives.ReadUInt16LittleEndian(actual.AsSpan(2)));
        Assert.AreEqual((uint)storage.Length, BinaryPrimitives.ReadUInt32LittleEndian(actual.AsSpan(4)));
        CollectionAssert.AreEqual(storage, actual[HeaderLength..]);
    }

    [TestMethod]
    public void WriteStorageObject_Compressed_HasInstanceOneTheSizeAndAZlibStream()
    {
        byte[] storage = Sample(4000);
        (RecordWriter writer, MemoryStream bytes) = NewWriter();

        VbaStorageWriter.WriteStorageObject(writer, storage, compress: true);

        byte[] actual = bytes.ToArray();
        Assert.AreEqual((ushort)0x0010, BinaryPrimitives.ReadUInt16LittleEndian(actual), "recVer 0 and recInstance 1.");
        Assert.AreEqual(StorageType, BinaryPrimitives.ReadUInt16LittleEndian(actual.AsSpan(2)));
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(actual.AsSpan(4));
        Assert.AreEqual((long)actual.Length - HeaderLength, length);
        Assert.AreEqual((uint)storage.Length, BinaryPrimitives.ReadUInt32LittleEndian(actual.AsSpan(HeaderLength)));
        Assert.AreEqual((byte)0x78, actual[HeaderLength + 4], "A ZLIB header (RFC 1950) with the deflate method and a 32 KiB window.");
        Assert.IsLessThan(storage.Length, (int)length, "Repetitive content must shrink.");

        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(actual, HeaderLength + 4, actual.Length - HeaderLength - 4), CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }

        CollectionAssert.AreEqual(storage, inflated.ToArray());
    }

    [TestMethod]
    public void WriteStorageObject_SameInput_GivesTheSameBytes()
    {
        byte[] storage = Sample(5000);

        (RecordWriter first, MemoryStream firstBytes) = NewWriter();
        (RecordWriter second, MemoryStream secondBytes) = NewWriter();
        VbaStorageWriter.WriteStorageObject(first, storage, compress: true);
        VbaStorageWriter.WriteStorageObject(second, storage, compress: true);

        CollectionAssert.AreEqual(firstBytes.ToArray(), secondBytes.ToArray());
    }

    [TestMethod]
    public void WriteStorageObject_BadArguments_Throw()
    {
        (RecordWriter writer, _) = NewWriter();

        Assert.ThrowsExactly<ArgumentNullException>(() => VbaStorageWriter.WriteStorageObject(null!, Sample(8), compress: false));
        Assert.ThrowsExactly<ArgumentException>(() => VbaStorageWriter.WriteStorageObject(writer, [], compress: true));
    }

    [TestMethod]
    public void WriteStorageObject_OfAProject_ReadsBackAsTheSameProject()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1").SourceCode = "Attribute VB_Name = \"Module1\"\r\nSub Hello()\r\nEnd Sub\r\n";
        using OperationScope scope = NewScope();
        byte[] storage = VbaStorageWriter.BuildStorage(project, scope);
        (RecordWriter writer, MemoryStream bytes) = NewWriter();

        VbaStorageWriter.WriteStorageObject(writer, storage, compress: true);

        byte[] actual = bytes.ToArray();
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(actual, HeaderLength + 4, actual.Length - HeaderLength - 4), CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }

        var read = VbaProject.FromBinary(inflated.ToArray());
        Assert.AreEqual("Module1", read.Modules.Single().Name);
        Assert.AreEqual(project.Modules.Single().SourceCode, read.Modules.Single().SourceCode);
    }

    // ---- the information container ----

    [TestMethod]
    public void WriteInfoContainer_WritesTheContainerAndItsTwelveByteAtom()
    {
        (RecordWriter writer, MemoryStream bytes) = NewWriter();

        VbaStorageWriter.WriteInfoContainer(writer, 9);

        byte[] expected =
        [
            0x1F, 0x00, 0xFF, 0x03, 0x14, 0x00, 0x00, 0x00, // container: recVer 0xF, recInstance 1, 0x03FF, 8 + 12 bytes
            0x02, 0x00, 0x00, 0x04, 0x0C, 0x00, 0x00, 0x00, // atom: recVer 2, recInstance 0, 0x0400, 12 bytes
            0x09, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, // persistIdRef 9, fHasMacros 1, version 2
        ];
        CollectionAssert.AreEqual(expected, bytes.ToArray());
    }

    [TestMethod]
    public void WriteInfoContainer_IsReadBackByTheDocumentInformationListReader()
    {
        (RecordWriter writer, MemoryStream bytes) = NewWriter();
        writer.BeginContainer(PptRecords.DocumentType);
        writer.BeginContainer(ListType);
        VbaStorageWriter.WriteInfoContainer(writer, 12, hasMacros: false);
        writer.EndContainer();
        writer.EndContainer();
        var file = new PptDocumentFile(bytes.ToArray());

        Assert.IsTrue(DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info));

        VbaInfo vba = info!.DocInfo.Vba!;
        Assert.AreEqual(12u, vba.PersistIdRef);
        Assert.IsFalse(vba.HasMacros);
        Assert.AreEqual(2u, vba.Version);
        Assert.IsEmpty(file.Codes);
    }

    [TestMethod]
    public void WriteInfoContainer_BadArguments_Throw()
    {
        (RecordWriter writer, _) = NewWriter();

        Assert.ThrowsExactly<ArgumentNullException>(() => VbaStorageWriter.WriteInfoContainer(null!, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VbaStorageWriter.WriteInfoContainer(writer, 0));
    }

    [TestMethod]
    public void RecordTypeNumbers_AreThoseOfTheFormat()
    {
        // The constants of the tests above are literals; this pins the writer to them through the bytes of both records.
        (RecordWriter writer, MemoryStream bytes) = NewWriter();
        VbaStorageWriter.WriteInfoContainer(writer, 3);
        byte[] actual = bytes.ToArray();

        Assert.AreEqual(InfoType, BinaryPrimitives.ReadUInt16LittleEndian(actual.AsSpan(2)));
        Assert.AreEqual(InfoAtomType, BinaryPrimitives.ReadUInt16LittleEndian(actual.AsSpan(10)));
    }

    private static (RecordWriter Writer, MemoryStream Bytes) NewWriter()
    {
        var bytes = new MemoryStream();
        return (new RecordWriter(bytes, new DiagnosticsReporter(new CollectingDiagnosticsSink())), bytes);
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    // Repetitive, so that it compresses, and not constant, so that a wrong copy shows.
    private static byte[] Sample(int length)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i % 17) * 3);
        }

        return bytes;
    }
}
