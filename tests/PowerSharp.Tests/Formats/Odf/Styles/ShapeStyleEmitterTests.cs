// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Styles;

/// <summary>
/// Tests of <see cref="ShapeStyleEmitter"/> (T23.03.03, FR-ODP-053, FR-ODP-056, spec 23 section 6.2): the presentation chain, then the graphic chain, then
/// the default graphic style resolve per property, and a value is declared only where it differs from what the model inherits. The documents are written
/// by hand in the shape LibreOffice writes them; the expected values are the ones the ODF inheritance order gives, written out in the tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-053")]
[Requirement("FR-ODP-056")]
public sealed class ShapeStyleEmitterTests
{
    private static readonly OdfPropertySpec s_fill = new(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill");
    private static readonly OdfPropertySpec s_fillColor = new(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color", OdfValueKind.Color);
    private static readonly OdfPropertySpec s_strokeWidth = new(OdfPropertyGroup.Graphic, OdfNamespace.Svg, "stroke-width", OdfValueKind.Length);
    private static readonly OdfPropertySpec s_stroke = new(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "stroke");
    private static readonly OdfPropertySpec s_glow = new(OdfPropertyGroup.Graphic, OdfNamespace.Loext, "glow-radius", OdfValueKind.Length);

    // The common styles of a LibreOffice-like deck: the default graphic style, a title and an outline presentation style, and the master's placeholder.
    private const string MasterStyles =
        "<office:styles>"
        + "<style:default-style style:family=\"graphic\">"
        + "<style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#729fcf\" draw:stroke=\"solid\" svg:stroke-width=\"0cm\" svg:stroke-color=\"#3465a4\"/>"
        + "</style:default-style>"
        + "<style:style style:name=\"Default-title\" style:family=\"presentation\">"
        + "<style:graphic-properties draw:fill=\"none\" draw:stroke=\"none\" fo:padding-top=\"0.125cm\"/>"
        + "</style:style>"
        + "<style:style style:name=\"Default-outline1\" style:family=\"presentation\" style:parent-style-name=\"Default-title\">"
        + "<style:graphic-properties fo:padding-top=\"0.25cm\"/>"
        + "</style:style>"
        + "</office:styles>";

    private static StyleEmissionRun CreateRun()
    {
        var run = new StyleEmissionRun();
        run.ReadStylesPart(MasterStyles);
        return run;
    }

    private static OdfShapeStyleRefs Refs(string? presentation, string? graphic, OdfStyleSource source = OdfStyleSource.Content)
    {
        return new OdfShapeStyleRefs(presentation, graphic, null, source);
    }

    private static string[] Declared(OdfEmittedProperties emitted)
    {
        return [.. emitted.Values.Select(static v => v.Property.QualifiedName + "=" + v.Value)];
    }

    // ---- The two cases of the task ----

    [TestMethod]
    public void EmitPlaceholder_ThatNamesStylesWithoutProperties_DeclaresNothing()
    {
        using StyleEmissionRun run = CreateRun();
        run.ReadStylesPart("<office:automatic-styles><style:style style:name=\"pr-master\" style:family=\"presentation\" style:parent-style-name=\"Default-outline1\"/></office:automatic-styles>");
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"pr1\" style:family=\"presentation\" style:parent-style-name=\"Default-outline1\"/>"
            + "<style:style style:name=\"gr1\" style:family=\"graphic\"/>"
            + "</office:automatic-styles>");
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);

        OdfEmittedProperties emitted = emitter.EmitPlaceholder(Refs("pr1", "gr1"), Refs("pr-master", null, OdfStyleSource.Styles));

        Assert.AreEqual(0, emitted.Count);
        Assert.IsGreaterThan(0, emitted.ResolvedCount, "the properties resolved, they just equal what is inherited");
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void EmitFreeShape_WithAStyle_DeclaresEveryValueThatDiffersFromTheDefaultGraphicStyle()
    {
        using StyleEmissionRun run = CreateRun();
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"gr1\" style:family=\"graphic\" style:parent-style-name=\"Base\">"
            + "<style:graphic-properties draw:fill=\"gradient\" draw:fill-color=\"#FF0000\" svg:stroke-width=\"0.05cm\" draw:stroke=\"dash\" loext:glow-radius=\"0.2cm\"/>"
            + "</style:style>"
            + "</office:automatic-styles>");
        run.ReadStylesPart("<office:styles><style:style style:name=\"Base\" style:family=\"graphic\"><style:graphic-properties svg:stroke-color=\"#00ff00\"/></style:style></office:styles>");
        run.Resolver.Clear();
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);

        OdfEmittedProperties emitted = emitter.EmitFreeShape(Refs(null, "gr1"));

        // Document order of ShapeStyleEmitter.StandardProperties: fill, fill-color, stroke, stroke-width, stroke-color, glow. The default style's own values
        // are equal to the inherited ones where the shape did not change them, so nothing else is declared.
        StyleEmissionRun.AssertItems(Declared(emitted), "draw:fill=gradient",
                "draw:fill-color=#FF0000",
                "draw:stroke=dash",
                "svg:stroke-width=0.05cm",
                "svg:stroke-color=#00ff00",
                "loext:glow-radius=0.2cm");
        Assert.IsTrue(emitted.TryGet(s_strokeWidth, out OdfEmittedValue width));
        Assert.AreEqual(OdfValueOrigin.Style, width.Origin);
        Assert.AreEqual("gr1", width.Style!.Name);
        Assert.IsTrue(emitted.TryGet(new OdfPropertySpec(OdfPropertyGroup.Graphic, OdfNamespace.Svg, "stroke-color", OdfValueKind.Color), out OdfEmittedValue color));
        Assert.AreEqual("Base", color.Style!.Name, "a value of the parent is declared on the shape: the model has no named styles");
    }

    // ---- Order and merge ----

    [TestMethod]
    public void ResolveLayers_LooksAtThePresentationChainBeforeTheGraphicChainBeforeTheDefaultStyle()
    {
        using StyleEmissionRun run = CreateRun();
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"pr1\" style:family=\"presentation\" style:parent-style-name=\"Default-title\">"
            + "<style:graphic-properties draw:fill-color=\"#111111\"/></style:style>"
            + "<style:style style:name=\"gr1\" style:family=\"graphic\">"
            + "<style:graphic-properties draw:fill-color=\"#222222\" svg:stroke-width=\"2pt\" draw:fill=\"hatch\"/></style:style>"
            + "</office:automatic-styles>");
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);
        OdfStyleLayers layers = emitter.ResolveLayers(Refs("pr1", "gr1"));

        // Both chains define the fill color: the presentation style wins. The presentation chain's parent defines the fill, and it comes first too.
        Assert.IsTrue(layers.TryResolve(s_fillColor, out OdfEmittedValue color));
        Assert.AreEqual("#111111", color.Value);
        Assert.IsTrue(layers.TryResolve(s_fill, out OdfEmittedValue fill));
        Assert.AreEqual("none", fill.Value);
        Assert.AreEqual("Default-title", fill.Style!.Name);

        // Only the graphic chain defines the stroke width, and only the default style defines the stroke color.
        Assert.IsTrue(layers.TryResolve(s_strokeWidth, out OdfEmittedValue width));
        Assert.AreEqual(("2pt", OdfValueOrigin.Style), (width.Value, width.Origin));
        Assert.IsTrue(layers.TryResolve(new OdfPropertySpec(OdfPropertyGroup.Graphic, OdfNamespace.Svg, "stroke-color"), out OdfEmittedValue stroke));
        Assert.AreEqual(("#3465a4", OdfValueOrigin.DefaultStyle), (stroke.Value, stroke.Origin));
        Assert.IsFalse(layers.TryResolve(s_glow, out _));
    }

    [TestMethod]
    public void EmitPlaceholder_DeclaresOnlyTheOverride_AndComparesLengthsAndColorsAsValues()
    {
        using StyleEmissionRun run = CreateRun();
        run.ReadStylesPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"pr-master\" style:family=\"presentation\" style:parent-style-name=\"Default-outline1\">"
            + "<style:graphic-properties draw:fill-color=\"#ABCDEF\" svg:stroke-width=\"1cm\"/></style:style>"
            + "</office:automatic-styles>");
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"pr1\" style:family=\"presentation\" style:parent-style-name=\"Default-outline1\">"
            + "<style:graphic-properties draw:fill-color=\"#abcdef\" svg:stroke-width=\"10mm\" fo:padding-top=\"0.5cm\" draw:fill=\"solid\"/></style:style>"
            + "</office:automatic-styles>");
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);

        OdfEmittedProperties emitted = emitter.EmitPlaceholder(Refs("pr1", null), Refs("pr-master", null, OdfStyleSource.Styles));

        // The color differs by case and the width by unit only; the padding and the fill differ.
        StyleEmissionRun.AssertItems(Declared(emitted), "draw:fill=solid", "fo:padding-top=0.5cm");
    }

    [TestMethod]
    public void Emit_WithNothingInherited_DeclaresEveryResolvedValue()
    {
        using StyleEmissionRun run = CreateRun();
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);

        OdfEmittedProperties emitted = emitter.Emit(Refs(null, null), null);

        // Only the default graphic style defines properties of the list: fill, fill-color, stroke, stroke-width, stroke-color.
        Assert.AreEqual(5, emitted.Count);
        Assert.AreEqual(5, emitted.ResolvedCount);
    }

    // ---- ODF defaults ----

    [TestMethod]
    public void Emit_AFreeShapeWithoutAnyValue_DeclaresTheOdfDefaultOfAPropertyThatHasOne()
    {
        using StyleEmissionRun run = CreateRun();
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);
        var withDefault = new OdfPropertySpec(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "shadow", OdfValueKind.Text, "hidden");

        OdfEmittedProperties emitted = emitter.EmitFreeShape(Refs(null, null), [withDefault, s_glow]);

        // The model does not know the ODF default, so it is declared; the property without a default stays undefined.
        Assert.AreEqual(1, emitted.Count);
        Assert.IsTrue(emitted.TryGet(withDefault, out OdfEmittedValue value));
        Assert.AreEqual("hidden", value.Value);
        Assert.AreEqual(OdfValueOrigin.OdfDefault, value.Origin);
        Assert.IsNull(value.Style);
    }

    [TestMethod]
    public void EmitPlaceholder_WhereBothSidesFallToTheOdfDefault_DeclaresNothing()
    {
        using StyleEmissionRun run = CreateRun();
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);
        var withDefault = new OdfPropertySpec(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "shadow", OdfValueKind.Text, "hidden");
        run.ReadContentPart("<office:automatic-styles><style:style style:name=\"pr1\" style:family=\"presentation\" style:parent-style-name=\"Default-title\"/></office:automatic-styles>");

        // The master placeholder was declared with the same procedure, so what it falls back to is the model's value of the slide placeholder too.
        OdfEmittedProperties emitted = emitter.EmitPlaceholder(Refs("pr1", null), Refs("Default-title", null, OdfStyleSource.Styles), [withDefault]);

        Assert.AreEqual(0, emitted.Count);
    }

    // ---- Names ----

    [TestMethod]
    public void ResolveLayers_ANameNoStyleHas_IsReportedAndTheRestResolvesAgainstTheDefaultStyle()
    {
        using StyleEmissionRun run = CreateRun();
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);

        OdfEmittedProperties emitted = emitter.EmitFreeShape(Refs("no-such-presentation", "no-such-graphic"));

        Assert.AreEqual(0, emitted.Count, "the defaults are what the model inherits");
        StyleEmissionRun.AssertItems(run.Codes, "PS2306", "PS2306");
    }

    [TestMethod]
    public void ResolveLayers_AnAutomaticStyleIsLookedUpInTheFileOfTheShape()
    {
        using StyleEmissionRun run = CreateRun();
        run.ReadStylesPart("<office:automatic-styles><style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill-color=\"#000001\"/></style:style></office:automatic-styles>");
        run.ReadContentPart("<office:automatic-styles><style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill-color=\"#000002\"/></style:style></office:automatic-styles>");
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);

        Assert.IsTrue(emitter.ResolveLayers(Refs(null, "gr1", OdfStyleSource.Styles)).TryResolve(s_fillColor, out OdfEmittedValue fromStyles));
        Assert.IsTrue(emitter.ResolveLayers(Refs(null, "gr1", OdfStyleSource.Content)).TryResolve(s_fillColor, out OdfEmittedValue fromContent));

        Assert.AreEqual("#000001", fromStyles.Value);
        Assert.AreEqual("#000002", fromContent.Value);
    }

    [TestMethod]
    public void ResolveLayers_ACycleInTheGraphicChain_ReportsOnceAndKeepsTheMembersProperties()
    {
        using StyleEmissionRun run = CreateRun();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:style style:name=\"A\" style:family=\"graphic\" style:parent-style-name=\"B\"><style:graphic-properties draw:stroke=\"dash\"/></style:style>"
            + "<style:style style:name=\"B\" style:family=\"graphic\" style:parent-style-name=\"A\"><style:graphic-properties svg:stroke-width=\"3pt\"/></style:style>"
            + "</office:styles>");
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);

        OdfEmittedProperties emitted = emitter.EmitFreeShape(Refs(null, "A"), [s_stroke, s_strokeWidth]);

        StyleEmissionRun.AssertItems(Declared(emitted), "draw:stroke=dash", "svg:stroke-width=3pt");
        StyleEmissionRun.AssertItems(run.Codes, "PS2307");
    }

    // ---- Text layers ----

    [TestMethod]
    public void ResolveTextLayers_StartsWithTheShapesTextStyle_ThenTheShapeLayers()
    {
        using StyleEmissionRun run = CreateRun();
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"P9\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"20pt\"/></style:style>"
            + "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:text-properties fo:font-size=\"10pt\" fo:color=\"#010203\"/></style:style>"
            + "</office:automatic-styles>");
        var emitter = new ShapeStyleEmitter(run.Resolver, run.Index);
        var size = new OdfPropertySpec(OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size");
        var color = new OdfPropertySpec(OdfPropertyGroup.Text, OdfNamespace.Fo, "color");

        OdfStyleLayers layers = emitter.ResolveTextLayers(new OdfShapeStyleRefs(null, "gr1", "P9", OdfStyleSource.Content));

        Assert.IsTrue(layers.TryResolve(size, out OdfEmittedValue sizeValue));
        Assert.AreEqual("20pt", sizeValue.Value);
        Assert.IsTrue(layers.TryResolve(color, out OdfEmittedValue colorValue));
        Assert.AreEqual("#010203", colorValue.Value);
    }

    // ---- Standard list and argument checks ----

    [TestMethod]
    public void StandardProperties_AreUniqueAndAllInTheGraphicGroup()
    {
        IReadOnlyList<OdfPropertySpec> list = ShapeStyleEmitter.StandardProperties;

        Assert.AreEqual(list.Count, list.Distinct().Count());
        Assert.IsTrue(list.All(static p => p.Group == OdfPropertyGroup.Graphic && !p.IsElement));
        Assert.Contains(new OdfPropertySpec(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill"), list);
        Assert.Contains(new OdfPropertySpec(OdfPropertyGroup.Graphic, OdfNamespace.Loext, "softedge-radius", OdfValueKind.Length), list);
    }

    [TestMethod]
    public void Constructor_RejectsNull()
    {
        using StyleEmissionRun run = CreateRun();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ShapeStyleEmitter(null!, run.Index));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ShapeStyleEmitter(run.Resolver, null!));
    }

    [TestMethod]
    public void Values_Equivalence_FollowsTheKindOfTheProperty()
    {
        Assert.IsTrue(OdfValueComparer.AreEqual(OdfValueKind.Length, "1cm", "10mm"));
        Assert.IsTrue(OdfValueComparer.AreEqual(OdfValueKind.Length, "72pt", "1in"));
        Assert.IsFalse(OdfValueComparer.AreEqual(OdfValueKind.Length, "1cm", "11mm"));
        Assert.IsTrue(OdfValueComparer.AreEqual(OdfValueKind.Percent, "50%", "50.0%"));
        Assert.IsFalse(OdfValueComparer.AreEqual(OdfValueKind.LengthOrPercent, "50%", "0.5cm"));
        Assert.IsTrue(OdfValueComparer.AreEqual(OdfValueKind.Color, "#FFAA00", "#ffaa00"));
        Assert.IsTrue(OdfValueComparer.AreEqual(OdfValueKind.Number, "1", "1.0"));
        Assert.IsTrue(OdfValueComparer.AreEqual(OdfValueKind.Boolean, "true", "1"));
        Assert.IsFalse(OdfValueComparer.AreEqual(OdfValueKind.Boolean, "true", "false"));
        Assert.IsTrue(OdfValueComparer.AreEqual(OdfValueKind.Angle, "90deg", "100grad"));
        Assert.IsFalse(OdfValueComparer.AreEqual(OdfValueKind.Angle, "90", "100"), "a unitless angle depends on the producer and is compared as written");
        Assert.IsTrue(OdfValueComparer.AreEqual(OdfValueKind.Text, " solid ", "solid"));
        Assert.IsFalse(OdfValueComparer.AreEqual(OdfValueKind.Text, "Solid", "solid"));
        Assert.IsFalse(OdfValueComparer.AreEqual(OdfValueKind.Length, "garbage", "1cm"));
    }
}
