// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.Graphics.Paints;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="ShadingAdapter"/> (T31.15.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-IMP-007")]
public sealed class ShadingAdapterTests
{
    private const string RedToBlue = "/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >>";

    private static ListRun Shade(string shading, string content = "/S sh")
    {
        return new ListRun(content, $"/Shading << /S << {shading} >> >>");
    }

    [TestMethod]
    [DataRow("/FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 .5 1] /N 2.7")]
    [DataRow("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N .4")]
    [DataRow("/FunctionType 3 /Domain [0 1] /Bounds [.31] /Encode [0 1 1 0] /Functions [<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 1 0] /N 3 >> << /FunctionType 2 /Domain [0 1] /C0 [0 0 1] /C1 [1 1 0] /N 1 >>]")]
    public void Stops_FollowTheFunction(string function)
    {
        using var run = new PdfContentRun("/S sh", $"/Shading << /S << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 200 0] /Function << {function} >> >> >>");
        ShadingColor color = ((AxialShading)((ShadingMark)run.Page.Marks.Single()).Shading).Color;
        GradientStops stops = ShadingAdapter.CreateStops(color, 0, 1, true, true);

        int next = 1;
        double worst = 0;
        for (int i = 1; i < 5000; i++)
        {
            double t = i / 5000.0;
            while (stops[next].Offset < t)
            {
                next++;
            }

            (GradientStop a, GradientStop b) = (stops[next - 1], stops[next]);
            if (b.Offset - a.Offset <= 1 / 65536.0)
            {
                continue; // A jump of the function.
            }

            double s = (t - a.Offset) / (b.Offset - a.Offset);
            PdfRgb expected = color.Evaluate([t]);
            worst = Math.Max(worst, Math.Abs(((a.Color.R + (s * (b.Color.R - a.Color.R))) * 255) - expected.R));
            worst = Math.Max(worst, Math.Abs(((a.Color.G + (s * (b.Color.G - a.Color.G))) * 255) - expected.G));
            worst = Math.Max(worst, Math.Abs(((a.Color.B + (s * (b.Color.B - a.Color.B))) * 255) - expected.B));
        }

        Assert.IsLessThanOrEqualTo(1.0, worst);
        Assert.IsLessThan(600, stops.Count);
    }

    [TestMethod]
    [DataRow("", "FFFFFF FF0000 0000FF FFFFFF")]
    [DataRow("/Extend [true false]", "FF0000 FF0000 0000FF FFFFFF")]
    [DataRow("/Extend [true true]", "FF0000 FF0000 0000FF 0000FF")]
    public void AnAxialShading_EndsWhereItDoesNotExtend(string extend, string pixels)
    {
        using ListRun run = Shade(
            "/ShadingType 2 /ColorSpace /DeviceRGB /Coords [50 0 150 0] " + extend + " /Function << /FunctionType 3 /Domain [0 1] /Bounds [.5] /Encode [0 1 0 1] /Functions "
            + "[<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [1 0 0] /N 1 >> << /FunctionType 2 /Domain [0 1] /C0 [0 0 1] /C1 [0 0 1] /N 1 >>] >>");
        Assert.AreEqual(pixels, run.Pixels((20, 50), (60, 50), (140, 50), (180, 50)));
        run.Run.AssertReported();
    }

    [TestMethod]
    public void ARadialShading_IsAGradientOrDiscs()
    {
        using ListRun ring = Shade("/ShadingType 3 /ColorSpace /DeviceRGB /Coords [100 50 10 100 50 40] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [1 0 0] /N 1 >>");
        Assert.AreEqual("FFFFFF FF0000 FFFFFF", ring.Pixels((100, 50), (125, 50), (150, 50)));
        Assert.AreEqual(1, ring.List.CommandCount);

        // Circles of radius 20 from (40, 50) to (160, 50) cover a stadium; the last one, blue, is in front.
        using ListRun tube = Shade($"/ShadingType 3 /ColorSpace /DeviceRGB /Coords [40 50 20 160 50 20] {RedToBlue}");
        Assert.AreEqual("FFFFFF FFFFFF 0000FF 0000FF FFFFFF", tube.Pixels((15, 50), (100, 75), (145, 50), (175, 50), (185, 50)));
        Assert.IsGreaterThan(250, Convert.FromHexString(tube.Pixels((21, 50)))[0]);
    }

    [TestMethod]
    public void AFunctionShading_IsDividedIntoPatches()
    {
        // Red grows to the right and green upwards.
        using var run = new ListRun(
            "/S sh", "/Shading << /S << /ShadingType 1 /ColorSpace /DeviceRGB /Matrix [200 0 0 100 0 0] /Function 5 0 R >> >>",
            ("<< /FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] >>", "{ 0 }"u8.ToArray()));
        foreach ((int x, int y) in new[] { (0, 0), (10, 90), (100, 50), (150, 25), (199, 99) })
        {
            byte[] actual = Convert.FromHexString(run.Pixels((x, y)));
            Assert.IsLessThanOrEqualTo(3.0, Math.Abs(actual[0] - ((x + 0.5) / 200 * 255)));
            Assert.IsLessThanOrEqualTo(3.0, Math.Abs(actual[1] - ((y + 0.5) / 100 * 255)));
            Assert.AreEqual(0, actual[2]);
        }

        run.Run.AssertReported();
    }

    [TestMethod]
    public void ATriangle_IsShadedBetweenItsCorners()
    {
        // Points of one byte each over 0..200 and 0..100: red at (0, 0), green at (200, 0), blue at (0, 100).
        byte[] data = [0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 255, 0, 0, 0, 255, 0, 0, 255];
        using var run = new ListRun(
            "/S sh", "/Shading << /S 5 0 R >>",
            ("<< /ShadingType 4 /ColorSpace /DeviceRGB /BitsPerCoordinate 8 /BitsPerComponent 8 /BitsPerFlag 8 /Decode [0 200 0 100 0 1 0 1 0 1] >>", data));
        byte[] middle = Convert.FromHexString(run.Pixels((66, 33)));
        foreach (byte channel in middle)
        {
            Assert.IsLessThanOrEqualTo(4, Math.Abs(channel - 85));
        }

        Assert.AreEqual("FFFFFF", run.Pixels((150, 80)));
        byte[] corner = Convert.FromHexString(run.Pixels((2, 1)));
        Assert.IsGreaterThan(245, corner[0]);
    }

    [TestMethod]
    public void AFlatPatch_IsOnePatchOfEachFirstCell()
    {
        // A square Coons patch with one color: control points on its edges.
        byte[] data = [0, 50, 50, 50, 100, 50, 150, 50, 200, 80, 200, 120, 200, 150, 200, 150, 150, 150, 100, 150, 50, 120, 50, 80, 50, 9, 9, 9, 9];
        using var run = new ListRun(
            "/S sh", "/Shading << /S 5 0 R >>",
            ("<< /ShadingType 6 /ColorSpace /DeviceGray /BitsPerCoordinate 8 /BitsPerComponent 8 /BitsPerFlag 8 /Decode [0 255 0 127.5 0 1] >>", data));
        Assert.AreEqual(16, run.List.CommandCount);
        Assert.AreEqual("090909 FFFFFF", run.Pixels((100, 50), (20, 50)));
    }

    [TestMethod]
    public void AShadingPattern_FillsLinesAndHasABackground()
    {
        const string Pattern = "/Pattern << /P << /PatternType 2 /Shading << /ShadingType 2 /ColorSpace /DeviceRGB /Background [0 1 0] /Coords [0 0 100 0] /Function "
            + "<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [1 0 0] /N 1 >> >> >> >> /ExtGState << /H << /CA .5 >> >>";
        using var run = new ListRun("/Pattern CS /P SCN 20 w 0 50 m 200 50 l S /H gs 0 10 m 200 10 l S", Pattern);
        Assert.AreEqual("FF0000 00FF00 FFFFFF FF7F7F 7FFF7F", run.Pixels((50, 50), (150, 50), (50, 75), (50, 10), (150, 10)));
    }

    [TestMethod]
    [Requirement("RR-IMP-008")]
    public void TilingPatterns_BecomePatternPaints()
    {
        const string Resources = "/Pattern << /P 5 0 R /U 6 0 R >> /ColorSpace << /C [/Pattern /DeviceRGB] >>";
        (string, byte[]?)[] cells =
        [
            ("<< /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 20 /YStep 20 /Matrix [1 0 0 1 5 0] >>", "1 0 0 rg 0 0 10 10 re f"u8.ToArray()),
            ("<< /PatternType 1 /PaintType 2 /TilingType 1 /BBox [0 0 30 10] /XStep 20 /YStep 10 >>", "0 0 30 5 re f"u8.ToArray()),
        ];
        using var run = new ListRun("/Pattern cs /P scn 0 0 100 100 re f /C cs 0 0 1 /U scn 100 0 100 100 re f", Resources, cells);
        Assert.AreEqual("FF0000 FFFFFF FFFFFF FF0000", run.Pixels((8, 5), (18, 5), (8, 15), (28, 25)));

        // The cell is wider than its step, so there is no gap between the copies.
        Assert.AreEqual("0000FF 0000FF 0000FF FFFFFF", run.Pixels((105, 2), (125, 12), (138, 2), (105, 7)));
        run.Run.AssertReported();
    }

    [TestMethod]
    public void PatchesAreLimited()
    {
        // A checkerboard finer than a pixel in every one of many patterns.
        var content = new StringBuilder();
        for (int i = 0; i < 40; i++)
        {
            _ = content.Append("/S sh ");
        }

        using var run = new ListRun(
            content.ToString(), "/Shading << /S << /ShadingType 1 /ColorSpace /DeviceGray /Matrix [200 0 0 100 0 0] /Function 5 0 R >> >>",
            ("<< /FunctionType 4 /Domain [0 1 0 1] /Range [0 1] >>", "{ 500 mul sin exch 500 mul 361.7 mul sin mul abs }"u8.ToArray()));
        Assert.IsGreaterThan(ShadingAdapter.MaxPatches / 2, run.List.CommandCount);
        Assert.IsLessThanOrEqualTo(ShadingAdapter.MaxPatches + (40 * 16), run.List.CommandCount);
        run.Run.AssertReported(("PS3110", run.Run.Document.Count("PS3110")));
        Assert.IsGreaterThan(0, run.Run.Document.Count("PS3110"));
    }
}
