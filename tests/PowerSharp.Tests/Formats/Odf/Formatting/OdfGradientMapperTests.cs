// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Formatting;

/// <summary>Gradients and opacity gradients (T23.07.02). The expected stops are worked out by hand from spec 23 section 6.6 and what LibreOffice draws.</summary>
[TestClass]
public sealed class OdfGradientMapperTests
{
    private const string Fill = "draw:fill=\"gradient\" draw:fill-gradient-name=\"g\"";

    private static string Gradient(string attributes, string children = "")
    {
        return "<draw:gradient draw:name=\"g\" draw:start-color=\"#ff0000\" draw:end-color=\"#0000ff\" " + attributes + ">" + children + "</draw:gradient>";
    }

    private static string Opacity(string attributes)
    {
        return "<draw:opacity draw:name=\"o\" " + attributes + "/>";
    }

    private static GradientFill Read(OdfReadRun run, string resources, string more = "", string shape = OdfFormatRun.Square)
    {
        return (GradientFill)OdfFormatRun.Read(run, Fill + " " + more, resources, shape).Format.Fill!;
    }

    // The stops as "position color alpha", with the alpha only when it is not opaque.
    private static string Stops(GradientFill fill)
    {
        return string.Join(", ", fill.Stops.Select(static s =>
        {
            Rgb24 color = s.Color.Srgb;
            string alpha = s.Color.Transforms.Count == 0 ? string.Empty : " " + s.Color.Transforms.Single().Value.ToString(CultureInfo.InvariantCulture);
            return string.Create(CultureInfo.InvariantCulture, $"{s.Position.Units} {color.R:x2}{color.G:x2}{color.B:x2}") + alpha;
        }));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-161")]
    [DataRow("0deg", 90)]
    [DataRow("30deg", 60)]
    [DataRow("90deg", 0)]
    [DataRow("180deg", 270)]
    [DataRow("270deg", 180)]
    public void Linear_TurnsTheAngleAndPutsTheBorderBeforeTheStart(string angle, int expected)
    {
        using var run = new OdfReadRun();
        GradientFill fill = Read(run, Gradient("draw:style=\"linear\" draw:border=\"20%\" draw:angle=\"" + angle + "\""));
        Assert.AreEqual(new LinearShading(Angle.FromDegrees(expected), false), fill.Shading);
        Assert.AreEqual("20000 ff0000, 100000 0000ff", Stops(fill));
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-161")]
    public void Axial_StartsOnTheAxisAndEndsOnBothSides()
    {
        using var run = new OdfReadRun();
        GradientFill fill = Read(run, Gradient("draw:style=\"axial\" draw:border=\"20%\" draw:angle=\"0deg\""));
        Assert.AreEqual(new LinearShading(Angle.FromDegrees(90), false), fill.Shading);
        Assert.AreEqual("10000 0000ff, 50000 ff0000, 90000 0000ff", Stops(fill));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-161")]
    [DataRow("radial", PathShadeKind.Circle)]
    [DataRow("ellipsoid", PathShadeKind.Circle)]
    [DataRow("square", PathShadeKind.Rectangle)]
    [DataRow("rectangular", PathShadeKind.Rectangle)]
    public void Centered_StartsOutsideAndEndsAtTheCenter(string style, PathShadeKind kind)
    {
        using var run = new OdfReadRun();
        GradientFill fill = Read(run, Gradient("draw:style=\"" + style + "\" draw:cx=\"25%\" draw:cy=\"40%\" draw:border=\"10%\""));
        var shading = (PathShading)fill.Shading!;
        Assert.AreEqual(kind, shading.Kind);
        Assert.AreEqual(new RelativeRect(new Ratio(25_000), new Ratio(40_000), new Ratio(75_000), new Ratio(60_000)), shading.FocusRect);
        Assert.AreEqual("0 0000ff, 90000 ff0000", Stops(fill));
        Assert.AreEqual(0, run.ShapeCodes.Length, "in a square box all are exact");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-161")]
    [DataRow("ellipsoid", "", 1)]
    [DataRow("square", "", 1)]
    [DataRow("rectangular", "", 0)]
    [DataRow("rectangular", "draw:angle=\"30deg\"", 1)]
    [DataRow("radial", "draw:angle=\"30deg\"", 0)]
    public void Centered_InAWideBox_ReportsWhatTheModelDrawsDifferently(string style, string angle, int expected)
    {
        using var run = new OdfReadRun();
        _ = Read(run, Gradient("draw:style=\"" + style + "\" " + angle), shape: OdfFormatRun.Rect);
        Assert.AreEqual(expected, run.Count("PS2314"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-161")]
    public void Intensities_ScaleTheEndColors()
    {
        using var run = new OdfReadRun();
        GradientFill fill = Read(run, Gradient("draw:style=\"linear\" draw:start-intensity=\"100%\" draw:end-intensity=\"0%\""));
        Assert.AreEqual("0 ff0000, 100000 000000", Stops(fill));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-162")]
    public void Steps_AreBandsOfOneColorEach()
    {
        using var run = new OdfReadRun();
        GradientFill fill = Read(run, Gradient("draw:style=\"linear\""), "draw:gradient-step-count=\"4\"");

        // Colors at 0, 1/3, 2/3 and 1: 255 * 2/3 = 170 and 255 / 3 = 85.
        Assert.AreEqual("0 ff0000, 25000 ff0000, 25000 aa0055, 50000 aa0055, 50000 5500aa, 75000 5500aa, 75000 0000ff, 100000 0000ff", Stops(fill));
        Assert.AreEqual(1, run.Count("PS2314"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-162")]
    [DataRow("0", 2)]
    [DataRow("1", 6)]
    [DataRow("2147483647", 512)]
    public void Steps_AreKeptBetweenThreeAndTheLevelsOfAColor(string steps, int expected)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(expected, Read(run, Gradient("draw:style=\"linear\""), "draw:gradient-step-count=\"" + steps + "\"").Stops.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-163")]
    public void Opacity_AlongTheSameLine_IsSampledAtTheStopsOfBoth()
    {
        using var run = new OdfReadRun();
        string resources = Gradient("draw:style=\"linear\"") + Opacity("draw:style=\"linear\" draw:start=\"100%\" draw:end=\"0%\" draw:border=\"50%\"");
        GradientFill fill = Read(run, resources, "draw:opacity-name=\"o\" draw:opacity=\"10%\"");

        // The opacity is 100 % up to the middle, where the color is halfway: 127.5 rounds to 128.
        Assert.AreEqual("0 ff0000, 50000 800080, 100000 0000ff 0", Stops(fill));
        Assert.AreEqual(0, run.ShapeCodes.Length);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-163")]
    public void Opacity_TheOtherWayRound_IsTurned()
    {
        using var run = new OdfReadRun();
        string resources = Gradient("draw:style=\"linear\"") + Opacity("draw:style=\"linear\" draw:start=\"100%\" draw:end=\"0%\" draw:angle=\"180deg\"");
        Assert.AreEqual("0 ff0000 0, 100000 0000ff", Stops(Read(run, resources, "draw:opacity-name=\"o\"")));
        Assert.AreEqual(0, run.ShapeCodes.Length);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-163")]
    public void Opacity_AlongAnotherLine_IsReported()
    {
        using var run = new OdfReadRun();
        string resources = Gradient("draw:style=\"linear\"") + Opacity("draw:style=\"radial\" draw:start=\"100%\" draw:end=\"0%\"");
        _ = Read(run, resources, "draw:opacity-name=\"o\"");
        Assert.AreEqual(1, run.Count("PS2314"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-163")]
    public void Opacity_OfASolidFill_IsAGradientOfOneColor()
    {
        using var run = new OdfReadRun();
        var fill = (GradientFill)OdfFormatRun.Read(
            run, "draw:fill=\"solid\" draw:fill-color=\"#00ff00\" draw:opacity-name=\"o\"", Opacity("draw:style=\"linear\" draw:start=\"25%\" draw:end=\"75%\"")).Format.Fill!;
        Assert.AreEqual("0 00ff00 25000, 100000 00ff00 75000", Stops(fill));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-163")]
    public void ConstantOpacity_IsOnEveryStop()
    {
        using var run = new OdfReadRun();
        Assert.AreEqual("0 ff0000 40000, 100000 0000ff 40000", Stops(Read(run, Gradient("draw:style=\"linear\""), "draw:opacity=\"40%\"")));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-164")]
    public void ExtensionStops_ReplaceTheEndColors_UnlessExtensionsAreOff()
    {
        const string Stop = "<loext:gradient-stop svg:offset=\"{0}\" loext:color-type=\"rgb\" loext:color-value=\"{1}\"/>";
        string children = string.Concat(
            string.Format(CultureInfo.InvariantCulture, Stop, "0", "#ff0000"),
            string.Format(CultureInfo.InvariantCulture, Stop, "0.25", "#00ff00"),
            string.Format(CultureInfo.InvariantCulture, Stop, "1", "#0000ff"));
        using var on = new OdfReadRun();
        Assert.AreEqual("0 ff0000, 25000 00ff00, 100000 0000ff", Stops(Read(on, Gradient("draw:style=\"linear\"", children))));
        using var off = new OdfReadRun(new OdpLoadOptions { ReadExtensions = false });
        Assert.AreEqual("0 ff0000, 100000 0000ff", Stops(Read(off, Gradient("draw:style=\"linear\"", children))));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-164")]
    public void ExtensionStops_BeyondTheLimit_AreLeftOut()
    {
        string children = string.Concat(Enumerable.Repeat("<loext:gradient-stop svg:offset=\"0.5\" loext:color-value=\"#00ff00\"/>", ResourceLimits.Server.MaxGradientStops + 1));
        using var run = new OdfReadRun();
        Assert.IsTrue(Read(run, Gradient("draw:style=\"linear\"", children)).Stops.Count <= ResourceLimits.Server.MaxGradientStops);
        Assert.AreEqual(1, run.Count("PS2314"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-171")]
    [DataRow("LibreOffice/26.8.0.1$Windows_X86_64 LibreOffice_project/0", 60)]
    [DataRow("SomeEditor/1.0", 150)]
    public void AnglesWithoutAUnit_FollowTheProducer(string generator, int expected)
    {
        // 300 is 30 degrees in tenths, and 300 degrees otherwise: 90 - 300 = -210 = 150.
        using var run = new OdfReadRun(generator: OdfGenerator.Parse(generator));
        GradientFill fill = Read(run, Gradient("draw:style=\"linear\" draw:angle=\"300\""));
        Assert.AreEqual(Angle.FromDegrees(expected), ((LinearShading)fill.Shading!).Angle);
        Assert.AreEqual(1, run.Count("PS2337"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-161")]
    public void AGradientThatManyShapesName_IsOneFill()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(OdfFormatRun.Square + OdfFormatRun.Square, OdfFormatRun.Style(Fill), Gradient("draw:style=\"linear\""));
        Assert.AreSame(((PowerSharp.Shapes.AutoShape)slide.Shapes.Shapes[0]).Format.Fill, ((PowerSharp.Shapes.AutoShape)slide.Shapes.Shapes[1]).Format.Fill);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-161")]
    public void AMissingGradient_IsReportedAndLeavesTheColor()
    {
        using var run = new OdfReadRun();
        Assert.IsInstanceOfType<SolidFill>(OdfFormatRun.Read(run, Fill + " draw:fill-color=\"#123456\"").Format.Fill);
        Assert.AreEqual(1, run.Count("PS2306"));
    }
}
