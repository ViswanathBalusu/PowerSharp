// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-052")]
public sealed class PictureQualityRulesTests
{
    [TestMethod]
    [DataRow(200.0, 200.0, 0)]
    [DataRow(200.0, 150.0, 1)]
    public void Distortion_IsFoundAndCroppedAway(double width, double height, int expected)
    {
        using var deck = new LayoutLintDeck();
        Picture(deck, 600, 600, width, height);

        Assert.HasCount(expected, deck.Findings("PSL3826"));
        if (expected > 0)
        {
            _ = deck.FixAndRecheck("PSL3826");
        }
    }

    [TestMethod]
    [DataRow(600, 0)]
    [DataRow(100, 1)]
    public void Resolution_BelowOneHundredAndFiftyPixelsPerInch_IsFound(int pixels, int expected)
    {
        using var deck = new LayoutLintDeck();
        Picture(deck, pixels, pixels, 144, 144);

        Assert.HasCount(expected, deck.Findings("PSL3827"));
    }

    private static void Picture(LayoutLintDeck deck, int across, int down, double width, double height)
    {
        using var png = new System.IO.MemoryStream();
        using (var image = PowerSharp.Imaging.RasterImage.Create(across, down, PowerSharp.Imaging.PixelFormat.Rgba32))
        {
            image.Encode(png, new PowerSharp.Imaging.PngEncoderOptions());
        }

        PowerSharp.Pictures.PresentationImage stored = deck.Presentation.Images.Add(png.ToArray());
        _ = deck.Slide.Shapes.Shapes.AddPicture(stored.Reference, new PowerSharp.Primitives.Geometry.Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(width), Length.FromPoints(height)), PowerSharp.Pictures.PictureFit.Stretch);
    }
}
