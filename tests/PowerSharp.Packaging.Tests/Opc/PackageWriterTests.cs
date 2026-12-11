// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The save pipeline of an OPC package (T06.09.03; FR-PKG-185, FR-PKG-161, FR-PKG-191): the entry order, the omission of empty relationships
/// parts, the checks before anything is written, and the atomic path save of chapter 05 over the file the package was opened from. Saved
/// archives are read back with <see cref="ZipArchive"/> and <see cref="XDocument"/>, and every expected entry name, order and value is written
/// out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-185")]
[Requirement("FR-PKG-161")]
[Requirement("FR-PKG-191")]
public sealed class PackageWriterTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string CorePropertiesType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string CaptionType = "urn:powersharp:test:caption";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string CoreContentType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string CaptionContentType = "application/vnd.powersharp.caption+xml";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";
    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>";
    private const string CoreXml = "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>";
    private const string CaptionXml = "<caption/>";
    private const string EditedSlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld name=\"edited\"/></p:sld>";

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    // ---- Entry order ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_WithoutOrder_WritesContentTypesPackageRelationshipsThenPartsInPackageOrder()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package);

        AssertEntries(
            saved,
            "[Content_Types].xml",
            "_rels/.rels",
            "ppt/presentation.xml",
            "ppt/_rels/presentation.xml.rels",
            "ppt/slides/slide1.xml",
            "ppt/slides/_rels/slide1.xml.rels",
            "ppt/media/image1.png",
            "ppt/media/caption.xml",
            "ppt/media/_rels/caption.xml.rels",
            "docProps/core.xml");
    }

    [TestMethod]
    public void Save_WithOrder_WritesTheCallersPartsFirstEachFollowedByItsRelationshipsThenTheRestInPackageOrder()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        PartName[] order = [PartName.Parse("/docProps/core.xml"), PartName.Parse("/ppt/media/caption.xml"), PartName.Parse("/ppt/slides/slide1.xml")];

        byte[] saved = Run.Save(package, order);

        AssertEntries(
            saved,
            "[Content_Types].xml",
            "_rels/.rels",
            "docProps/core.xml",
            "ppt/media/caption.xml",
            "ppt/media/_rels/caption.xml.rels",
            "ppt/slides/slide1.xml",
            "ppt/slides/_rels/slide1.xml.rels",
            "ppt/presentation.xml",
            "ppt/_rels/presentation.xml.rels",
            "ppt/media/image1.png");
    }

    [TestMethod]
    public void Save_OrderInAnotherCase_FindsThePartsAndWritesTheirOwnNames()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package, [PartName.Parse("/PPT/MEDIA/IMAGE1.PNG")]);

        string[] names = EntryNames(saved);
        Assert.AreEqual("ppt/media/image1.png", names[2], "Part names compare without regard to ASCII case (FR-PKG-103); the part keeps its spelling.");
        Assert.AreEqual(10, names.Length);
    }

    [TestMethod]
    public void Save_AfterEdits_AddedPartsComeLastAndRenamedPartsKeepTheirPlace()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        package.RenamePart(PartName.Parse("/ppt/slides/slide1.xml"), PartName.Parse("/ppt/slides/slide7.xml"));
        package.DeletePart(PartName.Parse("/ppt/media/caption.xml"));
        OpcPart added = package.AddPart(PartName.Parse("/ppt/notes/note1.xml"), "application/vnd.powersharp.note+xml");
        _ = added.Relationships.Add(SlideType, "../slides/slide7.xml");

        byte[] saved = Run.Save(package);

        AssertEntries(
            saved,
            "[Content_Types].xml",
            "_rels/.rels",
            "ppt/presentation.xml",
            "ppt/_rels/presentation.xml.rels",
            "ppt/slides/slide7.xml",
            "ppt/slides/_rels/slide7.xml.rels",
            "ppt/media/image1.png",
            "docProps/core.xml",
            "ppt/notes/note1.xml",
            "ppt/notes/_rels/note1.xml.rels");
    }

    // ---- Relationships parts --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_PartWhoseRelationshipsWereAllRemoved_HasNoRelationshipsPart()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        RelationshipCollection caption = Part(package, "/ppt/media/caption.xml").Relationships;
        Assert.IsTrue(caption.Remove("rId1"));
        Assert.IsTrue(caption.Remove("rId2"));

        byte[] saved = Run.Save(package);

        string[] names = EntryNames(saved);
        CollectionAssert.Contains(names, "ppt/media/caption.xml");
        CollectionAssert.DoesNotContain(names, "ppt/media/_rels/caption.xml.rels");
        CollectionAssert.Contains(names, "ppt/slides/_rels/slide1.xml.rels");
    }

    [TestMethod]
    public void Save_EmptyRelationshipsPartInTheSource_IsNotWritten()
    {
        byte[] source = RawPackage(
            ("[Content_Types].xml", "<Types xmlns=\"" + ContentTypesNamespace + "\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"),
            ("_rels/.rels", "<Relationships xmlns=\"" + RelationshipsNamespace + "\"><Relationship Id=\"rId1\" Type=\"" + OfficeDocumentType + "\" Target=\"a.xml\"/></Relationships>"),
            ("a.xml", "<a/>"),
            ("_rels/a.xml.rels", "<Relationships xmlns=\"" + RelationshipsNamespace + "\"/>"));
        using var run = new Run(source);
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package);

        AssertEntries(saved, "[Content_Types].xml", "_rels/.rels", "a.xml");
    }

    [TestMethod]
    public void Save_PackageWithoutPackageRelationships_HasNoPackageRelationshipsPart()
    {
        using var package = OpcPackage.Create();
        OpcPart part = package.AddPart(PartName.Parse("/data/item.xml"), "application/xml");
        Write(part, "<item/>");

        byte[] saved = Run.Save(package);

        AssertEntries(saved, "[Content_Types].xml", "data/item.xml");
    }

    [TestMethod]
    public void Save_PackageRelationshipsAllRemoved_HasNoPackageRelationshipsPart()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        foreach (string id in new[] { "rId1", "rId2", "rId3" })
        {
            Assert.IsTrue(package.Relationships.Remove(id));
        }

        byte[] saved = Run.Save(package);

        CollectionAssert.DoesNotContain(EntryNames(saved), "_rels/.rels");
        Assert.AreEqual("[Content_Types].xml", EntryNames(saved)[0]);
    }

    [TestMethod]
    public void Save_EmptyPackage_WritesOnlyTheContentTypesWithTheTwoAlwaysPresentDefaults()
    {
        using var package = OpcPackage.Create();

        byte[] saved = Run.Save(package);

        AssertEntries(saved, "[Content_Types].xml");
        XElement types = ReadXml(saved, "[Content_Types].xml");
        Assert.AreEqual(
            "Default rels application/vnd.openxmlformats-package.relationships+xml|Default xml application/xml",
            string.Join("|", types.Elements().Select(static e => e.Name.LocalName + " " + (string?)e.Attribute("Extension") + " " + (string?)e.Attribute("ContentType"))));
    }

    // ---- Content ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_WritesTheContentTypesRelationshipsAndContentOfTheEditedPackage()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        Write(Part(package, "/ppt/slides/slide1.xml"), EditedSlideXml);
        package.DeletePart(PartName.Parse("/ppt/media/caption.xml"));
        OpcPart added = package.AddPart(PartName.Parse("/ppt/notes/note1.xml"), "application/vnd.powersharp.note+xml");
        Write(added, "<note/>");
        _ = added.Relationships.Add(SlideType, "../slides/slide1.xml");

        byte[] saved = Run.Save(package);

        Assert.AreEqual(EditedSlideXml, ReadText(saved, "ppt/slides/slide1.xml"));
        Assert.AreEqual(PresentationXml, ReadText(saved, "ppt/presentation.xml"));
        Assert.AreEqual(CoreXml, ReadText(saved, "docProps/core.xml"));
        Assert.AreEqual("<note/>", ReadText(saved, "ppt/notes/note1.xml"));
        CollectionAssert.AreEqual(s_png, ReadBytes(saved, "ppt/media/image1.png"));

        XElement types = ReadXml(saved, "[Content_Types].xml");
        Assert.AreEqual(
            "Default png image/png|Default rels application/vnd.openxmlformats-package.relationships+xml|Default xml application/xml"
                + "|Override /docProps/core.xml " + CoreContentType
                + "|Override /ppt/notes/note1.xml application/vnd.powersharp.note+xml"
                + "|Override /ppt/presentation.xml " + PresentationContentType
                + "|Override /ppt/slides/slide1.xml " + SlideContentType,
            string.Join("|", types.Elements().Select(static e => e.Name.LocalName + " " + ((string?)e.Attribute("Extension") ?? (string?)e.Attribute("PartName")) + " " + (string?)e.Attribute("ContentType"))),
            "The deleted part has no Override any more and the added part has one.");

        Assert.AreEqual(
            "rId1 " + SlideType + " ../slides/slide1.xml",
            string.Join("|", ReadXml(saved, "ppt/notes/_rels/note1.xml.rels").Elements().Select(Describe)));
        Assert.AreEqual(
            "rId1 " + ImageType + " ../media/image1.png|rId2 " + ImageType + " /ppt/media/image1.png|rId3 " + HyperlinkType + " https://example.com/ External",
            string.Join("|", ReadXml(saved, "ppt/slides/_rels/slide1.xml.rels").Elements().Select(Describe)),
            "Relationships are written in collection order with their targets as read (FR-PKG-160).");
        Assert.AreEqual(
            "rId1 " + OfficeDocumentType + " ppt/presentation.xml|rId2 " + CorePropertiesType + " docProps/core.xml|rId3 " + ImageType + " ppt/media/image1.png",
            string.Join("|", ReadXml(saved, "_rels/.rels").Elements().Select(Describe)));
    }

    [TestMethod]
    public void Save_TwiceWithTheSameOptions_WritesTheSameBytes()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        Write(Part(package, "/ppt/slides/slide1.xml"), EditedSlideXml);
        PartName[] order = [PartName.Parse("/ppt/slides/slide1.xml")];

        byte[] first = Run.Save(package, order);
        byte[] second = Run.Save(package, order);

        CollectionAssert.AreEqual(first, second);
        Assert.IsTrue(package.IsModified, "Saving does not change the package.");
    }

    [TestMethod]
    public void Save_PassesTheOptionsToTheZipWriter()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        byte[] saved = Run.Save(package, options: new PackageWriteOptions { CompressionLevel = 0, EntryTimestamp = new DateTime(2020, 6, 15, 10, 30, 0) });

        using var archive = new ZipArchive(new MemoryStream(saved), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            Assert.AreEqual(entry.Length, entry.CompressedLength, entry.FullName + " is stored at level 0.");
            Assert.AreEqual(new DateTime(2020, 6, 15, 10, 30, 0), entry.LastWriteTime.DateTime, entry.FullName);
        }
    }

    // ---- Checks before writing -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_BadPartOrder_FailsBeforeWritingAnything()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        var slide = PartName.Parse("/ppt/slides/slide1.xml");
        PartName[][] orders =
        [
            [PartName.Parse("/ppt/slides/slide2.xml")],
            [slide, PartName.Parse("/PPT/slides/SLIDE1.xml")],
            [default],
            [PartName.Parse("/ppt/slides/_rels/slide1.xml.rels")],
        ];

        foreach (PartName[] order in orders)
        {
            using var output = new MemoryStream();
            ArgumentException exception = Assert.Throws<ArgumentException>(() => package.Save(output, new PackageWriteOptions(), order, run.Scope));
            Assert.AreEqual("partOrder", exception.ParamName, exception.Message);
            Assert.AreEqual(0, output.Length, "Nothing was written.");
        }
    }

    [TestMethod]
    public void Save_InvalidOptionsOrOutput_FailBeforeWritingAnything()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        using var output = new MemoryStream();

        ArgumentException level = Assert.Throws<ArgumentException>(() => package.Save(output, new PackageWriteOptions { CompressionLevel = 10 }, null, run.Scope));
        Assert.AreEqual("CompressionLevel", level.ParamName);
        ArgumentException readOnly = Assert.Throws<ArgumentException>(() => package.Save(new MemoryStream([], writable: false), new PackageWriteOptions(), null, run.Scope));
        Assert.AreEqual("output", readOnly.ParamName);
        ArgumentException source = Assert.Throws<ArgumentException>(() => package.Save(run.Source, new PackageWriteOptions(), null, run.Scope));
        Assert.AreEqual("output", source.ParamName, "Saving into the stream the package reads from would destroy it.");
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Save_AfterTheOpeningOperationEnded_FailsBeforeWriting()
    {
        byte[] deck = Deck().Build();
        using var source = new MemoryStream(deck, writable: false);
        var opening = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, opening);
        opening.Dispose();
        using var saving = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();

        _ = Assert.Throws<ObjectDisposedException>(() => package.Save(output, new PackageWriteOptions(), null, saving));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Save_DisposedPackage_Fails()
    {
        using var run = new Run(Deck().Build());
        OpcPackage package = run.Open();
        package.Dispose();

        _ = Assert.Throws<ObjectDisposedException>(() => package.Save(new MemoryStream(), new PackageWriteOptions(), null, run.Scope));
    }

    // ---- Saving to a path: the atomic path save of chapter 05 around the stream save (FR-PKG-191) ------------------------------------------

    [TestMethod]
    public void AtomicPathSave_OverTheOpenedFile_KeepsTheSourceReadableUntilReplaced()
    {
        using var temp = new TestTempDirectory();
        byte[] original = Deck().Build();
        string path = temp.WriteAllBytes("deck.pptx", original);
        using OperationScope scope = NewScope(temp);
        var observations = new List<bool>();
        using var source = new ObservedStream(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        Write(Part(package, "/ppt/slides/slide1.xml"), EditedSlideXml);
        source.AfterRead = () =>
        {
            if (source.ReadsFile && Directory.GetFiles(temp.Path).Length > 1)
            {
                // The package has just read an unchanged part from the target while the temporary file is being written: the target still
                // holds the original bytes and is readable.
                observations.Add(File.ReadAllBytes(path).AsSpan().SequenceEqual(original));

                // Windows cannot replace a file that is open, even with FileShare.Delete, so the view lets go of the file now and serves the
                // same bytes from memory for the rest of the save.
                source.SwitchTo(original);
            }
        };

        SaveAtomically(package, path, null, scope);

        source.AfterRead = null;
        Assert.AreEqual(1, observations.Count, "An unchanged part was read from the target while the new file was being written.");
        Assert.IsTrue(observations[0], "The target was unchanged until it was replaced.");
        Assert.AreEqual("deck.pptx", string.Join("|", Directory.GetFiles(temp.Path).Select(static file => Path.GetFileName(file))), "No temporary file is left.");

        byte[] saved = File.ReadAllBytes(path);
        Assert.AreEqual(EditedSlideXml, ReadText(saved, "ppt/slides/slide1.xml"));
        Assert.AreEqual(PresentationXml, ReadText(saved, "ppt/presentation.xml"));
        CollectionAssert.AreEqual(s_png, ReadBytes(saved, "ppt/media/image1.png"));
        Assert.AreEqual(CoreXml, ReadAll(Part(package, "/docProps/core.xml")), "The package still reads the content it was opened from.");
    }

    [TestMethod]
    public void AtomicPathSave_CancelledWhileWriting_LeavesTheTargetUnchangedAndNoTemporaryFile()
    {
        using var temp = new TestTempDirectory();
        byte[] original = Deck().Build();
        string path = temp.WriteAllBytes("deck.pptx", original);
        using var cancellation = new CancellationTokenSource();
        using OperationScope scope = NewScope(temp, cancellation.Token);
        using var source = new ObservedStream(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        Write(Part(package, "/ppt/slides/slide1.xml"), EditedSlideXml);
        source.AfterRead = () =>
        {
            if (Directory.GetFiles(temp.Path).Length > 1)
            {
                cancellation.Cancel();
            }
        };

        _ = Assert.Throws<OperationCanceledException>(() => SaveAtomically(package, path, null, scope));

        Assert.IsTrue(cancellation.IsCancellationRequested, "The save was cancelled while it wrote the temporary file.");
        CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
        Assert.AreEqual("deck.pptx", string.Join("|", Directory.GetFiles(temp.Path).Select(static file => Path.GetFileName(file))));
    }

    [TestMethod]
    public void AtomicPathSave_BadPartOrder_LeavesNoFile()
    {
        using var temp = new TestTempDirectory();
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        string path = temp.GetPath("out.pptx");

        _ = Assert.Throws<ArgumentException>(() => SaveAtomically(package, path, [PartName.Parse("/missing.xml")], run.Scope));

        Assert.AreEqual(0, Directory.GetFiles(temp.Path).Length);
    }

    [TestMethod]
    public void AtomicPathSave_NewFile_HoldsTheSameBytesAsTheStreamSave()
    {
        using var temp = new TestTempDirectory();
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        string path = temp.GetPath("out.pptx");

        SaveAtomically(package, path, null, run.Scope);

        CollectionAssert.AreEqual(Run.Save(package), File.ReadAllBytes(path));
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------------------------------

    private static OpcBuilder Deck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml", id: "rId1");
        builder.AddPackageRelationship(CorePropertiesType, "docProps/core.xml", id: "rId2");
        builder.AddPackageRelationship(ImageType, "ppt/media/image1.png", id: "rId3");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        presentation.AddRelationship(SlideType, "slides/slide1.xml", id: "rId1");
        presentation.AddRelationship(ImageType, "media/image1.png", id: "rId2");
        var slide = new BuilderPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        slide.AddRelationship(ImageType, "../media/image1.png", id: "rId1");
        slide.AddRelationship(ImageType, "/ppt/media/image1.png", id: "rId2");
        slide.AddRelationship(HyperlinkType, "https://example.com/", OpcTargetMode.External, id: "rId3");
        var caption = new BuilderPart("/ppt/media/caption.xml", CaptionContentType, CaptionXml);
        caption.AddRelationship(ImageType, "image1.png", id: "rId1");
        caption.AddRelationship(CaptionType, "caption.xml", id: "rId2");
        builder.AddPart(presentation);
        builder.AddPart(slide);
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", s_png) { Registration = OpcContentTypeRegistration.Default });
        builder.AddPart(caption);
        builder.AddPart("/docProps/core.xml", CoreContentType, CoreXml);
        return builder;
    }

    // A package written directly with ZipArchive, entry by entry, for structures that the builder does not make.
    private static byte[] RawPackage(params (string Name, string Text)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in entries)
            {
                using Stream stream = archive.CreateEntry(name).Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return buffer.ToArray();
    }

    // What a format writer does to save to a file (FR-PKG-191, spec 05 section 6.8): the package layer itself never opens a path (FR-PKG-036).
    private static void SaveAtomically(OpcPackage package, string path, IReadOnlyList<PartName>? order, OperationScope scope)
    {
        AtomicFileWriter.Write(scope, path, stream => package.Save(stream, new PackageWriteOptions(), order, scope));
    }

    private static OperationScope NewScope(TestTempDirectory temp, CancellationToken cancellation = default)
    {
        return new OperationScope(
            ResourceLimits.Server,
            new DiagnosticsReporter(new CollectingDiagnosticsSink()),
            temporaryDirectory: temp.Path,
            cancellation: cancellation);
    }

    private static OpcPart Part(OpcPackage package, string name)
    {
        return package.GetPart(PartName.Parse(name)) ?? throw new AssertFailedException("The package has no part " + name + ".");
    }

    private static void Write(OpcPart part, string text)
    {
        using Stream stream = part.OpenWrite();
        stream.Write(Encoding.UTF8.GetBytes(text));
    }

    private static string ReadAll(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string[] EntryNames(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static e => e.FullName)];
    }

    private static void AssertEntries(byte[] archive, params string[] expected)
    {
        Assert.AreEqual(string.Join("\n", expected), string.Join("\n", EntryNames(archive)));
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
        string text = (string?)relationship.Attribute("Id") + " " + (string?)relationship.Attribute("Type") + " " + (string?)relationship.Attribute("Target");
        return relationship.Attribute("TargetMode") is { } mode ? text + " " + mode.Value : text;
    }

    private sealed class Run : IDisposable
    {
        public Run(byte[] package)
        {
            Source = new MemoryStream(package, writable: false);
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        }

        public MemoryStream Source { get; }

        public OperationScope Scope { get; }

        public OpcPackage Open()
        {
            return OpcPackage.Open(Source, PackageReadOptions.Default, Scope);
        }

        // Each save is an operation of its own (its progress is one Writing phase); the package keeps reading in the operation it was opened in.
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

    /// <summary>
    /// A read-only view of a stream that calls a delegate after every read, so a test can look at the file system during a save, and that can
    /// let go of its file and go on with the same bytes from memory.
    /// </summary>
    private sealed class ObservedStream(Stream inner) : Stream
    {
        private Stream _inner = inner;

        public Action? AfterRead { get; set; }

        public bool ReadsFile => _inner is FileStream;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public void SwitchTo(byte[] copy)
        {
            long position = _inner.Position;
            _inner.Dispose();
            _inner = new MemoryStream(copy, writable: false) { Position = position };
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = _inner.Read(buffer, offset, count);
            AfterRead?.Invoke();
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = _inner.Read(buffer);
            AfterRead?.Invoke();
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
