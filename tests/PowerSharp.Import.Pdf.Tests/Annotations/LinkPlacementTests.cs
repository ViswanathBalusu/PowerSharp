// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Tests.Text;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Annotations;

/// <summary>Tests of <see cref="LinkPlacement"/> (T31.14.06). The text is AAAA at 100, 200: each box is 5 wide, from 198 to 208.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-261")]
public sealed class LinkPlacementTests
{
    private static string Place(PdfRectangle bounds, ImmutableArray<PdfPoint> areas = default, string content = "100 200 Td (AAAA) Tj")
    {
        using PdfContentRun run = TextRun.Open($"BT /F 10 Tf {content} ET");
        var link = new PdfLink(bounds, areas.IsDefault ? [] : areas, PdfLinkKind.External, "http://a.example");
        PlacedLink placed = LinkPlacement.Place([link], run.Page.Marks.OfType<TextMark>()).Single();
        Assert.AreSame(link, placed.Link);
        return placed.IsShape ? "shape" : string.Join(' ', placed.Glyphs.Select(static g => $"{g.First}+{g.Count}"));
    }

    [TestMethod]
    [DataRow(100, 198, 120, 208, "0+4", DisplayName = "All")]
    [DataRow(105, 190, 115, 220, "1+2", DisplayName = "Two glyphs")]
    [DataRow(103, 198, 113, 208, "1+2", DisplayName = "0.4 of the first and 0.6 of the third")]
    [DataRow(102, 198, 112, 208, "0+2", DisplayName = "0.6 of the first and 0.4 of the third")]
    [DataRow(100, 198, 120, 203, "0+4", DisplayName = "The lower half")]
    [DataRow(100, 198, 120, 202, "shape", DisplayName = "Less than half of the height")]
    [DataRow(300, 300, 350, 350, "shape", DisplayName = "On an image")]
    public void Links_GoOnGlyphsThatTheyCoverByHalf(int x0, int y0, int x1, int y1, string expected)
    {
        Assert.AreEqual(expected, Place(new PdfRectangle(x0, y0, x1, y1)));
    }

    [TestMethod]
    public void Areas_CountInsteadOfTheRectangle()
    {
        ImmutableArray<PdfPoint> areas =
        [
            new(100, 198), new(105, 198), new(105, 208), new(100, 208),
            new(115, 208), new(120, 208), new(120, 198), new(115, 198),
        ];
        Assert.AreEqual("0+1 3+1", Place(new PdfRectangle(100, 198, 120, 208), areas));
    }

    [TestMethod]
    public void TurnedText_IsComparedInItsOwnDirection()
    {
        Assert.AreEqual("0+2", Place(new PdfRectangle(92, 200, 102, 210), content: "0 1 -1 0 100 200 Tm (AAAA) Tj"));
    }

    [TestMethod]
    public void InvisibleText_TakesNoLink()
    {
        Assert.AreEqual("shape", Place(new PdfRectangle(100, 198, 120, 208), content: "3 Tr 100 200 Td (AAAA) Tj"));
    }

    [TestMethod]
    public void ManyLinks_KeepTheirOrder()
    {
        using PdfContentRun run = TextRun.Open("BT /F 10 Tf (AA) Tj ET");
        PdfLink[] links = [.. Enumerable.Range(0, 3).Select(static i => new PdfLink(new PdfRectangle(5 * i, -2, (5 * i) + 5, 8), [], PdfLinkKind.Page, null, i))];
        IReadOnlyList<PlacedLink> placed = LinkPlacement.Place(links, run.Page.Marks.OfType<TextMark>());
        Assert.AreEqual("0 1 2", string.Join(' ', placed.Select(static link => link.Link.PageIndex)));
        Assert.AreEqual("False False True", string.Join(' ', placed.Select(static link => link.IsShape)));
    }
}
