// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The workbook view and the import of tables and charts (spec 31 section 6.12): the input is a workbook file, or a text of separated values when it is no archive. It is opened,
/// described, and its first cells and its first chart are put on a slide. What is refused is refused with an exception of the library.
/// </summary>
internal sealed class WorkbookImportTarget : IFuzzTarget
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/";
    private const string Types = "application/vnd.openxmlformats-officedocument.";
    private const string Range = "A1:F12";

    private static readonly WorkbookLimits s_limits = new() { MaxCellsRead = 20_000, MaxSharedStrings = 20_000, MaxStyles = 2_000 };

    public string Name => "workbook-import";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Cells(),
        Chart(),
        "Region;Sales\nNorth;1,5\n\"So\"\"uth\";2\n"u8.ToArray(),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
        ["<row r=\"", "<c r=\"", " t=\"s\"", " s=\"1\"", "<mergeCell ref=\"A1:B2\"/>", " hidden=\"1\"", "formatCode=\"", "[$-407]", "[h]:mm", "XFD1048576", "1E400", "xl/workbook.xml", "xl/styles.xml", "<c:f>", "\";\""];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var file = new MemoryStream(input.ToArray(), writable: false);
        using Workbook workbook = input.StartsWith("PK"u8)
            ? Workbook.Open(file, new WorkbookOpenOptions { Limits = s_limits })
            : Workbook.FromCsv(file, new CsvOptions { Limits = s_limits });
        WorkbookView view = workbook.Describe();
        if (view.Sheets.Count == 0)
        {
            return new FuzzRunResult(0, "no-sheet");
        }

        using var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes;
        string texts = string.Join('|', workbook.GetRange(Range).Cells.Select(static cell => cell.FormattedText));
        _ = WorkbookImporter.ImportTable(shapes, workbook, Range);
        WorkbookSheet? sheet = workbook.Worksheets.FirstOrDefault(static sheet => sheet.Charts.Count > 0);
        if (sheet is null)
        {
            return new FuzzRunResult(view.Sheets.Count, "table", texts);
        }

        _ = WorkbookImporter.ImportChart(shapes, workbook, new WorkbookChartSelector(sheet.Name, Index: 0));
        return new FuzzRunResult(view.Sheets.Count, "table-chart", texts);
    }

    // Shared strings, styles, a merged cell, a hidden row, a date and a formula.
    private static byte[] Cells()
    {
        return Package(
            "<cols><col min=\"2\" max=\"2\" width=\"12\"/></cols><sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"C1\" s=\"1\"><v>45000</v></c></row>"
            + "<row r=\"2\" hidden=\"1\"><c r=\"A2\"><v>2</v></c></row><row r=\"3\"><c r=\"A3\"><f>A2*2</f></c></row></sheetData><mergeCells><mergeCell ref=\"A1:B1\"/></mergeCells>",
            ("styles", "spreadsheetml.styles", "<styleSheet xmlns=\"" + Main + "\"><numFmts count=\"1\"><numFmt numFmtId=\"170\" formatCode=\"[$-407]d. mmmm yyyy;[Red]0.0\"/></numFmts>"
                + "<fonts><font/><font><b/></font></fonts><cellXfs><xf/><xf numFmtId=\"170\" fontId=\"1\"/></cellXfs></styleSheet>"),
            ("sharedStrings", "spreadsheetml.sharedStrings", "<sst xmlns=\"" + Main + "\"><si><r><t>Re</t></r><r><rPr><b/></rPr><t>gion</t></r></si></sst>"),
            chart: null);
    }

    private static byte[] Chart()
    {
        const string Values = "<c:cat><c:strRef><c:f>S!$A$1:$A$2</c:f></c:strRef></c:cat><c:val><c:numRef><c:f>S!$B$1:$B$2</c:f></c:numRef></c:val>";
        return Package(
            "<sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>a</v></c><c r=\"B1\"><v>1</v></c></row><row r=\"2\"><c r=\"A2\" t=\"str\"><v>b</v></c><c r=\"B2\"><v>2</v></c></row></sheetData><drawing r:id=\"r1\"/>",
            null,
            null,
            "<c:chartSpace xmlns:c=\"" + Drawing + "chart\"><c:chart><c:plotArea><c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + Values
                + "</c:ser><c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart><c:catAx><c:axId val=\"1\"/><c:crossAx val=\"2\"/></c:catAx><c:valAx><c:axId val=\"2\"/><c:crossAx val=\"1\"/></c:valAx></c:plotArea></c:chart></c:chartSpace>");
    }

    private static byte[] Package(string sheet, (string Name, string Type, string Xml)? styles, (string Name, string Type, string Xml)? strings, string? chart)
    {
        var result = new MemoryStream();
        using (var archive = new ZipArchive(result, ZipArchiveMode.Create, leaveOpen: true))
        {
            (string Name, string Type, string Xml)[] parts = [.. new[] { styles, strings }.Where(static part => part is not null).Select(static part => part!.Value)];
            string overrides = Override("workbook", "spreadsheetml.sheet.main") + Override("sheet", "spreadsheetml.worksheet") + string.Concat(parts.Select(static part => Override(part.Name, part.Type)))
                + (chart is null ? string.Empty : Override("drawing", "drawing") + Override("chart", "drawingml.chart"));
            Add("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" + overrides + "</Types>");
            Add("_rels/.rels", Links(("officeDocument", "xl/workbook.xml")));
            Add("xl/workbook.xml", "<workbook xmlns=\"" + Main + "\" xmlns:r=\"" + Office + "\"><sheets><sheet name=\"S\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", Links([("worksheet", "sheet.xml"), .. parts.Select(static part => (part.Name, part.Name + ".xml"))]));
            Add("xl/sheet.xml", "<worksheet xmlns=\"" + Main + "\" xmlns:r=\"" + Office + "\">" + sheet + "</worksheet>");
            foreach ((string name, _, string xml) in parts)
            {
                Add("xl/" + name + ".xml", xml);
            }

            if (chart is not null)
            {
                Add("xl/_rels/sheet.xml.rels", Links(("drawing", "drawing.xml")));
                Add("xl/drawing.xml", "<x:wsDr xmlns:x=\"" + Drawing + "spreadsheetDrawing\" xmlns:a=\"" + Drawing + "main\" xmlns:c=\"" + Drawing + "chart\" xmlns:r=\"" + Office + "\"><x:absoluteAnchor><x:pos x=\"0\" y=\"0\"/><x:ext cx=\"3000000\" cy=\"2000000\"/>"
                    + "<x:graphicFrame><x:nvGraphicFramePr><x:cNvPr id=\"2\" name=\"C\"/><x:cNvGraphicFramePr/></x:nvGraphicFramePr><x:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></x:xfrm>"
                    + "<a:graphic><a:graphicData uri=\"" + Drawing + "chart\"><c:chart r:id=\"r1\"/></a:graphicData></a:graphic></x:graphicFrame><x:clientData/></x:absoluteAnchor></x:wsDr>");
                Add("xl/_rels/drawing.xml.rels", Links(("chart", "chart.xml")));
                Add("xl/chart.xml", chart);
            }

            void Add(string name, string text)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.SmallestSize);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream part = entry.Open();
                part.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        byte[] seed = result.ToArray();
        return seed.Length <= ZipFuzz.SeedLimit ? seed : throw new InvalidOperationException("A workbook seed is larger than the engine keeps.");
    }

    private static string Override(string name, string type)
    {
        return "<Override PartName=\"/xl/" + name + ".xml\" ContentType=\"" + Types + type + "+xml\"/>";
    }

    private static string Links(params (string Type, string Target)[] links)
    {
        return "<Relationships xmlns=\"" + Relationships + "\">"
            + string.Concat(links.Select(static (link, i) => "<Relationship Id=\"r" + (char)('1' + i) + "\" Type=\"" + Office + "/" + link.Type + "\" Target=\"" + link.Target + "\"/>")) + "</Relationships>";
    }
}
