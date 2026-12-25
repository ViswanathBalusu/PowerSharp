// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Accuracy;

/// <summary>
/// The accuracy of the detection of ruled tables on the pages of <c>corpus/pdf/tables/manifest.json</c>, whose cells are annotated (T31.18.05, TR-IMP-009). A cell that is found counts
/// when its table has a cell with the same row, column, spans and text. Precision is the share of the cells found that count, and recall the share of the annotated cells that were found
/// so; a table on a page without tables lowers the precision.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-009")]
public sealed class TableDetectionAccuracyTests
{
    private const double MinPrecision = 0.90;
    private const double MinRecall = 0.80;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void CellsOfRuledTables_AreFoundWithTheRequiredPrecisionAndRecall()
    {
        int right = 0, found = 0, annotated = 0;
        List<string> report = [];
        foreach ((string name, Cell[][] expected, byte[] pdf) in Pages())
        {
            using var presentation = Presentation.Create();
            Slide slide = TaggedFile.ImportFile(presentation, pdf, new PdfImportOptions { DetectTables = true, DetectUnruledTables = false }).Slides[0];
            Cell[][] actual = [.. slide.Shapes.Descendants().OfType<Table>().Select(Cells)];
            int matched = Match(expected, actual);
            (int cells, int truth) = (actual.Sum(static table => table.Length), expected.Sum(static table => table.Length));
            report.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: {matched} right of {cells} found and {truth} annotated"));
            right += matched;
            found += cells;
            annotated += truth;
        }

        double precision = (double)right / found;
        double recall = (double)right / annotated;
        report.Add(string.Create(CultureInfo.InvariantCulture, $"precision {precision:0.000}, recall {recall:0.000}"));
        string text = string.Join(Environment.NewLine, report);
        TestContext.WriteLine(text);

        Assert.IsGreaterThanOrEqualTo(MinPrecision, precision, text);
        Assert.IsGreaterThanOrEqualTo(MinRecall, recall, text);
    }

    // Each annotated table takes the table found that has most of its cells, and no table is taken twice.
    private static int Match(Cell[][] expected, Cell[][] actual)
    {
        List<Cell[]> left = actual.ToList();
        int matched = 0;
        foreach (Cell[] table in expected)
        {
            if (left.MaxBy(candidate => candidate.Intersect(table).Count()) is { } best)
            {
                matched += best.Intersect(table).Count();
                left.Remove(best);
            }
        }

        return matched;
    }

    private static Cell[] Cells(Table table)
    {
        return
        [
            .. table.Rows.SelectMany((row, r) => row.Cells.Select((cell, c) => (Cell: cell, Row: r, Column: c)))
                .Where(static place => ReferenceEquals(place.Cell.MergeOrigin, place.Cell))
                .Select(static place => new Cell(place.Row, place.Column, place.Cell.RowSpan, place.Cell.ColumnSpan, Normalize(place.Cell.TextBody?.GetPlainText()))),
        ];
    }

    private static string Normalize(string? text)
    {
        return string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static List<(string Name, Cell[][] Tables, byte[] Pdf)> Pages()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        string path = Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "corpus", "pdf", "tables", "manifest.json");
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        return
        [
            .. json.RootElement.GetProperty("files").EnumerateArray().Select(static file => (
                file.GetProperty("name").GetString()!,
                file.GetProperty("tables").EnumerateArray().Select(static table => table.EnumerateArray().Select(static cell => new Cell(
                    cell.GetProperty("row").GetInt32(),
                    cell.GetProperty("column").GetInt32(),
                    cell.GetProperty("rowSpan").GetInt32(),
                    cell.GetProperty("columnSpan").GetInt32(),
                    cell.GetProperty("text").GetString()!)).ToArray()).ToArray(),
                file.GetProperty("pdf").GetBytesFromBase64())),
        ];
    }

    private sealed record Cell(int Row, int Column, int RowSpan, int ColumnSpan, string Text);
}
