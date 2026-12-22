// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class QuadPointsTests
{
    [TestMethod]
    [Requirement("FR-PDF-235")]
    public void RotatedRegion_HasBoundsAndCounterclockwiseCorners()
    {
        // A square that stands on a corner.
        var quad = new PdfQuad(new Vector2(0, 10), new Vector2(10, 20), new Vector2(20, 10), new Vector2(10, 0));

        (Vector2 minimum, Vector2 maximum) = QuadPointsBuilder.Bounds(quad);

        Assert.AreEqual((Vector2.Zero, new Vector2(20, 20)), (minimum, maximum));
        Assert.IsFalse(QuadPointsBuilder.IsAxisAligned(quad));
        Assert.AreEqual(200, QuadPointsBuilder.Area(quad), 1e-6);
        Assert.AreEqual("10 0 20 10 10 20 0 10", string.Join(' ', QuadPointsBuilder.Build(quad)));
    }

    [TestMethod]
    [Requirement("FR-PDF-236")]
    public void Rectangles_AreAxisAligned_AndLinesHaveNoArea()
    {
        var rectangle = new PdfQuad(new Vector2(0, 10), new Vector2(20, 10), new Vector2(20, 0), Vector2.Zero);
        var line = new PdfQuad(Vector2.Zero, new Vector2(20, 0), new Vector2(20, 0), Vector2.Zero);

        Assert.IsTrue(QuadPointsBuilder.IsAxisAligned(rectangle));
        Assert.AreEqual(0, QuadPointsBuilder.Area(line));
    }
}
