// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;
using ZipBuilder = PowerSharp.Testing.Builders.ZipBuilder;
using ZipDeflateMode = PowerSharp.Testing.Builders.ZipDeflateMode;
using ZipEntrySpec = PowerSharp.Testing.Builders.ZipEntrySpec;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The verbatim copy of unchanged parts when a package is saved (T06.09.04; FR-PKG-186, FR-PKG-067). The compressed bytes, methods, CRC-32
/// values and sizes of the entries are read from the archives with a small ZIP parser of this file, not through the code under test, and
/// compared before and after the save. The source packages use stored entries, Deflate entries made of stored blocks (which no encoder of the
/// library writes for compressible content) and Deflate entries of the runtime's zlib, so that an entry that was compressed again cannot
/// be mistaken for one that was copied.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-186")]
[Requirement("FR-PKG-067")]
public sealed class VerbatimSaveTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string CorePropertiesType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string CoreContentType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    private static readonly string[] s_partItems =
    [
        "ppt/presentation.xml",
        "ppt/slides/slide1.xml",
        "ppt/slides/slide2.xml",
        "ppt/media/image1.png",
        "docProps/core.xml",
    ];

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    // ---- Unchanged parts are copied ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_UnchangedParts_KeepCompressedBytesMethodCrcAndSizes()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package);

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        Assert.AreEqual((ushort)8, before["ppt/slides/slide1.xml"].Method, "The source holds Deflate entries made of stored blocks.");
        Assert.IsTrue(before["ppt/slides/slide1.xml"].CompressedSize > before["ppt/slides/slide1.xml"].UncompressedSize, "Stored blocks are larger than their data, so no encoder of the library would write them.");
        Assert.AreEqual((ushort)0, before["ppt/presentation.xml"].Method, "The source holds stored entries of compressible text.");
        foreach (string item in s_partItems)
        {
            AssertSameEntry(before[item], after[item]);
        }

        Assert.AreEqual(Text("ppt/slides/slide1.xml"), ReadText(saved, "ppt/slides/slide1.xml"));
        Assert.AreEqual(Text("ppt/slides/slide2.xml"), ReadText(saved, "ppt/slides/slide2.xml"));
        Assert.AreEqual(Text("ppt/presentation.xml"), ReadText(saved, "ppt/presentation.xml"));
        CollectionAssert.AreEqual(s_png, ReadBytes(saved, "ppt/media/image1.png"));
    }

    [TestMethod]
    public void Save_UnchangedParts_AreCopiedInTheCallersOrderWithTheirRelationshipsPartsStillRewritten()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package, [PartName.Parse("/docProps/core.xml"), PartName.Parse("/ppt/slides/slide2.xml")]);

        Assert.AreEqual(
            "[Content_Types].xml|_rels/.rels|docProps/core.xml|ppt/slides/slide2.xml|ppt/presentation.xml|ppt/_rels/presentation.xml.rels|ppt/slides/slide1.xml|ppt/slides/_rels/slide1.xml.rels|ppt/media/image1.png",
            string.Join("|", ReadArchive(saved).Keys));
        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        foreach (string item in s_partItems)
        {
            AssertSameEntry(before[item], after[item]);
        }
    }

    [TestMethod]
    public void Save_Twice_WritesTheSameBytes()
    {
        using var run = new Run(Deck());
        using OpcPackage package = run.Open();

        CollectionAssert.AreEqual(Run.Save(package), Run.Save(package));
    }

    [TestMethod]
    public void Save_AfterReadingTheParts_StillCopiesThemVerbatim()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();
        foreach (OpcPart part in package.Parts)
        {
            using Stream stream = part.OpenRead();
            stream.CopyTo(Stream.Null);
        }

        byte[] saved = Run.Save(package);

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        foreach (string item in s_partItems)
        {
            AssertSameEntry(before[item], after[item]);
        }
    }

    [TestMethod]
    public void Save_VerbatimCopy_ReopensWithTheSamePartsAndContent()
    {
        using var run = new Run(Deck());
        using OpcPackage package = run.Open();
        byte[] saved = Run.Save(package);

        using var again = new Run(saved);
        using OpcPackage reopened = again.Open();

        Assert.AreEqual(
            string.Join("|", package.Parts.Select(static p => p.Name.Value + " " + p.ContentType)),
            string.Join("|", reopened.Parts.Select(static p => p.Name.Value + " " + p.ContentType)));
        foreach (OpcPart part in package.Parts)
        {
            CollectionAssert.AreEqual(ReadAll(part), ReadAll(reopened.GetPart(part.Name)!), part.Name.Value);
        }

        Assert.AreEqual(0, again.Sink.Diagnostics.Count, "The copied entries are well-formed, and none is reported on reading them again.");
    }

    // ---- Forced recompression --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_ForceRecompress_CompressesEveryPartAgain()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package, options: new PackageWriteOptions { ForceRecompress = true });

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        Assert.AreEqual((ushort)8, after["ppt/presentation.xml"].Method, "A stored entry of compressible text is compressed.");
        Assert.IsTrue(after["ppt/presentation.xml"].CompressedSize < after["ppt/presentation.xml"].UncompressedSize);
        Assert.AreEqual((ushort)8, after["ppt/slides/slide1.xml"].Method);
        Assert.IsTrue(after["ppt/slides/slide1.xml"].CompressedSize < before["ppt/slides/slide1.xml"].CompressedSize, "Stored blocks were replaced by a real Deflate stream.");
        CollectionAssert.AreNotEqual(before["ppt/slides/slide1.xml"].Data, after["ppt/slides/slide1.xml"].Data);
        foreach (string item in s_partItems)
        {
            Assert.AreEqual(before[item].Crc32, after[item].Crc32, item + " has the same content.");
            Assert.AreEqual(before[item].UncompressedSize, after[item].UncompressedSize, item);
        }

        Assert.AreEqual(Text("ppt/slides/slide1.xml"), ReadText(saved, "ppt/slides/slide1.xml"));
        Assert.AreEqual(Text("ppt/presentation.xml"), ReadText(saved, "ppt/presentation.xml"));
    }

    [TestMethod]
    public void Save_ForceRecompressWithVerbatimOn_WinsOverVerbatim()
    {
        using var run = new Run(Deck());
        using OpcPackage package = run.Open();

        byte[] forced = Run.Save(package, options: new PackageWriteOptions { CopyUnchangedPartsVerbatim = true, ForceRecompress = true });
        byte[] verbatim = Run.Save(package);

        CollectionAssert.AreNotEqual(verbatim, forced);
        Assert.AreEqual((ushort)8, ReadArchive(forced)["ppt/presentation.xml"].Method);
    }

    [TestMethod]
    public void Save_CopyUnchangedPartsVerbatimOff_WritesTheSameBytesAsForceRecompress()
    {
        using var run = new Run(Deck());
        using OpcPackage package = run.Open();

        byte[] off = Run.Save(package, options: new PackageWriteOptions { CopyUnchangedPartsVerbatim = false });
        byte[] forced = Run.Save(package, options: new PackageWriteOptions { ForceRecompress = true });

        CollectionAssert.AreEqual(forced, off);
    }

    // ---- Changed parts are compressed again ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_PartWithNewContent_IsCompressedAgainAndTheOthersAreCopied()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();
        string edited = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld name=\"edited\"/><!--" + new string('a', 700) + "--></p:sld>";
        using (Stream stream = Part(package, "/ppt/slides/slide1.xml").OpenWrite())
        {
            stream.Write(Encoding.UTF8.GetBytes(edited));
        }

        byte[] saved = Run.Save(package);

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        Assert.AreEqual(edited, ReadText(saved, "ppt/slides/slide1.xml"));
        AssertCompressedAgain(after["ppt/slides/slide1.xml"]);
        AssertOthersCopied(before, after, "ppt/slides/slide1.xml");
    }

    [TestMethod]
    public void Save_PartWithNewContentType_IsCompressedAgainAndTheOthersAreCopied()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();
        Part(package, "/docProps/core.xml").ContentType = "application/vnd.powersharp.core+xml";

        byte[] saved = Run.Save(package);

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        Assert.AreEqual(Text("docProps/core.xml"), ReadText(saved, "docProps/core.xml"));
        AssertCompressedAgain(after["docProps/core.xml"]);
        AssertOthersCopied(before, after, "docProps/core.xml");
    }

    [TestMethod]
    public void Save_PartWithNewRelationship_IsCompressedAgainAndTheOthersAreCopied()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();
        _ = Part(package, "/ppt/presentation.xml").Relationships.Add(ImageType, "media/image1.png");

        byte[] saved = Run.Save(package);

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        Assert.AreEqual(Text("ppt/presentation.xml"), ReadText(saved, "ppt/presentation.xml"));
        AssertCompressedAgain(after["ppt/presentation.xml"]);
        AssertOthersCopied(before, after, "ppt/presentation.xml");
        Assert.AreEqual(3, ReadXml(saved, "ppt/_rels/presentation.xml.rels").Elements().Count(), "The new relationship is written.");
    }

    [TestMethod]
    public void Save_RenamedPart_IsCompressedAgainUnderItsNewNameAndTheOthersAreCopied()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();
        package.RenamePart(PartName.Parse("/docProps/core.xml"), PartName.Parse("/docProps/core2.xml"));

        byte[] saved = Run.Save(package);

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        Assert.IsFalse(after.ContainsKey("docProps/core.xml"));
        Assert.AreEqual(Text("docProps/core.xml"), ReadText(saved, "docProps/core2.xml"));
        AssertCompressedAgain(after["docProps/core2.xml"]);
        AssertOthersCopied(before, after, "docProps/core.xml", "docProps/core2.xml");
    }

    [TestMethod]
    public void Save_AddedPart_IsCompressed()
    {
        using var run = new Run(Deck());
        using OpcPackage package = run.Open();
        OpcPart added = package.AddPart(PartName.Parse("/ppt/notes/note1.xml"), "application/vnd.powersharp.note+xml");
        using (Stream stream = added.OpenWrite())
        {
            stream.Write(Encoding.UTF8.GetBytes("<note>" + new string('n', 600) + "</note>"));
        }

        byte[] saved = Run.Save(package);

        AssertCompressedAgain(ReadArchive(saved)["ppt/notes/note1.xml"]);
    }

    // ---- Relationships parts and interleaved parts are not copied --------------------------------------------------------------------------

    [TestMethod]
    public void Save_RelationshipsParts_AreWrittenFromTheModelNotCopied()
    {
        string packageRels = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<!-- from the source -->\r\n<Relationships xmlns=\"" + RelationshipsNamespace + "\">\r\n  <Relationship Id=\"rId1\" Type=\"" + OfficeDocumentType + "\" Target=\"a.xml\"/>\r\n</Relationships>";
        string partRels = "<Relationships xmlns=\"" + RelationshipsNamespace + "\"><!-- of a --><Relationship Id=\"rId5\" Type=\"" + ImageType + "\" Target=\"b.png\"/></Relationships>";
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(archive, "[Content_Types].xml", "<Types xmlns=\"" + ContentTypesNamespace + "\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"png\" ContentType=\"image/png\"/></Types>");
            AddEntry(archive, "_rels/.rels", packageRels);
            AddEntry(archive, "a.xml", "<a>" + new string('a', 400) + "</a>");
            AddEntry(archive, "_rels/a.xml.rels", partRels);
            AddEntry(archive, "b.png", s_png);
        }

        byte[] source = buffer.ToArray();
        using var run = new Run(source);
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package);

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        AssertSameEntry(before["a.xml"], after["a.xml"]);
        CollectionAssert.AreNotEqual(before["_rels/.rels"].Data, after["_rels/.rels"].Data, "The relationships of the package are written from the model.");
        CollectionAssert.AreNotEqual(before["_rels/a.xml.rels"].Data, after["_rels/a.xml.rels"].Data);
        Assert.IsFalse(ReadText(saved, "_rels/.rels").Contains("<!--", StringComparison.Ordinal));
        Assert.IsFalse(ReadText(saved, "_rels/a.xml.rels").Contains("<!--", StringComparison.Ordinal));
        Assert.AreEqual("rId1 " + OfficeDocumentType + " a.xml", string.Join("|", ReadXml(saved, "_rels/.rels").Elements().Select(Describe)));
        Assert.AreEqual("rId5 " + ImageType + " b.png", string.Join("|", ReadXml(saved, "_rels/a.xml.rels").Elements().Select(Describe)));
    }

    [TestMethod]
    public void Save_InterleavedPart_IsWrittenAsOneEntryThatIsCompressed()
    {
        string first = "<big>" + new string('x', 1500);
        string last = new string('y', 1500) + "</big>";
        byte[] source = new ZipBuilder()
            .Add("[Content_Types].xml", Encoding.UTF8.GetBytes("<Types xmlns=\"" + ContentTypesNamespace + "\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"))
            .Add("_rels/.rels", Encoding.UTF8.GetBytes("<Relationships xmlns=\"" + RelationshipsNamespace + "\"><Relationship Id=\"rId1\" Type=\"" + OfficeDocumentType + "\" Target=\"data/big.xml\"/></Relationships>"))
            .Add("data/big.xml/[0].piece", Encoding.UTF8.GetBytes(first))
            .Add("data/big.xml/[1].last.piece", Encoding.UTF8.GetBytes(last))
            .Build();
        using var run = new Run(source);
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package);

        Dictionary<string, RawEntry> after = ReadArchive(saved);
        Assert.AreEqual("[Content_Types].xml|_rels/.rels|data/big.xml", string.Join("|", after.Keys), "The pieces are not written; the part is one entry (FR-PKG-189).");
        Assert.AreEqual(first + last, ReadText(saved, "data/big.xml"));
        AssertCompressedAgain(after["data/big.xml"]);
    }

    // ---- Write modes and Zip64 -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_StreamingMode_CopiesUnchangedPartsWithoutADataDescriptor()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();
        using (Stream stream = Part(package, "/ppt/slides/slide1.xml").OpenWrite())
        {
            stream.Write(Encoding.UTF8.GetBytes("<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>"));
        }

        byte[] saved = Run.Save(package, options: new PackageWriteOptions { WriteMode = ZipWriteMode.Streaming });

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        foreach (string item in s_partItems.Where(static i => i != "ppt/slides/slide1.xml"))
        {
            AssertSameEntry(before[item], after[item]);
            Assert.AreEqual(0, after[item].LocalFlags & 0x0008, item + " has its CRC-32 and sizes in the local header.");
        }

        Assert.AreEqual(0x0008, after["ppt/slides/slide1.xml"].LocalFlags & 0x0008, "An entry that is compressed again in streaming mode has a data descriptor.");
        Assert.AreEqual("<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>", ReadText(saved, "ppt/slides/slide1.xml"));
        Assert.AreEqual(Text("ppt/slides/slide2.xml"), ReadText(saved, "ppt/slides/slide2.xml"));
    }

    [TestMethod]
    public void Save_ZipAlways_CopiesUnchangedPartsWithZip64FieldsAndTheirBytes()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package, options: new PackageWriteOptions { Zip64 = Zip64Mode.Always });

        Dictionary<string, RawEntry> before = ReadArchive(source);
        Dictionary<string, RawEntry> after = ReadArchive(saved);
        foreach (string item in s_partItems)
        {
            AssertSameEntry(before[item], after[item]);
            Assert.IsTrue(after[item].HasZip64Extra, item + " carries Zip64 fields as every entry does with Zip64Mode.Always.");
        }

        Assert.AreEqual(Text("ppt/slides/slide1.xml"), ReadText(saved, "ppt/slides/slide1.xml"));
    }

    [TestMethod]
    public void Save_ZipNever_CopiesUnchangedPartsThatNeedNoZip64()
    {
        byte[] source = Deck();
        using var run = new Run(source);
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package, options: new PackageWriteOptions { Zip64 = Zip64Mode.Never });

        Assert.IsFalse(ReadArchive(saved)["ppt/slides/slide1.xml"].HasZip64Extra);
        AssertSameEntry(ReadArchive(source)["ppt/slides/slide1.xml"], ReadArchive(saved)["ppt/slides/slide1.xml"]);
    }

    // ---- Damaged sources -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_UnchangedPartWithAWrongCrc_FailsWithPs0606InsteadOfCopyingTheWrongValue()
    {
        byte[] source = Deck(configure: entry =>
        {
            if (Encoding.UTF8.GetString(entry.NameBytes) == "ppt/slides/slide2.xml")
            {
                entry.Crc32 = 0xDEADBEEF;
            }
        });
        using var run = new Run(source);
        using OpcPackage package = run.Open();
        using var output = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => package.Save(output, new PackageWriteOptions(), null, scope));

        Assert.AreEqual("PS0606", exception.Code.Value);
    }

    [TestMethod]
    public void Save_SourceNoLongerReadable_FailsBeforeWritingAnything()
    {
        byte[] deck = Deck();
        using var source = new MemoryStream(deck, writable: false);
        var opening = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, opening);
        opening.Dispose();
        using var saving = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();

        _ = Assert.Throws<ObjectDisposedException>(() => package.Save(output, new PackageWriteOptions(), null, saving));

        Assert.AreEqual(0, output.Length);
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------------------------------

    private static string Text(string item)
    {
        return item switch
        {
            "ppt/presentation.xml" => "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><!--" + new string('p', 700) + "--></p:presentation>",
            "ppt/slides/slide1.xml" => "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><!--" + new string('1', 700) + "--></p:sld>",
            "ppt/slides/slide2.xml" => "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><!--" + new string('2', 700) + "--></p:sld>",
            "docProps/core.xml" => "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"><!--" + new string('c', 700) + "--></cp:coreProperties>",
            _ => throw new ArgumentOutOfRangeException(nameof(item), item, null),
        };
    }

    // A deck of five parts: stored entries of compressible text, a Deflate entry made of stored blocks, a Deflate entry of the runtime's zlib and
    // a stored PNG.
    private static byte[] Deck(Action<ZipEntrySpec>? configure = null)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml", id: "rId1");
        builder.AddPackageRelationship(CorePropertiesType, "docProps/core.xml", id: "rId2");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, Text("ppt/presentation.xml"));
        presentation.AddRelationship(SlideType, "slides/slide1.xml", id: "rId1");
        presentation.AddRelationship(SlideType, "slides/slide2.xml", id: "rId2");
        var slide1 = new BuilderPart("/ppt/slides/slide1.xml", SlideContentType, Text("ppt/slides/slide1.xml"));
        slide1.AddRelationship(ImageType, "../media/image1.png", id: "rId1");
        builder.AddPart(presentation);
        builder.AddPart(slide1);
        builder.AddPart("/ppt/slides/slide2.xml", SlideContentType, Text("ppt/slides/slide2.xml"));
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", s_png) { Registration = OpcContentTypeRegistration.Default });
        builder.AddPart("/docProps/core.xml", CoreContentType, Text("docProps/core.xml"));
        builder.ConfigureEntry = entry =>
        {
            switch (Encoding.UTF8.GetString(entry.NameBytes))
            {
                case "ppt/slides/slide1.xml":
                    entry.Method = ZipEntrySpec.MethodDeflate;
                    entry.DeflateMode = ZipDeflateMode.StoredBlocks;
                    break;
                case "ppt/slides/slide2.xml":
                    entry.Method = ZipEntrySpec.MethodDeflate;
                    entry.DeflateMode = ZipDeflateMode.Compressed;
                    break;
            }

            configure?.Invoke(entry);
        };
        return builder.Build();
    }

    private static void AddEntry(ZipArchive archive, string name, string text)
    {
        AddEntry(archive, name, Encoding.UTF8.GetBytes(text));
    }

    private static void AddEntry(ZipArchive archive, string name, byte[] data)
    {
        using Stream stream = archive.CreateEntry(name, CompressionLevel.SmallestSize).Open();
        stream.Write(data);
    }

    private static void AssertSameEntry(RawEntry expected, RawEntry actual)
    {
        Assert.AreEqual(expected.Method, actual.Method, expected.Name + " method");
        Assert.AreEqual(expected.Crc32, actual.Crc32, expected.Name + " CRC-32");
        Assert.AreEqual(expected.CompressedSize, actual.CompressedSize, expected.Name + " compressed size");
        Assert.AreEqual(expected.UncompressedSize, actual.UncompressedSize, expected.Name + " uncompressed size");
        CollectionAssert.AreEqual(expected.Data, actual.Data, expected.Name + " compressed bytes");
    }

    // A part that was compressed again: text that repeats one letter 600 times or more is stored by no source and compresses well.
    private static void AssertCompressedAgain(RawEntry entry)
    {
        Assert.AreEqual((ushort)8, entry.Method, entry.Name + " is Deflate");
        Assert.IsTrue(entry.CompressedSize < entry.UncompressedSize / 4, entry.Name + " is compressed, not stored or wrapped in stored blocks");
    }

    private static void AssertOthersCopied(Dictionary<string, RawEntry> before, Dictionary<string, RawEntry> after, params string[] except)
    {
        foreach (string item in s_partItems.Except(except))
        {
            AssertSameEntry(before[item], after[item]);
        }
    }

    private static OpcPart Part(OpcPackage package, string name)
    {
        return package.GetPart(PartName.Parse(name)) ?? throw new AssertFailedException("The package has no part " + name + ".");
    }

    private static byte[] ReadAll(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static byte[] ReadBytes(byte[] archive, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        ZipArchiveEntry entry = zip.GetEntry(name) ?? throw new AssertFailedException("The archive has no entry " + name + ".");
        using Stream stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string ReadText(byte[] archive, string name)
    {
        return Encoding.UTF8.GetString(ReadBytes(archive, name));
    }

    private static XElement ReadXml(byte[] archive, string name)
    {
        using var stream = new MemoryStream(ReadBytes(archive, name));
        return XDocument.Load(stream).Root!;
    }

    private static string Describe(XElement relationship)
    {
        return (string?)relationship.Attribute("Id") + " " + (string?)relationship.Attribute("Type") + " " + (string?)relationship.Attribute("Target");
    }

    // ---- A ZIP parser of the test: the entries of an archive in central directory order, with their raw compressed bytes -----------------------

    private sealed record RawEntry(string Name, ushort Method, ushort LocalFlags, uint Crc32, long CompressedSize, long UncompressedSize, bool HasZip64Extra, byte[] Data);

    private static Dictionary<string, RawEntry> ReadArchive(byte[] zip)
    {
        int end = zip.Length - 22;
        while (end >= 0 && BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end)) != 0x06054B50)
        {
            end--;
        }

        Assert.IsTrue(end >= 0, "The archive has an end record.");
        long count = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(end + 10));
        long directory = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end + 16));
        if (count == 0xFFFF || directory == 0xFFFFFFFF)
        {
            int locator = end - 20;
            Assert.AreEqual(0x07064B50u, BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(locator)), "A Zip64 end record locator.");
            int record = (int)BinaryPrimitives.ReadUInt64LittleEndian(zip.AsSpan(locator + 8));
            count = (long)BinaryPrimitives.ReadUInt64LittleEndian(zip.AsSpan(record + 32));
            directory = (long)BinaryPrimitives.ReadUInt64LittleEndian(zip.AsSpan(record + 48));
        }

        var entries = new Dictionary<string, RawEntry>();
        int position = (int)directory;
        for (long i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> header = zip.AsSpan(position);
            Assert.AreEqual(0x02014B50u, BinaryPrimitives.ReadUInt32LittleEndian(header), "A central directory header.");
            ushort method = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
            uint crc = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
            long compressed = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
            long uncompressed = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            long offset = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
            string name = Encoding.UTF8.GetString(header.Slice(46, nameLength));
            bool zip64 = false;
            ReadOnlySpan<byte> extra = header.Slice(46 + nameLength, extraLength);
            while (extra.Length >= 4)
            {
                ushort id = BinaryPrimitives.ReadUInt16LittleEndian(extra);
                int size = BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]);
                if (id == 1)
                {
                    zip64 = true;
                    ReadOnlySpan<byte> field = extra.Slice(4, size);
                    int at = 0;
                    if (uncompressed == 0xFFFFFFFF)
                    {
                        uncompressed = (long)BinaryPrimitives.ReadUInt64LittleEndian(field[at..]);
                        at += 8;
                    }

                    if (compressed == 0xFFFFFFFF)
                    {
                        compressed = (long)BinaryPrimitives.ReadUInt64LittleEndian(field[at..]);
                        at += 8;
                    }

                    if (offset == 0xFFFFFFFF)
                    {
                        offset = (long)BinaryPrimitives.ReadUInt64LittleEndian(field[at..]);
                    }
                }

                extra = extra[(4 + size)..];
            }

            ReadOnlySpan<byte> local = zip.AsSpan((int)offset);
            Assert.AreEqual(0x04034B50u, BinaryPrimitives.ReadUInt32LittleEndian(local), "A local header for " + name);
            ushort localFlags = BinaryPrimitives.ReadUInt16LittleEndian(local[6..]);
            int dataStart = (int)offset + 30 + BinaryPrimitives.ReadUInt16LittleEndian(local[26..]) + BinaryPrimitives.ReadUInt16LittleEndian(local[28..]);
            entries.Add(name, new RawEntry(name, method, localFlags, crc, compressed, uncompressed, zip64, zip.AsSpan(dataStart, (int)compressed).ToArray()));
            position += 46 + nameLength + extraLength + commentLength;
        }

        return entries;
    }

    private sealed class Run : IDisposable
    {
        public Run(byte[] package)
        {
            Source = new MemoryStream(package, writable: false);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public MemoryStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Open()
        {
            return OpcPackage.Open(Source, PackageReadOptions.Default, Scope);
        }

        public static byte[] Save(OpcPackage package, IReadOnlyList<PartName>? order = null, PackageWriteOptions? options = null)
        {
            using var output = new MemoryStream();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
            package.Save(output, options ?? new PackageWriteOptions(), order, scope);
            return output.ToArray();
        }

        public void Dispose()
        {
            Scope.Dispose();
            Source.Dispose();
        }
    }
}
