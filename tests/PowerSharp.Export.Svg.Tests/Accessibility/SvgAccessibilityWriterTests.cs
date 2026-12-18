// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Accessibility;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Accessibility;

/// <summary>
/// Tests of the accessibility markup (T29.10.03, FR-SVG-083 to FR-SVG-085, FR-SVG-017, SR-SVG-006, spec 29 section 6.7): the title and the roles of the
/// root, the roles, labels and <c>aria-hidden</c> of shapes and structure tags, their composition with the formatting callbacks, and the order of
/// the groups. The expected markup is written out from the spec; where a test reads the output back it does so with <see cref="XDocument"/>. Shapes
/// come from a real presentation, built by reflection because the document model has no public way yet to add a slide or a shape. The automated
/// check with axe-core (TR-SVG-006) runs in the browser harness of the page exporter and is not part of this unit suite.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgAccessibilityWriterTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly SizeF s_page = new(960f, 540f);

    private static readonly string[] s_roleOrder = ["id", "data-ref", "role", "aria-label"];

    private static readonly string[] s_roles = ["img", "img", null!, "group", null!];

    private static readonly string[] s_labels = ["Company logo", "Divider", null!, "Team photo", null!];

    private static readonly string[] s_hidden = [null!, null!, "true", null!, null!];

    private static readonly string[] s_modelLabels = ["From the model", "Kept"];

    private static readonly string[] s_groupAttributes = ["aria-label=second", "role=img", "aria-hidden=true"];

    private static readonly ShapeKind[] s_allKinds = [.. Enum.GetValues<ShapeKind>()];

    private static readonly ShapeKind[] s_imageKinds =
    [
        ShapeKind.Connector,
        ShapeKind.Picture,
        ShapeKind.Audio,
        ShapeKind.Video,
        ShapeKind.Chart,
        ShapeKind.SmartArt,
        ShapeKind.OleObject,
        ShapeKind.LegacyDiagram,
        ShapeKind.SlideZoom,
        ShapeKind.SectionZoom,
        ShapeKind.SummaryZoom,
        ShapeKind.Model3D,
        ShapeKind.CameraFeed,
        ShapeKind.Ink,
        ShapeKind.InkActions,
        ShapeKind.UnknownGraphicFrame,
        ShapeKind.UnknownContentPart,
        ShapeKind.UnknownShape,
    ];

    private sealed class Deck
    {
        internal Deck(params Shape[] shapes)
        {
            Presentation = Presentation.Create();
            Slide = Construct<Slide>(Presentation);
            object ids = typeof(Presentation).GetProperty("PageIds", Any)!.GetValue(Presentation)!;
            _ = ids.GetType().GetMethod("AssignNewId", Any)!.Invoke(ids, [Slide]);
            _ = Presentation.Slides.GetType().GetMethod("AttachLast", Any)!.Invoke(Presentation.Slides, [Slide]);
            foreach (Shape shape in shapes)
            {
                Slide.Shapes.Shapes.Add(shape);
            }

            Shapes = shapes;
            Refs = [.. shapes.Select(static shape => ElementRef.Of(shape))];
        }

        internal Presentation Presentation { get; }

        internal Slide Slide { get; }

        internal Shape[] Shapes { get; }

        internal IReadOnlyList<ElementRef> Refs { get; }

        internal SvgModelLookup Lookup => reference => reference.Resolve(Presentation).Node;

        internal DisplayListBuilder Page()
        {
            var builder = new DisplayListBuilder(s_page);
            foreach (ElementRef reference in Refs)
            {
                builder.BeginElement(reference.ToString());
                builder.EndElement();
            }

            return builder;
        }
    }

    private static T Construct<T>(params object[] arguments)
        where T : class
    {
        return (T)Activator.CreateInstance(typeof(T), Any, binder: null, arguments, culture: null)!;
    }

    private static AutoShape TextShape(string? altText = null, string? altTitle = null, bool decorative = false)
    {
        AutoShape shape = Construct<AutoShape>();
        shape.AltText = altText;
        shape.AltTextTitle = altTitle;
        shape.IsDecorative = decorative;
        return shape;
    }

    private static string Emit(Deck deck, Action<SvgShapeGroup>? onShape, bool accessibility = true)
    {
        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, new SvgDefinitions(), accessibility, onShape).EmitPage(deck.Page().Build());
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    private static XElement[] Groups(string svg)
    {
        return [.. XDocument.Parse(svg).Root!.Elements().Where(static e => e.Name.LocalName == "g")];
    }

    private static string? Attr(XElement element, string name)
    {
        return (string?)element.Attribute(name);
    }

    // ------------------------------------------------------------------ the title

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void ResolveTitle_FoldsWhiteSpaceRuns_AndTrims()
    {
        Assert.AreEqual("Q3 plan", SvgAccessibilityWriter.ResolveTitle("Q3 plan", 1));
        Assert.AreEqual("Q3 plan for 2027 now", SvgAccessibilityWriter.ResolveTitle("  Q3\r\nplan\tfor \u000B 2027\u2028now\n", 1));
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void ResolveTitle_WithoutTitleText_UsesTheFallbackWithTheSlideNumber()
    {
        Assert.AreEqual("Slide 3", SvgAccessibilityWriter.ResolveTitle(null, 3));
        Assert.AreEqual("Slide 12", SvgAccessibilityWriter.ResolveTitle(string.Empty, 12));
        Assert.AreEqual("Slide 4", SvgAccessibilityWriter.ResolveTitle(" \r\n\t ", 4));
        Assert.AreEqual("Folie 5 von X", SvgAccessibilityWriter.ResolveTitle(null, 5, "Folie {0} von X"));
        Assert.AreEqual("{x} 6", SvgAccessibilityWriter.ResolveTitle(null, 6, "{x} {0}"));
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void ResolveTitle_IsCutAt255Units_WithoutASpaceOrHalfAPairAtTheEnd()
    {
        Assert.AreEqual(new string('a', 255), SvgAccessibilityWriter.ResolveTitle(new string('a', 300), 1));
        Assert.AreEqual(new string('a', 255), SvgAccessibilityWriter.ResolveTitle(new string('a', 255), 1));

        // 254 letters, a space and a letter would end in a space after the cut at 255; the fold leaves the letters only.
        Assert.AreEqual(new string('a', 254), SvgAccessibilityWriter.ResolveTitle(new string('a', 254) + " b", 1));
        Assert.AreEqual(new string('a', 253) + " b", SvgAccessibilityWriter.ResolveTitle(new string('a', 253) + " b c", 1));

        // U+1F600 is two units: after 254 letters only its first half would fit.
        Assert.AreEqual(new string('a', 254), SvgAccessibilityWriter.ResolveTitle(new string('a', 254) + "\U0001F600", 1));
        Assert.AreEqual(new string('a', 253) + "\U0001F600", SvgAccessibilityWriter.ResolveTitle(new string('a', 253) + "\U0001F600", 1));
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void ResolveTitle_SlideNumberBelowOne_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgAccessibilityWriter.ResolveTitle("x", 0));
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void TitleId_IsThePrefixAndTitle()
    {
        Assert.AreEqual("title", SvgAccessibilityWriter.TitleId(string.Empty));
        Assert.AreEqual("deck-title", SvgAccessibilityWriter.TitleId("deck-"));
    }

    // ------------------------------------------------------------------ the root

    private static string Root(string prefix, string title, string? language)
    {
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = SvgRootWriter.Start(writer, SvgProfile.Svg2, new SvgSizing(), 960d, 540d, language: language);
            _ = SvgAccessibilityWriter.WriteRootAttributes(writer, prefix);
            _ = SvgAccessibilityWriter.WriteTitle(writer, prefix, title);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void Root_CarriesTheRoles_AndALabelledByThatPointsAtTheTitle()
    {
        string svg = Root(string.Empty, "Q3 & plans <draft>", "en-US");

        Assert.AreEqual(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1280px\" height=\"720px\" viewBox=\"0 0 960 540\" lang=\"en-US\" "
            + "role=\"graphics-document\" aria-roledescription=\"slide\" aria-labelledby=\"title\">"
            + "<title id=\"title\">Q3 &amp; plans &lt;draft&gt;</title></svg>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void Root_WithAnIdPrefix_UsesItForTheTitleIdAndTheReference()
    {
        XElement root = XDocument.Parse(Root("deck-", "Intro", language: null)).Root!;
        XElement title = root.Elements().First();

        Assert.AreEqual("deck-title", Attr(title, "id"));
        Assert.AreEqual("deck-title", Attr(root, "aria-labelledby"));
        Assert.AreEqual("title", title.Name.LocalName);
        Assert.AreEqual("Intro", title.Value);
        Assert.IsNull(root.Attribute("lang"));
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void Root_NeedsExactlyTheRootOpen()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, writeDeclaration: false);

        _ = Assert.ThrowsExactly<ArgumentException>(() => SvgAccessibilityWriter.WriteRootAttributes(writer, string.Empty));
        _ = Assert.ThrowsExactly<ArgumentException>(() => SvgAccessibilityWriter.WriteTitle(writer, string.Empty, "x"));

        _ = writer.StartElement("svg", "http://www.w3.org/2000/svg").StartElement("g");
        _ = Assert.ThrowsExactly<ArgumentException>(() => SvgAccessibilityWriter.WriteRootAttributes(writer, string.Empty));
        _ = Assert.ThrowsExactly<ArgumentException>(() => SvgAccessibilityWriter.WriteTitle(writer, string.Empty, "x"));
    }

    // ------------------------------------------------------------------ the rule per kind

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForKind_GraphicsWithAlternateText_AreImagesWithTheLabel()
    {
        foreach (ShapeKind kind in s_imageKinds)
        {
            SvgAccessibilityAttributes attributes = SvgAccessibilityWriter.ForKind(kind, isDecorative: false, "A bar chart", hostsText: false);

            Assert.AreEqual(new SvgAccessibilityAttributes("img", "A bar chart", Hidden: false), attributes, kind.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForKind_GroupsTablesAndTextShapes_AreGroupsWithTheLabel()
    {
        var expected = new SvgAccessibilityAttributes("group", "Team", Hidden: false);

        Assert.AreEqual(expected, SvgAccessibilityWriter.ForKind(ShapeKind.Group, false, "Team", hostsText: false));
        Assert.AreEqual(expected, SvgAccessibilityWriter.ForKind(ShapeKind.Table, false, "Team", hostsText: false));
        Assert.AreEqual(expected, SvgAccessibilityWriter.ForKind(ShapeKind.TextBox, false, "Team", hostsText: false));
        Assert.AreEqual(expected, SvgAccessibilityWriter.ForKind(ShapeKind.AutoShape, false, "Team", hostsText: true));
        Assert.AreEqual(
            new SvgAccessibilityAttributes("img", "Team", Hidden: false),
            SvgAccessibilityWriter.ForKind(ShapeKind.AutoShape, false, "Team", hostsText: false));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForKind_WithoutAlternateText_NeedsNothing()
    {
        foreach (ShapeKind kind in s_allKinds)
        {
            Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForKind(kind, false, null, hostsText: false), kind.ToString());
            Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForKind(kind, false, " \r\n", hostsText: true), kind.ToString());
        }

        Assert.IsTrue(SvgAccessibilityAttributes.None.IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForKind_DecorativeContent_IsHiddenWhateverElseIsKnown()
    {
        foreach (ShapeKind kind in s_allKinds)
        {
            SvgAccessibilityAttributes attributes = SvgAccessibilityWriter.ForKind(kind, isDecorative: true, "A logo", hostsText: true);

            Assert.AreEqual(new SvgAccessibilityAttributes(null, null, Hidden: true), attributes, kind.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForKind_UndefinedKind_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgAccessibilityWriter.ForKind((ShapeKind)99, false, "x", false));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgAccessibilityWriter.ForKind((ShapeKind)(-1), false, "x", false));
    }

    // ------------------------------------------------------------------ the rule per shape

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForShape_UsesTheAccessibleNameOfTheShape_TitleFirst()
    {
        AutoShape both = TextShape(altText: "A long description", altTitle: "Short name");
        AutoShape onlyText = TextShape(altText: "Only the text");
        AutoShape blankTitle = TextShape(altText: "Fallback to text", altTitle: "  ");

        Assert.AreEqual("Short name", SvgAccessibilityWriter.ForShape(both, static _ => false).Label);
        Assert.AreEqual("Only the text", SvgAccessibilityWriter.ForShape(onlyText, static _ => false).Label);
        Assert.AreEqual("Fallback to text", SvgAccessibilityWriter.ForShape(blankTitle, static _ => false).Label);
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForShape_AutoShapeWithAlternateText_IsAGroupUntilTheModelSaysThatItHoldsNoText()
    {
        AutoShape shape = TextShape(altText: "Arrow icon");

        Assert.AreEqual(new SvgAccessibilityAttributes("group", "Arrow icon", Hidden: false), SvgAccessibilityWriter.ForShape(shape));
        Assert.AreEqual(new SvgAccessibilityAttributes("group", "Arrow icon", Hidden: false), SvgAccessibilityWriter.ForShape(shape, static _ => true));
        Assert.AreEqual(new SvgAccessibilityAttributes("img", "Arrow icon", Hidden: false), SvgAccessibilityWriter.ForShape(shape, static _ => false));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForShape_WithoutOrWithBlankAlternateText_NeedsNothing()
    {
        Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForShape(TextShape()));
        Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForShape(TextShape(altText: string.Empty, altTitle: " ")));
        AutoShape named = TextShape();
        named.Name = "Rectangle 4";
        Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForShape(named, static _ => false));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForShape_DecorativeShape_IsHidden_EvenWithAlternateText()
    {
        Assert.AreEqual(
            SvgAccessibilityAttributes.Hide(),
            SvgAccessibilityWriter.ForShape(TextShape(altText: "A swirl", decorative: true), static _ => false));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ForShape_ConnectorAndGroup_FollowTheirKind()
    {
        Connector connector = Construct<Connector>();
        connector.AltText = "Link between the boxes";
        GroupShape group = Construct<GroupShape>();
        group.AltText = "Org chart";
        GroupShape unnamed = Construct<GroupShape>();

        Assert.AreEqual(new SvgAccessibilityAttributes("img", "Link between the boxes", Hidden: false), SvgAccessibilityWriter.ForShape(connector));
        Assert.AreEqual(new SvgAccessibilityAttributes("group", "Org chart", Hidden: false), SvgAccessibilityWriter.ForShape(group));
        Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForShape(unnamed));
    }

    // ------------------------------------------------------------------ the rule per tag

    [TestMethod]
    [Requirement("SR-SVG-006")]
    [Requirement("FR-SVG-084")]
    public void ForTag_FigureAndFormulaWithAlternateText_AreImages()
    {
        Assert.AreEqual(
            new SvgAccessibilityAttributes("img", "Revenue by quarter", Hidden: false),
            SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.Figure, alternateText: "Revenue by quarter")));
        Assert.AreEqual(
            new SvgAccessibilityAttributes("img", "x squared", Hidden: false),
            SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.Formula, alternateText: "x squared", actualText: "x2")));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    [Requirement("FR-SVG-084")]
    public void ForTag_FigureWithPresentButEmptyAlternateText_IsDecorative()
    {
        Assert.AreEqual(SvgAccessibilityAttributes.Hide(), SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.Figure, alternateText: string.Empty)));
        Assert.AreEqual(SvgAccessibilityAttributes.Hide(), SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.Formula, alternateText: "  ")));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void ForTag_WithoutAlternateText_NeedsNothing_AndTextRolesStayPlain()
    {
        Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.Figure)));
        Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.P, title: "A paragraph")));
        Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.P, alternateText: string.Empty)));
        Assert.AreEqual(SvgAccessibilityAttributes.None, SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.H1, alternateText: null, readingOrder: 3)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void ForTag_OtherRolesWithAlternateText_AreGroups()
    {
        Assert.AreEqual(
            new SvgAccessibilityAttributes("group", "Pricing table", Hidden: false),
            SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.Table, alternateText: "Pricing table")));
        Assert.AreEqual(
            new SvgAccessibilityAttributes("group", "Key points", Hidden: false),
            SvgAccessibilityWriter.ForTag(new StructureTag(StructureRole.L, alternateText: "Key points")));
    }

    // ------------------------------------------------------------------ writing the attributes

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void Write_PutsRoleLabelAndHiddenOnTheOpenStartTag_InThatOrder_Escaped()
    {
        var body = new SvgPageBuffer();
        _ = body.StartElement("g");
        _ = SvgAccessibilityWriter.Write(body, new SvgAccessibilityAttributes("img", "5 > 3 & \"quoted\"", Hidden: false));
        _ = body.EndElement();
        _ = body.StartElement("g");
        _ = SvgAccessibilityWriter.Write(body, SvgAccessibilityAttributes.Hide());
        _ = body.EndElement();
        _ = body.StartElement("g");
        _ = SvgAccessibilityWriter.Write(body, SvgAccessibilityAttributes.None);
        _ = body.EndElement();
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        Assert.AreEqual(
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g role=\"img\" aria-label=\"5 &gt; 3 &amp; &quot;quoted&quot;\" />"
            + "<g aria-hidden=\"true\" /><g /></svg>",
            text.ToString());
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void Apply_SetsTheAttributesOfAGroup_AndReplacesWhatIsThere()
    {
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");
        group.SetAttribute("aria-label", "first");

        SvgAccessibilityWriter.Apply(group, new SvgAccessibilityAttributes("img", "second", Hidden: true));

        CollectionAssert.AreEqual(
            s_groupAttributes,
            group.Attributes.Select(static a => a.Key + "=" + a.Value).ToArray());
        SvgAccessibilityWriter.Apply(group, SvgAccessibilityAttributes.None);
        Assert.HasCount(3, group.Attributes);
    }

    // ------------------------------------------------------------------ in the page

    [TestMethod]
    [Requirement("FR-SVG-084")]
    [Requirement("FR-SVG-085")]
    public void Page_WritesRolesLabelsAndHidden_InDisplayListOrder()
    {
        AutoShape picture = TextShape(altText: "Company logo");
        Connector line = Construct<Connector>();
        line.AltText = "Divider";
        AutoShape swirl = TextShape(altText: "ignored", decorative: true);
        GroupShape group = Construct<GroupShape>();
        group.AltTextTitle = "Team photo";
        AutoShape plain = TextShape();
        var deck = new Deck(picture, line, swirl, group, plain);
        Action<SvgShapeGroup>? onShape = SvgAccessibilityWriter.CreateShapeAction(deck.Lookup, accessibility: true, callback: null, static _ => false);

        XElement[] groups = Groups(Emit(deck, onShape));

        CollectionAssert.AreEqual(
            deck.Refs.Select(static r => r.ToString()).ToArray(),
            groups.Select(static g => Attr(g, "data-ref")).ToArray());
        CollectionAssert.AreEqual(
            s_roles,
            groups.Select(static g => Attr(g, "role")).ToArray());
        CollectionAssert.AreEqual(
            s_labels,
            groups.Select(static g => Attr(g, "aria-label")).ToArray());
        CollectionAssert.AreEqual(
            s_hidden,
            groups.Select(static g => Attr(g, "aria-hidden")).ToArray());
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void Page_AttributesFollowIdAndDataRef_InTheOrderRoleLabelHidden()
    {
        var deck = new Deck(TextShape(altText: "Logo"));
        Action<SvgShapeGroup>? onShape = SvgAccessibilityWriter.CreateShapeAction(deck.Lookup, true, null, static _ => false);

        XElement group = Groups(Emit(deck, onShape)).Single();

        CollectionAssert.AreEqual(
            s_roleOrder,
            group.Attributes().Select(static a => a.Name.LocalName).ToArray());
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void CreateShapeAction_WithAccessibilityOff_ReturnsTheCallbackItself()
    {
        var deck = new Deck(TextShape(altText: "Logo"));
        Action<SvgShapeGroup> callback = static _ => { };

        Assert.IsNull(SvgAccessibilityWriter.CreateShapeAction(deck.Lookup, accessibility: false, callback: null));
        Assert.AreSame(callback, SvgAccessibilityWriter.CreateShapeAction(deck.Lookup, accessibility: false, callback));

        XElement group = Groups(Emit(deck, SvgAccessibilityWriter.CreateShapeAction(deck.Lookup, false, null), accessibility: false)).Single();
        Assert.IsNull(group.Attribute("role"));
        Assert.IsNull(group.Attribute("aria-label"));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    [Requirement("FR-SVG-087")]
    public void Callback_AriaLabel_WinsOverTheAlternateText_AndTheCallbackSeesTheDefaults()
    {
        var deck = new Deck(TextShape(altText: "From the model"), TextShape(altText: "Kept"));
        var seen = new List<string?>();
        var invoker = SvgCallbackInvoker.For(
            new SvgCallbacks(OnShape: context =>
            {
                if (context.Ref == deck.Refs[0])
                {
                    context.SetAriaLabel("From the callback");
                }
            }),
            deck.Presentation);
        Action<SvgShapeGroup>? onShape = SvgAccessibilityWriter.CreateShapeAction(
            deck.Lookup,
            accessibility: true,
            group =>
            {
                seen.Add(group.Attributes.FirstOrDefault(static a => a.Key == "aria-label").Value);
                invoker.InvokeShape(group);
            },
            static _ => false);

        XElement[] groups = Groups(Emit(deck, onShape));

        CollectionAssert.AreEqual(s_modelLabels, seen);
        Assert.AreEqual("From the callback", Attr(groups[0], "aria-label"));
        Assert.AreEqual("img", Attr(groups[0], "role"));
        Assert.AreEqual("Kept", Attr(groups[1], "aria-label"));
        Assert.HasCount(1, groups[0].Attributes().Where(static a => a.Name.LocalName == "aria-label"));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void Callback_LabelOnADecorativeShape_DoesNotMakeItVisibleToAssistiveTechnology()
    {
        var deck = new Deck(TextShape(altText: "A swirl", decorative: true));
        var invoker = SvgCallbackInvoker.For(new SvgCallbacks(OnShape: static context => context.SetAriaLabel("Label")), deck.Presentation);
        Action<SvgShapeGroup>? onShape = SvgAccessibilityWriter.CreateShapeAction(deck.Lookup, true, invoker.InvokeShape);

        XElement group = Groups(Emit(deck, onShape)).Single();

        Assert.AreEqual("true", Attr(group, "aria-hidden"));
        Assert.AreEqual("Label", Attr(group, "aria-label"));
        Assert.IsNull(group.Attribute("role"));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void CreateShapeAction_RefThatIsNotAShape_GetsNoAttributes_AndTheCallbackStillRuns()
    {
        var deck = new Deck(TextShape(altText: "Logo"));
        int calls = 0;
        Action<SvgShapeGroup>? onShape = SvgAccessibilityWriter.CreateShapeAction(static _ => null, true, _ => calls++);

        XElement group = Groups(Emit(deck, onShape)).Single();

        Assert.AreEqual(1, calls);
        Assert.IsNull(group.Attribute("role"));
        Assert.IsNull(group.Attribute("aria-label"));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void Labels_AreEscapedInTheGroup()
    {
        var deck = new Deck(TextShape(altText: "Sales \"Q3\" <up> & more"));
        Action<SvgShapeGroup>? onShape = SvgAccessibilityWriter.CreateShapeAction(deck.Lookup, true, null, static _ => false);

        string svg = Emit(deck, onShape);

        Assert.Contains("aria-label=\"Sales &quot;Q3&quot; &lt;up&gt; &amp; more\"", svg, StringComparison.Ordinal);
        Assert.AreEqual("Sales \"Q3\" <up> & more", Attr(Groups(svg).Single(), "aria-label"));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void NullArguments_Throw()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgAccessibilityWriter.ForShape(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgAccessibilityWriter.ForTag(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgAccessibilityWriter.Apply(null!, SvgAccessibilityAttributes.None));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgAccessibilityWriter.Write(null!, SvgAccessibilityAttributes.None));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgAccessibilityWriter.CreateShapeAction(null!, true, null));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgAccessibilityWriter.TitleId(null!));
    }
}
