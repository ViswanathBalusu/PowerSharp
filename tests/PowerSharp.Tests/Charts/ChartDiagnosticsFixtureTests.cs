// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Charts;

/// <summary>T16.29.04, FR-CHM-907: a file raises every code of spec 16 section 8.1 through the public API, and the report tells the part and the place in it.</summary>
[TestClass]
[Requirement("FR-CHM-907")]
public sealed partial class ChartDiagnosticsFixtureTests
{
    private const string Numbers = "<c:val><c:numRef><c:f>Sheet1!$B$2:$B$3</c:f><c:numCache>";

    private static readonly SortedDictionary<string, Func<IReadOnlyList<Diagnostic>>> s_fixtures = new(StringComparer.Ordinal)
    {
        ["PS1601"] = static () => Read(new ChartDeck { Target = "../charts/missing.xml" }),
        ["PS1602"] = static () => Read(Bars("<c:gapWidth val=\"x\"/>")),
        ["PS1603"] = static () => Read(Bars(ChartDeck.Series)),
        ["PS1604"] = static () => Read(new ChartDeck { PlotArea = "<c:barChart>" + ChartDeck.Series + "<c:axId val=\"1\"/><c:axId val=\"9\"/></c:barChart>" + ChartDeck.Axes }),
        ["PS1605"] = static () => Read(Values("<c:ptCount val=\"1\"/><c:pt idx=\"4\"><c:v>1</c:v></c:pt>")),
        ["PS1606"] = static () => Read(Values("<c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>n/a</c:v></c:pt>")),
        ["PS1607"] = static () => Open(static _ => [1, 2, 3]),
        ["PS1608"] = static () => Open(static _ => WorkbookTestPackages.BinaryWorkbook()),
        ["PS1609"] = Link,
        ["PS1610"] = static () => Recalculate("<c r=\"F9\"><f>WEBSERVICE(\"a\")</f><v>1</v></c>"),
        ["PS1611"] = static () => Recalculate("<c r=\"F9\"><f>G9</f><v>1</v></c><c r=\"G9\"><f>F9</f><v>1</v></c>"),
        ["PS1612"] = SaveStale,
        ["PS1613"] = static () => Open(static file => Edit(file, "xl/workbook.xml", static text => WithDates().Replace(text, "<workbookPr date1904=\"1\"/>", 1))),
        ["PS1614"] = static () => Open(static file => Edit(file, "xl/styles.xml", static text => FirstFormat().Replace(Root().Replace(text, "$0<numFmts count=\"1\"><numFmt numFmtId=\"200\" formatCode=\"0;0;0;0;0\"/></numFmts>", 1), "${1}200", 1))),
        ["PS1615"] = SaveExtended,
        ["PS1616"] = static () => Read(ChartDeck.Extended("spiral")),
        ["PS1617"] = static () => Read(Bars("<c:dLbls><c:dLblPos val=\"bestFit\"/><c:showVal val=\"1\"/></c:dLbls>")),
        ["PS1618"] = static () => Read(new ChartDeck { Space = "<c:style val=\"200\"/><c:chart><c:plotArea><c:layout/></c:plotArea></c:chart>" }),
        ["PS1620"] = static () => Recalculate("<c r=\"F9\"><f>1+</f><v>1</v></c>"),
        ["PS1622"] = SaveGrownTable,
        ["PS1623"] = static () => Open(static file => Edit(file, "xl/workbook.xml", static text => text.Replace("</workbook>", "<calcPr iterate=\"1\"/></workbook>", StringComparison.Ordinal))),
        ["PS1624"] = static () => Read(new ChartDeck { Space = "<c:chart><c:plotArea>" + new ChartDeck().PlotArea + "</c:plotArea><c:legend><c:legendPos val=\"r\"/><c:legendEntry><c:idx val=\"9\"/><c:delete val=\"1\"/></c:legendEntry></c:legend></c:chart>" }),
        ["PS1625"] = static () => Read(Bars("<c:ser><c:idx val=\"1\"/><c:order val=\"1\"/></c:ser>"), new LoadOptions { Limits = ResourceLimits.Server with { MaxChartSeries = 1 } }),
    };

    [GeneratedRegex("<workbookPr[^>]*/>")]
    private static partial Regex WithDates();

    [GeneratedRegex("(<cellXfs[^>]*><xf numFmtId=\")0")]
    private static partial Regex FirstFormat();

    [GeneratedRegex("<styleSheet[^>]*>")]
    private static partial Regex Root();

    [GeneratedRegex(@"^\| (PS16\d\d) ", RegexOptions.Multiline)]
    private static partial Regex Row();

    public static IEnumerable<object[]> Codes => s_fixtures.Keys.Select(static code => new object[] { code });

    [TestMethod]
    [DynamicData(nameof(Codes))]
    public void ACode_IsRaisedWithItsPartAndPlace(string code)
    {
        IReadOnlyList<Diagnostic> reported = s_fixtures[code]();

        Diagnostic? found = reported.FirstOrDefault(diagnostic => diagnostic.Code.Value == code);
        Assert.IsNotNull(found, "reported: " + string.Join(' ', reported.Select(static diagnostic => diagnostic.Code.Value)));
        Assert.IsFalse(string.IsNullOrEmpty(found.Location?.PartName), "the part");
        Assert.IsFalse(string.IsNullOrEmpty(found.Location!.XmlPath), "the place in " + found.Location.PartName);
    }

    [TestMethod]
    public void EveryCodeOfTheSpec_HasAFixture()
    {
        string[] specified = [.. Row().Matches(File.ReadAllText(RepositoryFiles.Path("docs/spec/16-charts-model-data.md"))).Select(static match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(specified, s_fixtures.Keys.ToArray());
    }

    private static ChartDeck Bars(string more)
    {
        return new ChartDeck { PlotArea = "<c:barChart><c:barDir val=\"col\"/>" + ChartDeck.Series + more + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes };
    }

    private static ChartDeck Values(string points)
    {
        return new ChartDeck { PlotArea = "<c:barChart><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + Numbers + points + "</c:numCache></c:numRef></c:val></c:ser>" + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes };
    }

    private static IReadOnlyList<Diagnostic> Read(ChartDeck deck, LoadOptions? options = null)
    {
        foreach (ChartFrame frame in deck.Load(options).Slides[0].Shapes.Descendants().OfType<ChartFrame>())
        {
            _ = frame.Chart;
        }

        return deck.Diagnostics;
    }

    // Loads a deck whose embedded workbook was changed, opens the workbook and reads its sheet.
    private static IReadOnlyList<Diagnostic> Open(Func<byte[], byte[]> change, bool recalculates = false)
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] deck = EditEntry(ChartDeck.Save(DataCharts.Small().Presentation!), static name => name.EndsWith(".xlsx", StringComparison.Ordinal), change);
        Chart chart = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(deck), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } })).Chart;
        ChartWorkbook workbook = chart.Data.GetWorkbook();
        _ = workbook.Worksheets[0][0, 0].NumberFormatCode;
        if (recalculates)
        {
            try
            {
                _ = workbook.Recalculate(new RecalculationOptions { Full = true });
            }
            catch (FormulaCircularReferenceException)
            {
                // The report comes with it.
            }
        }

        return sink.Diagnostics;
    }

    private static IReadOnlyList<Diagnostic> Recalculate(string cells)
    {
        return Open(file => Edit(file, "xl/worksheets/sheet1.xml", text => text.Replace("</sheetData>", "<row r=\"9\">" + cells + "</row></sheetData>", StringComparison.Ordinal)), recalculates: true);
    }

    private static IReadOnlyList<Diagnostic> Link()
    {
        Chart chart = DataCharts.Small();
        chart.Data.LinkExternalWorkbook(new Uri("data/sales.xlsx", UriKind.Relative), new ExternalWorkbookLinkOptions { UpdateChartData = false });
        var sink = new CollectingDiagnosticsSink();
        _ = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(ChartDeck.Save(chart.Presentation!)), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } })).Chart.Data.Refresh();
        return sink.Diagnostics;
    }

    private static IReadOnlyList<Diagnostic> SaveStale()
    {
        Chart chart = DataCharts.Small();
        chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(10.0);
        return Save(chart.Presentation!, new ChartSaveOptions { RefreshStaleCaches = false });
    }

    private static IReadOnlyList<Diagnostic> SaveExtended()
    {
        return Save(ChartDeck.Extended().Load(), new ChartSaveOptions { ExtendedFallback = ExtendedChartFallback.Snapshot });
    }

    private static IReadOnlyList<Diagnostic> SaveGrownTable()
    {
        var presentation = Presentation.Load(new MemoryStream(ChartDeck.Save(DataCharts.Small().Presentation!)));
        _ = ChartDeck.FrameOf(presentation).Chart.Data.AddSeries("West", [5]);
        return Save(presentation, new ChartSaveOptions());
    }

    private static IReadOnlyList<Diagnostic> Save(Presentation presentation, ChartSaveOptions charts)
    {
        var sink = new CollectingDiagnosticsSink();
        _ = ChartDeck.Save(presentation, new SaveOptions { Charts = charts, Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return sink.Diagnostics;
    }

    private static byte[] Edit(byte[] package, string part, Func<string, string> change)
    {
        return EditEntry(package, name => name == part, bytes =>
        {
            string text = Encoding.UTF8.GetString(bytes);
            string changed = change(text);
            Assert.AreNotEqual(text, changed, part);
            return Encoding.UTF8.GetBytes(changed);
        });
    }

    private static byte[] EditEntry(byte[] package, Func<string, bool> isPart, Func<byte[], byte[]> change)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        using (Stream part = zip.Entries.Single(entry => isPart(entry.FullName)).Open())
        {
            using var bytes = new MemoryStream();
            part.CopyTo(bytes);
            byte[] changed = change(bytes.ToArray());
            part.SetLength(0);
            part.Write(changed);
        }

        return stream.ToArray();
    }
}
