// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Odf.Styles;

/// <summary>
/// Tests of <see cref="OdfStyleIndex"/> (T23.03.01, FR-ODP-050, FR-ODP-056, FR-ODP-057): common, automatic and default styles of every family are
/// indexed with their property elements before content is mapped, automatic styles are scoped to the file that holds them, names repeated within a
/// scope keep the first style with PS2306, and the named elements of the containers (drawing resources, list styles, data styles) are found by name.
/// The documents are written by hand in the shape LibreOffice writes them; the expected names, values and codes come from the ODF 1.3 schema and the
/// registry, not from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-050")]
[Requirement("FR-ODP-056")]
public sealed class OdfStyleIndexTests
{
    private const string Namespaces =
        "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
        + "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
        + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" "
        + "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" "
        + "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" "
        + "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" "
        + "xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" "
        + "xmlns:xlink=\"http://www.w3.org/1999/xlink\" "
        + "xmlns:number=\"urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0\" "
        + "xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\" "
        + "xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\" "
        + "xmlns:x=\"urn:vendor:x\"";

    private const string Style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private const string Draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string Fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private const string Svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null, string partPrefix = "", CancellationToken cancellation = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
            Index = new OdfStyleIndex(Scope, partPrefix);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfStyleIndex Index { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public XmlReader Open(string rootName, string body, string partName)
        {
            string xml = "<office:" + rootName + " " + Namespaces + " office:version=\"1.3\">" + body + "</office:" + rootName + ">";
            return OdfXmlReaderFactory.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), Scope, partName);
        }

        public void ReadStylesPart(string body)
        {
            using XmlReader reader = Open("document-styles", body, "styles.xml");
            Index.ReadPart(reader, OdfStyleSource.Styles);
        }

        public void ReadContentPart(string body)
        {
            using XmlReader reader = Open("document-content", body, "content.xml");
            Index.ReadPart(reader, OdfStyleSource.Content);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static void AssertItems<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static OdfStyle Find(OdfStyleIndex index, OdfStyleFamily family, string name, OdfStyleSource scope)
    {
        Assert.IsTrue(index.TryFind(family, name, scope, out OdfStyle? style), "style " + name + " not found");
        return style;
    }

    private static string Property(OdfStyle style, OdfPropertyGroup group, OdfNamespace ns, string local)
    {
        Assert.IsTrue(style.TryGetProperty(group, ns, local, out string value), "property " + local + " not found in " + style.Name);
        return value;
    }

    // ---- The parts of a presentation, as LibreOffice writes them ----

    [TestMethod]
    public void ReadPart_StylesXml_IndexesDefaultCommonAndAutomaticStylesAndTheNamedResources()
    {
        using var run = new Run();

        run.ReadStylesPart(
            "<office:font-face-decls>"
            + "<style:font-face style:name=\"Liberation Sans\" svg:font-family=\"'Liberation Sans'\" style:font-family-generic=\"swiss\" style:font-pitch=\"variable\"/>"
            + "</office:font-face-decls>"
            + "<office:styles>"
            + "<style:default-style style:family=\"graphic\">"
            + "<style:graphic-properties svg:stroke-color=\"#3465a4\" draw:fill-color=\"#729fcf\" draw:shadow-opacity=\"100%\"/>"
            + "<style:paragraph-properties style:tab-stop-distance=\"1.251cm\"/>"
            + "<style:text-properties style:font-name=\"Liberation Sans\" fo:font-size=\"18pt\"/>"
            + "</style:default-style>"
            + "<style:style style:name=\"standard\" style:family=\"graphic\">"
            + "<style:graphic-properties svg:stroke-color=\"#000000\"/>"
            + "</style:style>"
            + "<style:style style:name=\"Default-title\" style:family=\"presentation\" style:parent-style-name=\"Default-outline1\" style:class=\"title\">"
            + "<style:graphic-properties draw:fill=\"none\"/>"
            + "</style:style>"
            + "<draw:gradient draw:name=\"Gradient_1\" draw:style=\"linear\" draw:start-color=\"#000000\" draw:end-color=\"#ffffff\"/>"
            + "<text:list-style style:name=\"L1\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"-\"/></text:list-style>"
            + "<text:notes-configuration text:note-class=\"footnote\"/>"
            + "</office:styles>"
            + "<office:automatic-styles>"
            + "<style:page-layout style:name=\"PM1\"><style:page-layout-properties fo:page-width=\"28cm\" fo:page-height=\"15.75cm\"/></style:page-layout>"
            + "<style:style style:name=\"Mdp1\" style:family=\"drawing-page\"><style:drawing-page-properties draw:fill=\"solid\" draw:fill-color=\"#ffffff\"/></style:style>"
            + "</office:automatic-styles>"
            + "<office:master-styles><draw:layer-set/><style:master-page style:name=\"Default\" style:page-layout-name=\"PM1\" draw:style-name=\"Mdp1\"/></office:master-styles>");

        // Four styles: the default, two common, one automatic; the master page is not the index's.
        AssertItems(run.Index.Styles.Select(static s => s.FamilyName + ":" + s.Name).ToArray(), "graphic:", "graphic:standard", "presentation:Default-title", "drawing-page:Mdp1");
        AssertItems(run.Index.Styles.Select(static s => s.Kind).ToArray(), OdfStyleKind.Default, OdfStyleKind.Common, OdfStyleKind.Common, OdfStyleKind.Automatic);
        Assert.IsTrue(run.Index.Styles.All(static s => s.Source == OdfStyleSource.Styles));
        AssertItems(run.Index.Styles.Select(static s => s.Order).ToArray(), 0, 1, 2, 3);

        // The default graphic style supplies the effective defaults (FR-ODP-056): its properties are reachable by family.
        Assert.IsTrue(run.Index.TryFindDefault(OdfStyleFamily.Graphic, out OdfStyle? defaults));
        Assert.AreEqual(string.Empty, defaults.Name);
        Assert.AreEqual("#3465a4", Property(defaults, OdfPropertyGroup.Graphic, OdfNamespace.Svg, "stroke-color"));
        Assert.AreEqual("1.251cm", Property(defaults, OdfPropertyGroup.Paragraph, OdfNamespace.Style, "tab-stop-distance"));
        Assert.AreEqual("18pt", Property(defaults, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size"));
        Assert.IsFalse(run.Index.TryFindDefault(OdfStyleFamily.Paragraph, out _));

        OdfStyle title = Find(run.Index, OdfStyleFamily.Presentation, "Default-title", OdfStyleSource.Content);
        Assert.AreEqual(OdfStyleFamily.Presentation, title.Family);
        Assert.AreEqual("Default-outline1", title.ParentName);
        Assert.AreEqual("title", title.ClassName);
        Assert.AreEqual("none", Property(title, OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill"));
        Assert.IsFalse(title.TryGetProperty(OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", out _));

        // The graphic style of the same name does not collide with the presentation one.
        Assert.IsFalse(run.Index.TryFind(OdfStyleFamily.Graphic, "Default-title", OdfStyleSource.Styles, out _));

        // The named elements of the containers are found by element and name, automatic ones included.
        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Draw, "gradient", "Gradient_1", OdfStyleSource.Styles, out OdfStyleResource? gradient));
        Assert.AreEqual(OdfStyleKind.Common, gradient.Kind);
        Assert.AreEqual("linear", gradient.Element.GetAttribute(OdfNamespace.Draw, "style"));
        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Text, "list-style", "L1", OdfStyleSource.Content, out OdfStyleResource? list));
        Assert.AreEqual(1, list.Element.Children.Count);
        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Style, "page-layout", "PM1", OdfStyleSource.Styles, out OdfStyleResource? layout));
        Assert.AreEqual(OdfStyleKind.Automatic, layout.Kind);
        Assert.AreEqual("28cm", layout.Element.Children[0].GetAttribute(OdfNamespace.Fo, "page-width"));
        Assert.IsFalse(run.Index.TryFindResource(OdfNamespace.Draw, "hatch", "Gradient_1", OdfStyleSource.Styles, out _));
        Assert.AreEqual(4, run.Index.Resources.Count);
        Assert.IsNull(run.Index.Resources.Single(static r => r.Element.LocalName == "notes-configuration").Name);

        // The font-face declarations are read with the styles.
        Assert.AreEqual(1, run.Index.FontFaces.Faces.Count);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void ReadPart_ContentXml_OnlyTheAutomaticStylesAndFontFacesAreTaken_NotTheBody()
    {
        using var run = new Run();

        run.ReadContentPart(
            "<office:font-face-decls><style:font-face style:name=\"Arial\" svg:font-family=\"Arial\"/></office:font-face-decls>"
            + "<office:automatic-styles>"
            + "<style:style style:name=\"gr1\" style:family=\"graphic\" style:parent-style-name=\"standard\"><style:graphic-properties draw:fill=\"none\"/></style:style>"
            + "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:paragraph-properties fo:text-align=\"center\"/></style:style>"
            + "</office:automatic-styles>"
            + "<office:body><office:presentation><draw:page draw:name=\"page1\" draw:style-name=\"dp1\"/></office:presentation></office:body>");

        AssertItems(run.Index.Styles.Select(static s => s.FamilyName + ":" + s.Name).ToArray(), "graphic:gr1", "paragraph:P1");
        Assert.IsTrue(run.Index.Styles.All(static s => s.Kind == OdfStyleKind.Automatic && s.Source == OdfStyleSource.Content));
        Assert.AreEqual("standard", run.Index.Styles[0].ParentName);
        Assert.IsEmpty(run.Index.Resources);
        Assert.IsEmpty(run.Codes);
    }

    // ---- Scoping ----

    [TestMethod]
    public void AutomaticStyles_AreScopedToTheirFile_TheSameNameInBothFilesIsTwoStyles()
    {
        using var run = new Run();

        run.ReadStylesPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill-color=\"#111111\"/></style:style>"
            + "</office:automatic-styles>");
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill-color=\"#222222\"/></style:style>"
            + "</office:automatic-styles>");

        OdfStyle fromMasters = Find(run.Index, OdfStyleFamily.Graphic, "gr1", OdfStyleSource.Styles);
        OdfStyle fromPages = Find(run.Index, OdfStyleFamily.Graphic, "gr1", OdfStyleSource.Content);

        Assert.AreNotSame(fromMasters, fromPages);
        Assert.AreEqual(OdfStyleSource.Styles, fromMasters.Source);
        Assert.AreEqual(OdfStyleSource.Content, fromPages.Source);
        Assert.AreEqual("#111111", Property(fromMasters, OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color"));
        Assert.AreEqual("#222222", Property(fromPages, OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color"));
        Assert.AreEqual(2, run.Index.Styles.Count);
        Assert.IsEmpty(run.Codes, "the same name in two files is not a duplicate");
    }

    [TestMethod]
    public void AutomaticStyle_OfOneFile_IsNotVisibleFromTheOther()
    {
        using var run = new Run();
        run.ReadContentPart(
            "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\"/></office:automatic-styles>");

        Assert.IsTrue(run.Index.TryFind(OdfStyleFamily.Paragraph, "P1", OdfStyleSource.Content, out _));
        Assert.IsFalse(run.Index.TryFind(OdfStyleFamily.Paragraph, "P1", OdfStyleSource.Styles, out _));
        Assert.IsFalse(run.Index.TryFindCommon(OdfStyleFamily.Paragraph, "P1", out _));
    }

    [TestMethod]
    public void CommonStyles_AreVisibleFromBothFiles_AndAnAutomaticStyleOfTheSameNameHidesThemInItsFileOnly()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles><style:style style:name=\"Body\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"14pt\"/></style:style></office:styles>");
        run.ReadContentPart(
            "<office:automatic-styles><style:style style:name=\"Body\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"20pt\"/></style:style></office:automatic-styles>");

        // Content sees its own automatic style first; the master pages' file sees the common one; a parent lookup always finds the common one.
        Assert.AreEqual("20pt", Property(Find(run.Index, OdfStyleFamily.Paragraph, "Body", OdfStyleSource.Content), OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size"));
        Assert.AreEqual("14pt", Property(Find(run.Index, OdfStyleFamily.Paragraph, "Body", OdfStyleSource.Styles), OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size"));
        Assert.IsTrue(run.Index.TryFindCommon(OdfStyleFamily.Paragraph, "Body", out OdfStyle? common));
        Assert.AreEqual(OdfStyleKind.Common, common.Kind);
        Assert.IsTrue(run.Index.TryFindAutomatic("paragraph", "Body", OdfStyleSource.Content, out OdfStyle? automatic));
        Assert.AreEqual(OdfStyleKind.Automatic, automatic.Kind);
        Assert.IsFalse(run.Index.TryFindAutomatic("paragraph", "Body", OdfStyleSource.Styles, out _));
        Assert.IsEmpty(run.Codes, "an automatic and a common style may share a name");
    }

    [TestMethod]
    public void Styles_OfDifferentFamilies_MayShareAName()
    {
        using var run = new Run();
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-weight=\"bold\"/></style:style>"
            + "<style:style style:name=\"T1\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"none\"/></style:style>"
            + "</office:automatic-styles>");

        Assert.AreEqual("bold", Property(Find(run.Index, OdfStyleFamily.Text, "T1", OdfStyleSource.Content), OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight"));
        Assert.AreEqual("none", Property(Find(run.Index, OdfStyleFamily.Graphic, "T1", OdfStyleSource.Content), OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill"));
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Names_AreComparedAsGiven_WithoutCaseFoldingOrNormalization()
    {
        using var run = new Run();
        run.ReadContentPart(
            "<office:automatic-styles><style:style style:name=\"gr1\" style:family=\"graphic\"/><style:style style:name=\"GR1\" style:family=\"graphic\"/></office:automatic-styles>");

        Assert.AreEqual(2, run.Index.Styles.Count);
        Assert.IsEmpty(run.Codes);
        Assert.IsTrue(run.Index.TryFind(OdfStyleFamily.Graphic, "GR1", OdfStyleSource.Content, out OdfStyle? upper));
        Assert.AreEqual("GR1", upper.Name);
        Assert.IsFalse(run.Index.TryFind(OdfStyleFamily.Graphic, "Gr1", OdfStyleSource.Content, out _));
    }

    // ---- Repeats and damaged input ----

    [TestMethod]
    public void RepeatedStyleName_KeepsTheFirstAndReportsPS2306WithTheLocation()
    {
        using var run = new Run(partPrefix: "Object 1/");
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"10pt\"/></style:style>\n"
            + "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"99pt\"/></style:style>"
            + "<style:style style:name=\"P1\" style:family=\"paragraph\"/>"
            + "</office:automatic-styles>");

        Assert.AreEqual("10pt", Property(Find(run.Index, OdfStyleFamily.Paragraph, "P1", OdfStyleSource.Content), OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size"));
        Assert.AreEqual(3, run.Index.Styles.Count, "every style stays listed");
        string[] codes = run.Codes;
        AssertItems(codes, "PS2306"); // once for the name, however often it repeats
        Diagnostic diagnostic = run.Sink.Diagnostics.Single();
        Assert.AreEqual("Object 1/content.xml", diagnostic.Location?.PartName);
        Assert.IsTrue(diagnostic.Location?.Line > 0);
    }

    [TestMethod]
    public void RepeatedDefaultStyle_KeepsTheFirstAndReportsPS2306()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:default-style style:family=\"paragraph\"><style:paragraph-properties fo:margin-left=\"1cm\"/></style:default-style>"
            + "<style:default-style style:family=\"paragraph\"><style:paragraph-properties fo:margin-left=\"9cm\"/></style:default-style>"
            + "</office:styles>");

        Assert.IsTrue(run.Index.TryFindDefault("paragraph", out OdfStyle? first));
        Assert.AreEqual("1cm", Property(first, OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "margin-left"));
        AssertItems(run.Codes, "PS2306");
        Assert.HasCount(1, run.Index.DefaultStyles);
    }

    [TestMethod]
    public void StyleWithoutFamilyOrName_IsReportedWithPS2308AndLeftOut()
    {
        using var run = new Run();
        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"nofamily\"/>"
            + "<style:style style:family=\"graphic\"/>"
            + "<style:style style:name=\"\" style:family=\"graphic\"/>"
            + "<style:default-style/>"
            + "<style:style style:name=\"ok\" style:family=\"graphic\"/>"
            + "</office:automatic-styles>");

        AssertItems(run.Index.Styles.Select(static s => s.Name).ToArray(), "ok");
        Assert.IsTrue(run.Codes.All(static c => c == "PS2308"));
        Assert.AreEqual(2, run.Codes.Length, "once for style:family and once for style:name, however often they repeat");
    }

    [TestMethod]
    public void EmptyParentName_IsIgnoredWithPS2308_TheStyleStaysIndexed()
    {
        using var run = new Run();
        run.ReadContentPart(
            "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\" style:parent-style-name=\"\"/></office:automatic-styles>");

        OdfStyle style = Find(run.Index, OdfStyleFamily.Paragraph, "P1", OdfStyleSource.Content);
        Assert.IsNull(style.ParentName);
        AssertItems(run.Codes, "PS2308");
    }

    [TestMethod]
    public void UnknownFamily_IsIndexedByItsWrittenName()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles><style:style style:name=\"F1\" style:family=\"x-future\"><style:text-properties fo:font-size=\"8pt\"/></style:style></office:styles>");

        Assert.IsTrue(run.Index.TryFind("x-future", "F1", OdfStyleSource.Styles, out OdfStyle? style));
        Assert.AreEqual(OdfStyleFamily.Unknown, style.Family);
        Assert.AreEqual("x-future", style.FamilyName);
        Assert.IsFalse(run.Index.TryFind(OdfStyleFamily.Unknown, "F1", OdfStyleSource.Styles, out _));
        Assert.IsEmpty(run.Codes);
    }

    // ---- What a style keeps ----

    [TestMethod]
    public void DisplayName_IsTheDisplayNameAttribute_OrTheDecodedName()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:style style:name=\"Heading_20_1\" style:family=\"paragraph\"/>"
            + "<style:style style:name=\"Title_5F_1_20_a\" style:family=\"paragraph\"/>"
            + "<style:style style:name=\"Outline_20_1\" style:display-name=\"Gliederung 1\" style:family=\"paragraph\"/>"
            + "<style:style style:name=\"Plain\" style:family=\"paragraph\"/>"
            + "</office:styles>");

        AssertItems(run.Index.Styles.Select(static s => s.DisplayName).ToArray(), "Heading 1", "Title_1 a", "Gliederung 1", "Plain");
        Assert.AreEqual("Heading_20_1", run.Index.Styles[0].Name, "the name stays as written");
    }

    [TestMethod]
    public void StyleAttributes_NextListMasterAndDataStyleNames_AreRead()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:style style:name=\"S\" style:family=\"paragraph\" style:next-style-name=\"S2\" style:list-style-name=\"L1\" "
            + "style:master-page-name=\"Default\" style:data-style-name=\"N10120\" style:percentage-data-style-name=\"N11\" style:class=\"text\"/>"
            + "</office:styles>");

        OdfStyle style = run.Index.Styles.Single();
        Assert.AreEqual("S2", style.NextName);
        Assert.AreEqual("L1", style.ListStyleName);
        Assert.AreEqual("Default", style.MasterPageName);
        Assert.AreEqual("N10120", style.DataStyleName);
        Assert.AreEqual("N11", style.PercentageDataStyleName);
        Assert.AreEqual("text", style.ClassName);
        Assert.IsNull(style.ParentName);
    }

    [TestMethod]
    public void PropertyElements_AreKeptByGroup_AndAPropertyIsLookedUpPerAttribute()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:style style:name=\"S\" style:family=\"paragraph\">"
            + "<style:paragraph-properties fo:margin-left=\"1cm\" fo:text-align=\"end\"/>"
            + "<style:text-properties fo:font-size=\"12pt\"/>"
            + "<style:text-properties fo:font-size=\"14pt\" fo:font-weight=\"bold\" style:font-name=\"Arial\"/>"
            + "</style:style>"
            + "</office:styles>");

        OdfStyle style = run.Index.Styles.Single();

        AssertItems(style.PropertySets.Select(static s => s.Group).ToArray(), OdfPropertyGroup.Paragraph, OdfPropertyGroup.Text, OdfPropertyGroup.Text);
        Assert.IsTrue(style.HasPropertySet(OdfPropertyGroup.Text));
        Assert.IsFalse(style.HasPropertySet(OdfPropertyGroup.Graphic));
        Assert.AreEqual("end", Property(style, OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "text-align"));
        // A property is the attribute, not the element: a second element of the group adds what the first lacks and the first wins where both have it.
        Assert.AreEqual("12pt", Property(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size"));
        Assert.AreEqual("bold", Property(style, OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight"));
        Assert.AreEqual("Arial", Property(style, OdfPropertyGroup.Text, OdfNamespace.Style, "font-name"));
        // The same attribute name in another group is another property.
        Assert.IsFalse(style.TryGetProperty(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "font-size", out _));
        // Lookup by namespace name works for attributes of namespaces the table lists too.
        Assert.IsTrue(style.TryGetProperty(OdfPropertyGroup.Text, Fo, "font-weight", out string byUri));
        Assert.AreEqual("bold", byUri);
    }

    [TestMethod]
    public void StructuredProperties_AreChildrenOfThePropertyElement()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:style style:name=\"S\" style:family=\"paragraph\">"
            + "<style:paragraph-properties fo:margin-left=\"1cm\">"
            + "<style:tab-stops><style:tab-stop style:position=\"2cm\"/><style:tab-stop style:position=\"4cm\" style:type=\"right\"/></style:tab-stops>"
            + "<style:background-image xlink:href=\"Pictures/1.png\"/>"
            + "</style:paragraph-properties>"
            + "</style:style>"
            + "</office:styles>");

        OdfStyle style = run.Index.Styles.Single();

        OdfStyleElement? stops = style.FindPropertyChild(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "tab-stops");
        Assert.IsNotNull(stops);
        AssertItems(stops.Children.Select(static c => c.GetAttribute(OdfNamespace.Style, "position")).ToArray(), "2cm", "4cm");
        Assert.AreEqual("right", stops.Children[1].GetAttribute(OdfNamespace.Style, "type"));
        Assert.AreEqual("Pictures/1.png", style.FindPropertyChild(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "background-image")?.GetAttribute(OdfNamespace.Xlink, "href"));
        Assert.IsNull(style.FindPropertyChild(OdfPropertyGroup.Text, OdfNamespace.Style, "tab-stops"));
    }

    [TestMethod]
    public void MapsAndForeignContentOfAStyle_AreKeptWithoutLoss()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<style:style style:name=\"S\" style:family=\"paragraph\" x:flag=\"on\" loext:note=\"n\">"
            + "<style:text-properties fo:font-size=\"12pt\" x:keep=\"1\" loext:opacity=\"50%\"/>"
            + "<style:map style:condition=\"list-level()=1\" style:apply-style-name=\"Heading_20_1\"/>"
            + "<style:map style:condition=\"list-level()=2\" style:apply-style-name=\"Heading_20_2\"/>"
            + "<x:extra x:k=\"v\">text</x:extra>"
            + "</style:style>"
            + "</office:styles>");

        OdfStyle style = run.Index.Styles.Single();

        Assert.AreEqual(2, style.Maps.Count);
        Assert.AreEqual("list-level()=1", style.Maps[0].GetAttribute(OdfNamespace.Style, "condition"));
        Assert.AreEqual("Heading_20_2", style.Maps[1].GetAttribute(OdfNamespace.Style, "apply-style-name"));
        Assert.AreEqual(1, style.OtherChildren.Count);
        Assert.AreEqual("extra", style.OtherChildren[0].LocalName);
        Assert.AreEqual("urn:vendor:x", style.OtherChildren[0].NamespaceUri);
        Assert.AreEqual(OdfNamespace.Unknown, style.OtherChildren[0].Namespace);
        Assert.AreEqual("text", style.OtherChildren[0].Text);
        Assert.AreEqual("v", style.OtherChildren[0].GetAttribute("urn:vendor:x", "k"));
        // Foreign and extension attributes are on the element, with their namespaces, in document order.
        Assert.AreEqual("on", style.Element.GetAttribute("urn:vendor:x", "flag"));
        Assert.AreEqual("n", style.Element.GetAttribute(OdfNamespace.Loext, "note"));
        Assert.AreEqual("1", style.PropertySets[0].Element.GetAttribute("urn:vendor:x", "keep"));
        Assert.AreEqual("50%", Property(style, OdfPropertyGroup.Text, OdfNamespace.Loext, "opacity"));
        AssertItems(style.Element.Attributes.Select(static a => a.LocalName).ToArray(), "name", "family", "flag", "note");
        Assert.IsTrue(style.Element.Attributes.All(static a => a.Value.Length > 0));
        Assert.IsEmpty(run.Codes);
    }

    // ---- Named elements of the containers ----

    [TestMethod]
    public void DataStyles_KeepTheirSeparatorsAndWhiteSpaceText()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<number:date-style style:name=\"N10120\" number:automatic-order=\"true\">"
            + "<number:day number:style=\"long\"/><number:text>.</number:text><number:month/><number:text> </number:text><number:year/>"
            + "</number:date-style>\n"
            + "<number:time-style style:name=\"N10121\">\n  <number:hours/>\n  <number:text>:</number:text>\n  <number:minutes/>\n</number:time-style>"
            + "</office:styles>");

        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Number, "N10120", OdfStyleSource.Content, out OdfStyleResource? date));
        Assert.AreEqual("date-style", date.Element.LocalName);
        AssertItems(date.Element.Children.Select(static c => c.LocalName).ToArray(), "day", "text", "month", "text", "year");
        Assert.AreEqual(".", date.Element.Children[1].Text);
        Assert.AreEqual(" ", date.Element.Children[3].Text, "a separator of spaces is text, not indentation");
        Assert.AreEqual("long", date.Element.Children[0].GetAttribute(OdfNamespace.Number, "style"));
        Assert.AreEqual(string.Empty, date.Element.Text);

        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Number, "time-style", "N10121", OdfStyleSource.Styles, out OdfStyleResource? time));
        Assert.AreEqual(3, time.Element.Children.Count);
        Assert.AreEqual(string.Empty, time.Element.Text, "indentation between children is not text");
        Assert.AreEqual(":", time.Element.Children[1].Text);
        Assert.IsFalse(run.Index.TryFindResource(OdfNamespace.Number, "date-style", "N10121", OdfStyleSource.Styles, out _));
    }

    [TestMethod]
    public void ListStyle_AutomaticOfTheFileWinsOverTheCommonOne()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles><text:list-style style:name=\"L1\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"-\"/></text:list-style></office:styles>");
        run.ReadContentPart(
            "<office:automatic-styles><text:list-style style:name=\"L1\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"o\"/></text:list-style></office:automatic-styles>");

        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Text, "list-style", "L1", OdfStyleSource.Content, out OdfStyleResource? fromContent));
        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Text, "list-style", "L1", OdfStyleSource.Styles, out OdfStyleResource? fromStyles));
        Assert.AreEqual("o", fromContent.Element.Children[0].GetAttribute(OdfNamespace.Text, "bullet-char"));
        Assert.AreEqual("-", fromStyles.Element.Children[0].GetAttribute(OdfNamespace.Text, "bullet-char"));
        Assert.AreEqual(OdfStyleKind.Automatic, fromContent.Kind);
        Assert.AreEqual(OdfStyleKind.Common, fromStyles.Kind);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void RepeatedResourceName_KeepsTheFirstAndReportsPS2306()
    {
        using var run = new Run();
        run.ReadStylesPart(
            "<office:styles>"
            + "<draw:marker draw:name=\"Arrow\" svg:viewBox=\"0 0 10 10\" svg:d=\"m0 0\"/>"
            + "<draw:marker draw:name=\"Arrow\" svg:viewBox=\"0 0 20 20\" svg:d=\"m1 1\"/>"
            + "<draw:stroke-dash draw:name=\"Arrow\" draw:style=\"rect\"/>"
            + "</office:styles>");

        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Draw, "marker", "Arrow", OdfStyleSource.Styles, out OdfStyleResource? marker));
        Assert.AreEqual("0 0 10 10", marker.Element.GetAttribute(OdfNamespace.Svg, "viewBox"));
        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Draw, "stroke-dash", "Arrow", OdfStyleSource.Styles, out _), "another element name is another name");
        Assert.AreEqual(3, run.Index.Resources.Count);
        AssertItems(run.Codes, "PS2306");
    }

    // ---- Foreign elements of a container ----

    [TestMethod]
    public void ForeignElementOfAContainer_BecomesAPartLevelPayload_WhenAPreservationTargetIsSet()
    {
        using var run = new Run();
        var node = new TestNode("deck");
        run.Index.SetPreservation(OdfStyleSource.Content, new OdfPreservationCapture(run.Scope, readExtensions: true, "content.xml"), node);

        run.ReadContentPart(
            "<office:automatic-styles>"
            + "<style:style style:name=\"P1\" style:family=\"paragraph\"/>"
            + "<x:note x:a=\"1\">kept</x:note>"
            + "<style:style style:name=\"P2\" style:family=\"paragraph\"/>"
            + "</office:automatic-styles>");

        PreservedPayload payload = node.Preserved.Single();
        Assert.AreEqual(PreservedFormat.Odf, payload.Format);
        Assert.AreEqual(PreservedKind.Element, payload.Kind);
        Assert.AreEqual(PreservedAnchor.PartLevel, payload.Anchor);
        Assert.AreEqual("urn:vendor:x", payload.NamespaceUri);
        Assert.AreEqual("note", payload.LocalName);
        Assert.AreEqual("<x:note x:a=\"1\" xmlns:x=\"urn:vendor:x\">kept</x:note>", payload.Text);
        AssertItems(run.Index.Styles.Select(static s => s.Name).ToArray(), "P1", "P2"); // the styles around the foreign element are read
        Assert.IsEmpty(run.Index.Resources);
        AssertItems(run.Codes, "PS2305");
    }

    [TestMethod]
    public void ForeignElementOfAContainer_IsKeptAsAnUnnamedResource_WithoutAPreservationTarget()
    {
        using var run = new Run();

        run.ReadStylesPart("<office:styles><x:note x:a=\"1\">kept</x:note></office:styles>");

        OdfStyleResource resource = run.Index.Resources.Single();
        Assert.AreEqual("note", resource.Element.LocalName);
        Assert.AreEqual(OdfNamespace.Unknown, resource.Element.Namespace);
        Assert.AreEqual("kept", resource.Element.Text);
        Assert.IsNull(resource.Name);
        Assert.IsEmpty(run.Codes);
    }

    // ---- Reading protocol ----

    [TestMethod]
    public void TryReadContainer_ReadsTheThreeContainers_AndLeavesTheReaderOnTheNextSibling()
    {
        using var run = new Run();
        using XmlReader reader = run.Open(
            "document-content",
            "<office:font-face-decls><style:font-face style:name=\"A\" svg:font-family=\"A\"/></office:font-face-decls>"
            + "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\"/></office:automatic-styles>"
            + "<office:styles/>"
            + "<office:body/>",
            "content.xml");
        Assert.AreEqual(XmlNodeType.Element, reader.MoveToContent());
        _ = reader.Read();

        Assert.IsTrue(run.Index.TryReadContainer(reader, OdfStyleSource.Content));
        Assert.AreEqual("automatic-styles", reader.LocalName, "behind the font faces, on the next sibling");
        Assert.IsTrue(run.Index.TryReadContainer(reader, OdfStyleSource.Content));
        Assert.AreEqual("styles", reader.LocalName);
        Assert.IsTrue(run.Index.TryReadContainer(reader, OdfStyleSource.Content), "an empty container is read too");
        Assert.AreEqual("body", reader.LocalName);
        Assert.IsFalse(run.Index.TryReadContainer(reader, OdfStyleSource.Content));
        Assert.AreEqual("body", reader.LocalName, "another element is not consumed");
        Assert.AreEqual(1, run.Index.Styles.Count);
        Assert.AreEqual(1, run.Index.FontFaces.Faces.Count);
    }

    [TestMethod]
    public void ReadAutomaticStyles_OnAnotherElement_Throws()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("document-content", "<office:body/>", "content.xml");
        _ = reader.Read();

        _ = Assert.ThrowsExactly<ArgumentException>(() => run.Index.ReadAutomaticStyles(reader, OdfStyleSource.Content));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Index.ReadStyles(null!, OdfStyleSource.Styles));
    }

    [TestMethod]
    public void ReadPart_WithAnInvalidSource_Throws()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("document-content", "<office:body/>", "content.xml");

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Index.ReadPart(reader, (OdfStyleSource)7));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Index.TryFind(OdfStyleFamily.Graphic, "a", (OdfStyleSource)7, out _));
    }

    // ---- Limits and cancellation ----

    [TestMethod]
    public void StyleTree_BeyondTheXmlDepthLimit_FailsWithPS0511_AndDoesNotRecurse()
    {
        using var run = new Run(ResourceLimits.Server with { MaxXmlDepth = 8 });
        string deep = string.Concat(Enumerable.Repeat("<x:a>", 20)) + string.Concat(Enumerable.Repeat("</x:a>", 20));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
            run.ReadStylesPart("<office:styles><style:style style:name=\"S\" style:family=\"paragraph\">" + deep + "</style:style></office:styles>"));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual("MaxXmlDepth", exception.LimitId.Name);
    }

    [TestMethod]
    public void DeepButWithinLimits_StyleTree_IsReadIteratively()
    {
        using var run = new Run(ResourceLimits.Server with { MaxXmlDepth = 1000 });
        const int Depth = 600;
        string deep = string.Concat(Enumerable.Repeat("<x:a>", Depth)) + "leaf" + string.Concat(Enumerable.Repeat("</x:a>", Depth));

        run.ReadStylesPart("<office:styles><style:style style:name=\"S\" style:family=\"paragraph\">" + deep + "</style:style></office:styles>");

        OdfStyleElement element = run.Index.Styles.Single().OtherChildren.Single();
        int levels = 1;
        while (element.Children.Count > 0)
        {
            element = element.Children[0];
            levels++;
        }

        Assert.AreEqual(Depth, levels);
        Assert.AreEqual("leaf", element.Text);
    }

    [TestMethod]
    public void ReadPart_WhenCancelled_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        using var run = new Run(cancellation: cancellation.Token);
        using XmlReader reader = run.Open(
            "document-content",
            "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\"/></office:automatic-styles>",
            "content.xml");
        cancellation.Cancel();

        _ = Assert.Throws<OperationCanceledException>(() => run.Index.ReadPart(reader, OdfStyleSource.Content));
    }

    [TestMethod]
    public void Namespaces_AreMatchedByUri_NotByPrefix()
    {
        using var run = new Run();
        const string Xml =
            "<o:document-styles xmlns:o=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:s=\"" + Style + "\" xmlns:d=\"" + Draw + "\" "
            + "xmlns:v=\"" + Svg + "\" o:version=\"1.3\">"
            + "<o:automatic-styles><s:style s:name=\"gr1\" s:family=\"graphic\"><s:graphic-properties v:stroke-color=\"#abcdef\" d:fill=\"none\"/></s:style></o:automatic-styles>"
            + "</o:document-styles>";
        using XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(Encoding.UTF8.GetBytes(Xml)), run.Scope, "styles.xml");

        run.Index.ReadPart(reader, OdfStyleSource.Styles);

        OdfStyle style = Find(run.Index, OdfStyleFamily.Graphic, "gr1", OdfStyleSource.Styles);
        Assert.AreEqual("#abcdef", Property(style, OdfPropertyGroup.Graphic, OdfNamespace.Svg, "stroke-color"));
        Assert.AreEqual("none", Property(style, OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill"));
    }
}
