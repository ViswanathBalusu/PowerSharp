// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>
/// Tests of the naming of chart parts (<see cref="ChartPartNaming"/>, T16.04.02, SR-CHM-005): <c>Preserve</c> gives a new part the smallest free
/// number of its family, the family of an embedded workbook starts with the unnumbered name, and <c>Normalize</c> numbers every family by first
/// reference. Expected names are typed from table 5.1 of spec 16 section 5.1.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-005")]
public sealed class ChartPartNamingTests
{
    private static void AssertSame(string[] expected, string[] actual)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static PartName N(string value)
    {
        return PartName.Parse(value);
    }

    private static string[] Names(ImmutableArray<PartName> names)
    {
        return [.. names.Select(static name => name.Value)];
    }

    private static ChartPartNaming Naming(PartNameAllocator allocator)
    {
        return new ChartPartNaming(allocator);
    }

    // ----- Preserve ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Allocate_InAnEmptyPackage_UsesThePatternOfEveryFamily()
    {
        (ChartPartFamily Family, string Expected)[] cases =
        [
            (ChartPartFamily.Chart, "/ppt/charts/chart1.xml"),
            (ChartPartFamily.ChartEx, "/ppt/charts/chartEx1.xml"),
            (ChartPartFamily.ChartStyle, "/ppt/charts/style1.xml"),
            (ChartPartFamily.ChartColorStyle, "/ppt/charts/colors1.xml"),
            (ChartPartFamily.ChartUserShapes, "/ppt/drawings/drawing1.xml"),
            (ChartPartFamily.ThemeOverride, "/ppt/theme/themeOverride1.xml"),
            (ChartPartFamily.WorkbookXlsx, "/ppt/embeddings/Microsoft_Excel_Worksheet.xlsx"),
            (ChartPartFamily.WorkbookXlsm, "/ppt/embeddings/Microsoft_Excel_Worksheet.xlsm"),
            (ChartPartFamily.WorkbookXltx, "/ppt/embeddings/Microsoft_Excel_Worksheet.xltx"),
            (ChartPartFamily.WorkbookXltm, "/ppt/embeddings/Microsoft_Excel_Worksheet.xltm"),
            (ChartPartFamily.WorkbookXlsb, "/ppt/embeddings/Microsoft_Excel_Worksheet.xlsb"),
            (ChartPartFamily.LegacyWorkbook, "/ppt/embeddings/oleObject1.bin"),
        ];

        foreach ((ChartPartFamily family, string expected) in cases)
        {
            Assert.AreEqual(expected, Naming(new PartNameAllocator()).Allocate(family).Value, family.ToString());
        }
    }

    [TestMethod]
    public void Allocate_WithGapsInTheLoadedNumbers_FillsTheSmallestFreeNumberFirst()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/charts/chart1.xml"));
        allocator.Reserve(N("/ppt/charts/chart3.xml"));
        allocator.Reserve(N("/ppt/charts/chart4.xml"));
        ChartPartNaming naming = Naming(allocator);

        Assert.AreEqual("/ppt/charts/chart2.xml", naming.Allocate(ChartPartFamily.Chart).Value);
        Assert.AreEqual("/ppt/charts/chart5.xml", naming.Allocate(ChartPartFamily.Chart).Value);
        Assert.AreEqual("/ppt/charts/chart6.xml", naming.Allocate(ChartPartFamily.Chart).Value);
    }

    [TestMethod]
    public void Allocate_KeepsTheFamiliesOfChartsAndChartExApart()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/charts/chart1.xml"));
        allocator.Reserve(N("/ppt/charts/chartEx2.xml"));
        ChartPartNaming naming = Naming(allocator);

        Assert.AreEqual("/ppt/charts/chartEx1.xml", naming.Allocate(ChartPartFamily.ChartEx).Value);
        Assert.AreEqual("/ppt/charts/chart2.xml", naming.Allocate(ChartPartFamily.Chart).Value);
    }

    [TestMethod]
    public void Allocate_TheNumberOfALoadedNameIsTakenIgnoringCase()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/Charts/Chart1.xml"));

        Assert.AreEqual("/ppt/charts/chart2.xml", Naming(allocator).Allocate(ChartPartFamily.Chart).Value);
    }

    [TestMethod]
    public void Allocate_AWorkbook_TakesTheUnnumberedNameThenOneTwoAndSoOn()
    {
        ChartPartNaming naming = Naming(new PartNameAllocator());

        Assert.AreEqual("/ppt/embeddings/Microsoft_Excel_Worksheet.xlsx", naming.Allocate(ChartPartFamily.WorkbookXlsx).Value);
        Assert.AreEqual("/ppt/embeddings/Microsoft_Excel_Worksheet1.xlsx", naming.Allocate(ChartPartFamily.WorkbookXlsx).Value);
        Assert.AreEqual("/ppt/embeddings/Microsoft_Excel_Worksheet2.xlsx", naming.Allocate(ChartPartFamily.WorkbookXlsx).Value);
    }

    [TestMethod]
    public void Allocate_AWorkbook_FillsAGapOfTheLoadedNames()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/embeddings/Microsoft_Excel_Worksheet.xlsx"));
        allocator.Reserve(N("/ppt/embeddings/Microsoft_Excel_Worksheet2.xlsx"));
        ChartPartNaming naming = Naming(allocator);

        Assert.AreEqual("/ppt/embeddings/Microsoft_Excel_Worksheet1.xlsx", naming.Allocate(ChartPartFamily.WorkbookXlsx).Value);
        Assert.AreEqual("/ppt/embeddings/Microsoft_Excel_Worksheet3.xlsx", naming.Allocate(ChartPartFamily.WorkbookXlsx).Value);
    }

    [TestMethod]
    public void Allocate_AWorkbookWhoseUnnumberedNameIsTaken_StartsAtOne()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/embeddings/microsoft_excel_worksheet.XLSX"));

        Assert.AreEqual("/ppt/embeddings/Microsoft_Excel_Worksheet1.xlsx", Naming(allocator).Allocate(ChartPartFamily.WorkbookXlsx).Value);
    }

    [TestMethod]
    public void Allocate_WorkbooksOfDifferentFormats_AreFamiliesOfTheirOwn()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/embeddings/Microsoft_Excel_Worksheet.xlsx"));
        ChartPartNaming naming = Naming(allocator);

        Assert.AreEqual("/ppt/embeddings/Microsoft_Excel_Worksheet.xlsm", naming.Allocate(ChartPartFamily.WorkbookXlsm).Value);
        Assert.AreEqual("/ppt/embeddings/Microsoft_Excel_Worksheet1.xlsx", naming.Allocate(ChartPartFamily.WorkbookXlsx).Value);
    }

    [TestMethod]
    public void Allocate_ALegacyWorkbook_AvoidsTheNamesOfOtherOleObjects()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/embeddings/oleObject1.bin"));
        allocator.Reserve(N("/ppt/embeddings/oleObject3.bin"));
        ChartPartNaming naming = Naming(allocator);

        Assert.AreEqual("/ppt/embeddings/oleObject2.bin", naming.Allocate(ChartPartFamily.LegacyWorkbook).Value);
        Assert.AreEqual("/ppt/embeddings/oleObject4.bin", naming.Allocate(ChartPartFamily.LegacyWorkbook).Value);
    }

    [TestMethod]
    public void Allocate_AnImage_UsesTheMediaFamilyAndTheGivenExtension()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/media/image1.png"));

        Assert.AreEqual("/ppt/media/image2.jpeg", Naming(allocator).Allocate(ChartPartFamily.Image, "JPEG").Value);
    }

    [TestMethod]
    public void Allocate_AFamilyWithoutAGeneratedName_Throws()
    {
        ChartPartNaming naming = Naming(new PartNameAllocator());

        Assert.Throws<ArgumentException>(() => naming.Allocate(ChartPartFamily.ExternalWorkbook));
        Assert.Throws<ArgumentException>(() => naming.Allocate(ChartPartFamily.HeaderFooterDrawing));
        Assert.Throws<ArgumentException>(() => naming.Allocate(ChartPartFamily.Hyperlink));
        Assert.Throws<ArgumentOutOfRangeException>(() => naming.Allocate((ChartPartFamily)99));
    }

    [TestMethod]
    public void Allocate_IsRepeatable()
    {
        static string[] Run()
        {
            var allocator = new PartNameAllocator();
            allocator.Reserve(N("/ppt/charts/chart2.xml"));
            ChartPartNaming naming = Naming(allocator);
            return
            [
                naming.Allocate(ChartPartFamily.Chart).Value,
                naming.Allocate(ChartPartFamily.ChartStyle).Value,
                naming.Allocate(ChartPartFamily.WorkbookXlsx).Value,
                naming.Allocate(ChartPartFamily.Chart).Value,
            ];
        }

        AssertSame(Run(), Run());
        AssertSame(
            ["/ppt/charts/chart1.xml",
                "/ppt/charts/style1.xml",
                "/ppt/embeddings/Microsoft_Excel_Worksheet.xlsx",
                "/ppt/charts/chart3.xml",],
            Run());
    }

    // ----- Normalize --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Normalize_NumbersEveryFamilyByFirstReference()
    {
        // Two charts reached in the order B, A. Each chart's own parts take the position of the chart.
        ChartPartNameEntry[] entries =
        [
            new(ChartPartFamily.Chart, N("/ppt/charts/chart5.xml"), 1),
            new(ChartPartFamily.ChartStyle, N("/ppt/charts/style9.xml"), 1),
            new(ChartPartFamily.Chart, N("/ppt/charts/chart2.xml"), 0),
            new(ChartPartFamily.ChartStyle, N("/ppt/charts/style4.xml"), 0),
            new(ChartPartFamily.ChartColorStyle, N("/ppt/charts/colors7.xml"), 1),
            new(ChartPartFamily.ChartUserShapes, N("/ppt/drawings/drawing8.xml"), 0),
            new(ChartPartFamily.ThemeOverride, N("/ppt/theme/themeOverride3.xml"), 1),
            new(ChartPartFamily.ChartEx, N("/ppt/charts/chartEx6.xml"), 2),
        ];

        string[] names = Names(ChartPartNaming.Normalize(entries));

        AssertSame(
            ["/ppt/charts/chart2.xml",
                "/ppt/charts/style2.xml",
                "/ppt/charts/chart1.xml",
                "/ppt/charts/style1.xml",
                "/ppt/charts/colors1.xml",
                "/ppt/drawings/drawing1.xml",
                "/ppt/theme/themeOverride1.xml",
                "/ppt/charts/chartEx1.xml",],
            names);
    }

    [TestMethod]
    public void Normalize_Workbooks_TakeTheUnnumberedNameFirstThenOneAndTwo()
    {
        ChartPartNameEntry[] entries =
        [
            new(ChartPartFamily.WorkbookXlsx, N("/ppt/embeddings/Microsoft_Excel_Sheet7.xlsx"), 2),
            new(ChartPartFamily.WorkbookXlsx, N("/ppt/embeddings/Microsoft_Excel_Sheet3.xlsx"), 0),
            new(ChartPartFamily.WorkbookXlsm, N("/ppt/embeddings/book.xlsm"), 1),
            new(ChartPartFamily.WorkbookXlsx, N("/ppt/embeddings/Microsoft_Excel_Sheet1.xlsx"), 1),
            new(ChartPartFamily.LegacyWorkbook, N("/ppt/embeddings/oleObject9.bin"), 0),
        ];

        string[] names = Names(ChartPartNaming.Normalize(entries));

        AssertSame(
            ["/ppt/embeddings/Microsoft_Excel_Worksheet2.xlsx",
                "/ppt/embeddings/Microsoft_Excel_Worksheet.xlsx",
                "/ppt/embeddings/Microsoft_Excel_Worksheet.xlsm",
                "/ppt/embeddings/Microsoft_Excel_Worksheet1.xlsx",
                "/ppt/embeddings/oleObject1.bin",],
            names);
    }

    [TestMethod]
    public void Normalize_APositionTie_IsBrokenByTheOrderOfTheEntries()
    {
        ChartPartNameEntry[] entries =
        [
            new(ChartPartFamily.Chart, N("/ppt/charts/chart8.xml"), 0),
            new(ChartPartFamily.Chart, N("/ppt/charts/chart2.xml"), 0),
        ];

        AssertSame(["/ppt/charts/chart1.xml", "/ppt/charts/chart2.xml"], Names(ChartPartNaming.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_KeepsTheNameOfTheHeaderAndFooterDrawingAndRenumbersImages()
    {
        ChartPartNameEntry[] entries =
        [
            new(ChartPartFamily.HeaderFooterDrawing, N("/ppt/drawings/vmlDrawing12.vml"), 0),
            new(ChartPartFamily.Image, N("/ppt/media/image9.png"), 1),
            new(ChartPartFamily.Image, N("/ppt/media/image4.jpeg"), 0),
        ];

        AssertSame(
            ["/ppt/drawings/vmlDrawing12.vml", "/ppt/media/image2.png", "/ppt/media/image1.jpeg"],
            Names(ChartPartNaming.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_WithNoEntries_ReturnsNothing()
    {
        Assert.IsEmpty(ChartPartNaming.Normalize([]));
    }

    [TestMethod]
    public void Normalize_AnEntryWithoutAName_Throws()
    {
        ChartPartNameEntry[] entries = [new(ChartPartFamily.Chart, default, 0)];

        Assert.Throws<ArgumentException>(() => ChartPartNaming.Normalize(entries));
        Assert.Throws<ArgumentNullException>(() => ChartPartNaming.Normalize(null!));
    }
}
