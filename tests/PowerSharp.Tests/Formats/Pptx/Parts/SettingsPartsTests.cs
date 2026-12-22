// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Parts;

/// <summary>
/// Tests of <see cref="DefaultSettingsParts"/> and <see cref="TableStylesPartMapper"/> (T21.04.08): the presentation-properties, view-properties and table-styles
/// parts that a package lacks (PS2114), the hand-off of the table-styles part to its handler slot or its preservation, and the default parts a save always adds.
/// The expected XML of the default parts is written out by hand from ECMA-376 part 1 (<c>CT_PresentationProperties</c>, <c>CT_ViewProperties</c>,
/// <c>CT_TableStyleList</c>) and from what PowerPoint writes for a new presentation; each package is one hand-written deck.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-076")]
[Requirement("FR-PPTX-138")]
[Requirement("FR-PPTX-139")]
public sealed class SettingsPartsTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string PresProps = "/ppt/presProps.xml";
    private const string ViewProps = "/ppt/viewProps.xml";
    private const string TableStyles = "/ppt/tableStyles.xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";

    // A table-styles part of PowerPoint: a default style and one style.
    private const string StylesXml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
        + "<a:tblStyleLst xmlns:a=\"" + A + "\" def=\"{2D5ABB26-0587-4C30-8999-92F81FD0307C}\">"
        + "<a:tblStyle styleId=\"{2D5ABB26-0587-4C30-8999-92F81FD0307C}\" styleName=\"No Style, No Grid\"/></a:tblStyleLst>";

    private static readonly XNamespace s_p = P;
    private static readonly XNamespace s_a = A;

    private static readonly string[] s_expectedRelationships = ["rId1:presProps:presProps.xml", "rId2:viewProps:viewProps.xml", "rId3:theme:theme/theme1.xml", "rId4:tableStyles:tableStyles.xml"];

    // ---- finding the parts (FR-PPTX-139) ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Find_AllThreeParts_AreFoundAndNothingIsReported()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: true));

        SettingsPartsFound found = DefaultSettingsParts.Find(deck.PresentationPart, deck.Scope);

        Assert.AreEqual(PresProps, found.PresentationProperties!.Name.Value);
        Assert.AreEqual(ViewProps, found.ViewProperties!.Name.Value);
        Assert.AreEqual(TableStyles, found.TableStyles!.Name.Value);
        Assert.AreEqual(0, found.Missing.Length);
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void Find_MissingParts_ReportPS2114OncePerPartAtInformationLevel()
    {
        using Deck deck = new(Package(properties: true, views: false, styles: false));

        SettingsPartsFound found = DefaultSettingsParts.Find(deck.PresentationPart, deck.Scope);

        Assert.IsNotNull(found.PresentationProperties);
        Assert.IsNull(found.ViewProperties);
        Assert.IsNull(found.TableStyles);
        CollectionAssert.AreEqual(new[] { PartKind.ViewProperties, PartKind.TableStyles }, found.Missing.ToArray());
        deck.Sink.AssertCodes("PS2114", "PS2114");
        deck.Sink.AssertSeverity("PS2114", DiagnosticSeverity.Info);
        deck.Sink.AssertLocations("PS2114", new DiagnosticLocation(PartName: ViewProps), new DiagnosticLocation(PartName: TableStyles));
    }

    [TestMethod]
    public void Find_NoSettingsParts_ReportsAllThreeInTheOrderOfTheKinds()
    {
        using Deck deck = new(Package(properties: false, views: false, styles: false));

        SettingsPartsFound found = DefaultSettingsParts.Find(deck.PresentationPart, deck.Scope);

        CollectionAssert.AreEqual(DefaultSettingsParts.Kinds.ToArray(), found.Missing.ToArray());
        deck.Sink.AssertLocations(
            "PS2114",
            new DiagnosticLocation(PartName: PresProps),
            new DiagnosticLocation(PartName: ViewProps),
            new DiagnosticLocation(PartName: TableStyles));
    }

    [TestMethod]
    public void Find_RelationshipToAMissingPart_IsDroppedByTheGraphAndReadsAsMissing()
    {
        // The relationship exists but its target does not: the part graph drops it (PS2104), so the part is missing here.
        using Deck deck = new(Package(properties: true, views: true, styles: false, danglingStyles: true));

        SettingsPartsFound found = DefaultSettingsParts.Find(deck.PresentationPart, deck.Scope);

        Assert.IsNull(found.TableStyles);
        deck.Sink.AssertCount("PS2114", 1);
        deck.Sink.AssertPart("PS2114", TableStyles);
    }

    [TestMethod]
    public void Find_WithALoadReport_LogsTheRepairOncePerPart()
    {
        using Deck deck = new(Package(properties: false, views: true, styles: true));
        var report = new LoadReportBuilder(new RepairLog(deck.Scope.Diagnostics));

        _ = DefaultSettingsParts.Find(deck.PresentationPart, deck.Scope, report);
        _ = DefaultSettingsParts.Find(deck.PresentationPart, deck.Scope, report);

        LoadReport built = report.Build();
        Assert.AreEqual(1, built.Repairs.Count);
        Assert.AreEqual("PS2114", built.Repairs[0].Code.Value);
        Assert.AreEqual(PresProps, built.Repairs[0].PartName);
        Assert.AreEqual(2, built.Repairs[0].Occurrences);
        Assert.IsFalse(built.Repairs[0].StrictFails);
        deck.Sink.AssertCount("PS2114", 1);
    }

    [TestMethod]
    public void Find_ChecksItsArguments()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: true));

        Assert.ThrowsExactly<ArgumentNullException>(() => DefaultSettingsParts.Find(null!, deck.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => DefaultSettingsParts.Find(deck.PresentationPart, null!));
    }

    // ---- default content (FR-PPTX-076) ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_PresentationProperties_IsAnEmptyRootWithTheThreeNamespaces()
    {
        string xml = WriteDefault(PartKind.PresentationProperties);

        Assert.IsTrue(xml.StartsWith(Declaration + "\r\n", StringComparison.Ordinal));
        AssertDeclarationOrder(xml, "p", "a", "r");
        Assert.IsTrue(XNode.DeepEquals(new XElement(s_p + "presentationPr"), ParseWithoutDeclarations(xml)));
    }

    [TestMethod]
    public void Write_ViewProperties_HoldsTheViewsOfANewPresentation()
    {
        string xml = WriteDefault(PartKind.ViewProperties);

        AssertDeclarationOrder(xml, "p", "a", "r");
        var expected = new XElement(
            s_p + "viewPr",
            new XElement(
                s_p + "normalViewPr",
                new XElement(s_p + "restoredLeft", new XAttribute("sz", "15620")),
                new XElement(s_p + "restoredTop", new XAttribute("sz", "94660"))),
            new XElement(
                s_p + "slideViewPr",
                new XElement(
                    s_p + "cSldViewPr",
                    new XElement(
                        s_p + "cViewPr",
                        new XAttribute("varScale", "1"),
                        new XElement(
                            s_p + "scale",
                            new XElement(s_a + "sx", new XAttribute("n", "100"), new XAttribute("d", "100")),
                            new XElement(s_a + "sy", new XAttribute("n", "100"), new XAttribute("d", "100"))),
                        new XElement(s_p + "origin", new XAttribute("x", "0"), new XAttribute("y", "0"))),
                    new XElement(s_p + "guideLst"))),
            new XElement(
                s_p + "notesTextViewPr",
                new XElement(
                    s_p + "cViewPr",
                    new XElement(
                        s_p + "scale",
                        new XElement(s_a + "sx", new XAttribute("n", "1"), new XAttribute("d", "1")),
                        new XElement(s_a + "sy", new XAttribute("n", "1"), new XAttribute("d", "1"))),
                    new XElement(s_p + "origin", new XAttribute("x", "0"), new XAttribute("y", "0")))),
            new XElement(s_p + "gridSpacing", new XAttribute("cx", "76200"), new XAttribute("cy", "76200")));
        XElement actual = ParseWithoutDeclarations(xml);
        Assert.IsTrue(XNode.DeepEquals(expected, actual), actual.ToString());
    }

    [TestMethod]
    public void Write_TableStyles_NamesMediumStyle2Accent1AsTheDefault()
    {
        string xml = WriteDefault(PartKind.TableStyles);

        Assert.IsTrue(xml.StartsWith(Declaration + "\r\n", StringComparison.Ordinal));
        XElement root = XDocument.Parse(xml).Root!;
        Assert.AreEqual(s_a + "tblStyleLst", root.Name);
        Assert.AreEqual("{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}", (string?)root.Attribute("def"));
        Assert.AreEqual(0, root.Elements().Count());
        Assert.AreEqual(1, xml.Split("xmlns:", StringSplitOptions.None).Length - 1, "Only the DrawingML namespace is declared.");
        Assert.AreEqual(new Guid("5C22544A-7EE6-4342-B048-85BDC9FD1C3A"), DefaultSettingsParts.DefaultTableStyleId);
    }

    [TestMethod]
    public void Write_ViewProperties_StrictWritesThePortionsAsPercentStrings()
    {
        string xml = WriteDefault(PartKind.ViewProperties, OoxmlConformance.Strict);

        XElement root = XDocument.Parse(xml).Root!;
        Assert.AreEqual("15.62%", (string?)root.Element(s_p + "normalViewPr")!.Element(s_p + "restoredLeft")!.Attribute("sz"));
        Assert.AreEqual("94.66%", (string?)root.Element(s_p + "normalViewPr")!.Element(s_p + "restoredTop")!.Attribute("sz"));
    }

    [TestMethod]
    public void Write_ABlobKindOrAnUnsetConformance_IsRefused()
    {
        using OperationScope scope = NewScope(out _);
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DefaultSettingsParts.Write(PartKind.Theme, output, scope, "/ppt/theme/theme1.xml"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DefaultSettingsParts.Write(PartKind.ViewProperties, output, scope, ViewProps, OoxmlConformance.AsLoaded));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DefaultSettingsParts.GetDefaultName(PartKind.Slide));
        Assert.IsFalse(DefaultSettingsParts.IsSettingsKind(PartKind.CommentAuthors));
    }

    // ---- planning the save (FR-PPTX-076) ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_ANewPresentation_AddsAllThreePartsUnderTheirFixedNames()
    {
        var names = new PartNameAllocator();

        DefaultSettingsPlan plan = DefaultSettingsParts.Plan(static _ => null, names);

        CollectionAssert.AreEqual(new[] { PresProps, ViewProps, TableStyles }, plan.Entries.Select(static e => e.Name.Value).ToArray());
        CollectionAssert.AreEqual(DefaultSettingsParts.Kinds.ToArray(), plan.Entries.Select(static e => e.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { Pml + "presProps+xml", Pml + "viewProps+xml", Pml + "tableStyles+xml" },
            plan.Entries.Select(static e => e.Part.ContentType).ToArray());
        Assert.IsTrue(plan.Entries.All(static e => e.Part.Relationships.IsEmpty && e.Part.Source == default));
        CollectionAssert.AreEqual(
            plan.Entries.Select(static e => (e.Kind, e.Name)).ToArray(),
            plan.Targets.Select(static t => (t.Kind, t.Target)).ToArray());
        Assert.IsTrue(names.Contains(PartName.Parse(PresProps)) && names.Contains(PartName.Parse(ViewProps)) && names.Contains(PartName.Parse(TableStyles)));
    }

    [TestMethod]
    public void Plan_KindsThatHaveAPart_GetNoDefaultAndStayTargets()
    {
        // The presentation properties come from their mapper under a name the loaded package chose, and the table styles are copied as read.
        var names = new PartNameAllocator();
        var properties = PartName.Parse("/ppt/Properties.xml");
        var styles = PartName.Parse(TableStyles);
        _ = names.Reserve(properties);
        _ = names.Reserve(styles);

        DefaultSettingsPlan plan = DefaultSettingsParts.Plan(kind => kind == PartKind.PresentationProperties ? properties : kind == PartKind.TableStyles ? styles : null, names);

        Assert.AreEqual(1, plan.Entries.Length);
        Assert.AreEqual(PartKind.ViewProperties, plan.Entries[0].Kind);
        Assert.AreEqual(ViewProps, plan.Entries[0].Name.Value);
        CollectionAssert.AreEqual(
            new[] { (PartKind.PresentationProperties, properties), (PartKind.ViewProperties, plan.Entries[0].Name), (PartKind.TableStyles, styles) },
            plan.Targets.Select(static t => (t.Kind, t.Target)).ToArray());
    }

    [TestMethod]
    public void Plan_AllThreePartsPresent_AddsNothing()
    {
        var names = new PartNameAllocator();
        _ = names.Reserve(PartName.Parse(PresProps));
        _ = names.Reserve(PartName.Parse(ViewProps));
        _ = names.Reserve(PartName.Parse(TableStyles));

        DefaultSettingsPlan plan = DefaultSettingsParts.Plan(static kind => PartName.Parse(DefaultSettingsParts.GetDefaultName(kind)), names);

        Assert.AreEqual(0, plan.Entries.Length);
        Assert.AreEqual(3, plan.Targets.Length);
    }

    [TestMethod]
    public void Plan_AFixedNameThatAnotherPartTook_Fails()
    {
        var names = new PartNameAllocator();
        _ = names.Reserve(PartName.Parse(ViewProps));

        Assert.ThrowsExactly<InvalidOperationException>(() => DefaultSettingsParts.Plan(static _ => null, names));
    }

    [TestMethod]
    public void Plan_TargetsGiveTheRelationshipsOfThePresentationPartInTheOrderOfSRPPTX005()
    {
        var presentation = new Presentation();
        DefaultSettingsPlan plan = DefaultSettingsParts.Plan(static _ => null, new PartNameAllocator());
        var theme = PartName.Parse("/ppt/theme/theme1.xml");
        var targets = new List<PresentationPartTarget>(plan.Targets.Reverse()) { new(PartKind.Theme, theme) };

        PresentationPartRelationships planned = PresentationPartWriter.PlanRelationships(
            presentation,
            PartName.Parse("/ppt/presentation.xml"),
            [],
            static _ => throw new InvalidOperationException("No page is expected."),
            targets);

        CollectionAssert.AreEqual(
            s_expectedRelationships,
            planned.Relationships.Select(static r => r.Id + ":" + r.Type[Odr.Length..] + ":" + r.Target).ToArray());
    }

    [TestMethod]
    public void TryWrite_WritesOnlyTheDefaultPartsOfThePlan()
    {
        DefaultSettingsPlan plan = DefaultSettingsParts.Plan(kind => kind == PartKind.TableStyles ? PartName.Parse(TableStyles) : null, new PartNameAllocator());
        using OperationScope scope = NewScope(out RecordingDiagnosticsSink sink);

        using var views = new MemoryStream();
        Assert.IsTrue(plan.TryWrite(plan.Entries[1], views, scope));
        Assert.AreEqual(s_p + "viewPr", XDocument.Parse(Encoding.UTF8.GetString(views.ToArray())).Root!.Name);

        // The table-styles part is somebody else's: the plan neither knows it nor writes into its stream.
        var foreign = new PartPlanEntry(new PlannedPart(PartName.Parse(TableStyles), Pml + "tableStyles+xml", []), PartKind.TableStyles);
        using var other = new MemoryStream();
        Assert.IsFalse(plan.TryWrite(foreign, other, scope));
        Assert.AreEqual(0, other.Length);
        sink.AssertNone();
    }

    // ---- the table-styles hand-off (FR-PPTX-138) ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TableStylesHandler_RegistersItsDelegatesTogetherOrNotAtAll()
    {
        Assert.IsTrue(PptxTableStylesHandlers.Default.IsRegistered);
        Assert.AreEqual(13, PptxTableStylesHandlers.Default.Owner);
        Assert.IsTrue(new PptxTableStylesHandler(13, static (_, _, _) => { }, static (_, _) => { }).IsRegistered);
        Assert.ThrowsExactly<ArgumentException>(() => new PptxTableStylesHandler(13, static (_, _, _) => { }));
        Assert.ThrowsExactly<ArgumentException>(() => new PptxTableStylesHandler(13, write: static (_, _) => { }));
    }

    [TestMethod]
    public void Read_NoPartInThePackage_IsMissingAndCallsNoHandler()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: false));
        int calls = 0;

        TableStylesPartReadResult result = TableStylesPartMapper.Read(deck.Context, deck.Presentation, null, Recording(() => calls++, out _));

        Assert.AreEqual(TableStylesOutcome.Missing, result.Outcome);
        Assert.IsNull(result.Part);
        Assert.IsFalse(result.IsPreserved);
        Assert.AreEqual(0, calls);
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_WithoutARegisteredHandler_PreservesThePartAndTheCopierKeepsItByteForByte()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: true));
        PartGraphNode part = deck.Graph.GetNode(PartName.Parse(TableStyles))!;

        TableStylesPartReadResult result = TableStylesPartMapper.Read(deck.Context, deck.Presentation, part, new PptxTableStylesHandler(13));

        Assert.AreEqual(TableStylesOutcome.Preserved, result.Outcome);
        Assert.IsTrue(result.IsPreserved);
        Assert.AreSame(part, result.Part);

        // The relationship of the presentation part to it is kept as read; other relationships are not.
        Relationship styles = deck.PresentationPart.Part.Relationships.Single(static r => r.Type.EndsWith("/tableStyles", StringComparison.Ordinal));
        Relationship views = deck.PresentationPart.Part.Relationships.Single(static r => r.Type.EndsWith("/viewProps", StringComparison.Ordinal));
        PartName presentationName = deck.PresentationPart.Name;
        Assert.IsTrue(result.KeepsAsRead(presentationName, styles));
        Assert.IsFalse(result.KeepsAsRead(presentationName, views));
        Assert.IsFalse(result.KeepsAsRead(null, styles), "A package relationship with the same identifier is another relationship.");

        // With the predicate of the loader the preserved-part copier keeps the part, and the save copies the bytes it was read with.
        var copier = PreservedPartCopier.Collect(
            deck.Graph,
            deck.Dispatched,
            deck.Scope,
            (owner, relationship) => !result.KeepsAsRead(owner, relationship));
        Assert.AreEqual(1, copier.Parts.Length);
        Assert.IsTrue(copier.TryGetPart(part.Name, out PreservedPart? preserved));
        Assert.AreEqual(PartKind.TableStyles, preserved!.Kind);
        using var copied = new MemoryStream();
        preserved.CopyTo(copied);
        using var original = new MemoryStream();
        using (Stream source = part.Part.OpenRead())
        {
            source.CopyTo(original);
        }

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(StylesXml), copied.ToArray());
        CollectionAssert.AreEqual(original.ToArray(), copied.ToArray());
        PreservedLink link = copier.GetLinks(deck.PresentationPart.Name).Single();
        Assert.AreEqual(styles.Id, link.Relationship.Id);
        deck.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_WithTheDefaultPredicate_TheCopierDoesNotKeepTheTablePart()
    {
        // The contrast to the test above: the part table treats the relationship as modelled, so without the predicate nothing is preserved.
        using Deck deck = new(Package(properties: true, views: true, styles: true));

        var copier = PreservedPartCopier.Collect(deck.Graph, deck.Dispatched, deck.Scope);

        Assert.AreEqual(0, copier.Parts.Length);
    }

    [TestMethod]
    public void Read_WithARegisteredHandler_HandsTheRootToItWithThePresentation()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: true));
        PartGraphNode part = deck.Graph.GetNode(PartName.Parse(TableStyles))!;
        int calls = 0;
        PptxTableStylesHandler handler = Recording(() => calls++, out Captured captured);

        TableStylesPartReadResult result = TableStylesPartMapper.Read(deck.Context, deck.Presentation, part, handler);

        Assert.AreEqual(TableStylesOutcome.HandedOff, result.Outcome);
        Assert.IsFalse(result.IsPreserved);
        Assert.AreEqual(1, calls);
        Assert.AreEqual("tblStyleLst", captured.Root);
        Assert.AreEqual(A, captured.Namespace);
        Assert.AreEqual("{2D5ABB26-0587-4C30-8999-92F81FD0307C}", captured.Default);
        Assert.AreSame(deck.Presentation, captured.Owner);

        // A handed-off part is the model's: no relationship of it is kept as read.
        Assert.IsFalse(deck.PresentationPart.Part.Relationships.Any(relationship => result.KeepsAsRead(deck.PresentationPart.Name, relationship)));
        deck.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_ARootThatIsNotTheStyleList_IsPreservedWithPS2108AndTheHandlerIsNotCalled()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: true, stylesXml: "<a:other xmlns:a=\"" + A + "\"/>"));
        PartGraphNode part = deck.Graph.GetNode(PartName.Parse(TableStyles))!;
        int calls = 0;

        TableStylesPartReadResult result = TableStylesPartMapper.Read(deck.Context, deck.Presentation, part, Recording(() => calls++, out _));

        Assert.AreEqual(TableStylesOutcome.Preserved, result.Outcome);
        Assert.AreEqual(0, calls);
        deck.Sink.AssertCodes("PS2108");
        deck.Sink.AssertPart("PS2108", TableStyles);
    }

    [TestMethod]
    public void Read_AMalformedPart_IsPreservedWithPS2103BeforeTheHandlerTouchesTheModel()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: true, stylesXml: "<a:tblStyleLst xmlns:a=\"" + A + "\" def=\"{X}\"><a:tblStyle></a:tblStyleLst>"));
        PartGraphNode part = deck.Graph.GetNode(PartName.Parse(TableStyles))!;
        int calls = 0;

        TableStylesPartReadResult result = TableStylesPartMapper.Read(deck.Context, deck.Presentation, part, Recording(() => calls++, out _));

        Assert.AreEqual(TableStylesOutcome.Preserved, result.Outcome);
        Assert.AreEqual(0, calls, "The part is checked before the handler reads it.");
        deck.Sink.AssertCodes("PS2103");
        deck.Sink.AssertPart("PS2103", TableStyles);
        Assert.IsNotNull(deck.Sink.Only("PS2103").Location!.Line);
    }

    [TestMethod]
    public void Read_ARepairWithALoadReport_IsLoggedInTheRepairLog()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: true, stylesXml: "<a:other xmlns:a=\"" + A + "\"/>"));
        PartGraphNode part = deck.Graph.GetNode(PartName.Parse(TableStyles))!;
        var report = new LoadReportBuilder(new RepairLog(deck.Scope.Diagnostics));

        _ = TableStylesPartMapper.Read(deck.Context, deck.Presentation, part, Recording(static () => { }, out _), report);

        LoadRepair repair = report.Build().Repairs.Single();
        Assert.AreEqual("PS2108", repair.Code.Value);
        Assert.AreEqual(TableStyles, repair.PartName);
    }

    [TestMethod]
    public void Read_ChecksItsArguments()
    {
        using Deck deck = new(Package(properties: true, views: true, styles: true));

        Assert.ThrowsExactly<ArgumentNullException>(() => TableStylesPartMapper.Read(null!, deck.Presentation, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => TableStylesPartMapper.Read(deck.Context, null!, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TableStylesPartReadResult(TableStylesOutcome.Missing, null).KeepsAsRead(null, null!));
    }

    // ---- writing the table-styles part (FR-PPTX-076) -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_WithoutAHandler_WritesTheDefaultTableStyles()
    {
        using OperationScope scope = NewScope(out RecordingDiagnosticsSink sink);
        using var output = new MemoryStream();

        TableStylesPartMapper.Write(new Presentation(), output, scope, TableStyles, new PptxTableStylesHandler(13));

        XElement root = XDocument.Parse(Encoding.UTF8.GetString(output.ToArray())).Root!;
        Assert.AreEqual(s_a + "tblStyleLst", root.Name);
        Assert.AreEqual("{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}", (string?)root.Attribute("def"));
        sink.AssertNone();
    }

    [TestMethod]
    public void Write_WithARegisteredHandler_WritesWhatTheHandlerWrites()
    {
        using OperationScope scope = NewScope(out _);
        using var output = new MemoryStream();
        var presentation = new Presentation();
        object? owner = null;
        var handler = new PptxTableStylesHandler(
            13,
            static (_, _, _) => { },
            (writer, given) =>
            {
                owner = given;
                writer.StartRoot("tblStyleLst", new NamespaceOrder("a", A), new PptxAttributeOrder("def"));
                writer.WriteAttribute("def", "{2D5ABB26-0587-4C30-8999-92F81FD0307C}");
                writer.EndElement();
            });

        TableStylesPartMapper.Write(presentation, output, scope, TableStyles, handler);

        Assert.AreSame(presentation, owner);
        XElement root = XDocument.Parse(Encoding.UTF8.GetString(output.ToArray())).Root!;
        Assert.AreEqual("{2D5ABB26-0587-4C30-8999-92F81FD0307C}", (string?)root.Attribute("def"));
    }

    [TestMethod]
    public void Write_ChecksItsArguments()
    {
        using OperationScope scope = NewScope(out _);
        using var output = new MemoryStream();
        var presentation = new Presentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => TableStylesPartMapper.Write(null!, output, scope, TableStyles));
        Assert.ThrowsExactly<ArgumentNullException>(() => TableStylesPartMapper.Write(presentation, null!, scope, TableStyles));
        Assert.ThrowsExactly<ArgumentNullException>(() => TableStylesPartMapper.Write(presentation, output, null!, TableStyles));
        Assert.ThrowsExactly<ArgumentNullException>(() => TableStylesPartMapper.Write(presentation, output, scope, null!));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------------

    private static OperationScope NewScope(out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static string WriteDefault(PartKind kind, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        using OperationScope scope = NewScope(out RecordingDiagnosticsSink sink);
        using var output = new MemoryStream();
        DefaultSettingsParts.Write(kind, output, scope, DefaultSettingsParts.GetDefaultName(kind), conformance);
        sink.AssertNone();
        return Encoding.UTF8.GetString(output.ToArray());
    }

    // The root without its namespace declarations, whose order the tests check on the text.
    private static XElement ParseWithoutDeclarations(string xml)
    {
        XElement root = XDocument.Parse(xml).Root!;
        root.Attributes().Where(static a => a.IsNamespaceDeclaration).Remove();
        return root;
    }

    // The root start tag declares the namespaces in the order of spec 21 section 6.8: the root's own, then a, then r.
    private static void AssertDeclarationOrder(string xml, params string[] prefixes)
    {
        int last = -1;
        foreach (string prefix in prefixes)
        {
            int at = xml.IndexOf("xmlns:" + prefix + "=\"", StringComparison.Ordinal);
            Assert.IsTrue(at > last, "The declaration of " + prefix + " is missing or out of order in " + xml);
            last = at;
        }
    }

    private static PptxTableStylesHandler Recording(Action called, out Captured captured)
    {
        var state = new Captured();
        captured = state;
        return new PptxTableStylesHandler(
            13,
            (_, reader, owner) =>
            {
                called();
                state.Root = reader.LocalName;
                state.Namespace = reader.NamespaceURI;
                state.Default = reader.GetAttribute("def");
                state.Owner = owner;
            },
            static (_, _) => { });
    }

    private static OpcBuilder Package(bool properties, bool views, bool styles, string? stylesXml = null, bool danglingStyles = false)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
        if (properties)
        {
            presentation.AddRelationship(Odr + "presProps", "presProps.xml", id: "rId1");
        }

        if (views)
        {
            presentation.AddRelationship(Odr + "viewProps", "viewProps.xml", id: "rId2");
        }

        if (styles || danglingStyles)
        {
            presentation.AddRelationship(Odr + "tableStyles", "tableStyles.xml", id: "rId3");
        }

        builder.AddPart(presentation);
        if (properties)
        {
            builder.AddPart(new BuilderPart(PresProps, Pml + "presProps+xml", "<p:presentationPr xmlns:p=\"" + P + "\"/>"));
        }

        if (views)
        {
            builder.AddPart(new BuilderPart(ViewProps, Pml + "viewProps+xml", "<p:viewPr xmlns:p=\"" + P + "\"/>"));
        }

        if (styles)
        {
            builder.AddPart(new BuilderPart(TableStyles, Pml + "tableStyles+xml", stylesXml ?? StylesXml));
        }

        return builder;
    }

    private sealed class Captured
    {
        public string? Root { get; set; }

        public string? Namespace { get; set; }

        public string? Default { get; set; }

        public object? Owner { get; set; }
    }

    private sealed class Deck : IDisposable
    {
        private readonly MemoryStream _source;

        public Deck(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Dispatched = PartDispatcher.DispatchAll(Graph, Scope);
            PresentationPart = Graph.GetNode(PartName.Parse("/ppt/presentation.xml"))!;
            Context = new PptxReadContext(Scope);
            Presentation = new Presentation();
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public IReadOnlyList<DispatchedPart> Dispatched { get; }

        public PartGraphNode PresentationPart { get; }

        public PptxReadContext Context { get; }

        public Presentation Presentation { get; }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
