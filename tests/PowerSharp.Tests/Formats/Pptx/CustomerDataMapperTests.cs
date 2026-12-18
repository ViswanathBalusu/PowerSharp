// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using CustomDataNode = PowerSharp.CustomData;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the mapping of <c>p:custDataLst</c> and the tags parts (T07.17.05, SR-DOM-010, SR-DOM-071, SR-DOM-072): each owner kind (presentation, page
/// <c>p:cSld</c>, shape <c>p:nvPr</c>), the relationship resolution, bad tags and entries, empty collections writing nothing, and the plan and the XML of a save.
/// Packages are built with the independent <see cref="OpcBuilder"/>; the expected XML is written out from ECMA-376 Part 1 sections 19.2.1.9, 19.3.3.1 and 19.3.3.2.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-010")]
[Requirement("SR-DOM-071")]
[Requirement("SR-DOM-072")]
public sealed class CustomerDataMapperTests
{
    private static readonly Guid s_seed = new("00112233-4455-6677-8899-aabbccddeeff");
    private static readonly string[] s_keptTags = ["keep=1", "novalue=", "last=2"];
    private static readonly string[] s_firstTwoTags = ["a=1", "b=2"];

    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string TagsType = "application/vnd.openxmlformats-officedocument.presentationml.tags+xml";
    private const string Main = "/ppt/presentation.xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    // ---- reading: each owner kind ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_PresentationList_FillsThePartsInFileOrderAndTheTags()
    {
        Deck deck = NewDeck(
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:custData r:id=\"rId2\"/><p:custData r:id=\"rId1\"/><p:tags r:id=\"rId3\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId1");
        deck.Main.AddRelationship(Odr + "customXml", "../customXml/item2.xml", id: "rId2");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId3");
        AddItem(deck, 1, "<one/>");
        AddItem(deck, 2, "<two/>");
        AddTags(deck, 1, ("a", "1"), ("b", "2"));

        using Load load = new(deck);
        load.ReadItems();
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.AreEqual(2, target.Parts.Count);
        Assert.AreEqual("<two/>", target.Parts[0].GetXml());
        Assert.AreEqual("<one/>", target.Parts[1].GetXml());
        CollectionAssert.AreEqual(s_firstTwoTags, target.Tags.Select(static t => t.Name + "=" + t.Value).ToArray());
        load.Sink.AssertNone();
        Assert.AreEqual(1, load.Tags.Count);
    }

    [TestMethod]
    public void Read_PageListInCSld_SharesTheItemsWithThePresentation()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\"/>");
        AddItem(deck, 1, "<one/>");
        deck.Main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId1");
        deck.Main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId2");
        var slide = new BuilderPart(
            "/ppt/slides/slide1.xml",
            SlideType,
            "<p:sld xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:cSld><p:spTree/><p:custDataLst><p:custData r:id=\"rId9\"/><p:tags r:id=\"rId8\"/></p:custDataLst></p:cSld></p:sld>");
        slide.AddRelationship(Odr + "customXml", "../../customXml/item1.xml", id: "rId9");
        slide.AddRelationship(Odr + "tags", "../tags/tag7.xml", id: "rId8");
        deck.Builder.AddPart(slide);
        AddTags(deck, 7, ("page", "yes"));

        using Load load = new(deck);
        Presentation presentation = load.Presentation;
        var slideModel = new Slide(presentation);
        load.ReadItems();
        load.ReadList("/ppt/slides/slide1.xml", slideModel.CustomData);

        Assert.AreEqual(1, slideModel.CustomData.Parts.Count);
        Assert.AreSame(presentation.CustomXmlParts[0], slideModel.CustomData.Parts[0], "the entry refers to the one part of the presentation");
        Assert.AreEqual(1, slideModel.CustomData.Tags.Count);
        Assert.AreEqual("page", slideModel.CustomData.Tags[0].Name);
        Assert.AreEqual("yes", slideModel.CustomData.Tags[0].Value);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ShapeListInNvPr_FillsTheCustomDataOfTheShape()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\"/>");
        AddItem(deck, 1, "<one/>");
        deck.Main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId2");
        var slide = new BuilderPart(
            "/ppt/slides/slide1.xml",
            SlideType,
            "<p:sld xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:cSld><p:spTree><p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"x\"/><p:cNvSpPr/><p:nvPr><p:custDataLst><p:tags r:id=\"rId5\"/><p:custData r:id=\"rId6\"/></p:custDataLst></p:nvPr></p:nvSpPr></p:sp></p:spTree></p:cSld></p:sld>");
        slide.AddRelationship(Odr + "tags", "../tags/tag3.xml", id: "rId5");
        slide.AddRelationship(Odr + "customXml", "../../customXml/item1.xml", id: "rId6");
        deck.Builder.AddPart(slide);
        AddTags(deck, 3, ("shape", "tag"));
        deck.Main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId1");

        using Load load = new(deck);
        load.ReadItems();
        var shapeData = new CustomDataNode(load.Presentation);
        load.ReadList("/ppt/slides/slide1.xml", shapeData);

        Assert.AreEqual(1, shapeData.Parts.Count);
        Assert.AreEqual("<one/>", shapeData.Parts[0].GetXml());
        Assert.AreEqual("tag", shapeData.Tags[0].Value);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_EmptyList_LeavesTheCustomDataEmpty()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\"><p:custDataLst/></p:presentation>");

        using Load load = new(deck);
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.IsTrue(target.IsEmpty);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ListWithNoEntries_AndUnknownChildren_ReadsNothing()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\"><p:custDataLst><p:other/><p:wrap><p:custData/></p:wrap></p:custDataLst></p:presentation>");

        using Load load = new(deck);
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.IsTrue(target.IsEmpty, "nested elements are not entries of the list");
        load.Sink.AssertNone();
    }

    // ---- reading: damage ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_EntryWithoutAnIdentifierOrWithAnUnknownOne_IsDroppedWithPS2104()
    {
        Deck deck = NewDeck(
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:custData/><p:custData r:id=\"rId77\"/><p:custData r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId1");
        AddItem(deck, 1, "<one/>");

        using Load load = new(deck);
        load.ReadItems();
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.AreEqual(1, target.Parts.Count);
        Assert.AreEqual("<one/>", target.Parts[0].GetXml());
        load.Sink.AssertCount("PS2104", 1);
        load.Sink.AssertCount(1);
    }

    [TestMethod]
    public void Read_EntryWhoseRelationshipLeadsToAnotherKindOfPart_IsDropped()
    {
        Deck deck = NewDeck(
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:custData r:id=\"rId1\"/><p:tags r:id=\"rId2\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId2");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        AddItem(deck, 1, "<one/>");
        AddTags(deck, 1, ("a", "1"));

        using Load load = new(deck);
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.IsTrue(target.IsEmpty, "a custData must lead to an item, and tags to a tags part");
        load.Sink.AssertCount("PS2102", 1);
        load.Sink.AssertCount(1);
    }

    [TestMethod]
    public void Read_EntryWhoseTargetIsMissing_IsDroppedWithoutASecondReport()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:custData r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "customXml", "../customXml/missing.xml", id: "rId1");

        using Load load = new(deck);
        int before = load.Sink.Count;
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.IsTrue(target.IsEmpty);
        Assert.AreEqual(before, load.Sink.Count, "the part graph reported the dangling relationship at load; the list does not report it again");
    }

    [TestMethod]
    public void Read_SecondTagsElement_IsIgnored()
    {
        Deck deck = NewDeck(
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/><p:tags r:id=\"rId2\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag2.xml", id: "rId2");
        AddTags(deck, 1, ("first", "1"));
        AddTags(deck, 2, ("second", "2"));

        using Load load = new(deck);
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.AreEqual(1, target.Tags.Count);
        Assert.AreEqual("first", target.Tags[0].Name);
    }

    [TestMethod]
    public void Read_BadTags_AreDroppedWithPS0720AndTheRestIsKept()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        deck.Builder.AddPart(
            "/ppt/tags/tag1.xml",
            TagsType,
            "<p:tagLst xmlns:p=\"" + P + "\"><p:tag name=\"keep\" val=\"1\"/><p:tag name=\"\" val=\"empty name\"/><p:tag name=\"keep\" val=\"dup\"/><p:tag val=\"no name\"/><p:tag name=\"novalue\"/><p:tag name=\"last\" val=\"2\"/></p:tagLst>");

        using Load load = new(deck);
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        string[] actual = [.. target.Tags.Select(static t => t.Name + "=" + t.Value)];
        CollectionAssert.AreEqual(s_keptTags, actual);
        load.Sink.AssertCount("PS0720", 1);
        load.Sink.AssertCount(1);
    }

    [TestMethod]
    public void Read_TagsPartWithAnotherRoot_ReadsAsNoTagsAndReportsPS2108()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        deck.Builder.AddPart("/ppt/tags/tag1.xml", TagsType, "<p:other xmlns:p=\"" + P + "\"><p:tag name=\"a\" val=\"b\"/></p:other>");

        using Load load = new(deck);
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.AreEqual(0, target.Tags.Count);
        load.Sink.AssertCount("PS2108", 1);
    }

    [TestMethod]
    public void Read_TagsPartThatIsNotWellFormed_ReportsPS2103AndKeepsWhatWasRead()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        deck.Builder.AddPart("/ppt/tags/tag1.xml", TagsType, "<p:tagLst xmlns:p=\"" + P + "\"><p:tag name=\"a\" val=\"1\"/><p:tag name=\"b\" val=\"2\"></p:tagLst>");

        using Load load = new(deck);
        CustomDataNode target = load.Presentation.CustomData;
        load.ReadList(Main, target);

        Assert.AreEqual("a", target.Tags[0].Name);
        load.Sink.AssertCount("PS2103", 1);
    }

    [TestMethod]
    public void Read_MoreTagsThanTheLimit_FailsWithTheLimitCode()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        AddTags(deck, 1, ("a", "1"), ("b", "2"), ("c", "3"));

        using Load load = new(deck, ResourceLimits.Server with { MaxTagsPerOwner = 2 });
        CustomDataNode target = load.Presentation.CustomData;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => load.ReadList(Main, target));
        Assert.AreEqual(LimitIds.MaxTagsPerOwner, exception.LimitId);
    }

    [TestMethod]
    public void Read_TagsPartThatTwoOwnersShare_IsReadIntoEachAndNoticedAsShared()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        deck.Main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId2");
        var slide = new BuilderPart(
            "/ppt/slides/slide1.xml",
            SlideType,
            "<p:sld xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:cSld><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:cSld></p:sld>");
        slide.AddRelationship(Odr + "tags", "../tags/tag1.xml", id: "rId1");
        deck.Builder.AddPart(slide);
        AddTags(deck, 1, ("shared", "1"));

        using Load load = new(deck);
        var slideModel = new Slide(load.Presentation);
        load.ReadList(Main, load.Presentation.CustomData);
        load.ReadList("/ppt/slides/slide1.xml", slideModel.CustomData);

        Assert.AreEqual("shared", load.Presentation.CustomData.Tags[0].Name);
        Assert.AreEqual("shared", slideModel.CustomData.Tags[0].Name);
        Assert.IsTrue(load.Tags.TryGet(load.Presentation.CustomData.Tags, out LoadedTags? first));
        Assert.IsTrue(load.Tags.TryGet(slideModel.CustomData.Tags, out LoadedTags? second));
        Assert.IsFalse(first!.Shared);
        Assert.IsTrue(second!.Shared);
    }

    [TestMethod]
    public void Read_ReaderNotOnACustDataList_Throws()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\"/>");

        using Load load = new(deck);
        PartGraphNode owner = load.Node(Main);
        using PptxPartReader reader = load.Context.OpenPart(owner.Part);
        _ = reader.MoveToContent();

        Assert.ThrowsExactly<ArgumentException>(() => CustomerDataMapper.Read(load.Context, reader, new CustomerDataReadScope(owner, load.Items, load.Tags), load.Presentation.CustomData));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomerDataMapper.Read(load.Context, reader, null!, load.Presentation.CustomData));
    }

    // ---- writing -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_EmptyOrMissingCustomData_PlansAndWritesNothing()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPlan items = CustomXmlMapper.Plan(presentation, new PartNameAllocator(), null);
        ImmutableArray<Relationship> relationships = [Theme()];

        CustomerDataPlan empty = CustomerDataMapper.Plan(presentation.CustomData, PartName.Parse(Main), relationships, items, new PartNameAllocator(), null);
        CustomerDataPlan none = CustomerDataMapper.Plan(null, PartName.Parse(Main), relationships, items, new PartNameAllocator(), null);

        foreach (CustomerDataPlan plan in new[] { empty, none })
        {
            Assert.IsNull(plan.Links);
            Assert.IsFalse(plan.HasContent);
            Assert.IsTrue(plan.Parts.IsEmpty);
            Assert.AreEqual(relationships, plan.Relationships);
        }

        Assert.AreEqual(string.Empty, WriteRoot(empty));
    }

    [TestMethod]
    public void Plan_PartsAndTags_AppendRelationshipsAndAllocateTheTagsPart()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add("<a/>");
        CustomXmlPart b = presentation.CustomXmlParts.Add("<b/>");
        CustomDataNode data = presentation.CustomData;
        data.AddPart(b);
        data.AddPart(a);
        data.Tags.Add("k1", "v1");
        data.Tags.Add("k2", "v<2>&\"");
        var names = new PartNameAllocator();
        CustomXmlPlan items = CustomXmlMapper.Plan(presentation, names, null);
        ImmutableArray<Relationship> relationships = [Theme()];

        CustomerDataPlan plan = CustomerDataMapper.Plan(data, PartName.Parse(Main), relationships, items, names, null);

        Assert.IsTrue(plan.HasContent);
        Assert.AreEqual(4, plan.Relationships.Length);
        Assert.AreEqual("rId1", plan.Relationships[0].Id);
        Relationship toB = plan.Relationships[1];
        Assert.AreEqual("rId2", toB.Id);
        Assert.AreEqual(Odr + "customXml", toB.Type);
        Assert.AreEqual("../customXml/item2.xml", toB.Target);
        Assert.AreEqual("rId3", plan.Relationships[2].Id);
        Assert.AreEqual("../customXml/item1.xml", plan.Relationships[2].Target);
        Relationship toTags = plan.Relationships[3];
        Assert.AreEqual("rId4", toTags.Id);
        Assert.AreEqual(Odr + "tags", toTags.Type);
        Assert.AreEqual("tags/tag1.xml", toTags.Target);
        Assert.AreEqual(PartName.Parse("/ppt/tags/tag1.xml"), toTags.ResolvedTarget);

        CustomDataPartContent tags = plan.Parts.Single();
        Assert.AreEqual("/ppt/tags/tag1.xml", tags.Entry.Name.Value);
        Assert.AreEqual(PartKind.Tags, tags.Entry.Kind);
        Assert.AreEqual(TagsType, tags.Entry.Part.ContentType);
        Assert.IsNull(tags.Entry.Part.Source);
        Assert.AreEqual(
            Declaration + "<p:tagLst xmlns:p=\"" + P + "\"><p:tag name=\"k1\" val=\"v1\" /><p:tag name=\"k2\" val=\"v&lt;2&gt;&amp;&quot;\" /></p:tagLst>",
            Encoding.UTF8.GetString(WriteOf(tags)));

        Assert.AreEqual(
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:custData r:id=\"rId2\" /><p:custData r:id=\"rId3\" /><p:tags r:id=\"rId4\" /></p:custDataLst></p:presentation>",
            WriteRoot(plan, includeDeclaration: false));
    }

    [TestMethod]
    public void Plan_ExistingRelationships_KeepTheirIdentifiers()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add("<a/>");
        presentation.CustomData.AddPart(a);
        CustomXmlPlan items = CustomXmlMapper.Plan(presentation, new PartNameAllocator(), null);
        var existing = new Relationship("rId8", Odr + "customXml", "../customXml/item1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/customXml/item1.xml") };
        ImmutableArray<Relationship> relationships = [Theme(), existing];

        CustomerDataPlan plan = CustomerDataMapper.Plan(presentation.CustomData, PartName.Parse(Main), relationships, items, new PartNameAllocator(), null);
        CustomerDataPlan again = CustomerDataMapper.Plan(presentation.CustomData, PartName.Parse(Main), plan.Relationships, items, new PartNameAllocator(), null);

        Assert.AreEqual(relationships, plan.Relationships, "nothing is added when the relationship exists");
        Assert.AreEqual("rId8", plan.Links!.CustomXmlIds.Single());
        Assert.AreEqual(plan.Relationships, again.Relationships);
    }

    [TestMethod]
    public void Plan_PartsOfADifferentSlideOwner_ResolveThroughTheOwnersRelativeTargets()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add("<a/>");
        var shapeData = new CustomDataNode(presentation);
        shapeData.AddPart(a);
        shapeData.Tags.Add("s", "t");
        var names = new PartNameAllocator();
        CustomXmlPlan items = CustomXmlMapper.Plan(presentation, names, null);

        CustomerDataPlan plan = CustomerDataMapper.Plan(shapeData, PartName.Parse("/ppt/slides/slide4.xml"), [], items, names, null);

        Assert.AreEqual("../../customXml/item1.xml", plan.Relationships[0].Target);
        Assert.AreEqual("../tags/tag1.xml", plan.Relationships[1].Target);
        Assert.AreEqual("rId1", plan.Links!.CustomXmlIds.Single());
        Assert.AreEqual("rId2", plan.Links.TagsId);
    }

    [TestMethod]
    public void Plan_PartThatThePresentationNoLongerHolds_IsNotReferenced()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add("<a/>");
        var names = new PartNameAllocator();
        CustomXmlPlan items = CustomXmlMapper.Plan(presentation, names, null);
        Presentation other = NewPresentation();
        CustomXmlPart foreign = other.CustomXmlParts.Add("<x/>");
        var shapeData = new CustomDataNode(presentation);
        shapeData.AddPart(a);

        // The plan knows only the parts of its presentation; a part it does not know gets no relationship.
        Assert.IsFalse(items.TryGetItemName(foreign, out _));
        CustomerDataPlan plan = CustomerDataMapper.Plan(shapeData, PartName.Parse(Main), [], items, names, null);
        Assert.AreEqual(1, plan.Links!.CustomXmlIds.Length);
    }

    [TestMethod]
    public void Plan_LoadedTagsAsRead_KeepTheNameAndAreNotChanged_AndEditedTagsAre()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag5.xml", id: "rId1");
        AddTags(deck, 5, ("a", "1"), ("b", "2"));

        using Load load = new(deck);
        CustomDataNode data = load.Presentation.CustomData;
        load.ReadList(Main, data);
        CustomXmlPlan items = CustomXmlMapper.Plan(load.Presentation, new PartNameAllocator(), null);
        PartNameAllocator names = load.Reserved();
        ImmutableArray<Relationship> relationships = [.. load.Node(Main).Part.Relationships];

        CustomerDataPlan same = CustomerDataMapper.Plan(data, PartName.Parse(Main), relationships, items, names, load.Tags);

        CustomDataPartContent kept = same.Parts.Single();
        Assert.AreEqual("/ppt/tags/tag5.xml", kept.Entry.Name.Value);
        Assert.AreEqual(PartName.Parse("/ppt/tags/tag5.xml"), kept.Entry.Part.Source);
        Assert.IsFalse(kept.Entry.Part.ContentChanged);
        Assert.AreEqual(relationships.Length, same.Relationships.Length, "the relationship exists already");
        Assert.AreEqual("rId1", same.Links!.TagsId);

        data.Tags.Add("c", "3");
        CustomerDataPlan edited = CustomerDataMapper.Plan(data, PartName.Parse(Main), relationships, items, load.Reserved(), load.Tags);
        Assert.IsTrue(edited.Parts.Single().Entry.Part.ContentChanged);
        Assert.AreEqual("/ppt/tags/tag5.xml", edited.Parts.Single().Entry.Name.Value);
        StringAssert.Contains(Encoding.UTF8.GetString(WriteOf(edited.Parts.Single())), "<p:tag name=\"c\" val=\"3\" />");
    }

    [TestMethod]
    public void Plan_TagsPartThatTwoOwnersShared_IsWrittenAsOnePartForEachOwner()
    {
        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        deck.Main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId2");
        var slide = new BuilderPart("/ppt/slides/slide1.xml", SlideType, "<p:sld xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:cSld><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:cSld></p:sld>");
        slide.AddRelationship(Odr + "tags", "../tags/tag1.xml", id: "rId1");
        deck.Builder.AddPart(slide);
        AddTags(deck, 1, ("shared", "1"));

        using Load load = new(deck);
        var slideModel = new Slide(load.Presentation);
        load.ReadList(Main, load.Presentation.CustomData);
        load.ReadList("/ppt/slides/slide1.xml", slideModel.CustomData);
        CustomXmlPlan items = CustomXmlMapper.Plan(load.Presentation, new PartNameAllocator(), null);
        PartNameAllocator names = load.Reserved();

        CustomerDataPlan first = CustomerDataMapper.Plan(load.Presentation.CustomData, PartName.Parse(Main), [], items, names, load.Tags);
        CustomerDataPlan second = CustomerDataMapper.Plan(slideModel.CustomData, PartName.Parse("/ppt/slides/slide1.xml"), [], items, names, load.Tags);

        Assert.AreEqual("/ppt/tags/tag1.xml", first.Parts.Single().Entry.Name.Value);
        Assert.AreNotEqual(first.Parts.Single().Entry.Name, second.Parts.Single().Entry.Name, "each owner has its own tags part");
        Assert.IsNull(second.Parts.Single().Entry.Part.Source, "the second owner's part is new");
    }

    [TestMethod]
    public void TagsPart_WrittenAndReadBack_GivesTheSameTagsIncludingTextXmlCannotHold()
    {
        Presentation presentation = NewPresentation();
        CustomDataNode data = presentation.CustomData;
        data.Tags.Add("plain", "x");
        data.Tags.Add("ctl", "a\u0001b");
        data.Tags.Add("uni", "\u00E9\u4E2D");
        CustomXmlPlan items = CustomXmlMapper.Plan(presentation, new PartNameAllocator(), null);
        CustomerDataPlan plan = CustomerDataMapper.Plan(data, PartName.Parse(Main), [], items, new PartNameAllocator(), null);

        Deck deck = NewDeck("<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:custDataLst><p:tags r:id=\"rId1\"/></p:custDataLst></p:presentation>");
        deck.Main.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId1");
        deck.Builder.AddPart("/ppt/tags/tag1.xml", TagsType, WriteOf(plan.Parts.Single()));

        using Load load = new(deck);
        CustomDataNode read = load.Presentation.CustomData;
        load.ReadList(Main, read);

        load.Sink.AssertNone();
        string text = Encoding.UTF8.GetString(WriteOf(plan.Parts.Single()));
        StringAssert.Contains(text, "val=\"a_x0001_b\"");
        Assert.AreEqual(3, read.Tags.Count);
        Assert.AreEqual("\u00E9\u4E2D", read.Tags[2].Value);
        Assert.AreEqual("x", read.Tags[0].Value);
    }

    [TestMethod]
    public void WriteAndPlan_NullArguments_Throw()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPlan items = CustomXmlMapper.Plan(presentation, new PartNameAllocator(), null);

        Assert.ThrowsExactly<ArgumentNullException>(() => CustomerDataMapper.Plan(null, PartName.Parse(Main), [], null!, new PartNameAllocator(), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomerDataMapper.Plan(null, PartName.Parse(Main), [], items, null!, null));
        Assert.ThrowsExactly<ArgumentException>(() => CustomerDataMapper.Plan(null, PartName.Parse(Main), default, items, new PartNameAllocator(), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomerDataMapper.UseNamespaces(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomerDataMapper.Write(null!, new CustomerDataLinks([], null)));
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Relationship Theme()
    {
        return new Relationship("rId1", Odr + "theme", "theme/theme1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/theme/theme1.xml") };
    }

    private static Deck NewDeck(string mainXml)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var main = new BuilderPart(Main, PresentationType, mainXml);
        builder.AddPart(main);
        return new Deck(builder, main);
    }

    private static void AddItem(Deck deck, int number, string xml)
    {
        deck.Builder.AddPart("/customXml/item" + number + ".xml", "application/xml", xml);
    }

    private static void AddTags(Deck deck, int number, params (string Name, string Value)[] tags)
    {
        var text = new StringBuilder("<p:tagLst xmlns:p=\"" + P + "\">");
        foreach ((string name, string value) in tags)
        {
            text.Append("<p:tag name=\"").Append(name).Append("\" val=\"").Append(value).Append("\"/>");
        }

        deck.Builder.AddPart("/ppt/tags/tag" + number + ".xml", TagsType, text.Append("</p:tagLst>").ToString());
    }

    private static byte[] WriteOf(CustomDataPartContent part)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        part.Write(stream, scope, OoxmlConformance.Transitional);
        return stream.ToArray();
    }

    // Writes the list of a plan inside a bare p:presentation root; an empty string when the plan writes nothing.
    private static string WriteRoot(CustomerDataPlan plan, bool includeDeclaration = true)
    {
        if (!plan.HasContent)
        {
            return string.Empty;
        }

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, Main))
        {
            var order = new NamespaceOrder("p", P);
            CustomerDataMapper.UseNamespaces(order);
            writer.StartRoot("presentation", order);
            CustomerDataMapper.Write(writer, plan);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        return includeDeclaration ? text : text[Declaration.Length..];
    }

    private sealed record Deck(OpcBuilder Builder, BuilderPart Main);

    // One load: the package with its part graph, a read context, a new presentation, and what the mappers remember.
    private sealed class Load : IDisposable
    {
        private readonly MemoryStream _source;

        public Load(Deck deck, ResourceLimits? limits = null)
        {
            _source = new MemoryStream(deck.Builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Parts = PartDispatcher.DispatchAll(Graph, Scope);
            Context = new PptxReadContext(Scope);
            Presentation = NewPresentation();
            Items = new CustomXmlSources();
            Tags = new TagsSources();
            Sink.Clear();
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public IReadOnlyList<DispatchedPart> Parts { get; }

        public PptxReadContext Context { get; }

        public Presentation Presentation { get; }

        public CustomXmlSources Items { get; private set; }

        public TagsSources Tags { get; }

        public void ReadItems()
        {
            Items = CustomXmlMapper.Read(Context, Parts, Presentation);
            Sink.Clear();
        }

        public PartGraphNode Node(string name)
        {
            return Graph.Nodes.Single(n => n.Name == PartName.Parse(name));
        }

        // The names of every part of the source package, as a save reserves them before it plans new parts.
        public PartNameAllocator Reserved()
        {
            var names = new PartNameAllocator();
            foreach (PartGraphNode node in Graph.Nodes)
            {
                _ = names.Reserve(node.Name);
            }

            return names;
        }

        // Moves a reader of the owner part to its p:custDataLst and reads the list into the customer data.
        public void ReadList(string owner, CustomDataNode target)
        {
            PartGraphNode node = Node(owner);
            using PptxPartReader reader = Context.OpenPart(node.Part);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "custDataLst")
                {
                    CustomerDataMapper.Read(Context, reader, new CustomerDataReadScope(node, Items, Tags), target);
                    return;
                }
            }

            Assert.Fail("The part has no p:custDataLst.");
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
