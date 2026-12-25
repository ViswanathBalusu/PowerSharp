// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>A chart for a test workbook.</summary>
/// <param name="Name">The name of the graphic frame.</param>
/// <param name="Anchor">The start of the anchor element with its position, for example <c>&lt;xdr:twoCellAnchor&gt;&lt;xdr:from&gt;…</c>; its end tag follows from the name.</param>
/// <param name="Part">The chart part.</param>
/// <param name="IsExtended">Whether the part is a <c>cx:chartSpace</c>.</param>
/// <param name="UserShapes">The drawing part of the chart, which the chart names as <c>rId1</c>, or <see langword="null"/>.</param>
internal sealed record TestChart(string Name, string Anchor, string Part, bool IsExtended = false, string? UserShapes = null);

/// <summary>Workbooks with charts, written as XML text.</summary>
internal static class DrawingPackages
{
    internal const string DrawingType = "application/vnd.openxmlformats-officedocument.drawing+xml";
    internal const string ChartType = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";
    internal const string ExtendedChartType = "application/vnd.ms-office.chartex+xml";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string RelationshipsType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>An anchor from one cell to another: columns, rows and offsets in EMU.</summary>
    internal static string TwoCells(int column, int row, int toColumn, int toRow, long columnOffset = 0, long rowOffset = 0, long toColumnOffset = 0, long toRowOffset = 0)
    {
        return "<xdr:twoCellAnchor>" + Corner("from", column, columnOffset, row, rowOffset) + Corner("to", toColumn, toColumnOffset, toRow, toRowOffset);
    }

    /// <summary>An anchor at a cell with a size in EMU.</summary>
    internal static string OneCell(int column, int row, long width, long height)
    {
        return "<xdr:oneCellAnchor>" + Corner("from", column, 0, row, 0) + "<xdr:ext cx=\"" + width + "\" cy=\"" + height + "\"/>";
    }

    /// <summary>An anchor at a place of the sheet with a size, in EMU.</summary>
    internal static string Absolute(long x, long y, long width, long height)
    {
        return "<xdr:absoluteAnchor><xdr:pos x=\"" + x + "\" y=\"" + y + "\"/><xdr:ext cx=\"" + width + "\" cy=\"" + height + "\"/>";
    }

    /// <summary>A chart part whose plot area has one group with one series of three categories: <c>Sheet!$A$2:$A$4</c> and <c>Sheet!$B$2:$B$4</c>.</summary>
    internal static string BarChart(string sheet = "Data", string points = "10 20 30", string after = "", string group = "barChart", string shape = "", string beforeChart = "")
    {
        string[] values = points.Split(' ');
        string cache = string.Concat(values.Select(static (value, i) => "<c:pt idx=\"" + i + "\"><c:v>" + value + "</c:v></c:pt>"));
        string names = string.Concat(values.Select(static (_, i) => "<c:pt idx=\"" + i + "\"><c:v>c" + (i + 1) + "</c:v></c:pt>"));
        string count = "<c:ptCount val=\"" + values.Length + "\"/>";
        string end = "$" + (values.Length + 1);
        return "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\""
            + SheetPackages.Relationships + "\">" + beforeChart + "<c:chart><c:autoTitleDeleted val=\"1\"/><c:plotArea><c:layout/><c:" + group + "><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>"
            + "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:strRef><c:f>" + sheet + "!$B$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>Amount</c:v></c:pt></c:strCache></c:strRef></c:tx>" + shape
            + "<c:invertIfNegative val=\"0\"/><c:cat><c:strRef><c:f>" + sheet + "!$A$2:$A" + end + "</c:f><c:strCache>" + count + names + "</c:strCache></c:strRef></c:cat>"
            + "<c:val><c:numRef><c:f>" + sheet + "!$B$2:$B" + end + "</c:f><c:numCache><c:formatCode>General</c:formatCode>" + count + cache + "</c:numCache></c:numRef></c:val></c:ser>"
            + "<c:gapWidth val=\"100\"/><c:axId val=\"1\"/><c:axId val=\"2\"/></c:" + group + ">"
            + "<c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:catAx>"
            + "<c:valAx><c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx>"
            + "</c:plotArea><c:plotVisOnly val=\"1\"/></c:chart>" + after + "</c:chartSpace>";
    }

    /// <summary>The first worksheet of the charts: names in column A and amounts in column B.</summary>
    internal static string Rows(params double[] values)
    {
        return "<sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>Name</v></c><c r=\"B1\" t=\"str\"><v>Amount</v></c></row>" + string.Concat(values.Select(static (value, i) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"<row r=\"{i + 2}\"><c r=\"A{i + 2}\" t=\"str\"><v>c{i + 1}</v></c><c r=\"B{i + 2}\"><v>{value}</v></c></row>"))) + "</sheetData>";
    }

    /// <summary>
    /// A workbook whose sheets have charts. The sheet of <paramref name="sheets"/> at an index has the content and the charts at the same index; a chart sheet needs no content.
    /// </summary>
    internal static byte[] Package(IReadOnlyList<TestSheet> sheets, IReadOnlyList<string> contents, IReadOnlyList<IReadOnlyList<TestChart>> charts, params TestWorkbookPart[] parts)
    {
        var entries = new List<TestPackageEntry>();
        var sheetParts = new List<byte[]>();
        int chartNumber = 0;
        for (int i = 0; i < sheets.Count; i++)
        {
            bool isChartSheet = sheets[i].Kind == "chartsheet";
            string drawing = charts[i].Count > 0 ? "<drawing r:id=\"rId1\"/>" : string.Empty;
            string root = isChartSheet ? "chartsheet" : "worksheet";
            sheetParts.Add(WorkbookTestPackages.Utf8("<" + root + " xmlns=\"" + SheetPackages.Main + "\" xmlns:r=\"" + SheetPackages.Relationships + "\">"
                + (isChartSheet ? "<sheetViews><sheetView workbookViewId=\"0\"/></sheetViews>" : contents[i]) + drawing + "</" + root + ">"));
            if (charts[i].Count == 0)
            {
                continue;
            }

            int number = i + 1;
            entries.Add(new TestPackageEntry(
                "xl/" + root + "s/_rels/sheet" + number + ".xml.rels", null, Links(("rId1", RelationshipsType + "drawing", "../drawings/drawing" + number + ".xml"))));
            StringBuilder xml = new StringBuilder("<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"")
                .Append(SheetPackages.Relationships).Append("\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\">");
            var links = new List<(string Id, string Type, string Target)>();
            foreach (TestChart chart in charts[i])
            {
                string id = "rId" + (links.Count + 1);
                chartNumber++;
                string name = (chart.IsExtended ? "chartEx" : "chart") + chartNumber + ".xml";
                string uri = chart.IsExtended ? "http://schemas.microsoft.com/office/drawing/2014/chartex" : "http://schemas.openxmlformats.org/drawingml/2006/chart";
                string prefix = chart.IsExtended ? "cx" : "c";
                links.Add((id, chart.IsExtended ? "http://schemas.microsoft.com/office/2014/relationships/chartEx" : RelationshipsType + "chart", "../charts/" + name));
                entries.Add(new TestPackageEntry("xl/charts/" + name, chart.IsExtended ? ExtendedChartType : ChartType, WorkbookTestPackages.Utf8(chart.Part)));
                if (chart.UserShapes is { } shapes)
                {
                    string drawingName = "chartDrawing" + chartNumber + ".xml";
                    entries.Add(new TestPackageEntry("xl/drawings/" + drawingName, "application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml", WorkbookTestPackages.Utf8(shapes)));
                    entries.Add(new TestPackageEntry("xl/charts/_rels/" + name + ".rels", null, Links(("rId1", RelationshipsType + "chartUserShapes", "../drawings/" + drawingName))));
                }

                string frame = "<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\"" + (links.Count + 1) + "\" name=\"" + chart.Name + "\" descr=\"About " + chart.Name + "\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>"
                    + "<xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm><a:graphic><a:graphicData uri=\"" + uri + "\"><" + prefix + ":chart xmlns:" + prefix + "=\"" + uri + "\" r:id=\"" + id
                    + "\"/></a:graphicData></a:graphic></xdr:graphicFrame>";
                if (chart.IsExtended)
                {
                    frame = "<mc:AlternateContent><mc:Choice xmlns:cx1=\"http://schemas.microsoft.com/office/drawing/2015/9/8/chartex\" Requires=\"cx1\">" + frame
                        + "</mc:Choice><mc:Fallback><xdr:sp macro=\"\" textlink=\"\"><xdr:nvSpPr><xdr:cNvPr id=\"0\" name=\"\"/><xdr:cNvSpPr/></xdr:nvSpPr></xdr:sp></mc:Fallback></mc:AlternateContent>";
                }

                string element = chart.Anchor[1..chart.Anchor.IndexOf('>', StringComparison.Ordinal)];
                xml.Append(chart.Anchor).Append(frame).Append("<xdr:clientData/></").Append(element).Append('>');
            }

            entries.Add(new TestPackageEntry("xl/drawings/drawing" + number + ".xml", DrawingType, WorkbookTestPackages.Utf8(xml.Append("</xdr:wsDr>").ToString())));
            entries.Add(new TestPackageEntry("xl/drawings/_rels/drawing" + number + ".xml.rels", null, Links([.. links])));
        }

        return WorkbookTestPackages.Package(sheets: sheets, worksheetParts: sheetParts, extraEntries: entries, extraParts: parts);
    }

    /// <summary>A workbook with one worksheet named Data that has one chart.</summary>
    internal static byte[] OneChart(string part, string? rows = null, bool isExtended = false, string? anchor = null, params TestWorkbookPart[] parts)
    {
        return Package([new TestSheet("Data")], [rows ?? Rows(10, 20, 30)], [[new TestChart("Chart 1", anchor ?? TwoCells(3, 1, 9, 16), part, isExtended)]], parts);
    }

    private static string Corner(string name, int column, long columnOffset, int row, long rowOffset)
    {
        return "<xdr:" + name + "><xdr:col>" + column + "</xdr:col><xdr:colOff>" + columnOffset + "</xdr:colOff><xdr:row>" + row + "</xdr:row><xdr:rowOff>" + rowOffset + "</xdr:rowOff></xdr:" + name + ">";
    }

    private static byte[] Links(params (string Id, string Type, string Target)[] links)
    {
        return WorkbookTestPackages.Utf8("<Relationships xmlns=\"" + PackageRelationships + "\">" + string.Concat(links.Select(static link =>
            "<Relationship Id=\"" + link.Id + "\" Type=\"" + link.Type + "\" Target=\"" + link.Target + "\"/>")) + "</Relationships>");
    }
}
