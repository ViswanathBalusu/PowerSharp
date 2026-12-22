// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>
/// Shapes that follow their text (T12.10.03, FR-LYT-264). The sizes are those that PowerPoint 16.0 build 20625 gave to shapes at (300, 200) pt with
/// lines of 24 pt; the error is 0.005 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeAutofitTests
{
    [TestMethod]
    [Requirement("FR-LYT-264")]
    [DataRow(PresetShape.Rectangle, 38f, 38.3711)]
    [DataRow(PresetShape.Rectangle, 96f, 96.9375)]
    [DataRow(PresetShape.Rectangle, 110f, 111.0742)]
    [DataRow(PresetShape.Ellipse, 24f, 34.0781)]
    [DataRow(PresetShape.Ellipse, 48f, 68.1562)]
    [DataRow(PresetShape.Ellipse, 110f, 156.1914)]
    [DataRow(PresetShape.Ellipse, 192f, 272.625)]
    [DataRow(PresetShape.Triangle, 24f, 48.1406)]
    [DataRow(PresetShape.Triangle, 192f, 385.125)]
    [DataRow(PresetShape.RoundRectangle, 24f, 26.8125)]
    [DataRow(PresetShape.RoundRectangle, 120f, 134.0625)]
    [DataRow(PresetShape.RoundRectangle, 192f, 212.625)]
    public void Height_IsThatOfTheMeasuredShapes(PresetShape preset, float needed, double expected)
    {
        foreach (double before in new[] { 60.0, 400.0 })
        {
            ShapeFrame result = Fit(Frame(200, before), needed, geometry: PresetGeometry.Create(preset));

            Check(300, 200, 200, expected, result);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-264")]
    [DataRow(0f, 200.0)]
    [DataRow(0.5f, 181.5313)]
    [DataRow(1f, 163.0625)]
    public void TheEdgeOfTheAnchor_Stays(float anchor, double y)
    {
        Check(300, y, 120, 96.9375, Fit(Frame(120, 60), 96, stays: new PointF(0, anchor)));
    }

    [TestMethod]
    [Requirement("FR-LYT-264")]
    [DataRow(0f, 300.0)]
    [DataRow(0.5f, 333.6198)]
    [DataRow(1f, 367.2398)]
    public void Width_FollowsUnwrappedText(float alignment, double x)
    {
        Check(x, 200, 52.7602, 96.9375, Fit(Frame(120, 60), 96, 52.25f, new PointF(alignment, 0)));
    }

    [TestMethod]
    [Requirement("FR-LYT-264")]
    public void RotatedShapes_KeepTheirCenter()
    {
        Check(300, 181.5313, 120, 96.9375, Fit(Frame(120, 60), 96, isRotated: true));
        Check(333.6198, 181.5313, 52.7602, 96.9375, Fit(Frame(120, 60), 96, 52.25f, isRotated: true));
    }

    [TestMethod]
    [Requirement("FR-LYT-264")]
    public void Sizes_AreWholeEmuAndDegenerateInputIsHandled()
    {
        // 1.009765625 x 38 pt x 12700 EMU = 487312.89.
        Assert.AreEqual(487313, Fit(Frame(120, 60), 38).Height.Emu);
        Assert.AreEqual(0, Fit(Frame(0, 0), 0, 0).Height.Emu);

        // A geometry without room for text gives the largest factor, and nothing overflows.
        var empty = new CustomGeometry([], [], [], [], new GeometryTextRect(GeometryValue.Of(0), GeometryValue.Of(0), GeometryValue.Of(0), GeometryValue.Of(0)), []);
        Assert.AreEqual(60 * 12700, Fit(Frame(120, 60), 10, geometry: empty).Height.Emu);
        Assert.AreEqual(int.MaxValue, Fit(Frame(120, 60), 1e30f).Height.Emu);
        Assert.AreEqual(Frame(120, 60), ShapeAutofitGeometry.Fit(Frame(120, 60), false, null, new AutofitResult(LayoutAutofitKind.Shape, 1, 0)));
    }

    private static ShapeFrame Fit(ShapeFrame frame, float height, float? width = null, PointF stays = default, bool isRotated = false, ShapeGeometry? geometry = null)
    {
        var autofit = new AutofitResult(LayoutAutofitKind.Shape, 1, 0) { RequiredWidthPt = width, RequiredHeightPt = height, FixedPoint = stays };
        return ShapeAutofitGeometry.Fit(frame, isRotated, geometry, autofit);
    }

    private static ShapeFrame Frame(double width, double height)
    {
        return new ShapeFrame(Points(300), Points(200), Points(width), Points(height));
    }

    private static Length Points(double value)
    {
        return new Length((long)Math.Round(value * 12700));
    }

    private static void Check(double x, double y, double width, double height, ShapeFrame actual)
    {
        Assert.AreEqual(x, actual.X.Emu / 12700.0, 0.005);
        Assert.AreEqual(y, actual.Y.Emu / 12700.0, 0.005);
        Assert.AreEqual(width, actual.Width.Emu / 12700.0, 0.005);
        Assert.AreEqual(height, actual.Height.Emu / 12700.0, 0.005);
    }
}
