// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html;
using PowerSharp.Import.Pdf;
using PowerSharp.Shapes;
using PowerSharp.Smoke.Scenarios;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;

namespace PowerSharp.Aot.Smoke;

/// <summary>The import step of the NativeAOT smoke app (T31.30.04, NFR-IMP-009): a PDF file, an HTML document and a workbook become slides, and their views become JSON.</summary>
internal static class ImportSmoke
{
    public static bool Run(ISmokeHost host)
    {
        return Step(host, "import-pdf", ImportPdf) && Step(host, "import-html", ImportHtml) && Step(host, "import-workbook", ImportWorkbook);
    }

    private static bool Step(ISmokeHost host, string name, Action<Presentation> step)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            using var presentation = Presentation.Create();
            step(presentation);
            using var file = new MemoryStream();
            presentation.Save(file, DocumentFormat.Pptx);
            Require(file.Length > 0, "The deck is empty.");
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE {name} PASS {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
            return true;
        }
#pragma warning disable CA1031 // The smoke app reports any failure of a step.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            host.WriteLine("SMOKE " + name + " FAIL " + exception);
            return false;
        }
    }

    private static void ImportPdf(Presentation presentation)
    {
        const string Content = "1 0 0 rg 10 10 20 20 re f BT /F1 12 Tf 10 60 Td (Imported) Tj ET";
        byte[] file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj << /Pages 2 0 R >> endobj 2 0 obj << /Kids [3 0 R] /MediaBox [0 0 200 100] >> endobj "
            + "3 0 obj << /Type /Page /Contents 4 0 R /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >> >> >> >> endobj "
            + $"4 0 obj << /Length {Content.Length} >> stream\n{Content}\nendstream endobj trailer << /Root 1 0 R >>");
        using var stream = new MemoryStream(file);
        Require(PdfImporter.Inspect(stream).ToJson().Contains("\"pageCount\"", StringComparison.Ordinal), "The PDF file was not described.");
        PdfImportResult result = PdfImporter.ImportPages(presentation, file);
        Require(result.Slides[0].Shapes.Shapes.OfType<AutoShape>().Any(static shape => shape.TextBody?.GetPlainText() == "Imported"), "The text of the PDF file is missing.");
        Require(result.Report.ToJson().Contains("page:1", StringComparison.Ordinal), "The report has no page.");
    }

    private static void ImportHtml(Presentation presentation)
    {
        HtmlSlidesImportResult result = HtmlImporter.ImportSlides(
            presentation, "<style>p { color: #204060 }</style><h1>Plan</h1><p>We <b>grow</b>.</p><ul><li>One</li></ul><table><tr><td>A</td><td>B</td></tr></table><h1>End</h1>");
        Require(result.Slides.Count == 2 && result.Slides[0].Shapes.Shapes.OfType<Table>().Any(), "The HTML document did not become two slides with a table.");
    }

    private static void ImportWorkbook(Presentation presentation)
    {
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Package = "http://schemas.openxmlformats.org/package/2006/";
        const string Types = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
        using var file = new MemoryStream();
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add("[Content_Types].xml", $"<Types xmlns=\"{Package}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{Types}sheet.main+xml\"/><Override PartName=\"/xl/sheet1.xml\" ContentType=\"{Types}worksheet+xml\"/></Types>");
            Add("_rels/.rels", $"<Relationships xmlns=\"{Package}relationships\"><Relationship Id=\"r1\" Type=\"{Office}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{Package}relationships\"><Relationship Id=\"r1\" Type=\"{Office}/worksheet\" Target=\"sheet1.xml\"/></Relationships>");
            Add("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Add("xl/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>North</v></c><c r=\"B1\"><v>12</v></c></row></sheetData></worksheet>");

            void Add(string path, string text)
            {
                using var writer = new StreamWriter(archive.CreateEntry(path).Open());
                writer.Write(text);
            }
        }

        file.Position = 0;
        using var workbook = Workbook.Open(file);
        Require(workbook.Describe().ToJson().Contains("\"Data\"", StringComparison.Ordinal), "The workbook was not described.");
        WorkbookTableImportResult table = WorkbookImporter.ImportTable(presentation.Slides.Add(presentation.Layouts[^1]).Shapes.Shapes, workbook, "Data!A1:B1");
        Require(table.Table.Rows.Count == 1, "The table has not the row of the workbook.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
