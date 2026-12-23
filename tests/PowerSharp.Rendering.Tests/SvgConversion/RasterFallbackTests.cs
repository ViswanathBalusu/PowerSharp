// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SvgConversion;

/// <summary>T14.20.04: what shapes cannot express becomes pictures, and the whole looks like the image (spec 14 section 6.10, FR-IMG-571).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-571")]
public sealed class RasterFallbackTests
{
    private const string Defs =
        "<defs><linearGradient id=\"g\" x1=\"0\" x2=\"0.25\" spreadMethod=\"reflect\"><stop offset=\"0\" stop-color=\"#000000\"/><stop offset=\"1\" stop-color=\"#FFC000\"/></linearGradient>"
        + "<pattern id=\"p\" width=\"20\" height=\"20\" patternUnits=\"userSpaceOnUse\"><rect width=\"10\" height=\"10\" fill=\"#0070C0\"/></pattern>"
        + "<mask id=\"m\"><rect width=\"200\" height=\"200\" fill=\"#808080\"/></mask><clipPath id=\"c\"><circle cx=\"60\" cy=\"150\" r=\"30\"/></clipPath>"
        + "<filter id=\"f\"><feGaussianBlur stdDeviation=\"3\"/></filter></defs>";

    [TestMethod]
    [DataRow("<rect x=\"20\" y=\"20\" width=\"160\" height=\"60\" fill=\"url(#g)\"/>")]
    [DataRow("<rect x=\"20\" y=\"20\" width=\"160\" height=\"60\" fill=\"url(#p)\"/>")]
    [DataRow("<rect x=\"20\" y=\"20\" width=\"160\" height=\"60\" fill=\"#C00000\" mask=\"url(#m)\"/>")]
    [DataRow("<rect x=\"20\" y=\"110\" width=\"100\" height=\"80\" fill=\"#00B050\" clip-path=\"url(#c)\"/>")]
    [DataRow("<rect x=\"40\" y=\"40\" width=\"80\" height=\"80\" fill=\"#7030A0\" filter=\"url(#f)\"/>")]
    public void UnsupportedContent_BecomesAPicture(string element)
    {
        using var scene = new SvgCase(Defs + element + "<rect x=\"150\" y=\"150\" width=\"30\" height=\"30\" fill=\"#333333\"/>");

        Shape[] leaves = [.. scene.Leaves];
        Assert.AreEqual(2, leaves.Length);
        Assert.IsInstanceOfType<PictureFrame>(leaves[0]);
        Assert.IsInstanceOfType<AutoShape>(leaves[1]);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }

    [TestMethod]
    public void RasterScale_SetsThePixelsOfAPicture()
    {
        using var scene = new SvgCase(Defs + "<rect x=\"20\" y=\"20\" width=\"160\" height=\"60\" fill=\"url(#p)\"/>");

        var picture = (PictureFrame)scene.Leaves.Single();
        double pixels = picture.Presentation!.Images.FindForUse(picture.Image!.Value)!.Info.PixelWidth;

        // Two pixels per pixel of 96 DPI, over the width of the frame.
        Assert.AreEqual(2 * picture.FrameExtent!.Value.Width.Emu / (double)SvgCase.Px, pixels, 2);
    }

    [TestMethod]
    public void AViewportThatCutsContent_GivesAPictureOfWhatShows()
    {
        using var scene = new SvgCase("<circle cx=\"200\" cy=\"100\" r=\"50\" fill=\"#C00000\"/>");

        var picture = (PictureFrame)scene.Leaves.Single();
        Assert.AreEqual(200 * SvgCase.Px, picture.Transform!.Offset!.Value.X.Emu + picture.Transform.Extent!.Value.Width.Emu);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }

    [TestMethod]
    [DataRow("<circle cx=\"70\" cy=\"100\" r=\"50\" fill=\"#C00000\"/><circle cx=\"130\" cy=\"100\" r=\"50\" fill=\"#0070C0\"/>", 1, 0)]
    [DataRow("<rect x=\"10\" y=\"50\" width=\"90\" height=\"90\" fill=\"#C00000\"/><rect x=\"100\" y=\"50\" width=\"90\" height=\"90\" fill=\"#0070C0\"/>", 0, 2)]
    [DataRow("<path d=\"M10 10H100L10 100z\" fill=\"#C00000\"/><path d=\"M110 20V110H20z\" fill=\"#0070C0\"/>", 0, 2)]
    [DataRow("<circle cx=\"100\" cy=\"100\" r=\"50\" fill=\"#C00000\" stroke=\"#000000\" stroke-width=\"8\"/>", 1, 0)]
    [DataRow("<circle cx=\"100\" cy=\"100\" r=\"50\" fill=\"#C00000\" stroke=\"#000000\" stroke-width=\"1\"/>", 0, 1)]
    public void Opacity_OfAGroup_GoesToItsShapesOnlyWhenTheyDoNotCoverEachOther(string content, int pictures, int shapes)
    {
        using var scene = new SvgCase("<g opacity=\".5\">" + content + "</g>");

        Assert.AreEqual(pictures, scene.Leaves.Count(static shape => shape is PictureFrame));
        Assert.AreEqual(shapes, scene.Leaves.Count(static shape => shape is AutoShape));
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }
}
