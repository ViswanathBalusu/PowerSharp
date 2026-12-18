// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// End-to-end tests that <c>Zip64</c>, <c>Compression</c> and <c>ZipTimestamp</c> of <see cref="PptxSaveOptions"/> reach the ZIP writer of chapter 06
/// unchanged and show in the bytes of the archive (T21.09.04; spec 21 FR-PPTX-225, FR-PPTX-066, FR-PKG-055, FR-PKG-058). The archives are inspected
/// with a small parser of the ZIP records in this file, written from APPNOTE 4.3 (the record layouts and signatures) and 4.5.3 (the Zip64 extra
/// field), and with <see cref="ZipArchive"/> of the framework; the DOS dates and times and the sizes are worked out by hand, never read from the
/// code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-225")]
[Requirement("FR-PPTX-066")]
public sealed class ZipOptionsTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";
    private const string Image1 = "/ppt/media/image1.png";

    private const ushort MethodStored = 0;
    private const ushort MethodDeflate = 8;

    // Signatures of APPNOTE 4.3.
    private const uint EndSignature = 0x06054B50;
    private const uint Zip64EndSignature = 0x06064B50;
    private const uint Zip64LocatorSignature = 0x07064B50;
    private const uint CentralSignature = 0x02014B50;
    private const uint LocalSignature = 0x04034B50;

    // A PNG signature and bytes that a deflater would shrink: the hint (image/png) stores them at every level but 0, where everything is stored.
    private static readonly byte[] s_image = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[3000]];

    // ---- Zip64 ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Zip64Always_WritesTheZip64EndRecordTheLocatorAndTheFieldsOfEveryEntry()
    {
        byte[] bytes = WriteModelDeck(new PptxSaveOptions { Zip64 = Zip64Mode.Always });

        var layout = ZipLayout.Parse(bytes);

        Assert.IsTrue(layout.HasZip64EndRecord, "The Zip64 end of central directory record is written.");
        Assert.IsTrue(layout.HasZip64Locator, "The Zip64 locator is written.");
        Assert.HasCount(DeckEntryCount, layout.Central);
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        foreach (CentralEntry entry in layout.Central)
        {
            ZipArchiveEntry expected = archive.GetEntry(entry.Name)!;
            Assert.IsTrue(entry.HasZip64Extra, entry.Name + " carries a Zip64 extra field in the central directory.");
            Assert.IsTrue(entry.LocalHasZip64Extra, entry.Name + " carries a Zip64 extra field in its local header.");
            Assert.AreEqual(expected.Length, entry.Zip64UncompressedSize, entry.Name + " uncompressed size");
            Assert.AreEqual(expected.CompressedLength, entry.Zip64CompressedSize, entry.Name + " compressed size");
        }
    }

    [TestMethod]
    [DataRow(Zip64Mode.IfNecessary)]
    [DataRow(Zip64Mode.Never)]
    public void SmallArchive_WithIfNecessaryOrNever_HasNoZip64Record(Zip64Mode mode)
    {
        byte[] bytes = WriteModelDeck(new PptxSaveOptions { Zip64 = mode });

        var layout = ZipLayout.Parse(bytes);

        Assert.IsFalse(layout.HasZip64EndRecord);
        Assert.IsFalse(layout.HasZip64Locator);
        Assert.HasCount(DeckEntryCount, layout.Central);
        Assert.IsFalse(layout.Central.Any(static e => e.HasZip64Extra || e.LocalHasZip64Extra));
    }

    [TestMethod]
    public void TheDefaultOptions_UseZip64OnlyWhereNecessary()
    {
        byte[] bytes = WriteModelDeck(new PptxSaveOptions());

        Assert.IsFalse(ZipLayout.Parse(bytes).HasZip64EndRecord);
    }

    [TestMethod]
    public void Zip64Always_ArchiveIsReadableAndHoldsTheContent()
    {
        byte[] bytes = WriteModelDeck(new PptxSaveOptions { Zip64 = Zip64Mode.Always });

        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.HasCount(DeckEntryCount, archive.Entries);
        CollectionAssert.AreEqual(s_image, ReadBytes(archive, "ppt/media/image1.png"));
        Assert.AreEqual(ModelContent.Xml(Slide1), Encoding.UTF8.GetString(ReadBytes(archive, "ppt/slides/slide1.xml")));
    }

    [TestMethod]
    public void Zip64_IsPassedToTheZipWriterUnchanged_TheArchiveEqualsOneMadeWithTheZipOptionsDirectly()
    {
        foreach (Zip64Mode mode in new[] { Zip64Mode.Never, Zip64Mode.IfNecessary, Zip64Mode.Always })
        {
            byte[] viaPptx = WriteModelDeck(new PptxSaveOptions { Zip64 = mode });
            byte[] direct = WriteModelDeckWith(new ZipWriteOptions { Zip64 = mode, EntryTimestamp = ZipWriteOptions.MinEntryTimestamp });

            CollectionAssert.AreEqual(direct, viaPptx, mode.ToString());
        }
    }

    [TestMethod]
    public void Zip64Always_ThroughTheSettingsOfASave_WritesTheRecordsToAStreamAndToAFile()
    {
        using var presentation = Presentation.Create();
        var options = new SaveOptions { Pptx = new PptxSaveOptions { Zip64 = Zip64Mode.Always } };
        var settings = PptxSaveSettings.Create(presentation, options);
        var plan = PartPlan.Build(null, ModelDeck(), PackageRelationships());
        using var directory = new TestTempDirectory();
        string target = directory.GetPath("deck.pptx");

        using var output = new MemoryStream();
        using (OperationScope scope = PptxWriter.CreateScope(options))
        {
            PptxWriter.WritePackage(output, plan, new ModelContent(), null, settings, scope);
        }

        using (OperationScope scope = PptxWriter.CreateScope(options))
        {
            PptxWriter.SavePackage(target, plan, new ModelContent(), null, settings, scope);
        }

        Assert.IsTrue(ZipLayout.Parse(output.ToArray()).HasZip64EndRecord);
        byte[] file = File.ReadAllBytes(target);
        Assert.IsTrue(ZipLayout.Parse(file).HasZip64EndRecord);
        CollectionAssert.AreEqual(output.ToArray(), file, "The stream and the file hold the same archive.");
    }

    [TestMethod]
    public void Zip64Always_AlsoReachesTheEntriesThatAreCopiedFromTheSource()
    {
        using var loaded = new Loaded();
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();

        PptxWriteResult result = PptxWriter.Write(
            output,
            loaded.PlanWithChangedSlide2(),
            new SlideContent(),
            loaded.RawSource,
            PptxWriter.CreateZipOptions(new PptxSaveOptions { Zip64 = Zip64Mode.Always }),
            scope);

        Assert.IsGreaterThan(0, result.CopiedEntries, "The test needs copied entries.");
        var layout = ZipLayout.Parse(output.ToArray());
        Assert.IsTrue(layout.HasZip64EndRecord);
        Assert.HasCount(result.Entries, layout.Central);
        Assert.IsTrue(layout.Central.All(static e => e.HasZip64Extra), "Copied and written entries alike carry Zip64 fields.");
    }

    // ---- compression ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NoCompression_StoresEveryEntryAndTheSizesAreEqual()
    {
        byte[] bytes = WriteModelDeck(new PptxSaveOptions { Compression = CompressionLevel.NoCompression });

        var layout = ZipLayout.Parse(bytes);

        Assert.HasCount(DeckEntryCount, layout.Central);
        foreach (CentralEntry entry in layout.Central)
        {
            Assert.AreEqual(MethodStored, entry.Method, entry.Name);
            Assert.AreEqual(entry.UncompressedSize32, entry.CompressedSize32, entry.Name);
            Assert.AreEqual(MethodStored, entry.LocalMethod, entry.Name + " (local header)");
        }
    }

    [TestMethod]
    [DataRow(CompressionLevel.Optimal)]
    [DataRow(CompressionLevel.Fastest)]
    [DataRow(CompressionLevel.SmallestSize)]
    public void CompressingLevels_DeflateTheXmlPartsAndStoreThePng(CompressionLevel level)
    {
        byte[] bytes = WriteModelDeck(new PptxSaveOptions { Compression = level });

        var layout = ZipLayout.Parse(bytes);

        Assert.HasCount(DeckEntryCount, layout.Central);
        foreach (CentralEntry entry in layout.Central)
        {
            ushort expected = entry.Name.EndsWith(".png", StringComparison.Ordinal) ? MethodStored : MethodDeflate;
            Assert.AreEqual(expected, entry.Method, entry.Name);
            Assert.AreEqual(expected, entry.LocalMethod, entry.Name + " (local header)");
        }
    }

    [TestMethod]
    public void TheLevels_AreObservableInTheCompressedSizeOfTheXmlParts()
    {
        long stored = XmlCompressedSize(WriteModelDeck(new PptxSaveOptions { Compression = CompressionLevel.NoCompression }));
        long fastest = XmlCompressedSize(WriteModelDeck(new PptxSaveOptions { Compression = CompressionLevel.Fastest }));
        long optimal = XmlCompressedSize(WriteModelDeck(new PptxSaveOptions { Compression = CompressionLevel.Optimal }));
        long smallest = XmlCompressedSize(WriteModelDeck(new PptxSaveOptions { Compression = CompressionLevel.SmallestSize }));

        Assert.IsGreaterThan(fastest, stored, "Stored is larger than deflated at level 1.");
        Assert.IsGreaterThanOrEqualTo(optimal, fastest, "Level 1 compresses no better than level 6.");
        Assert.IsGreaterThanOrEqualTo(smallest, optimal, "Level 6 compresses no better than level 9.");
        Assert.IsGreaterThan(smallest, fastest, "Levels 1 and 9 differ on this content.");
    }

    [TestMethod]
    [DataRow(CompressionLevel.Optimal, 6)]
    [DataRow(CompressionLevel.Fastest, 1)]
    [DataRow(CompressionLevel.SmallestSize, 9)]
    [DataRow(CompressionLevel.NoCompression, 0)]
    public void Compression_IsPassedToTheZipWriterUnchanged_TheArchiveEqualsOneMadeWithTheZlibLevelDirectly(CompressionLevel level, int zlibLevel)
    {
        byte[] viaPptx = WriteModelDeck(new PptxSaveOptions { Compression = level });
        byte[] direct = WriteModelDeckWith(new ZipWriteOptions { CompressionLevel = zlibLevel, EntryTimestamp = ZipWriteOptions.MinEntryTimestamp });

        CollectionAssert.AreEqual(direct, viaPptx);
    }

    [TestMethod]
    public void EveryLevel_ProducesAnArchiveThatReadsBackToTheSameContent()
    {
        foreach (CompressionLevel level in Enum.GetValues<CompressionLevel>())
        {
            byte[] bytes = WriteModelDeck(new PptxSaveOptions { Compression = level });

            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            Assert.AreEqual(ModelContent.Xml(Master), Encoding.UTF8.GetString(ReadBytes(archive, "ppt/slideMasters/slideMaster1.xml")), level.ToString());
            CollectionAssert.AreEqual(s_image, ReadBytes(archive, "ppt/media/image1.png"), level.ToString());
        }
    }

    [TestMethod]
    public void Compression_AppliesToTheEntriesThatAreWritten_NotToTheOnesThatAreCopied()
    {
        using var loaded = new Loaded();
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();

        PptxWriteResult result = PptxWriter.Write(
            output,
            loaded.PlanWithChangedSlide2(),
            new SlideContent(),
            loaded.RawSource,
            PptxWriter.CreateZipOptions(new PptxSaveOptions { Compression = CompressionLevel.NoCompression }),
            scope);

        Assert.AreEqual(12, result.CopiedEntries);
        var layout = ZipLayout.Parse(output.ToArray());
        Assert.AreEqual(MethodDeflate, layout.Central.Single(static e => e.Name == "ppt/slides/slide1.xml").Method, "A copied entry keeps the method of the source (FR-PPTX-067).");
        Assert.AreEqual(MethodStored, layout.Central.Single(static e => e.Name == "ppt/slides/slide2.xml").Method, "A written entry follows Compression.");
    }

    // ---- timestamps -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheDefaultTimestamp_IsTheDosEpochOnEveryEntry()
    {
        byte[] bytes = WriteModelDeck(new PptxSaveOptions());

        var layout = ZipLayout.Parse(bytes);

        // 1980-01-01 00:00:00: date (0 << 9) | (1 << 5) | 1 = 0x0021, time 0x0000 (APPNOTE 4.4.6).
        Assert.HasCount(DeckEntryCount, layout.Central);
        foreach (CentralEntry entry in layout.Central)
        {
            Assert.AreEqual((ushort)0x0021, entry.Date, entry.Name);
            Assert.AreEqual((ushort)0x0000, entry.Time, entry.Name);
            Assert.AreEqual((ushort)0x0021, entry.LocalDate, entry.Name + " (local header)");
            Assert.AreEqual((ushort)0x0000, entry.LocalTime, entry.Name + " (local header)");
        }
    }

    [TestMethod]
    public void AnOddSecondOfTheTimestamp_IsRoundedDownOnEveryEntryCentralAndLocal()
    {
        // 2020-05-06 07:08:09.75: date (40 << 9) | (5 << 5) | 6 = 0x50A6; time (7 << 11) | (8 << 5) | (8 / 2) = 0x3904, the odd second and the fraction dropped.
        var timestamp = new DateTime(2020, 5, 6, 7, 8, 9, 750);
        byte[] bytes = WriteModelDeck(new PptxSaveOptions { ZipTimestamp = timestamp });

        var layout = ZipLayout.Parse(bytes);

        Assert.HasCount(DeckEntryCount, layout.Central);
        foreach (CentralEntry entry in layout.Central)
        {
            Assert.AreEqual((ushort)0x50A6, entry.Date, entry.Name);
            Assert.AreEqual((ushort)0x3904, entry.Time, entry.Name);
            Assert.AreEqual((ushort)0x50A6, entry.LocalDate, entry.Name + " (local header)");
            Assert.AreEqual((ushort)0x3904, entry.LocalTime, entry.Name + " (local header)");
        }
    }

    [TestMethod]
    public void TheLastInstantOfTheDosRange_IsWritten()
    {
        // 2107-12-31 23:59:58: date (127 << 9) | (12 << 5) | 31 = 0xFF9F; time (23 << 11) | (59 << 5) | 29 = 0xBF7D.
        byte[] bytes = WriteModelDeck(new PptxSaveOptions { ZipTimestamp = new DateTime(2107, 12, 31, 23, 59, 58) });

        var layout = ZipLayout.Parse(bytes);

        Assert.IsTrue(layout.Central.All(static e => e.Date == 0xFF9F && e.Time == 0xBF7D));
    }

    [TestMethod]
    public void TheTimestamp_AlsoReachesTheEntriesThatAreCopiedFromTheSource()
    {
        using var loaded = new Loaded();
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();

        PptxWriter.Write(
            output,
            loaded.PlanWithChangedSlide2(),
            new SlideContent(),
            loaded.RawSource,
            PptxWriter.CreateZipOptions(new PptxSaveOptions { ZipTimestamp = new DateTime(2020, 5, 6, 7, 8, 8) }),
            scope);

        var layout = ZipLayout.Parse(output.ToArray());
        Assert.HasCount(14, layout.Central);
        foreach (CentralEntry entry in layout.Central)
        {
            Assert.AreEqual((ushort)0x50A6, entry.Date, entry.Name);
            Assert.AreEqual((ushort)0x3904, entry.Time, entry.Name);
            Assert.AreEqual((ushort)0x50A6, entry.LocalDate, entry.Name + " (local header)");
            Assert.AreEqual((ushort)0x3904, entry.LocalTime, entry.Name + " (local header)");
        }
    }

    [TestMethod]
    [DataRow(1979, 12, 31)]
    [DataRow(2108, 1, 1)]
    public void ATimestampOutsideTheDosRange_IsRejectedBeforeAnythingIsWritten(int year, int month, int day)
    {
        var options = new SaveOptions { Pptx = new PptxSaveOptions { ZipTimestamp = new DateTime(year, month, day) } };
        using var presentation = Presentation.Create();

        ArgumentException ofSettings = Assert.ThrowsExactly<ArgumentException>(() => PptxSaveSettings.Create(presentation, options));
        Assert.AreEqual("Pptx", ofSettings.ParamName, "SaveOptions names the composed member.");
        StringAssert.Contains(ofSettings.Message, "ZipTimestamp", StringComparison.Ordinal);
        Assert.AreEqual("ZipTimestamp", Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.CreateZipOptions(options.Pptx)).ParamName);
    }

    [TestMethod]
    public void InvalidZipEnumerations_AreRejectedByTheOptionsNamingTheMember()
    {
        Assert.AreEqual("Zip64", Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.CreateZipOptions(new PptxSaveOptions { Zip64 = (Zip64Mode)9 })).ParamName);
        Assert.AreEqual("Compression", Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.CreateZipOptions(new PptxSaveOptions { Compression = (CompressionLevel)9 })).ParamName);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------

    // Content types, package relationships, four XML parts (the main part, the master, the layout and the slide) with a relationships part each, and one image:
    // 2 + 4 + 4 + 1 entries.
    private static int DeckEntryCount => 11;

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
    }

    private static byte[] WriteModelDeck(PptxSaveOptions pptx)
    {
        return WriteModelDeckWith(PptxWriter.CreateZipOptions(pptx));
    }

    private static byte[] WriteModelDeckWith(ZipWriteOptions zip)
    {
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();
        PptxWriter.Write(output, PartPlan.Build(null, ModelDeck(), PackageRelationships()), new ModelContent(), null, zip, scope);
        return output.ToArray();
    }

    private static long XmlCompressedSize(byte[] archive)
    {
        return ZipLayout.Parse(archive).Central.Where(static e => e.Name.EndsWith(".xml", StringComparison.Ordinal)).Sum(static e => (long)e.CompressedSize32);
    }

    private static byte[] ReadBytes(ZipArchive archive, string name)
    {
        using Stream stream = archive.GetEntry(name)!.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static ImmutableArray<Relationship> PackageRelationships()
    {
        return [R("rId1", "officeDocument", Main)];
    }

    private static Relationship R(string id, string type, string target)
    {
        return new Relationship(id, Odr + type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(target) };
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind);
    }

    // A master with one layout and one slide with an image, none of them loaded.
    private static List<PartPlanEntry> ModelDeck()
    {
        return
        [
            Entry(Main, Pml + "presentation.main+xml", PartKind.Presentation, R("rId1", "slideMaster", Master), R("rId2", "slide", Slide1)),
            Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, R("rId1", "slideLayout", Layout)),
            Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, R("rId1", "slideMaster", Master)),
            Entry(Slide1, Pml + "slide+xml", PartKind.Slide, R("rId1", "slideLayout", Layout), R("rId2", "image", Image1)),
            Entry(Image1, "image/png", PartKind.Image),
        ];
    }

    /// <summary>The content of the model: some 12 KB of repetitive text per XML part, so that the level shows in the size, and one PNG blob.</summary>
    private sealed class ModelContent : IPptxPartContent
    {
        public static string Xml(string name)
        {
            var text = new StringBuilder("<p:part name=\"" + name + "\">");
            uint state = 4242;
            for (int i = 0; i < 2000; i++)
            {
                state = unchecked((state * 1103515245) + 12345);
                text.Append("word").Append((state >> 16) % 40).Append(' ');
            }

            return text.Append("</p:part>").ToString();
        }

        public void WritePart(PartPlanEntry entry, Stream output)
        {
            output.Write(Encoding.UTF8.GetBytes(Xml(entry.Name.Value)));
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            return new ArrayBlob(s_image);
        }
    }

    // Only slide 2 is written from the model, with a marker.
    private sealed class SlideContent : IPptxPartContent
    {
        public void WritePart(PartPlanEntry entry, Stream output)
        {
            output.Write(Encoding.UTF8.GetBytes("<rewritten/>"));
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            throw new InvalidOperationException("No blob is written in these tests.");
        }
    }

    private sealed class ArrayBlob(byte[] data) : IBlobSource
    {
        public long Length => data.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(data, writable: false);
        }
    }

    /// <summary>One entry of the central directory, with the fields of its local header, as the records of APPNOTE 4.3.7 and 4.3.12 hold them.</summary>
    private sealed record CentralEntry(
        string Name,
        ushort Method,
        ushort Time,
        ushort Date,
        uint CompressedSize32,
        uint UncompressedSize32,
        bool HasZip64Extra,
        long Zip64UncompressedSize,
        long Zip64CompressedSize,
        ushort LocalMethod,
        ushort LocalTime,
        ushort LocalDate,
        bool LocalHasZip64Extra);

    /// <summary>The records of an archive without a comment that the tests look at.</summary>
    private sealed record ZipLayout(bool HasZip64EndRecord, bool HasZip64Locator, List<CentralEntry> Central)
    {
        public static ZipLayout Parse(byte[] zip)
        {
            int end = zip.Length - 22;
            Assert.AreEqual(EndSignature, BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end)), "The archive ends with the end record and no comment.");

            long count = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(end + 10));
            long directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end + 16));
            bool hasLocator = end >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end - 20)) == Zip64LocatorSignature;
            bool hasRecord = false;
            if (hasLocator)
            {
                long recordOffset = BinaryPrimitives.ReadInt64LittleEndian(zip.AsSpan(end - 20 + 8));
                hasRecord = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan((int)recordOffset)) == Zip64EndSignature;
                Assert.IsTrue(hasRecord, "The locator points at the Zip64 end record.");
                count = BinaryPrimitives.ReadInt64LittleEndian(zip.AsSpan((int)recordOffset + 32));
                directoryOffset = BinaryPrimitives.ReadInt64LittleEndian(zip.AsSpan((int)recordOffset + 48));
            }

            var entries = new List<CentralEntry>();
            int position = (int)directoryOffset;
            for (long i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> header = zip.AsSpan(position);
                Assert.AreEqual(CentralSignature, BinaryPrimitives.ReadUInt32LittleEndian(header));
                ushort method = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
                ushort time = BinaryPrimitives.ReadUInt16LittleEndian(header[12..]);
                ushort date = BinaryPrimitives.ReadUInt16LittleEndian(header[14..]);
                uint compressed = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
                uint uncompressed = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
                int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
                int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
                int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
                long localOffset = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
                string name = Encoding.UTF8.GetString(header.Slice(46, nameLength));
                ReadOnlySpan<byte> extra = header.Slice(46 + nameLength, extraLength);

                bool hasExtra = TryFindZip64(extra, out ReadOnlySpan<byte> payload);
                long zip64Uncompressed = -1;
                long zip64Compressed = -1;
                int used = 0;
                if (hasExtra)
                {
                    // APPNOTE 4.5.3: the fields appear in this order and only where the 32-bit field holds 0xFFFFFFFF.
                    if (uncompressed == uint.MaxValue)
                    {
                        zip64Uncompressed = BinaryPrimitives.ReadInt64LittleEndian(payload[used..]);
                        used += 8;
                    }

                    if (compressed == uint.MaxValue)
                    {
                        zip64Compressed = BinaryPrimitives.ReadInt64LittleEndian(payload[used..]);
                        used += 8;
                    }

                    if (localOffset == uint.MaxValue)
                    {
                        localOffset = BinaryPrimitives.ReadInt64LittleEndian(payload[used..]);
                    }
                }

                ReadOnlySpan<byte> local = zip.AsSpan((int)localOffset);
                Assert.AreEqual(LocalSignature, BinaryPrimitives.ReadUInt32LittleEndian(local), name + " local header");
                int localName = BinaryPrimitives.ReadUInt16LittleEndian(local[26..]);
                int localExtra = BinaryPrimitives.ReadUInt16LittleEndian(local[28..]);
                bool localHasZip64 = TryFindZip64(local.Slice(30 + localName, localExtra), out _);

                entries.Add(new CentralEntry(
                    name,
                    method,
                    time,
                    date,
                    compressed,
                    uncompressed,
                    hasExtra,
                    zip64Uncompressed,
                    zip64Compressed,
                    BinaryPrimitives.ReadUInt16LittleEndian(local[8..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(local[10..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(local[12..]),
                    localHasZip64));
                position += 46 + nameLength + extraLength + commentLength;
            }

            return new ZipLayout(hasRecord, hasLocator, entries);
        }

        private static bool TryFindZip64(ReadOnlySpan<byte> extra, out ReadOnlySpan<byte> payload)
        {
            payload = default;
            while (extra.Length >= 4)
            {
                ushort id = BinaryPrimitives.ReadUInt16LittleEndian(extra);
                int length = BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]);
                if (id == 0x0001)
                {
                    payload = extra.Slice(4, length);
                    return true;
                }

                extra = extra[(4 + length)..];
            }

            return false;
        }
    }

    /// <summary>A source package read through the part graph (for the plan) and through the ZIP reader (for the raw entries), over one archive.</summary>
    private sealed class Loaded : IDisposable
    {
        private readonly MemoryStream _packageStream;
        private readonly MemoryStream _rawStream;
        private readonly OperationScope _scope;
        private readonly OpcPackage _package;
        private readonly ZipPackageReader _reader;
        private readonly SourcePartTracker _tracker;

        public Loaded()
        {
            byte[] bytes = SourceDeck().Build();
            _packageStream = new MemoryStream(bytes);
            _rawStream = new MemoryStream(bytes);
            _scope = NewScope();
            _package = OpcPackage.Open(_packageStream, PackageReadOptions.Default, _scope);
            _reader = ZipPackageReader.Open(_rawStream, _scope);
            _tracker = SourcePartTracker.RegisterGraph(PartGraph.Build(_package, _scope));
            RawSource = new ZipRawEntrySource(_reader);
        }

        public IRawEntrySource RawSource { get; }

        // Every loaded part back under its own name, with slide 2 marked as changed by its writer.
        public PartPlan PlanWithChangedSlide2()
        {
            var parts = new List<PartPlanEntry>();
            foreach (SourcePart part in _tracker.Parts.Where(static p => p.IsReachable))
            {
                PartKind kind = PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row) ? row.Kind : PartKind.Unknown;
                var planned = new PlannedPart(part.Name, part.ContentType, part.Relationships) { Source = part.Name, ContentChanged = part.Name == PartName.Parse(Slide2) };
                parts.Add(new PartPlanEntry(planned, kind));
            }

            return PartPlan.Build(_tracker, parts, _tracker.PackageRelationships);
        }

        public void Dispose()
        {
            _tracker.Dispose();
            _reader.Dispose();
            _package.Dispose();
            _scope.Dispose();
            _rawStream.Dispose();
            _packageStream.Dispose();
        }

        // Two slides, XML entries deflated, the image stored: the source's methods differ from what NoCompression writes.
        private static OpcBuilder SourceDeck()
        {
            var builder = new OpcBuilder
            {
                ConfigureEntry = static spec =>
                {
                    if (!Encoding.UTF8.GetString(spec.NameBytes).EndsWith(".png", StringComparison.Ordinal))
                    {
                        spec.Method = ZipEntrySpec.MethodDeflate;
                    }
                },
            };
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            builder.AddPart(new BuilderPart(Main, Pml + "presentation.main+xml", "<x name=\"" + Main + "\"/>")
                .AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml")
                .AddRelationship(Odr + "slide", "slides/slide1.xml")
                .AddRelationship(Odr + "slide", "slides/slide2.xml"));
            builder.AddPart(new BuilderPart(Master, Pml + "slideMaster+xml", "<x name=\"" + Master + "\"/>").AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"));
            builder.AddPart(new BuilderPart(Layout, Pml + "slideLayout+xml", "<x name=\"" + Layout + "\"/>").AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml"));
            builder.AddPart(new BuilderPart(Slide1, Pml + "slide+xml", "<x name=\"" + Slide1 + "\"/>")
                .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
                .AddRelationship(Odr + "image", "../media/image1.png"));
            builder.AddPart(new BuilderPart(Slide2, Pml + "slide+xml", "<x name=\"" + Slide2 + "\"/>")
                .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
                .AddRelationship(Odr + "image", "../media/image2.png"));
            builder.AddPart(new BuilderPart(Image1, "image/png", s_image) { Registration = OpcContentTypeRegistration.Default });
            builder.AddPart(new BuilderPart("/ppt/media/image2.png", "image/png", s_image) { Registration = OpcContentTypeRegistration.Default });
            return builder;
        }
    }
}
