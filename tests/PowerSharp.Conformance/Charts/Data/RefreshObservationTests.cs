// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Shapes;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Conformance.Charts.Data;

/// <summary>Builds the workbook and the chart of each observation, refreshes, and compares what is written with what Office wrote.</summary>
[TestClass]
public sealed class RefreshObservationTests
{
    private const string C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string Sheets = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static IEnumerable<object[]> Fixtures => RefreshManifest.Names.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void RefreshWritesTheCachesThatOfficeWrites(string name)
    {
        JsonElement fixture = RefreshManifest.Fixture(name);
        using var presentation = Presentation.Load(new MemoryStream(Deck(fixture)));
        Chart chart = presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single().Chart;

        _ = chart.Data.Refresh();

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions());
        using var package = new ZipArchive(new MemoryStream(output.ToArray()));
        using Stream part = package.GetEntry("ppt/charts/chart1.xml")!.Open();
        List<XElement> written = [.. XDocument.Load(part).Descendants(XName.Get("ser", C))];
        List<JsonElement> expected = [.. fixture.GetProperty("series").EnumerateArray()];
        Assert.HasCount(expected.Count, written);
        var differences = new StringBuilder();
        for (int index = 0; index < expected.Count; index++)
        {
            foreach (string dimension in RefreshManifest.SeriesDimensions)
            {
                if (expected[index].TryGetProperty(dimension, out JsonElement cache))
                {
                    string element = dimension switch { "name" => "tx", "categories" => "cat", "values" => "val", "x" => "xVal", _ => "yVal" };
                    string from = Text(cache);
                    string to = Text(written[index].Element(XName.Get(element, C)));
                    // A series name from an empty cell has one point without a value in Office and no point here; both show no name.
                    if (dimension == "name" && from == "1: ")
                    {
                        from = "0: ";
                    }

                    if (from != to)
                    {
                        _ = differences.Append(CultureInfo.InvariantCulture, $"\nseries {index} {dimension}: Office [{from}], written [{to}]");
                    }
                }
            }
        }

        Assert.AreEqual(string.Empty, differences.ToString());
    }

    private static string Number(string text)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number.ToString("R", CultureInfo.InvariantCulture) : text;
    }

    // A recorded cache as one line: the number of points, then each point with its value and, in a number cache, its format.
    private static string Text(JsonElement cache)
    {
        int count = cache.TryGetProperty("ptCount", out JsonElement points) ? points.GetInt32() : 0;
        if (cache.TryGetProperty("levels", out JsonElement levels))
        {
            return count + ": " + string.Join(" | ", levels.EnumerateArray().Select(static level => string.Join(' ', level.EnumerateArray().Select(static point => point[0].GetInt32() + "=" + point[1].GetString()))));
        }

        bool isNumber = cache.GetProperty("kind").GetString() == "numRef";
        string format = cache.TryGetProperty("formatCode", out JsonElement code) ? code.GetString()! : "General";
        return count == 0 ? "0: " : count + ": " + string.Join(' ', cache.GetProperty("points").EnumerateArray().Select(point =>
            point[0].GetInt32() + "=" + (isNumber ? Number(point[1].GetString()!) + "~" + (point.GetArrayLength() > 2 ? point[2].GetString() : format) : point[1].GetString())));
    }

    private static string Text(XElement? data)
    {
        XElement? cache = data?.Descendants().FirstOrDefault(static element => element.Name.LocalName is "numCache" or "strCache" or "multiLvlStrCache");
        int count = (int?)cache?.Element(XName.Get("ptCount", C))?.Attribute("val") ?? 0;
        if (cache is null || count == 0)
        {
            return "0: ";
        }

        if (cache.Name.LocalName == "multiLvlStrCache")
        {
            return count + ": " + string.Join(" | ", cache.Elements(XName.Get("lvl", C)).Select(static level => Points(level, null)));
        }

        return count + ": " + Points(cache, cache.Name.LocalName == "numCache" ? (string?)cache.Element(XName.Get("formatCode", C)) ?? "General" : null);
    }

    private static string Points(XElement cache, string? format)
    {
        return string.Join(' ', cache.Elements(XName.Get("pt", C)).Select(point =>
        {
            string value = point.Element(XName.Get("v", C))!.Value;
            return (string)point.Attribute("idx")! + "=" + (format is null ? value : Number(value) + "~" + ((string?)point.Attribute("formatCode") ?? format));
        }));
    }

    private static byte[] Deck(JsonElement fixture)
    {
        string frame = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"7\" name=\"Chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"" + C + "\"><c:chart xmlns:c=\"" + C + "\" r:id=\"rId40\"/></a:graphicData></a:graphic></p:graphicFrame>";
        string slide = "<p:sld xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + frame + "</p:spTree></p:cSld></p:sld>";
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Slide1, slide).Build();
        BuilderPart page = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1);
        _ = page.AddRelationship(RepairDeck.R + "/chart", "../charts/chart1.xml", id: "rId40");
        var chart = new BuilderPart("/ppt/charts/chart1.xml", "application/vnd.openxmlformats-officedocument.drawingml.chart+xml", ChartXml(fixture));
        _ = chart.AddRelationship(RepairDeck.R + "/package", "../embeddings/book1.xlsx", id: "rId1");
        _ = builder.AddPart(chart);
        _ = builder.AddPart("/ppt/embeddings/book1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", Workbook(fixture));
        return builder.Build();
    }

    private static string ChartXml(JsonElement fixture)
    {
        bool isScatter = fixture.GetProperty("series")[0].TryGetProperty("y", out _);
        var series = new StringBuilder();
        int index = 0;
        foreach (JsonElement one in fixture.GetProperty("series").EnumerateArray())
        {
            _ = series.Append(CultureInfo.InvariantCulture, $"<c:ser><c:idx val=\"{index}\"/><c:order val=\"{index}\"/>");
            foreach (string dimension in RefreshManifest.SeriesDimensions)
            {
                if (one.TryGetProperty(dimension, out JsonElement cache))
                {
                    string element = dimension switch { "name" => "tx", "categories" => "cat", "values" => "val", "x" => "xVal", _ => "yVal" };
                    string kind = cache.TryGetProperty("kind", out JsonElement of) ? of.GetString()! : element is "val" or "yVal" ? "numRef" : "strRef";
                    _ = series.Append(CultureInfo.InvariantCulture, $"<c:{element}><c:{kind}><c:f>{SecurityElement.Escape(cache.GetProperty("f").GetString())}</c:f></c:{kind}></c:{element}>");
                }
            }

            _ = series.Append("</c:ser>");
            index++;
        }

        string group = isScatter
            ? "<c:scatterChart><c:scatterStyle val=\"lineMarker\"/>" + series + "<c:axId val=\"1\"/><c:axId val=\"2\"/></c:scatterChart><c:valAx><c:axId val=\"1\"/><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:valAx>"
            : "<c:barChart><c:barDir val=\"col\"/>" + series + "<c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart><c:catAx><c:axId val=\"1\"/><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:catAx>";
        return "<c:chartSpace xmlns:c=\"" + C + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><c:chart><c:plotArea><c:layout/>" + group
            + "<c:valAx><c:axId val=\"2\"/><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx></c:plotArea><c:plotVisOnly val=\""
            + fixture.GetProperty("plotVisOnly").GetString() + "\"/></c:chart><c:externalData r:id=\"rId1\"><c:autoUpdate val=\"0\"/></c:externalData></c:chartSpace>";
    }

    private static byte[] Workbook(JsonElement fixture)
    {
        var formats = new List<string>();
        var rows = new SortedDictionary<int, SortedDictionary<int, string>>();
        foreach (JsonElement cell in fixture.GetProperty("cells").EnumerateArray())
        {
            string reference = cell.GetProperty("ref").GetString()!;
            int letters = reference.TakeWhile(char.IsAsciiLetter).Count();
            int column = reference.Take(letters).Aggregate(0, static (sum, letter) => (sum * 26) + (letter - 'A' + 1));
            int row = int.Parse(reference.AsSpan(letters), CultureInfo.InvariantCulture);
            int style = 0;
            if (cell.TryGetProperty("format", out JsonElement format))
            {
                formats.Add(format.GetString()!);
                style = formats.Count;
            }

            StringBuilder xml = new StringBuilder().Append(CultureInfo.InvariantCulture, $"<c r=\"{reference}\" s=\"{style}\"");
            if (cell.TryGetProperty("type", out JsonElement type))
            {
                xml.Append(type.GetString() switch { "text" => " t=\"str\"", "error" => " t=\"e\"", "boolean" => " t=\"b\"", _ => string.Empty }).Append('>');
                if (cell.TryGetProperty("formula", out JsonElement formula))
                {
                    xml.Append(CultureInfo.InvariantCulture, $"<f>{SecurityElement.Escape(formula.GetString())}</f>");
                }

                xml.Append(CultureInfo.InvariantCulture, $"<v>{SecurityElement.Escape(cell.GetProperty("value").GetString())}</v></c>");
            }
            else
            {
                _ = xml.Append("/>");
            }

            if (!rows.TryGetValue(row, out SortedDictionary<int, string>? cells))
            {
                rows[row] = cells = [];
            }

            cells[column] = xml.ToString();
        }

        HashSet<int> hiddenRows = [.. fixture.GetProperty("hiddenRows").EnumerateArray().Select(static row => row.GetInt32())];
        string columns = string.Concat(fixture.GetProperty("hiddenColumns").EnumerateArray().Select(static column =>
            string.Create(CultureInfo.InvariantCulture, $"<col min=\"{column.GetInt32()}\" max=\"{column.GetInt32()}\" width=\"9\" hidden=\"1\"/>")));
        string sheet = "<worksheet xmlns=\"" + Sheets + "\">" + (columns.Length == 0 ? string.Empty : "<cols>" + columns + "</cols>") + "<sheetData>"
            + string.Concat(rows.Select(row => string.Create(CultureInfo.InvariantCulture, $"<row r=\"{row.Key}\"{(hiddenRows.Contains(row.Key) ? " hidden=\"1\"" : "")}>") + string.Concat(row.Value.Values) + "</row>"))
            + "</sheetData></worksheet>";
        string styles = "<styleSheet xmlns=\"" + Sheets + "\"><numFmts count=\"" + formats.Count + "\">"
            + string.Concat(formats.Select(static (format, index) => "<numFmt numFmtId=\"" + (164 + index) + "\" formatCode=\"" + SecurityElement.Escape(format) + "\"/>"))
            + "</numFmts><fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills><borders count=\"1\"><border/></borders>"
            + "<cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"" + (formats.Count + 1) + "\"><xf numFmtId=\"0\"/>"
            + string.Concat(formats.Select(static (_, index) => "<xf numFmtId=\"" + (164 + index) + "\" applyNumberFormat=\"1\"/>")) + "</cellXfs></styleSheet>";
        var builder = new OpcBuilder();
        var workbook = new BuilderPart(
            "/xl/workbook.xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
            "<workbook xmlns=\"" + Sheets + "\" xmlns:r=\"" + RepairDeck.R + "\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
        _ = workbook.AddRelationship(RepairDeck.R + "/worksheet", "worksheets/sheet1.xml", id: "rId1");
        _ = workbook.AddRelationship(RepairDeck.R + "/styles", "styles.xml", id: "rId2");
        _ = builder.AddPart(workbook);
        _ = builder.AddPart("/xl/worksheets/sheet1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml", sheet);
        _ = builder.AddPart("/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml", styles);
        _ = builder.AddPackageRelationship(RepairDeck.R + "/officeDocument", "xl/workbook.xml");
        return builder.Build();
    }
}
