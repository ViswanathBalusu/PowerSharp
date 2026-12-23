// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Shapes;

/// <summary>The decomposition of <c>draw:transform</c> (T23.05.01, spec 23 section 6.3) and the attributes that every element shares.</summary>
[TestClass]
public sealed class OdfTransformTests
{
    // A box of 4 cm by 2 cm at the origin, as producers write one with a transform. Its center is (2 cm, 1 cm).
    private static readonly Rect2D s_box = new(Length.Zero, Length.Zero, new Length(1_440_000), new Length(720_000));

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-112")]
    // Counterclockwise by a in a space with y down: (x, y) -> (x cos a + y sin a, -x sin a + y cos a). The translation moves the center to (10 cm, 10 cm).
    // 30 degrees: center (1.7320508 + 0.5, -1 + 0.8660254) = (2.2320508, -0.1339746).
    [DataRow("rotate (0.523598775598299) translate (7.7679492cm 10.1339746cm)", 330.0, false, DisplayName = "30 degrees")]
    // 90 degrees: center (1, -2). 270 degrees: center (-1, 2).
    [DataRow("rotate (1.5707963267949) translate (9cm 12cm)", 270.0, false, DisplayName = "90 degrees")]
    [DataRow("rotate (4.71238898038469) translate (11cm 8cm)", 90.0, false, DisplayName = "270 degrees")]
    [DataRow("rotate(-30deg) translate(8.7679492cm,8.1339746cm)", 30.0, false, DisplayName = "30 degrees clockwise, with a unit")]
    // The x axis turned around: center (-2, 1).
    [DataRow("matrix (-1 0 0 1 12cm 9cm)", 0.0, true, DisplayName = "horizontal flip")]
    // The y axis turned around is a horizontal flip and half a turn: center (2, -1).
    [DataRow("scale (1 -1) translate (8cm 11cm)", 180.0, true, DisplayName = "vertical flip")]
    public void Decompose_RigidMap_KeepsSizeAndCenter(string text, double rotation, bool flip)
    {
        Assert.IsTrue(OdfTransform.TryRead(text, out OdfTransform transform));
        Assert.IsTrue(transform.TryDecompose(s_box, out DeclaredTransform result, out bool skewed));

        Assert.IsFalse(skewed);
        Assert.AreEqual(1_440_000, result.Extent!.Value.Width.Emu, 1.0);
        Assert.AreEqual(720_000, result.Extent.Value.Height.Emu, 1.0);

        // The center at 10 cm less half of the size.
        Assert.AreEqual(3_600_000 - 720_000, result.Offset!.Value.X.Emu, 1.0);
        Assert.AreEqual(3_600_000 - 360_000, result.Offset.Value.Y.Emu, 1.0);
        Assert.AreEqual(rotation, result.Rotation?.Degrees ?? 0, 0.0001);
        Assert.AreEqual(flip, result.FlipHorizontal ?? false);
        Assert.IsNull(result.FlipVertical);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-112")]
    public void Decompose_Scale_ChangesTheSize()
    {
        Assert.IsTrue(OdfTransform.TryRead("scale (2 0.5)", out OdfTransform transform));
        Assert.IsTrue(transform.TryDecompose(s_box, out DeclaredTransform result, out _));
        Assert.AreEqual(2_880_000, result.Extent!.Value.Width.Emu);
        Assert.AreEqual(360_000, result.Extent.Value.Height.Emu);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-112")]
    public void Read_Skew_IsDroppedReportedAndPreserved()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes("<draw:rect svg:width=\"4cm\" svg:height=\"2cm\" draw:transform=\"skewX (0.3) translate (3cm 3cm)\"/>");
        Shape shape = slide.Shapes.Shapes[0];

        Assert.AreEqual(1, run.Count("PS2317"));
        Assert.IsNull(shape.DeclaredTransform!.Rotation);
        Assert.AreEqual(OdfReadRun.Cm(4), shape.DeclaredTransform.Extent!.Value.Width.Emu);
        Assert.AreEqual(OdfReadRun.Cm(2), shape.DeclaredTransform.Extent.Value.Height.Emu);
        Assert.IsTrue(shape.Preserved.Any(static p => p.Text?.Contains("skewX", StringComparison.Ordinal) == true), "the transform is kept");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-112")]
    [DataRow("")]
    [DataRow("rotate")]
    [DataRow("rotate (")]
    [DataRow("rotate (1 2)")]
    [DataRow("turn (1)")]
    [DataRow("translate (1cm 2cm 3cm)")]
    [DataRow("matrix (1 0 0 1)")]
    [DataRow("translate (5 5)")]
    [DataRow(") rotate (1")]
    public void TryRead_MalformedText_Fails(string text)
    {
        Assert.IsFalse(OdfTransform.TryRead(text, out _));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-112")]
    public void Decompose_FlatMap_Fails()
    {
        Assert.IsTrue(OdfTransform.TryRead("scale (0 1)", out OdfTransform transform));
        Assert.IsFalse(transform.TryDecompose(s_box, out _, out _));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-110")]
    [Requirement("FR-ODP-111")]
    [Requirement("FR-ODP-113")]
    public void Read_CommonAttributes_NameTextsOrderAndIdentifier()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(
            "<draw:rect draw:name=\"top\" draw:z-index=\"2\" ps:shape-id=\"77\" svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"3cm\" svg:height=\"4cm\"><svg:title>T</svg:title><svg:desc>D</svg:desc></draw:rect>"
            + "<draw:ellipse draw:name=\"bottom\" draw:z-index=\"1\" svg:width=\"1cm\" svg:height=\"1cm\"/>");

        Assert.AreEqual("bottom top", string.Join(' ', slide.Shapes.Shapes.Select(static s => s.Name)));
        Shape top = slide.Shapes.Shapes[1];
        Assert.AreEqual(77u, top.Id);
        Assert.AreEqual("T", top.AltTextTitle);
        Assert.AreEqual("D", top.AltText);
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(3), OdfReadRun.Cm(4)), OdfReadRun.Box(top));
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }
}
