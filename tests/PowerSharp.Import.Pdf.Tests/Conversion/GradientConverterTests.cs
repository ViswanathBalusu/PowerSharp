// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="GradientConverter"/> and <see cref="PatternFillConverter"/> (T31.16.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class GradientConverterTests
{
    private const string RedToBlue = "/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >>";

    // Red to green up to 0.25, then green to blue.
    private const string ThreeColors = "/Function << /FunctionType 3 /Domain [0 1] /Bounds [0.25] /Encode [0 1 0 1] /Functions [<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 1 0] /N 1 >> "
        + "<< /FunctionType 2 /Domain [0 1] /C0 [0 1 0] /C1 [0 0 1] /N 1 >>] >>";

    private static EditableRun Paint(string shading, string content = "20 10 160 80 re f", string pattern = "", bool hasRasterizer = true)
    {
        return new EditableRun("/Pattern cs /P scn " + content, $"/Pattern << /P << /PatternType 2 {pattern} /Shading << /ColorSpace /DeviceRGB {shading} >> >> >>", hasRasterizer);
    }

    // Positions, colors and opacities.
    private static string Stops(string xml)
    {
        return string.Join(' ', Stop().Matches(xml).Select(static match => match.Groups[1].Value + ":" + match.Groups[2].Value + (match.Groups[3].Success ? "/" + match.Groups[3].Value : "")));
    }

    [TestMethod]
    [Requirement("FR-IMP-295")]
    [Requirement("SR-IMP-007")]
    [DataRow("20 0 180 0", 0, "0:FF0000 50000:800080 100000:0000FF", DisplayName = "to the right")]
    [DataRow("180 0 20 0", 10800000, "0:FF0000 50000:800080 100000:0000FF", DisplayName = "to the left")]
    [DataRow("0 90 0 10", 5400000, "0:FF0000 50000:800080 100000:0000FF", DisplayName = "down")]
    [DataRow("0 10 0 90", 16200000, "0:FF0000 50000:800080 100000:0000FF", DisplayName = "up")]
    [DataRow("60 0 140 0", 0, "25000:FF0000 75000:0000FF", DisplayName = "in the middle half")]
    [DataRow("-140 0 180 0", 0, "0:800080 50000:4000BF 100000:0000FF", DisplayName = "the second half")]
    public void AnAxialShading_BecomesALinearGradient(string axis, int angle, string expected)
    {
        using EditableRun run = Paint($"/ShadingType 2 /Coords [{axis}] /Extend [true true] {RedToBlue}");
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, "<gradFill rotWithShape=\"1\">");
        StringAssert.Contains(xml, $"<lin ang=\"{angle}\" scaled=\"0\" />");
        Assert.AreEqual(expected, Stops(xml));
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-295")]
    public void ADiagonalAxis_KeepsItsAngle()
    {
        // Down to the right by 36.87 degrees: the corners of the 160 by 80 box lie at 160 * 0.8 + 80 * 0.6 = 176 along the axis.
        using EditableRun run = Paint($"/ShadingType 2 /Coords [20 90 160.8 -15.6] /Extend [true true] {RedToBlue}");
        string xml = run.Xml().Single();
        Assert.AreEqual(36.87, int.Parse(Angle().Match(xml).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) / 60000.0, 0.01);
        Assert.AreEqual("0:FF0000 50000:800080 100000:0000FF", Stops(xml));
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-295")]
    public void AStretchedPattern_TurnsTheAxis()
    {
        using EditableRun run = Paint($"/ShadingType 2 /Coords [0 0 50 50] /Extend [true true] {RedToBlue}", pattern: "/Matrix [3 0 0 1 20 10]");
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-295")]
    public void SeveralColors_GetTheirStops()
    {
        using EditableRun run = Paint($"/ShadingType 2 /Coords [20 0 180 0] {ThreeColors}");
        Assert.AreEqual("0:FF0000 25000:00FF00 100000:0000FF", Stops(run.Xml().Single()));
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-295")]
    public void ACurvedFunction_GetsAtMostTenStops()
    {
        using EditableRun run = Paint("/ShadingType 2 /Coords [20 0 180 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 3 >>");
        string[] stops = Stops(run.Xml().Single()).Split(' ');
        Assert.IsTrue(stops.Length is > 3 and <= 10, string.Join(' ', stops));

        // Between the stops the lines stay within the tolerance: x^3 at every percent.
        (double At, double Red)[] points = [.. stops.Select(static stop => (int.Parse(stop.Split(':')[0], null) / 100000.0, (double)Convert.ToInt32(stop.Split(':')[1][..2], 16)))];
        for (int i = 0; i <= 100; i++)
        {
            double t = i / 100.0;
            int k = Math.Max(1, Array.FindIndex(points, point => point.At >= t));
            double red = points[k - 1].Red + ((points[k].Red - points[k - 1].Red) * (t - points[k - 1].At) / (points[k].At - points[k - 1].At));
            Assert.AreEqual(255 * (1 - (t * t * t)), red, 3, $"at {t}");
        }

        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-295")]
    [DataRow("false false", "", "25000:FF0000/0 25000:FF0000 75000:0000FF 75000:0000FF/0")]
    [DataRow("true false", "", "25000:FF0000 75000:0000FF 75000:0000FF/0")]
    [DataRow("false true", "", "25000:FF0000/0 25000:FF0000 75000:0000FF")]
    [DataRow("false false", "/Background [0 1 0]", "25000:00FF00 25000:FF0000 75000:0000FF 75000:00FF00")]
    public void AnEndThatDoesNotExtend_IsPadded(string extend, string background, string expected)
    {
        using EditableRun run = Paint($"/ShadingType 2 /Coords [60 0 140 0] /Extend [{extend}] {background} {RedToBlue}");
        Assert.AreEqual(expected, Stops(run.Xml().Single()));
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("FR-IMP-295")]
    [DataRow("[200 0 300 0] /Extend [true true]", "<solidFill><srgbClr val=\"FF0000\" />")]
    [DataRow("[-200 0 -100 0] /Extend [true true]", "<solidFill><srgbClr val=\"0000FF\" />")]
    [DataRow("[200 0 300 0] /Extend [false true]", null)]
    public void AShapeBesideTheAxis_HasOneColorOrNone(string axis, string? expected)
    {
        using EditableRun run = Paint($"/ShadingType 2 /Coords {axis} {RedToBlue}");
        if (expected is null)
        {
            Assert.IsEmpty(run.Shapes);
        }
        else
        {
            StringAssert.Contains(run.Xml().Single(), expected);
        }

        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-296")]
    [Requirement("SR-IMP-007")]
    public void AConcentricRadialShading_BecomesACircularGradient()
    {
        // The corners of the 160 by 80 box are sqrt(80^2 + 40^2) = 89.443 away from its center.
        using EditableRun run = Paint($"/ShadingType 3 /Coords [100 50 0 100 50 89.442719] {RedToBlue}");
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, "<path path=\"circle\"><fillToRect l=\"50000\" t=\"50000\" r=\"50000\" b=\"50000\" /></path>");
        Assert.AreEqual("0:FF0000 50000:800080 100000:0000FF", Stops(xml));
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-296")]
    [DataRow("[100 50 0 100 50 40] /Extend [true true]", DisplayName = "extended")]
    [DataRow("[100 50 10 100 50 40]", DisplayName = "a ring")]
    [DataRow("[100 50 40 100 50 10] /Extend [true true]", DisplayName = "from the outside")]
    [DataRow("[60 40 0 60 40 50] /Extend [true true]", DisplayName = "off center")]
    public void ConcentricCircles_LookTheSame(string coordinates)
    {
        using EditableRun run = Paint($"/ShadingType 3 /Coords {coordinates} {RedToBlue}");
        StringAssert.Contains(run.Xml().Single(), "<path path=\"circle\">");
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("FR-IMP-296")]
    [Requirement("FR-IMP-297")]
    [Requirement("SR-IMP-008")]
    [DataRow("/ShadingType 3 /Coords [70 50 5 120 50 40] /Extend [true true] " + RedToBlue, DisplayName = "circles around different points")]
    public void AnotherShading_BecomesAPicture(string shading)
    {
        using EditableRun run = Paint(shading);
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, "<blipFill rotWithShape=\"1\">");
        StringAssert.Contains(xml, "<stretch><fillRect /></stretch>");
        StringAssert.Contains(xml, "<prstGeom prst=\"rect\">");
        Assert.AreEqual("ppt/media/image1.png", run.Media());
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("FR-IMP-297")]
    public void AFunctionShading_BecomesAPicture()
    {
        using var run = new EditableRun(
            "/Pattern cs /P scn 20 10 160 80 re f",
            "/Pattern << /P << /PatternType 2 /Shading << /ShadingType 1 /ColorSpace /DeviceRGB /Domain [0 1 0 1] /Matrix [200 0 0 100 0 0] /Function 5 0 R >> >> >>",
            objects: ("<< /FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] >>", "{ 0.5 }"u8.ToArray()));
        StringAssert.Contains(run.Xml().Single(), "<blipFill rotWithShape=\"1\">");
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("FR-IMP-297")]
    public void AnotherShading_WithoutARasterizer_BecomesItsAverageColor()
    {
        using EditableRun run = Paint($"/ShadingType 3 /Coords [70 50 5 120 50 40] {RedToBlue}", hasRasterizer: false);
        StringAssert.Contains(run.Xml().Single(), "<solidFill><srgbClr val=\"800080\" /></solidFill>");
        run.Run.AssertReported(("PS3110", 1));
    }

    [TestMethod]
    [Requirement("FR-IMP-295")]
    public void TheShadingOperator_FillsTheClip()
    {
        string resources = $"/Shading << /S << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [20 0 180 0] /Extend [true true] {RedToBlue} >> >>";
        using var run = new EditableRun("q 20 10 m 180 10 l 100 90 l h W n /S sh Q q 0 95 200 5 re W n /S sh Q", resources);
        Assert.AreEqual("Freeform|Rectangle", run.Kinds);
        run.AssertLooksLikePage();
    }

    private static EditableRun Tile(string matrix, string cell, bool hasRasterizer = true, string content = "20 10 160 80 re f", string size = "10 10")
    {
        return new EditableRun(
            "/Pattern cs /P scn " + content,
            "/Pattern << /P 5 0 R >>",
            hasRasterizer,
            objects: ($"<< /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 {size}] /XStep {size.Split(' ')[0]} /YStep {size.Split(' ')[1]} /Matrix [{matrix}] /Resources << >> >>", System.Text.Encoding.ASCII.GetBytes(cell)));
    }

    [TestMethod]
    [Requirement("FR-IMP-297")]
    [Requirement("SR-IMP-008")]
    [DataRow("1 0 0 1 0 0", DisplayName = "as it is")]
    [DataRow("2 0 0 1.5 3 4", DisplayName = "scaled and moved")]
    [DataRow("1 0 0 -1 0 0", DisplayName = "mirrored")]
    public void AnUprightTilingPattern_BecomesATile(string matrix)
    {
        using EditableRun run = Tile(matrix, "1 0 0 rg 0 0 5 5 re f 0 0 1 rg 5 5 5 5 re f");
        string xml = run.Xml().Single();
        StringAssert.Matches(xml, new Regex("<tile (tx=\"-?\\d+\" ty=\"-?\\d+\" )?sx=\"\\d+\" sy=\"\\d+\" />"));
        run.AssertLooksLikePage(0.97, 4);
    }

    [TestMethod]
    [Requirement("FR-IMP-297")]
    public void ATurnedTilingPattern_BecomesAPicture()
    {
        using EditableRun run = Tile("0.8 0.6 -0.6 0.8 0 0", "1 0 0 rg 0 0 5 5 re f");
        StringAssert.Contains(run.Xml().Single(), "<stretch><fillRect /></stretch>");
        run.AssertLooksLikePage(0.97, 4);
    }

    [TestMethod]
    [Requirement("FR-IMP-297")]
    public void ATilingPattern_WithoutARasterizer_BecomesItsAverageColor()
    {
        // A quarter red and a quarter blue: half of the area shows the color between them.
        using EditableRun run = Tile("1 0 0 1 0 0", "1 0 0 rg 0 0 5 5 re f 0 0 1 rg 5 5 5 5 re f", hasRasterizer: false);
        StringAssert.Contains(run.Xml().Single(), "<solidFill><srgbClr val=\"800080\"><alpha val=\"50000\" /></srgbClr></solidFill>");
        run.Run.AssertReported(("PS3110", 1));
    }

    [GeneratedRegex("<gs pos=\"(\\d+)\"><srgbClr val=\"(\\w+)\"(?:><alpha val=\"(\\d+)\")?", RegexOptions.CultureInvariant)]
    private static partial Regex Stop();

    [GeneratedRegex("<lin ang=\"(\\d+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex Angle();
}
