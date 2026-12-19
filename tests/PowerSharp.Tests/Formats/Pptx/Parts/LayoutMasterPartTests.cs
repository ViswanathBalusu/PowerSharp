// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx.Parts;

/// <summary>
/// Tests of <see cref="SlideLayoutPartMapper"/> and <see cref="SlideMasterPartMapper"/> (T21.04.04): the root attributes of <c>p:sldLayout</c> and
/// <c>p:sldMaster</c> with every layout type token, the children in schema order with the hand-offs preserved at their slots, <c>p:sldLayoutIdLst</c>, the
/// relationships to the master, the layouts and the theme, layouts that no master lists (PS2120) and masters without layouts (PS2121). Every deck is one
/// hand-written package with fixed relationships (see <see cref="Package"/>); the expected values, anchors and element orders are worked out by hand from the XML
/// of each test, the schema orders of SR-PPTX-031 and SR-PPTX-032 and the token table of ECMA-376 Part 1 §19.7.15 (<c>ST_SlideLayoutType</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-133")]
[Requirement("FR-PPTX-134")]
[Requirement("FR-PPTX-140")]
[Requirement("SR-PPTX-031")]
[Requirement("SR-PPTX-032")]
[Requirement("SR-DOM-021")]
[Requirement("SR-DOM-022")]
public sealed class LayoutMasterPartTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string X = "urn:test:x";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Master1 = "/ppt/slideMasters/slideMaster1.xml";
    private const string Master2 = "/ppt/slideMasters/slideMaster2.xml";
    private const string Layout1 = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Layout2 = "/ppt/slideLayouts/slideLayout2.xml";
    private const string Layout3 = "/ppt/slideLayouts/slideLayout3.xml";
    private const string Layout4 = "/ppt/slideLayouts/slideLayout4.xml";
    private const string Theme1 = "/ppt/theme/theme1.xml";
    private const string Theme2 = "/ppt/theme/theme2.xml";
    private const uint FirstMasterId = 2147483648;

    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";
    private const string ClrMap = "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";
    private const string TwoLayouts = "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/></p:sldLayoutIdLst>";

    private static readonly XNamespace s_p = P;

    // ST_SlideLayoutType in the order of the schema, with the member each token maps to.
    private static readonly (string Token, SlideLayoutType Type)[] s_tokens =
    [
        ("title", SlideLayoutType.Title), ("tx", SlideLayoutType.Text), ("twoColTx", SlideLayoutType.TwoColumnText), ("tbl", SlideLayoutType.Table),
        ("txAndChart", SlideLayoutType.TextAndChart), ("chartAndTx", SlideLayoutType.ChartAndText), ("dgm", SlideLayoutType.Diagram),
        ("chart", SlideLayoutType.Chart), ("txAndClipArt", SlideLayoutType.TextAndClipArt), ("clipArtAndTx", SlideLayoutType.ClipArtAndText),
        ("titleOnly", SlideLayoutType.TitleOnly), ("blank", SlideLayoutType.Blank), ("txAndObj", SlideLayoutType.TextAndObject),
        ("objAndTx", SlideLayoutType.ObjectAndText), ("objOnly", SlideLayoutType.ObjectOnly), ("obj", SlideLayoutType.SingleObject),
        ("txAndMedia", SlideLayoutType.TextAndMedia), ("mediaAndTx", SlideLayoutType.MediaAndText), ("objOverTx", SlideLayoutType.ObjectOverText),
        ("txOverObj", SlideLayoutType.TextOverObject), ("txAndTwoObj", SlideLayoutType.TextAndTwoObjects), ("twoObjAndTx", SlideLayoutType.TwoObjectsAndText),
        ("twoObjOverTx", SlideLayoutType.TwoObjectsOverText), ("fourObj", SlideLayoutType.FourObjects), ("vertTx", SlideLayoutType.VerticalText),
        ("clipArtAndVertTx", SlideLayoutType.ClipArtAndVerticalText), ("vertTitleAndTx", SlideLayoutType.VerticalTitleAndText),
        ("vertTitleAndTxOverChart", SlideLayoutType.VerticalTitleAndTextOverChart), ("twoObj", SlideLayoutType.TwoObjects),
        ("objAndTwoObj", SlideLayoutType.ObjectAndTwoObjects), ("twoObjAndObj", SlideLayoutType.TwoObjectsAndObject), ("cust", SlideLayoutType.Custom),
        ("secHead", SlideLayoutType.SectionHeader), ("twoTxTwoObj", SlideLayoutType.TwoTextAndTwoObjects), ("objTx", SlideLayoutType.ObjectWithCaption),
        ("picTx", SlideLayoutType.PictureWithCaption),
    ];

    public static IEnumerable<object[]> LayoutTypeTokens => s_tokens.Select(t => new object[] { t.Token, t.Type });

    // ---- p:sldLayout root attributes (SR-DOM-021) -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void LayoutTypeTokens_CoverTheSchema()
    {
        Assert.AreEqual(36, s_tokens.Length);
        Assert.AreEqual(36, s_tokens.Select(t => t.Type).Distinct().Count());
        Assert.IsFalse(s_tokens.Any(t => t.Type == SlideLayoutType.Unknown));
    }

    [TestMethod]
    [DynamicData(nameof(LayoutTypeTokens))]
    public void RoundTrip_LayoutTypeToken_MapsOneToOne(string token, SlideLayoutType type)
    {
        using Outcome outcome = Open(layout1: SldLayout("type=\"" + token + "\"", "<p:cSld>" + Tree + "</p:cSld>"));
        (SlideLayout layout, SlideLayoutPartReadResult result) = outcome.ReadLayout(Layout1);

        Assert.AreEqual(type, layout.LayoutType);
        Assert.AreEqual(token, layout.LayoutTypeToken);
        XElement root = WriteLayout(layout, result.Layout);

        // cust is the schema default of the attribute and is left out.
        Assert.AreEqual(type == SlideLayoutType.Custom ? null : token, (string?)root.Attribute("type"));
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_LayoutWithoutAttributes_KeepsTheDefaults()
    {
        using Outcome outcome = Open(layout1: SldLayout(string.Empty, "<p:cSld>" + Tree + "</p:cSld>"));
        (SlideLayout layout, SlideLayoutPartReadResult result) = outcome.ReadLayout(Layout1);

        Assert.AreEqual(SlideLayoutType.Custom, layout.LayoutType);
        Assert.AreEqual("cust", layout.LayoutTypeToken);
        Assert.IsNull(layout.MatchingName);
        Assert.IsFalse(layout.Preserve);
        Assert.IsFalse(layout.UserDrawn);
        Assert.IsTrue(layout.ShowMasterShapes);
        Assert.IsTrue(layout.ShowMasterPlaceholderAnimations);

        XElement root = WriteLayout(layout, result.Layout);
        Assert.AreEqual(0, root.Attributes().Count(a => !a.IsNamespaceDeclaration));
    }

    [TestMethod]
    public void Read_UnknownLayoutTypeToken_KeepsItsSpellingForTheWrite()
    {
        using Outcome outcome = Open(layout1: SldLayout("type=\"Title\"", "<p:cSld>" + Tree + "</p:cSld>"));
        (SlideLayout layout, SlideLayoutPartReadResult result) = outcome.ReadLayout(Layout1);

        Assert.AreEqual(SlideLayoutType.Unknown, layout.LayoutType);
        Assert.AreEqual("Title", layout.LayoutTypeToken);
        Assert.AreEqual("Title", (string?)WriteLayout(layout, result.Layout).Attribute("type"));
    }

    [TestMethod]
    public void RoundTrip_EveryLayoutAttribute_IsWrittenInSchemaOrder()
    {
        string attributes = "userDrawn=\"1\" preserve=\"true\" type=\"secHead\" matchingName=\"\" showMasterPhAnim=\"0\" showMasterSp=\"false\"";
        using Outcome outcome = Open(layout1: SldLayout(attributes, "<p:cSld name=\"Section Header\">" + Tree + "</p:cSld>"));
        (SlideLayout layout, SlideLayoutPartReadResult result) = outcome.ReadLayout(Layout1);

        Assert.AreEqual(SlideLayoutType.SectionHeader, layout.LayoutType);
        Assert.AreEqual(string.Empty, layout.MatchingName);
        Assert.IsTrue(layout.Preserve);
        Assert.IsTrue(layout.UserDrawn);
        Assert.IsFalse(layout.ShowMasterShapes);
        Assert.IsFalse(layout.ShowMasterPlaceholderAnimations);
        Assert.AreEqual("Section Header", layout.Name);
        Assert.IsFalse(layout.HasPreserved);

        XElement root = WriteLayout(layout, result.Layout);
        AssertSequence(
            root.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => a.Name.LocalName + "=" + a.Value),
            "showMasterSp=0",
            "showMasterPhAnim=0",
            "matchingName=",
            "type=secHead",
            "preserve=1",
            "userDrawn=1");
    }

    [TestMethod]
    public void Write_NewLayout_WritesTheRootAndTheRequiredShapeTree()
    {
        var layout = new SlideLayout(new Presentation()) { LayoutType = SlideLayoutType.TitleOnly, MatchingName = "Title Only" };

        XElement root = WriteLayout(layout, null);

        Assert.AreEqual(s_p + "sldLayout", root.Name);
        Assert.AreEqual("Title Only", (string?)root.Attribute("matchingName"));
        Assert.AreEqual("titleOnly", (string?)root.Attribute("type"));
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld");
        Assert.IsNotNull(root.Element(s_p + "cSld")!.Element(s_p + "spTree"));
    }

    // ---- p:sldLayout children (FR-PPTX-133, SR-PPTX-031) ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_LayoutChildrenWithoutHandlers_ArePreservedAtTheirSchemaSlots()
    {
        using Outcome outcome = Open(layout1: SldLayout(string.Empty, FullLayoutBody));
        (SlideLayout layout, _) = outcome.ReadLayout(Layout1);

        // Gaps after p:cSld: clrMapOvr 7, transition 8, timing 9, hf 10 (mapped into HeaderFooter, T07.06.05, not preserved), extLst 11.
        AssertSequence(
            Describe(layout.Preserved.Where(p => p.Kind == PreservedKind.Element)),
            "Element p:clrMapOvr BeforeChild(7)",
            "Element p:transition BeforeChild(8)",
            "Element p:timing BeforeChild(9)");
        Assert.AreEqual(new HeaderFooterFlags(SlideNumber: false, Header: false, Footer: true, DateTime: false), layout.HeaderFooter);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void RoundTrip_LayoutChildren_AreWrittenInSchemaOrder()
    {
        using Outcome outcome = Open(layout1: SldLayout(string.Empty, FullLayoutBody));
        (SlideLayout layout, SlideLayoutPartReadResult result) = outcome.ReadLayout(Layout1);

        XElement root = WriteLayout(layout, result.Layout);

        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMapOvr", "transition", "timing", "hf", "extLst");
        Assert.AreEqual("0", (string?)root.Element(s_p + "hf")!.Attribute("dt"));
        Assert.AreEqual("med", (string?)root.Element(s_p + "transition")!.Attribute("spd"));
        AssertSequence(
            root.Element(s_p + "extLst")!.Elements(s_p + "ext").Select(e => (string)e.Attribute("uri")!),
            "{33333333-0000-0000-0000-000000000003}");
    }

    [TestMethod]
    public void RoundTrip_LayoutChildrenOutOfOrder_AreWrittenInSchemaOrder()
    {
        // p:hf before p:clrMapOvr in the file: each preserved child of the schema has its own slot, so the write puts it back in schema order.
        string body = "<p:cSld>" + Tree + "</p:cSld><p:hf hdr=\"0\"/><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>";
        using Outcome outcome = Open(layout1: SldLayout(string.Empty, body));
        (SlideLayout layout, SlideLayoutPartReadResult result) = outcome.ReadLayout(Layout1);

        AssertSequence(WriteLayout(layout, result.Layout).Elements().Select(e => e.Name.LocalName), "cSld", "clrMapOvr", "hf");
    }

    [TestMethod]
    public void Read_Layout_FindsItsMaster()
    {
        using Outcome outcome = Open();
        (_, SlideLayoutPartReadResult result) = outcome.ReadLayout(Layout1);

        Assert.AreSame(outcome.Node(Master1), result.MasterPart);
    }

    [TestMethod]
    public void Read_LayoutWithoutMasterRelationship_HasNoMasterPart()
    {
        using Outcome outcome = Open();
        (_, SlideLayoutPartReadResult result) = outcome.ReadLayout(Layout4);

        Assert.IsNull(result.MasterPart);
    }

    [TestMethod]
    public void Read_LayoutWrongRoot_Throws()
    {
        using Outcome outcome = Open();
        var layout = new SlideLayout(outcome.Presentation);
        PartGraphNode part = outcome.Node(Master1);
        using PptxPartReader reader = outcome.Context.OpenPart(part.Part);

        _ = Assert.ThrowsExactly<ArgumentException>(() => SlideLayoutPartMapper.Read(outcome.Context, reader, layout, part));
    }

    [TestMethod]
    public void PlanRelationships_Layout_AddsTheMaster()
    {
        ImmutableArray<Relationship> planned = SlideLayoutPartMapper.PlanRelationships([], PartName.Parse(Layout1), PartName.Parse(Master1));

        AssertSequence(planned.Select(r => r.Id + " " + r.Type + " " + r.ResolvedTarget + " " + r.Target), "rId1 " + Odr + "slideMaster " + Master1 + " ../slideMasters/slideMaster1.xml");
    }

    [TestMethod]
    public void PlanRelationships_LayoutMovedToAnotherMaster_DropsTheOldMasterAndKeepsTheRest()
    {
        var oldMaster = new Relationship("rId1", Odr + "slideMaster", "../slideMasters/slideMaster1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse(Master1) };
        var image = new Relationship("rId2", Odr + "image", "../media/image1.png", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/media/image1.png") };

        ImmutableArray<Relationship> planned = SlideLayoutPartMapper.PlanRelationships([oldMaster, image], PartName.Parse(Layout1), PartName.Parse(Master2));

        // The new relationship takes the next identifier after the largest of the part, preserved ones included.
        AssertSequence(planned.Select(r => r.Id + " " + r.ResolvedTarget), "rId2 /ppt/media/image1.png", "rId3 " + Master2);
    }

    [TestMethod]
    public void PlanRelationships_Layout_KeepsTheExistingMasterRelationship()
    {
        var existing = new Relationship("rId5", Odr + "slideMaster", "../slideMasters/slideMaster1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse(Master1) };

        ImmutableArray<Relationship> planned = SlideLayoutPartMapper.PlanRelationships([existing], PartName.Parse(Layout1), PartName.Parse(Master1));

        Assert.AreEqual(1, planned.Length);
        Assert.AreSame(existing, planned[0]);
    }

    // ---- p:sldMaster: root, list of layouts, theme (FR-PPTX-134, SR-DOM-022) -----------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_Master_ReadsTheLayoutListAndFindsTheTheme()
    {
        using Outcome outcome = Open(master1: SldMaster("preserve=\"1\"", "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);

        Assert.IsTrue(result.Master.Preserve);
        Assert.AreSame(outcome.Node(Theme1), result.ThemePart);
        AssertSequence(result.Layouts.Select(l => l.Part.Name.Value + " " + l.RelationshipId + " " + l.Layout.PageId), Layout1 + " rId1 2147483649", Layout2 + " rId2 2147483650");

        // The layouts are not attached until AttachLayouts.
        Assert.AreEqual(0, result.Master.Layouts.Count);
        Assert.IsTrue(result.Layouts.All(l => l.Layout.Master is null));
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void AttachLayouts_KeepsTheFileIdsAndTheListOrder()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);

        SlideMasterPartMapper.AttachLayouts(outcome.Context, [result]);

        SlideMaster master = result.Master;
        AssertSequence(master.Layouts.Select(l => l.Id), 2147483649u, 2147483650u);
        Assert.AreSame(master, master.Layouts[0].Master);
        Assert.AreSame(master.Layouts[1], outcome.Presentation.FindById(2147483650));
        Assert.AreEqual(0, outcome.Sink.With("PS0702").Count);
    }

    [TestMethod]
    public void AttachLayouts_RepeatedOrInvalidIds_GetNewIdsWithPS0702()
    {
        // The first entry repeats the ID of the master, the second is not a number, the third has none (no diagnostic); the first master-and-layout ID free
        // after the reserved ones (2147483648 for the master, 2147483655 for the fourth entry) is 2147483656.
        string list = "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483648\" r:id=\"rId1\"/><p:sldLayoutId id=\"x\" r:id=\"rId2\"/>"
            + "<p:sldLayoutId r:id=\"rId4\"/><p:sldLayoutId id=\"2147483655\" r:id=\"rId5\"/></p:sldLayoutIdLst>";
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + list));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);

        SlideMasterPartMapper.AttachLayouts(outcome.Context, [result]);

        AssertSequence(result.Master.Layouts.Select(l => l.Id), 2147483656u, 2147483657u, 2147483658u, 2147483655u);
        // Both repairs are one fault of the part, which the reporter delivers once (FR-DIA-042).
        Assert.AreEqual(1, outcome.Sink.With("PS0702").Count);
    }

    [TestMethod]
    public void Read_LayoutListEntriesThatResolveToNoLayout_AreDropped()
    {
        // rId3 leads to the theme (PS2104), rId9 does not exist (PS2104), the third entry has no r:id (PS0410), the fourth repeats layout 1 (PS2109).
        string list = "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId3\"/>"
            + "<p:sldLayoutId id=\"2147483651\" r:id=\"rId9\"/><p:sldLayoutId id=\"2147483652\"/><p:sldLayoutId id=\"2147483653\" r:id=\"rId1\"/></p:sldLayoutIdLst>";
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + list));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);

        AssertSequence(result.Layouts.Select(l => l.Part.Name.Value), Layout1);
        // The two PS2104 repairs are one fault of the part, which the reporter delivers once (FR-DIA-042).
        Assert.AreEqual(1, outcome.Sink.With("PS2104").Count);
        Assert.AreEqual(1, outcome.Sink.With("PS0410").Count);
        Assert.AreEqual(1, outcome.Sink.With("PS2109").Count);
    }

    [TestMethod]
    public void Read_LayoutListedByTwoMasters_IsListedOnceWithPS2109()
    {
        string master2 = SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483660\" r:id=\"rId2\"/></p:sldLayoutIdLst>");
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts), master2: master2, master2ListsLayout1: true);
        var claimed = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);

        SlideMasterPartReadResult first = outcome.ReadMaster(0, claimed);
        SlideMasterPartReadResult second = outcome.ReadMaster(1, claimed);

        Assert.AreEqual(2, first.Layouts.Count);
        Assert.AreEqual(0, second.Layouts.Count);
        Assert.AreEqual(1, outcome.Sink.With("PS2109").Count);
    }

    [TestMethod]
    public void Read_LayoutListOverTheLimit_Throws()
    {
        using Outcome outcome = Open(
            master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts),
            limits: ResourceLimits.Server with { MaxLayoutsPerMaster = 1 });

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => outcome.ReadMaster(0));
    }

    [TestMethod]
    public void Read_SecondLayoutList_IsReadIntoTheSameList()
    {
        string lists = "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>"
            + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/></p:sldLayoutIdLst>";
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + lists));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);

        AssertSequence(result.Layouts.Select(l => l.Part.Name.Value), Layout1, Layout2);
        Assert.IsFalse(result.Master.Preserved.Any(p => p.LocalName == "sldLayoutIdLst"));
    }

    [TestMethod]
    public void Read_MasterWithoutTheme_HasNoThemePart()
    {
        using Outcome outcome = Open();
        SlideMasterPartReadResult result = outcome.ReadMaster(1);

        Assert.IsNull(result.ThemePart);
    }

    [TestMethod]
    public void Read_MasterWrongRoot_Throws()
    {
        using Outcome outcome = Open();
        PartGraphNode part = outcome.Node(Layout1);
        using PptxPartReader reader = outcome.Context.OpenPart(part.Part);

        _ = Assert.ThrowsExactly<ArgumentException>(() => SlideMasterPartMapper.Read(outcome.Context, reader, outcome.Presentation.Masters[0], part));
    }

    // ---- p:sldMaster children (SR-PPTX-032) ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_MasterChildrenWithoutHandlers_ArePreservedAtTheirSchemaSlots()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, FullMasterBody));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);

        // Gaps after p:cSld: clrMap 7, sldLayoutIdLst 8 (mapped), transition 9, timing 10, hf 11 (mapped into HeaderFooter, T07.06.05), txStyles 12, extLst 13.
        AssertSequence(
            Describe(result.Master.Preserved.Where(p => p.Kind == PreservedKind.Element)),
            "Element p:clrMap BeforeChild(7)",
            "Element p:transition BeforeChild(9)",
            "Element p:timing BeforeChild(10)",
            "Element p:txStyles BeforeChild(12)");
        Assert.AreEqual(new HeaderFooterFlags(Header: false), result.Master.HeaderFooter);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void RoundTrip_MasterChildren_AreWrittenInSchemaOrderWithTheLayoutList()
    {
        using Outcome outcome = Open(master1: SldMaster("preserve=\"1\"", FullMasterBody));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [result]);

        XElement root = WriteMaster(result);

        Assert.AreEqual("1", (string?)root.Attribute("preserve"));
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "sldLayoutIdLst", "transition", "timing", "hf", "txStyles", "extLst");
        AssertSequence(
            root.Element(s_p + "sldLayoutIdLst")!.Elements(s_p + "sldLayoutId").Select(e => (string)e.Attribute("id")! + " " + (string)e.Attribute(XName.Get("id", R))!),
            "2147483649 rId1",
            "2147483650 rId2");
        Assert.AreEqual("lt1", (string?)root.Element(s_p + "clrMap")!.Attribute("bg1"));
        Assert.IsNotNull(root.Element(s_p + "txStyles")!.Element(s_p + "titleStyle"));
        AssertSequence(
            root.Element(s_p + "extLst")!.Elements(s_p + "ext").Select(e => (string)e.Attribute("uri")!),
            "{44444444-0000-0000-0000-000000000004}");
    }

    [TestMethod]
    public void RoundTrip_MasterWithUnknownContent_KeepsItsPlace()
    {
        string body = "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + "<x:between/>" + TwoLayouts + "<p:txStyles/><x:last/>";
        using Outcome outcome = Open(master1: SldMaster(string.Empty, body));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [result]);

        AssertSequence(
            Describe(result.Master.Preserved.Where(p => p.Kind == PreservedKind.Element)),
            "Element p:clrMap BeforeChild(7)",
            "Element x:between BeforeChild(8)",
            "Element p:txStyles BeforeChild(12)",
            "Element x:last BeforeChild(13)");
        AssertSequence(WriteMaster(result).Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "between", "sldLayoutIdLst", "txStyles", "last");
    }

    [TestMethod]
    public void Read_RegisteredTextStylesHandler_ReadsTheChildAndItsWriterWritesItInPlace()
    {
        object? readOwner = null;
        var table = new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow(
                [PartKind.SlideMaster],
                null,
                "txStyles",
                11,
                (context, reader, owner) =>
                {
                    readOwner = owner;
                    _ = reader.ReadRawElement(out _);
                },
                (writer, owner) =>
                {
                    writer.WriteStartElement("p", "txStyles", P);
                    writer.WriteStartElement("p", "otherStyle", P);
                    writer.WriteEndElement();
                    writer.WriteEndElement();
                }),
        ]);
        using Outcome outcome = Open(master1: SldMaster(string.Empty, FullMasterBody));
        SlideMasterPartReadResult result = outcome.ReadMaster(0, options: new PageReadOptions { Handlers = table });
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [result]);

        Assert.AreSame(result.Master, readOwner);
        Assert.IsFalse(result.Master.Preserved.Any(p => p.LocalName == "txStyles"));
        XElement root = WriteMaster(result, table);
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld", "clrMap", "sldLayoutIdLst", "transition", "timing", "hf", "txStyles", "extLst");
        Assert.IsNotNull(root.Element(s_p + "txStyles")!.Element(s_p + "otherStyle"));
    }

    [TestMethod]
    public void Write_MasterWithoutLayouts_WritesNoLayoutList()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation);
        SlideMasterPartRelationships relationships = SlideMasterPartMapper.PlanRelationships(master, [], PartName.Parse(Master1), _ => throw new InvalidOperationException(), PartName.Parse(Theme1));

        var root = XElement.Parse(Write(stream => SlideMasterPartMapper.Write(master, relationships, stream, NewScope(), Master1)));

        Assert.AreEqual(s_p + "sldMaster", root.Name);
        Assert.IsNull(root.Attribute("preserve"));
        AssertSequence(root.Elements().Select(e => e.Name.LocalName), "cSld");
    }

    [TestMethod]
    public void Write_LayoutWithoutRelationship_Throws()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [result]);
        SlideMasterPartRelationships empty = SlideMasterPartMapper.PlanRelationships(new SlideMaster(outcome.Presentation), [], PartName.Parse(Master1), _ => default, PartName.Parse(Theme1));

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Write(stream => SlideMasterPartMapper.Write(result.Master, empty, stream, NewScope(), Master1)));
    }

    // ---- master relationships (FR-PPTX-134) ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PlanRelationships_NewMaster_RelatesTheLayoutsInOrderThenTheTheme()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [result]);

        SlideMasterPartRelationships plan = SlideMasterPartMapper.PlanRelationships(result.Master, [], PartName.Parse(Master1), PartOf(result), PartName.Parse(Theme1));

        AssertSequence(
            plan.Relationships.Select(r => r.Id + " " + r.Type + " " + r.Target),
            "rId1 " + Odr + "slideLayout ../slideLayouts/slideLayout1.xml",
            "rId2 " + Odr + "slideLayout ../slideLayouts/slideLayout2.xml",
            "rId3 " + Odr + "theme ../theme/theme1.xml");
        Assert.IsTrue(plan.TryGetId(result.Master.Layouts[1], out string? id));
        Assert.AreEqual("rId2", id);
    }

    [TestMethod]
    public void PlanRelationships_LoadedMaster_KeepsTheIdsAndDropsWhatNoLayoutOrThemeUses()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult result = outcome.ReadMaster(0);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [result]);
        ImmutableArray<Relationship> existing = [.. outcome.Node(Master1).Part.Relationships];

        // The second layout leaves the master and the master takes the second theme: the relationships to layout 2 (rId2) and theme 1 (rId3) are dropped, and so
        // are those to layouts 3 and 4 (rId4, rId5), which the master relates to without listing them; the hyperlink stays. The theme takes rId7, one more than the
        // largest identifier left.
        _ = result.Master.Layouts.DetachAt(1);
        SlideMasterPartRelationships plan = SlideMasterPartMapper.PlanRelationships(result.Master, existing, PartName.Parse(Master1), PartOf(result), PartName.Parse(Theme2));

        AssertSequence(
            plan.Relationships.Select(r => r.Id + " " + r.Target),
            "rId1 ../slideLayouts/slideLayout1.xml",
            "rId6 http://example.com/",
            "rId7 ../theme/theme2.xml");
        Assert.IsTrue(plan.TryGetId(result.Master.Layouts[0], out string? id));
        Assert.AreEqual("rId1", id);
    }

    // ---- layouts not listed (PS2120) and masters without layouts (PS2121) -------------------------------------------------------------------------------------------

    [TestMethod]
    public void AttachUnlistedLayouts_LayoutRelatedFromASlide_IsAttachedToItsMasterWithPS2120()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult first = outcome.ReadMaster(0);
        SlideMasterPartReadResult second = outcome.ReadMaster(1);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [first, second]);

        // Layout 1 is listed, layout 3 is not (and is named twice), layout 4 has no master relationship.
        IReadOnlyList<MasterLayoutPart> attached = SlideLayoutPartMapper.AttachUnlistedLayouts(
            outcome.Context,
            [outcome.Node(Layout1), outcome.Node(Layout3), null, outcome.Node(Layout3), outcome.Node(Layout4)],
            [first, second]);

        Assert.AreEqual(1, attached.Count);
        Assert.AreSame(outcome.Node(Layout3), attached[0].Part);
        Assert.AreEqual("rId4", attached[0].RelationshipId);
        SlideMaster master = first.Master;
        AssertSequence(master.Layouts.Select(l => l.Id), 2147483649u, 2147483650u, 2147483652u);
        Assert.AreSame(master, attached[0].Layout.Master);
        Assert.AreEqual(1, outcome.Sink.With("PS2120").Count);
        Assert.AreEqual(0, second.Master.Layouts.Count);
    }

    [TestMethod]
    public void AttachUnlistedLayouts_WithReport_LogsTheRepair()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult first = outcome.ReadMaster(0);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [first]);
        var report = new LoadReportBuilder(new RepairLog(outcome.Scope.Diagnostics));

        IReadOnlyList<MasterLayoutPart> attached = SlideLayoutPartMapper.AttachUnlistedLayouts(outcome.Context, [outcome.Node(Layout3)], [first], report);

        Assert.AreEqual(1, attached.Count);
        Assert.AreEqual(1, outcome.Sink.With("PS2120").Count);
    }

    [TestMethod]
    public void AttachUnlistedLayouts_UnlistedLayoutIsReadLikeAListedOne()
    {
        using Outcome outcome = Open(layout3: SldLayout("type=\"picTx\"", "<p:cSld name=\"Picture with Caption\">" + Tree + "</p:cSld>"));
        SlideMasterPartReadResult first = outcome.ReadMaster(0);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [first]);
        MasterLayoutPart attached = SlideLayoutPartMapper.AttachUnlistedLayouts(outcome.Context, [outcome.Node(Layout3)], [first]).Single();

        using PptxPartReader reader = outcome.Context.OpenPart(attached.Part.Part);
        SlideLayoutPartReadResult result = SlideLayoutPartMapper.Read(outcome.Context, reader, attached.Layout, attached.Part);

        Assert.AreEqual(SlideLayoutType.PictureWithCaption, attached.Layout.LayoutType);
        Assert.AreEqual("Picture with Caption", attached.Layout.Name);
        Assert.AreSame(first.Part, result.MasterPart);
    }

    [TestMethod]
    public void AddBlankLayouts_MasterWithoutLayouts_GetsABlankLayoutWithPS2121()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult first = outcome.ReadMaster(0);
        SlideMasterPartReadResult second = outcome.ReadMaster(1);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [first, second]);

        IReadOnlyList<SlideLayout> added = SlideMasterPartMapper.AddBlankLayouts(outcome.Context, outcome.Presentation.Masters, partName: m => ReferenceEquals(m, second.Master) ? Master2 : Master1);

        SlideLayout blank = added.Single();
        Assert.AreSame(second.Master, blank.Master);
        Assert.AreEqual(SlideLayoutType.Blank, blank.LayoutType);
        Assert.AreEqual("Blank", blank.Name);
        Assert.AreEqual(0, blank.Shapes.Shapes.Count);

        // The next free ID after the master IDs 2147483648 and 2147483651 (the presentation of the package lists them) and the layouts 2147483649 and 2147483650.
        Assert.AreEqual(2147483652u, blank.Id);
        Assert.AreEqual(2, first.Master.Layouts.Count);
        Diagnostic diagnostic = outcome.Sink.With("PS2121").Single();
        Assert.AreEqual(Master2, diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void AddBlankLayouts_EveryMasterHasLayouts_AddsNothing()
    {
        using Outcome outcome = Open(master1: SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts));
        SlideMasterPartReadResult first = outcome.ReadMaster(0);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [first]);

        IReadOnlyList<SlideLayout> added = SlideMasterPartMapper.AddBlankLayouts(outcome.Context, [first.Master]);

        Assert.AreEqual(0, added.Count);
        Assert.AreEqual(0, outcome.Sink.With("PS2121").Count);
    }

    [TestMethod]
    public void AddBlankLayouts_WithReport_LogsTheRepairAndTheBlankLayoutIsWritten()
    {
        using Outcome outcome = Open();
        SlideMasterPartReadResult second = outcome.ReadMaster(1);
        SlideMasterPartMapper.AttachLayouts(outcome.Context, [second]);
        var report = new LoadReportBuilder(new RepairLog(outcome.Scope.Diagnostics));

        SlideLayout blank = SlideMasterPartMapper.AddBlankLayouts(outcome.Context, [second.Master], report).Single();

        Assert.AreEqual(1, outcome.Sink.With("PS2121").Count);
        XElement layoutRoot = WriteLayout(blank, null);
        Assert.AreEqual("blank", (string?)layoutRoot.Attribute("type"));
        Assert.AreEqual("Blank", (string?)layoutRoot.Element(s_p + "cSld")!.Attribute("name"));

        SlideMasterPartRelationships plan = SlideMasterPartMapper.PlanRelationships(second.Master, [], PartName.Parse(Master2), _ => PartName.Parse("/ppt/slideLayouts/slideLayout5.xml"), PartName.Parse(Theme2));
        var masterRoot = XElement.Parse(Write(stream => SlideMasterPartMapper.Write(second.Master, plan, stream, NewScope(), Master2, new PageWriteOptions { Layout = second.Layout })));
        AssertSequence(
            masterRoot.Element(s_p + "sldLayoutIdLst")!.Elements(s_p + "sldLayoutId").Select(e => (string)e.Attribute("id")! + " " + (string)e.Attribute(XName.Get("id", R))!),
            blank.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + " rId1");
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------------------------

    private static string FullLayoutBody =>
        "<p:cSld name=\"Title Slide\">" + Tree + "</p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr><p:transition spd=\"med\"/>"
        + "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" nodeType=\"tmRoot\"/></p:par></p:tnLst></p:timing><p:hf sldNum=\"0\" hdr=\"0\" dt=\"0\"/>"
        + "<p:extLst><p:ext uri=\"{33333333-0000-0000-0000-000000000003}\"><x:three/></p:ext></p:extLst>";

    private static string FullMasterBody =>
        "<p:cSld>" + Tree + "</p:cSld>" + ClrMap + TwoLayouts + "<p:transition spd=\"slow\"/><p:timing/><p:hf hdr=\"0\"/>"
        + "<p:txStyles><p:titleStyle><a:lvl1pPr algn=\"l\"/></p:titleStyle><p:bodyStyle/><p:otherStyle/></p:txStyles>"
        + "<p:extLst><p:ext uri=\"{44444444-0000-0000-0000-000000000004}\"><x:four/></p:ext></p:extLst>";

    private static string SldLayout(string attributes, string body)
    {
        return "<p:sldLayout xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\" "
            + attributes + ">" + body + "</p:sldLayout>";
    }

    private static string SldMaster(string attributes, string body)
    {
        return "<p:sldMaster xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\" "
            + attributes + ">" + body + "</p:sldMaster>";
    }

    private static Outcome Open(
        string? master1 = null,
        string? master2 = null,
        string? layout1 = null,
        string? layout3 = null,
        bool master2ListsLayout1 = false,
        ResourceLimits? limits = null)
    {
        string minimalLayout = SldLayout(string.Empty, "<p:cSld>" + Tree + "</p:cSld>");
        string minimalMaster = SldMaster(string.Empty, "<p:cSld>" + Tree + "</p:cSld>" + ClrMap);
        return new Outcome(
            Package(master1 ?? minimalMaster, master2 ?? minimalMaster, layout1 ?? minimalLayout, layout3 ?? minimalLayout, master2ListsLayout1),
            limits ?? ResourceLimits.Server);
    }

    // The presentation lists master 1 (id 2147483648) and master 2 (id 2147483651). Master 1 relates to layouts 1 and 2 (rId1, rId2), to theme 1 (rId3), to
    // layouts 3 and 4 (rId4, rId5), which the default list does not name, and to an external hyperlink (rId6); master 2 relates to nothing, or to theme 2 (rId1)
    // and layout 1 (rId2) when it lists layout 1. Layouts 1 to 3 relate to master 1; layout 4 has no relationships.
    private static OpcBuilder Package(string master1Xml, string master2Xml, string layout1Xml, string layout3Xml, bool master2ListsLayout1)
    {
        string minimalLayout = SldLayout(string.Empty, "<p:cSld>" + Tree + "</p:cSld>");
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/>"
            + "<p:sldMasterId id=\"2147483651\" r:id=\"rId2\"/></p:sldMasterIdLst><p:sldIdLst/><p:sldSz cx=\"12192000\" cy=\"6858000\"/>"
            + "<p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
        presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
        presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster2.xml", id: "rId2");
        builder.AddPart(presentation);

        var master1 = new BuilderPart(Master1, Pml + "slideMaster+xml", master1Xml);
        master1.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
        master1.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout2.xml", id: "rId2");
        master1.AddRelationship(Odr + "theme", "../theme/theme1.xml", id: "rId3");
        master1.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout3.xml", id: "rId4");
        master1.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout4.xml", id: "rId5");
        master1.AddRelationship(Odr + "hyperlink", "http://example.com/", OpcTargetMode.External, id: "rId6");
        builder.AddPart(master1);

        var master2 = new BuilderPart(Master2, Pml + "slideMaster+xml", master2Xml);
        if (master2ListsLayout1)
        {
            master2.AddRelationship(Odr + "theme", "../theme/theme2.xml", id: "rId1");
            master2.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId2");
        }

        builder.AddPart(master2);

        foreach ((string name, string xml) in new[] { (Layout1, layout1Xml), (Layout2, minimalLayout), (Layout3, layout3Xml) })
        {
            var layout = new BuilderPart(name, Pml + "slideLayout+xml", xml);
            layout.AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml", id: "rId1");
            builder.AddPart(layout);
        }

        builder.AddPart(new BuilderPart(Layout4, Pml + "slideLayout+xml", minimalLayout));
        builder.AddPart(new BuilderPart(Theme1, "application/vnd.openxmlformats-officedocument.theme+xml", "<a:theme xmlns:a=\"" + A + "\" name=\"One\"/>"));
        builder.AddPart(new BuilderPart(Theme2, "application/vnd.openxmlformats-officedocument.theme+xml", "<a:theme xmlns:a=\"" + A + "\" name=\"Two\"/>"));
        return builder;
    }

    private static Func<SlideLayout, PartName> PartOf(SlideMasterPartReadResult result)
    {
        return layout => result.Layouts.Single(l => ReferenceEquals(l.Layout, layout)).Part.Name;
    }

    private static XElement WriteLayout(SlideLayout layout, PagePartLayout? pageLayout)
    {
        return XElement.Parse(Write(stream => SlideLayoutPartMapper.Write(layout, stream, NewScope(), Layout1, new PageWriteOptions { Layout = pageLayout })));
    }

    private static XElement WriteMaster(SlideMasterPartReadResult result, PptxElementHandlerTable? handlers = null)
    {
        SlideMasterPartRelationships plan = SlideMasterPartMapper.PlanRelationships(result.Master, [], PartName.Parse(Master1), PartOf(result), PartName.Parse(Theme1));
        return XElement.Parse(Write(stream => SlideMasterPartMapper.Write(result.Master, plan, stream, NewScope(), Master1, new PageWriteOptions { Layout = result.Layout, Handlers = handlers })));
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
    }

    // The text of the root element: the XML declaration and the line break after it are left out.
    private static string Write(Action<Stream> write)
    {
        using var stream = new MemoryStream();
        write(stream);
        string text = new UTF8Encoding(false).GetString(stream.ToArray()).TrimStart('\uFEFF');
        int root = text.IndexOf("<p:", StringComparison.Ordinal);
        return text[root..];
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    private static string[] Describe(IEnumerable<PreservedPayload> payloads)
    {
        return payloads.Select(payload =>
        {
            string name = string.IsNullOrEmpty(payload.Prefix) ? payload.LocalName : payload.Prefix + ":" + payload.LocalName;
            return payload.Kind + " " + name + " " + payload.Anchor;
        }).ToArray();
    }

    private sealed class Outcome : IDisposable
    {
        private readonly MemoryStream _source;
        private PresentationPartReadResult? _presentationResult;

        public Outcome(OpcBuilder builder, ResourceLimits limits)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(limits, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Context = new PptxReadContext(Scope);
            Presentation = new Presentation();
            PartGraphNode presentationPart = Node("/ppt/presentation.xml");
            using PptxPartReader reader = Context.OpenPart(presentationPart.Part);
            _presentationResult = new PresentationPartReader(Context, Presentation, presentationPart).Read(reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public PptxReadContext Context { get; }

        public Presentation Presentation { get; }

        public PartGraphNode Node(string name)
        {
            return Graph.GetNode(PartName.Parse(name))!;
        }

        public SlideMasterPartReadResult ReadMaster(int index, ISet<PartGraphNode>? claimed = null, PageReadOptions? options = null)
        {
            PresentationPagePart<SlideMaster> page = _presentationResult!.Masters[index];
            using PptxPartReader reader = Context.OpenPart(page.Part.Part);
            return SlideMasterPartMapper.Read(Context, reader, page.Page, page.Part, options, claimed);
        }

        public (SlideLayout Layout, SlideLayoutPartReadResult Result) ReadLayout(string name)
        {
            PartGraphNode part = Node(name);
            var layout = new SlideLayout(Presentation);
            using PptxPartReader reader = Context.OpenPart(part.Part);
            SlideLayoutPartReadResult result = SlideLayoutPartMapper.Read(Context, reader, layout, part);
            return (layout, result);
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
            _presentationResult = null;
        }
    }
}
