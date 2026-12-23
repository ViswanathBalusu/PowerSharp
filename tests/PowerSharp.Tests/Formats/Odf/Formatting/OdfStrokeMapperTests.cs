// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Formatting;

/// <summary>
/// Strokes, dashes and line markers (T23.07.04). The dash and marker resources are those that LibreOffice 26.8 wrote for a presentation of the team that has
/// every preset dash and every arrowhead.
/// </summary>
[TestClass]
public sealed class OdfStrokeMapperTests
{
    private static LineProperties Read(OdfReadRun run, string properties, string resources = "")
    {
        return OdfFormatRun.Read(run, properties, resources).Format.Line!;
    }

    private static LineProperties ReadDash(OdfReadRun run, string dash, string more = "svg:stroke-width=\"0.1cm\"")
    {
        return Read(run, "draw:stroke=\"dash\" draw:stroke-dash=\"d\" " + more, "<draw:stroke-dash draw:name=\"d\" " + dash + "/>");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-168")]
    public void KindWidthColorAndOpacity_Map()
    {
        using var run = new OdfReadRun();
        LineProperties line = Read(run, "draw:stroke=\"solid\" svg:stroke-width=\"0.1cm\" svg:stroke-color=\"#123456\" svg:stroke-opacity=\"50%\"");
        Assert.AreEqual(new Length(36_000), line.Width);
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(new Rgb24(0x12, 0x34, 0x56)).WithAlpha(new Ratio(50_000))), line.Fill);
        Assert.IsNull(line.Dash);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-168")]
    public void NoStroke_IsALineWithoutFill_AndNothingIsNoLine()
    {
        using var none = new OdfReadRun();
        Assert.IsInstanceOfType<NoFill>(Read(none, "draw:stroke=\"none\" svg:stroke-width=\"1cm\"").Fill);
        using var nothing = new OdfReadRun();
        Assert.IsNull(OdfFormatRun.Read(nothing, "draw:fill=\"none\"").Format.Line);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-168")]
    public void WidthsBeyondTheModel_AreClampedAndReported()
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(LineProperties.MaxWidth, Read(run, "draw:stroke=\"solid\" svg:stroke-width=\"90cm\"").Width);
        Assert.AreEqual(1, run.Count("PS2308"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-168")]
    [DataRow("miter", "Miter")]
    [DataRow("middle", "Miter")]
    [DataRow("round", "Round")]
    [DataRow("bevel", "Bevel")]
    [DataRow("none", "Bevel")]
    public void Joins_Map(string join, string expected)
    {
        using var run = new OdfReadRun();
        LineJoin join2 = expected switch { "Miter" => LineJoin.Miter(), "Round" => LineJoin.Round, _ => LineJoin.Bevel };
        Assert.AreEqual(join2, Read(run, "draw:stroke=\"solid\" draw:stroke-linejoin=\"" + join + "\"").Join);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-168")]
    [DataRow("butt", LineCap.Flat)]
    [DataRow("square", LineCap.Square)]
    [DataRow("round", LineCap.Round)]
    public void Caps_Map(string cap, LineCap expected)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(expected, Read(run, "draw:stroke=\"solid\" svg:stroke-linecap=\"" + cap + "\"").Cap);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-169")]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"100%\" draw:distance=\"100%\"", PresetLineDash.SystemDot)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"300%\" draw:distance=\"100%\"", PresetLineDash.SystemDash)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"300%\" draw:dots2=\"1\" draw:dots2-length=\"100%\" draw:distance=\"100%\"", PresetLineDash.SystemDashDot)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"300%\" draw:dots2=\"2\" draw:dots2-length=\"100%\" draw:distance=\"100%\"", PresetLineDash.SystemDashDotDot)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"100%\" draw:distance=\"300%\"", PresetLineDash.Dot)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"400%\" draw:distance=\"300%\"", PresetLineDash.Dash)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"400%\" draw:dots2=\"1\" draw:dots2-length=\"100%\" draw:distance=\"300%\"", PresetLineDash.DashDot)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"800%\" draw:distance=\"300%\"", PresetLineDash.LargeDash)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"800%\" draw:dots2=\"1\" draw:dots2-length=\"100%\" draw:distance=\"300%\"", PresetLineDash.LargeDashDot)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"800%\" draw:dots2=\"2\" draw:dots2-length=\"100%\" draw:distance=\"300%\"", PresetLineDash.LargeDashDotDot)]
    [DataRow("draw:dots1=\"1\" draw:dots2=\"1\" draw:dots2-length=\"400%\" draw:distance=\"300%\"", PresetLineDash.DashDot)]
    [DataRow("draw:dots1=\"1\" draw:dots1-length=\"0.4cm\" draw:distance=\"0.31cm\"", PresetLineDash.Dash)]
    public void StandardDashes_AreThePresets(string dash, PresetLineDash expected)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(LineDash.Preset(expected), ReadDash(run, "draw:style=\"rect\" " + dash).Dash);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-169")]
    public void OtherDashes_AreCustom_InLineWidths()
    {
        using var run = new OdfReadRun();
        var dash = (CustomDash)ReadDash(run, "draw:style=\"rect\" draw:dots1=\"2\" draw:dots1-length=\"0.2cm\" draw:dots2=\"1\" draw:dots2-length=\"650%\" draw:distance=\"0.15cm\"").Dash!;
        var gap = new Ratio(150_000);
        CollectionAssert.AreEqual(
            new DashStop[] { new(new Ratio(200_000), gap), new(new Ratio(200_000), gap), new(new Ratio(650_000), gap) }, dash.Stops.ToArray());
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-169")]
    public void RoundDashes_HaveRoundCaps_AndACapTakesPartOfTheGap()
    {
        using var round = new OdfReadRun();
        LineProperties line = ReadDash(round, "draw:style=\"round\" draw:dots1=\"1\" draw:dots1-length=\"300%\" draw:distance=\"100%\"");
        Assert.AreEqual(LineCap.Round, line.Cap);
        Assert.AreEqual(LineDash.Preset(PresetLineDash.SystemDash), line.Dash);

        // Without its caps the dash is 200 % and the gap 200 %; with them they are 300 % and 100 %.
        using var cap = new OdfReadRun();
        line = ReadDash(cap, "draw:style=\"round\" draw:dots1=\"1\" draw:dots1-length=\"200%\" draw:distance=\"200%\"", "svg:stroke-width=\"0.1cm\" svg:stroke-linecap=\"square\"");
        Assert.AreEqual(LineCap.Square, line.Cap);
        Assert.AreEqual(LineDash.Preset(PresetLineDash.SystemDash), line.Dash);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-169")]
    public void HostileDotCounts_AreLimited()
    {
        using var run = new OdfReadRun();
        var dash = (CustomDash)ReadDash(run, "draw:dots1=\"2147483647\" draw:dots1-length=\"700%\" draw:dots2=\"2147483647\" draw:distance=\"200%\"").Dash!;
        Assert.IsTrue(dash.Stops.Count <= run.Scope.Limits.MaxCustomDashStops);
        Assert.AreNotEqual(0, run.Count("PS2308"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-169")]
    public void AMissingDash_IsReportedAndSolid()
    {
        using var run = new OdfReadRun();
        Assert.IsNull(Read(run, "draw:stroke=\"dash\" draw:stroke-dash=\"nowhere\"").Dash);
        Assert.AreEqual(1, run.Count("PS2306"));
    }

    // The width of the line is 0.1 cm; the widths of the markers are the multiples of it that LibreOffice writes.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-170")]
    [DataRow("0 0 300 300", "M150 0l150 300h-300z", "0.3cm", LineEndType.Triangle, LineEndSize.Medium, LineEndSize.Medium)]
    [DataRow("0 0 200 200", "M100 0l100 200h-200z", "0.2cm", LineEndType.Triangle, LineEndSize.Small, LineEndSize.Small)]
    [DataRow("0 0 500 500", "M250 0l250 500h-500z", "0.5cm", LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large)]
    [DataRow("0 0 500 200", "M250 0l250 200h-500z", "0.5cm", LineEndType.Triangle, LineEndSize.Large, LineEndSize.Small)]
    [DataRow("0 0 20 30", "M10 0l-10 30h20z", "0.3cm", LineEndType.Triangle, LineEndSize.Medium, LineEndSize.Large)]
    [DataRow("0 0 300 300", "M150 0l150 300-150-120-150 120z", "0.3cm", LineEndType.Stealth, LineEndSize.Medium, LineEndSize.Medium)]
    [DataRow("0 0 300 300", "M150 0l150 150-150 150-150-150z", "0.3cm", LineEndType.Diamond, LineEndSize.Medium, LineEndSize.Medium)]
    [DataRow("0 0 300 300", "M150 0l75 21 54 54 21 75-21 75-54 54-75 21-75-21-54-54-21-75 21-75 54-54z", "0.3cm", LineEndType.Oval, LineEndSize.Medium, LineEndSize.Medium)]
    [DataRow("0 0 350 350", "M175 0l175 275-75 75-50-75v75h-100v-75l-50 75-75-75z", "0.35cm", LineEndType.Arrow, LineEndSize.Medium, LineEndSize.Medium)]
    [DataRow("0 0 350 350", "M175 0l175 322-28 28-129-248v248h-37v-248l-129 248-27-28z", "0.35cm", LineEndType.Arrow, LineEndSize.Medium, LineEndSize.Medium)]
    [DataRow("0 0 250 275", "M125 0l125 175-75 75v25-25h-100v25-25l-75-75z", "0.25cm", LineEndType.Arrow, LineEndSize.Small, LineEndSize.Small)]
    [DataRow("0 0 550 250", "M275 0l275 215-75 35-150-125v125h-100v-125l-150 125-75-35z", "0.55cm", LineEndType.Arrow, LineEndSize.Large, LineEndSize.Small)]
    [DataRow("0 0 550 550", "M275 0l275 475-75 75-150-275v275h-100v-275l-150 275-75-75z", "0.55cm", LineEndType.Arrow, LineEndSize.Large, LineEndSize.Large)]
    public void StandardMarkers_AreRecognized(string viewBox, string path, string width, LineEndType type, LineEndSize expectedWidth, LineEndSize expectedLength)
    {
        using var run = new OdfReadRun();
        LineProperties line = Read(
            run,
            "draw:stroke=\"solid\" svg:stroke-width=\"0.1cm\" draw:marker-end=\"m\" draw:marker-end-width=\"" + width + "\"",
            "<draw:marker draw:name=\"m\" svg:viewBox=\"" + viewBox + "\" svg:d=\"" + path + "\"/>");
        Assert.AreEqual(new LineEnd(type, expectedWidth, expectedLength), line.Tail);
        Assert.IsNull(line.Head);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-170")]
    [DataRow("0 0 10 10", "M0 0h10v10h-10z", LineEndType.Diamond)]
    [DataRow("0 0 300 300", "M0 0h50v250h200v-250h50v300h-300z", LineEndType.Triangle)]
    [DataRow("0 0 300 300", "M150 0l150 150-150 150-150-150zM100 100h50v50h-50z", LineEndType.Triangle)]
    [DataRow("0 0 300 300", "nonsense", LineEndType.Triangle)]
    public void OtherMarkers_AreApproximatedReportedAndKept(string viewBox, string path, LineEndType expected)
    {
        using var run = new OdfReadRun();
        AutoShape shape = OdfFormatRun.Read(
            run, "draw:stroke=\"solid\" draw:marker-start=\"m\" draw:marker-start-width=\"0.3cm\"", "<draw:marker draw:name=\"m\" svg:viewBox=\"" + viewBox + "\" svg:d=\"" + path + "\"/>");
        Assert.AreEqual(expected, shape.Format.Line!.Head!.Type);
        Assert.AreEqual(1, run.Count("PS2316"));
        Assert.IsTrue(shape.Preserved.Any(static p => p.LocalName == "marker"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-170")]
    [DataRow("draw:marker-start=\"\"", 0)]
    [DataRow("draw:marker-start=\"nowhere\"", 1)]
    public void NoMarker_IsDeclared(string marker, int unresolved)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(LineEndType.None, Read(run, "draw:stroke=\"solid\" " + marker).Head!.Type);
        Assert.AreEqual(unresolved, run.Count("PS2306"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-168")]
    public void Connectors_HaveTheirLine()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(
            "<draw:line draw:style-name=\"gr1\" svg:x1=\"0cm\" svg:y1=\"0cm\" svg:x2=\"2cm\" svg:y2=\"1cm\"/>", OdfFormatRun.Style("draw:stroke=\"solid\" svg:stroke-width=\"0.2cm\""));
        Assert.AreEqual(new Length(72_000), ((Connector)slide.Shapes.Shapes[0]).Format.Line!.Width);
    }
}
