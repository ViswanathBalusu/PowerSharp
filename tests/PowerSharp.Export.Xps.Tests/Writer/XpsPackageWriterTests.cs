// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the package writer of an XPS export (T28.01.03, FR-XPS-018, FR-XPS-019): the order of the entries, the timestamp and the method of
/// each entry, the identity of the bytes on seekable and non-seekable streams, the order checks, and Zip64 for a part of more than 4 GiB.
/// </summary>
/// <remarks>
/// The expected entry names are written out by hand from FR-XPS-018. The archives are read back by a small parser of the ZIP central directory
/// in this file (PKWARE APPNOTE 4.3.12 and 4.5.3) and by <see cref="ZipArchive"/>, not by the reader of the packaging layer.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsPackageWriterTests
{
    private const string ImagePng = "/Documents/1/Resources/Images/00112233445566778899aabbccddeeff.png";

    private const string ImageJpg = "/Documents/1/Resources/Images/ffeeddccbbaa99887766554433221100.jpg";

    private const string FontA = "/Documents/1/Resources/Fonts/0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf";

    private const string FontB = "/Documents/1/Resources/Fonts/1A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf";

    private const string Dictionary = "/Documents/1/Resources/Dictionaries/shared.dict";

    private const uint EndRecordSignature = 0x06054B50;

    private const uint Zip64EndRecordSignature = 0x06064B50;

    private const uint CentralHeaderSignature = 0x02014B50;

    private const ushort DosDate1980 = 0x0021;

    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string TypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    private static readonly string[] s_firstIds = ["R1", "R2"];

    private static readonly string[] s_firstTargets = [FontA, ImagePng];

    private static readonly string[] s_thirdTargets = [Dictionary, ImageJpg];

    private static readonly string[] s_packageTargets = ["/FixedDocumentSequence.fdseq", "/docProps/core.xml", "/Metadata/thumbnail.png"];

    private static readonly string[] s_contentTypeOverrides =
    [
        "/docProps/core.xml",
        "/Documents/1/FixedDocument.fdoc",
        "/Documents/1/Pages/1.fpage",
        "/Documents/1/Pages/2.fpage",
        "/Documents/1/Pages/3.fpage",
        "/FixedDocumentSequence.fdseq",
    ];

    private static readonly string[] s_fullOrder =
    [
        "Documents/1/Pages/1.fpage",
        "Documents/1/Pages/_rels/1.fpage.rels",
        "Documents/1/Pages/2.fpage",
        "Documents/1/Pages/3.fpage",
        "Documents/1/Pages/_rels/3.fpage.rels",
        "Documents/1/Resources/Images/00112233445566778899aabbccddeeff.png",
        "Documents/1/Resources/Images/ffeeddccbbaa99887766554433221100.jpg",
        "Documents/1/Resources/Fonts/0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf",
        "Documents/1/Resources/Fonts/1A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf",
        "Documents/1/Resources/Dictionaries/shared.dict",
        "Documents/1/FixedDocument.fdoc",
        "Documents/1/_rels/FixedDocument.fdoc.rels",
        "FixedDocumentSequence.fdseq",
        "Documents/1/Structure/DocStructure.struct",
        "Metadata/thumbnail.png",
        "docProps/core.xml",
        "_rels/.rels",
        "[Content_Types].xml",
    ];

    private sealed record Item(string Name, ushort Version, ushort Method, ushort DosTime, ushort DosDate, ulong CompressedSize, ulong Size, uint RawSize32);

    private sealed record Archive(IReadOnlyList<Item> Items, bool HasZip64EndRecord);

    private sealed class WriteOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()

        {

            inner.Flush();

        }

        public override int Read(byte[] buffer, int offset, int count)

        {

            throw new NotSupportedException();

        }

        public override long Seek(long offset, SeekOrigin origin)

        {

            throw new NotSupportedException();

        }

        public override void SetLength(long value)

        {

            throw new NotSupportedException();

        }

        public override void Write(byte[] buffer, int offset, int count)

        {

            inner.Write(buffer, offset, count);

        }

        public override void Write(ReadOnlySpan<byte> buffer)

        {

            inner.Write(buffer);

        }
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static byte[] Text(string text)
    {
        return new UTF8Encoding(false).GetBytes(text);
    }

    // A page that compresses well and differs per page, so that a swapped entry shows in the content.
    private static byte[] PageContent(int number)
    {
        var builder = new StringBuilder("<FixedPage page=\"" + number + "\">");
        for (int i = 0; i < 200; i++)
        {
            _ = builder.Append("<Path Data=\"M 0,0 L 10,10\"/>");
        }

        return Text(builder.Append("</FixedPage>").ToString());
    }

    private static void Put(Stream entry, byte[] content)
    {
        using (entry)
        {
            entry.Write(content);
        }
    }

    // Writes a package with three pages, both image kinds, two fonts, a dictionary, a structure, a thumbnail and core properties.
    private static byte[] FullPackage(
        Stream? target = null,
        CompressionLevel compression = CompressionLevel.Optimal,
        DateTime? modified = null,
        XpsVariant variant = XpsVariant.MsXps,
        Zip64Mode zip64 = Zip64Mode.IfNecessary)
    {
        var memory = new MemoryStream();
        using (OperationScope scope = NewScope())
        using (var writer = new XpsPackageWriter(target ?? memory, variant, scope, compression, modified, zip64: zip64))
        {
            Put(writer.BeginPage(1), PageContent(1));
            Assert.IsTrue(writer.WritePageRelationships(1, [FontA, ImagePng, FontA]));
            Put(writer.BeginPage(2), PageContent(2));
            Assert.IsFalse(writer.WritePageRelationships(2, []));
            Put(writer.BeginPage(3), PageContent(3));
            Assert.IsTrue(writer.WritePageRelationships(3, [Dictionary, ImageJpg]));
            Put(writer.BeginImage(ImagePng, XpsImageFormat.Png), [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4]);
            Put(writer.BeginImage(ImageJpg, XpsImageFormat.Jpeg), [0xFF, 0xD8, 0xFF, 0xE0, 5, 6, 7, 8]);
            Put(writer.BeginFont(FontA, obfuscated: true), Text(new string('a', 4096)));
            Put(writer.BeginFont(FontB, obfuscated: true), Text(new string('b', 4096)));
            Put(writer.BeginDictionary(Dictionary), Text("<ResourceDictionary/>"));
            Put(writer.BeginFixedDocument(), Text("<FixedDocument/>"));
            Assert.IsTrue(writer.WriteFixedDocumentRelationships(documentStructure: true, [FontB]));
            Put(writer.BeginFixedDocumentSequence(), Text("<FixedDocumentSequence/>"));
            Put(writer.BeginDocumentStructure(), Text("<DocumentStructure/>"));
            Put(writer.BeginThumbnail(XpsImageFormat.Png), [0x89, 0x50, 0x4E, 0x47, 9, 9]);
            Put(writer.BeginCoreProperties(), Text("<coreProperties/>"));
            writer.WritePackageRelationships();
            writer.WriteContentTypes();
            writer.Finish();
            Assert.IsTrue(writer.IsFinished);
            Assert.AreEqual(3, writer.PageCount);
            Assert.AreEqual(s_fullOrder.Length, writer.EntryCount);
        }

        return memory.ToArray();
    }

    private static Archive Read(byte[] archive)
    {
        int end = archive.Length - 22;
        Assert.AreEqual(EndRecordSignature, BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(end)), "The archive ends with the end record and no comment.");
        int count = BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(end + 10));
        int position = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(end + 16)));
        var items = new List<Item>();
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> header = archive.AsSpan(position);
            Assert.AreEqual(CentralHeaderSignature, BinaryPrimitives.ReadUInt32LittleEndian(header));
            ushort version = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]);
            ushort method = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
            ushort time = BinaryPrimitives.ReadUInt16LittleEndian(header[12..]);
            ushort date = BinaryPrimitives.ReadUInt16LittleEndian(header[14..]);
            uint compressed32 = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
            uint size32 = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            string name = Encoding.UTF8.GetString(header.Slice(46, nameLength));
            ulong size = size32;
            ulong compressed = compressed32;
            ReadOnlySpan<byte> extra = header.Slice(46 + nameLength, extraLength);
            while (extra.Length >= 4)
            {
                ushort id = BinaryPrimitives.ReadUInt16LittleEndian(extra);
                int length = BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]);
                if (id == 1)
                {
                    ReadOnlySpan<byte> data = extra.Slice(4, length);
                    if (size32 == uint.MaxValue)
                    {
                        size = BinaryPrimitives.ReadUInt64LittleEndian(data);
                        data = data[8..];
                    }

                    if (compressed32 == uint.MaxValue)
                    {
                        compressed = BinaryPrimitives.ReadUInt64LittleEndian(data);
                    }
                }

                extra = extra[(4 + length)..];
            }

            items.Add(new Item(name, version, method, time, date, compressed, size, size32));
            position += 46 + nameLength + extraLength + commentLength;
        }

        bool zip64 = false;
        for (int i = 0; i + 4 <= archive.Length; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(i)) == Zip64EndRecordSignature && i >= position)
            {
                zip64 = true;
                break;
            }
        }

        return new Archive(items, zip64);
    }

    private static byte[] Entry(byte[] archive, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        using Stream stream = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_AllParts_AreWrittenInTheOrderOfTheSpec()
    {
        byte[] archive = FullPackage();

        Archive read = Read(archive);

        CollectionAssert.AreEqual(s_fullOrder, read.Items.Select(static item => item.Name).ToArray());
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_AllParts_ContentComesBackFromTheEntries()
    {
        byte[] archive = FullPackage();

        CollectionAssert.AreEqual(PageContent(1), Entry(archive, "Documents/1/Pages/1.fpage"));
        CollectionAssert.AreEqual(PageContent(2), Entry(archive, "Documents/1/Pages/2.fpage"));
        CollectionAssert.AreEqual(PageContent(3), Entry(archive, "Documents/1/Pages/3.fpage"));
        CollectionAssert.AreEqual(Text(new string('b', 4096)), Entry(archive, "Documents/1/Resources/Fonts/1A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf"));
        CollectionAssert.AreEqual(Text("<FixedDocumentSequence/>"), Entry(archive, "FixedDocumentSequence.fdseq"));
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4 }, Entry(archive, "Documents/1/Resources/Images/00112233445566778899aabbccddeeff.png"));
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    [Requirement("FR-XPS-016")]
    public void Package_RelationshipsOfPages_ListOnlyTheResourcesOfThePage()
    {
        byte[] archive = FullPackage();
        XNamespace ns = RelationshipsNamespace;

        var first = XDocument.Parse(Encoding.UTF8.GetString(Entry(archive, "Documents/1/Pages/_rels/1.fpage.rels")));
        var third = XDocument.Parse(Encoding.UTF8.GetString(Entry(archive, "Documents/1/Pages/_rels/3.fpage.rels")));

        string[] firstTargets = [.. first.Root!.Elements(ns + "Relationship").Select(static e => (string)e.Attribute("Target")!)];
        string[] firstIds = [.. first.Root.Elements(ns + "Relationship").Select(static e => (string)e.Attribute("Id")!)];
        string[] thirdTargets = [.. third.Root!.Elements(ns + "Relationship").Select(static e => (string)e.Attribute("Target")!)];
        CollectionAssert.AreEqual(s_firstTargets, firstTargets);
        CollectionAssert.AreEqual(s_firstIds, firstIds);
        CollectionAssert.AreEqual(s_thirdTargets, thirdTargets);
        Assert.AreEqual(
            "http://schemas.microsoft.com/xps/2005/06/required-resource",
            (string)first.Root.Elements(ns + "Relationship").First().Attribute("Type")!);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_PackageParts_AgreeWithTheWrittenParts()
    {
        byte[] archive = FullPackage(variant: XpsVariant.OpenXps);
        XNamespace rels = RelationshipsNamespace;
        XNamespace types = TypesNamespace;

        var package = XDocument.Parse(Encoding.UTF8.GetString(Entry(archive, "_rels/.rels")));
        var contentTypes = XDocument.Parse(Encoding.UTF8.GetString(Entry(archive, "[Content_Types].xml")));

        string[] targets = [.. package.Root!.Elements(rels + "Relationship").Select(static e => (string)e.Attribute("Target")!)];
        CollectionAssert.AreEqual(s_packageTargets, targets);
        Assert.AreEqual(
            "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation",
            (string)package.Root.Elements(rels + "Relationship").First().Attribute("Type")!);
        string[] overrides = [.. contentTypes.Root!.Elements(types + "Override").Select(static e => (string)e.Attribute("PartName")!)];
        CollectionAssert.AreEqual(s_contentTypeOverrides, overrides);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_MinimalWithoutOptionalParts_HasOnlyTheRequiredEntries()
    {
        var output = new MemoryStream();
        using (OperationScope scope = NewScope())
        using (var writer = new XpsPackageWriter(output, XpsVariant.MsXps, scope))
        {
            Put(writer.BeginPage(1), PageContent(1));
            Assert.IsFalse(writer.WritePageRelationships(1, []));
            Put(writer.BeginFixedDocument(), Text("<FixedDocument/>"));
            Assert.IsFalse(writer.WriteFixedDocumentRelationships(documentStructure: false, []));
            Put(writer.BeginFixedDocumentSequence(), Text("<FixedDocumentSequence/>"));
            writer.WritePackageRelationships();
            writer.WriteContentTypes();
            writer.Finish();
            writer.Finish();
        }

        string[] expected =
        [
            "Documents/1/Pages/1.fpage",
            "Documents/1/FixedDocument.fdoc",
            "FixedDocumentSequence.fdseq",
            "_rels/.rels",
            "[Content_Types].xml",
        ];
        CollectionAssert.AreEqual(expected, Read(output.ToArray()).Items.Select(static item => item.Name).ToArray());
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_DefaultTimestamp_Is1980On1stJanuaryForEveryEntry()
    {
        Archive read = Read(FullPackage());

        Assert.IsTrue(read.Items.All(static item => item.DosDate == DosDate1980 && item.DosTime == 0));
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_ModifiedTime_IsTheTimestampOfEveryEntry()
    {
        // 2024-03-05 10:11:13: the date is (44 << 9) | (3 << 5) | 5 = 22629 and the time (10 << 11) | (11 << 5) | 6 = 20838, the seconds halved and rounded down.
        Archive read = Read(FullPackage(modified: new DateTime(2024, 3, 5, 10, 11, 13, DateTimeKind.Utc)));

        Assert.IsTrue(read.Items.All(static item => item.DosDate == 22629 && item.DosTime == 20838));
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_ModifiedTimeOutsideTheDosRange_IsMovedToTheNearestEnd()
    {
        Archive before = Read(FullPackage(modified: new DateTime(1970, 6, 7, 8, 9, 10, DateTimeKind.Utc)));
        Archive after = Read(FullPackage(modified: new DateTime(2200, 1, 2, 3, 4, 5, DateTimeKind.Utc)));

        Assert.IsTrue(before.Items.All(static item => item.DosDate == DosDate1980 && item.DosTime == 0));

        // 2107-12-31 23:59:58: the date is (127 << 9) | (12 << 5) | 31 = 65439 and the time (23 << 11) | (59 << 5) | 29 = 49021.
        Assert.IsTrue(after.Items.All(static item => item.DosDate == 65439 && item.DosTime == 49021));
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void EntryTimestamp_NullOrInRange_IsTheDefaultOrTheTime()
    {
        Assert.AreEqual(new DateTime(1980, 1, 1, 0, 0, 0), XpsPackageWriter.EntryTimestamp(null));
        Assert.AreEqual(new DateTime(2024, 3, 5, 10, 11, 12), XpsPackageWriter.EntryTimestamp(new DateTime(2024, 3, 5, 10, 11, 12)));
        Assert.AreEqual(new DateTime(1980, 1, 1, 0, 0, 0), XpsPackageWriter.EntryTimestamp(DateTime.MinValue));
        Assert.AreEqual(new DateTime(2107, 12, 31, 23, 59, 58), XpsPackageWriter.EntryTimestamp(DateTime.MaxValue));
    }

    [TestMethod]
    [Requirement("FR-XPS-019")]
    public void Package_NonSeekableStream_GivesTheBytesOfASeekableStream()
    {
        byte[] seekable = FullPackage();
        var sink = new MemoryStream();

        _ = FullPackage(new WriteOnlyStream(sink));

        CollectionAssert.AreEqual(seekable, sink.ToArray());
        Assert.IsFalse(new WriteOnlyStream(sink).CanSeek);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    [Requirement("FR-XPS-019")]
    public void Package_SameInputTwice_GivesTheSameBytes()
    {
        CollectionAssert.AreEqual(FullPackage(), FullPackage());
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_NonSeekableStream_IsNotClosedByTheWriter()
    {
        var sink = new TrackingStream();

        _ = FullPackage(sink);

        Assert.IsFalse(sink.Disposed);
        Assert.IsTrue(sink.Flushed);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_NoCompression_StoresEveryEntry()
    {
        Archive read = Read(FullPackage(compression: CompressionLevel.NoCompression));

        Assert.IsTrue(read.Items.All(static item => item.Method == 0));
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_Optimal_DeflatesTextAndStoresImages()
    {
        Archive read = Read(FullPackage());

        Item page = read.Items.Single(static item => item.Name == "Documents/1/Pages/1.fpage");
        Item font = read.Items.Single(static item => item.Name.EndsWith("0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf", StringComparison.Ordinal));
        Item png = read.Items.Single(static item => item.Name.EndsWith(".png", StringComparison.Ordinal) && item.Name.Contains("Images", StringComparison.Ordinal));
        Item jpg = read.Items.Single(static item => item.Name.EndsWith(".jpg", StringComparison.Ordinal));
        Assert.AreEqual(8, page.Method);
        Assert.IsLessThan(page.Size, page.CompressedSize);
        Assert.AreEqual(8, font.Method);
        Assert.AreEqual(0, png.Method, "An image is compressed already: it is stored.");
        Assert.AreEqual(0, jpg.Method);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_SmallestSize_IsNotLargerThanFastest()
    {
        byte[] fastest = FullPackage(compression: CompressionLevel.Fastest);
        byte[] smallest = FullPackage(compression: CompressionLevel.SmallestSize);

        Assert.IsLessThanOrEqualTo(fastest.Length, smallest.Length);
        Assert.IsLessThan(FullPackage(compression: CompressionLevel.NoCompression).Length, fastest.Length);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Level_EachCompressionLevel_MapsToAZlibLevel()
    {
        Assert.AreEqual(0, XpsPackageWriter.Level(CompressionLevel.NoCompression));
        Assert.AreEqual(1, XpsPackageWriter.Level(CompressionLevel.Fastest));
        Assert.AreEqual(6, XpsPackageWriter.Level(CompressionLevel.Optimal));
        Assert.AreEqual(9, XpsPackageWriter.Level(CompressionLevel.SmallestSize));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => XpsPackageWriter.Level((CompressionLevel)99));
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_SmallParts_HaveNoZip64Fields()
    {
        Archive read = Read(FullPackage());

        Assert.IsFalse(read.HasZip64EndRecord);
        Assert.IsTrue(read.Items.All(static item => item.Version <= 20));
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Package_Zip64Always_WritesZip64FieldsAndRecords()
    {
        Archive read = Read(FullPackage(zip64: Zip64Mode.Always));

        Assert.IsTrue(read.HasZip64EndRecord);
        Assert.IsTrue(read.Items.All(static item => item.Version == 45));
        CollectionAssert.AreEqual(s_fullOrder, read.Items.Select(static item => item.Name).ToArray());
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Package_PartOverFourGiB_UsesZip64()
    {
        // A synthetic part of 4 GiB and 16 bytes of zeros: it deflates to a few megabytes, so only the size needs Zip64.
        const long Length = (4L * 1024 * 1024 * 1024) + 16;
        var output = new MemoryStream();
        using (OperationScope scope = NewScope())
        using (var writer = new XpsPackageWriter(output, XpsVariant.MsXps, scope, CompressionLevel.Fastest))
        {
            Put(writer.BeginPage(1), PageContent(1));
            Assert.IsFalse(writer.WritePageRelationships(1, []));
            using (Stream part = writer.BeginDictionary(Dictionary))
            {
                byte[] zeros = new byte[1 << 20];
                for (long written = 0; written < Length; written += zeros.Length)
                {
                    part.Write(zeros, 0, (int)Math.Min(zeros.Length, Length - written));
                }
            }

            Put(writer.BeginFixedDocument(), Text("<FixedDocument/>"));
            Assert.IsFalse(writer.WriteFixedDocumentRelationships(documentStructure: false, []));
            Put(writer.BeginFixedDocumentSequence(), Text("<FixedDocumentSequence/>"));
            writer.WritePackageRelationships();
            writer.WriteContentTypes();
            writer.Finish();
        }

        byte[] archive = output.ToArray();
        Archive read = Read(archive);

        Item big = read.Items.Single(static item => item.Name == "Documents/1/Resources/Dictionaries/shared.dict");
        Assert.AreEqual((ulong)Length, big.Size);
        Assert.AreEqual(uint.MaxValue, big.RawSize32, "The 32-bit size field holds the Zip64 marker.");
        Assert.AreEqual(45, big.Version);
        Assert.IsLessThan(big.Size, big.CompressedSize);
        Assert.IsTrue(read.Items.Where(static item => item.Name != "Documents/1/Resources/Dictionaries/shared.dict").All(static item => item.Version <= 20), "Only the large entry needs Zip64.");
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        Assert.AreEqual(Length, zip.GetEntry("Documents/1/Resources/Dictionaries/shared.dict")!.Length);
        Assert.AreEqual(read.Items.Count, zip.Entries.Count);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void BeginPage_NotTheNextPage_Fails()
    {
        using OperationScope scope = NewScope();
        using var writer = new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, scope);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginPage(2));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.BeginPage(0));
        Put(writer.BeginPage(1), PageContent(1));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginPage(1));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginPage(3));
        Put(writer.BeginPage(2), PageContent(2));
        Assert.AreEqual(2, writer.EntryCount);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Begin_OutOfOrder_FailsBeforeAnEntryIsCreated()
    {
        using OperationScope scope = NewScope();
        using var writer = new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, scope);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginFixedDocument(), "The FixedDocument needs a page.");
        Put(writer.BeginPage(1), PageContent(1));
        Put(writer.BeginFont(FontA, obfuscated: true), [1, 2, 3]);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginImage(ImagePng, XpsImageFormat.Png), "Images come before fonts.");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginPage(2), "Pages come before fonts.");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginFixedDocumentSequence(), "The sequence follows the FixedDocument.");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginDocumentStructure());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginThumbnail(XpsImageFormat.Png));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginCoreProperties());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.WritePackageRelationships());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.WriteContentTypes());
        Assert.AreEqual(2, writer.EntryCount);
        Put(writer.BeginFont(FontB, obfuscated: true), [4]);
        Put(writer.BeginDictionary(Dictionary), [5]);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginFont(FontA, obfuscated: true), "Fonts come before dictionaries.");
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Begin_OncePart_CannotBeWrittenTwiceOrAfterALaterPart()
    {
        using OperationScope scope = NewScope();
        using var writer = new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, scope);
        Put(writer.BeginPage(1), PageContent(1));
        Put(writer.BeginFixedDocument(), Text("<FixedDocument/>"));
        Put(writer.BeginFixedDocumentSequence(), Text("<FixedDocumentSequence/>"));
        Put(writer.BeginCoreProperties(), Text("<coreProperties/>"));

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginFixedDocumentSequence());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginCoreProperties());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginDocumentStructure(), "The structure comes before the core properties.");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginThumbnail(XpsImageFormat.Jpeg), "The thumbnail comes before the core properties.");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.WriteFixedDocumentRelationships(documentStructure: false, [FontA]), "The relationships directly follow the FixedDocument.");
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void WritePageRelationships_NotDirectlyAfterThePage_Fails()
    {
        using OperationScope scope = NewScope();
        using var writer = new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, scope);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.WritePageRelationships(1, [FontA]), "There is no page yet.");
        Put(writer.BeginPage(1), PageContent(1));
        Put(writer.BeginPage(2), PageContent(2));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.WritePageRelationships(1, [FontA]), "Page 2 was written after page 1.");
        Assert.IsTrue(writer.WritePageRelationships(2, [FontA]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.WritePageRelationships(2, [FontA]), "The relationships were written already.");
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Begin_WhileAnEntryIsOpen_Fails()
    {
        using OperationScope scope = NewScope();
        using var writer = new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, scope);
        using Stream page = writer.BeginPage(1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginPage(2));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.Finish());
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Finish_WithMissingRequiredParts_Fails()
    {
        using OperationScope scope = NewScope();
        using var writer = new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, scope);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.Finish(), "No page.");
        Put(writer.BeginPage(1), PageContent(1));
        Put(writer.BeginFixedDocument(), Text("<FixedDocument/>"));
        Put(writer.BeginFixedDocumentSequence(), Text("<FixedDocumentSequence/>"));
        writer.WritePackageRelationships();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.Finish(), "No content types.");
        Assert.IsFalse(writer.IsFinished);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void BeginResource_NameOutsideItsFolderOrExtension_Fails()
    {
        using OperationScope scope = NewScope();
        using var writer = new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, scope);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.BeginImage(null!, XpsImageFormat.Png));
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.BeginImage(FontA, XpsImageFormat.Png), "A font is not in the images folder.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.BeginImage(ImageJpg, XpsImageFormat.Png), "The extension must match the format.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.BeginImage("/Documents/1/Resources/Images/.png", XpsImageFormat.Png));
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.BeginImage("/Documents/1/Resources/Images/a/b.png", XpsImageFormat.Png));
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.BeginImage("Documents/1/Resources/Images/a.png", XpsImageFormat.Png));
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.BeginFont(FontA, obfuscated: false), "The extension of a plain font is .ttf.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.BeginDictionary(ImagePng));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.BeginImage(ImagePng, (XpsImageFormat)9));
        Assert.AreEqual(0, writer.EntryCount);
    }

    [TestMethod]
    [Requirement("FR-XPS-018")]
    public void Constructor_InvalidArguments_Fail()
    {
        using OperationScope scope = NewScope();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new XpsPackageWriter(null!, XpsVariant.MsXps, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new XpsPackageWriter(new MemoryStream(), (XpsVariant)7, scope));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new XpsPackageWriter(new MemoryStream(), XpsVariant.MsXps, scope, (CompressionLevel)42));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new XpsPackageWriter(new MemoryStream([], writable: false), XpsVariant.MsXps, scope));
    }

    // A write-only stream that notes whether it was flushed and disposed.
    private sealed class TrackingStream : Stream
    {
        public bool Disposed { get; private set; }

        public bool Flushed { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()

        {

            Flushed = true;

        }

        public override int Read(byte[] buffer, int offset, int count)

        {

            throw new NotSupportedException();

        }

        public override long Seek(long offset, SeekOrigin origin)

        {

            throw new NotSupportedException();

        }

        public override void SetLength(long value)

        {

            throw new NotSupportedException();

        }

        public override void Write(byte[] buffer, int offset, int count)
        {
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
