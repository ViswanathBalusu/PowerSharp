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
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the mapping of custom XML item parts (T07.17.04, SR-DOM-070, FR-DOM-200, FR-DOM-202, FR-DOM-204, FR-DOM-207): items and their properties parts read into the
/// blob store without being parsed, malformed items kept as bytes with PS0715, the item ID and schema references, the plan of a save and the properties part it writes.
/// Packages are built with the independent <see cref="OpcBuilder"/>; every expected value is written out from ECMA-376 Part 1 section 22.5 and the parts built in the test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-070")]
[Requirement("FR-DOM-207")]
public sealed class CustomXmlMapperTests
{
    // The seed and the first custom XML item GUID of DeterministicIdsTests, computed there independently with SHA-1.
    private static readonly Guid s_seed = new("00112233-4455-6677-8899-aabbccddeeff");
    private static readonly Guid s_first = new("ec07863d-1d55-5885-9040-2bfb6623b3cd");

    private static readonly Guid s_id1 = new("a0000001-0000-4000-8000-000000000001");
    private static readonly Guid s_id2 = new("a0000002-0000-4000-8000-000000000002");
    private static readonly string[] s_twoReferences = ["urn:schema:two", "urn:schema:one"];
    private static readonly string[] s_oneReference = ["urn:s"];
    private static readonly string[] s_secondItemNames = ["/customXml/item2.xml", "/customXml/itemProps2.xml"];
    private static readonly string[] s_twoWrittenReferences = ["urn:s1", "urn:s2"];

    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string PropertiesType = "application/vnd.openxmlformats-officedocument.customXmlProperties+xml";
    private const string Ds = "http://schemas.openxmlformats.org/officeDocument/2006/customXml";
    private const string Main = "/ppt/presentation.xml";
    private const string DataA = "<a:data xmlns:a=\"urn:test:a\"><a:v>1</a:v></a:data>";

    // ---- reading -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ItemWithProperties_MapsTheItemIdAndTheSchemaReferencesInOrder()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes(DataA), Props(s_id1, "urn:schema:two", "urn:schema:one"));

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        Assert.AreEqual(1, sources.Count);
        CustomXmlPart part = load.Presentation.CustomXmlParts[0];
        Assert.AreEqual(1, load.Presentation.CustomXmlParts.Count);
        Assert.AreEqual(s_id1, part.ItemId);
        CollectionAssert.AreEqual(s_twoReferences, part.SchemaReferences.ToArray());
        Assert.AreEqual(DataA, part.GetXml());
        Assert.AreEqual(new XmlQualifiedName("data", "urn:test:a"), part.RootElement);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ItemBytes_AreStoredExactlyAsThePackageHoldsThem()
    {
        // UTF-16 little endian with a byte order mark and a declaration that names the encoding: nothing may be re-encoded or normalized (FR-DOM-201).
        string text = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<r xmlns=\"urn:t\">\u00E9\u4E2D</r>";
        byte[] bytes = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)];
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, bytes, Props(s_id1));

        using Load load = new(builder);
        _ = load.ReadItems();

        CustomXmlPart part = load.Presentation.CustomXmlParts[0];
        CollectionAssert.AreEqual(bytes, part.Data.ToArray());
        Assert.AreEqual(text, part.GetXml());
        Assert.AreEqual(new XmlQualifiedName("r", "urn:t"), part.RootElement);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ItemWithoutPropertiesPart_GetsTheNextDeterministicItemId()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes(DataA), null);

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        CustomXmlPart part = load.Presentation.CustomXmlParts[0];
        Assert.AreEqual(s_first, part.ItemId);
        Assert.IsEmpty(part.SchemaReferences);
        Assert.IsTrue(sources.TryGetSource(part, out LoadedCustomXml? loaded));
        Assert.IsNull(loaded!.Properties);
        Assert.IsNull(loaded.FileItemId);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_Items_AreListedInThePartGraphOrderAndFoundByTheNameOfTheirItemPart()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 2, Encoding.UTF8.GetBytes("<two/>"), Props(s_id2));
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), Props(s_id1));

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        // The main part relates item2 first, so it is first in the graph and in the collection.
        CollectionAssert.AreEqual(new[] { s_id2, s_id1 }, load.Presentation.CustomXmlParts.Select(static p => p.ItemId).ToArray());
        Assert.IsTrue(sources.TryGetPart(PartName.Parse("/customXml/item1.xml"), out CustomXmlPart? one));
        Assert.AreEqual("<one/>", one!.GetXml());
        Assert.IsFalse(sources.TryGetPart(PartName.Parse("/customXml/item9.xml"), out _));
        Assert.AreSame(load.Presentation.CustomXmlParts[0], sources.Parts[0]);
    }

    [TestMethod]
    public void Read_ItemThatIsNotWellFormed_IsKeptAsBytesAndReportedOncePerItem()
    {
        byte[] damaged = Encoding.UTF8.GetBytes("<a><b></a>");
        byte[] notXml = Encoding.UTF8.GetBytes("not xml at all");
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, damaged, Props(s_id1));
        AddItem(builder, main, 2, notXml, Props(s_id2));
        AddItem(builder, main, 3, Encoding.UTF8.GetBytes(DataA), null);

        using Load load = new(builder);
        _ = load.ReadItems();

        CustomXmlPartCollection parts = load.Presentation.CustomXmlParts;
        Assert.AreEqual(3, parts.Count);
        CollectionAssert.AreEqual(damaged, parts[0].Data.ToArray());
        CollectionAssert.AreEqual(notXml, parts[1].Data.ToArray());
        Assert.AreEqual(new XmlQualifiedName("a"), parts[0].RootElement, "the root start tag can be read even though the document is damaged");
        Assert.AreEqual(s_id1, parts[0].ItemId, "the ID of a damaged item still comes from its properties part");
        Assert.AreEqual(new XmlQualifiedName("data", "urn:test:a"), parts[2].RootElement);
        load.Sink.AssertCount("PS0715", 2);
        load.Sink.AssertCount(2);
        load.Sink.AssertLocations("PS0715", new DiagnosticLocation(PartName: "/customXml/item1.xml"), new DiagnosticLocation(PartName: "/customXml/item2.xml"));
    }

    [TestMethod]
    public void Read_ItemWithADocumentTypeDeclarationOrAForbiddenCharacter_IsMalformed()
    {
        byte[] dtd = Encoding.UTF8.GetBytes("<!DOCTYPE r [<!ENTITY e \"x\">]><r>&e;</r>");
        byte[] control = [.. Encoding.UTF8.GetBytes("<r>"), 0x01, .. Encoding.UTF8.GetBytes("</r>")];
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, dtd, null);
        AddItem(builder, main, 2, control, null);

        using Load load = new(builder);
        _ = load.ReadItems();

        Assert.AreEqual(2, load.Presentation.CustomXmlParts.Count);
        CollectionAssert.AreEqual(dtd, load.Presentation.CustomXmlParts[0].Data.ToArray());
        CollectionAssert.AreEqual(control, load.Presentation.CustomXmlParts[1].Data.ToArray());
        load.Sink.AssertCount("PS0715", 2);
        load.Sink.AssertCount(2);
    }

    [TestMethod]
    public void Read_DuplicateItemId_ReplacesTheLaterWithADeterministicIdAndReports()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), Props(s_id1));
        AddItem(builder, main, 2, Encoding.UTF8.GetBytes("<two/>"), Props(s_id1));

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        CustomXmlPartCollection parts = load.Presentation.CustomXmlParts;
        Assert.AreEqual(s_id1, parts[0].ItemId);
        Assert.AreEqual(s_first, parts[1].ItemId);
        load.Sink.AssertCount("PS0715", 1);

        // The memory of the load keeps the ID that the file had, so that the save knows that the file's properties part is wrong for the part.
        Assert.IsTrue(sources.TryGetSource(parts[1], out LoadedCustomXml? loaded));
        Assert.AreEqual(s_id1, loaded!.FileItemId);
    }

    [TestMethod]
    public void Read_PropertiesPartThatTwoItemsShare_BelongsToTheFirstItem()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        BuilderPart first = AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), Props(s_id1));
        main.AddRelationship(Odr + "customXml", "../customXml/item2.xml");
        var second = new BuilderPart("/customXml/item2.xml", "application/xml", "<two/>");
        second.AddRelationship(Odr + "customXmlProps", "itemProps1.xml");
        builder.AddPart(second);
        Assert.IsNotNull(first);

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        CustomXmlPartCollection parts = load.Presentation.CustomXmlParts;
        Assert.IsTrue(sources.TryGetSource(parts[0], out LoadedCustomXml? loadedFirst));
        Assert.IsTrue(sources.TryGetSource(parts[1], out LoadedCustomXml? loadedSecond));
        Assert.AreEqual(PartName.Parse("/customXml/itemProps1.xml"), loadedFirst!.Properties);
        Assert.IsNull(loadedSecond!.Properties);
        Assert.AreEqual(s_first, parts[1].ItemId, "the ID is a duplicate, so the later item gets a new one");
        load.Sink.AssertCount("PS0715", 1);
    }

    [TestMethod]
    public void Read_PropertiesPartWithAnotherRoot_IsReportedAndTheItemGetsAnId()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), "<ds:other xmlns:ds=\"" + Ds + "\"/>");

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        CustomXmlPart part = load.Presentation.CustomXmlParts[0];
        Assert.AreEqual(s_first, part.ItemId);
        load.Sink.AssertCount("PS2108", 1);
        Assert.IsTrue(sources.TryGetSource(part, out LoadedCustomXml? loaded));
        Assert.AreEqual(PartName.Parse("/customXml/itemProps1.xml"), loaded!.Properties, "the part is still the item's own");
        Assert.IsNull(loaded.FileItemId);
    }

    [TestMethod]
    public void Read_PropertiesPartThatIsNotWellFormed_IsReportedAndTheItemGetsAnId()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), "<ds:datastoreItem xmlns:ds=\"" + Ds + "\"><ds:schemaRefs></ds:datastoreItem>");

        using Load load = new(builder);
        _ = load.ReadItems();

        Assert.AreEqual(s_first, load.Presentation.CustomXmlParts[0].ItemId);
        Assert.IsEmpty(load.Presentation.CustomXmlParts[0].SchemaReferences);
        load.Sink.AssertCount("PS2103", 1);
        load.Sink.AssertLocations("PS2103", new DiagnosticLocation(PartName: "/customXml/itemProps1.xml", Line: 1, Column: 111));
    }

    [TestMethod]
    public void Read_ItemIdThatIsNotAGuid_IsReportedAndTheItemGetsAnId()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), PropsText("{not-a-guid}"));

        using Load load = new(builder);
        _ = load.ReadItems();

        Assert.AreEqual(s_first, load.Presentation.CustomXmlParts[0].ItemId);
        load.Sink.AssertCount("PS0415", 1);
    }

    [TestMethod]
    public void Read_PropertiesWithUnqualifiedAttributesAndAUnbracedGuid_AreAccepted()
    {
        // Some producers leave the attributes of ds:datastoreItem and ds:schemaRef unqualified.
        string props = "<ds:datastoreItem itemID=\"{A0000001-0000-4000-8000-000000000001}\" xmlns:ds=\"" + Ds + "\">"
            + "<ds:schemaRefs><ds:schemaRef uri=\"urn:s\"/><ds:schemaRef/></ds:schemaRefs></ds:datastoreItem>";
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), props);

        using Load load = new(builder);
        _ = load.ReadItems();

        CustomXmlPart part = load.Presentation.CustomXmlParts[0];
        Assert.AreEqual(s_id1, part.ItemId);
        CollectionAssert.AreEqual(s_oneReference, part.SchemaReferences.ToArray(), "a schemaRef without a uri is not a reference");
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ItemLongerThanTheLimit_FailsWithTheLimitCodeBeforeItIsStored()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<r>" + new string('x', 100) + "</r>"), null);

        using Load load = new(builder, ResourceLimits.Server with { MaxCustomXmlPartBytes = 50 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => load.ReadItems());
        Assert.AreEqual(LimitIds.MaxCustomXmlPartBytes, exception.LimitId);
        Assert.AreEqual(0, load.Presentation.CustomXmlParts.Count);
    }

    [TestMethod]
    public void Read_MoreItemsThanTheLimit_FailsWithTheLimitCode()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<a/>"), null);
        AddItem(builder, main, 2, Encoding.UTF8.GetBytes("<b/>"), null);

        using Load load = new(builder, ResourceLimits.Server with { MaxCustomXmlParts = 1 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => load.ReadItems());
        Assert.AreEqual(LimitIds.MaxCustomXmlParts, exception.LimitId);
    }

    [TestMethod]
    public void Read_IgnoresPartsOfOtherKinds_AndAPackageWithoutItemsReadsNothing()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        main.AddRelationship(Odr + "tags", "tags/tag1.xml");
        builder.AddPart(new BuilderPart("/ppt/tags/tag1.xml", "application/vnd.openxmlformats-officedocument.presentationml.tags+xml", "<p:tagLst xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>"));

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        Assert.AreEqual(0, sources.Count);
        Assert.AreEqual(0, load.Presentation.CustomXmlParts.Count);
    }

    [TestMethod]
    public void Read_WithATracker_RegistersEachPartSoThatAnEditMarksItsItemPartAndNotTheMainPart()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), Props(s_id1));
        AddItem(builder, main, 2, Encoding.UTF8.GetBytes("<two/>"), Props(s_id2));

        using Load load = new(builder);
        using var tracker = SourcePartTracker.RegisterGraph(load.Graph);
        _ = load.ReadItems(tracker);
        tracker.Attach(load.Presentation);

        load.Presentation.CustomXmlParts[1].SetXml("<changed/>");

        CollectionAssert.AreEqual(new[] { PartName.Parse("/customXml/item2.xml") }, tracker.DirtyParts.ToArray());
        Assert.IsFalse(tracker.IsDirty(PartName.Parse(Main)));
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        (OpcBuilder builder, _) = NewDeck();
        using Load load = new(builder);

        Assert.ThrowsExactly<ArgumentNullException>(() => CustomXmlMapper.Read(null!, load.Parts, load.Presentation));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomXmlMapper.Read(load.Context, null!, load.Presentation));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomXmlMapper.Read(load.Context, load.Parts, null!));
    }

    // ---- writing -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WriteProperties_WritesTheItemIdAndTheSchemaReferencesInOrder()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();

        CustomXmlMapper.WriteProperties(s_id1, ["urn:schema:b", "urn:schema:a&b"], stream, scope, "/customXml/itemProps1.xml");

        string expected = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<ds:datastoreItem xmlns:ds=\"" + Ds + "\" ds:itemID=\"{A0000001-0000-4000-8000-000000000001}\">"
            + "<ds:schemaRefs><ds:schemaRef ds:uri=\"urn:schema:b\" /><ds:schemaRef ds:uri=\"urn:schema:a&amp;b\" /></ds:schemaRefs></ds:datastoreItem>";
        Assert.AreEqual(expected, Encoding.UTF8.GetString(stream.ToArray()));
    }

    [TestMethod]
    public void WriteProperties_WithoutSchemaReferences_WritesAnEmptySchemaRefsElement()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();

        CustomXmlMapper.WriteProperties(s_id2, default, stream, scope, "/customXml/itemProps1.xml");

        string expected = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<ds:datastoreItem xmlns:ds=\"" + Ds + "\" ds:itemID=\"{A0000002-0000-4000-8000-000000000002}\"><ds:schemaRefs /></ds:datastoreItem>";
        Assert.AreEqual(expected, Encoding.UTF8.GetString(stream.ToArray()));
    }

    [TestMethod]
    public void Plan_NewParts_TakeTheNextFreeNamesAndAreWrittenFromTheModel()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart first = presentation.CustomXmlParts.Add(s_id1, "<one xmlns=\"urn:one\"/>");
        first.SetSchemaReferences(["urn:s"]);
        CustomXmlPart second = presentation.CustomXmlParts.Add(s_id2, "<?xml version=\"1.0\"?><two/>");
        var names = new PartNameAllocator();

        CustomXmlPlan plan = CustomXmlMapper.Plan(presentation, names, null);

        Assert.AreEqual(2, plan.Count);
        string[] expectedNames = ["/customXml/item1.xml", "/customXml/itemProps1.xml", "/customXml/item2.xml", "/customXml/itemProps2.xml"];
        CollectionAssert.AreEqual(expectedNames, plan.Parts.Select(static p => p.Entry.Name.Value).ToArray());
        PartKind[] expectedKinds = [PartKind.CustomXmlItem, PartKind.CustomXmlProperties, PartKind.CustomXmlItem, PartKind.CustomXmlProperties];
        CollectionAssert.AreEqual(expectedKinds, plan.Parts.Select(static p => p.Entry.Kind).ToArray());
        Assert.IsTrue(plan.TryGetItemName(second, out PartName secondName));
        Assert.AreEqual("/customXml/item2.xml", secondName.Value);

        PlannedPart item = plan.Parts[0].Entry.Part;
        Assert.AreEqual("application/xml", item.ContentType);
        Assert.IsNull(item.Source, "a new part has no source");
        Relationship toProperties = item.Relationships.Single();
        Assert.AreEqual("rId1", toProperties.Id);
        Assert.AreEqual(Odr + "customXmlProps", toProperties.Type);
        Assert.AreEqual("itemProps1.xml", toProperties.Target);
        Assert.AreEqual(PartName.Parse("/customXml/itemProps1.xml"), toProperties.ResolvedTarget);
        Assert.AreEqual(PropertiesType, plan.Parts[1].Entry.Part.ContentType);
        Assert.IsTrue(plan.Parts[1].Entry.Part.Relationships.IsEmpty);

        Assert.AreEqual("<one xmlns=\"urn:one\"/>", Encoding.UTF8.GetString(WriteOf(plan.Parts[0])));
        string properties = Encoding.UTF8.GetString(WriteOf(plan.Parts[1]));
        StringAssert.Contains(properties, "ds:itemID=\"{A0000001-0000-4000-8000-000000000001}\"");
        StringAssert.Contains(properties, "<ds:schemaRef ds:uri=\"urn:s\" />");
        Assert.AreEqual("<?xml version=\"1.0\"?><two/>", Encoding.UTF8.GetString(WriteOf(plan.Parts[2])));
        Assert.IsNotNull(first);
    }

    [TestMethod]
    public void Plan_LoadedPartsAsRead_KeepTheirNamesAndAreCopiedVerbatimByThePlanner()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        byte[] bytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<one/>")];
        AddItem(builder, main, 7, bytes, Props(s_id1, "urn:s"));

        using Load load = new(builder);
        using var tracker = SourcePartTracker.RegisterGraph(load.Graph);
        CustomXmlSources sources = load.ReadItems(tracker);
        tracker.Attach(load.Presentation);
        PartNameAllocator names = load.Reserved();

        CustomXmlPlan plan = CustomXmlMapper.Plan(load.Presentation, names, sources);

        Assert.AreEqual("/customXml/item7.xml", plan.Parts[0].Entry.Name.Value);
        Assert.AreEqual("/customXml/itemProps7.xml", plan.Parts[1].Entry.Name.Value);
        Assert.AreEqual(PartName.Parse("/customXml/item7.xml"), plan.Parts[0].Entry.Part.Source);
        Assert.IsFalse(plan.Parts[0].Entry.Part.ContentChanged);
        Assert.IsFalse(plan.Parts[1].Entry.Part.ContentChanged);
        Assert.AreEqual("rId1", plan.Parts[0].Entry.Part.Relationships.Single().Id, "the relationship keeps its identifier");
        CollectionAssert.AreEqual(bytes, WriteOf(plan.Parts[0]));

        DirtyPartPlan decisions = load.Decide(tracker, plan);
        AssertVerbatim(decisions, "/customXml/item7.xml", "/customXml/itemProps7.xml", Main);
        Assert.IsTrue(decisions.TryGetPart(PartName.Parse("/customXml/item7.xml"), out PartDecision? item));
        Assert.IsTrue(item!.Relationships!.Value.IsVerbatim, "the relationship set of the item did not change");
    }

    [TestMethod]
    public void Plan_ChangedContent_MarksOnlyThePartThatChanged()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), Props(s_id1, "urn:s"));

        using Load load = new(builder);
        using var tracker = SourcePartTracker.RegisterGraph(load.Graph);
        CustomXmlSources sources = load.ReadItems(tracker);
        tracker.Attach(load.Presentation);
        CustomXmlPart part = load.Presentation.CustomXmlParts[0];

        // The data changes: the item is written from the blob store, the properties part is still as read.
        part.SetXml("<changed/>");
        CustomXmlPlan dataChanged = CustomXmlMapper.Plan(load.Presentation, load.Reserved(), sources);
        Assert.IsTrue(dataChanged.Parts[0].Entry.Part.ContentChanged);
        Assert.IsFalse(dataChanged.Parts[1].Entry.Part.ContentChanged);
        Assert.AreEqual("<changed/>", Encoding.UTF8.GetString(WriteOf(dataChanged.Parts[0])));
        DirtyPartPlan first = load.Decide(tracker, dataChanged);
        Assert.AreEqual(RewriteReason.ModelChanged, Decision(first, "/customXml/item1.xml").Reason);
        Assert.IsTrue(Decision(first, "/customXml/itemProps1.xml").IsVerbatim);
        Assert.IsTrue(Decision(first, Main).IsVerbatim, "an edit of a custom XML part does not touch the main part");

        // The schema references change: only the properties part is written again.
        part.SetXml("<one/>");
        part.SetSchemaReferences(["urn:other"]);
        CustomXmlPlan referencesChanged = CustomXmlMapper.Plan(load.Presentation, load.Reserved(), sources);
        Assert.IsFalse(referencesChanged.Parts[0].Entry.Part.ContentChanged, "the bytes are the ones that were read again");
        Assert.IsTrue(referencesChanged.Parts[1].Entry.Part.ContentChanged);
        StringAssert.Contains(Encoding.UTF8.GetString(WriteOf(referencesChanged.Parts[1])), "ds:uri=\"urn:other\"");

        // The item ID changes.
        part.SetSchemaReferences(["urn:s"]);
        Assert.IsFalse(CustomXmlMapper.Plan(load.Presentation, load.Reserved(), sources).Parts[1].Entry.Part.ContentChanged);
        part.ItemId = s_id2;
        CustomXmlPlan idChanged = CustomXmlMapper.Plan(load.Presentation, load.Reserved(), sources);
        Assert.IsTrue(idChanged.Parts[1].Entry.Part.ContentChanged);
        StringAssert.Contains(Encoding.UTF8.GetString(WriteOf(idChanged.Parts[1])), "{A0000002-0000-4000-8000-000000000002}");
    }

    [TestMethod]
    public void Plan_PartOfADuplicateOrDamagedPropertiesPart_WritesThePropertiesAgain()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), Props(s_id1));
        AddItem(builder, main, 2, Encoding.UTF8.GetBytes("<two/>"), Props(s_id1));
        AddItem(builder, main, 3, Encoding.UTF8.GetBytes("<three/>"), "<ds:datastoreItem xmlns:ds=\"" + Ds + "\"><ds:schemaRefs></ds:datastoreItem>");

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        CustomXmlPlan plan = CustomXmlMapper.Plan(load.Presentation, load.Reserved(), sources);

        Assert.IsFalse(plan.Parts[1].Entry.Part.ContentChanged, "the first item's properties part is as read");
        Assert.IsTrue(plan.Parts[3].Entry.Part.ContentChanged, "the item got a new ID, which the file's properties part does not have");
        Assert.IsTrue(plan.Parts[5].Entry.Part.ContentChanged, "a properties part that could not be read is not copied");
    }

    [TestMethod]
    public void Plan_LoadedItemWithoutProperties_GetsANewPropertiesPartAndARelationshipToIt()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), null);

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();

        CustomXmlPlan plan = CustomXmlMapper.Plan(load.Presentation, load.Reserved(), sources);

        Assert.AreEqual("/customXml/item1.xml", plan.Parts[0].Entry.Name.Value);
        Assert.AreEqual("/customXml/itemProps1.xml", plan.Parts[1].Entry.Name.Value);
        Assert.IsNull(plan.Parts[1].Entry.Part.Source);
        Assert.AreEqual(PartName.Parse("/customXml/itemProps1.xml"), plan.Parts[0].Entry.Part.Relationships.Single().ResolvedTarget);
    }

    [TestMethod]
    public void Plan_PartAddedAfterTheLoad_TakesAFreeNumberAndNeverOneThatALaterLoadedPartKeeps()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), Props(s_id1));
        AddItem(builder, main, 3, Encoding.UTF8.GetBytes("<three/>"), Props(s_id2));

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();
        _ = load.Presentation.CustomXmlParts.Add("<new/>");

        CustomXmlPlan plan = CustomXmlMapper.Plan(load.Presentation, load.Reserved(), sources);

        string[] expected = ["/customXml/item1.xml", "/customXml/itemProps1.xml", "/customXml/item3.xml", "/customXml/itemProps3.xml", "/customXml/item2.xml", "/customXml/itemProps2.xml"];
        CollectionAssert.AreEqual(expected, plan.Parts.Select(static p => p.Entry.Name.Value).ToArray());
    }

    [TestMethod]
    public void Plan_RemovedPart_IsNotPlanned()
    {
        (OpcBuilder builder, BuilderPart main) = NewDeck();
        AddItem(builder, main, 1, Encoding.UTF8.GetBytes("<one/>"), Props(s_id1));
        AddItem(builder, main, 2, Encoding.UTF8.GetBytes("<two/>"), Props(s_id2));

        using Load load = new(builder);
        CustomXmlSources sources = load.ReadItems();
        load.Presentation.CustomXmlParts[0].Remove();

        CustomXmlPlan plan = CustomXmlMapper.Plan(load.Presentation, load.Reserved(), sources);

        Assert.AreEqual(1, plan.Count);
        CollectionAssert.AreEqual(s_secondItemNames, plan.Parts.Select(static p => p.Entry.Name.Value).ToArray());
    }

    [TestMethod]
    public void RelateAll_RelatesTheOwnerToEveryItemAndKeepsExistingIdentifiers()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add("<a/>");
        CustomXmlPart b = presentation.CustomXmlParts.Add("<b/>");
        CustomXmlPlan plan = CustomXmlMapper.Plan(presentation, new PartNameAllocator(), null);
        var owner = PartName.Parse(Main);
        var existing = new Relationship("rId5", Odr + "customXml", "../customXml/item2.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/customXml/item2.xml") };
        ImmutableArray<Relationship> other = [new Relationship("rId1", Odr + "theme", "theme/theme1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/theme/theme1.xml") }, existing];

        ImmutableArray<Relationship> result = plan.RelateAll(owner, other);

        Assert.AreEqual(3, result.Length);
        Assert.AreEqual("rId1", result[0].Id);
        Assert.AreEqual("rId5", result[1].Id);
        Assert.AreEqual("rId6", result[2].Id, "a new identifier is the one after the highest in use");
        Assert.AreEqual("../customXml/item1.xml", result[2].Target);
        Assert.AreEqual(Odr + "customXml", result[2].Type);
        Assert.AreEqual(PartName.Parse("/customXml/item1.xml"), result[2].ResolvedTarget);
        Assert.AreEqual(result, plan.RelateAll(owner, result), "relating again changes nothing");
        Assert.IsNotNull(a);
        Assert.IsNotNull(b);
    }

    [TestMethod]
    public void WrittenParts_ReadBack_ToTheSamePartsWithTheSameIdsAndBytes()
    {
        Presentation presentation = NewPresentation();
        byte[] first = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("<one xmlns=\"urn:one\">\u00E9</one>")];
        CustomXmlPart a = presentation.CustomXmlParts.Add(s_id1, first);
        a.SetSchemaReferences(["urn:s1", "urn:s2"]);
        _ = presentation.CustomXmlParts.Add(s_id2, "<two/>");
        CustomXmlPlan plan = CustomXmlMapper.Plan(presentation, new PartNameAllocator(), null);

        (OpcBuilder builder, BuilderPart main) = NewDeck();
        foreach (CustomDataPartContent part in plan.Parts)
        {
            var built = new BuilderPart(part.Entry.Name.Value, part.Entry.Part.ContentType, WriteOf(part));
            foreach (Relationship relationship in part.Entry.Part.Relationships)
            {
                built.AddRelationship(relationship.Type, relationship.Target, id: relationship.Id);
            }

            builder.AddPart(built);
        }

        foreach (Relationship relationship in plan.RelateAll(PartName.Parse(Main), []))
        {
            main.AddRelationship(relationship.Type, relationship.Target, id: relationship.Id);
        }

        using Load load = new(builder);
        _ = load.ReadItems();

        CustomXmlPartCollection read = load.Presentation.CustomXmlParts;
        Assert.AreEqual(2, read.Count);
        Assert.AreEqual(s_id1, read[0].ItemId);
        CollectionAssert.AreEqual(s_twoWrittenReferences, read[0].SchemaReferences.ToArray());
        CollectionAssert.AreEqual(first, read[0].Data.ToArray());
        Assert.AreEqual(s_id2, read[1].ItemId);
        Assert.AreEqual("<two/>", read[1].GetXml());
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Plan_And_WriteProperties_NullArguments_Throw()
    {
        Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => CustomXmlMapper.Plan(null!, new PartNameAllocator(), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => CustomXmlMapper.Plan(presentation, null!, null));
        _ = presentation.CustomXmlParts.Add("<x/>");
        CustomXmlPlan plan = CustomXmlMapper.Plan(presentation, new PartNameAllocator(), null);
        Assert.ThrowsExactly<ArgumentNullException>(() => plan.TryGetItemName(null!, out _));
        Assert.ThrowsExactly<ArgumentException>(() => plan.RelateAll(PartName.Parse(Main), default));
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static string PropsText(string itemId)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?><ds:datastoreItem ds:itemID=\"" + itemId + "\" xmlns:ds=\"" + Ds + "\"><ds:schemaRefs/></ds:datastoreItem>";
    }

    // The properties part as Office writes it: the ID in braces, upper case, and one schemaRef for each URI.
    private static string Props(Guid id, params string[] uris)
    {
        var text = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?><ds:datastoreItem ds:itemID=\"");
        text.Append(id.ToString("B").ToUpperInvariant()).Append("\" xmlns:ds=\"").Append(Ds).Append("\"><ds:schemaRefs>");
        foreach (string uri in uris)
        {
            text.Append("<ds:schemaRef ds:uri=\"").Append(uri).Append("\"/>");
        }

        return text.Append("</ds:schemaRefs></ds:datastoreItem>").ToString();
    }

    private static (OpcBuilder Builder, BuilderPart Main) NewDeck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var main = new BuilderPart(Main, PresentationType, "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");
        builder.AddPart(main);
        return (builder, main);
    }

    // The item part /customXml/item{n}.xml related from the main part, with its properties part /customXml/itemProps{n}.xml when there is one.
    private static BuilderPart AddItem(OpcBuilder builder, BuilderPart owner, int number, byte[] bytes, string? properties)
    {
        owner.AddRelationship(Odr + "customXml", "../customXml/item" + number + ".xml");
        var item = new BuilderPart("/customXml/item" + number + ".xml", "application/xml", bytes);
        if (properties is not null)
        {
            item.AddRelationship(Odr + "customXmlProps", "itemProps" + number + ".xml");
            builder.AddPart(new BuilderPart("/customXml/itemProps" + number + ".xml", PropertiesType, properties));
        }

        builder.AddPart(item);
        return item;
    }

    private static byte[] WriteOf(CustomDataPartContent part)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        part.Write(stream, scope, OoxmlConformance.Transitional);
        return stream.ToArray();
    }

    private static EntryDecision Decision(DirtyPartPlan plan, string name)
    {
        Assert.IsTrue(plan.TryGetPart(PartName.Parse(name), out PartDecision? decision), name);
        return decision!.Content;
    }

    private static void AssertVerbatim(DirtyPartPlan plan, params string[] names)
    {
        foreach (string name in names)
        {
            EntryDecision decision = Decision(plan, name);
            Assert.IsTrue(decision.IsVerbatim, name + " is written because of " + decision.Reason);
        }
    }

    // One load: the package, its part graph and dispatch, a read context and a new presentation.
    private sealed class Load : IDisposable
    {
        private readonly MemoryStream _source;

        public Load(OpcBuilder builder, ResourceLimits? limits = null)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Parts = PartDispatcher.DispatchAll(Graph, Scope);
            Context = new PptxReadContext(Scope);
            Presentation = NewPresentation();
            Sink.Clear();
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public IReadOnlyList<DispatchedPart> Parts { get; }

        public PptxReadContext Context { get; }

        public Presentation Presentation { get; }

        public CustomXmlSources ReadItems(SourcePartTracker? tracker = null)
        {
            return CustomXmlMapper.Read(Context, Parts, Presentation, tracker);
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

        // The planner's decisions for the main part, as the source has it, and the planned custom XML parts.
        public DirtyPartPlan Decide(SourcePartTracker tracker, CustomXmlPlan plan)
        {
            PartGraphNode main = Graph.Nodes[0];
            ImmutableArray<Relationship> relationships = plan.RelateAll(main.Name, [.. main.Part.Relationships]);
            var parts = new List<PlannedPart> { new(main.Name, main.Part.ContentType, relationships) { Source = main.Name } };
            foreach (CustomDataPartContent part in plan.Parts)
            {
                parts.Add(part.Entry.Part);
            }

            return DirtyPartPlanner.Plan(tracker, parts, [.. Package.Relationships]);
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
