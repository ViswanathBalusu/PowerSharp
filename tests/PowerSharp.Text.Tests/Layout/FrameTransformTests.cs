// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>Rotated bodies and upright text (T12.09.05, FR-LYT-247). The rules were measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FrameTransformTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("a", 500));

    [TestMethod]
    [Requirement("FR-LYT-247")]
    [DataRow(0f, 0f, 0f)]
    [DataRow(90f, 80f, -20f)]
    [DataRow(180f, 100f, 60f)]
    [DataRow(-90f, 20f, 80f)]
    [DataRow(360f, 0f, 0f)]
    [DataRow(float.NaN, 0f, 0f)]
    public void Rotation_TurnsTheTextAboutTheMiddleOfTheRectangle(float degrees, float x, float y)
    {
        TextLayout layout = Lay(new TextBoxSettings { RotationDegrees = degrees });

        Check(x, y, layout);

        // The lines keep the width of the rectangle, also when they stand on it.
        Assert.AreEqual(100f, layout.Columns[0].Bounds.Width);
    }

    [TestMethod]
    [Requirement("FR-LYT-247")]
    [DataRow(0f, 100f)]
    [DataRow(30f, 100f)]
    [DataRow(44.99f, 100f)]
    [DataRow(45f, 60f)]
    [DataRow(90f, 60f)]
    [DataRow(134.99f, 60f)]
    [DataRow(135f, 100f)]
    [DataRow(224.99f, 100f)]
    [DataRow(225f, 60f)]
    [DataRow(314.99f, 60f)]
    [DataRow(315f, 100f)]
    [DataRow(-90f, 60f)]
    public void Upright_CancelsTheRotationOfTheShape(float shape, float width)
    {
        TextLayout layout = Lay(new TextBoxSettings { Upright = true, ShapeRotationDegrees = shape });

        // On the page the text has no rotation, and its rectangle has the same middle.
        Matrix3x2 page = layout.FrameTransform * Matrix3x2.CreateRotation(shape * MathF.PI / 180, new Vector2(50, 30));
        Assert.AreEqual(1f, page.M11, 1e-5f);
        Assert.AreEqual(0f, page.M12, 1e-5f);
        Assert.AreEqual(width, layout.Columns[0].Bounds.Width);
        Assert.AreEqual(50 - (width / 2), page.M31, 1e-3f);
        Assert.AreEqual(30 - ((160 - width) / 2), page.M32, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-247")]
    public void Upright_KeepsTheRotationOfTheBodyAndTheInsets()
    {
        var box = new TextBoxSettings { InsetLeftPt = 3, InsetTopPt = 5, InsetRightPt = 0, InsetBottomPt = 0, Upright = true, ShapeRotationDegrees = 90, RotationDegrees = 180 };
        TextLayout layout = TextLayoutEngineLayout(box);

        // The upright rectangle goes from (20, -20) to (80, 80); turned by 180 degrees the insets are at its right and bottom.
        Matrix3x2 page = layout.FrameTransform * Matrix3x2.CreateRotation(MathF.PI / 2, new Vector2(50, 30));
        Assert.AreEqual(77f, page.M31, 1e-3f);
        Assert.AreEqual(75f, page.M32, 1e-3f);
        Assert.AreEqual(57f, layout.Columns[0].Bounds.Width);
    }

    [TestMethod]
    [Requirement("FR-LYT-247")]
    public void ShapeRotation_AloneChangesNothing()
    {
        Assert.AreEqual(Matrix3x2.Identity, Lay(new TextBoxSettings { ShapeRotationDegrees = 90 }).FrameTransform);
    }

    private static TextLayout Lay(TextBoxSettings box)
    {
        return TextLayoutEngineLayout(box with { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 });
    }

    private static TextLayout TextLayoutEngineLayout(TextBoxSettings box)
    {
        return LayOut(s_font, 100, 60, box, Paragraphs(null, "a"));
    }

    private static void Check(float x, float y, TextLayout layout)
    {
        Assert.AreEqual(x, layout.FrameTransform.M31, 1e-3f);
        Assert.AreEqual(y, layout.FrameTransform.M32, 1e-3f);
    }
}
