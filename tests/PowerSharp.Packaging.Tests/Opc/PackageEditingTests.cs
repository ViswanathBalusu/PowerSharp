// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// Editing an OPC package (T06.09.02, FR-PKG-181, FR-PKG-182, FR-PKG-183, FR-PKG-187): adding, deleting and renaming parts keeps the content types,
/// the relationships parts and the targets that point to a renamed part consistent; <c>OpenWrite</c> replaces content through the blob store; and
/// <c>IsModified</c> tells what changed. Packages are built with the independent <see cref="OpcBuilder"/>, and every expected target, name and
/// content type is written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-181")]
[Requirement("FR-PKG-182")]
[Requirement("FR-PKG-187")]
public sealed class PackageEditingTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string CorePropertiesType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string PreviewType = "urn:powersharp:test:preview";
    private const string CaptionType = "urn:powersharp:test:caption";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string CoreContentType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string CaptionContentType = "application/vnd.powersharp.caption+xml";

    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";
    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>";
    private const string CoreXml = "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>";
    private const string CaptionXml = "<caption/>";

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    // ---- RenamePart ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RenamePart_RewritesRelativeTargetsFromEverySourceFolder()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart image = Part(package, "/ppt/media/image1.png");

        package.RenamePart(PartName.Parse("/ppt/media/image1.png"), PartName.Parse("/ppt/pictures/photo.png"));

        // The package root, /ppt, /ppt/slides and /ppt/media each refer to the image; each gets the shortest relative reference from its folder.
        Assert.AreEqual("ppt/pictures/photo.png", package.Relationships.GetById("rId3")!.Target);
        Assert.AreEqual("pictures/photo.png", Part(package, "/ppt/presentation.xml").Relationships.GetById("rId2")!.Target);
        RelationshipCollection slide = Part(package, "/ppt/slides/slide1.xml").Relationships;
        Assert.AreEqual("../pictures/photo.png", slide.GetById("rId1")!.Target);
        Assert.AreEqual("../pictures/photo.png", slide.GetById("rId2")!.Target, "An absolute target is rewritten as a relative one.");
        Relationship caption = Part(package, "/ppt/media/caption.xml").Relationships.GetById("rId1")!;
        Assert.AreEqual("../pictures/photo.png#anchor", caption.Target, "The fragment is kept.");
        Assert.AreEqual("anchor", caption.Fragment);

        foreach (Relationship relationship in new[] { package.Relationships.GetById("rId3")!, slide.GetById("rId1")!, caption })
        {
            Assert.AreEqual("/ppt/pictures/photo.png", relationship.ResolvedTarget!.Value.Value);
        }

        Assert.AreEqual("slides/slide1.xml", Part(package, "/ppt/presentation.xml").Relationships.GetById("rId1")!.Target, "Other targets keep their text.");
        Assert.AreEqual("https://example.com/", slide.GetById("rId3")!.Target);
        Assert.AreSame(image, package.GetPart(PartName.Parse("/ppt/pictures/photo.png")));
        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/media/image1.png")));
        Assert.AreEqual("/ppt/pictures/photo.png", image.Name.Value);
        CollectionAssert.AreEqual(s_png, ReadAll(image), "The content is unchanged.");
    }

    [TestMethod]
    public void RenamePart_KeepsOrderMovesTheOverrideAndMarksWhatChanged()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        package.RenamePart(PartName.Parse("/ppt/slides/slide1.xml"), PartName.Parse("/ppt/slides/slide9.xml"));

        Assert.AreEqual(
            "/ppt/presentation.xml|/ppt/slides/slide9.xml|/ppt/media/image1.png|/ppt/media/caption.xml|/docProps/core.xml",
            string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.IsFalse(package.ContentTypes.Overrides.ContainsKey(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(SlideContentType, package.ContentTypes.Overrides[PartName.Parse("/ppt/slides/slide9.xml")]);
        Assert.AreEqual(SlideContentType, Part(package, "/ppt/slides/slide9.xml").ContentType);
        Assert.AreEqual("image/png", package.ContentTypes.GetContentType(PartName.Parse("/ppt/media/image1.png")), "The default still covers the image.");

        Assert.IsTrue(Part(package, "/ppt/slides/slide9.xml").IsModified);
        Assert.IsTrue(Part(package, "/ppt/presentation.xml").IsModified, "Its relationship to the slide was rewritten.");
        Assert.AreEqual("slides/slide9.xml", Part(package, "/ppt/presentation.xml").Relationships.GetById("rId1")!.Target);
        Assert.IsFalse(Part(package, "/docProps/core.xml").IsModified);
        Assert.IsFalse(Part(package, "/ppt/media/image1.png").IsModified);
        Assert.IsTrue(package.IsModified);
    }

    [TestMethod]
    public void RenamePart_IntoAnotherFolder_MovesTheRelationshipsOfThePart()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart slide = Part(package, "/ppt/slides/slide1.xml");
        RelationshipCollection relationships = slide.Relationships;

        package.RenamePart(slide.Name, PartName.Parse("/ppt/deck/slides/s1.xml"));

        Assert.AreSame(relationships, slide.Relationships, "The collection moves with the part.");
        Assert.AreEqual("/ppt/deck/slides/s1.xml", relationships.Source!.Value.Value);
        Assert.AreEqual("../../media/image1.png", relationships.GetById("rId1")!.Target, "From the new folder the old text would denote another part.");
        Assert.AreEqual("/ppt/media/image1.png", relationships.GetById("rId1")!.ResolvedTarget!.Value.Value);
        Assert.AreEqual("/ppt/media/image1.png", relationships.GetById("rId2")!.Target, "An absolute target still denotes its part and is kept.");
        Assert.AreEqual("https://example.com/", relationships.GetById("rId3")!.Target);
        Assert.AreEqual(TargetMode.External, relationships.GetById("rId3")!.TargetMode);
        Assert.AreEqual("deck/slides/s1.xml", Part(package, "/ppt/presentation.xml").Relationships.GetById("rId1")!.Target);
    }

    [TestMethod]
    public void RenamePart_RelationshipToItself_FollowsThePart()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        package.RenamePart(PartName.Parse("/ppt/media/caption.xml"), PartName.Parse("/ppt/notes/caption2.xml"));

        RelationshipCollection relationships = Part(package, "/ppt/notes/caption2.xml").Relationships;
        Assert.AreEqual("caption2.xml#top", relationships.GetById("rId2")!.Target);
        Assert.AreEqual("/ppt/notes/caption2.xml", relationships.GetById("rId2")!.ResolvedTarget!.Value.Value);
        Assert.AreEqual("../media/image1.png#anchor", relationships.GetById("rId1")!.Target);
        Assert.AreEqual(CaptionContentType, package.ContentTypes.Overrides[PartName.Parse("/ppt/notes/caption2.xml")]);
    }

    [TestMethod]
    public void RenamePart_ToAnotherSpelling_ChangesTheNameAndTheTargets()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        package.RenamePart(PartName.Parse("/ppt/media/image1.png"), PartName.Parse("/ppt/media/IMAGE1.png"));

        Assert.AreEqual("/ppt/media/IMAGE1.png", Part(package, "/ppt/media/image1.png").Name.Value);
        Assert.AreEqual("../media/IMAGE1.png", Part(package, "/ppt/slides/slide1.xml").Relationships.GetById("rId1")!.Target);
        Assert.AreEqual(5, package.Parts.Count);
    }

    [TestMethod]
    public void RenamePart_InvalidTarget_IsRejectedAndChangesNothing()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        var slide = PartName.Parse("/ppt/slides/slide1.xml");

        AssertRejected(() => package.RenamePart(slide, PartName.Parse("/PPT/presentation.XML")), "to");
        AssertRejected(() => package.RenamePart(slide, PartName.Parse("/ppt/slides/_rels/slide1.xml.rels")), "to");
        AssertRejected(() => package.RenamePart(slide, PartName.Parse("/ppt/media")), "to");
        AssertRejected(() => package.RenamePart(slide, PartName.Parse("/docProps/core.xml/slide.xml")), "to");
        AssertRejected(() => package.RenamePart(PartName.Parse("/ppt/slides/slide2.xml"), PartName.Parse("/ppt/slides/slide3.xml")), "from");
        AssertRejected(() => package.RenamePart(default, slide), "from");

        Assert.IsFalse(package.IsModified);
        Assert.AreEqual("slides/slide1.xml", Part(package, "/ppt/presentation.xml").Relationships.GetById("rId1")!.Target);
        Assert.IsNotNull(package.GetPart(slide));
    }

    [TestMethod]
    public void RenamePart_TheSlideIntoItsOwnFolder_IsAllowedOnceTheSlideIsGone()
    {
        // "/ppt/slides" is the folder of the slide and of its relationships part; renaming the only part in it frees the folder name.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/slides/slide1.xml");
        builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        package.RenamePart(PartName.Parse("/ppt/slides/slide1.xml"), PartName.Parse("/ppt/slides"));

        Assert.AreEqual("ppt/slides", package.Relationships[0].Target);
    }

    [TestMethod]
    public void RenamePart_RelationshipsNotReadAfterTheOperationEnded_FailsAndChangesNothing()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        run.Scope.Complete();

        _ = Assert.Throws<ObjectDisposedException>(() => package.RenamePart(PartName.Parse("/ppt/slides/slide1.xml"), PartName.Parse("/ppt/other/slide1.xml")));

        Assert.IsNotNull(package.GetPart(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/other/slide1.xml")));
        Assert.AreEqual("/ppt/slides/slide1.xml", Part(package, "/ppt/slides/slide1.xml").Name.Value);
        Assert.IsFalse(package.IsModified);

        // The folders of the slide were given back: the slide is the only part in /ppt/slides, which is still a folder.
        AssertRejected(() => package.AddPart(PartName.Parse("/ppt/slides"), "application/xml"), "name");
    }

    // ---- DeletePart ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void DeletePart_KeepsInboundRelationshipsDangling()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart image = Part(package, "/ppt/media/image1.png");

        package.DeletePart(PartName.Parse("/PPT/MEDIA/image1.png"));

        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/media/image1.png")));
        Assert.AreEqual(4, package.Parts.Count);
        Assert.IsFalse(package.Parts.Contains(image));
        Relationship inbound = Part(package, "/ppt/slides/slide1.xml").Relationships.GetById("rId1")!;
        Assert.AreEqual("../media/image1.png", inbound.Target);
        Assert.AreEqual("/ppt/media/image1.png", inbound.ResolvedTarget!.Value.Value);
        Assert.AreEqual(3, package.Relationships.Count, "The package relationship to the image is kept too.");
        Assert.IsFalse(Part(package, "/ppt/slides/slide1.xml").IsModified, "Nothing that points to the deleted part changes.");
        Assert.IsTrue(package.IsModified);
    }

    [TestMethod]
    public void DeletePart_RemovesTheOverrideAndTheRelationships()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        package.DeletePart(PartName.Parse("/ppt/slides/slide1.xml"));

        Assert.IsFalse(package.ContentTypes.Overrides.ContainsKey(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual(PresentationContentType, package.ContentTypes.Overrides[PartName.Parse("/ppt/presentation.xml")]);

        // A part added under the same name starts without the relationships of the deleted one.
        OpcPart again = package.AddPart(PartName.Parse("/ppt/slides/slide1.xml"), SlideContentType);
        Assert.AreEqual(0, again.Relationships.Count);
        Assert.AreEqual(SlideContentType, package.ContentTypes.Overrides[PartName.Parse("/ppt/slides/slide1.xml")]);
        Assert.AreEqual("/ppt/slides/slide1.xml", package.Parts[^1].Name.Value);
    }

    [TestMethod]
    public void DeletePart_TheDeletedPartCanBeReadButNotChanged()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart image = Part(package, "/ppt/media/image1.png");

        package.DeletePart(image.Name);

        CollectionAssert.AreEqual(s_png, ReadAll(image));
        _ = Assert.Throws<InvalidOperationException>(() => image.OpenWrite());
        _ = Assert.Throws<InvalidOperationException>(() => image.ContentType = "image/jpeg");
        AssertRejected(() => package.DeletePart(PartName.Parse("/ppt/media/image1.png")), "name");
        AssertRejected(() => package.DeletePart(default), "name");
    }

    // ---- AddPart ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void AddPart_EquivalentOrReservedNames_AreRejected()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        AssertRejected(() => package.AddPart(PartName.Parse("/PPT/Slides/SLIDE1.xml"), SlideContentType), "name");
        AssertRejected(() => package.AddPart(PartName.Parse("/ppt/slides/_rels/slide2.xml.rels"), "application/vnd.openxmlformats-package.relationships+xml"), "name");
        AssertRejected(() => package.AddPart(PartName.Parse("/ppt/slides"), "application/xml"), "name");
        AssertRejected(() => package.AddPart(PartName.Parse("/ppt/slides/slide1.xml/extra.xml"), "application/xml"), "name");
        AssertRejected(() => package.AddPart(PartName.Parse("/ppt/_rels/presentation.xml.rels/extra.xml"), "application/xml"), "name");
        AssertRejected(() => package.AddPart(PartName.Parse("/_rels"), "application/xml"), "name");
        AssertRejected(() => package.AddPart(PartName.Parse("/ppt/_rels"), "application/xml"), "name");
        AssertRejected(() => package.AddPart(default, "application/xml"), "name");
        AssertRejected(() => package.AddPart(PartName.Parse("/ppt/slides/slide2.xml"), "not a media type"), "contentType");
        _ = Assert.Throws<ArgumentNullException>(() => package.AddPart(PartName.Parse("/ppt/slides/slide2.xml"), null!));

        Assert.AreEqual(5, package.Parts.Count);
        Assert.IsFalse(package.IsModified);
    }

    [TestMethod]
    public void AddPart_WhoseRelationshipsPartNameIsAnOrdinaryPart_IsRejected()
    {
        OpcBuilder builder = Deck();
        builder.AddPart("/ppt/_rels/missing.xml.rels", "application/vnd.openxmlformats-package.relationships+xml", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        AssertRejected(() => package.AddPart(PartName.Parse("/ppt/missing.xml"), "application/xml"), "name");
    }

    [TestMethod]
    public void AddPart_AppendsAnEmptyModifiedPartAndRecordsItsContentType()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        OpcPart image = package.AddPart(PartName.Parse("/ppt/media/image2.png"), "image/png");
        OpcPart slide = package.AddPart(PartName.Parse("/ppt/slides/slide2.xml"), SlideContentType);

        Assert.AreEqual("/ppt/media/image2.png|/ppt/slides/slide2.xml", string.Join("|", package.Parts.Skip(5).Select(static p => p.Name.Value)));
        Assert.AreSame(image, package.GetPart(PartName.Parse("/ppt/media/image2.png")));
        Assert.IsTrue(image.IsModified);
        Assert.AreEqual(0L, image.Length);
        Assert.AreEqual(0, ReadAll(image).Length);
        Assert.AreEqual(0, slide.Relationships.Count);
        Assert.AreEqual("/ppt/slides/slide2.xml", slide.Relationships.Source!.Value.Value);
        Assert.IsFalse(package.ContentTypes.Overrides.ContainsKey(image.Name), "The png default gives the image its type.");
        Assert.AreEqual("image/png", package.ContentTypes.GetContentType(image.Name));
        Assert.AreEqual(SlideContentType, package.ContentTypes.Overrides[slide.Name]);
        Assert.IsTrue(package.IsModified);
    }

    // ---- OpenWrite -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void OpenWrite_ReplacesTheContentWhenTheStreamIsDisposed()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart slide = Part(package, "/ppt/slides/slide1.xml");
        byte[] content = Encoding.UTF8.GetBytes("<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");

        using (Stream stream = slide.OpenWrite())
        {
            Assert.IsTrue(stream.CanWrite);
            Assert.IsFalse(stream.CanRead);
            stream.Write(content, 0, 10);
            stream.Write(content.AsSpan(10));
            _ = Assert.Throws<InvalidOperationException>(() => slide.OpenWrite(), "One write stream at a time.");
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(SlideXml), ReadAll(slide), "Until the stream is disposed the old content is read.");
            Assert.IsFalse(slide.IsModified);
        }

        CollectionAssert.AreEqual(content, ReadAll(slide));
        Assert.AreEqual((long)content.Length, slide.Length);
        Assert.IsTrue(slide.IsModified);
        Assert.AreEqual(SlideContentType, slide.ContentType);
        Assert.IsInstanceOfType<BlobPartContent>(slide.Content);
        Assert.IsInstanceOfType<SourceEntryContent>(Part(package, "/ppt/media/image1.png").Content, "Unchanged parts stay backed by their entries.");
        Assert.IsFalse(Part(package, "/ppt/media/image1.png").IsModified);

        using (Stream again = slide.OpenWrite())
        {
            again.WriteByte(0x41);
        }

        CollectionAssert.AreEqual(new byte[] { 0x41 }, ReadAll(slide));
    }

    [TestMethod]
    public void OpenWrite_NothingWritten_LeavesEmptyContent()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart core = Part(package, "/docProps/core.xml");

        core.OpenWrite().Dispose();

        Assert.AreEqual(0L, core.Length);
        Assert.AreEqual(0, ReadAll(core).Length);
        Assert.IsTrue(core.IsModified);
    }

    [TestMethod]
    public void OpenWrite_ContentLargerThanTheMemoryBudget_GoesToATemporaryFileAndIsDeletedWithThePackage()
    {
        string directory = Directory.CreateTempSubdirectory("powersharp-editing-").FullName;
        try
        {
            byte[] content = new byte[200_000];
            new Random(7).NextBytes(content);
            using var run = new Run(Deck().Build());
            OpcPackage package = run.Open(PackageReadOptions.Default with { Blobs = new BlobStoreOptions { MaxInMemoryBytes = 1000, TemporaryDirectory = directory } });
            OpcPart image = Part(package, "/ppt/media/image1.png");

            using (var stream = (PartWriteStream)image.OpenWrite())
            {
                stream.Write(content.AsSpan(0, 800));
                Assert.IsFalse(stream.IsInFile);
                stream.Write(content.AsSpan(800));
                Assert.IsTrue(stream.IsInFile);
            }

            CollectionAssert.AreEqual(content, ReadAll(image));
            Assert.AreEqual((long)content.Length, image.Length);
            Assert.AreEqual(1, Directory.GetFiles(directory).Length, "The blob store holds the content in a file of its own; the write file is gone.");

            package.Dispose();

            Assert.AreEqual(0, Directory.GetFiles(directory).Length);
            _ = Assert.Throws<ObjectDisposedException>(() => image.OpenRead());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void OpenWrite_ContentLargerThanTheMemoryBudgetWithoutTemporaryFiles_FailsWithPS0511AndKeepsTheOldContent()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open(PackageReadOptions.Default with { Blobs = new BlobStoreOptions { MaxInMemoryBytes = 100, AllowTemporaryFiles = false } });
        OpcPart slide = Part(package, "/ppt/slides/slide1.xml");

        using (Stream stream = slide.OpenWrite())
        {
            stream.Write(new byte[60]);
            ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => stream.Write(new byte[60]));
            Assert.AreEqual("PS0511", exception.Code.Value);
            _ = Assert.Throws<InvalidOperationException>(() => stream.WriteByte(1), "A stream whose write failed accepts nothing more.");
        }

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(SlideXml), ReadAll(slide), "The partial content was discarded.");
        Assert.IsFalse(slide.IsModified);
        Assert.AreEqual(1, run.Count("PS0511"));

        using (Stream stream = slide.OpenWrite())
        {
            stream.Write(new byte[100]);
        }

        Assert.AreEqual(100L, slide.Length, "Content that fits the budget is accepted.");
    }

    [TestMethod]
    public void OpenWrite_StreamDisposedAfterThePackage_DiscardsTheContent()
    {
        using var run = new Run(Deck().Build());
        OpcPackage package = run.Open();
        OpcPart slide = Part(package, "/ppt/slides/slide1.xml");
        Stream stream = slide.OpenWrite();
        stream.Write(new byte[10]);

        package.Dispose();
        stream.Dispose();

        Assert.IsInstanceOfType<SourceEntryContent>(slide.Content);
        _ = Assert.Throws<ObjectDisposedException>(() => slide.OpenWrite());
    }

    [TestMethod]
    public void OpenWrite_EqualContentInTwoParts_IsStoredOnce()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart first = package.AddPart(PartName.Parse("/ppt/media/a.png"), "image/png");
        OpcPart second = package.AddPart(PartName.Parse("/ppt/media/b.png"), "image/png");

        foreach (OpcPart part in new[] { first, second })
        {
            using Stream stream = part.OpenWrite();
            stream.Write(s_png);
        }

        Assert.AreEqual(((BlobPartContent)first.Content).Blob, ((BlobPartContent)second.Content).Blob);
        Assert.AreEqual(BlobId.Compute(s_png), ((BlobPartContent)first.Content).Blob);
        CollectionAssert.AreEqual(s_png, ReadAll(second));
    }

    // ---- ContentType and relationships -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ContentType_Set_UpdatesTheContentTypesAndMarksThePart()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart image = Part(package, "/ppt/media/image1.png");
        OpcPart slide = Part(package, "/ppt/slides/slide1.xml");

        slide.ContentType = SlideContentType;
        Assert.IsFalse(slide.IsModified, "The same text changes nothing.");

        image.ContentType = "image/x-png";

        Assert.IsTrue(image.IsModified);
        Assert.AreEqual("image/x-png", image.ContentType);
        Assert.AreEqual("image/x-png", package.ContentTypes.Overrides[image.Name]);
        Assert.AreEqual("image/png", package.ContentTypes.Defaults["png"], "The default is not changed.");

        image.ContentType = "image/png";

        Assert.IsFalse(package.ContentTypes.Overrides.ContainsKey(image.Name), "The default gives the type again, so no override is needed.");
        Assert.AreEqual("image/png", package.ContentTypes.GetContentType(image.Name));
        _ = Assert.Throws<ArgumentException>(() => image.ContentType = "png");
        _ = Assert.Throws<ArgumentNullException>(() => image.ContentType = null!);
    }

    [TestMethod]
    public void Relationships_Edited_MarkThePartAndThePackage()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        OpcPart core = Part(package, "/docProps/core.xml");
        OpcPart slide = Part(package, "/ppt/slides/slide1.xml");

        Assert.IsFalse(package.IsModified);
        _ = slide.Relationships;
        Assert.IsFalse(slide.IsModified, "Reading the relationships changes nothing.");

        _ = core.Relationships.AddInternal(ImageType, PartName.Parse("/ppt/media/image1.png"));
        Assert.IsTrue(core.IsModified);

        Assert.IsTrue(slide.Relationships.Remove("rId3"));
        Assert.IsTrue(slide.IsModified);
        Assert.IsTrue(package.IsModified);
    }

    [TestMethod]
    public void PackageRelationships_Edited_MarkThePackage()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        _ = package.Relationships.Add(PreviewType, "docProps/thumbnail.jpeg");

        Assert.IsTrue(package.IsModified);
        Assert.IsTrue(package.Parts.All(static p => !p.IsModified));
    }

    // ---- Create ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Create_GivesAnEmptyPackageToFill()
    {
        var package = OpcPackage.Create();

        Assert.AreEqual(0, package.Parts.Count);
        Assert.AreEqual(0, package.Relationships.Count);
        Assert.AreEqual(0, package.ContentTypes.Defaults.Count + package.ContentTypes.Overrides.Count);
        Assert.AreEqual(PackageFormat.Zip, package.Format);
        Assert.AreEqual(ConformanceClass.Transitional, package.Conformance);
        Assert.IsFalse(package.WasRecovered);
        Assert.IsFalse(package.IsModified);

        OpcPart presentation = package.AddPart(PartName.Parse("/ppt/presentation.xml"), PresentationContentType);
        OpcPart slide = package.AddPart(PartName.Parse("/ppt/slides/slide1.xml"), SlideContentType);
        _ = package.Relationships.AddInternal(OfficeDocumentType, presentation.Name);
        Relationship toSlide = presentation.Relationships.AddInternal(SlideType, slide.Name);
        using (Stream stream = presentation.OpenWrite())
        {
            stream.Write(Encoding.UTF8.GetBytes(PresentationXml));
        }

        Assert.AreEqual("ppt/presentation.xml", package.Relationships[0].Target);
        Assert.AreEqual("slides/slide1.xml", toSlide.Target);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(PresentationXml), ReadAll(presentation));
        Assert.AreEqual(PresentationContentType, package.ContentTypes.Overrides[presentation.Name]);
        Assert.AreSame(PackageSignatureInfo.None, package.Signatures);
        Assert.IsTrue(package.IsModified);

        package.RenamePart(slide.Name, PartName.Parse("/ppt/slides/first.xml"));
        Assert.AreEqual("slides/first.xml", presentation.Relationships.GetById(toSlide.Id)!.Target);

        package.Dispose();
        package.Dispose();

        _ = Assert.Throws<ObjectDisposedException>(() => package.AddPart(PartName.Parse("/x.xml"), "application/xml"));
        _ = Assert.Throws<ObjectDisposedException>(() => presentation.OpenRead());
    }

    [TestMethod]
    public void Create_InvalidOptions_Throw()
    {
        _ = Assert.Throws<ArgumentNullException>(() => OpcPackage.Create(null!));
        ArgumentException invalid = Assert.Throws<ArgumentException>(() => OpcPackage.Create(new BlobStoreOptions { MaxInMemoryBytes = -1 }));
        Assert.AreEqual("Blobs", invalid.ParamName);
        ArgumentException options = Assert.Throws<ArgumentException>(() => (PackageReadOptions.Default with { Blobs = null! }).Validate());
        Assert.AreEqual("Blobs", options.ParamName);
        Assert.AreSame(BlobStoreOptions.Default, PackageReadOptions.Default.Blobs);
    }

    [TestMethod]
    public void OpenedPackage_WithoutEdits_IsNotModified()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();

        foreach (OpcPart part in package.Parts)
        {
            _ = part.Relationships;
            _ = ReadAll(part);
        }

        Assert.IsFalse(package.IsModified);
        Assert.IsTrue(package.Parts.All(static p => !p.IsModified));
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------

    // Five parts in four folders that all refer to the image, from the package root, /ppt, /ppt/slides and /ppt/media:
    //   /_rels/.rels                rId1 ppt/presentation.xml, rId2 docProps/core.xml, rId3 ppt/media/image1.png
    //   /ppt/presentation.xml       rId1 slides/slide1.xml, rId2 media/image1.png
    //   /ppt/slides/slide1.xml      rId1 ../media/image1.png, rId2 /ppt/media/image1.png, rId3 https://example.com/ (external)
    //   /ppt/media/image1.png       (Default png)
    //   /ppt/media/caption.xml      rId1 image1.png#anchor, rId2 caption.xml#top (itself)
    //   /docProps/core.xml
    private static OpcBuilder Deck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml", id: "rId1");
        builder.AddPackageRelationship(CorePropertiesType, "docProps/core.xml", id: "rId2");
        builder.AddPackageRelationship(PreviewType, "ppt/media/image1.png", id: "rId3");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        presentation.AddRelationship(SlideType, "slides/slide1.xml", id: "rId1");
        presentation.AddRelationship(ImageType, "media/image1.png", id: "rId2");
        var slide = new BuilderPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        slide.AddRelationship(ImageType, "../media/image1.png", id: "rId1");
        slide.AddRelationship(ImageType, "/ppt/media/image1.png", id: "rId2");
        slide.AddRelationship(HyperlinkType, "https://example.com/", OpcTargetMode.External, id: "rId3");
        var caption = new BuilderPart("/ppt/media/caption.xml", CaptionContentType, CaptionXml);
        caption.AddRelationship(ImageType, "image1.png#anchor", id: "rId1");
        caption.AddRelationship(CaptionType, "caption.xml#top", id: "rId2");
        builder.AddPart(presentation);
        builder.AddPart(slide);
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", s_png) { Registration = OpcContentTypeRegistration.Default });
        builder.AddPart(caption);
        builder.AddPart("/docProps/core.xml", CoreContentType, CoreXml);
        return builder;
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

    private static void AssertRejected(Action action, string parameterName)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(action);
        Assert.AreEqual(parameterName, exception.ParamName, exception.Message);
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

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }

        public OpcPackage Open(PackageReadOptions? options = null)
        {
            return OpcPackage.Open(Source, options ?? PackageReadOptions.Default, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            Source.Dispose();
        }
    }
}
