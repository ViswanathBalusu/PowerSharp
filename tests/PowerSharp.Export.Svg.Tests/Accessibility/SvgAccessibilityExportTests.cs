// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Reflection;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Accessibility;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Accessibility;

/// <summary>
/// Tests of the accessibility markup as the page emitter writes it (T29.10.04, FR-SVG-083 to FR-SVG-085, SR-SVG-006, TR-SVG-006): the groups of structure tags, the attributes
/// of shape groups from the model, the root attributes and the title, and the order of the elements. The expected markup is written out from the spec; where a test reads the output back it
/// does so with <see cref="XDocument"/>. The structural check at the end stands in for the automated accessibility check of TR-SVG-006 (axe-core in the browser harness, which does not exist yet):
/// it applies the rules of the SVG accessibility mapping that the markup can break by itself.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgAccessibilityExportTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly SizeF s_page = new(960f, 540f);

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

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

            Refs = [.. shapes.Select(static shape => ElementRef.Of(shape))];
        }

        internal Presentation Presentation { get; }

        internal Slide Slide { get; }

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

    private static DisplayListBuilder Builder()
    {
        return new DisplayListBuilder(s_page);
    }

    private static void Tagged(DisplayListBuilder builder, StructureTag tag, Action? inner = null)
    {
        builder.BeginTag(builder.AddTag(tag));
        inner?.Invoke();
        builder.EndTag();
    }

    private static void Square(DisplayListBuilder builder)
    {
        var path = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(1f, 0f)).LineTo(new Vector2(1f, 1f)).LineTo(new Vector2(0f, 1f)).Close().ToPath();
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(s_red)));
    }

    private static string Emit(DisplayListBuilder builder, bool accessibility = true, SvgModelLookup? lookup = null, Action<SvgShapeGroup>? onShape = null, Func<Shape, bool>? hostsText = null)
    {
        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, new SvgDefinitions(), accessibility, onShape, modelLookup: lookup, hostsText: hostsText).EmitPage(builder.Build());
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

    private static string Inner(string svg)
    {
        const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\">";
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        Assert.EndsWith("</svg>", svg);
        return svg[Open.Length..^"</svg>".Length];
    }

    private const string Red = "<rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#ff0000\" />";

    // ------------------------------------------------------------------ structure tags (SR-SVG-006, FR-SVG-084)

    [TestMethod]
    [Requirement("SR-SVG-006")]
    [Requirement("FR-SVG-084")]
    public void AFigureWithAlternateText_IsAnImageGroupWithALabel()
    {
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Figure, "Revenue by quarter"), () => Square(builder));

        Assert.AreEqual("<g role=\"img\" aria-label=\"Revenue by quarter\">" + Red + "</g>", Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void AFormulaWithAlternateText_IsAnImageGroup()
    {
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Formula, "E equals m c squared"), () => Square(builder));

        Assert.AreEqual("<g role=\"img\" aria-label=\"E equals m c squared\">" + Red + "</g>", Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void AnotherRoleWithAlternateText_IsAGroupWithALabel()
    {
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Sect, "Agenda"), () => Square(builder));

        Assert.AreEqual("<g role=\"group\" aria-label=\"Agenda\">" + Red + "</g>", Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    [Requirement("FR-SVG-084")]
    public void AFigureWithEmptyAlternateText_IsDecorative_AndHidden()
    {
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Figure, string.Empty), () => Square(builder));

        Assert.AreEqual("<g aria-hidden=\"true\">" + Red + "</g>", Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void ATagWithoutAlternateText_WritesNoGroup()
    {
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Sect), () => Tagged(builder, new StructureTag(StructureRole.Span, actualText: "x", title: "T"), () => Square(builder)));

        Assert.AreEqual(Red, Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void WithoutAccessibility_NoTagWritesAGroup()
    {
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Figure, "Revenue"), () => Tagged(builder, new StructureTag(StructureRole.Figure, string.Empty), () => Square(builder)));

        Assert.AreEqual(Red, Inner(Emit(builder, accessibility: false)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    [Requirement("FR-SVG-085")]
    public void NestedTags_NestTheirGroups_InDisplayListOrder()
    {
        DisplayListBuilder builder = Builder();
        Tagged(
            builder,
            new StructureTag(StructureRole.Sect, "Outer"),
            () =>
            {
                Square(builder);
                Tagged(builder, new StructureTag(StructureRole.Figure, "Inner"), () => Square(builder));
                Square(builder);
            });

        Assert.AreEqual(
            "<g role=\"group\" aria-label=\"Outer\">" + Red + "<g role=\"img\" aria-label=\"Inner\">" + Red + "</g>" + Red + "</g>",
            Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    [Requirement("FR-SVG-022")]
    public void ATagInsideATransform_IsWrittenInsideTheGroupOfTheTransform()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Matrix3x2.CreateTranslation(5f, 6f));
        Tagged(builder, new StructureTag(StructureRole.Figure, "Logo"), () => Square(builder));
        builder.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(1 0 0 1 5 6)\"><g role=\"img\" aria-label=\"Logo\">" + Red + "</g></g>", Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void ATagThatDrawsNothing_StillWritesItsEmptyGroup_AndKeepsTheStructureBalanced()
    {
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Figure, "Empty"));
        Square(builder);

        Assert.AreEqual("<g role=\"img\" aria-label=\"Empty\" />" + Red, Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    [Requirement("FR-SVG-017")]
    public void ATagInsideAnArtifact_AndAnArtifactInsideATag_BothClose()
    {
        DisplayListBuilder builder = Builder();
        builder.BeginArtifact(ArtifactKind.Layout);
        Tagged(builder, new StructureTag(StructureRole.Figure, "Frame"), () => Square(builder));
        builder.EndArtifact();
        Tagged(
            builder,
            new StructureTag(StructureRole.Sect, "Body"),
            () =>
            {
                builder.BeginArtifact(ArtifactKind.Layout);
                Square(builder);
                builder.EndArtifact();
            });

        Assert.AreEqual(
            "<g aria-hidden=\"true\"><g role=\"img\" aria-label=\"Frame\">" + Red + "</g></g>"
            + "<g role=\"group\" aria-label=\"Body\"><g aria-hidden=\"true\">" + Red + "</g></g>",
            Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void LabelsAndAttributeValues_AreEscaped()
    {
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Figure, "A \"quoted\" <b> & more"), () => Square(builder));

        string svg = Emit(builder);

        Assert.AreEqual("A \"quoted\" <b> & more", (string?)XDocument.Parse(svg).Root!.Elements().Single().Attribute("aria-label"));
        Assert.DoesNotContain("<b>", svg);
    }

    // ------------------------------------------------------------------ shapes from the model (FR-SVG-084)

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void ShapeGroups_GetTheirAttributes_FromTheModel_WhenTheEmitterHasALookup()
    {
        var deck = new Deck(TextShape(altText: "Company logo"), TextShape(decorative: true), TextShape());

        XElement[] groups = [.. XDocument.Parse(Emit(deck.Page(), lookup: deck.Lookup, hostsText: static _ => false)).Root!.Elements()];

        Assert.AreEqual(3, groups.Length);
        Assert.AreEqual("img", (string?)groups[0].Attribute("role"));
        Assert.AreEqual("Company logo", (string?)groups[0].Attribute("aria-label"));
        Assert.AreEqual("true", (string?)groups[1].Attribute("aria-hidden"));
        Assert.IsNull(groups[1].Attribute("role"));
        Assert.IsNull(groups[2].Attribute("role"));
        Assert.IsNull(groups[2].Attribute("aria-label"));
        Assert.IsNull(groups[2].Attribute("aria-hidden"));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void AShapeThatHostsText_IsAGroup_NotAnImage_SoItsTextStaysReadable()
    {
        var deck = new Deck(TextShape(altText: "Title text"));

        XElement group = XDocument.Parse(Emit(deck.Page(), lookup: deck.Lookup)).Root!.Elements().Single();

        Assert.AreEqual("group", (string?)group.Attribute("role"));
        Assert.AreEqual("Title text", (string?)group.Attribute("aria-label"));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void AnAttributeThatTheCallbackSets_ReplacesTheDefault_AndTheCallbackSeesIt()
    {
        var deck = new Deck(TextShape(altText: "From the model"));
        string? seen = null;

        XElement group = XDocument.Parse(Emit(
            deck.Page(),
            lookup: deck.Lookup,
            hostsText: static _ => false,
            onShape: shape =>
            {
                seen = shape.Attributes.Where(static a => a.Key == "aria-label").Select(static a => a.Value).SingleOrDefault();
                shape.SetAttribute("aria-label", "From the callback");
            })).Root!.Elements().Single();

        Assert.AreEqual("From the model", seen);
        Assert.AreEqual("From the callback", (string?)group.Attribute("aria-label"));
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void WithoutAccessibility_ShapeGroupsGetNoAccessibilityAttributes()
    {
        var deck = new Deck(TextShape(altText: "Company logo"), TextShape(decorative: true));

        foreach (XElement group in XDocument.Parse(Emit(deck.Page(), accessibility: false, lookup: deck.Lookup)).Root!.Elements())
        {
            Assert.IsNull(group.Attribute("role"));
            Assert.IsNull(group.Attribute("aria-label"));
            Assert.IsNull(group.Attribute("aria-hidden"));
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-084")]
    public void WithoutALookup_TheEmitterAddsNoShapeAttributes_AndTheCallbackStillRuns()
    {
        var deck = new Deck(TextShape(altText: "Company logo"));
        int calls = 0;

        XElement group = XDocument.Parse(Emit(deck.Page(), onShape: _ => calls++)).Root!.Elements().Single();

        Assert.AreEqual(1, calls);
        Assert.IsNull(group.Attribute("role"));
    }

    // ------------------------------------------------------------------ the root and the title (FR-SVG-083)

    private static string Document(bool accessibility, string prefix, string? slideTitle, int slideNumber, string? language = "en-US")
    {
        var definitions = new SvgDefinitions(prefix);
        var body = new SvgPageBuffer();
        DisplayListBuilder builder = Builder();
        Tagged(builder, new StructureTag(StructureRole.Figure, "Logo"), () => Square(builder));
        new SvgPageEmitter(body, definitions, accessibility).EmitPage(builder.Build());

        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = SvgRootWriter.Start(writer, SvgProfile.Svg2, new SvgSizing(), 960d, 540d, language: language);
            _ = SvgPageEmitter.WriteRootAccessibility(writer, prefix, accessibility);
            _ = SvgPageEmitter.WriteTitle(writer, prefix, accessibility, slideTitle, slideNumber);
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    [Requirement("FR-SVG-084")]
    public void ADocumentWithAccessibility_HasTheRootRoles_ThenTheTitle_ThenTheContent()
    {
        string svg = Document(accessibility: true, "deck-", "Quarterly   review\n2027", 3);

        Assert.AreEqual(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1280px\" height=\"720px\" viewBox=\"0 0 960 540\" lang=\"en-US\" "
            + "role=\"graphics-document\" aria-roledescription=\"slide\" aria-labelledby=\"deck-title\">"
            + "<title id=\"deck-title\">Quarterly review 2027</title>"
            + "<g role=\"img\" aria-label=\"Logo\">" + Red + "</g></svg>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void ASlideWithoutATitle_GetsTheFallbackWithItsNumber()
    {
        XElement title = XDocument.Parse(Document(accessibility: true, string.Empty, null, 7)).Root!.Elements().First();

        Assert.AreEqual("title", title.Name.LocalName);
        Assert.AreEqual("Slide 7", title.Value);
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void WithoutAccessibility_ThereAreNoRootRoles_NoTitle_AndNoTagGroups()
    {
        string svg = Document(accessibility: false, string.Empty, "Quarterly review", 3);

        Assert.AreEqual(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1280px\" height=\"720px\" viewBox=\"0 0 960 540\" lang=\"en-US\">" + Red + "</svg>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-083")]
    public void TheTitleHelpers_Validate()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, writeDeclaration: false);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPageEmitter.WriteRootAccessibility(null!, string.Empty, true));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPageEmitter.WriteTitle(writer, null!, true, "x", 1));
        _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgPageEmitter.WriteTitle(writer, string.Empty, true, "x", 0));
    }

    // ------------------------------------------------------------------ the structural check (TR-SVG-006)

    [TestMethod]
    [Requirement("TR-SVG-006")]
    public void AnAccessibleDocument_PassesTheStructuralRulesOfTheAccessibilityMapping()
    {
        var deck = new Deck(TextShape(altText: "Company logo"), TextShape(decorative: true), TextShape());
        var definitions = new SvgDefinitions();
        var body = new SvgPageBuffer();
        DisplayListBuilder builder = new(s_page, background: new ColorF(1f, 1f, 1f, 1f));
        for (int i = 0; i < deck.Refs.Count; i++)
        {
            builder.BeginElement(deck.Refs[i].ToString());
            if (i != 1)
            {
                // The second shape is decorative and hidden as a whole; what the others hold is tagged.
                Tagged(builder, new StructureTag(StructureRole.Figure, "Chart of sales"), () => Square(builder));
                Tagged(builder, new StructureTag(StructureRole.Figure, string.Empty), () => Square(builder));
            }

            builder.EndElement();
        }

        new SvgPageEmitter(body, definitions, accessibility: true, modelLookup: deck.Lookup, hostsText: static _ => false).EmitPage(builder.Build());
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = SvgRootWriter.Start(writer, SvgProfile.Svg2, new SvgSizing(), 960d, 540d, language: "en");
            _ = SvgPageEmitter.WriteRootAccessibility(writer, string.Empty, accessibility: true);
            _ = SvgPageEmitter.WriteTitle(writer, string.Empty, accessibility: true, "Sales", 1);
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        XElement root = XDocument.Parse(text.ToString()).Root!;
        XElement[] all = [.. root.DescendantsAndSelf()];

        // The document has a title and a language, and the root is labelled by the title.
        Assert.AreEqual("en", (string?)root.Attribute("lang"));
        Assert.AreEqual("graphics-document", (string?)root.Attribute("role"));
        string[] ids = [.. all.Select(static e => (string?)e.Attribute("id")).OfType<string>()];
        Assert.AreEqual(ids.Length, ids.Distinct(StringComparer.Ordinal).Count(), "IDs are unique.");
        Assert.Contains((string)root.Attribute("aria-labelledby")!, ids);

        foreach (XElement element in all)
        {
            string? role = (string?)element.Attribute("role");
            string? label = (string?)element.Attribute("aria-label");
            bool hidden = (string?)element.Attribute("aria-hidden") == "true";

            // An image has an accessible name; hidden content has no role or label; only roles of the mapping appear.
            Assert.IsTrue(role is null or "img" or "group" or "graphics-document", "Role " + role);
            if (role == "img")
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(label), "An img needs a label.");
            }

            if (hidden)
            {
                Assert.IsNull(role);
                Assert.IsNull(label);
            }

            // Nothing inside hidden content is exposed again.
            if (element.Ancestors().Any(static a => (string?)a.Attribute("aria-hidden") == "true"))
            {
                Assert.IsNull(role, "A role inside aria-hidden content.");
            }
        }
    }
}
