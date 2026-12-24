// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Styles;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="AutomaticStyleTable"/> (T23.16.02, FR-ODP-371, spec 23 section 6.8): effective properties minus the context are compared in a
/// normal form and deduplicated into automatic styles with family-prefixed names that follow the order of the first request, and the name a loaded
/// element had is reused when its content did not change. The expected names are the prefixes of the specification; the expected XML is parsed with
/// the framework.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-371")]
public sealed class AutomaticStyleTableTests
{
    private const string StyleNs = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string FoNs = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private const string TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    private static readonly string[] s_prefixes = ["gr", "pr", "P", "T", "L", "dp", "ta", "co", "ro", "ce", "ch"];
    private static readonly string[] s_requested = ["gr1", "gr2", "gr3", "gr2"];
    private static readonly string[] s_written = ["gr1", "gr2", "gr3"];
    private static readonly string[] s_familyOrder = ["gr1", "gr2", "P1"];
    private static readonly string[] s_propertyElements = ["graphic-properties", "paragraph-properties", "text-properties"];

    private static AutomaticStyleProperty FillColor(string value)
    {
        return new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color", value, OdfValueKind.Color);
    }

    private static AutomaticStyleProperty PaddingLeft(string value)
    {
        return new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Fo, "padding-left", value, OdfValueKind.Length);
    }

    private static AutomaticStyleProperty FontWeight(string value)
    {
        return new AutomaticStyleProperty(OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight", value);
    }

    private static AutomaticStyleProperty TextAlign(string value)
    {
        return new AutomaticStyleProperty(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "text-align", value);
    }

    private static AutomaticStyleSpec Spec(params AutomaticStyleProperty[] properties)
    {
        return new AutomaticStyleSpec(properties: properties);
    }

    private static XElement WriteTable(AutomaticStyleTable table)
    {
        var builder = new StringBuilder();
        using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            xml.WriteStartElement("office", "automatic-styles", OfficeNs);
            table.Write(xml);
            xml.WriteEndElement();
        }

        return XElement.Parse(builder.ToString());
    }

    [TestMethod]
    public void GetName_ContentThatSaysTheSameShareOneStyle()
    {
        var table = new AutomaticStyleTable();

        string? first = table.GetName(AutomaticStyleFamily.Graphic, Spec(PaddingLeft("1cm"), FillColor("#FF0000")));
        string? sameInOtherUnits = table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#ff0000"), PaddingLeft("10mm")));
        string? other = table.GetName(AutomaticStyleFamily.Graphic, Spec(PaddingLeft("2cm"), FillColor("#ff0000")));

        Assert.AreEqual("gr1", first);
        Assert.AreEqual("gr1", sameInOtherUnits);
        Assert.AreEqual("gr2", other);
        Assert.AreEqual(2, table.Count);
    }

    [TestMethod]
    public void GetName_TextValuesAreComparedAsWritten()
    {
        var table = new AutomaticStyleTable();

        Assert.AreEqual("T1", table.GetName(AutomaticStyleFamily.Text, Spec(FontWeight("bold"))));
        Assert.AreEqual("T2", table.GetName(AutomaticStyleFamily.Text, Spec(FontWeight("Bold"))));
        Assert.AreEqual("T1", table.GetName(AutomaticStyleFamily.Text, Spec(FontWeight("bold"))));
    }

    [TestMethod]
    public void GetName_TheOrderOfThePropertiesDoesNotMatter()
    {
        var table = new AutomaticStyleTable();

        string? first = table.GetName(AutomaticStyleFamily.Paragraph, Spec(TextAlign("center"), FontWeight("bold"), PaddingLeft("0.5cm")));
        string? second = table.GetName(AutomaticStyleFamily.Paragraph, Spec(PaddingLeft("0.5cm"), FontWeight("bold"), TextAlign("center")));

        Assert.AreEqual("P1", first);
        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void GetName_TheSameContentInAnotherFamilyIsAnotherStyle()
    {
        var table = new AutomaticStyleTable();
        AutomaticStyleSpec spec = Spec(FillColor("#00ff00"));

        Assert.AreEqual("gr1", table.GetName(AutomaticStyleFamily.Graphic, spec));
        Assert.AreEqual("pr1", table.GetName(AutomaticStyleFamily.Presentation, spec));
        Assert.AreEqual(2, table.Count);
    }

    [TestMethod]
    public void GetName_EveryFamilyHasItsOwnPrefixAndCounter()
    {
        var table = new AutomaticStyleTable();
        string[] expected = s_prefixes;
        AutomaticStyleFamily[] families = Enum.GetValues<AutomaticStyleFamily>();

        Assert.AreEqual(expected.Length, families.Length);
        for (int round = 1; round <= 2; round++)
        {
            for (int i = 0; i < families.Length; i++)
            {
                string? name = table.GetName(families[i], Spec(FillColor("#0000" + (round * 16 + i).ToString("x2", CultureInfo.InvariantCulture))));
                Assert.AreEqual(expected[i] + round.ToString(CultureInfo.InvariantCulture), name);
            }
        }
    }

    [TestMethod]
    public void GetName_NumbersFollowTheOrderOfTheFirstRequest()
    {
        var table = new AutomaticStyleTable();

        string?[] names =
        [
            table.GetName(AutomaticStyleFamily.Graphic, Spec(PaddingLeft("3cm"))),
            table.GetName(AutomaticStyleFamily.Graphic, Spec(PaddingLeft("1cm"))),
            table.GetName(AutomaticStyleFamily.Graphic, Spec(PaddingLeft("2cm"))),
            table.GetName(AutomaticStyleFamily.Graphic, Spec(PaddingLeft("1cm"))),
        ];

        CollectionAssert.AreEqual(s_requested, names);
        CollectionAssert.AreEqual(s_written, table.Entries.Select(static e => e.Name).ToArray());
    }

    [TestMethod]
    public void GetName_ContentThatSaysNothingNeedsNoStyle()
    {
        var table = new AutomaticStyleTable();

        Assert.IsNull(table.GetName(AutomaticStyleFamily.Graphic, new AutomaticStyleSpec()));
        Assert.AreEqual(0, table.Count);
        Assert.IsNotNull(table.GetName(AutomaticStyleFamily.Graphic, new AutomaticStyleSpec(parentName: "Default")));
    }

    [TestMethod]
    public void GetName_ThePrefixOfTheTableComesFirst()
    {
        var table = new AutomaticStyleTable("M");

        Assert.AreEqual("Mgr1", table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#010203"))));
        Assert.AreEqual("MP1", table.GetName(AutomaticStyleFamily.Paragraph, Spec(TextAlign("end"))));
    }

    [TestMethod]
    public void GetName_ReservedNamesAreNeverGenerated()
    {
        var table = new AutomaticStyleTable();
        table.Reserve(AutomaticStyleFamily.Graphic, "gr1");
        table.Reserve(AutomaticStyleFamily.Graphic, "gr3");

        Assert.AreEqual("gr2", table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#111111"))));
        Assert.AreEqual("gr4", table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#222222"))));
    }

    [TestMethod]
    public void GetName_ReusesThePreservedNameWhenTheContentDidNotChange()
    {
        var table = new AutomaticStyleTable();
        table.Reserve(AutomaticStyleFamily.Graphic, "gr7");
        var preserved = new PreservedAutomaticStyle("gr7", Spec(FillColor("#FF0000"), PaddingLeft("1cm")));

        string? reused = table.GetName(AutomaticStyleFamily.Graphic, Spec(PaddingLeft("10mm"), FillColor("#ff0000")), preserved);
        string? generated = table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#00ff00")));

        Assert.AreEqual("gr7", reused);
        Assert.AreEqual("gr1", generated);
    }

    [TestMethod]
    public void GetName_ChangedContentGetsAGeneratedName()
    {
        var table = new AutomaticStyleTable();
        var preserved = new PreservedAutomaticStyle("gr7", Spec(FillColor("#ff0000")));

        Assert.AreEqual("gr1", table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#ff0001")), preserved));
    }

    [TestMethod]
    public void GetName_AnotherElementWithTheSameContentSharesTheReusedName()
    {
        var table = new AutomaticStyleTable();
        var preserved = new PreservedAutomaticStyle("gr7", Spec(FillColor("#ff0000")));

        Assert.AreEqual("gr7", table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#ff0000")), preserved));
        Assert.AreEqual("gr7", table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#FF0000"))));
        Assert.AreEqual(1, table.Count);
    }

    [TestMethod]
    public void GetName_APreservedNameThatAnotherStyleTookIsNotUsedTwice()
    {
        var table = new AutomaticStyleTable();
        var firstKept = new PreservedAutomaticStyle("gr7", Spec(FillColor("#ff0000")));
        var secondKept = new PreservedAutomaticStyle("gr7", Spec(FillColor("#00ff00")));

        Assert.AreEqual("gr7", table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#ff0000")), firstKept));
        Assert.AreEqual("gr1", table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#00ff00")), secondKept));
    }

    [TestMethod]
    public void GetName_APreservedNameIsOnlyKeptInItsOwnFamily()
    {
        var table = new AutomaticStyleTable();
        var preserved = new PreservedAutomaticStyle("gr7", Spec(FillColor("#ff0000")));

        Assert.AreEqual("pr7", table.GetName(AutomaticStyleFamily.Presentation, Spec(FillColor("#ff0000")), new PreservedAutomaticStyle("pr7", preserved.Spec)));
        Assert.IsTrue(table.TryGet(AutomaticStyleFamily.Presentation, "pr7", out AutomaticStyleEntry entry));
        Assert.AreEqual(AutomaticStyleFamily.Presentation, entry.Family);
        Assert.IsFalse(table.TryGet(AutomaticStyleFamily.Graphic, "pr7", out _));
    }

    [TestMethod]
    public void Spec_ARepeatedPropertyIsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(static () => _ = Spec(FillColor("#ff0000"), FillColor("#00ff00")));
    }

    [TestMethod]
    public void Spec_ANameOutsideTheTableIsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(static () => _ = Spec(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Unknown, "x", "1")));
        Assert.ThrowsExactly<ArgumentException>(static () => _ = Spec(new AutomaticStyleProperty(OdfPropertyGroup.None, OdfNamespace.Draw, "fill", "solid")));
    }

    [TestMethod]
    public void Write_WritesTheStylesInTheOrderOfTheFamiliesAndTheirNumbers()
    {
        var table = new AutomaticStyleTable();
        _ = table.GetName(AutomaticStyleFamily.Paragraph, Spec(TextAlign("center")));
        _ = table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#ff0000")));
        _ = table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#0000ff")));

        XElement root = WriteTable(table);

        XNamespace style = StyleNs;
        CollectionAssert.AreEqual(
            s_familyOrder,
            root.Elements(style + "style").Select(static e => (string)e.Attribute(XName.Get("name", StyleNs))!).ToArray());
        Assert.AreEqual("graphic", (string?)root.Elements().First().Attribute(XName.Get("family", StyleNs)));
        Assert.AreEqual("paragraph", (string?)root.Elements().Last().Attribute(XName.Get("family", StyleNs)));
    }

    [TestMethod]
    public void Write_WritesTheParentAndThePropertyElementsInTheOrderOfTheFamily()
    {
        var table = new AutomaticStyleTable();
        _ = table.GetName(
            AutomaticStyleFamily.Paragraph,
            new AutomaticStyleSpec(
                "Standard",
                [FontWeight("bold"), TextAlign("center"), PaddingLeft("1cm")],
                [new AutomaticStyleAttribute(OdfNamespace.Style, "master-page-name", "Layout1")]));

        XElement style = WriteTable(table).Elements().Single();

        Assert.AreEqual("Standard", (string?)style.Attribute(XName.Get("parent-style-name", StyleNs)));
        Assert.AreEqual("Layout1", (string?)style.Attribute(XName.Get("master-page-name", StyleNs)));
        CollectionAssert.AreEqual(
            s_propertyElements,
            style.Elements().Select(static e => e.Name.LocalName).ToArray());
        XElement graphic = style.Element(XName.Get("graphic-properties", StyleNs))!;
        Assert.AreEqual("1cm", (string?)graphic.Attribute(XName.Get("padding-left", FoNs)));
        Assert.AreEqual("center", (string?)style.Element(XName.Get("paragraph-properties", StyleNs))!.Attribute(XName.Get("text-align", FoNs)));
        Assert.AreEqual("bold", (string?)style.Element(XName.Get("text-properties", StyleNs))!.Attribute(XName.Get("font-weight", FoNs)));
    }

    [TestMethod]
    public void Write_AListStyleIsATextListStyleWithItsLevels()
    {
        using var run = new StyleEmissionRun();
        run.ReadContentPart(
            "<office:automatic-styles><text:list-style style:name=\"L5\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"-\">"
            + "<style:list-level-properties text:space-before=\"0.5cm\"/></text:list-level-style-bullet></text:list-style></office:automatic-styles>");
        Assert.IsTrue(run.Index.TryFindResource(OdfNamespace.Text, "list-style", "L5", OdfStyleSource.Content, out OdfStyleResource resource));
        var spec = AutomaticStyleSpec.FromListStyle(resource.Element);
        var table = new AutomaticStyleTable();

        string? name = table.GetName(AutomaticStyleFamily.List, spec);
        XElement list = WriteTable(table).Elements().Single();

        Assert.AreEqual("L1", name);
        Assert.AreEqual(XName.Get("list-style", TextNs), list.Name);
        Assert.AreEqual("L1", (string?)list.Attribute(XName.Get("name", StyleNs)));
        XElement level = list.Elements().Single();
        Assert.AreEqual(XName.Get("list-level-style-bullet", TextNs), level.Name);
        Assert.AreEqual("-", (string?)level.Attribute(XName.Get("bullet-char", TextNs)));
        Assert.AreEqual("0.5cm", (string?)level.Element(XName.Get("list-level-properties", StyleNs))!.Attribute(XName.Get("space-before", TextNs)));
    }

    [TestMethod]
    public void Write_RepeatedWritesGiveEqualText()
    {
        var table = new AutomaticStyleTable();
        _ = table.GetName(AutomaticStyleFamily.Graphic, Spec(FillColor("#ff0000"), PaddingLeft("1cm")));
        _ = table.GetName(AutomaticStyleFamily.Text, Spec(FontWeight("bold")));

        Assert.AreEqual(WriteTable(table).ToString(System.Xml.Linq.SaveOptions.DisableFormatting), WriteTable(table).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    [TestMethod]
    public void FindPreserved_ReadsTheAutomaticStyleThatTheNodeUsed()
    {
        using var run = new StyleEmissionRun();
        run.ReadContentPart(
            "<office:automatic-styles><style:style style:name=\"gr7\" style:family=\"graphic\" style:parent-style-name=\"standard\">"
            + "<style:graphic-properties draw:fill-color=\"#FF0000\" fo:padding-left=\"10mm\"/></style:style></office:automatic-styles>"
            + "<office:styles><style:style style:name=\"standard\" style:family=\"graphic\"/></office:styles>");
        var node = new TestNode("shape");
        var memory = new StyleNameMemory(run.Scope, "content.xml");
        _ = memory.RecordShape(node, new OdfShapeStyleRefs(null, "gr7", null, OdfStyleSource.Content));

        PreservedAutomaticStyle? preserved = AutomaticStyleTable.FindPreserved(node, OdfNamespace.Draw, "style-name", AutomaticStyleFamily.Graphic, run.Index, OdfStyleSource.Content);

        Assert.IsNotNull(preserved);
        Assert.AreEqual("gr7", preserved.Value.Name);
        var current = new AutomaticStyleSpec("standard", [FillColor("#ff0000"), PaddingLeft("1cm")]);
        Assert.AreEqual(current.Key, preserved.Value.Spec.Key);
        var table = new AutomaticStyleTable();
        Assert.AreEqual("gr7", table.GetName(AutomaticStyleFamily.Graphic, current, preserved));
    }

    [TestMethod]
    public void FindPreserved_ACommonStyleOrNoNameGivesNothing()
    {
        using var run = new StyleEmissionRun();
        run.ReadStylesPart("<office:styles><style:style style:name=\"standard\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"none\"/></style:style></office:styles>");
        var memory = new StyleNameMemory(run.Scope, "content.xml");
        var common = new TestNode("common");
        _ = memory.RecordShape(common, new OdfShapeStyleRefs(null, "standard", null, OdfStyleSource.Content));
        _ = memory.RecordShape(new TestNode("missing"), new OdfShapeStyleRefs(null, "gr99", null, OdfStyleSource.Content));
        var unnamed = new TestNode("unnamed");

        Assert.IsNull(AutomaticStyleTable.FindPreserved(common, OdfNamespace.Draw, "style-name", AutomaticStyleFamily.Graphic, run.Index, OdfStyleSource.Content));
        Assert.IsNull(AutomaticStyleTable.FindPreserved(unnamed, OdfNamespace.Draw, "style-name", AutomaticStyleFamily.Graphic, run.Index, OdfStyleSource.Content));
    }

    [TestMethod]
    public void Family_PrefixesAndOdfFamiliesAreTheOnesOfTheSpecification()
    {
        Assert.AreEqual("dp", AutomaticStyleFamilies.PrefixOf(AutomaticStyleFamily.DrawingPage));
        Assert.AreEqual(OdfStyleFamily.TableCell, AutomaticStyleFamilies.OdfFamilyOf(AutomaticStyleFamily.TableCell));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => AutomaticStyleFamilies.PrefixOf((AutomaticStyleFamily)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new AutomaticStyleTable().GetName((AutomaticStyleFamily)(-1), new AutomaticStyleSpec(parentName: "x")));
    }
}
