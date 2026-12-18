// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>
/// Tests of the page emitter (T29.01.04, FR-SVG-015 to FR-SVG-017, SR-SVG-006): shape groups from element markers and their nesting, the IDs and
/// their collisions, the background rectangle, and artifacts with and without accessibility. The expected markup is written out from the spec
/// and from the XML serialization of an empty element (<c>&lt;name /&gt;</c>); where a test reads the output back it does so with
/// <see cref="XDocument"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgPageEmitterTests
{
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\">";
    private const string Close = "</svg>";

    private static readonly SizeF s_page = new(960f, 540f);

    private static readonly string[] s_otherScopes = ["layout:3/shape:7", "master:1/shape:2", "notes:9/shape:1", "notesMaster/shape:2", "handoutMaster/shape:3"];

    private static readonly string[] s_seenOrder = ["slide:1/shape:2", "slide:1/shape:3", "slide:1/shape:4"];

    private static DisplayListBuilder Builder(ColorF? background = null)
    {
        return new DisplayListBuilder(s_page, background: background);
    }

    private static string Emit(
        DisplayListBuilder builder,
        string prefix = "",
        bool accessibility = true,
        Action<SvgShapeGroup>? onShape = null,
        DiagnosticsReporter? diagnostics = null)
    {
        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, new SvgDefinitions(prefix), accessibility, onShape, diagnostics).EmitPage(builder.Build());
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
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        Assert.EndsWith(Close, svg);
        return svg[Open.Length..^Close.Length];
    }

    private static void Shape(DisplayListBuilder builder, string reference, Action? inner = null)
    {
        builder.BeginElement(reference);
        inner?.Invoke();
        builder.EndElement();
    }

    private static void AssertIds(string svg, params ReadOnlySpan<string> expected)
    {
        CollectionAssert.AreEqual(expected.ToArray(), IdsOf(svg));
    }

    private static string[] IdsOf(string svg)
    {
        return [.. XDocument.Parse(svg).Descendants().Select(static e => (string?)e.Attribute("id")).OfType<string>()];
    }

    // ------------------------------------------------------------------ background (FR-SVG-017)

    [TestMethod]
    [Requirement("FR-SVG-017")]
    public void Background_IsARectOfThePageSize_InAHiddenGroup()
    {
        string svg = Emit(Builder(new ColorF(1f, 1f, 1f, 1f)));

        Assert.AreEqual("<g aria-hidden=\"true\"><rect width=\"960\" height=\"540\" fill=\"#ffffff\" /></g>", Inner(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-017")]
    public void Background_WithoutAccessibility_HasNoGroup()
    {
        string svg = Emit(Builder(new ColorF(1f, 0f, 0f, 1f)), accessibility: false);

        Assert.AreEqual("<rect width=\"960\" height=\"540\" fill=\"#ff0000\" />", Inner(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-017")]
    [Requirement("FR-SVG-024")]
    public void Background_WithAlpha_WritesFillOpacity_AndTheColorIsQuantizedTo8Bits()
    {
        // 0.2, 0.4 and 0.6 of 255 are 51, 102 and 153: 0x33, 0x66 and 0x99.
        string svg = Emit(Builder(new ColorF(0.2f, 0.4f, 0.6f, 0.5f)), accessibility: false);

        Assert.AreEqual("<rect width=\"960\" height=\"540\" fill=\"#336699\" fill-opacity=\"0.5\" />", Inner(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-017")]
    public void Background_FullyTransparentOrAbsent_WritesNothing()
    {
        Assert.AreEqual(string.Empty, Inner(Emit(Builder())));
        Assert.AreEqual(string.Empty, Inner(Emit(Builder(new ColorF(0f, 0f, 0f, 0f)))));
    }

    [TestMethod]
    [Requirement("FR-SVG-017")]
    public void Background_FractionalPageSize_UsesTheCoordinateDecimals()
    {
        var builder = new DisplayListBuilder(new SizeF(960.12345f, 540.5f), background: new ColorF(0f, 0f, 0f, 1f));
        var body = new SvgPageBuffer(coordinateDecimals: 2);
        new SvgPageEmitter(body, new SvgDefinitions(), accessibility: false).EmitPage(builder.Build());
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        Assert.AreEqual("<rect width=\"960.12\" height=\"540.5\" fill=\"#000000\" />", Inner(text.ToString()));
    }

    // ------------------------------------------------------------------ shape groups (FR-SVG-015)

    [TestMethod]
    [Requirement("FR-SVG-015")]
    [Requirement("SR-SVG-006")]
    public void ShapeMarkers_BecomeNestedGroups_WithIdAndDataRef()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:257/shape:4", () => Shape(builder, "slide:257/shape:5"));
        Shape(builder, "slide:257/shape:6");

        string svg = Emit(builder);

        Assert.AreEqual(
            "<g id=\"s257-4\" data-ref=\"slide:257/shape:4\"><g id=\"s257-5\" data-ref=\"slide:257/shape:5\" /></g>" +
            "<g id=\"s257-6\" data-ref=\"slide:257/shape:6\" />",
            Inner(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-015")]
    [Requirement("FR-SVG-014")]
    public void ShapeIds_CarryTheIdPrefix()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:12/shape:3");

        Assert.AreEqual("<g id=\"deck1-s12-3\" data-ref=\"slide:12/shape:3\" />", Inner(Emit(builder, prefix: "deck1-")));
    }

    [TestMethod]
    [Requirement("FR-SVG-015")]
    public void ShapeIds_OfLayoutMasterNotesAndTheTwoMastersWithoutId()
    {
        DisplayListBuilder builder = Builder();
        foreach (string reference in s_otherScopes)
        {
            Shape(builder, reference);
        }

        string svg = Emit(builder);

        AssertIds(svg, "l3-7", "m1-2", "n9-1", "nm-2", "hm-3");
        CollectionAssert.AreEqual(
            s_otherScopes,
            XDocument.Parse(svg).Root!.Elements().Select(static e => (string)e.Attribute("data-ref")!).ToArray());
    }

    [TestMethod]
    [Requirement("FR-SVG-015")]
    [Requirement("SR-SVG-006")]
    public void OtherMarkers_WriteNoGroup_ButStillNestAndBalance()
    {
        DisplayListBuilder builder = Builder();
        Shape(
            builder,
            "slide:1/shape:2",
            () =>
            {
                Shape(builder, "slide:1/shape:2/text/para:0");
                Shape(builder, "slide:1/shape:2/text/para:0/run:1");
                Shape(builder, "slide:1/shape:2/cell:r0c1");
                Shape(builder, "slide:1/shape:2/text@0..3");
            });
        Shape(builder, "slide:1");
        Shape(builder, "deck");
        Shape(builder, "not a ref");
        Shape(builder, "slide:1/shape:3");

        string svg = Emit(builder);

        Assert.AreEqual(
            "<g id=\"s1-2\" data-ref=\"slide:1/shape:2\" /><g id=\"s1-3\" data-ref=\"slide:1/shape:3\" />",
            Inner(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-015")]
    public void ShapeGroupCount_CountsTheGroups()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:1/shape:2", () => Shape(builder, "slide:1/shape:3"));
        Shape(builder, "slide:1/shape:2/text");
        var emitter = new SvgPageEmitter(new SvgPageBuffer(), new SvgDefinitions());

        emitter.EmitPage(builder.Build());

        Assert.AreEqual(2, emitter.ShapeGroupCount);
    }

    // ------------------------------------------------------------------ IDs and collisions (FR-SVG-016)

    [TestMethod]
    [Requirement("FR-SVG-016")]
    public void ShapeDrawnInPieces_GetsSuffixedIds_WithoutAWarning()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:1/shape:2");
        Shape(builder, "slide:1/shape:2");
        Shape(builder, "slide:1/shape:2");
        var sink = new CollectingDiagnosticsSink();

        string svg = Emit(builder, diagnostics: new DiagnosticsReporter(sink));

        AssertIds(svg, "s1-2", "s1-2-2", "s1-2-3");
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-016")]
    public void CallbackId_IsWritten_AndACollisionIsSuffixedWithPS2902()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:1/shape:1");
        Shape(builder, "slide:1/shape:2");
        Shape(builder, "slide:1/shape:3");
        var sink = new CollectingDiagnosticsSink();

        string svg = Emit(builder, onShape: static g => g.Id = "hero", diagnostics: new DiagnosticsReporter(sink));

        AssertIds(svg, "hero", "hero-2", "hero-3");
        Assert.HasCount(2, sink.Diagnostics, "One warning per colliding shape.");
        Assert.AreEqual("PS2902", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
        Assert.AreEqual("slide:1/shape:2", sink.Diagnostics[0].ElementRef);
        Assert.AreEqual("slide:1/shape:3", sink.Diagnostics[1].ElementRef);
    }

    [TestMethod]
    [Requirement("FR-SVG-016")]
    public void CallbackId_ThatTakesAGeneratedId_MakesTheLaterShapeSuffix_WithoutAWarning()
    {
        var sink = new CollectingDiagnosticsSink();

        string svg = Emit(
            BuilderWith("slide:1/shape:1", "slide:1/shape:2"),
            onShape: static g =>
            {
                if (g.Ref.ToString() == "slide:1/shape:1")
                {
                    g.Id = "s1-2";
                }
            },
            diagnostics: new DiagnosticsReporter(sink));

        AssertIds(svg, "s1-2", "s1-2-2");
        Assert.AreEqual(0, sink.Count, "A generated ID that meets a callback ID is suffixed silently.");
    }

    private static DisplayListBuilder BuilderWith(params string[] references)
    {
        DisplayListBuilder builder = Builder();
        foreach (string reference in references)
        {
            Shape(builder, reference);
        }

        return builder;
    }

    [TestMethod]
    [Requirement("FR-SVG-016")]
    [Requirement("FR-SVG-014")]
    [DataRow("", "lg1", "lg1-2")]
    [DataRow("", "gl12", "gl12-2")]
    [DataRow("", "title", "title-2")]
    [DataRow("p", "plg1", "plg1-2")]
    [DataRow("p", "ptitle", "ptitle-2")]
    [DataRow("p", "lg1", "lg1")]
    [DataRow("", "lg", "lg")]
    [DataRow("", "lg1x", "lg1x")]
    [DataRow("", "xx1", "xx1")]
    [DataRow("", "titles", "titles")]
    public void CallbackId_OfADefinitionOrTheTitle_IsSuffixed_WhateverIsUsedSoFar(string prefix, string id, string expected)
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:1/shape:1");
        var sink = new CollectingDiagnosticsSink();

        string svg = Emit(builder, prefix: prefix, onShape: g => g.Id = id, diagnostics: new DiagnosticsReporter(sink));

        AssertIds(svg, expected);
        Assert.AreEqual(expected == id ? 0 : 1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-016")]
    [DataRow("")]
    [DataRow("1a")]
    [DataRow("a b")]
    [DataRow("a:b")]
    [DataRow("-a")]
    [DataRow("a\"b")]
    [DataRow("a<b")]
    public void CallbackId_ThatIsNotAnXmlName_ThrowsAtTheSetter(string id)
    {
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");

        _ = Assert.ThrowsExactly<ArgumentException>(() => group.Id = id);
        Assert.AreEqual("s1-2", group.Id);
        Assert.IsFalse(group.IdAssigned);
    }

    [TestMethod]
    [Requirement("FR-SVG-016")]
    public void CallbackId_ThatIsAnXmlName_IsAccepted()
    {
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");

        group.Id = "_a.b-c9";

        Assert.AreEqual("_a.b-c9", group.Id);
        Assert.IsTrue(group.IdAssigned);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => group.Id = null!);
    }

    // ------------------------------------------------------------------ callbacks (FR-SVG-086) and their attributes

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void OnShape_RunsOncePerShapeGroup_InDocumentOrder_BeforeTheGroupIsWritten()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:1/shape:2", () => Shape(builder, "slide:1/shape:3"));
        Shape(builder, "slide:1/shape:2/text");
        Shape(builder, "slide:1/shape:4");
        var seen = new List<string>();
        var body = new SvgPageBuffer();

        int operationsAtFirstCall = -1;

        new SvgPageEmitter(body, new SvgDefinitions(), onShape: g =>
        {
            if (seen.Count == 0)
            {
                operationsAtFirstCall = body.OperationCount;
            }

            seen.Add(g.Ref.ToString());
        }).EmitPage(builder.Build());

        CollectionAssert.AreEqual(s_seenOrder, seen);
        Assert.AreEqual(0, operationsAtFirstCall, "The callback runs before the first group is written.");
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void OnShape_Exception_Propagates()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:1/shape:2");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Emit(builder, onShape: static _ => throw new InvalidOperationException("boom")));
    }

    [TestMethod]
    [Requirement("FR-SVG-087")]
    public void CallbackAttributes_AreWrittenAfterIdAndDataRef_InOrderOfFirstUse_AndAreEscaped()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:1/shape:2");

        string svg = Emit(builder, onShape: static g =>
        {
            g.SetAttribute("class", "a");
            g.SetAttribute("data-kind", "x\"y<z");
            g.SetAttribute("aria-label", "Q&A");
            g.SetAttribute("class", "a b");
            g.SetAttribute("role", "img");
            g.SetAttribute("aria-hidden", "true");
        });

        Assert.AreEqual(
            "<g id=\"s1-2\" data-ref=\"slide:1/shape:2\" class=\"a b\" data-kind=\"x&quot;y&lt;z\" aria-label=\"Q&amp;A\" role=\"img\" aria-hidden=\"true\" />",
            Inner(svg));
        XElement element = XDocument.Parse(svg).Root!.Elements().Single();
        Assert.AreEqual("x\"y<z", (string?)element.Attribute("data-kind"));
    }

    [TestMethod]
    [Requirement("FR-SVG-089")]
    [DataRow("onclick")]
    [DataRow("onload")]
    [DataRow("style")]
    [DataRow("href")]
    [DataRow("xlink:href")]
    [DataRow("id")]
    [DataRow("data-ref")]
    [DataRow("data-")]
    [DataRow("data-A")]
    [DataRow("data-1")]
    [DataRow("data-a b")]
    [DataRow("Class")]
    [DataRow("")]
    public void CallbackAttributes_OtherThanTheAllowedOnes_Throw(string name)
    {
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");

        _ = Assert.ThrowsExactly<ArgumentException>(() => group.SetAttribute(name, "x"));
        Assert.IsEmpty(group.Attributes);
    }

    // ------------------------------------------------------------------ artifacts (FR-SVG-017)

    [TestMethod]
    [Requirement("FR-SVG-017")]
    [Requirement("SR-SVG-006")]
    public void Artifacts_AreHiddenGroups_WithAccessibility_AndKeepTheirContentInOrder()
    {
        DisplayListBuilder builder = Builder();
        builder.BeginArtifact(ArtifactKind.Background);
        Shape(builder, "master:1/shape:2");
        builder.EndArtifact();
        Shape(builder, "slide:1/shape:3");
        builder.BeginArtifact(ArtifactKind.Pagination);
        builder.BeginArtifact(ArtifactKind.Layout);
        builder.EndArtifact();
        builder.EndArtifact();

        string svg = Emit(builder);

        Assert.AreEqual(
            "<g aria-hidden=\"true\"><g id=\"m1-2\" data-ref=\"master:1/shape:2\" /></g>" +
            "<g id=\"s1-3\" data-ref=\"slide:1/shape:3\" />" +
            "<g aria-hidden=\"true\"><g aria-hidden=\"true\" /></g>",
            Inner(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-017")]
    public void Artifacts_WithoutAccessibility_AddNoGroup()
    {
        DisplayListBuilder builder = Builder();
        builder.BeginArtifact(ArtifactKind.Background);
        Shape(builder, "master:1/shape:2");
        builder.EndArtifact();
        Shape(builder, "slide:1/shape:3");

        string svg = Emit(builder, accessibility: false);

        Assert.AreEqual(
            "<g id=\"m1-2\" data-ref=\"master:1/shape:2\" /><g id=\"s1-3\" data-ref=\"slide:1/shape:3\" />",
            Inner(svg));
    }

    [TestMethod]
    [Requirement("SR-SVG-006")]
    public void StructureTags_WriteNothing_AndKeepTheContentInTheGroups()
    {
        DisplayListBuilder builder = Builder();
        builder.BeginTag(builder.AddTag(new PowerSharp.Graphics.Tags.StructureTag(PowerSharp.Graphics.Tags.StructureRole.Sect)));
        Shape(builder, "slide:1/shape:2");
        builder.EndTag();

        Assert.AreEqual("<g id=\"s1-2\" data-ref=\"slide:1/shape:2\" />", Inner(Emit(builder)));
    }

    [TestMethod]
    [Requirement("FR-SVG-085")]
    public void DocumentOrder_IsDisplayListOrder_BackgroundFirst()
    {
        DisplayListBuilder builder = Builder(new ColorF(0f, 0f, 1f, 1f));
        Shape(builder, "slide:1/shape:9");
        Shape(builder, "slide:1/shape:2");
        Shape(builder, "slide:1/shape:5");

        string svg = Emit(builder);

        XElement[] top = [.. XDocument.Parse(svg).Root!.Elements()];
        Assert.IsTrue(top.All(static e => e.Name.LocalName == "g") && top.Length == 4, "The background group and three shape groups.");
        Assert.AreEqual("rect", top[0].Elements().Single().Name.LocalName, "The background comes first.");
        AssertIds(svg, "s1-9", "s1-2", "s1-5");
    }

    // ------------------------------------------------------------------ constructs of later stories

    [TestMethod]
    public void FillStrokeAndTransform_NameTheStoriesThatWriteThem()
    {
        var rectangle = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(10f, 10f)).Close().ToPath();

        DisplayListBuilder fill = Builder();
        fill.FillPath(fill.AddPath(rectangle), fill.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(fill));
        Assert.Contains("T29.03.01", exception.Message);

        DisplayListBuilder stroke = Builder();
        stroke.StrokePath(stroke.AddPath(rectangle), stroke.AddStroke(new StrokeStyle(1f)), stroke.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(stroke));
        Assert.Contains("T29.03.03", exception.Message);

        DisplayListBuilder transform = Builder();
        transform.PushTransform(Matrix3x2.CreateTranslation(5f, 5f));
        transform.PopTransform();
        exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(transform));
        Assert.Contains("T29.03.02", exception.Message);
    }

    // ------------------------------------------------------------------ lifecycle

    [TestMethod]
    public void AnEmitterWritesOnePage()
    {
        DisplayList page = Builder().Build();
        var emitter = new SvgPageEmitter(new SvgPageBuffer(), new SvgDefinitions());
        emitter.EmitPage(page);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => emitter.EmitPage(page));
    }

    [TestMethod]
    public void Constructor_RefusesBuffersThatAreNotEmptyAndOpen()
    {
        SvgPageBuffer used = new SvgPageBuffer().StartElement("g").EndElement();
        SvgPageBuffer sealedBuffer = new SvgPageBuffer().Seal();

        _ = Assert.ThrowsExactly<ArgumentException>(() => new SvgPageEmitter(used, new SvgDefinitions()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new SvgPageEmitter(sealedBuffer, new SvgDefinitions()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgPageEmitter(null!, new SvgDefinitions()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgPageEmitter(new SvgPageBuffer(), null!));
    }

    [TestMethod]
    public void EmitPage_ChecksTheCancellationTokenBeforeEveryCommand()
    {
        DisplayListBuilder builder = Builder();
        Shape(builder, "slide:1/shape:2");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var emitter = new SvgPageEmitter(new SvgPageBuffer(), new SvgDefinitions());

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => emitter.EmitPage(builder.Build(), cts.Token));
    }

    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void TwoEmissions_AreByteIdentical()
    {
        static DisplayListBuilder Page()
        {
            DisplayListBuilder builder = Builder(new ColorF(0.1f, 0.2f, 0.3f, 0.8f));
            Shape(builder, "slide:1/shape:2", () => Shape(builder, "slide:1/shape:3"));
            Shape(builder, "slide:1/shape:2");
            return builder;
        }

        Assert.AreEqual(Emit(Page()), Emit(Page()));
    }
}
