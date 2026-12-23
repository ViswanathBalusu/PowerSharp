// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Tables;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Tests.Conversion.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Tables;

[TestClass]
[Requirement("FR-IMP-332")]
public sealed class CellAssignerTests
{
    [TestMethod]
    public void Lines_GoToTheCellWithTheirCenter()
    {
        using TextPage page = new TextPage().Grid().Cells(TablePage.Texts);

        Assert.AreEqual(string.Join('|', TablePage.Texts), Assign(page));
    }

    [TestMethod]
    public void CellsWithOneLineEach_AreSeparatedThoughTheGapsAreNarrow()
    {
        // "abcdefghijklmnopq" ends 85 points after its start, 15 before the next text: less than the three ems that separate lines.
        using TextPage page = new TextPage().Grid().Cells("abcdefghijklmnopq", "abcdefghijklmnopq", "c", "d", "e", "f", "g", "h", "i");

        Assert.AreEqual("abcdefghijklmnopq|abcdefghijklmnopq|c|d|e|f|g|h|i", Assign(page));
    }

    [TestMethod]
    public void TextsOnOneBaselineOfACell_AreOneLine()
    {
        using TextPage page = new TextPage().Grid().Cells(TablePage.Texts).Text(170, 113, 10, "far");

        Assert.StartsWith("Name far|First|", Assign(page)!);
    }

    [TestMethod]
    [DataRow(190.0, 113.0, DisplayName = "A vertical line")]
    [DataRow(150.0, 122.5, DisplayName = "A horizontal line")]
    [DataRow(90.0, 113.0, DisplayName = "The left side")]
    [DataRow(390.0, 133.0, DisplayName = "The right side")]
    [DataRow(150.0, 102.5, DisplayName = "The top")]
    public void ALineAcrossAGridLine_RejectsTheGrid(double x, double y)
    {
        using TextPage page = new TextPage().Grid().Cells("", "", "", "a", "b", "c", "d", "e", "f").Text(x, y, 10, "crosses");

        Assert.IsNull(Assign(page));
    }

    [TestMethod]
    [DataRow("a", "b", "c", "d", "", true)]
    [DataRow("a", "b", "c", "d", "e", false)]
    public void FewerThanHalfOfTheCellsWithText_RejectTheGrid(string a, string b, string c, string d, string e, bool isRejected)
    {
        using TextPage page = new TextPage().Grid().Cells(a, b, c, d, e);

        Assert.AreEqual(isRejected, Assign(page) is null);
    }

    [TestMethod]
    public void TurnedTextInACell_RejectsTheGrid()
    {
        using TextPage page = new TextPage().Grid().Cells(TablePage.Texts).Text(180, 117, 5, "up", angle: 270);

        Assert.IsNull(Assign(page));
    }

    [TestMethod]
    public void TextBesideTheGrid_StaysOutside()
    {
        string[] texts = [.. TablePage.Texts];
        texts[2] = "a longer heading";
        using TextPage page = new TextPage().Grid().Cells(texts).Text(75, 113, 10, "left").Text(405, 113, 10, "right");

        AssignedText text = Run(page)!;
        HashSet<GlyphBox> taken = [.. text.Cells.SelectMany(static cell => cell).SelectMany(static part => part.Glyphs)];

        Assert.AreEqual(string.Join('|', texts), Join(text));
        Assert.AreEqual("left|right", string.Join('|', text.Lines.SelectMany(line => CellAssigner.GetRest(line, taken)).Select(static part => part.Text)));
    }

    private static string? Assign(TextPage page)
    {
        return Run(page) is { } text ? Join(text) : null;
    }

    private static string Join(AssignedText text)
    {
        return string.Join('|', text.Cells.Select(static cell => string.Join('/', cell.Select(static line => line.Text))));
    }

    private static AssignedText? Run(TextPage page)
    {
        ILookup<bool, TextLine> lines = page.BuildLines().ToLookup(static line => line.Frame.Angle == 0);
        return new CellAssigner(lines[true], lines[false], new WorkBudget(page.Guard)).Assign(page.Grids().Single());
    }
}
