// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Interop;

/// <summary>Tables that this library exports are found in the file again (S31.18): a table, its PDF page and the table made of it.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-IMP-331")]
public sealed class PdfTableRoundTripTests
{
    private const int Rows = 4;
    private const int Columns = 3;

    [TestMethod]
    public void ATable_ComesBack()
    {
        string[] texts =
        [
            "Region", "Sales", "A remark that needs more than one line of its cell", "North", "1,250", "", "South", "98", "Late", "Everywhere together", "", "Total",
        ];
        using Presentation source = CreateDeck();
        Table table = AddTable(source, texts);

        TextPlan plan = Import(source);
        using Presentation result = CreateDeck();
        var found = (Table)plan.Items.Single().AddTo(result.Slides[0].Shapes.Shapes);

        Assert.AreEqual(Rows, found.Rows.Count);
        Assert.AreEqual(Columns, found.Columns.Count);
        for (int row = 0; row < Rows; row++)
        {
            Assert.AreEqual(table.Rows[row].Height.ToPoints(), found.Rows[row].Height.ToPoints(), 0.1);
            for (int column = 0; column < Columns; column++)
            {
                Assert.AreEqual(GetText(table[row, column]), GetText(found[row, column]));
                Assert.AreEqual(table[row, column].ColumnSpan, found[row, column].ColumnSpan);
            }
        }

        for (int column = 0; column < Columns; column++)
        {
            Assert.AreEqual(table.Columns[column].Width.ToPoints(), found.Columns[column].Width.ToPoints(), 0.1);
        }

        Assert.IsTrue(found[1, 1].TextBody!.Paragraphs[0].Properties.Alignment == TextAlignment.Right);
        Assert.IsTrue(found[0, 0].Format.Fill is SolidFill);
        Assert.IsNull(found[1, 0].Format.Fill);
        Assert.AreEqual(1.5, found[1, 0].Format.BorderBottom!.Width!.Value.ToPoints(), 0.01);

        // The second copy is the same as the first one.
        Assert.AreEqual(plan.Items.Single().Text, Import(result).Items.Single().Text);
    }

    private static string GetText(TableCell cell)
    {
        return cell.TextBody is { } body ? string.Join('\n', body.Paragraphs.Select(static paragraph => string.Concat(paragraph.Runs.Select(static run => run.Text)))) : string.Empty;
    }

    private static Table AddTable(Presentation presentation, string[] texts)
    {
        Table table = presentation.Slides[0].Shapes.Shapes.AddTable(Rows, Columns, TestDeck.Box(60, 80, 480, 200), new AddTableOptions
        {
            Style = new NoTableStyle(),
            ColumnWidths = [Length.FromPoints(140), Length.FromPoints(100), Length.FromPoints(240)],
        });
        var line = new LineProperties(Length.FromPoints(1.5), fill: Fill.Solid(ColorSpec.FromSrgb(20, 60, 120)));
        _ = table.MergeCells(new TableRange(3, 0, 1, 2));
        for (int i = 0; i < texts.Length; i++)
        {
            TableCell cell = table[i / Columns, i % Columns];
            CellFormat format = cell.Format;
            format.BorderLeft = format.BorderRight = format.BorderTop = format.BorderBottom = line;
            if (i < Columns)
            {
                format.Fill = Fill.Solid(ColorSpec.FromSrgb(220, 230, 240));
            }

            if (texts[i].Length != 0)
            {
                Paragraph paragraph = cell.EnsureTextBody().Paragraphs[0];
                paragraph.AppendRun(texts[i], new RunProperties { Size = Length.FromPoints(14) });
                paragraph.Properties.Alignment = i % Columns == 1 ? TextAlignment.Right : TextAlignment.Left;
            }
        }

        return table;
    }

    private static Presentation CreateDeck()
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Layouts.Single(static layout => layout.Name == "Blank"));
        return presentation;
    }

    private static TextPlan Import(Presentation presentation)
    {
        byte[] file = TestDeck.Export(presentation, TestDeck.Plain with { Rendering = new RenderOptions { Fonts = TestFonts.Options } }).File;
        DiagnosticsReporter reporter = new(new CollectingDiagnosticsSink());
        LimitGuard guard = new(reporter, CancellationToken.None) { Aggregator = new ImportDiagnosticAggregator(reporter, "test") };
        using var document = new PdfDocument(DocumentOpener.Open(file, null, reporter, guard));
        PdfPage page = document.Pages.Pages.Single();
        var fonts = new PdfFontFactory(document.Store, document.Streams, TestFonts.Provider);
        PageContent content = new ContentInterpreter(document, fonts).Interpret(page);
        List<PageMark> marks = [];
        Flatten(content.Marks, marks);
        PdfMatrix toSlide = PageToSlideTransform.Create(PageGeometry.Read(page, document.Store), 960, 540, PageFit.Stretch);
        return new TextConverter(new TextConversionOptions { FindFont = fonts.FindEditable, DetectTables = true }, guard).Plan(marks, toSlide);
    }

    private static void Flatten(IReadOnlyList<PageMark> marks, List<PageMark> flat)
    {
        foreach (PageMark mark in marks)
        {
            if (mark is GroupMark group)
            {
                Flatten(group.Marks, flat);
            }
            else
            {
                flat.Add(mark);
            }
        }
    }
}
