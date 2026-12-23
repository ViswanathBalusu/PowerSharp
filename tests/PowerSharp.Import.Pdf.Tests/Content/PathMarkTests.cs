// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Content;

/// <summary>Tests of <see cref="PathBuilder"/> and the path marks (T31.07.04): every construction and painting operator, and the anomalies.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-125")]
[Requirement("FR-IMP-126")]
[Requirement("FR-IMP-128")]
public sealed class PathMarkTests
{
    [TestMethod]
    [DataRow("1 2 m 3 4 l", "M 1,2 L 3,4", 0)]
    [DataRow("1 2 m 3 4 5 6 7 8 c", "M 1,2 C 3,4 5,6 7,8", 0)]
    [DataRow("1 2 m 5 6 7 8 v", "M 1,2 C 1,2 5,6 7,8", 0)]
    [DataRow("1 2 m 3 4 7 8 y", "M 1,2 C 3,4 7,8 7,8", 0)]
    [DataRow("1 2 m 3 4 l 5 6 l h", "M 1,2 L 3,4 L 5,6 Z", 0)]
    [DataRow("1 2 m 3 4 l h h", "M 1,2 L 3,4 Z", 0)]
    [DataRow("1 2 3 4 re", "M 1,2 L 4,2 L 4,6 L 1,6 Z", 0)]
    [DataRow("1 2 -3 -4 re", "M 1,2 L -2,2 L -2,-2 L 1,-2 Z", 0)]
    [DataRow("1 2 m 3 4 l h 5 6 l", "M 1,2 L 3,4 Z M 1,2 L 5,6", 0)]
    [DataRow("1 2 m 3 4 l h 5 6 7 8 v", "M 1,2 L 3,4 Z M 1,2 C 1,2 5,6 7,8", 0)]
    [DataRow("0 0 1 1 re 5 5 l", "M 0,0 L 1,0 L 1,1 L 0,1 Z M 0,0 L 5,5", 0)]
    [DataRow("9 9 m 1 2 m 3 4 l 7 7 m", "M 1,2 L 3,4", 0)]
    [DataRow("1 2 l 3 4 l", "M 1,2 L 3,4", 1)]
    [DataRow("1 2 3 4 5 6 c", "M 1,2 C 1,2 3,4 5,6", 1)]
    [DataRow("3 4 5 6 v", "M 3,4 C 3,4 3,4 5,6", 1)]
    [DataRow("h 1 2 m 3 4 l", "M 1,2 L 3,4", 1)]
    [DataRow("2 0 0 2 10 0 cm 1 2 m 3 4 l", "M 12,4 L 16,8", 0)]
    public void Construction_BuildsSubpaths(string content, string expected, int recovered)
    {
        using var run = new PdfContentRun(content + " S");
        Assert.AreEqual(expected, PdfContentRun.Text(run.Path.Path));
        run.AssertReported(recovered == 0 ? [] : [("PS3104", recovered)]);
    }

    [TestMethod]
    [DataRow("S", null, true, false)]
    [DataRow("s", null, true, true)]
    [DataRow("f", PdfFillRule.NonZero, false, false)]
    [DataRow("F", PdfFillRule.NonZero, false, false)]
    [DataRow("f*", PdfFillRule.EvenOdd, false, false)]
    [DataRow("B", PdfFillRule.NonZero, true, false)]
    [DataRow("B*", PdfFillRule.EvenOdd, true, false)]
    [DataRow("b", PdfFillRule.NonZero, true, true)]
    [DataRow("b*", PdfFillRule.EvenOdd, true, true)]
    public void Painting_EmitsOneMark(string name, object? rule, bool stroke, bool closed)
    {
        using var run = new PdfContentRun("1 0 0 RG 0 0 1 rg 3 w /E gs 0 0 m 5 0 l 5 5 l 9 9 m 8 8 l " + name + " " + name, "/ExtGState << /E << /CA 0.5 /ca 0.25 /BM /Screen >> >>");
        PathMark mark = run.Path;
        Assert.AreEqual("M 0,0 L 5,0 L 5,5 M 9,9 L 8,8" + (closed ? " Z" : string.Empty), PdfContentRun.Text(mark.Path));
        Assert.AreEqual(rule is null ? null : new PdfRgb(0, 0, 255), mark.Fill?.Color);
        Assert.AreEqual((PdfFillRule?)rule ?? PdfFillRule.NonZero, mark.Rule);
        Assert.AreEqual(stroke ? new PdfRgb(255, 0, 0) : null, mark.Stroke?.Paint.Color);
        Assert.AreEqual((0.25, PdfBlendMode.Screen), (mark.Alpha, mark.BlendMode));
        if (stroke)
        {
            Assert.AreEqual((0.5, 3.0), (mark.Stroke!.Alpha, mark.Stroke.Width));
        }

        run.AssertReported();
    }

    [TestMethod]
    [DataRow("S")]
    [DataRow("5 5 m S")]
    [DataRow("0 0 5 5 re n")]
    [DataRow("0 0 5 5 re n f")]
    [DataRow("/N cs 1 sc 0 0 5 5 re f")]
    [DataRow("/Pattern cs 0 0 5 5 re f")]
    public void NothingToPaint_EmitsNoMark(string content)
    {
        using var run = new PdfContentRun(content, "/ColorSpace << /N [/Separation /None /DeviceGray 5 0 R] >>");
        Assert.IsEmpty(run.Page.Marks);
    }

    [TestMethod]
    public void OnlyThePartWithAPaint_IsPainted()
    {
        using var run = new PdfContentRun("/Pattern CS 0 0 5 5 re B");
        Assert.IsNotNull(run.Path.Fill);
        Assert.IsNull(run.Path.Stroke);
    }

    [TestMethod]
    public void StrokeParameters_AreInUserSpace()
    {
        using var run = new PdfContentRun("2 0 0 4 0 0 cm 0 w 1 J 1 j 3 M [2 1] 5 d 0 0 m 5 5 l S");
        PdfStroke stroke = run.Path.Stroke!;
        Assert.IsTrue(stroke.IsHairline);
        Assert.AreEqual(new PdfMatrix(2, 0, 0, 4, 0, 0), stroke.Matrix);
        Assert.AreEqual((PdfLineCap.Round, PdfLineJoin.Round, 3.0), (stroke.Cap, stroke.Join, stroke.MiterLimit));
        Assert.AreEqual(2, stroke.Dash.Phase, "5 is one round of 3 and 2.");
    }

    [TestMethod]
    [DataRow("[] 0", "", 0, 0)]
    [DataRow("[] 7", "", 0, 0)]
    [DataRow("[3] 7", "3", 1, 0)]
    [DataRow("[3] -1", "3", 5, 0)]
    [DataRow("[1 2 3] 13", "1 2 3", 1, 0)]
    [DataRow("[0 4] 1", "0 4", 1, 0)]
    [DataRow("[0 0] 1", "", 0, 1)]
    [DataRow("[0] 1", "", 0, 1)]
    [DataRow("[3 -1] 0", "", 0, 1)]
    [DataRow("[3 /x] 0", "", 0, 1)]
    public void Dashes_AreNormalized(string operands, string lengths, double phase, int recovered)
    {
        using var run = new PdfContentRun(operands + " d 0 0 m 5 5 l S");
        PdfDash dash = run.Path.Stroke!.Dash;
        Assert.AreEqual(lengths, string.Join(' ', dash.Lengths.Select(static value => value.ToString(CultureInfo.InvariantCulture))));
        Assert.AreEqual(phase, dash.Phase);
        run.AssertReported(recovered == 0 ? [] : [("PS3104", recovered)]);
    }

    [TestMethod]
    public void CoordinatesWithoutBounds_AreNotPainted()
    {
        string huge = "1" + new string('0', 300);
        using var run = new PdfContentRun($"{huge} 0 0 1 0 0 cm {huge} 0 m 1 1 l S 0 0 1 1 re f");
        Assert.IsLessThanOrEqualTo(1, run.Page.Marks.Count);
        Assert.IsTrue(run.Page.Marks.Cast<PathMark>().All(static mark => double.IsFinite(mark.Path.Bounds.Width)));
    }
}
