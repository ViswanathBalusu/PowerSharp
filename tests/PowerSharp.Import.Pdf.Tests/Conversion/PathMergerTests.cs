// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Tests.Text;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="PathMerger"/> (T31.16.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PathMergerTests
{
    private const string Half = "/ExtGState << /G << /ca 0.5 /CA 0.5 >> >>";

    [TestMethod]
    [Requirement("FR-IMP-294")]
    [DataRow("10 10 20 20 re f 40 10 20 20 re f 70 10 20 20 re f", 1, 3, DisplayName = "separate areas")]
    [DataRow("10 10 30 30 re f 20 20 30 30 re f", 1, 2, DisplayName = "overlapping areas are united")]
    [DataRow("10 10 30 30 re f 40 10 30 30 re f", 1, 2, DisplayName = "areas side by side")]
    [DataRow("10 10 m 50 50 l S 10 50 m 50 10 l S", 1, 2, DisplayName = "crossing lines")]
    [DataRow("10 10 30 30 re f 1 0 0 rg 60 10 30 30 re f", 2, 2, DisplayName = "another color")]
    [DataRow("10 10 m 50 50 l S 3 w 10 50 m 50 10 l S", 2, 2, DisplayName = "another width")]
    [DataRow("10 10 30 30 re f 60 10 30 30 re S", 2, 2, DisplayName = "an area and a line")]
    [DataRow("/G gs 10 10 20 20 re f 40 10 20 20 re f", 1, 2, DisplayName = "separate translucent areas")]
    [DataRow("/G gs 10 10 30 30 re f 20 20 30 30 re f", 2, 2, DisplayName = "overlapping translucent areas")]
    [DataRow("/G gs 6 w 10 10 m 50 50 l S 10 50 m 50 10 l S", 2, 2, DisplayName = "crossing translucent lines")]
    [DataRow("1 0 0 rg 4 w 10 10 30 30 re B 60 10 30 30 re B", 1, 2, DisplayName = "separate areas with lines")]
    [DataRow("1 0 0 rg 4 w 10 10 30 30 re B 20 20 30 30 re B", 2, 2, DisplayName = "overlapping areas with lines")]
    [DataRow("1 0 0 rg 4 w 10 10 30 30 re B 42 10 30 30 re B", 2, 2, DisplayName = "areas whose lines overlap")]
    [DataRow("q 0 0 100 100 re W n 10 10 20 20 re f Q 40 10 20 20 re f", 1, 2, DisplayName = "a clip that does not cut")]
    public void Paths_AreJoinedWhenItDoesNotShow(string content, int expected, int marks)
    {
        using var joined = new EditableRun(content, Half);
        using var apart = new EditableRun(content, Half, merges: false);
        Assert.HasCount(expected, joined.Shapes);
        Assert.HasCount(marks, apart.Shapes);
        joined.AssertLooksLikePage();
        Assert.IsGreaterThan(0.999, Ssim.Compute(apart.DrawSlide(), joined.DrawSlide()));
    }

    [TestMethod]
    [Requirement("FR-IMP-294")]
    public void AJoinedPath_HasUpTo2000Segments()
    {
        // 5 segments each: 400 rectangles fill one shape.
        string content = string.Concat(Enumerable.Range(0, 900).Select(static i => FormattableString.Invariant($"{i % 60 * 3} {i / 60 * 5} 2 3 re f ")));
        using var run = new EditableRun(content);
        Assert.AreEqual("2000 2000 500", string.Join(' ', run.Plan.Graphics.Select(static item => ((PathItem)item).Path.Verbs.Length)));
        run.AssertLooksLikePage(0.97, 4);
    }

    [TestMethod]
    [Requirement("FR-IMP-294")]
    [Requirement("FR-IMP-301")]
    public void PathsAroundText_StayApart()
    {
        using Fixtures.PdfContentRun page = TextRun.Open("10 10 20 20 re f BT /F 10 Tf 15 15 Td (AB) Tj ET 40 10 20 20 re f");
        using var run = new EditableRun(page);
        Assert.AreEqual("0 2", string.Join(' ', run.Plan.Graphics.Select(static item => item.Order)));
    }

    [TestMethod]
    [Requirement("FR-IMP-294")]
    public void WhenTheUnionTakesTooManySteps_PathsStayApart()
    {
        using var page = new Fixtures.PdfContentRun("10 10 30 30 re f 20 20 30 30 re f");
        using var run = new EditableRun(page, limits: new PdfImportLimits { MaxPathStepsPerPage = 1 });
        Assert.HasCount(2, run.Shapes);
        run.AssertLooksLikePage();
    }
}
