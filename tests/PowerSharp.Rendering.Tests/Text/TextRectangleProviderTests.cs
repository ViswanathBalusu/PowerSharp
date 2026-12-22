// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>The rectangle that text is laid out in (T12.09.01, FR-LYT-240).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextRectangleProviderTests
{
    private static readonly Length s_width = new(180 * 12700);
    private static readonly Length s_height = new(120 * 12700);

    [TestMethod]
    [Requirement("FR-LYT-240")]
    public void RightTriangle_HasTheRectangleOfItsGeometry()
    {
        // Measured in PowerPoint 16.0 build 20625: text with insets of 10 and 6 pt starts at (25, 76) of a triangle of 180 by 120 pt.
        RectangleF result = TextRectangleProvider.Get(PresetGeometry.Create(PresetShape.RightTriangle), s_width, s_height);

        Assert.AreEqual(new RectangleF(15, 70, 90, 40), result);
    }

    [TestMethod]
    [Requirement("FR-LYT-240")]
    public void WithoutAGeometryOrTextRectangle_ItIsTheWholeShape()
    {
        var whole = new RectangleF(0, 0, 180, 120);

        Assert.AreEqual(whole, TextRectangleProvider.Get((ShapeGeometry?)null, s_width, s_height));
        Assert.AreEqual(whole, TextRectangleProvider.Get(PresetGeometry.Create(PresetShape.Rectangle), s_width, s_height));
        Assert.AreEqual(whole, TextRectangleProvider.Get(new CustomGeometry([], [], [], [], null, []), s_width, s_height));
        Assert.AreEqual(default, TextRectangleProvider.Get((ShapeGeometry?)null, default, default));
    }

    [TestMethod]
    [Requirement("FR-LYT-240")]
    public void ReversedTextRectangle_IsNormalized()
    {
        var rect = new GeometryTextRect(GeometryValue.Of(1270000), GeometryValue.Of(635000), GeometryValue.Of(127000), GeometryValue.Of(0));

        RectangleF result = TextRectangleProvider.Get(new CustomGeometry([], [], [], [], rect, []), s_width, s_height);

        Assert.AreEqual(new RectangleF(10, 0, 90, 50), result);
    }
}
