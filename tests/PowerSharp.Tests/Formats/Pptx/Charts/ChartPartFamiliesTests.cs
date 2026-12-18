// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>
/// Tests of table 5.1 of spec 16 (<see cref="ChartPartFamilies"/>, T16.04.02, SR-CHM-004 and SR-CHM-008): content types, Transitional and Strict
/// relationship types and the choice of the workbook family. Expected strings are typed from the table, not built from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ChartPartFamiliesTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string OdrStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships/";

    private static void AssertSame(string[] expected, string[] actual)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    [Requirement("SR-CHM-004")]
    public void Table_HasTheContentTypeAndTheRelationshipTypeOfEveryRow()
    {
        (ChartPartFamily Family, string? ContentType, string Relationship)[] expected =
        [
            (ChartPartFamily.Chart, "application/vnd.openxmlformats-officedocument.drawingml.chart+xml", Odr + "chart"),
            (ChartPartFamily.ChartEx, "application/vnd.ms-office.chartex+xml", "http://schemas.microsoft.com/office/2014/relationships/chartEx"),
            (ChartPartFamily.ChartStyle, "application/vnd.ms-office.chartstyle+xml", "http://schemas.microsoft.com/office/2011/relationships/chartStyle"),
            (ChartPartFamily.ChartColorStyle, "application/vnd.ms-office.chartcolorstyle+xml", "http://schemas.microsoft.com/office/2011/relationships/chartColorStyle"),
            (ChartPartFamily.ChartUserShapes, "application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml", Odr + "chartUserShapes"),
            (ChartPartFamily.ThemeOverride, "application/vnd.openxmlformats-officedocument.themeOverride+xml", Odr + "themeOverride"),
            (ChartPartFamily.WorkbookXlsx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", Odr + "package"),
            (ChartPartFamily.WorkbookXlsm, "application/vnd.ms-excel.sheet.macroEnabled.12", Odr + "package"),
            (ChartPartFamily.WorkbookXltx, "application/vnd.openxmlformats-officedocument.spreadsheetml.template", Odr + "package"),
            (ChartPartFamily.WorkbookXltm, "application/vnd.ms-excel.template.macroEnabled.12", Odr + "package"),
            (ChartPartFamily.WorkbookXlsb, "application/vnd.ms-excel.sheet.binary.macroEnabled.12", Odr + "package"),
            (ChartPartFamily.LegacyWorkbook, "application/vnd.openxmlformats-officedocument.oleObject", Odr + "oleObject"),
            (ChartPartFamily.ExternalWorkbook, null, Odr + "oleObject"),
            (ChartPartFamily.Image, null, Odr + "image"),
            (ChartPartFamily.HeaderFooterDrawing, "application/vnd.openxmlformats-officedocument.vmlDrawing", Odr + "vmlDrawing"),
            (ChartPartFamily.Hyperlink, null, Odr + "hyperlink"),
        ];

        Assert.HasCount(expected.Length, ChartPartFamilies.Rows);
        for (int i = 0; i < expected.Length; i++)
        {
            ChartPartFamilyRow row = ChartPartFamilies.Rows[i];
            Assert.AreEqual(expected[i].Family, row.Family);
            Assert.AreEqual(expected[i].ContentType, row.ContentType, row.Family.ToString());
            Assert.AreEqual(expected[i].Relationship, row.RelationshipType, row.Family.ToString());
            Assert.AreSame(row, ChartPartFamilies.Get(row.Family));
        }
    }

    [TestMethod]
    [Requirement("SR-CHM-005")]
    public void Table_HasTheNamePatternOfEveryGeneratedFamily()
    {
        (ChartPartFamily Family, string? Pattern)[] expected =
        [
            (ChartPartFamily.Chart, "/ppt/charts/chart{n}.xml"),
            (ChartPartFamily.ChartEx, "/ppt/charts/chartEx{n}.xml"),
            (ChartPartFamily.ChartStyle, "/ppt/charts/style{n}.xml"),
            (ChartPartFamily.ChartColorStyle, "/ppt/charts/colors{n}.xml"),
            (ChartPartFamily.ChartUserShapes, "/ppt/drawings/drawing{n}.xml"),
            (ChartPartFamily.ThemeOverride, "/ppt/theme/themeOverride{n}.xml"),
            (ChartPartFamily.WorkbookXlsx, "/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xlsx"),
            (ChartPartFamily.WorkbookXlsm, "/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xlsm"),
            (ChartPartFamily.WorkbookXltx, "/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xltx"),
            (ChartPartFamily.WorkbookXltm, "/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xltm"),
            (ChartPartFamily.WorkbookXlsb, "/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xlsb"),
            (ChartPartFamily.LegacyWorkbook, "/ppt/embeddings/oleObject{n}.bin"),
            (ChartPartFamily.ExternalWorkbook, null),
            (ChartPartFamily.Image, "/ppt/media/image{n}.{ext}"),
            (ChartPartFamily.HeaderFooterDrawing, null),
            (ChartPartFamily.Hyperlink, null),
        ];

        foreach ((ChartPartFamily family, string? pattern) in expected)
        {
            Assert.AreEqual(pattern, ChartPartFamilies.Get(family).NamePattern, family.ToString());
        }

        Assert.IsTrue(ChartPartFamilies.Get(ChartPartFamily.WorkbookXlsx).FirstUnnumbered);
        Assert.IsFalse(ChartPartFamilies.Get(ChartPartFamily.Chart).FirstUnnumbered);
    }

    [TestMethod]
    [Requirement("SR-CHM-008")]
    public void Table_StrictRelationshipTypes_ChangeTheOfficeTypesAndKeepTheMicrosoftOnes()
    {
        (ChartPartFamily Family, string Strict)[] expected =
        [
            (ChartPartFamily.Chart, OdrStrict + "chart"),
            (ChartPartFamily.ChartEx, "http://schemas.microsoft.com/office/2014/relationships/chartEx"),
            (ChartPartFamily.ChartStyle, "http://schemas.microsoft.com/office/2011/relationships/chartStyle"),
            (ChartPartFamily.ChartColorStyle, "http://schemas.microsoft.com/office/2011/relationships/chartColorStyle"),
            (ChartPartFamily.ChartUserShapes, OdrStrict + "chartUserShapes"),
            (ChartPartFamily.ThemeOverride, OdrStrict + "themeOverride"),
            (ChartPartFamily.WorkbookXlsx, OdrStrict + "package"),
            (ChartPartFamily.LegacyWorkbook, OdrStrict + "oleObject"),
            (ChartPartFamily.ExternalWorkbook, OdrStrict + "oleObject"),
            (ChartPartFamily.Image, OdrStrict + "image"),
            (ChartPartFamily.HeaderFooterDrawing, OdrStrict + "vmlDrawing"),
            (ChartPartFamily.Hyperlink, OdrStrict + "hyperlink"),
        ];

        foreach ((ChartPartFamily family, string strict) in expected)
        {
            ChartPartFamilyRow row = ChartPartFamilies.Get(family);
            Assert.AreEqual(strict, row.StrictRelationshipType, family.ToString());
            Assert.AreEqual(strict, row.GetRelationshipType(ConformanceClass.Strict), family.ToString());
            Assert.AreEqual(row.RelationshipType, row.GetRelationshipType(ConformanceClass.Transitional), family.ToString());
        }
    }

    [TestMethod]
    [Requirement("SR-CHM-008")]
    public void TryGetByRelationshipType_ReadsTheTransitionalAndTheStrictForm()
    {
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(Odr + "chart", external: false, out ChartPartFamilyRow? chart));
        Assert.AreEqual(ChartPartFamily.Chart, chart.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(OdrStrict + "chart", external: false, out chart));
        Assert.AreEqual(ChartPartFamily.Chart, chart.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(OdrStrict + "chartUserShapes", external: false, out ChartPartFamilyRow? shapes));
        Assert.AreEqual(ChartPartFamily.ChartUserShapes, shapes.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(OdrStrict + "themeOverride", external: false, out ChartPartFamilyRow? theme));
        Assert.AreEqual(ChartPartFamily.ThemeOverride, theme.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(OdrStrict + "vmlDrawing", external: false, out ChartPartFamilyRow? vml));
        Assert.AreEqual(ChartPartFamily.HeaderFooterDrawing, vml.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType("http://schemas.microsoft.com/office/2014/relationships/chartEx", external: false, out ChartPartFamilyRow? chartEx));
        Assert.AreEqual(ChartPartFamily.ChartEx, chartEx.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(OdrStrict + "hyperlink", external: true, out ChartPartFamilyRow? link));
        Assert.AreEqual(ChartPartFamily.Hyperlink, link.Family);
    }

    [TestMethod]
    public void TryGetByRelationshipType_TheTargetModeTellsALegacyWorkbookFromAnExternalOne()
    {
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(Odr + "oleObject", external: false, out ChartPartFamilyRow? embedded));
        Assert.AreEqual(ChartPartFamily.LegacyWorkbook, embedded.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(OdrStrict + "oleObject", external: true, out ChartPartFamilyRow? external));
        Assert.AreEqual(ChartPartFamily.ExternalWorkbook, external.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByRelationshipType(Odr + "image", external: true, out ChartPartFamilyRow? linked));
        Assert.AreEqual(ChartPartFamily.Image, linked.Family);
    }

    [TestMethod]
    public void TryGetByRelationshipType_RejectsOtherTypesAndWrongCase()
    {
        Assert.IsFalse(ChartPartFamilies.TryGetByRelationshipType(Odr + "slide", external: false, out _));
        Assert.IsFalse(ChartPartFamilies.TryGetByRelationshipType(Odr + "Chart", external: false, out _));
        Assert.IsFalse(ChartPartFamilies.TryGetByRelationshipType(null, external: false, out _));
    }

    [TestMethod]
    [Requirement("SR-CHM-004")]
    public void TryGetWorkbook_FollowsTheWorkbookFormat()
    {
        (WorkbookFormat Format, ChartPartFamily Family, string ContentType)[] expected =
        [
            (WorkbookFormat.Xlsx, ChartPartFamily.WorkbookXlsx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            (WorkbookFormat.Xlsm, ChartPartFamily.WorkbookXlsm, "application/vnd.ms-excel.sheet.macroEnabled.12"),
            (WorkbookFormat.Xltx, ChartPartFamily.WorkbookXltx, "application/vnd.openxmlformats-officedocument.spreadsheetml.template"),
            (WorkbookFormat.Xltm, ChartPartFamily.WorkbookXltm, "application/vnd.ms-excel.template.macroEnabled.12"),
            (WorkbookFormat.Xlsb, ChartPartFamily.WorkbookXlsb, "application/vnd.ms-excel.sheet.binary.macroEnabled.12"),
            (WorkbookFormat.LegacyBiff, ChartPartFamily.LegacyWorkbook, "application/vnd.openxmlformats-officedocument.oleObject"),
        ];

        foreach ((WorkbookFormat format, ChartPartFamily family, string contentType) in expected)
        {
            Assert.IsTrue(ChartPartFamilies.TryGetWorkbook(format, out ChartPartFamilyRow? row), format.ToString());
            Assert.AreEqual(family, row.Family);
            Assert.AreEqual(contentType, row.ContentType);
        }

        Assert.IsFalse(ChartPartFamilies.TryGetWorkbook(WorkbookFormat.Unknown, out _));
        Assert.IsFalse(ChartPartFamilies.TryGetWorkbook((WorkbookFormat)42, out _));
    }

    [TestMethod]
    public void TryGetWorkbookByContentType_ReadsTheFiveOoxmlFormatsAsMediaTypes()
    {
        Assert.IsTrue(ChartPartFamilies.TryGetWorkbookByContentType("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", out ChartPartFamilyRow? xlsx));
        Assert.AreEqual(ChartPartFamily.WorkbookXlsx, xlsx.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetWorkbookByContentType("Application/VND.MS-Excel.Sheet.MacroEnabled.12", out ChartPartFamilyRow? xlsm));
        Assert.AreEqual(ChartPartFamily.WorkbookXlsm, xlsm.Family);
        Assert.IsFalse(ChartPartFamilies.TryGetWorkbookByContentType("application/vnd.openxmlformats-officedocument.drawingml.chart+xml", out _));
        Assert.IsFalse(ChartPartFamilies.TryGetWorkbookByContentType("application/vnd.openxmlformats-officedocument.oleObject", out _));
        Assert.IsFalse(ChartPartFamilies.TryGetWorkbookByContentType(null, out _));
        Assert.IsFalse(ChartPartFamilies.TryGetWorkbookByContentType("not a media type", out _));
    }

    [TestMethod]
    public void TryGetByContentType_FindsTheChartFamiliesAndNotTheImages()
    {
        Assert.IsTrue(ChartPartFamilies.TryGetByContentType("application/vnd.ms-office.chartex+xml", out ChartPartFamilyRow? chartEx));
        Assert.AreEqual(ChartPartFamily.ChartEx, chartEx.Family);
        Assert.IsTrue(ChartPartFamilies.TryGetByContentType("application/vnd.openxmlformats-officedocument.themeOverride+xml", out ChartPartFamilyRow? theme));
        Assert.AreEqual(ChartPartFamily.ThemeOverride, theme.Family);
        Assert.IsFalse(ChartPartFamilies.TryGetByContentType("image/png", out _));
        Assert.IsFalse(ChartPartFamilies.TryGetByContentType("application/xml", out _));
    }

    [TestMethod]
    [Requirement("SR-CHM-004")]
    public void Table_AgreesWithThePartTableOfTheDispatcher()
    {
        foreach (ChartPartFamilyRow row in ChartPartFamilies.Rows)
        {
            if (row.Kind is not { } kind)
            {
                continue;
            }

            PptxPartRow partRow = PptxPartTable.Get(kind);
            CollectionAssert.Contains(partRow.RelationshipTypes, row.RelationshipType, row.Family.ToString());
            CollectionAssert.Contains(partRow.StrictRelationshipTypes, row.StrictRelationshipType, row.Family.ToString());
            if (row.ContentType is not null)
            {
                CollectionAssert.Contains(partRow.ContentTypes, row.ContentType, row.Family.ToString());
            }

            // A numbered family of the part table has the same pattern as table 5.1; the header and footer drawing keeps its name here, and an owner-defined family has the pattern of this table only.
            if (partRow.Naming == PartNamingFamily.Numbered && row.NamePattern is not null && row.Family != ChartPartFamily.LegacyWorkbook)
            {
                Assert.AreEqual(partRow.NamePattern, row.NamePattern, row.Family.ToString());
            }
        }
    }

    [TestMethod]
    [Requirement("SR-CHM-008")]
    public void GraphicDataUri_IsTheStrictUriForStrictOutput()
    {
        Assert.AreEqual("http://schemas.openxmlformats.org/drawingml/2006/chart", ChartPartFamilies.GetChartGraphicDataUri(ConformanceClass.Transitional));
        Assert.AreEqual("http://purl.oclc.org/ooxml/drawingml/chart", ChartPartFamilies.GetChartGraphicDataUri(ConformanceClass.Strict));
        Assert.IsTrue(ChartPartFamilies.IsChartGraphicDataUri("http://schemas.openxmlformats.org/drawingml/2006/chart"));
        Assert.IsTrue(ChartPartFamilies.IsChartGraphicDataUri("http://purl.oclc.org/ooxml/drawingml/chart"));
        Assert.IsFalse(ChartPartFamilies.IsChartGraphicDataUri("http://purl.oclc.org/ooxml/drawingml/table"));
        Assert.IsFalse(ChartPartFamilies.IsChartGraphicDataUri("HTTP://PURL.OCLC.ORG/OOXML/DRAWINGML/CHART"));
        Assert.IsFalse(ChartPartFamilies.IsChartGraphicDataUri(null));
        Assert.AreEqual("http://schemas.microsoft.com/office/drawing/2014/chartex", ChartPartFamilies.ChartExGraphicDataUri);
    }

    [TestMethod]
    [Requirement("SR-CHM-004")]
    public void RegisterContentType_AddsTheContentTypeOfTheFamilyToTheBuilder()
    {
        var builder = new ContentTypesBuilder();
        ChartPartFamilies.RegisterContentType(builder, PartName.Parse("/ppt/charts/chart1.xml"), ChartPartFamily.Chart);
        ChartPartFamilies.RegisterContentType(builder, PartName.Parse("/ppt/charts/style1.xml"), ChartPartFamily.ChartStyle);
        ChartPartFamilies.RegisterContentType(builder, PartName.Parse("/ppt/embeddings/Microsoft_Excel_Worksheet.xlsm"), ChartPartFamily.WorkbookXlsm);

        KeyValuePair<PartName, string>[] overrides = [.. builder.GetOverrides()];
        KeyValuePair<string, string>[] defaults = [.. builder.GetDefaults()];

        // The xlsm extension has one type, so it is a Default; the two xml parts have different types, so each is an Override.
        AssertSame(
            ["/ppt/charts/chart1.xml=application/vnd.openxmlformats-officedocument.drawingml.chart+xml",
                "/ppt/charts/style1.xml=application/vnd.ms-office.chartstyle+xml",],
            overrides.Select(static entry => entry.Key.Value + "=" + entry.Value).ToArray());
        CollectionAssert.Contains(defaults.Select(static entry => entry.Key + "=" + entry.Value).ToArray(), "xlsm=application/vnd.ms-excel.sheet.macroEnabled.12");
    }

    [TestMethod]
    public void RegisterContentType_AFamilyWithoutAContentType_Throws()
    {
        var builder = new ContentTypesBuilder();
        var part = PartName.Parse("/ppt/media/image1.png");

        Assert.Throws<ArgumentException>(() => ChartPartFamilies.RegisterContentType(builder, part, ChartPartFamily.Image));
        Assert.Throws<ArgumentException>(() => ChartPartFamilies.RegisterContentType(builder, part, ChartPartFamily.ExternalWorkbook));
        Assert.Throws<ArgumentNullException>(() => ChartPartFamilies.RegisterContentType(null!, part, ChartPartFamily.Chart));
    }

    [TestMethod]
    public void Get_AValueThatIsNoFamily_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ChartPartFamilies.Get((ChartPartFamily)99));
    }
}
