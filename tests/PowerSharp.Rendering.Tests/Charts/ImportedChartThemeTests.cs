// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Docs;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>Charts of a workbook, drawn with the theme of the presentation and with their own (T31.27.07, FR-IMP-458).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-458")]
public sealed class ImportedChartThemeTests
{
    // The first accent of the workbook is red and that of the presentation is blue; the series of the chart has no color of its own.
    [TestMethod]
    [DataRow(ThemeColorPolicy.UseDestinationTheme, false)]
    [DataRow(ThemeColorPolicy.KeepSourceColors, true)]
    public void Columns_AreDrawnInTheColorsOfThePolicy(ThemeColorPolicy policy, bool isRed)
    {
        using var presentation = Presentation.Create();
        presentation.Masters[0].Theme.Colors[ThemeColorSlot.Accent1] = ColorSpec.FromSrgb(new Rgb24(0, 0, 200));
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        using var file = new MemoryStream(ImportExcelGuideSnippets.MakeWorkbook("C80000"), writable: false);
        using var workbook = Workbook.Open(file);
        WorkbookChartImportResult result = WorkbookImporter.ImportChart(
            slide.Shapes.Shapes, workbook, new WorkbookChartSelector("Sheet1", Index: 0), new WorkbookChartImportOptions { ThemeColors = policy });

        using var picture = RasterImage.Decode(new ChartSnapshotService().Render(result.Chart, new ChartSnapshotRequest(Dpi: 72)).Bytes.Span);
        int red = 0;
        int blue = 0;
        for (int y = 0; y < picture.Height; y++)
        {
            ReadOnlySpan<byte> row = picture.GetRowSpan(y);
            for (int x = 0; x < picture.Width; x++)
            {
                (byte r, byte g, byte b) = (row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2]);
                red += (r, g, b) == (200, 0, 0) ? 1 : 0;
                blue += (r, g, b) == (0, 0, 200) ? 1 : 0;
            }
        }

        Assert.IsGreaterThan(500, isRed ? red : blue);
        Assert.AreEqual(0, isRed ? blue : red);
    }
}
