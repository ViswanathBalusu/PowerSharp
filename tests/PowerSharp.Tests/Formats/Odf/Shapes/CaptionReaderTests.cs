// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Shapes;

/// <summary>Captions (T23.05.06, FR-ODP-121).</summary>
[TestClass]
public sealed class CaptionReaderTests
{
    private static (AutoShape Shape, PresetGeometry Geometry) Read(OdfReadRun run, string attributes, string properties = "")
    {
        Slide slide = run.ReadShapes(
            "<draw:caption draw:style-name=\"c\" svg:x=\"14cm\" svg:y=\"10cm\" svg:width=\"4cm\" svg:height=\"2cm\" " + attributes + "><text:p>A</text:p></draw:caption>",
            "<style:style style:name=\"c\" style:family=\"graphic\"><style:graphic-properties " + properties + "/></style:style>");
        var shape = (AutoShape)slide.Shapes.Shapes[0];
        return (shape, (PresetGeometry)shape.Geometry!);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-121")]
    public void Caption_IsAWedgeCallout()
    {
        using var run = new OdfReadRun();
        (AutoShape shape, PresetGeometry geometry) = Read(run, "draw:caption-point-x=\"-1cm\" draw:caption-point-y=\"4cm\"");
        Assert.AreEqual(PresetShape.WedgeRectangleCallout, geometry.Preset);

        // From the center: (-1 - 2) / 4 of the width and (4 - 1) / 2 of the height.
        Assert.AreEqual(-75_000, geometry.GetAdjustment("adj1"));
        Assert.AreEqual(150_000, geometry.GetAdjustment("adj2"));
        Assert.AreEqual("A", OdfReadRun.Text(shape));
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-121")]
    public void RoundCaption_IsARoundWedgeCallout()
    {
        using var run = new OdfReadRun();
        (_, PresetGeometry geometry) = Read(run, "draw:corner-radius=\"0.5cm\" draw:caption-point-x=\"2cm\" draw:caption-point-y=\"3cm\"");
        Assert.AreEqual(PresetShape.WedgeRoundRectangleCallout, geometry.Preset);
        Assert.AreEqual(0, geometry.GetAdjustment("adj1"));
        Assert.AreEqual(100_000, geometry.GetAdjustment("adj2"));
        Assert.AreEqual(25_000, geometry.GetAdjustment("adj3"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-121")]
    // The adjust values are the start and the end of the leader as (y, x). It leaves the left edge in the middle unless the style says otherwise.
    [DataRow("straight-line", "", 50_000L, 0L)]
    [DataRow("angled-line", " draw:caption-escape=\"25%\" draw:caption-gap=\"0.4cm\"", 25_000L, -10_000L)]
    [DataRow("angled-connector-line", " draw:caption-escape=\"1cm\" draw:caption-escape-direction=\"vertical\"", 100_000L, 25_000L)]
    public void LineCaption_IsABorderCalloutWithALeader(string type, string properties, long startY, long startX)
    {
        using var run = new OdfReadRun();
        (_, PresetGeometry geometry) = Read(run, "draw:caption-point-x=\"-1cm\" draw:caption-point-y=\"4cm\"", "draw:caption-type=\"" + type + "\"" + properties);
        Assert.AreEqual(PresetShape.BorderCallout1, geometry.Preset);
        Assert.AreEqual(startY, geometry.GetAdjustment("adj1"));
        Assert.AreEqual(startX, geometry.GetAdjustment("adj2"));
        Assert.AreEqual(200_000, geometry.GetAdjustment("adj3"));
        Assert.AreEqual(-25_000, geometry.GetAdjustment("adj4"));
        Assert.AreEqual(1, run.Count("PS2331"));
    }
}
