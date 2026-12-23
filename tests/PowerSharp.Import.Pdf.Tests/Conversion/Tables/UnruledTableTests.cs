// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Import.Pdf.Tests.Fixtures.TaggedFile;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Tables;

/// <summary>Tests of tables without lines (T31.22.04), and of ruled ones that are open at the sides.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class UnruledTableTests
{
    // Texts at the places of the columns, 14 points from row to row. A minus sign in front of a place aligns the text to the right.
    private static string Rows(double[] columns, params string[] rows)
    {
        return string.Concat(rows.SelectMany((row, i) => row.Split('|').Select((text, k) => text.Length == 0 ? string.Empty
            : Show(null, columns[k] < 0 ? -columns[k] - (5 * text.Length) : columns[k], 250 - (14 * i), text))));
    }

    private static string Describe(string content, bool isOn = true, bool ruled = false)
    {
        using var presentation = Presentation.Create();
        Slide slide = ImportFile(presentation, Create(content, E("Document")), new PdfImportOptions { DetectUnruledTables = isOn, DetectTables = ruled }).Slides[0];
        return string.Join('#', slide.Shapes.Shapes.Select(static shape => shape switch
        {
            Table table => string.Join('/', table.Rows.Select(static row => string.Join('|', row.Cells.Select(static cell => cell.TextBody?.GetPlainText())))),
            AutoShape { IsTextBox: true } => "text",
            _ => shape.Name.Split(' ')[0],
        }));
    }

    [TestMethod]
    [Requirement("FR-IMP-334")]
    public void AlignedTexts_AreATable()
    {
        double[] columns = [10, -150, 200];
        Assert.AreEqual("Name|Count|Unit/apples|12|kg/pears|5|kg/nuts|120|g", Describe(Rows(columns, "Name|Count|Unit", "apples|12|kg", "pears|5|kg", "nuts|120|g")));
        Assert.AreEqual("a|b|c/d||f/g|h|i", Describe(Rows([10, 60, 110], "a|b|c", "d||f", "g|h|i")));
    }

    [TestMethod]
    [Requirement("FR-IMP-334")]
    public void TheTable_HasNoLinesAndNoFills()
    {
        using var presentation = Presentation.Create();
        byte[] file = Create(Rows([10, 100], "a|b", "c|d", "e|f"), E("Document"));
        Table table = ImportFile(presentation, file, new PdfImportOptions { DetectUnruledTables = true }).Slides[0].Shapes.Shapes.OfType<Table>().Single();
        foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
        {
            Assert.IsTrue(cell.Format is { BorderLeft: null, BorderTop: null, BorderRight: null, BorderBottom: null });
        }

        Assert.AreEqual(14, table.Rows[1].Height.ToPoints(), 0.01);
    }

    [TestMethod]
    [Requirement("FR-IMP-334")]
    public void TheNextLineOfACell_StaysInIt()
    {
        string content = Show(null, 10, 250, "a") + Show(null, 60, 250, "first") + Show(null, 60, 238, "second") + Show(null, 10, 218, "b") + Show(null, 60, 218, "third") + Show(null, 10, 198, "c") + Show(null, 60, 198, "fourth");
        Assert.AreEqual("a|first second/b|third/c|fourth", Describe(content).ReplaceLineEndings(" "));
    }

    [TestMethod]
    [Requirement("FR-IMP-334")]
    public void OtherText_StaysText()
    {
        string content = Show(null, 10, 290, "A heading over the table, which is long") + Rows([10, 100], "a|b", "c|d", "e|f") + Show(null, 10, 180, "And a sentence that is below it.");
        Assert.AreEqual("text#a|b/c|d/e|f#text", Describe(content));
    }

    [TestMethod]
    [Requirement("FR-IMP-334")]
    [DataRow("a|b", "c|d", DisplayName = "Two rows")]
    [DataRow("1.|first", "2.|second", "3.|third", DisplayName = "A list")]
    [DataRow("it was the best of|times it was the worst", "of times it was the|age of wisdom it was", "the age of foolishness|it was the epoch of", "belief it was the epoch|of incredulity it was", DisplayName = "Prose in two columns")]
    public void WhatOnlyLooksLikeATable_IsNone(params string[] rows)
    {
        Assert.DoesNotContain("|", Describe(Rows([10, 180], rows)));
    }

    [TestMethod]
    [Requirement("FR-IMP-334")]
    public void GapsAndPlacesThatDoNotFit_MakeNoTable()
    {
        Assert.DoesNotContain("|", Describe(Rows([10, 100], "a|b", "c|d", "e|f"), isOn: false));
        Assert.DoesNotContain("|", Describe(Rows([10, 22], "ab|cd", "ef|gh", "ij|kl")), "2 points between the columns.");
        string ragged = string.Concat(Enumerable.Range(0, 4).Select(static i => Show(null, 10, 250 - (14 * i), "a") + Show(null, 100 + (i * i * 7), 250 - (14 * i), new string('b', 1 + (3 * i % 5)))));
        Assert.DoesNotContain("|", Describe(ragged));
    }

    [TestMethod]
    [Requirement("FR-IMP-330")]
    public void LinesBetweenTheRows_AreBordersOfTheTable()
    {
        const string Lines = "1 w 5 262 m 150 262 l 5 246 m 150 246 l 5 215 m 150 215 l S ";
        Assert.AreEqual("a|b/c|d/e|f", Describe(Lines + Rows([10, 100], "a|b", "c|d", "e|f"), ruled: true));
    }

    [TestMethod]
    [Requirement("FR-IMP-330")]
    public void ARuledTableThatIsOpenAtTheSides_IsFound()
    {
        const string Lines = "1 w 5 262 m 150 262 l 5 246 m 150 246 l 5 230 m 150 230 l 80 262 m 80 230 l S ";
        Assert.AreEqual("a|b/c|d", Describe(Lines + Rows([10, 100], "a|b", "c|d"), isOn: false, ruled: true));
    }

    [TestMethod]
    public void ManyRowsOfManyTexts_TakeLittleTime()
    {
        string content = string.Concat(Enumerable.Range(0, 200).Select(static i => string.Concat(Enumerable.Range(0, 40).Select(k => FormattableString.Invariant($"BT /F 1 Tf {5 + (k * 9)} {295 - (i * 1.4):0.#} Td (x) Tj ET ")))));
        Assert.AreEqual(200, Describe(content).Split('/').Length);
    }
}
