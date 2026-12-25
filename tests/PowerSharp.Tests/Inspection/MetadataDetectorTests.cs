// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Inspection;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Inspection;

/// <summary>
/// The metadata detectors of a document inspection (T40.12.04, FR-ENH-080, FR-ENH-081): personal document properties, custom properties,
/// custom XML parts and tags, the thumbnail, and revision and creation IDs, with counts, sizes, part names and sanitize categories, and the
/// rule that a finding never holds a value or a name.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-080")]
[Requirement("FR-ENH-081")]
public sealed class MetadataDetectorTests
{
    private static readonly Guid s_seed = new("b57d02e8-91c3-4a64-8f1e-26c0a9d4375b");

    private const string RevisionRelationship = "http://schemas.microsoft.com/office/2015/10/relationships/revisionInfo";

    private const string ChangesRelationship = "http://schemas.microsoft.com/office/2016/11/relationships/changesInfo";

    private const string ThumbnailRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail";

    private const string OleRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject";

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static string Id(uint id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }

    private static InspectionOptions Only(params InspectionCategory[] categories)
    {
        return new InspectionOptions { Categories = categories };
    }

    private static PreservedPartInfo Part(string name, string contentType, string relationship, long? bytes)
    {
        return new PreservedPartInfo(name, contentType, relationship, bytes, PreservedReason.UnclaimedRelationship, null);
    }

    // ---- Detect: selection and the empty deck ----

    [TestMethod]
    public void Detect_AnEmptyPresentation_HasNoFindings()
    {
        using Presentation presentation = NewPresentation();

        Assert.AreEqual(0, MetadataDetectors.Detect(presentation, InspectionOptions.Default).Count);
    }

    [TestMethod]
    public void Detect_RunsOnlyTheSelectedCategories()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Core.Creator = "Ada";
        presentation.Properties.Custom.Set("Project", PropertyValue.From("Nine"));
        _ = presentation.CustomXmlParts.Add("<a/>");

        InspectionFinding[] all = [.. MetadataDetectors.Detect(presentation, InspectionOptions.Default)];
        InspectionFinding[] customOnly = [.. MetadataDetectors.Detect(presentation, Only(InspectionCategory.CustomProperties))];
        InspectionFinding[] unrelated = [.. MetadataDetectors.Detect(presentation, Only(InspectionCategory.Macros))];

        CollectionAssert.AreEquivalent(
            new[] { InspectionCategory.PersonalDocumentProperties, InspectionCategory.CustomProperties, InspectionCategory.CustomXmlParts },
            all.Select(static f => f.Category).ToArray());
        Assert.AreEqual(1, customOnly.Length);
        Assert.AreEqual(InspectionCategory.CustomProperties, customOnly[0].Category);
        Assert.AreEqual(0, unrelated.Length);
    }

    [TestMethod]
    public void Detect_RejectsNullArguments()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => MetadataDetectors.Detect(null!, InspectionOptions.Default));
        Assert.ThrowsExactly<ArgumentNullException>(() => MetadataDetectors.Detect(presentation, null!));
    }

    [TestMethod]
    public void Categories_AreTheSixMetadataCategories()
    {
        CollectionAssert.AreEquivalent(
            new[]
            {
                InspectionCategory.PersonalDocumentProperties,
                InspectionCategory.CustomProperties,
                InspectionCategory.CustomXmlParts,
                InspectionCategory.Thumbnails,
                InspectionCategory.RevisionAndCreationIds,
                InspectionCategory.OperationLog,
            },
            MetadataDetectors.Categories.ToArray());
    }

    // ---- Personal document properties ----

    [TestMethod]
    public void PersonalProperties_CountTheFourKindsThatAreSet_AndNameOnlyTheKinds()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Core.Creator = "Grace Hopper";
        presentation.Properties.Core.LastModifiedBy = "Alan Turing";
        presentation.Properties.Extended.Company = "Initech";
        presentation.Properties.Extended.Manager = "Bill Lumbergh";

        InspectionFinding finding = MetadataDetectors.DetectPersonalProperties(presentation).Single();

        Assert.AreEqual(InspectionCategory.PersonalDocumentProperties, finding.Category);
        Assert.AreEqual(SanitizeCategory.PersonalDocumentProperties, finding.SanitizeCategory);
        Assert.AreEqual(4, finding.Count);
        Assert.AreEqual("4 of 4 personal properties set: author, last modified by, company, manager", finding.Detail);
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, finding.Refs.ToArray());
        Assert.AreEqual("/docProps/app.xml,/docProps/core.xml", string.Join(",", finding.PartNames));
        Assert.IsNull(finding.Bytes);
        string shown = finding.Detail + "|" + finding;
        foreach (string secret in new[] { "Grace", "Hopper", "Turing", "Initech", "Lumbergh" })
        {
            Assert.DoesNotContain(secret, shown, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void PersonalProperties_OnlyTheCorePartIsNamedWhenOnlyCorePropertiesAreSet()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Core.LastModifiedBy = "Alan";

        InspectionFinding finding = MetadataDetectors.DetectPersonalProperties(presentation).Single();

        Assert.AreEqual(1, finding.Count);
        Assert.AreEqual("1 of 4 personal properties set: last modified by", finding.Detail);
        Assert.AreEqual("/docProps/core.xml", string.Join(",", finding.PartNames));
    }

    [TestMethod]
    public void PersonalProperties_OnlyTheAppPartIsNamedWhenOnlyAppPropertiesAreSet()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Extended.Company = "Initech";

        InspectionFinding finding = MetadataDetectors.DetectPersonalProperties(presentation).Single();

        Assert.AreEqual(1, finding.Count);
        Assert.AreEqual("1 of 4 personal properties set: company", finding.Detail);
        Assert.AreEqual("/docProps/app.xml", string.Join(",", finding.PartNames));
    }

    [TestMethod]
    public void PersonalProperties_EmptyAndWhiteSpaceValuesAreNotSet()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Core.Creator = string.Empty;
        presentation.Properties.Core.LastModifiedBy = "  \t ";
        presentation.Properties.Extended.Company = null;
        presentation.Properties.Extended.Manager = " ";

        Assert.AreEqual(0, MetadataDetectors.DetectPersonalProperties(presentation).Count());
    }

    [TestMethod]
    public void PersonalProperties_OtherPropertiesAreNotPersonal()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Core.Title = "Quarterly review";
        presentation.Properties.Core.Subject = "Numbers";
        presentation.Properties.Extended.Application = "PowerSharp";

        Assert.AreEqual(0, MetadataDetectors.DetectPersonalProperties(presentation).Count());
    }

    // ---- Custom properties ----

    [TestMethod]
    public void CustomProperties_AreCountedWithoutNamesOrValues()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Custom.Set("ProjectCodename", PropertyValue.From("Bluebird"));
        presentation.Properties.Custom.Set("Reviewed", PropertyValue.From(true));
        presentation.Properties.Custom.Set("Budget", PropertyValue.From(1250000));

        InspectionFinding finding = MetadataDetectors.DetectCustomProperties(presentation).Single();

        Assert.AreEqual(InspectionCategory.CustomProperties, finding.Category);
        Assert.AreEqual(SanitizeCategory.CustomProperties, finding.SanitizeCategory);
        Assert.AreEqual(3, finding.Count);
        Assert.AreEqual("3 custom properties", finding.Detail);
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, finding.Refs.ToArray());
        Assert.AreEqual("/docProps/custom.xml", string.Join(",", finding.PartNames));
        foreach (string secret in new[] { "ProjectCodename", "Bluebird", "Budget", "1250000" })
        {
            Assert.DoesNotContain(secret, finding.Detail + "|" + finding, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void CustomProperties_OneProperty_UsesTheSingular()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Custom.Set("A", PropertyValue.From("x"));

        Assert.AreEqual("1 custom property", MetadataDetectors.DetectCustomProperties(presentation).Single().Detail);
    }

    [TestMethod]
    public void CustomProperties_NoneSet_NoFinding()
    {
        using Presentation presentation = NewPresentation();

        Assert.AreEqual(0, MetadataDetectors.DetectCustomProperties(presentation).Count());
    }

    // ---- Custom XML parts and tags ----

    [TestMethod]
    public void CustomXml_CountsThePartsAndSumsTheirSizes()
    {
        using Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);
        _ = presentation.CustomXmlParts.Add("<a/>");                  // 4 bytes in UTF-8
        _ = presentation.CustomXmlParts.Add("<root><b/></root>");     // 17 bytes in UTF-8

        InspectionFinding finding = MetadataDetectors.DetectCustomXml(presentation).Single();

        Assert.AreEqual(InspectionCategory.CustomXmlParts, finding.Category);
        Assert.AreEqual(SanitizeCategory.CustomXmlParts, finding.SanitizeCategory);
        Assert.AreEqual(2, finding.Count);
        Assert.AreEqual(21L, finding.Bytes);
        Assert.AreEqual("2 custom XML parts", finding.Detail);
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, finding.Refs.ToArray());
    }

    [TestMethod]
    public void CustomXml_PagesThatReferToAPartAreAmongTheRefs()
    {
        using Presentation presentation = NewPresentation();
        Slide referring = AddSlide(presentation);
        _ = AddSlide(presentation);
        CustomXmlPart part = presentation.CustomXmlParts.Add("<a/>");
        referring.CustomData.AddPart(part);

        InspectionFinding finding = MetadataDetectors.DetectCustomXml(presentation).Single();

        CollectionAssert.AreEquivalent(
            new[] { ElementRef.Deck, ElementRef.Parse("slide:" + Id(referring.Id)) },
            finding.Refs.ToArray());
    }

    [TestMethod]
    public void CustomXml_NeverHoldsContentSchemaOrItemId()
    {
        using Presentation presentation = NewPresentation();
        var itemId = new Guid("0a1b2c3d-4e5f-6789-abcd-ef0123456789");
        CustomXmlPart part = presentation.CustomXmlParts.Add(itemId, "<salaries><row>secret-figure</row></salaries>");
        part.SetSchemaReferences(["urn:example:payroll-schema"]);

        InspectionFinding finding = MetadataDetectors.DetectCustomXml(presentation).Single();

        string shown = finding.Detail + "|" + finding + "|" + string.Join(",", finding.PartNames) + "|" + string.Join(",", finding.Refs);
        foreach (string secret in new[] { "secret-figure", "salaries", "payroll", "0a1b2c3d" })
        {
            Assert.DoesNotContain(secret, shown, StringComparison.OrdinalIgnoreCase);
        }
    }

    [TestMethod]
    public void CustomXml_TagsAreReportedPerOwner_WithoutNamesOrValues()
    {
        using Presentation presentation = NewPresentation();
        Slide tagged = AddSlide(presentation);
        _ = AddSlide(presentation);
        presentation.CustomData.Tags.Add("DeckOwner", "finance");
        tagged.CustomData.Tags.Add("Secret1", "alpha");
        tagged.CustomData.Tags.Add("Secret2", "beta");

        InspectionFinding[] findings = [.. MetadataDetectors.DetectCustomXml(presentation)];

        Assert.AreEqual(2, findings.Length);
        Assert.AreEqual(InspectionCategory.CustomXmlParts, findings[0].Category);
        Assert.AreEqual(1, findings[0].Count);
        Assert.AreEqual("1 tag", findings[0].Detail);
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, findings[0].Refs.ToArray());
        Assert.AreEqual(2, findings[1].Count);
        Assert.AreEqual("2 tags", findings[1].Detail);
        CollectionAssert.AreEqual(new[] { ElementRef.Parse("slide:" + Id(tagged.Id)) }, findings[1].Refs.ToArray());
        foreach (InspectionFinding finding in findings)
        {
            foreach (string secret in new[] { "DeckOwner", "finance", "Secret1", "alpha", "beta" })
            {
                Assert.DoesNotContain(secret, finding.Detail + "|" + finding, StringComparison.Ordinal);
            }
        }
    }

    [TestMethod]
    public void CustomXml_NothingCustom_NoFinding()
    {
        using Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);
        _ = presentation.CustomData;
        _ = presentation.Slides[0].CustomData;

        Assert.AreEqual(0, MetadataDetectors.DetectCustomXml(presentation).Count());
    }

    // ---- Creation IDs ----

    [TestMethod]
    public void CreationIds_CountPageAndShapeIds_AndRefTheHoldingPages()
    {
        using Presentation presentation = NewPresentation();
        Slide withBoth = AddSlide(presentation);
        Slide withShapeOnly = AddSlide(presentation);
        Slide withNone = AddSlide(presentation);
        withBoth.CreationId = 1234567u;
        var a = new AutoShape();
        withBoth.Shapes.Shapes.Add(a);
        a.CreationId = new Guid("11111111-2222-3333-4444-555555555555");
        var b = new AutoShape();
        withShapeOnly.Shapes.Shapes.Add(b);
        b.CreationId = new Guid("66666666-7777-8888-9999-aaaaaaaaaaaa");
        var c = new AutoShape();
        withShapeOnly.Shapes.Shapes.Add(c);
        c.CreationId = new Guid("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");
        var d = new AutoShape();
        withNone.Shapes.Shapes.Add(d);
        d.CreationId = null;

        InspectionFinding finding = MetadataDetectors.DetectCreationIds(presentation).Single();

        Assert.AreEqual(InspectionCategory.RevisionAndCreationIds, finding.Category);
        Assert.AreEqual(SanitizeCategory.RevisionAndCreationIds, finding.SanitizeCategory);
        Assert.AreEqual(4, finding.Count);
        Assert.AreEqual("1 page creation ID, 3 shape creation IDs", finding.Detail);
        CollectionAssert.AreEqual(
            new[] { ElementRef.Parse("slide:" + Id(withBoth.Id)), ElementRef.Parse("slide:" + Id(withShapeOnly.Id)) },
            finding.Refs.ToArray());
        Assert.DoesNotContain("1234567", finding.Detail + "|" + finding, StringComparison.Ordinal);
    }

    [TestMethod]
    public void CreationIds_OnMastersAndLayouts_AreCounted()
    {
        using Presentation presentation = NewPresentation();
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        master.CreationId = 7u;
        layout.CreationId = 8u;

        InspectionFinding finding = MetadataDetectors.DetectCreationIds(presentation).Single();

        Assert.AreEqual(2, finding.Count);
        Assert.AreEqual("2 page creation IDs, 0 shape creation IDs", finding.Detail);
        CollectionAssert.AreEquivalent(
            new[] { ElementRef.Parse("master:" + Id(master.Id)), ElementRef.Parse("layout:" + Id(layout.Id)) },
            finding.Refs.ToArray());
    }

    [TestMethod]
    public void CreationIds_NoneSet_NoFinding()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape();
        slide.Shapes.Shapes.Add(shape);
        shape.CreationId = null;

        Assert.AreEqual(0, MetadataDetectors.DetectCreationIds(presentation).Count());
    }

    // ---- Thumbnail ----

    [TestMethod]
    public void Thumbnail_IsFoundByItsRelationshipType_WithItsSize()
    {
        PreservedPartInfo[] parts =
        [
            Part("/ppt/embeddings/oleObject1.bin", "application/vnd.openxmlformats-officedocument.oleObject", OleRelationship, 900),
            Part("/docProps/thumbnail.jpeg", "image/jpeg", ThumbnailRelationship, 8_192),
        ];

        InspectionFinding finding = MetadataDetectors.DetectThumbnail(parts).Single();

        Assert.AreEqual(InspectionCategory.Thumbnails, finding.Category);
        Assert.AreEqual(SanitizeCategory.Thumbnails, finding.SanitizeCategory);
        Assert.AreEqual(1, finding.Count);
        Assert.AreEqual(8_192L, finding.Bytes);
        Assert.AreEqual("/docProps/thumbnail.jpeg", string.Join(",", finding.PartNames));
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, finding.Refs.ToArray());
        Assert.AreEqual("1 thumbnail", finding.Detail);
    }

    [TestMethod]
    public void Thumbnail_IsFoundByItsName_WhenTheRelationshipTypeIsUnusual()
    {
        PreservedPartInfo[] parts = [Part("/docProps/Thumbnail.PNG", "image/png", "urn:other", 40)];

        InspectionFinding finding = MetadataDetectors.DetectThumbnail(parts).Single();

        Assert.AreEqual(40L, finding.Bytes);
    }

    [TestMethod]
    public void Thumbnail_WithoutAPackageSize_HasNoBytes()
    {
        PreservedPartInfo[] parts = [Part("/docProps/thumbnail.jpeg", "image/jpeg", ThumbnailRelationship, null)];

        InspectionFinding finding = MetadataDetectors.DetectThumbnail(parts).Single();

        Assert.IsNull(finding.Bytes);
    }

    [TestMethod]
    public void Thumbnail_OtherImagesAreNotThumbnails()
    {
        PreservedPartInfo[] parts = [Part("/ppt/media/image1.jpeg", "image/jpeg", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", 5_000)];

        Assert.AreEqual(0, MetadataDetectors.DetectThumbnail(parts).Count());
    }

    [TestMethod]
    public void Thumbnail_NoPreservedParts_NoFinding()
    {
        Assert.AreEqual(0, MetadataDetectors.DetectThumbnail([]).Count());
        Assert.ThrowsExactly<ArgumentNullException>(() => MetadataDetectors.DetectThumbnail(null!).ToArray());
    }

    // ---- Revision information parts ----

    [TestMethod]
    public void RevisionParts_AreFoundByRelationshipContentTypeOrName_AndSizesAreSummed()
    {
        PreservedPartInfo[] parts =
        [
            Part("/ppt/revisionInfo.xml", "application/vnd.ms-powerpoint.revisioninfo+xml", RevisionRelationship, 300),
            Part("/ppt/changesInfos/changesInfo1.xml", "application/vnd.ms-powerpoint.changesinfo+xml", ChangesRelationship, 1_200),
            Part("/ppt/other/unrelated.xml", "application/xml", "urn:other", 77),
        ];

        InspectionFinding finding = MetadataDetectors.DetectRevisionParts(parts).Single();

        Assert.AreEqual(InspectionCategory.RevisionAndCreationIds, finding.Category);
        Assert.AreEqual(2, finding.Count);
        Assert.AreEqual(1_500L, finding.Bytes);
        Assert.AreEqual("2 revision information parts", finding.Detail);
        Assert.AreEqual("/ppt/changesInfos/changesInfo1.xml,/ppt/revisionInfo.xml", string.Join(",", finding.PartNames));
    }

    [TestMethod]
    [DataRow("/ppt/revisionInfo.xml", "application/xml", "urn:other")]
    [DataRow("/ppt/anything.xml", "application/vnd.ms-powerpoint.RevisionInfo+xml", "urn:other")]
    [DataRow("/ppt/anything.xml", "application/xml", "http://schemas.microsoft.com/office/2015/10/relationships/revisionInfo")]
    [DataRow("/ppt/changesInfos/x.xml", "application/xml", "urn:other")]
    [DataRow("/ppt/anything.xml", "application/vnd.ms-powerpoint.changesinfo+xml", "urn:other")]
    public void RevisionParts_EachIdentifyingSignal_IsEnough(string name, string contentType, string relationship)
    {
        Assert.AreEqual(1, MetadataDetectors.DetectRevisionParts([Part(name, contentType, relationship, 10)]).Count());
    }

    [TestMethod]
    public void RevisionParts_NoRevisionPart_NoFinding()
    {
        PreservedPartInfo[] parts = [Part("/ppt/embeddings/oleObject1.bin", "application/octet-stream", OleRelationship, 10)];

        Assert.AreEqual(0, MetadataDetectors.DetectRevisionParts(parts).Count());
        Assert.ThrowsExactly<ArgumentNullException>(() => MetadataDetectors.DetectRevisionParts(null!).ToArray());
    }

    // ---- Determinism and no mutation ----

    [TestMethod]
    public void Detect_TheSamePresentationGivesEqualFindingsEveryTime()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Core.Creator = "Ada";
        presentation.Properties.Custom.Set("P", PropertyValue.From("v"));
        _ = presentation.CustomXmlParts.Add("<a/>");
        Slide slide = AddSlide(presentation);
        slide.CreationId = 5u;

        InspectionFinding[] first = [.. MetadataDetectors.Detect(presentation, InspectionOptions.Default)];
        InspectionFinding[] second = [.. MetadataDetectors.Detect(presentation, InspectionOptions.Default)];

        Assert.AreEqual(4, first.Length);
        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Detect_DoesNotChangeThePresentation()
    {
        using Presentation presentation = NewPresentation();
        presentation.Properties.Core.Creator = "Ada";
        _ = AddSlide(presentation);
        long before = presentation.Version;

        _ = MetadataDetectors.Detect(presentation, InspectionOptions.Default);

        Assert.AreEqual(before, presentation.Version);
    }
}
