// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the content-type dispatch of spec 21 sections 4.2 and 6.10 (<see cref="PartDispatcher"/>, T21.01.03): parts whose content type
/// identifies a kind, parts without a content type, parts whose content type contradicts their relationship type, shared content types and
/// unknown parts. Packages are built with the independent <see cref="OpcBuilder"/> and the graph of <see cref="PartGraph"/>; the expected
/// kinds and codes are worked out by hand from the content types and relationship types written in each test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-021")]
[Requirement("FR-PPTX-022")]
public sealed class PartDispatcherTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string OdrStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    private const string Pkr = "http://schemas.openxmlformats.org/package/2006/relationships/";
    private const string Msr2007 = "http://schemas.microsoft.com/office/2007/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string PresentationType = Pml + "presentation.main+xml";
    private const string Xml = "<x/>";
    private const string Main = "/ppt/presentation.xml";

    // ---- known content types ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Dispatch_KnownContentTypesWithMatchingRelationships_DispatchByContentTypeWithoutDiagnostics()
    {
        // Each part has the content type of its row and is reached through the relationship type of the same row.
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "slide", "slides/slide1.xml", Pml + "slide+xml");
        Add(builder, main, Odr + "slideMaster", "slideMasters/slideMaster1.xml", Pml + "slideMaster+xml");
        Add(builder, main, Odr + "theme", "theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml");
        Add(builder, main, Odr + "presProps", "presProps.xml", Pml + "presProps+xml");
        Add(builder, main, Odr + "chart", "charts/chart1.xml", "application/vnd.openxmlformats-officedocument.drawingml.chart+xml");
        Add(builder, main, Odr + "tags", "tags/tag1.xml", Pml + "tags+xml");

        using Run run = new(builder);
        Dictionary<string, DispatchedPart> result = run.Dispatch();

        Assert.AreEqual(PartKind.Presentation, result[Main].Kind);
        Assert.AreEqual(PartKind.Slide, result["/ppt/slides/slide1.xml"].Kind);
        Assert.AreEqual(PartKind.SlideMaster, result["/ppt/slideMasters/slideMaster1.xml"].Kind);
        Assert.AreEqual(PartKind.Theme, result["/ppt/theme/theme1.xml"].Kind);
        Assert.AreEqual(PartKind.PresentationProperties, result["/ppt/presProps.xml"].Kind);
        Assert.AreEqual(PartKind.Chart, result["/ppt/charts/chart1.xml"].Kind);
        Assert.AreEqual(PartKind.Tags, result["/ppt/tags/tag1.xml"].Kind);
        foreach (DispatchedPart part in result.Values)
        {
            Assert.AreEqual(PartDispatchBasis.ContentType, part.Basis, part.Node.Name.Value);
            Assert.IsFalse(part.IsPreserved, part.Node.Name.Value);
            Assert.IsNotNull(part.RelationshipRow, part.Node.Name.Value);
            Assert.AreEqual(part.Kind, part.RelationshipRow.Kind, part.Node.Name.Value);
        }

        run.Sink.AssertNone("PS2101");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_PresentationVariantContentTypes_AreAllPresentation()
    {
        // The six main content types of section 5.1, one deck each, reached through the package relationship officeDocument.
        string[] mains =
        [
            "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml",
            "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml",
            "application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml",
            "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml",
            "application/vnd.openxmlformats-officedocument.presentationml.template.main+xml",
            "application/vnd.ms-powerpoint.template.macroEnabled.main+xml",
        ];
        foreach (string contentType in mains)
        {
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            builder.AddPart(Part(Main, contentType));

            using Run run = new(builder);
            DispatchedPart part = run.Dispatch()[Main];

            Assert.AreEqual(PartKind.Presentation, part.Kind, contentType);
            Assert.AreEqual(PartDispatchBasis.ContentType, part.Basis, contentType);
            run.Sink.AssertNone("PS2102");
        }
    }

    [TestMethod]
    public void Dispatch_InkReachedAsCustomXml_IsInk()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "customXml", "ink/ink1.xml", "application/inkml+xml");
        Add(builder, main, Odr + "customXml", "../customXml/item1.xml", "application/xml");

        using Run run = new(builder);
        Dictionary<string, DispatchedPart> result = run.Dispatch();

        Assert.AreEqual(PartKind.Ink, result["/ppt/ink/ink1.xml"].Kind);
        Assert.AreEqual(PartKind.CustomXmlItem, result["/customXml/item1.xml"].Kind);
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_ContentTypeSpelling_IgnoresCaseAndParameters()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "slide", "slides/slide1.xml", "APPLICATION/VND.OPENXMLFORMATS-OFFICEDOCUMENT.PRESENTATIONML.SLIDE+XML");
        Add(builder, main, Odr + "slideLayout", "slideLayouts/slideLayout1.xml", Pml + "slideLayout+xml; charset=utf-8");

        using Run run = new(builder);
        Dictionary<string, DispatchedPart> result = run.Dispatch();

        Assert.AreEqual(PartKind.Slide, result["/ppt/slides/slide1.xml"].Kind);
        Assert.AreEqual(PartKind.SlideLayout, result["/ppt/slideLayouts/slideLayout1.xml"].Kind);
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_StrictRelationshipTypes_FindTheSameRows()
    {
        // The Strict form of the relationship type agrees with the content type exactly as the Transitional form does.
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, OdrStrict + "slide", "slides/slide1.xml", Pml + "slide+xml");
        Add(builder, main, OdrStrict + "theme", "theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml");

        using Run run = new(builder);
        Dictionary<string, DispatchedPart> result = run.Dispatch();

        Assert.AreEqual(PartKind.Slide, result["/ppt/slides/slide1.xml"].Kind);
        Assert.AreEqual(PartKind.Theme, result["/ppt/theme/theme1.xml"].Kind);
        Assert.AreEqual(PartDispatchBasis.ContentType, result["/ppt/slides/slide1.xml"].Basis);
        run.Sink.AssertNone("PS2101");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_PackageLevelParts_AreFoundThroughPackageRelationships()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship(Pkr + "metadata/core-properties", "docProps/core.xml");
        builder.AddPackageRelationship(Odr + "extended-properties", "docProps/app.xml");
        builder.AddPart(Part(Main, PresentationType));
        builder.AddPart(Part("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml"));
        builder.AddPart(Part("/docProps/app.xml", "application/vnd.openxmlformats-officedocument.extended-properties+xml"));

        using Run run = new(builder);
        Dictionary<string, DispatchedPart> result = run.Dispatch();

        Assert.AreEqual(PartKind.CoreProperties, result["/docProps/core.xml"].Kind);
        Assert.AreEqual(PartKind.ExtendedProperties, result["/docProps/app.xml"].Kind);
        run.Sink.AssertNone("PS2101");
        run.Sink.AssertNone("PS2102");
    }

    // ---- media, shared content types ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Dispatch_MediaTypes_AreFoundByTheirPrefix()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddBytes(builder, main, Odr + "image", "media/image1.png", "image/png");
        AddBytes(builder, main, Odr + "image", "media/image2.emf", "image/x-emf");
        AddBytes(builder, main, Odr + "audio", "media/media1.wav", "audio/wav");
        AddBytes(builder, main, Odr + "video", "media/media2.mp4", "video/mp4");

        using Run run = new(builder);
        Dictionary<string, DispatchedPart> result = run.Dispatch();

        Assert.AreEqual(PartKind.Image, result["/ppt/media/image1.png"].Kind);
        Assert.AreEqual(PartKind.Image, result["/ppt/media/image2.emf"].Kind);
        Assert.AreEqual(PartKind.Audio, result["/ppt/media/media1.wav"].Kind);
        Assert.AreEqual(PartKind.Video, result["/ppt/media/media2.mp4"].Kind);
        run.Sink.AssertNone("PS2101");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_MicrosoftMediaRelationship_LetsTheContentTypeChooseAudioOrVideo()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddBytes(builder, main, Msr2007 + "media", "media/media1.mp3", "audio/mpeg");
        AddBytes(builder, main, Msr2007 + "media", "media/media2.mp4", "video/mp4");

        using Run run = new(builder);
        Dictionary<string, DispatchedPart> result = run.Dispatch();

        Assert.AreEqual(PartKind.Audio, result["/ppt/media/media1.mp3"].Kind);
        Assert.AreEqual(PartKind.Video, result["/ppt/media/media2.mp4"].Kind);
        Assert.AreEqual(PartKind.MediaFile, result["/ppt/media/media1.mp3"].RelationshipRow!.Kind);
        Assert.AreEqual(PartDispatchBasis.ContentType, result["/ppt/media/media2.mp4"].Basis);
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_MicrosoftMediaRelationshipWithAnImageContentType_IsMismatchedAndDispatchedAsMediaFile()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddBytes(builder, main, Msr2007 + "media", "media/media1.png", "image/png");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/media/media1.png"];

        Assert.AreEqual(PartKind.MediaFile, part.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, part.Basis);
        run.Sink.AssertCount("PS2102", 1);
    }

    [TestMethod]
    public void Dispatch_ThumbnailJpeg_IsFoundByItsPackageRelationshipNotByItsContentType()
    {
        // image/jpeg alone says Image; the package relationship thumbnail, whose row lists image/jpeg as shared, makes it the thumbnail.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship(Pkr + "metadata/thumbnail", "docProps/thumbnail.jpeg");
        builder.AddPart(Part(Main, PresentationType));
        builder.AddPart(new BuilderPart("/docProps/thumbnail.jpeg", "image/jpeg", [0xFF, 0xD8, 0xFF, 0xD9]));

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/docProps/thumbnail.jpeg"];

        Assert.AreEqual(PartKind.Thumbnail, part.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, part.Basis);
        run.Sink.AssertNone("PS2101");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_JpegReachedThroughTheImageRelationship_IsAnImage()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddBytes(builder, main, Odr + "image", "media/image1.jpeg", "image/jpeg");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/media/image1.jpeg"];

        Assert.AreEqual(PartKind.Image, part.Kind);
        Assert.AreEqual(PartDispatchBasis.ContentType, part.Basis);
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_SharedApplicationXml_IsFoundByRelationshipTypeWithoutDiagnostics()
    {
        // application/xml identifies no kind; the custom XML relationship lists it as shared, so this is neither missing nor mismatched.
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "customXml", "../customXml/item1.xml", "application/xml");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/customXml/item1.xml"];

        Assert.AreEqual(PartKind.CustomXmlItem, part.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, part.Basis);
        Assert.IsFalse(part.IsPreserved);
        run.Sink.AssertNone("PS2101");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_SensitivityLabelsWithGenericXml_AreAcceptedFromThePackageRelationship()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship("http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels", "docMetadata/LabelInfo.xml");
        builder.AddPart(Part(Main, PresentationType));
        builder.AddPart(Part("/docMetadata/LabelInfo.xml", "application/xml"));

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/docMetadata/LabelInfo.xml"];

        Assert.AreEqual(PartKind.SensitivityLabels, part.Kind);
        run.Sink.AssertNone("PS2102");
    }

    // ---- missing content types --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Dispatch_PartWithoutContentType_IsDispatchedByRelationshipTypeWithPS2101()
    {
        // The part has no content type: the package layer infers application/octet-stream for the unknown extension (PS0623).
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        var ole = new BuilderPart("/ppt/embeddings/oleObject1.dat", "application/octet-stream", [1, 2, 3]) { Registration = OpcContentTypeRegistration.None };
        builder.AddPart(ole);
        main.AddRelationship(Odr + "oleObject", "embeddings/oleObject1.dat");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/embeddings/oleObject1.dat"];

        Assert.AreEqual(PartKind.OleObject, part.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, part.Basis);
        Assert.IsFalse(part.IsPreserved);
        run.Sink.AssertCount("PS2101", 1);
        run.Sink.AssertNone("PS2102");
        run.Sink.AssertSeverity("PS2101", DiagnosticSeverity.Warning);
        run.Sink.AssertLocations("PS2101", new DiagnosticLocation(PartName: "/ppt/embeddings/oleObject1.dat"));
    }

    [TestMethod]
    public void Dispatch_PartWithoutContentTypeAndNoKnownRelationship_IsPreservedWithPS2101()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        builder.AddPart(new BuilderPart("/ppt/vendor/blob1.dat", "application/octet-stream", [9, 8, 7]) { Registration = OpcContentTypeRegistration.None });
        main.AddRelationship("http://example.com/relationships/blob", "vendor/blob1.dat");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/vendor/blob1.dat"];

        Assert.AreEqual(PartKind.Unknown, part.Kind);
        Assert.IsTrue(part.IsPreserved);
        Assert.AreEqual(PartDispatchBasis.None, part.Basis);
        Assert.IsNull(part.RelationshipRow);
        run.Sink.AssertCount("PS2101", 1);
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_XmlPartWithoutContentType_GetsTheGenericTypeAndIsDispatchedByRelationshipTypeWithPS2102()
    {
        // The package layer infers application/xml from the extension, a content type that the slide row does not list: it does not match.
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", "application/xml", Xml) { Registration = OpcContentTypeRegistration.None });
        main.AddRelationship(Odr + "slide", "slides/slide1.xml");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/slides/slide1.xml"];

        Assert.AreEqual(PartKind.Slide, part.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, part.Basis);
        run.Sink.AssertCount("PS2102", 1);
        run.Sink.AssertNone("PS2101");
    }

    // ---- mismatched content types -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Dispatch_ContentTypeOfAnotherKind_IsDispatchedByRelationshipTypeWithPS2102()
    {
        // A theme content type under the slide relationship: the relationship type wins.
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "slide", "slides/slide1.xml", "application/vnd.openxmlformats-officedocument.theme+xml");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/slides/slide1.xml"];

        Assert.AreEqual(PartKind.Slide, part.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, part.Basis);
        run.Sink.AssertCount("PS2102", 1);
        run.Sink.AssertSeverity("PS2102", DiagnosticSeverity.Warning);
        run.Sink.AssertLocations("PS2102", new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml"));
        run.Sink.AssertNone("PS2101");
    }

    [TestMethod]
    public void Dispatch_UnrecognisedContentTypeUnderAKnownRelationship_IsDispatchedByRelationshipTypeWithPS2102()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "slideLayout", "slideLayouts/slideLayout1.xml", "application/vnd.example.layout+xml");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/slideLayouts/slideLayout1.xml"];

        Assert.AreEqual(PartKind.SlideLayout, part.Kind);
        run.Sink.AssertCount("PS2102", 1);
    }

    [TestMethod]
    public void Dispatch_ImageContentTypeUnderTheSlideRelationship_IsASlideWithPS2102()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddBytes(builder, main, Odr + "slide", "slides/slide1.png", "image/png");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/slides/slide1.png"];

        Assert.AreEqual(PartKind.Slide, part.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, part.Basis);
        run.Sink.AssertCount("PS2102", 1);
    }

    [TestMethod]
    public void Dispatch_PngThumbnail_DoesNotMatchTheThumbnailRowWhichListsOnlyJpeg()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship(Pkr + "metadata/thumbnail", "docProps/thumbnail.png");
        builder.AddPart(Part(Main, PresentationType));
        builder.AddPart(new BuilderPart("/docProps/thumbnail.png", "image/png", [1, 2, 3]));

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/docProps/thumbnail.png"];

        Assert.AreEqual(PartKind.Thumbnail, part.Kind);
        run.Sink.AssertCount("PS2102", 1);
    }

    [TestMethod]
    public void Dispatch_PartReachedTwice_ReportsOnceAndPrefersTheAgreeingRelationship()
    {
        // The theme is first related as a slide (mismatch), then as a theme (agrees): the agreeing relationship decides, and nothing is reported.
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "slide", "theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml");
        main.AddRelationship(Odr + "theme", "theme/theme1.xml");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/theme/theme1.xml"];

        Assert.AreEqual(PartKind.Theme, part.Kind);
        Assert.AreEqual(PartDispatchBasis.ContentType, part.Basis);
        Assert.AreEqual(PartKind.Theme, part.RelationshipRow!.Kind, "the agreeing edge is the second one");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_PartReachedTwiceWithoutAgreement_ReportsOnceAndTakesTheFirstKnownRelationship()
    {
        // The unknown part has a content type that no row lists; it is related as a slide and then as a layout: the first known one decides.
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "slide", "parts/p1.xml", "application/vnd.example+xml");
        main.AddRelationship(Odr + "slideLayout", "parts/p1.xml");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/parts/p1.xml"];

        Assert.AreEqual(PartKind.Slide, part.Kind);
        run.Sink.AssertCount("PS2102", 1);
    }

    // ---- unknown content types and relationship types -----------------------------------------------------------------------------------

    [TestMethod]
    public void Dispatch_UnknownContentTypeAndUnknownRelationship_IsAPreservedPartWithItsRelationships()
    {
        // Neither the content type nor the relationship type is in the table: the part is preserved, with its relationships, and nothing is reported.
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        var unknown = new BuilderPart("/ppt/vendor/thing1.xml", "application/vnd.example.thing+xml", Xml);
        unknown.AddRelationship(Odr + "image", "../media/image1.png");
        builder.AddPart(unknown);
        main.AddRelationship("http://example.com/relationships/thing", "vendor/thing1.xml");
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", [1, 2, 3]));

        using Run run = new(builder);
        Dictionary<string, DispatchedPart> result = run.Dispatch();
        DispatchedPart part = result["/ppt/vendor/thing1.xml"];

        Assert.AreEqual(PartKind.Unknown, part.Kind);
        Assert.IsTrue(part.IsPreserved);
        Assert.AreEqual(PartDispatchBasis.None, part.Basis);
        Assert.IsNull(part.RelationshipRow);
        Assert.AreSame(PptxPartTable.Get(PartKind.Unknown), part.Row);
        Assert.AreEqual(1, part.Node.Outgoing.Count);
        Assert.AreEqual("/ppt/media/image1.png", part.Node.Outgoing[0].Target.Name.Value);
        Assert.AreEqual(PartKind.Image, result["/ppt/media/image1.png"].Kind);
        run.Sink.AssertNone("PS2101");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_GenericXmlWithUnknownRelationship_IsPreservedWithoutDiagnostics()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, "http://example.com/relationships/data", "vendor/data1.xml", "application/xml");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/vendor/data1.xml"];

        Assert.IsTrue(part.IsPreserved);
        run.Sink.AssertNone("PS2101");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_KnownContentTypeThroughAnUnknownRelationship_IsDispatchedByContentType()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddBytes(builder, main, "http://example.com/relationships/picture", "media/image1.png", "image/png");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/media/image1.png"];

        Assert.AreEqual(PartKind.Image, part.Kind);
        Assert.AreEqual(PartDispatchBasis.ContentType, part.Basis);
        Assert.IsNull(part.RelationshipRow, "reached only through a relationship type that the table does not list");
        run.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Dispatch_RelationshipTypesCompareCaseSensitively()
    {
        // FR-PKG-156: a type in another case is not the known type at this layer (the package layer corrects the case of the types it knows).
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "SLIDE", "slides/slide1.xml", Pml + "slide+xml");

        using Run run = new(builder);
        DispatchedPart part = run.Dispatch()["/ppt/slides/slide1.xml"];

        Assert.AreEqual(PartKind.Slide, part.Kind);
        Assert.IsNull(part.RelationshipRow);
        run.Sink.AssertNone("PS2102");
    }

    // ---- all parts ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void DispatchAll_ReturnsOneResultPerNodeInGraphOrder()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "slide", "slides/slide1.xml", Pml + "slide+xml");
        Add(builder, main, "http://example.com/relationships/x", "vendor/x.xml", "application/vnd.example+xml");
        Add(builder, main, Odr + "theme", "theme/theme1.xml", Pml + "slide+xml");

        using Run run = new(builder);
        PartGraph graph = run.Build();
        IReadOnlyList<DispatchedPart> all = PartDispatcher.DispatchAll(graph, run.Scope);

        Assert.AreEqual(graph.Nodes.Count, all.Count);
        for (int i = 0; i < all.Count; i++)
        {
            Assert.AreSame(graph.Nodes[i], all[i].Node);
        }

        PartKind[] kinds = [.. all.Select(static d => d.Kind)];
        PartKind[] expected = [PartKind.Presentation, PartKind.Slide, PartKind.Unknown, PartKind.Theme];
        Assert.IsTrue(expected.SequenceEqual(kinds), "[" + string.Join(", ", kinds) + "]");
        run.Sink.AssertCount("PS2102", 1);
        run.Sink.AssertLocations("PS2102", new DiagnosticLocation(PartName: "/ppt/theme/theme1.xml"));
    }

    [TestMethod]
    public void DispatchAll_IsDeterministic()
    {
        string[] first = DispatchedKinds();
        string[] second = DispatchedKinds();

        Assert.IsTrue(first.SequenceEqual(second));
        Assert.AreEqual(4, first.Length);
    }

    [TestMethod]
    public void Dispatch_NullArguments_Throw()
    {
        (OpcBuilder builder, _) = NewDeck();
        using Run run = new(builder);
        PartGraph graph = run.Build();

        Assert.ThrowsExactly<ArgumentNullException>(() => PartDispatcher.DispatchAll(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PartDispatcher.DispatchAll(graph, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PartDispatcher.Dispatch(null!, run.Scope.Diagnostics));
        Assert.ThrowsExactly<ArgumentNullException>(() => PartDispatcher.Dispatch(graph.Nodes[0], null!));
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------

    private static string[] DispatchedKinds()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        Add(builder, main, Odr + "slide", "slides/slide1.xml", Pml + "slide+xml");
        Add(builder, main, "http://example.com/relationships/x", "vendor/x.xml", "application/vnd.example+xml");
        Add(builder, main, Odr + "theme", "theme/theme1.xml", Pml + "slide+xml");

        using Run run = new(builder);
        return [.. PartDispatcher.DispatchAll(run.Build(), run.Scope).Select(static d => d.Node.Name.Value + "=" + d.Kind + "/" + d.Basis)];
    }

    private static (OpcBuilder Builder, BuilderPart Main) NewDeck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        BuilderPart main = Part(Main, PresentationType);
        builder.AddPart(main);
        return (builder, main);
    }

    // Adds an XML part below /ppt (or a "../" target relative to /ppt) and a relationship of the given type to it from the main part.
    private static void Add(OpcBuilder builder, BuilderPart source, string relationshipType, string target, string contentType)
    {
        source.AddRelationship(relationshipType, target);
        string name = target.StartsWith("../", StringComparison.Ordinal) ? target[2..] : "/ppt/" + target;
        builder.AddPart(Part(name, contentType));
    }

    private static void AddBytes(OpcBuilder builder, BuilderPart source, string relationshipType, string target, string contentType)
    {
        source.AddRelationship(relationshipType, target);
        builder.AddPart(new BuilderPart("/ppt/" + target, contentType, [1, 2, 3]));
    }

    private static BuilderPart Part(string name, string contentType)
    {
        return new BuilderPart(name, contentType, Xml);
    }

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Build()
        {
            return PartGraph.Build(Package, Scope);
        }

        // Builds the graph and dispatches every part; the diagnostics of the package and the graph are cleared first so a test sees only the dispatch.
        public Dictionary<string, DispatchedPart> Dispatch()
        {
            PartGraph graph = Build();
            Sink.Clear();
            var result = new Dictionary<string, DispatchedPart>(StringComparer.Ordinal);
            foreach (DispatchedPart part in PartDispatcher.DispatchAll(graph, Scope))
            {
                result.Add(part.Node.Name.Value, part);
            }

            return result;
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
