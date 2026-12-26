// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Import.Html;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Api;

/// <summary>
/// T31.30.04: each of the three importers stops within 50 ms after it is cancelled, wherever it is. An import is cancelled at several points of its time. A computer that does other things at the moment
/// can only make the measured time longer, so a point is measured again when it is over the budget, and its shortest time counts.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-IMP-010")]
public sealed class CancellationLatencyTests
{
    private const int Attempts = 8;

    private static readonly TimeSpan s_budget = TimeSpan.FromMilliseconds(50);
    private static readonly double[] s_points = [0.02, 0.2, 0.4, 0.6, 0.8, 0.95];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Pdf_StopsWithin50Milliseconds()
    {
        // One page, so that the check between pages does not help.
        var content = new StringBuilder("0 g ");
        for (int i = 0; i < 15_000; i++)
        {
            _ = content.Append(CultureInfo.InvariantCulture, $"{i % 190} {i % 90} m {(i % 190) + 5} {(i % 90) + 5} l {i % 190} {(i % 90) + 5} l f ");
        }

        byte[] file = PdfPagesFile.Create(content.ToString());
        Check(token =>
        {
            using var presentation = Presentation.Create();
            _ = PdfImporter.ImportPages(presentation, file, null, token);
        });
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Html_StopsWithin50Milliseconds()
    {
        var html = new StringBuilder("<style>p.lead { color: #204060 } td { padding: 2px }</style>");
        for (int i = 0; i < 900; i++)
        {
            _ = html.Append(CultureInfo.InvariantCulture, $"<h1>Part {i}</h1><p class=lead>Text with <b>bold {i}</b> words.</p><ul><li>One<li>Two</ul><table><tr><td>A<td>{i}</table>");
        }

        string document = html.ToString();
        Check(token =>
        {
            using var presentation = Presentation.Create();
            _ = HtmlImporter.ImportSlides(presentation, document, new HtmlSlideImportOptions { Content = new HtmlImportOptions { Limits = HtmlImportLimits.Default with { MaxSlides = 10_000 } } }, token);
        });
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Workbook_StopsWithin50Milliseconds()
    {
        byte[] file = MakeWorkbook(60_000);
        Check(token =>
        {
            using var stream = new MemoryStream(file, writable: false);
            using var workbook = Workbook.Open(stream, null, token);
            _ = workbook.GetCell("Data!A1").FormattedText;
        });
    }

    private static byte[] MakeWorkbook(int rows)
    {
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Package = "http://schemas.openxmlformats.org/package/2006/";
        const string Types = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
        var sheet = new StringBuilder();
        for (int i = 1; i <= rows; i++)
        {
            _ = sheet.Append(CultureInfo.InvariantCulture, $"<row r=\"{i}\"><c r=\"A{i}\"><v>{i}</v></c><c r=\"B{i}\" t=\"str\"><v>text {i}</v></c><c r=\"C{i}\"><v>{i}.5</v></c></row>");
        }

        using var file = new MemoryStream();
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add("[Content_Types].xml", $"<Types xmlns=\"{Package}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{Types}sheet.main+xml\"/><Override PartName=\"/xl/sheet1.xml\" ContentType=\"{Types}worksheet+xml\"/></Types>");
            Add("_rels/.rels", $"<Relationships xmlns=\"{Package}relationships\"><Relationship Id=\"r1\" Type=\"{Office}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{Package}relationships\"><Relationship Id=\"r1\" Type=\"{Office}/worksheet\" Target=\"sheet1.xml\"/></Relationships>");
            Add("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Add("xl/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><sheetData>{sheet}</sheetData></worksheet>");

            void Add(string path, string text)
            {
                using var writer = new StreamWriter(archive.CreateEntry(path).Open());
                writer.Write(text);
            }
        }

        return file.ToArray();
    }

    private void Check(Action<CancellationToken> import)
    {
        // The first run compiles the code, the shortest of the others says how long an import takes.
        import(CancellationToken.None);
        TimeSpan whole = TimeSpan.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long start = Stopwatch.GetTimestamp();
            import(CancellationToken.None);
            TimeSpan time = Stopwatch.GetElapsedTime(start);
            whole = time < whole ? time : whole;
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The whole import: {whole.TotalMilliseconds:0} ms"));

        int measured = 0;
        var late = new List<string>();
        foreach (double point in s_points)
        {
            TimeSpan? best = null;
            for (int attempt = 0; attempt < Attempts && (best is null || best > s_budget); attempt++)
            {
                TimeSpan? latency = Measure(import, whole * point, out TimeSpan time);
                whole = latency is null && time < whole ? time : whole;
                best = latency is not null && (best is null || latency < best) ? latency : best;
            }

            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Cancelled at {point:0%}: {best?.TotalMilliseconds:0.0} ms"));
            measured += best is null ? 0 : 1;
            if (best > s_budget)
            {
                late.Add(string.Create(CultureInfo.InvariantCulture, $"{best.Value.TotalMilliseconds:0} ms at {point:0%}"));
            }
        }

        Assert.IsGreaterThanOrEqualTo(3, measured, "The imports ended before they were cancelled.");
        Assert.IsEmpty(late, string.Join(", ", late));
    }

    // The time from the cancellation to the end of the import, or null when it had ended before. The other time is that of the whole run.
    private static TimeSpan? Measure(Action<CancellationToken> import, TimeSpan delay, out TimeSpan time)
    {
        using var cancellation = new CancellationTokenSource();
        Task<(long Start, long End, bool Cancelled)> run = Task.Factory.StartNew(
            () =>
            {
                long start = Stopwatch.GetTimestamp();
                try
                {
                    import(cancellation.Token);
                    return (Start: start, End: Stopwatch.GetTimestamp(), Cancelled: false);
                }
                catch (OperationCanceledException)
                {
                    return (Start: start, End: Stopwatch.GetTimestamp(), Cancelled: true);
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Thread.Sleep(delay);
        long cancelled = Stopwatch.GetTimestamp();
        cancellation.Cancel();
        (long started, long ended, bool wasCancelled) = run.GetAwaiter().GetResult();
        time = Stopwatch.GetElapsedTime(started, ended);
        return wasCancelled ? Stopwatch.GetElapsedTime(cancelled, ended) : null;
    }
}
