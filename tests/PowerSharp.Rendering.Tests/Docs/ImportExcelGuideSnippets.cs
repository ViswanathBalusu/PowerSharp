// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guides/import-excel.md</c> (T31.30.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImportExcelGuideSnippets
{
    [TestMethod]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere()
    {
        GuideDocument.AssertCompiled("import-excel.md", "ImportExcelGuideSnippets.cs");
        GuideDocument.AssertLinks("import-excel.md");
    }

    [TestMethod]
    public void TheProgramOfTheGuide_Runs()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        using var file = new MemoryStream(MakeWorkbook(), writable: false);
        Run(presentation, file);
    }

    private static void Run(Presentation presentation, Stream file)
    {
        // Open and look: sheets, ranges and charts.
        using var workbook = Workbook.Open(file);
        WorkbookView view = workbook.Describe();
        string firstSheet = view.Sheets[0].Name;
        WorkbookRange range = workbook.GetRange("Sheet1!A1:B3");
        string text = workbook.GetCell("Sheet1!A2").FormattedText;

        // A range as a table, fitted into a frame.
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        WorkbookTableImportResult table = WorkbookImporter.ImportTable(shapes, workbook, "Sheet1!A1:B3", new WorkbookTableImportOptions
        {
            Bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(3)),
            RecordProvenance = true,
        });

        // A chart, with only the cells that it shows.
        WorkbookChartImportResult chart = WorkbookImporter.ImportChart(shapes, workbook, new WorkbookChartSelector("Sheet1", Index: 0), new WorkbookChartImportOptions
        {
            EmbedWorkbook = EmbeddedWorkbookPolicy.ReferencedRangesOnly,
            ThemeColors = ThemeColorPolicy.KeepSourceColors,
            RecordProvenance = true,
        });

        // Read it again: the table takes the present texts and keeps its formatting.
        ImportReport report = WorkbookImporter.Refresh(table.Table, workbook);

        Assert.AreEqual("Sheet1", firstSheet);
        Assert.AreEqual("North", text);
        Assert.IsNotNull(range);
        Assert.AreEqual(3, table.Table.Rows.Count);
        Assert.AreEqual(ChartType.ClusteredColumn, chart.Chart.Chart.Type);
        Assert.AreEqual(1, report.Units.Count);
    }

    // A worksheet with two columns and a chart of them, and a theme when a first accent is given.
    internal static byte[] MakeWorkbook(string? accent = null)
    {
        const string Package = "http://schemas.openxmlformats.org/package/2006/";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/";
        const string Types = "application/vnd.openxmlformats-officedocument.";
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add("[Content_Types].xml", $"<Types xmlns=\"{Package}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{Types}spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/sheet1.xml\" ContentType=\"{Types}spreadsheetml.worksheet+xml\"/>"
                + $"<Override PartName=\"/xl/drawing1.xml\" ContentType=\"{Types}drawing+xml\"/><Override PartName=\"/xl/chart1.xml\" ContentType=\"{Types}drawingml.chart+xml\"/>"
                + (accent is null ? "" : $"<Override PartName=\"/xl/theme1.xml\" ContentType=\"{Types}theme+xml\"/>") + "</Types>");
            Link("_rels/.rels", "officeDocument", "xl/workbook.xml");
            Add("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Link("xl/_rels/workbook.xml.rels", "worksheet", "sheet1.xml", accent is null ? "" : $"<Relationship Id=\"rId2\" Type=\"{Office}/theme\" Target=\"theme1.xml\"/>");
            if (accent is not null)
            {
                string[] slots = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];
                string colors = string.Concat(slots.Select(slot => $"<a:{slot}><a:srgbClr val=\"{(slot == "accent1" ? accent : slot is "lt1" or "lt2" ? "FFFFFF" : "000000")}\"/></a:{slot}>"));
                const string Font = "<a:latin typeface=\"Test\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/>";
                const string Fill = "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>";
                const string Effect = "<a:effectStyle><a:effectLst/></a:effectStyle>";
                Add("xl/theme1.xml", $"<a:theme xmlns:a=\"{Drawing}main\" name=\"Test\"><a:themeElements><a:clrScheme name=\"Test\">{colors}</a:clrScheme>"
                    + $"<a:fontScheme name=\"Test\"><a:majorFont>{Font}</a:majorFont><a:minorFont>{Font}</a:minorFont></a:fontScheme><a:fmtScheme name=\"Test\"><a:fillStyleLst>{Fill}{Fill}{Fill}</a:fillStyleLst>"
                    + $"<a:lnStyleLst><a:ln>{Fill}</a:ln><a:ln>{Fill}</a:ln><a:ln>{Fill}</a:ln></a:lnStyleLst><a:effectStyleLst>{Effect}{Effect}{Effect}</a:effectStyleLst><a:bgFillStyleLst>{Fill}{Fill}{Fill}</a:bgFillStyleLst>"
                    + "</a:fmtScheme></a:themeElements></a:theme>");
            }

            Add("xl/sheet1.xml", $"<worksheet xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>Region</v></c><c r=\"B1\" t=\"str\"><v>Sales</v></c></row>"
                + "<row r=\"2\"><c r=\"A2\" t=\"str\"><v>North</v></c><c r=\"B2\"><v>12</v></c></row><row r=\"3\"><c r=\"A3\" t=\"str\"><v>South</v></c><c r=\"B3\"><v>9</v></c></row></sheetData><drawing r:id=\"rId1\"/></worksheet>");
            Link("xl/_rels/sheet1.xml.rels", "drawing", "drawing1.xml");
            Add("xl/drawing1.xml", $"<xdr:wsDr xmlns:xdr=\"{Drawing}spreadsheetDrawing\" xmlns:a=\"{Drawing}main\" xmlns:c=\"{Drawing}chart\" xmlns:r=\"{Office}\"><xdr:absoluteAnchor><xdr:pos x=\"0\" y=\"0\"/><xdr:ext cx=\"3000000\" cy=\"2000000\"/>"
                + "<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\"2\" name=\"Chart 1\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm>"
                + $"<a:graphic><a:graphicData uri=\"{Drawing}chart\"><c:chart r:id=\"rId1\"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:absoluteAnchor></xdr:wsDr>");
            Link("xl/_rels/drawing1.xml.rels", "chart", "chart1.xml");
            Add("xl/chart1.xml", $"<c:chartSpace xmlns:c=\"{Drawing}chart\"><c:chart><c:plotArea><c:layout/><c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>"
                + "<c:tx><c:strRef><c:f>Sheet1!$B$1</c:f></c:strRef></c:tx><c:cat><c:strRef><c:f>Sheet1!$A$2:$A$3</c:f></c:strRef></c:cat><c:val><c:numRef><c:f>Sheet1!$B$2:$B$3</c:f></c:numRef></c:val></c:ser>"
                + "<c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart><c:catAx><c:axId val=\"1\"/><c:scaling/><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:catAx>"
                + "<c:valAx><c:axId val=\"2\"/><c:scaling/><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx></c:plotArea></c:chart></c:chartSpace>");

            void Add(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }

            void Link(string name, string type, string target, string more = "")
            {
                Add(name, $"<Relationships xmlns=\"{Package}relationships\"><Relationship Id=\"rId1\" Type=\"{Office}/{type}\" Target=\"{target}\"/>{more}</Relationships>");
            }
        }

        return stream.ToArray();
    }
}
