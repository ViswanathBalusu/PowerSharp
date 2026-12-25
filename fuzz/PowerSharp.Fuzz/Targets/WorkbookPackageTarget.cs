// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The embedded workbook of a chart (spec 16 sections 6.6 and 8.3, TR-CHM-018): the input is the package that replaces the workbook of a chart,
/// whose formulas are then recalculated and whose caches are written. What is refused is refused with an exception of the library.
/// </summary>
internal sealed class WorkbookPackageTarget : IFuzzTarget
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly byte[] s_deck = Deck();

    public string Name => "workbook-package";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed("<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>a</t></is></c><c r=\"B1\"><v>1</v></c></row>"),
        Seed("<row r=\"1\"><c r=\"A1\"><v>2</v></c><c r=\"B1\"><f>SUM(A1:A3)*2</f><v>4</v></c></row><row r=\"2\"><c r=\"A2\"><f>B1+A2</f></c></row>"),
    ];

    public IReadOnlyList<string> Dictionary { get; } = ["<row r=\"", "<c r=\"", "<v>", "<f>", "XFD1048576", "1E400", "xl/workbook.xml", "xl/worksheets/sheet1.xml", "[Content_Types].xml"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var options = new LoadOptions { Limits = scope.Limits, TimeProvider = scope.TimeProvider };
        using var presentation = Presentation.Load(new MemoryStream(s_deck, writable: false), options);
        Chart chart = presentation.Slides[0].Shapes.Shapes.OfType<ChartFrame>().First().Chart;
        try
        {
            chart.Data.ReplaceWorkbook(new MemoryStream(input.ToArray(), writable: false));
            _ = chart.Data.GetWorkbook().Recalculate();
            ChartRefreshResult result = chart.Data.Refresh();
            return new FuzzRunResult(result.ReferenceCount, TextInput.Ok);
        }
        catch (Exception exception) when (exception is ChartWorkbookException or ResourceLimitExceededException or CorruptDocumentException)
        {
            return new FuzzRunResult(0, exception.GetType().Name);
        }
    }

    private static byte[] Deck()
    {
        using var presentation = Presentation.Create();
        var bounds = new Rect2D(default, default, new Primitives.Length(3_000_000), new Primitives.Length(2_000_000));
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, bounds);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static byte[] Seed(string rows)
    {
        var result = new MemoryStream();
        using (var archive = new ZipArchive(result, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/></Types>");
            Add("_rels/.rels", "<Relationships xmlns=\"" + Relationships + "\"><Relationship Id=\"r1\" Type=\"" + Office + "/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/workbook.xml", "<workbook xmlns=\"" + Main + "\" xmlns:r=\"" + Office + "\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"" + Relationships + "\"><Relationship Id=\"r1\" Type=\"" + Office + "/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Add("xl/worksheets/sheet1.xml", "<worksheet xmlns=\"" + Main + "\"><sheetData>" + rows + "</sheetData></worksheet>");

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
}
