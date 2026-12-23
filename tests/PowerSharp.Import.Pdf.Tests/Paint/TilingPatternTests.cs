// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Paint;

/// <summary>Tests of <see cref="TilingPatterns"/> (T31.14.02). The first pattern is object 5.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-241")]
[Requirement("FR-IMP-242")]
public sealed class TilingPatternTests
{
    private const string Cell = "/PatternType 1 /TilingType 2 /BBox [0 0 4 6] /XStep 5 /YStep -7";
    private const string Resources = "/Pattern << /P 5 0 R >> /ColorSpace << /U [/Pattern /DeviceRGB] >>";

    private static byte[] Bytes(string content)
    {
        return Encoding.ASCII.GetBytes(content);
    }

    [TestMethod]
    public void ColoredPatterns_HaveTheirOwnColors()
    {
        using var run = new PdfContentRun(
            "3 0 0 3 9 9 cm /Pattern cs /P scn 0 0 1 1 re f", Resources, null, ($"<< {Cell} /PaintType 1 /Matrix [2 0 0 2 1 0] >>", Bytes("1 0 0 rg 1 1 2 2 re f")));
        PdfPattern pattern = run.Path.Fill!.Pattern!;
        TilingPattern tiling = pattern.Tiling!;

        Assert.AreEqual(new PdfMatrix(2, 0, 0, 2, 1, 0), pattern.Matrix, "The matrix of the page, not the current one.");
        Assert.AreEqual((new PdfRectangle(0, 0, 4, 6), 5d, 7d, true, 2), (tiling.Box, tiling.XStep, tiling.YStep, tiling.IsColored, tiling.TilingType));
        var mark = (PathMark)tiling.Cell.Marks.Single();
        Assert.AreEqual(new PdfRgb(255, 0, 0), mark.Fill!.Color);
        Assert.AreEqual(new PdfRectangle(1, 1, 3, 3), mark.Path.Bounds, "In the space of the pattern.");
        Assert.AreEqual(tiling.Box, mark.Clip!.Bounds);
        run.AssertReported();
    }

    [TestMethod]
    public void UncoloredPatterns_TakeTheColorOfThePaint()
    {
        using var run = new PdfContentRun(
            "/U cs 0 0 1 /P scn 0 0 1 1 re f 0 1 0 /P scn 0 0 1 1 re f", Resources, null, ($"<< {Cell} /PaintType 2 >>", Bytes("1 0 0 rg 1 1 2 2 re f")));

        Assert.AreEqual(
            "0000FF 00FF00",
            string.Join(' ', run.Page.Marks.Cast<PathMark>().Select(static mark => ((PathMark)mark.Fill!.Pattern!.Tiling!.Cell.Marks.Single()).Fill!.Color).Select(static c => $"{c.R:X2}{c.G:X2}{c.B:X2}")));
        Assert.IsFalse(((PathMark)run.Page.Marks[0]).Fill!.Pattern!.Tiling!.IsColored);
    }

    [TestMethod]
    public void InAForm_ThePatternStartsAtTheSpaceOfTheForm()
    {
        using var run = new PdfContentRun(
            "2 0 0 2 0 0 cm /F Do", "/XObject << /F 6 0 R >>", null,
            ($"<< {Cell} /PaintType 1 /Matrix [1 0 0 1 3 0] >>", Bytes("0 0 1 1 re f")),
            ($"<< /Subtype /Form /Matrix [1 0 0 1 10 0] /Resources << {Resources} >> >>", Bytes("7 0 0 7 0 0 cm /Pattern cs /P scn 0 0 1 1 re f")));

        Assert.AreEqual(new PdfMatrix(2, 0, 0, 2, 26, 0), run.Path.Fill!.Pattern!.Matrix);
    }

    [TestMethod]
    public void ACell_IsInterpretedOnce()
    {
        string paint = string.Concat(Enumerable.Repeat("/Pattern cs /P scn 0 0 1 1 re f ", 20));
        using var run = new PdfContentRun(paint, Resources, null, ($"<< {Cell} /PaintType 1 >>", Bytes("0 0 1 1 re f")));

        Assert.HasCount(20, run.Page.Marks);
        Assert.AreEqual(82, run.Page.OperatorCount, "Four operators for each area, and two for the cell.");
    }

    [TestMethod]
    public void ShadingPatterns_HoldTheShading()
    {
        using var run = new PdfContentRun(
            "/Pattern CS /P SCN 0 0 m 5 5 l S", "/Pattern << /P 5 0 R >>", null,
            ("<< /PatternType 2 /Matrix [1 0 0 1 0 8] /Shading << /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 0] /Function << /FunctionType 2 /Domain [0 1] /N 1 >> >> >>", null));
        PdfPattern pattern = run.Path.Stroke!.Paint.Pattern!;

        Assert.IsInstanceOfType<AxialShading>(pattern.Shading);
        Assert.AreEqual(new PdfMatrix(1, 0, 0, 1, 0, 8), pattern.Matrix);
    }

    [TestMethod]
    [DataRow("/PatternType 1 /PaintType 1 /XStep 5 /YStep 5", DisplayName = "No box")]
    [DataRow("/PatternType 1 /PaintType 1 /BBox [0 0 1 1] /XStep 1 /YStep 1 /Matrix [0 0 0 0 0 0]", DisplayName = "A matrix that cannot be inverted")]
    [DataRow("/PatternType 2 /Shading << /ShadingType 9 >>", DisplayName = "An unusable shading")]
    public void UnusablePatterns_PaintNothing(string entries)
    {
        using var run = new PdfContentRun("/Pattern cs /P scn 0 0 1 1 re f 0 0 1 1 re B", Resources, null, ($"<< {entries} >>", Bytes("0 0 1 1 re f")));

        Assert.IsNull(run.Path.Fill, "Only the line of the second path is left.");
        run.AssertReported(("PS3104", 1));
    }

    [TestMethod]
    [Requirement("FR-IMP-503")]
    public void PatternsInPatterns_AreBounded()
    {
        const string Use = "/Pattern cs /P scn 0 0 1 1 re f";
        using var loop = new PdfContentRun(Use, Resources, null, ($"<< {Cell} /PaintType 1 /Resources << {Resources} >> >>", Bytes(Use)));
        Assert.IsEmpty(loop.Path.Fill!.Pattern!.Tiling!.Cell.Marks);
        loop.AssertReported(("PS3104", 1));

        var limits = new PdfImportLimits { MaxPatternDepth = 1 };
        using var deep = new PdfContentRun(
            Use, Resources, limits, ($"<< {Cell} /PaintType 1 /Resources << /Pattern << /P 6 0 R >> >> >>", Bytes(Use)), ($"<< {Cell} /PaintType 1 >>", Bytes("0 0 1 1 re f")));
        Assert.IsEmpty(deep.Path.Fill!.Pattern!.Tiling!.Cell.Marks);
        deep.AssertReported(("PS3104", 1), ("PS3119", 1));
    }
}
