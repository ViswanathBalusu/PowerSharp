// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Themes;

/// <summary>
/// Tests of the theme part writer (<see cref="ThemePartWriter"/>, T08.01.06, SR-THM-001 to SR-THM-009, SR-THM-020). The fixtures are the team-authored theme XML of
/// <see cref="ThemePartReaderTests"/>; a fixture that is read and written again must give the same XML after canonicalization, which removes the namespace
/// declarations (a preserved fragment may declare its prefixes itself) and compares names, attributes in order, and text. Expected values are written by hand from
/// ECMA-376 Part 1 sections 20.1.4 and 20.1.6 and spec 08 section 5.1: the schema order of the children, <c>xsd:byte</c> values signed (134 is -122), and the empty
/// <c>a:objectDefaults</c> and <c>a:extraClrSchemeLst</c> that PowerPoint writes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-THM-001")]
[Requirement("SR-THM-002")]
[Requirement("SR-THM-003")]
[Requirement("SR-THM-004")]
[Requirement("SR-THM-005")]
[Requirement("SR-THM-006")]
[Requirement("SR-THM-007")]
[Requirement("SR-THM-008")]
[Requirement("SR-THM-009")]
public sealed class ThemePartWriterTests
{
    private const string PartName = "/ppt/theme/theme1.xml";
    private const string A = ThemePartReaderTests.A;
    private const string R = ThemePartReaderTests.R;
    private const string X = ThemePartReaderTests.X;
    private const string Mc = ThemePartReaderTests.Mc;
    private const string Thm15 = ThemePartReaderTests.Thm15;

    private static readonly string[] s_themeChildren = ["themeElements", "objectDefaults", "extraClrSchemeLst"];
    private static readonly string[] s_elementsChildren = ["clrScheme", "fontScheme", "fmtScheme"];
    private static readonly string[] s_slotNames = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];
    private static readonly string[] s_listNames = ["fillStyleLst", "lnStyleLst", "effectStyleLst", "bgFillStyleLst"];
    private static readonly string[] s_fontChildren = ["latin", "ea", "cs"];
    private static readonly string[] s_variantChildren = ["extraClrScheme", "futureVariant"];
    private static readonly string[] s_overrideChildren = ["clrScheme"];
    private static readonly string[] s_accent3Children = ["srgbClr", "prstClr"];
    private static readonly string[] s_latinAttributes = ["typeface=Heading", "panose=020B0604020202020204", "pitchFamily=34", "charset=0"];
    private static readonly string[] s_futureVariantOnly = ["futureVariant"];
    private static readonly string[] s_majorAfterRemoval = ["latin", "ea", "cs", "font", "font", "futureFont", "extLst"];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static (Theme Theme, RecordingDiagnosticsSink Sink) Read(string xml)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        Theme? theme = ThemePartReader.Read(context, reader);
        Assert.IsNotNull(theme);
        return (theme, sink);
    }

    private static ThemeOverride ReadOverride(string xml)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/theme/themeOverride1.xml", ownsStream: true);
        ThemeOverride? result = ThemePartReader.ReadOverride(context, reader);
        Assert.IsNotNull(result);
        return result;
    }

    private static string Write(Theme theme, Func<string, string?>? relationshipIds = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            ThemePartWriter.Write(writer, new PreservedXmlEmitter(scope), theme, relationshipIds);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string WriteOverride(ThemeOverride themeOverride)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, "/ppt/theme/themeOverride1.xml"))
        {
            ThemePartWriter.WriteOverride(writer, new PreservedXmlEmitter(scope), themeOverride);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The canonical form: the infoset without namespace declarations, with the attributes of each element sorted by namespace and local name as in Canonical XML
    // (attribute order carries no meaning; the reader takes the attributes of the root in an ignorable namespace before the others), and the elements and text in order.
    private static XElement Canonical(string xml)
    {
        XElement root = XDocument.Parse(xml).Root!;
        foreach (XElement element in root.DescendantsAndSelf())
        {
            XAttribute[] sorted = element.Attributes()
                .Where(static attribute => !attribute.IsNamespaceDeclaration)
                .OrderBy(static attribute => attribute.Name.NamespaceName, StringComparer.Ordinal)
                .ThenBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal)
                .Select(static attribute => new XAttribute(attribute.Name, attribute.Value))
                .ToArray();
            element.ReplaceAttributes(sorted);
        }

        return root;
    }

    private static void AssertSameXml(string expected, string actual)
    {
        XElement expectedRoot = Canonical(expected);
        XElement actualRoot = Canonical(actual);
        Assert.IsTrue(XNode.DeepEquals(expectedRoot, actualRoot), FirstDifference(expectedRoot, actualRoot) + "\nActual:\n" + actual);
    }

    // The first element, in document order, whose name, attributes or children differ: for the message of a failed comparison.
    private static string FirstDifference(XElement expected, XElement actual)
    {
        XElement[] left = expected.DescendantsAndSelf().ToArray();
        XElement[] right = actual.DescendantsAndSelf().ToArray();
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            string expectedTag = Describe(left[i]);
            string actualTag = Describe(right[i]);
            if (expectedTag != actualTag)
            {
                return "First difference at element " + i + ": expected " + expectedTag + ", actual " + actualTag;
            }
        }

        return "The documents have " + left.Length + " and " + right.Length + " elements.";
    }

    private static string Describe(XElement element)
    {
        return element.Name + "[" + string.Join(" ", element.Attributes().Select(static a => a.Name + "=" + a.Value)) + "](" + string.Join(",", element.Elements().Select(static e => e.Name.LocalName)) + ")";
    }

    // Reads and writes the fixture, checks the canonical form, and checks that a second read and write gives the same bytes.
    private static string RoundTrip(string xml, string? expected = null)
    {
        string written = Write(Read(xml).Theme);
        AssertSameXml(expected ?? xml, written);
        Assert.AreEqual(written, Write(Read(written).Theme));
        return written;
    }

    private static string[] ChildNames(XElement element)
    {
        return element.Elements().Select(static e => e.Name.LocalName).ToArray();
    }

    private static XElement Child(XElement element, string localName)
    {
        XElement? child = element.Element(XName.Get(localName, A));
        Assert.IsNotNull(child, localName);
        return child;
    }

    // ---- round trips of the reader fixtures --------------------------------------------------------------------------------------------

    // Every element of a theme that has no node of its own (T21.23.03).
    [TestMethod]
    [DataRow("themeElements")]
    [DataRow("dk1")]
    [DataRow("folHlink")]
    [DataRow("latin")]
    [DataRow("ea")]
    [DataRow("cs")]
    [DataRow("font")]
    [DataRow("fillStyleLst")]
    [DataRow("lnStyleLst")]
    [DataRow("effectStyleLst")]
    [DataRow("bgFillStyleLst")]
    [DataRow("extraClrSchemeLst")]
    [DataRow("custClr")]
    public void Write_UnknownContentOfAnElementWithoutANode_IsWrittenBackIntoIt(string localName)
    {
        const string X = "urn:example:theme-content";
        XElement root = XDocument.Parse(ThemePartReaderTests.FullTheme).Root!;
        XElement[] elements = [.. root.Descendants(XName.Get(localName, A)).Where(static element => !element.Ancestors().Any(static parent => parent.Name.LocalName is "extLst" or "objectDefaults" or "ln"))];
        Assert.IsNotEmpty(elements);
        for (int i = 0; i < elements.Length; i++)
        {
            elements[i].SetAttributeValue(XName.Get("mark", X), i);
            if (localName is "latin" or "ea" or "cs" or "font")
            {
                elements[i].Add(new XElement(XName.Get("child", X), new XAttribute("n", i)));
            }
        }

        _ = RoundTrip(root.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    [TestMethod]
    public void Write_CustomColorsAfterOneWithoutAColor_KeepTheirOwnContent()
    {
        const string Kept = "<a:custClr name=\"B\" x:mark=\"2\"><a:srgbClr val=\"010203\"/></a:custClr>";
        const string Lists = "<a:objectDefaults/><a:extraClrSchemeLst/>";

        _ = RoundTrip(
            ThemePartReaderTests.MinimalTheme(after: Lists + "<a:custClrLst><a:custClr name=\"A\" x:mark=\"1\"/>" + Kept + "</a:custClrLst>"),
            ThemePartReaderTests.MinimalTheme(after: Lists + "<a:custClrLst>" + Kept + "</a:custClrLst>"));
    }

    [TestMethod]
    public void Write_FullTheme_RoundTripsAfterCanonicalization()
    {
        // Every element of section 5.1 with unknown attributes, unknown children of a:theme and a:themeElements, an unknown entry in a style list, the extension lists of the
        // schemes, the defaults and a:themeElements, a variant with its color map, custom colors and the theme family behind another extension.
        (_, RecordingDiagnosticsSink sink) = Read(ThemePartReaderTests.FullTheme);
        sink.AssertNone();
        _ = RoundTrip(ThemePartReaderTests.FullTheme);
    }

    [TestMethod]
    public void Write_SecondColorChoiceInSlot_GoesBackInsideTheSlot()
    {
        string slots = ThemePartReaderTests.TeamSlots.Replace(
            "<a:accent3><a:srgbClr val=\"654321\"/></a:accent3>",
            "<a:accent3><a:srgbClr val=\"654321\"/><a:prstClr val=\"red\"/></a:accent3>",
            StringComparison.Ordinal);
        string xml = ThemePartReaderTests.MinimalTheme(colors: slots, after: "<a:objectDefaults/><a:extraClrSchemeLst/>");
        string written = RoundTrip(xml);
        XElement accent3 = Canonical(written).Descendants(XName.Get("accent3", A)).Single();
        CollectionAssert.AreEqual(s_accent3Children, ChildNames(accent3));
    }

    [TestMethod]
    public void Write_SecondColorScheme_StaysBehindTheFirst()
    {
        string xml = "<a:theme" + ThemePartReaderTests.Roots + " name=\"T\"><a:themeElements><a:clrScheme name=\"C\">" + ThemePartReaderTests.TeamSlots + "</a:clrScheme>"
            + "<a:clrScheme name=\"Second\">" + ThemePartReaderTests.DarkSlots + "</a:clrScheme>" + ThemePartReaderTests.FontScheme + ThemePartReaderTests.FormatScheme
            + "</a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>";
        _ = RoundTrip(xml);
    }

    [TestMethod]
    public void Write_ShortStyleLists_AreWrittenAsRead()
    {
        // A fill list of one entry and no background list: the lists are kept as read (FR-THM-061), and the missing list is written empty, as the schema requires it.
        string formats = "<a:fmtScheme name=\"F\"><a:fillStyleLst><a:noFill/></a:fillStyleLst><a:lnStyleLst><a:ln/><a:ln/><a:ln/></a:lnStyleLst>"
            + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
            + "</a:fmtScheme>";
        string expectedFormats = formats.Replace("</a:fmtScheme>", "<a:bgFillStyleLst/></a:fmtScheme>", StringComparison.Ordinal);
        string after = "<a:objectDefaults/><a:extraClrSchemeLst/>";
        _ = RoundTrip(ThemePartReaderTests.MinimalTheme(formats: formats, after: after), ThemePartReaderTests.MinimalTheme(formats: expectedFormats, after: after));
    }

    [TestMethod]
    public void Write_MinimalTheme_AddsEmptyObjectDefaultsAndExtraColorSchemeList()
    {
        // The fixture has neither element; PowerPoint writes both, empty (SR-THM-001), and no a:custClrLst or a:extLst.
        string xml = ThemePartReaderTests.MinimalTheme();
        string written = RoundTrip(xml, ThemePartReaderTests.MinimalTheme(after: "<a:objectDefaults/><a:extraClrSchemeLst/>"));
        XElement root = Canonical(written);
        CollectionAssert.AreEqual(s_themeChildren, ChildNames(root));
        Assert.IsFalse(Child(root, "objectDefaults").HasElements);
        Assert.IsFalse(Child(root, "extraClrSchemeLst").HasElements);
    }

    // ---- what the writer writes for a model -------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_NewTheme_WritesEveryElementInSchemaOrder()
    {
        string written = Write(new Theme());
        XElement root = XDocument.Parse(written).Root!;
        Assert.AreEqual(XName.Get("theme", A), root.Name);
        Assert.AreEqual(string.Empty, root.Attribute("name")!.Value);
        CollectionAssert.AreEqual(s_themeChildren, ChildNames(root));
        XElement elements = Child(root, "themeElements");
        CollectionAssert.AreEqual(s_elementsChildren, ChildNames(elements));
        CollectionAssert.AreEqual(s_slotNames, ChildNames(Child(elements, "clrScheme")));
        Assert.IsTrue(Child(elements, "clrScheme").Elements().All(static slot => slot.Elements().Count() == 1));
        XElement major = Child(Child(elements, "fontScheme"), "majorFont");
        CollectionAssert.AreEqual(s_fontChildren, ChildNames(major));
        XElement formats = Child(elements, "fmtScheme");
        CollectionAssert.AreEqual(s_listNames, ChildNames(formats));
        Assert.IsTrue(formats.Elements().All(static list => list.Elements().Count() == 3));

        // Only the DrawingML namespace is declared on the root, as PowerPoint writes it.
        CollectionAssert.AreEqual(new[] { A }, root.Attributes().Where(static a => a.IsNamespaceDeclaration).Select(static a => a.Value).ToArray());

        // The part reads back without a repair, with the colors and fonts of the model.
        (Theme read, RecordingDiagnosticsSink sink) = Read(written);
        sink.AssertNone();
        var expected = new Theme();
        for (int slot = 0; slot < 12; slot++)
        {
            Assert.AreEqual(expected.Colors[(ThemeColorSlot)slot], read.Colors[(ThemeColorSlot)slot], s_slotNames[slot]);
        }

        Assert.AreEqual(expected.Fonts.Major.Latin, read.Fonts.Major.Latin);
        Assert.AreEqual(expected.Fonts.Minor.Latin, read.Fonts.Minor.Latin);
    }

    [TestMethod]
    public void Write_FontHints_AreWrittenAsSignedBytes()
    {
        var theme = new Theme();
        theme.Fonts.Major.Latin = new ThemeFont("Heading", "020B0604020202020204", 34, 0);
        theme.Fonts.Minor.EastAsian = new ThemeFont("Body EA", null, null, 134);
        theme.Fonts.Minor.ComplexScript = new ThemeFont("Body CS", null, 255, 178);
        theme.Fonts.Minor.SetScriptFont("Jpan", "Body JP");
        XElement fonts = Child(Child(XDocument.Parse(Write(theme)).Root!, "themeElements"), "fontScheme");

        XElement latin = Child(Child(fonts, "majorFont"), "latin");
        CollectionAssert.AreEqual(
            s_latinAttributes,
            latin.Attributes().Select(static a => a.Name.LocalName + "=" + a.Value).ToArray());

        // 134 is 0x86, whose xsd:byte is -122; 178 is -78 and 255 is -1.
        XElement minor = Child(fonts, "minorFont");
        Assert.AreEqual("-122", Child(minor, "ea").Attribute("charset")!.Value);
        Assert.IsNull(Child(minor, "ea").Attribute("pitchFamily"));
        Assert.AreEqual("-1", Child(minor, "cs").Attribute("pitchFamily")!.Value);
        Assert.AreEqual("-78", Child(minor, "cs").Attribute("charset")!.Value);
        XElement script = Child(minor, "font");
        Assert.AreEqual("Jpan", script.Attribute("script")!.Value);
        Assert.AreEqual("Body JP", script.Attribute("typeface")!.Value);
    }

    [TestMethod]
    public void Write_ThemeFamily_IsWrittenInTheExtensionList()
    {
        var theme = new Theme { Name = "Family Theme" };
        theme.Family = new ThemeFamily("Team Family", new Guid("8f1c2a3b-4d5e-4f60-8a1b-2c3d4e5f6a7b"), new Guid("0a1b2c3d-4e5f-4061-8273-94a5b6c7d8e9"));
        XElement root = XDocument.Parse(Write(theme)).Root!;
        Assert.AreEqual("extLst", root.Elements().Last().Name.LocalName);
        XElement ext = Child(Child(root, "extLst"), "ext");
        Assert.AreEqual(ThemePartReaderTests.FamilyUri, ext.Attribute("uri")!.Value);
        XElement family = ext.Element(XName.Get("themeFamily", Thm15))!;
        Assert.AreEqual("{8F1C2A3B-4D5E-4F60-8A1B-2C3D4E5F6A7B}", family.Attribute("id")!.Value);
        Assert.AreEqual("{0A1B2C3D-4E5F-4061-8273-94A5B6C7D8E9}", family.Attribute("vid")!.Value);
    }

    [TestMethod]
    public void Write_CustomColorsOfAModel_AreWrittenWithTheirNames()
    {
        var theme = new Theme();
        theme.CustomColors.Add(new CustomColor("Brand", ColorSpec.FromHex("B22222")));
        theme.CustomColors.Add(new CustomColor(null, ColorSpec.FromHex("010203")));
        XElement list = Child(XDocument.Parse(Write(theme)).Root!, "custClrLst");
        XElement[] colors = list.Elements().ToArray();
        Assert.HasCount(2, colors);
        Assert.AreEqual("Brand", colors[0].Attribute("name")!.Value);
        Assert.AreEqual("B22222", Child(colors[0], "srgbClr").Attribute("val")!.Value);
        Assert.IsNull(colors[1].Attribute("name"));
        Assert.AreEqual("010203", Child(colors[1], "srgbClr").Attribute("val")!.Value);
    }

    [TestMethod]
    public void Write_RemovedVariant_KeepsTheContentThatFollowedIt()
    {
        // a:futureVariant followed the only variant (slot 1000), so it sits at slot 1001; with the variant removed it is still written in the list.
        string variant = "<a:extraClrScheme><a:clrScheme name=\"V\">" + ThemePartReaderTests.DarkSlots + "</a:clrScheme></a:extraClrScheme>";
        string xml = ThemePartReaderTests.MinimalTheme(after: "<a:objectDefaults/><a:extraClrSchemeLst>" + variant + "<a:futureVariant/></a:extraClrSchemeLst>");
        (Theme theme, _) = Read(xml);
        XElement before = Child(XDocument.Parse(Write(theme)).Root!, "extraClrSchemeLst");
        CollectionAssert.AreEqual(s_variantChildren, ChildNames(before));

        Assert.IsTrue(theme.ExtraColorSchemes.Remove(theme.ExtraColorSchemes.Single()));
        XElement after = Child(XDocument.Parse(Write(theme)).Root!, "extraClrSchemeLst");
        CollectionAssert.AreEqual(s_futureVariantOnly, ChildNames(after));
    }

    [TestMethod]
    public void Write_RemovedScriptFont_KeepsTheExtensionListAndWhatFollowedTheFonts()
    {
        string fonts = ThemePartReaderTests.FontScheme.Replace(
            "<a:font script=\"Uigh\" typeface=\"Heading UG\"/>",
            "<a:font script=\"Uigh\" typeface=\"Heading UG\"/><a:futureFont/>",
            StringComparison.Ordinal);
        (Theme theme, _) = Read(ThemePartReaderTests.MinimalTheme(fonts: fonts));
        Assert.IsTrue(theme.Fonts.Major.RemoveScriptFont("Uigh"));
        XElement major = Child(Child(Child(XDocument.Parse(Write(theme)).Root!, "themeElements"), "fontScheme"), "majorFont");
        CollectionAssert.AreEqual(s_majorAfterRemoval, ChildNames(major));
    }

    // ---- relationships inside style entries -------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_RelationshipMap_RewritesTheImageOfABackgroundFillWithoutChangingTheModel()
    {
        (Theme theme, _) = Read(ThemePartReaderTests.FullTheme);
        string written = Write(theme, id => id == "rId1" ? "rId7" : null);
        XElement blip = Canonical(written).Descendants(XName.Get("blip", A)).Single();
        Assert.AreEqual("rId7", blip.Attribute(XName.Get("embed", R))!.Value);

        // The model keeps the identifier as read, and a write without a map writes it.
        PreservedPayload entry = theme.Formats.Entries(FormatStyleList.BackgroundFill)[2];
        Assert.AreEqual("rId1", entry.GetRelationshipId(entry.RelationshipReferences[0]));
        Assert.AreEqual("rId1", Canonical(Write(theme)).Descendants(XName.Get("blip", A)).Single().Attribute(XName.Get("embed", R))!.Value);

        // The root declares r for the entry.
        Assert.AreEqual(R, XDocument.Parse(written).Root!.GetNamespaceOfPrefix("r")?.NamespaceName);
    }

    // ---- theme override parts (SR-THM-020) --------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-THM-020")]
    public void WriteOverride_AllComponents_RoundTripsAfterCanonicalization()
    {
        string xml = "<a:themeOverride xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\" xmlns:mc=\"" + Mc + "\" mc:Ignorable=\"x\">"
            + "<a:clrScheme name=\"O\">" + ThemePartReaderTests.TeamSlots + "</a:clrScheme>" + ThemePartReaderTests.FontScheme + ThemePartReaderTests.FormatScheme
            + "<a:futureOverride/></a:themeOverride>";
        string written = WriteOverride(ReadOverride(xml));
        AssertSameXml(xml, written);
        Assert.AreEqual(written, WriteOverride(ReadOverride(written)));
    }

    [TestMethod]
    [Requirement("SR-THM-020")]
    public void WriteOverride_ColorsOnly_WritesOnlyTheColorScheme()
    {
        var themeOverride = new ThemeOverride { Colors = new ColorScheme { Name = "O" } };
        XElement root = XDocument.Parse(WriteOverride(themeOverride)).Root!;
        Assert.AreEqual(XName.Get("themeOverride", A), root.Name);
        CollectionAssert.AreEqual(s_overrideChildren, ChildNames(root));
        Assert.AreEqual("O", Child(root, "clrScheme").Attribute("name")!.Value);
    }
}
