// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SvgConversion;

/// <summary>T14.20.02: solid paints, pad gradients and strokes become fills and lines of chapter 10 (spec 14 section 6.10).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-570")]
public sealed class PaintMapperTests
{
    [TestMethod]
    public void SolidFillAndStroke_WithOpacity()
    {
        using var scene = new SvgCase(
            "<rect x=\"20\" y=\"20\" width=\"100\" height=\"80\" fill=\"#C00000\" fill-opacity=\"0.5\" stroke=\"#0000FF\" stroke-width=\"4\" "
            + "stroke-linecap=\"round\" stroke-linejoin=\"bevel\" stroke-dasharray=\"12 8\"/>");

        var shape = (AutoShape)scene.Leaves.Single();
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(0xC0, 0, 0).WithAlpha(new Ratio(50_000))), shape.Format.Fill);
        LineProperties line = shape.Format.Line!;
        Assert.AreEqual(4 * SvgCase.Px, line.Width!.Value.Emu);
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(0, 0, 0xFF)), line.Fill);
        Assert.AreEqual(LineCap.Round, line.Cap);
        Assert.IsInstanceOfType<BevelJoin>(line.Join);

        // Dashes of 12 and 8 over a width of 4 are 300% and 200%.
        Assert.AreEqual(new DashStop(new Ratio(300_000), new Ratio(200_000)), ((CustomDash)line.Dash!).Stops.Single());
    }

    [TestMethod]
    public void PadGradients()
    {
        using var scene = new SvgCase(
            "<defs><linearGradient id=\"l\"><stop offset=\"0\" stop-color=\"#FF0000\"/><stop offset=\"1\" stop-color=\"#0000FF\"/></linearGradient>"
            + "<linearGradient id=\"v\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#000000\"/><stop offset=\"1\" stop-color=\"#FFFFFF\"/></linearGradient>"
            + "<radialGradient id=\"r\"><stop offset=\"0\" stop-color=\"#FFFFFF\"/><stop offset=\"1\" stop-color=\"#008000\"/></radialGradient></defs>"
            + "<rect x=\"10\" y=\"10\" width=\"180\" height=\"40\" fill=\"url(#l)\"/><rect x=\"10\" y=\"60\" width=\"180\" height=\"40\" fill=\"url(#v)\"/>"
            + "<circle cx=\"100\" cy=\"150\" r=\"45\" fill=\"url(#r)\"/>");

        GradientFill[] fills = [.. scene.Leaves.Select(static shape => (GradientFill)((AutoShape)shape).Format.Fill!)];
        Assert.AreEqual(0, ((LinearShading)fills[0].Shading!).Angle.Degrees, 0.01);
        Assert.AreEqual(90, ((LinearShading)fills[1].Shading!).Angle.Degrees, 0.01);
        Assert.AreEqual((0, 100_000), ((int)fills[0].Stops[0].Position.Units, (int)fills[0].Stops[^1].Position.Units));
        Assert.AreEqual(PathShadeKind.Circle, ((PathShading)fills[2].Shading!).Kind);

        // The gradient ends at the radius, which is 1 / 1.4142 of the way to the corner of the frame.
        Assert.AreEqual(100_000, (int)fills[2].Stops[^1].Position.Units);
        Assert.AreEqual(ColorSpec.FromSrgb(0, 0x80, 0), fills[2].Stops[^1].Color);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }
}
