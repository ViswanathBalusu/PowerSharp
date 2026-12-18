// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Styles;

/// <summary>
/// Tests of <see cref="TextStyleEmitter"/> (T23.03.04, FR-ODP-054, spec 23 section 6.2): the paragraph chain, the class chains, the formatting of the
/// shape and the default styles resolve per property, a span inherits from its paragraph, and a value is declared only where it differs from what the
/// model inherits. The documents are written by hand in the shape LibreOffice writes them; the expected values are written out in the tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-054")]
public sealed class TextStyleEmitterTests
{
    private const string MasterStyles =
        "<office:styles>"
        + "<style:default-style style:family=\"graphic\"><style:text-properties fo:font-size=\"18pt\" style:font-name=\"Liberation Sans\"/></style:default-style>"
        + "<style:default-style style:family=\"paragraph\"><style:paragraph-properties style:tab-stop-distance=\"1.25cm\"/><style:text-properties fo:font-size=\"12pt\"/></style:default-style>"
        + "<style:style style:name=\"Default-outline1\" style:family=\"presentation\">"
        + "<style:paragraph-properties fo:margin-left=\"0.6cm\" fo:text-indent=\"-0.6cm\"/>"
        + "<style:text-properties fo:font-size=\"32pt\" fo:color=\"#000000\"/>"
        + "</style:style>"
        + "<style:style style:name=\"Title\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"44pt\" fo:font-weight=\"bold\"/></style:style>"
        + "</office:styles>";

    private static readonly OdfPropertySpec s_fontSize = new(OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_fontName = new(OdfPropertyGroup.Text, OdfNamespace.Style, "font-name");
    private static readonly OdfPropertySpec s_color = new(OdfPropertyGroup.Text, OdfNamespace.Fo, "color", OdfValueKind.Color);
    private static readonly OdfPropertySpec s_tabStops = new(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "tab-stops", OdfValueKind.Text, null, IsElement: true);

    private static StyleEmissionRun CreateRun(string contentStyles = "")
    {
        var run = new StyleEmissionRun();
        run.ReadStylesPart(MasterStyles);
        run.ReadContentPart("<office:automatic-styles>" + contentStyles + "</office:automatic-styles>");
        return run;
    }

    private static OdfParagraphStyleRefs Paragraph(string? style, string? classNames = null, string? cond = null, OdfStyleSource source = OdfStyleSource.Content)
    {
        return new OdfParagraphStyleRefs(style, classNames, cond, source);
    }

    private static string[] Declared(OdfEmittedProperties emitted)
    {
        return [.. emitted.Values.Select(static v => v.Property.QualifiedName + "=" + v.Value)];
    }

    // The slide placeholder (an automatic presentation style whose parent is the master's outline style) and the master's own placeholder.
    private static (OdfStyleLayers Container, OdfStyleLayers Inherited) OutlinePlaceholder(StyleEmissionRun run, TextStyleEmitter text)
    {
        var shapes = new ShapeStyleEmitter(run.Resolver, run.Index);
        OdfStyleLayers container = shapes.ResolveTextLayers(new OdfShapeStyleRefs("pr1", null, null, OdfStyleSource.Content));
        OdfStyleLayers masterContainer = shapes.ResolveTextLayers(new OdfShapeStyleRefs("Default-outline1", null, null, OdfStyleSource.Styles));
        return (container, text.ResolveParagraphLayers(Paragraph(null, source: OdfStyleSource.Styles), masterContainer));
    }

    private const string Pr1 = "<style:style style:name=\"pr1\" style:family=\"presentation\" style:parent-style-name=\"Default-outline1\"/>";

    // ---- The two cases of the task ----

    [TestMethod]
    public void EmitParagraph_OfAnOutlinePlaceholderWithNoOverrides_DeclaresNothing()
    {
        using StyleEmissionRun run = CreateRun(Pr1 + "<style:style style:name=\"P1\" style:family=\"paragraph\"/>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);
        (OdfStyleLayers container, OdfStyleLayers inherited) = OutlinePlaceholder(run, text);

        OdfEmittedProperties emitted = text.EmitParagraph(Paragraph("P1"), container, inherited);

        Assert.AreEqual(0, emitted.Count);
        Assert.IsGreaterThan(0, emitted.ResolvedCount, "margin, indent, size, color and the defaults resolved, and equal the master's");
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void EmitParagraph_DeclaresOnlyWhatTheParagraphChangesOfTheOutlineLevel()
    {
        using StyleEmissionRun run = CreateRun(
            Pr1
            + "<style:style style:name=\"P2\" style:family=\"paragraph\">"
            + "<style:paragraph-properties fo:margin-left=\"1cm\" fo:text-indent=\"-6mm\"/>"
            + "<style:text-properties fo:font-size=\"24pt\" fo:color=\"#000000\"/>"
            + "</style:style>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);
        (OdfStyleLayers container, OdfStyleLayers inherited) = OutlinePlaceholder(run, text);

        OdfEmittedProperties emitted = text.EmitParagraph(Paragraph("P2"), container, inherited);

        // Order of the lists: paragraph properties, then text properties. The indent equals the master's by value, as does the color.
        StyleEmissionRun.AssertItems(Declared(emitted), "fo:margin-left=1cm", "fo:font-size=24pt");
    }

    [TestMethod]
    public void EmitSpan_DeclaresOnlyWhatTheSpanChangesOfItsParagraph()
    {
        using StyleEmissionRun run = CreateRun(
            "<style:style style:name=\"P1\" style:family=\"paragraph\" style:parent-style-name=\"Title\"/>"
            + "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-size=\"20pt\" fo:font-weight=\"bold\" fo:color=\"#ff0000\"/></style:style>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);
        OdfStyleLayers paragraph = text.ResolveParagraphLayers(Paragraph("P1"), null);

        OdfEmittedProperties emitted = text.EmitSpan(new OdfSpanStyleRefs("T1", OdfStyleSource.Content), paragraph);

        // The paragraph's style Title is bold already: only the size and the color are the span's own.
        StyleEmissionRun.AssertItems(Declared(emitted), "fo:font-size=20pt", "fo:color=#ff0000");
        OdfEmittedProperties plain = text.EmitSpan(new OdfSpanStyleRefs(null, OdfStyleSource.Content), paragraph);
        Assert.AreEqual(0, plain.Count, "a span without a style inherits everything");
    }

    // ---- Order ----

    [TestMethod]
    public void ResolveParagraphLayers_LooksAtTheStyleThenTheClassesThenTheShapeThenTheDefaults()
    {
        using StyleEmissionRun run = CreateRun(
            Pr1
            + "<style:style style:name=\"P3\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"15pt\"/></style:style>"
            + "<style:style style:name=\"Cls1\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"1pt\" style:font-name=\"A\"/></style:style>"
            + "<style:style style:name=\"Cls2\" style:family=\"paragraph\"><style:text-properties style:font-name=\"B\" fo:color=\"#0000ff\"/></style:style>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);
        var shapes = new ShapeStyleEmitter(run.Resolver, run.Index);
        OdfStyleLayers container = shapes.ResolveTextLayers(new OdfShapeStyleRefs("pr1", null, null, OdfStyleSource.Content));

        OdfStyleLayers layers = text.ResolveParagraphLayers(Paragraph("P3", " Cls1\tCls2 \n"), container);

        Assert.IsTrue(layers.TryResolve(s_fontSize, out OdfEmittedValue size));
        Assert.AreEqual("15pt", size.Value);
        Assert.IsTrue(layers.TryResolve(s_fontName, out OdfEmittedValue name));
        Assert.AreEqual("A", name.Value, "the first class that defines it");
        Assert.IsTrue(layers.TryResolve(s_color, out OdfEmittedValue color));
        Assert.AreEqual("#0000ff", color.Value, "a class comes before the shape's #000000");
    }

    [TestMethod]
    public void ResolveParagraphLayers_WithoutAShape_UsesTheDefaultGraphicStyleBeforeTheDefaultParagraphStyle()
    {
        using StyleEmissionRun run = CreateRun("<style:style style:name=\"P1\" style:family=\"paragraph\"/>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);
        var tabDistance = new OdfPropertySpec(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "tab-stop-distance", OdfValueKind.Length);

        OdfStyleLayers layers = text.ResolveParagraphLayers(Paragraph("P1"), null);

        Assert.IsTrue(layers.TryResolve(s_fontSize, out OdfEmittedValue size));
        Assert.AreEqual(("18pt", OdfValueOrigin.DefaultStyle), (size.Value, size.Origin));
        Assert.IsTrue(layers.TryResolve(tabDistance, out OdfEmittedValue tab));
        Assert.AreEqual("1.25cm", tab.Value);
        Assert.AreEqual(0, text.EmitParagraph(Paragraph("P1"), null, text.ModelDefaultLayers()).Count);
    }

    // ---- Class and conditional names ----

    [TestMethod]
    public void ResolveParagraphLayers_TheConditionalStyleName_IsIgnoredWhenTheStyleNameIsThere_AndStandsInWhenItIsNot()
    {
        using StyleEmissionRun run = CreateRun(
            "<style:style style:name=\"Applied\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"21pt\"/></style:style>"
            + "<style:style style:name=\"Conditional\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"22pt\"/></style:style>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);

        Assert.IsTrue(text.ResolveParagraphLayers(Paragraph("Applied", null, "Conditional"), null).TryResolve(s_fontSize, out OdfEmittedValue both));
        Assert.IsTrue(text.ResolveParagraphLayers(Paragraph(null, null, "Conditional"), null).TryResolve(s_fontSize, out OdfEmittedValue only));

        Assert.AreEqual("21pt", both.Value);
        Assert.AreEqual("22pt", only.Value);
    }

    [TestMethod]
    public void ResolveParagraphLayers_ANameNoStyleHas_IsReportedAndLeftOut()
    {
        using StyleEmissionRun run = CreateRun("<style:style style:name=\"Cls1\" style:family=\"paragraph\"/>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);

        OdfEmittedProperties emitted = text.EmitParagraph(Paragraph("Missing", "Cls1 Missing2"), null, text.ModelDefaultLayers());

        Assert.AreEqual(0, emitted.Count);
        StyleEmissionRun.AssertItems(run.Codes, "PS2306", "PS2306");
    }

    // ---- Values and structure ----

    [TestMethod]
    public void EmitParagraph_APercentageSize_IsComparedAsAPercentage()
    {
        using StyleEmissionRun run = CreateRun(
            "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"80%\"/></style:style>"
            + "<style:style style:name=\"P2\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"80.0%\"/></style:style>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);
        OdfStyleLayers inherited = text.ResolveParagraphLayers(Paragraph("P1"), null);

        // 80% and 80.0% are the same percentage; the value is declared either way when it differs from 18pt.
        Assert.AreEqual(0, text.EmitParagraph(Paragraph("P2"), null, inherited, [s_fontSize]).Count);
        Assert.AreEqual(1, text.EmitParagraph(Paragraph("P2"), null, text.ModelDefaultLayers(), [s_fontSize]).Count);
    }

    [TestMethod]
    public void EmitParagraph_TabStops_AreAStructuredPropertyThatTheChildReplacesAsAWhole()
    {
        using StyleEmissionRun run = CreateRun(
            "<style:style style:name=\"Base\" style:family=\"paragraph\"><style:paragraph-properties><style:tab-stops>"
            + "<style:tab-stop style:position=\"1cm\"/><style:tab-stop style:position=\"3cm\" style:type=\"right\"/></style:tab-stops></style:paragraph-properties></style:style>"
            + "<style:style style:name=\"Same\" style:family=\"paragraph\"><style:paragraph-properties><style:tab-stops>"
            + "<style:tab-stop style:type=\"right\" style:position=\"3cm\"/></style:tab-stops></style:paragraph-properties></style:style>"
            + "<style:style style:name=\"Child\" style:family=\"paragraph\" style:parent-style-name=\"Base\"><style:paragraph-properties><style:tab-stops>"
            + "<style:tab-stop style:position=\"2cm\"/></style:tab-stops></style:paragraph-properties></style:style>"
            + "<style:style style:name=\"Inherits\" style:family=\"paragraph\" style:parent-style-name=\"Base\"/>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);
        OdfStyleLayers inheritedFromBase = text.ResolveParagraphLayers(Paragraph("Base"), null);

        OdfEmittedProperties child = text.EmitParagraph(Paragraph("Child"), null, inheritedFromBase, [s_tabStops]);
        OdfEmittedProperties inherits = text.EmitParagraph(Paragraph("Inherits"), null, inheritedFromBase, [s_tabStops]);
        OdfEmittedProperties differentList = text.EmitParagraph(Paragraph("Same"), null, inheritedFromBase, [s_tabStops]);

        Assert.AreEqual(1, child.Count);
        Assert.Contains("2cm", child.Values[0].Value);
        Assert.DoesNotContain("1cm", child.Values[0].Value, "the child's list replaces the parent's, it does not merge with it");
        Assert.AreEqual("Child", child.Values[0].Style!.Name);
        Assert.AreEqual(0, inherits.Count);
        Assert.AreEqual(1, differentList.Count, "one tab stop is not the two of the base");
    }

    [TestMethod]
    public void EmitParagraph_TabStops_OfTheSameStopsInAnotherAttributeOrder_AreEqual()
    {
        using StyleEmissionRun run = CreateRun(
            "<style:style style:name=\"A\" style:family=\"paragraph\"><style:paragraph-properties><style:tab-stops>"
            + "<style:tab-stop style:position=\"3cm\" style:type=\"right\"/></style:tab-stops></style:paragraph-properties></style:style>"
            + "<style:style style:name=\"B\" style:family=\"paragraph\"><style:paragraph-properties><style:tab-stops>"
            + "<style:tab-stop style:type=\"right\" style:position=\"3cm\"/></style:tab-stops></style:paragraph-properties></style:style>");
        var text = new TextStyleEmitter(run.Resolver, run.Index);

        Assert.AreEqual(0, text.EmitParagraph(Paragraph("B"), null, text.ResolveParagraphLayers(Paragraph("A"), null), [s_tabStops]).Count);
    }

    // ---- Lists and arguments ----

    [TestMethod]
    public void PropertyLists_AreUniqueAndInTheirGroups()
    {
        Assert.AreEqual(TextStyleEmitter.ParagraphProperties.Count, TextStyleEmitter.ParagraphProperties.Distinct().Count());
        Assert.AreEqual(TextStyleEmitter.TextProperties.Count, TextStyleEmitter.TextProperties.Distinct().Count());
        Assert.IsTrue(TextStyleEmitter.ParagraphProperties.All(static p => p.Group == OdfPropertyGroup.Paragraph));
        Assert.IsTrue(TextStyleEmitter.TextProperties.All(static p => p.Group == OdfPropertyGroup.Text && !p.IsElement));
        Assert.Contains(s_tabStops, TextStyleEmitter.ParagraphProperties);
        Assert.Contains(new OdfPropertySpec(OdfPropertyGroup.Text, OdfNamespace.Fo, "color", OdfValueKind.Color), TextStyleEmitter.TextProperties);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using StyleEmissionRun run = CreateRun();
        var text = new TextStyleEmitter(run.Resolver, run.Index);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new TextStyleEmitter(null!, run.Index));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new TextStyleEmitter(run.Resolver, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => text.ResolveSpanLayers(new OdfSpanStyleRefs(null, OdfStyleSource.Content), null!));
    }
}
