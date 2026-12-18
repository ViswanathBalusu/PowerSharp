// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Odf.Styles;

/// <summary>
/// Tests of <see cref="OdfStyleResolver"/> (T23.03.02, FR-ODP-051, FR-ODP-052, FR-ODP-450): a property resolves on its own along the chain of
/// <c>style:parent-style-name</c> to the default style of the family, a missing parent (PS2306) and a cycle (PS2307) end the chain and resolve against
/// the default style, a chain longer than the limit stops the load (PS0511), and results are cached per style and property. The documents are written by
/// hand in the shape LibreOffice writes them; the expected values follow the ODF 1.4 inheritance order (the style, its parents, the default style), and
/// the codes come from the registry, not from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-051")]
[Requirement("FR-ODP-052")]
public sealed class OdfStyleResolverTests
{
    private const string Namespaces =
        "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
        + "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
        + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" "
        + "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" "
        + "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" "
        + "xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" "
        + "xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\"";

    private const string Loext = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    private sealed class Run : IDisposable
    {
        public Run(OdpLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Index = new OdfStyleIndex(Scope);
            Resolver = new OdfStyleResolver(Index, Scope, limits);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfStyleIndex Index { get; }

        public OdfStyleResolver Resolver { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void ReadStylesPart(string body)
        {
            Read("document-styles", body, "styles.xml", OdfStyleSource.Styles);
        }

        public void ReadContentPart(string body)
        {
            Read("document-content", body, "content.xml", OdfStyleSource.Content);
        }

        public OdfStyle Common(OdfStyleFamily family, string name)
        {
            Assert.IsTrue(Index.TryFindCommon(family, name, out OdfStyle? style), "common style " + name + " not found");
            return style;
        }

        public OdfStyle Automatic(OdfStyleFamily family, string name, OdfStyleSource source)
        {
            Assert.IsTrue(Index.TryFind(family, name, source, out OdfStyle? style), "style " + name + " not found");
            return style;
        }

        public OdfResolvedValue Resolve(OdfStyle style, OdfPropertyGroup group, OdfNamespace ns, string local)
        {
            Assert.IsTrue(Resolver.TryResolve(style, group, ns, local, out OdfResolvedValue value), "property " + local + " not resolved for " + style.Name);
            return value;
        }

        public void Dispose()
        {
            Scope.Dispose();
        }

        private void Read(string rootName, string body, string partName, OdfStyleSource source)
        {
            string xml = "<office:" + rootName + " " + Namespaces + " office:version=\"1.4\">" + body + "</office:" + rootName + ">";
            using XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), Scope, partName);
            Index.ReadPart(reader, source);
        }
    }

    private static void AssertItems<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string Text(string name, string? parent, string properties, string family = "paragraph")
    {
        string parentAttribute = parent is null ? string.Empty : " style:parent-style-name=\"" + parent + "\"";
        string propertyElement = properties.Length == 0 ? string.Empty : "<style:text-properties " + properties + "/>";
        return "<style:style style:name=\"" + name + "\" style:family=\"" + family + "\"" + parentAttribute + ">" + propertyElement + "</style:style>";
    }

    private static string Styles(string commonStyles)
    {
        return "<office:styles>" + commonStyles + "</office:styles>";
    }

    // ---- Per-property merge (FR-ODP-052) ----

    [TestMethod]
    public void Resolve_MergesPerPropertyNotPerPropertyElement()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(
            Text("Base", null, "fo:font-size=\"18pt\" fo:font-weight=\"bold\" fo:color=\"#112233\"")
            + Text("Child", "Base", "fo:font-size=\"24pt\"")));
        OdfStyle child = run.Common(OdfStyleFamily.Paragraph, "Child");
        OdfStyle baseStyle = run.Common(OdfStyleFamily.Paragraph, "Base");

        // The child has a text-properties element, and it still takes the properties it does not set from the parent.
        OdfResolvedValue size = run.Resolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size");
        OdfResolvedValue weight = run.Resolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight");
        OdfResolvedValue color = run.Resolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "color");

        Assert.AreEqual(new OdfResolvedValue("24pt", child, OdfResolutionLevel.Direct), size);
        Assert.AreEqual(new OdfResolvedValue("bold", baseStyle, OdfResolutionLevel.Inherited), weight);
        Assert.AreEqual(new OdfResolvedValue("#112233", baseStyle, OdfResolutionLevel.Inherited), color);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Resolve_ThreeLevelChain_TakesEachPropertyFromTheNearestStyleThatDefinesIt()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(
            Text("Level1", null, "fo:font-size=\"10pt\" fo:font-weight=\"normal\" fo:font-style=\"italic\" fo:color=\"#000001\"")
            + Text("Level2", "Level1", "fo:font-size=\"12pt\" fo:font-weight=\"bold\"")
            + Text("Level3", "Level2", "fo:font-size=\"14pt\"")));
        OdfStyle level1 = run.Common(OdfStyleFamily.Paragraph, "Level1");
        OdfStyle level2 = run.Common(OdfStyleFamily.Paragraph, "Level2");
        OdfStyle level3 = run.Common(OdfStyleFamily.Paragraph, "Level3");

        Assert.AreEqual(new OdfResolvedValue("14pt", level3, OdfResolutionLevel.Direct), run.Resolve(level3, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size"));
        Assert.AreEqual(new OdfResolvedValue("bold", level2, OdfResolutionLevel.Inherited), run.Resolve(level3, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight"));
        Assert.AreEqual(new OdfResolvedValue("italic", level1, OdfResolutionLevel.Inherited), run.Resolve(level3, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-style"));
        Assert.AreEqual(new OdfResolvedValue("#000001", level1, OdfResolutionLevel.Inherited), run.Resolve(level3, OdfPropertyGroup.Text, OdfNamespace.Fo, "color"));

        // The middle style sees the same chain from where it stands.
        Assert.AreEqual(new OdfResolvedValue("12pt", level2, OdfResolutionLevel.Direct), run.Resolve(level2, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size"));
        Assert.AreEqual(new OdfResolvedValue("italic", level1, OdfResolutionLevel.Inherited), run.Resolve(level2, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-style"));

        OdfStyleChain chain = run.Resolver.GetChain(level3);
        AssertItems(chain.Styles.ToArray(), level3, level2, level1);
        Assert.AreSame(level3, chain.Style);
        Assert.IsNull(chain.DefaultStyle);
        Assert.IsFalse(chain.ParentMissing);
        Assert.IsFalse(chain.HasCycle);
    }

    [TestMethod]
    public void Resolve_PropertiesOfAnotherGroupAreNotMixedUp()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(
            "<style:style style:name=\"S\" style:family=\"paragraph\">"
            + "<style:paragraph-properties fo:margin-left=\"1cm\" fo:color=\"#ff0000\"/>"
            + "<style:text-properties fo:color=\"#00ff00\"/>"
            + "</style:style>"));
        OdfStyle style = run.Common(OdfStyleFamily.Paragraph, "S");

        Assert.AreEqual("#00ff00", run.Resolve(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Value);
        Assert.AreEqual("#ff0000", run.Resolve(style, OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "color").Value);
        Assert.IsFalse(run.Resolver.TryResolve(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "margin-left", out _));
        Assert.IsFalse(run.Resolver.TryResolve(style, OdfPropertyGroup.Graphic, OdfNamespace.Fo, "color", out _));
    }

    [TestMethod]
    public void Resolve_PropertyOfAForeignNamespace_ResolvesThroughTheUriOverload()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(
            "<style:style style:name=\"P\" style:family=\"paragraph\"><style:paragraph-properties loext:padding-top=\"2mm\"/></style:style>"
            + "<style:style style:name=\"C\" style:family=\"paragraph\" style:parent-style-name=\"P\"><style:paragraph-properties fo:margin-top=\"1mm\"/></style:style>"));
        OdfStyle child = run.Common(OdfStyleFamily.Paragraph, "C");

        Assert.IsTrue(run.Resolver.TryResolve(child, OdfPropertyGroup.Paragraph, Loext, "padding-top", out OdfResolvedValue value));
        Assert.AreEqual("2mm", value.Value);
        Assert.AreEqual("P", value.Style.Name);
        Assert.IsFalse(run.Resolver.TryResolve(child, OdfPropertyGroup.Paragraph, "urn:vendor:other", "padding-top", out _));
        Assert.IsFalse(run.Resolver.TryResolve(child, OdfPropertyGroup.Paragraph, OdfNamespace.Unknown, "padding-top", out _));
    }

    // ---- Default styles (FR-ODP-051, FR-ODP-056) ----

    [TestMethod]
    public void Resolve_PropertyNoStyleOfTheChainDefines_FallsBackToTheDefaultStyleOfTheFamily()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"paragraph\"><style:text-properties fo:font-size=\"18pt\" fo:font-weight=\"normal\"/></style:default-style>"
            + "<style:default-style style:family=\"graphic\"><style:text-properties fo:font-size=\"99pt\"/></style:default-style>"
            + Text("Base", null, "fo:font-weight=\"bold\"")
            + Text("Child", "Base", string.Empty)
            + "</office:styles>");
        OdfStyle child = run.Common(OdfStyleFamily.Paragraph, "Child");
        Assert.IsTrue(run.Index.TryFindDefault(OdfStyleFamily.Paragraph, out OdfStyle? paragraphDefault));

        // The chain wins over the default, and the default of the style's own family fills the gap.
        Assert.AreEqual("bold", run.Resolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight").Value);
        Assert.AreEqual(new OdfResolvedValue("18pt", paragraphDefault, OdfResolutionLevel.Default), run.Resolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size"));
        Assert.IsFalse(run.Resolver.TryResolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out _));
        Assert.AreSame(paragraphDefault, run.Resolver.GetChain(child).DefaultStyle);
    }

    [TestMethod]
    public void ResolveInChain_LeavesTheDefaultStyleOutAndResolveDefault_ReadsItAlone()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"graphic\"><style:graphic-properties draw:stroke=\"solid\" svg:stroke-width=\"0cm\"/></style:default-style>"
            + "<style:style style:name=\"standard\" style:family=\"graphic\"><style:graphic-properties svg:stroke-width=\"0.1cm\"/></style:style>"
            + "</office:styles>");
        OdfStyle standard = run.Common(OdfStyleFamily.Graphic, "standard");

        Assert.IsTrue(run.Resolver.TryResolveInChain(standard, OdfPropertyGroup.Graphic, OdfNamespace.Svg, "stroke-width", out OdfResolvedValue width));
        Assert.AreEqual("0.1cm", width.Value);
        Assert.IsFalse(run.Resolver.TryResolveInChain(standard, OdfPropertyGroup.Graphic, OdfNamespace.Draw, "stroke", out _), "the stroke is the default style's");
        Assert.IsTrue(run.Resolver.TryResolve(standard, OdfPropertyGroup.Graphic, OdfNamespace.Draw, "stroke", out OdfResolvedValue stroke));
        Assert.AreEqual(OdfResolutionLevel.Default, stroke.Level);

        // An element without a style (or with a style the document lacks) gets the default alone.
        Assert.IsTrue(run.Resolver.TryResolveDefault(OdfStyleFamily.Graphic, OdfPropertyGroup.Graphic, OdfNamespace.Svg, "stroke-width", out OdfResolvedValue defaultWidth));
        Assert.AreEqual("0cm", defaultWidth.Value);
        Assert.AreEqual(OdfResolutionLevel.Default, defaultWidth.Level);
        Assert.IsTrue(run.Resolver.TryResolveDefault("graphic", OdfPropertyGroup.Graphic, OdfNamespace.Draw, "stroke", out _));
        Assert.IsFalse(run.Resolver.TryResolveDefault(OdfStyleFamily.Paragraph, OdfPropertyGroup.Graphic, OdfNamespace.Draw, "stroke", out _), "no default style for the family");
        Assert.IsFalse(run.Resolver.TryResolveDefault("graphic", OdfPropertyGroup.Graphic, "urn:vendor:other", "stroke", out _));
    }

    [TestMethod]
    public void Resolve_AutomaticStyleOfContentXml_InheritsFromACommonStyleOfStylesXmlAndTheDefault()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"paragraph\"><style:text-properties fo:font-size=\"18pt\"/></style:default-style>"
            + Text("Body", null, "fo:color=\"#222222\"")
            + "</office:styles>"
            + "<office:automatic-styles>" + Text("P1", "Body", "fo:color=\"#999999\"") + "</office:automatic-styles>");
        run.ReadContentPart("<office:automatic-styles>" + Text("P1", "Body", "fo:font-weight=\"bold\"") + "</office:automatic-styles>");
        OdfStyle inContent = run.Automatic(OdfStyleFamily.Paragraph, "P1", OdfStyleSource.Content);
        OdfStyle inStyles = run.Automatic(OdfStyleFamily.Paragraph, "P1", OdfStyleSource.Styles);
        OdfStyle body = run.Common(OdfStyleFamily.Paragraph, "Body");

        // The same automatic name in the two files is two styles, each with its own properties and the same common parent.
        Assert.AreNotSame(inContent, inStyles);
        Assert.AreEqual(new OdfResolvedValue("bold", inContent, OdfResolutionLevel.Direct), run.Resolve(inContent, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight"));
        Assert.AreEqual(new OdfResolvedValue("#222222", body, OdfResolutionLevel.Inherited), run.Resolve(inContent, OdfPropertyGroup.Text, OdfNamespace.Fo, "color"));
        Assert.AreEqual(new OdfResolvedValue("#999999", inStyles, OdfResolutionLevel.Direct), run.Resolve(inStyles, OdfPropertyGroup.Text, OdfNamespace.Fo, "color"));
        Assert.IsFalse(run.Resolver.TryResolve(inStyles, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight", out _));
        Assert.AreEqual("18pt", run.Resolve(inContent, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size").Value);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void GetChain_OfADefaultStyle_IsTheStyleAloneAndIgnoresAParentAttribute()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + Text("Other", null, "fo:font-size=\"5pt\"")
            + "<style:default-style style:family=\"paragraph\" style:parent-style-name=\"Other\"><style:text-properties fo:color=\"#010101\"/></style:default-style>"
            + "</office:styles>");
        Assert.IsTrue(run.Index.TryFindDefault(OdfStyleFamily.Paragraph, out OdfStyle? defaultStyle));

        OdfStyleChain chain = run.Resolver.GetChain(defaultStyle);

        Assert.HasCount(1, chain.Styles);
        Assert.IsNull(chain.DefaultStyle);
        Assert.AreEqual(OdfResolutionLevel.Direct, run.Resolve(defaultStyle, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Level);
        Assert.IsFalse(run.Resolver.TryResolve(defaultStyle, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out _));
        Assert.IsEmpty(run.Codes);
    }

    // ---- Missing parents (FR-ODP-051, PS2306) ----

    [TestMethod]
    public void Resolve_MissingParent_ReportsPS2306AndResolvesAgainstTheDefaultStyle()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"paragraph\"><style:text-properties fo:font-size=\"18pt\" fo:color=\"#abcdef\"/></style:default-style>"
            + Text("Orphan", "Gone", "fo:color=\"#123456\"")
            + "</office:styles>");
        OdfStyle orphan = run.Common(OdfStyleFamily.Paragraph, "Orphan");

        Assert.AreEqual("#123456", run.Resolve(orphan, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Value);
        OdfResolvedValue size = run.Resolve(orphan, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size");

        Assert.AreEqual("18pt", size.Value);
        Assert.AreEqual(OdfResolutionLevel.Default, size.Level);
        OdfStyleChain chain = run.Resolver.GetChain(orphan);
        Assert.IsTrue(chain.ParentMissing);
        Assert.IsFalse(chain.HasCycle);
        AssertItems(chain.Styles.ToArray(), orphan);
        string[] codes = run.Codes;
        AssertItems(codes, "PS2306");
        Diagnostic diagnostic = run.Sink.Diagnostics.Single();
        Assert.AreEqual("styles.xml", diagnostic.Location?.PartName);
        Assert.IsTrue(diagnostic.Location?.Line > 0);
    }

    [TestMethod]
    public void Resolve_ParentThatExistsOnlyInAnotherFamily_IsMissing()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(
            Text("Shared", null, "fo:color=\"#111111\"", family: "text")
            + Text("Child", "Shared", "fo:font-size=\"9pt\"")));
        OdfStyle child = run.Common(OdfStyleFamily.Paragraph, "Child");

        Assert.IsFalse(run.Resolver.TryResolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out _));
        Assert.IsTrue(run.Resolver.GetChain(child).ParentMissing);
        AssertItems(run.Codes, "PS2306");
    }

    [TestMethod]
    public void Resolve_ParentOfAnAutomaticStyleIsACommonStyleNeverAnotherAutomaticStyle()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(string.Empty));
        run.ReadContentPart(
            "<office:automatic-styles>"
            + Text("P1", null, "fo:color=\"#111111\"")
            + Text("P2", "P1", "fo:font-size=\"9pt\"")
            + "</office:automatic-styles>");
        OdfStyle p2 = run.Automatic(OdfStyleFamily.Paragraph, "P2", OdfStyleSource.Content);

        Assert.IsFalse(run.Resolver.TryResolve(p2, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out _));
        Assert.IsTrue(run.Resolver.GetChain(p2).ParentMissing);
        AssertItems(run.Codes, "PS2306");
    }

    [TestMethod]
    public void Resolve_SeveralStylesWithTheSameMissingParent_ReportOneDiagnostic()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(Text("A", "Gone", "fo:color=\"#111111\"") + Text("B", "Gone", "fo:color=\"#222222\"")));

        _ = run.Resolver.GetChain(run.Common(OdfStyleFamily.Paragraph, "A"));
        _ = run.Resolver.GetChain(run.Common(OdfStyleFamily.Paragraph, "B"));

        AssertItems(run.Codes, "PS2306");
    }

    [TestMethod]
    public void TryFindReferenced_MissingStyleReportsPS2306_NoNameReportsNothing()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(Text("Known", null, "fo:color=\"#111111\"")));
        run.ReadContentPart("<office:automatic-styles>" + Text("P1", null, "fo:color=\"#333333\"") + "</office:automatic-styles>");
        var location = new DiagnosticLocation(PartName: "content.xml", Line: 7, Column: 2);

        Assert.IsTrue(run.Resolver.TryFindReferenced(OdfStyleFamily.Paragraph, "P1", OdfStyleSource.Content, location, out OdfStyle? automatic));
        Assert.AreEqual(OdfStyleKind.Automatic, automatic.Kind);
        Assert.IsTrue(run.Resolver.TryFindReferenced("paragraph", "Known", OdfStyleSource.Content, location, out OdfStyle? common));
        Assert.AreEqual(OdfStyleKind.Common, common.Kind);
        Assert.IsFalse(run.Resolver.TryFindReferenced(OdfStyleFamily.Paragraph, null, OdfStyleSource.Content, location, out _));
        Assert.IsFalse(run.Resolver.TryFindReferenced(OdfStyleFamily.Paragraph, string.Empty, OdfStyleSource.Content, location, out _));
        Assert.IsEmpty(run.Codes);

        Assert.IsFalse(run.Resolver.TryFindReferenced(OdfStyleFamily.Paragraph, "Nope", OdfStyleSource.Content, location, out _));
        Assert.IsFalse(run.Resolver.TryFindReferenced(OdfStyleFamily.Paragraph, "Nope", OdfStyleSource.Content, location, out _));

        Diagnostic diagnostic = run.Sink.Diagnostics.Single();
        Assert.AreEqual("PS2306", diagnostic.Code.Value);
        Assert.AreEqual(7, diagnostic.Location?.Line);
    }

    // ---- Cycles (FR-ODP-051, PS2307) ----

    [TestMethod]
    public void Resolve_TwoStyleCycle_ReportsPS2307OnceKeepsEachMemberOnceAndUsesTheDefault()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"paragraph\"><style:text-properties fo:font-size=\"18pt\"/></style:default-style>"
            + Text("A", "B", "fo:color=\"#aaaaaa\"")
            + Text("B", "A", "fo:color=\"#bbbbbb\" fo:font-weight=\"bold\"")
            + "</office:styles>");
        OdfStyle a = run.Common(OdfStyleFamily.Paragraph, "A");
        OdfStyle b = run.Common(OdfStyleFamily.Paragraph, "B");

        // Starting from either member the chain holds both once, and ends at the default style.
        Assert.AreEqual("#aaaaaa", run.Resolve(a, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Value);
        Assert.AreEqual("bold", run.Resolve(a, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight").Value);
        Assert.AreEqual(OdfResolutionLevel.Default, run.Resolve(a, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size").Level);
        Assert.AreEqual("#bbbbbb", run.Resolve(b, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Value);
        Assert.AreEqual("18pt", run.Resolve(b, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size").Value);

        OdfStyleChain fromA = run.Resolver.GetChain(a);
        OdfStyleChain fromB = run.Resolver.GetChain(b);
        AssertItems(fromA.Styles.ToArray(), a, b);
        AssertItems(fromB.Styles.ToArray(), b, a);
        Assert.IsTrue(fromA.HasCycle);
        Assert.IsTrue(fromB.HasCycle);
        Assert.IsFalse(fromA.ParentMissing);
        AssertItems(run.Codes, "PS2307");
        Assert.AreEqual("styles.xml", run.Sink.Diagnostics.Single().Location?.PartName);
    }

    [TestMethod]
    public void Resolve_StyleThatNamesItselfAsParent_HasAChainOfOne()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"paragraph\"><style:text-properties fo:font-size=\"18pt\"/></style:default-style>"
            + Text("Self", "Self", "fo:color=\"#010101\"")
            + "</office:styles>");
        OdfStyle self = run.Common(OdfStyleFamily.Paragraph, "Self");

        Assert.AreEqual("#010101", run.Resolve(self, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Value);
        Assert.AreEqual(OdfResolutionLevel.Default, run.Resolve(self, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size").Level);
        Assert.HasCount(1, run.Resolver.GetChain(self).Styles);
        Assert.IsTrue(run.Resolver.GetChain(self).HasCycle);
        AssertItems(run.Codes, "PS2307");
    }

    [TestMethod]
    public void Resolve_StylesThatLeadIntoACycle_ReportItOnce()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(
            Text("Entry1", "A", "fo:font-style=\"italic\"")
            + Text("Entry2", "Entry1", string.Empty)
            + Text("A", "B", "fo:color=\"#aaaaaa\"")
            + Text("B", "C", "fo:font-weight=\"bold\"")
            + Text("C", "A", string.Empty)));
        OdfStyle entry2 = run.Common(OdfStyleFamily.Paragraph, "Entry2");
        OdfStyle entry1 = run.Common(OdfStyleFamily.Paragraph, "Entry1");
        OdfStyle b = run.Common(OdfStyleFamily.Paragraph, "B");

        Assert.AreEqual("bold", run.Resolve(entry2, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight").Value);
        Assert.AreEqual("italic", run.Resolve(entry2, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-style").Value);
        Assert.AreEqual("#aaaaaa", run.Resolve(entry1, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Value);
        Assert.AreEqual("bold", run.Resolve(b, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight").Value);

        // The walk from Entry2 is Entry2, Entry1, A, B, C and then A again; from B it is B, C, A and then B again: one cycle, one report.
        AssertItems(run.Resolver.GetChain(entry2).Styles.Select(static s => s.Name), "Entry2", "Entry1", "A", "B", "C");
        AssertItems(run.Resolver.GetChain(b).Styles.Select(static s => s.Name).ToArray(), "B", "C", "A");
        AssertItems(run.Codes, "PS2307");
    }

    [TestMethod]
    public void Resolve_TwoSeparateCycles_ReportTwice()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(
            Text("A", "B", string.Empty) + Text("B", "A", string.Empty) + Text("X", "Y", string.Empty) + Text("Y", "X", string.Empty)));

        _ = run.Resolver.GetChain(run.Common(OdfStyleFamily.Paragraph, "A"));
        _ = run.Resolver.GetChain(run.Common(OdfStyleFamily.Paragraph, "X"));

        AssertItems(run.Codes, "PS2307", "PS2307");
    }

    // ---- The depth bound (FR-ODP-450) ----

    private static string ChainOf(int count)
    {
        var builder = new StringBuilder();
        for (int i = 1; i <= count; i++)
        {
            string name = "S" + i.ToString(CultureInfo.InvariantCulture);
            string? parent = i == count ? null : "S" + (i + 1).ToString(CultureInfo.InvariantCulture);
            _ = builder.Append(Text(name, parent, i == count ? "fo:color=\"#00ff00\"" : string.Empty));
        }

        return Styles(builder.ToString());
    }

    [TestMethod]
    public void GetChain_OfExactlyTheLimitOf64Styles_Resolves()
    {
        using var run = new Run();
        run.ReadStylesPart(ChainOf(64));
        OdfStyle first = run.Common(OdfStyleFamily.Paragraph, "S1");

        OdfResolvedValue color = run.Resolve(first, OdfPropertyGroup.Text, OdfNamespace.Fo, "color");

        Assert.AreEqual("#00ff00", color.Value);
        Assert.AreEqual("S64", color.Style.Name);
        Assert.HasCount(64, run.Resolver.GetChain(first).Styles);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void GetChain_OfMoreThanTheLimitOf64Styles_StopsWithPS0511NamingTheLimit()
    {
        using var run = new Run();
        run.ReadStylesPart(ChainOf(65));
        OdfStyle first = run.Common(OdfStyleFamily.Paragraph, "S1");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Resolver.GetChain(first));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual("MaxStyleChainDepth", exception.LimitId.Name);
        Assert.AreEqual(64L, exception.ConfiguredValue);
        Assert.AreEqual(65L, exception.ObservedValue);
        CollectionAssert.Contains(run.Codes, "PS0511");
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Resolver.TryResolve(first, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out _));

        // The style in the middle of the same chain is shorter and still resolves.
        OdfStyle middle = run.Common(OdfStyleFamily.Paragraph, "S2");
        Assert.AreEqual("#00ff00", run.Resolve(middle, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Value);
    }

    [TestMethod]
    public void GetChain_WithALowerConfiguredLimit_StopsAtThatLimit()
    {
        using var run = new Run(OdpLimits.Default with { MaxStyleChainDepth = 3 });
        run.ReadStylesPart(ChainOf(4));

        Assert.HasCount(3, run.Resolver.GetChain(run.Common(OdfStyleFamily.Paragraph, "S2")).Styles);
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Resolver.GetChain(run.Common(OdfStyleFamily.Paragraph, "S1")));

        Assert.AreEqual(3L, exception.ConfiguredValue);
        Assert.AreEqual(4L, exception.ObservedValue);
    }

    [TestMethod]
    public void Resolver_WithAnInvalidLimit_IsRefused()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentException>(() => new OdfStyleResolver(run.Index, run.Scope, OdpLimits.Default with { MaxStyleChainDepth = 0 }));
    }

    [TestMethod]
    public void Resolver_WithoutAnIndexOrScope_IsRefused()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfStyleResolver(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfStyleResolver(run.Index, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Resolver.GetChain(null!));
    }

    // ---- The cache ----

    [TestMethod]
    public void GetChain_ForTheSameStyle_ReturnsTheSameChainUntilCleared()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(Text("Base", null, "fo:color=\"#111111\"") + Text("Child", "Base", string.Empty)));
        OdfStyle child = run.Common(OdfStyleFamily.Paragraph, "Child");

        OdfStyleChain first = run.Resolver.GetChain(child);
        Assert.AreSame(first, run.Resolver.GetChain(child));
        Assert.AreEqual("#111111", run.Resolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "color").Value);
        Assert.AreSame(first, run.Resolver.GetChain(child));

        run.Resolver.Clear();

        Assert.AreNotSame(first, run.Resolver.GetChain(child));
    }

    [TestMethod]
    public void Resolve_ForTheSameStyleAndProperty_ReportsAProblemOfTheChainOnlyOnce()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(Text("Orphan", "Gone", "fo:color=\"#123456\"")));
        OdfStyle orphan = run.Common(OdfStyleFamily.Paragraph, "Orphan");

        for (int i = 0; i < 5; i++)
        {
            Assert.IsTrue(run.Resolver.TryResolve(orphan, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out _));
            Assert.IsFalse(run.Resolver.TryResolve(orphan, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out _));
        }

        Assert.AreEqual(1, run.Sink.Diagnostics.Count);
        Assert.AreEqual(1, run.Sink.Diagnostics.Single().Occurrences);
    }

    [TestMethod]
    public void Clear_LetsALaterPartChangeTheAnswer()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(Text("Child", "Late", string.Empty)));
        OdfStyle child = run.Common(OdfStyleFamily.Paragraph, "Child");
        Assert.IsFalse(run.Resolver.TryResolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out _));

        run.ReadContentPart(Styles(Text("Late", null, "fo:color=\"#123456\"")));
        Assert.IsFalse(run.Resolver.TryResolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out _), "the answer is cached");
        run.Resolver.Clear();

        Assert.IsTrue(run.Resolver.TryResolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out OdfResolvedValue value));
        Assert.AreEqual("#123456", value.Value);
    }

    [TestMethod]
    public void Resolve_NegativeAnswerIsCachedToo()
    {
        using var run = new Run();
        run.ReadStylesPart(Styles(Text("S", null, "fo:color=\"#111111\"")));
        OdfStyle style = run.Common(OdfStyleFamily.Paragraph, "S");

        Assert.IsFalse(run.Resolver.TryResolve(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out OdfResolvedValue first));
        Assert.IsFalse(run.Resolver.TryResolve(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out OdfResolvedValue second));

        Assert.AreEqual(default, first);
        Assert.AreEqual(default, second);
    }

    [TestMethod]
    public void Resolve_WithOrWithoutTheDefault_KeepsSeparateCachedAnswers()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"paragraph\"><style:text-properties fo:font-size=\"18pt\"/></style:default-style>"
            + Text("S", null, "fo:color=\"#111111\"")
            + "</office:styles>");
        OdfStyle style = run.Common(OdfStyleFamily.Paragraph, "S");

        Assert.IsFalse(run.Resolver.TryResolveInChain(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out _));
        Assert.IsTrue(run.Resolver.TryResolve(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out OdfResolvedValue withDefault));
        Assert.IsFalse(run.Resolver.TryResolveInChain(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out _));
        Assert.AreEqual("18pt", withDefault.Value);
    }

    [TestMethod]
    public void Resolve_FamilyNameThatIsNotInTheEnumeration_StillResolvesByItsName()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"x-future\"><style:text-properties fo:font-size=\"7pt\"/></style:default-style>"
            + "<style:style style:name=\"F1\" style:family=\"x-future\"><style:text-properties fo:color=\"#0a0b0c\"/></style:style>"
            + "<style:style style:name=\"F2\" style:family=\"x-future\" style:parent-style-name=\"F1\"/>"
            + "</office:styles>");
        Assert.IsTrue(run.Index.TryFindCommon("x-future", "F2", out OdfStyle? child));

        Assert.AreEqual(OdfStyleFamily.Unknown, child.Family);
        Assert.IsTrue(run.Resolver.TryResolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "color", out OdfResolvedValue color));
        Assert.AreEqual("#0a0b0c", color.Value);
        Assert.IsTrue(run.Resolver.TryResolve(child, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out OdfResolvedValue size));
        Assert.AreEqual(OdfResolutionLevel.Default, size.Level);
    }
}
