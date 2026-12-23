// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Tests.Text;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="ClipApproximator"/> (T31.16.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ClipApproximatorTests
{
    private const string Triangle = "10 10 m 90 10 l 50 90 l h W n ";
    private const string Circle = "80 50 m 80 66.569 66.569 80 50 80 c 33.431 80 20 66.569 20 50 c 20 33.431 33.431 20 50 20 c 66.569 20 80 33.431 80 50 c h W n ";

    [TestMethod]
    [Requirement("FR-IMP-299")]
    [DataRow("0 0 100 100 re W n 10 10 30 30 re f", "Rectangle", DisplayName = "an area inside")]
    [DataRow("20 20 100 100 re W n 10 10 30 30 re f", "Rectangle", DisplayName = "a rectangle cut by a rectangle")]
    [DataRow("20 0 100 100 re W n 10 10 m 40 10 l 10 40 l f", "Freeform", DisplayName = "an area cut by a rectangle")]
    [DataRow("100 0 100 100 re W n 10 10 30 30 re f", "", DisplayName = "an area outside")]
    [DataRow(Triangle + "0 0 100 100 re f", "Freeform", DisplayName = "an area cut by a triangle")]
    [DataRow(Triangle + "45 20 10 20 re f", "Rectangle", DisplayName = "an area inside of a triangle")]
    [DataRow(Triangle + "5 70 20 20 re f", "", DisplayName = "an area beside the triangle in its box")]
    [DataRow(Circle + "0 0 50 100 re f", "Freeform", DisplayName = "an area cut by a circle")]
    [DataRow("10 10 80 80 re 30 30 40 40 re W* n 0 0 100 50 re f", "Freeform", DisplayName = "a clip with a hole")]
    [DataRow("0 0 50 100 re W n 0 50 100 50 re W n 0 0 100 100 re f", "Rectangle", DisplayName = "two rectangles")]
    [DataRow(Triangle + Circle + "0 0 100 100 re f", "Freeform", DisplayName = "a triangle and a circle")]
    [DataRow("0 0 50 50 re W n 60 60 20 20 re W n 0 0 100 100 re f", "", DisplayName = "an empty clip")]
    [DataRow("0 0 60 100 re W n 6 w 10 50 m 50 50 l S", "Straight Connector", DisplayName = "a line inside")]
    [DataRow("0 0 40 100 re W n 6 w 10 50 m 80 50 l S", "Rectangle", DisplayName = "a line cut at a right angle")]
    [DataRow(Triangle + "6 w 0 50 m 100 50 l S", "Freeform", DisplayName = "a line cut by a triangle")]
    [DataRow("60 0 40 100 re W n 6 w 10 50 m 50 50 l S", "", DisplayName = "a line outside")]
    [DataRow("20 20 30 30 re W n 1 0 0 rg 6 w 20 20 30 30 re B", "Rectangle|Freeform", DisplayName = "a line around the clip")]
    public void AMark_ShowsWhatTheClipLeaves(string content, string expected)
    {
        using var run = new EditableRun("0 0.3 0.6 rg " + content);
        Assert.AreEqual(expected, run.Kinds);
        run.AssertLooksLikePage(0.995, 0.6);
    }

    [TestMethod]
    [Requirement("FR-IMP-299")]
    public void AMarkBesideThePage_IsDropped()
    {
        using var run = new EditableRun("300 10 20 20 re f -50 10 20 20 re f 190 10 30 20 re f");
        Assert.HasCount(1, run.Shapes);
    }

    [TestMethod]
    [Requirement("FR-IMP-299")]
    public void ACoordinateFarAway_IsCut()
    {
        using var run = new EditableRun("-1000000000 10 2000000000 20 re f");
        run.Run.AssertReported();

        // A page that covers the slide is cut one page beside it.
        StringAssert.Contains(run.Xml().Single(), "<off x=\"-2540000\" y=\"889000\" /><ext cx=\"7620000\" cy=\"254000\" />");
    }

    [TestMethod]
    [Requirement("FR-IMP-299")]
    public void AnAreaThatIsTooLargeToBeCut_IsLeftOut()
    {
        using var run = new EditableRun("10 10 m 1000000000 10 l 10 1000000000 l f");
        Assert.IsEmpty(run.Shapes);
        run.Run.AssertReported(("PS3111", 1));
    }

    [TestMethod]
    [Requirement("FR-IMP-299")]
    public void TooManySteps_LeaveTheMarkWhole()
    {
        using var page = new PdfContentRun(Triangle + "0 0 100 100 re f");
        using var run = new EditableRun(page, limits: new PdfImportLimits { MaxPathStepsPerPage = 1 });
        Assert.HasCount(1, run.Shapes);
        Assert.IsTrue(page.Document.Context.Aggregator.Counts.Any(static pair => pair.Key.ToString() == "PS3111"));
        Assert.IsTrue(page.Document.Context.Aggregator.Counts.Any(static pair => pair.Key.ToString() == "PS3119"));
    }

    [TestMethod]
    [Requirement("FR-IMP-299")]
    [DataRow("0 0 200 100 re W n", "ABC", 0, DisplayName = "inside")]
    [DataRow("0 0 15 100 re W n", "AB", 1, DisplayName = "a cut glyph stays")]
    [DataRow("0 0 8 100 re W n", "A", 1, DisplayName = "a glyph outside does not")]
    [DataRow("100 0 15 100 re W n", "", 0, DisplayName = "outside")]
    [DataRow("0 0 m 100 0 l 0 60 l h W n", "ABC", 0, DisplayName = "inside of a triangle")]
    [DataRow("0 40 m 100 100 l 0 100 l h W n", "", 0, DisplayName = "outside of a triangle")]
    public void Text_KeepsTheGlyphsThatShow(string clip, string expected, int reported)
    {
        // A, B and C are 5, 6 and 7 pt wide at 10 pt, so they start at 5.5, 10.5 and 16.5.
        using PdfContentRun page = TextRun.Open($"{clip} BT /F 10 Tf 5.5 10 Td (ABC) Tj ET");
        IReadOnlyList<PageMark> marks = [];
        using var run = new EditableRun(page, text: (list, _, _) =>
        {
            marks = list;
            return new PlannedTexts([], new HashSet<PageMark>());
        });
        Assert.AreEqual(expected, string.Concat(marks.Cast<TextMark>().SelectMany(static mark => mark.Glyphs).Select(static glyph => glyph.Text)));
        // PS3108: the font is not embedded.
        page.AssertReported(reported == 0 ? [("PS3108", 1)] : [("PS3108", 1), ("PS3111", reported)]);
    }

    [TestMethod]
    [Requirement("FR-IMP-299")]
    public void AStretchedPage_IsCutAtItsEdge()
    {
        using var run = new EditableRun("0 0 1 rg -10 -10 50 50 re f 6 w 0 0 200 100 re S");
        run.AssertLooksLikePage();
    }
}
