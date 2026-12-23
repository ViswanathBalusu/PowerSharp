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
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-051")]
public sealed class ContrastRuleTests
{
    [TestMethod]
    public void BlackOnWhite_IsNoFinding()
    {
        using var deck = new LayoutLintDeck();
        LayoutLintDeck.Color(deck.Box("aaaa"), 0, 0, 0);

        Assert.IsEmpty(deck.Findings("PSL3823"));
    }

    [TestMethod]
    public void LightTextOnTheSlide_GetsAnotherColor()
    {
        using var deck = new LayoutLintDeck();
        LayoutLintDeck.Color(deck.Box("aaaa"), 200, 200, 200);

        LintFinding finding = deck.FixAndRecheck("PSL3823");

        Assert.IsInstanceOfType<FormatTextOperation>(finding.SuggestedOps.Single());
    }

    [TestMethod]
    public void TextOfADiagramNode_WithTooLittleContrast_GetsAnotherColor()
    {
        using var deck = new LayoutLintDeck();
        SmartArtFrame frame = deck.Slide.Shapes.Shapes.AddSmartArt(
            new PowerSharp.Primitives.Geometry.Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(600), Length.FromPoints(300)),
            PowerSharp.SmartArt.SmartArtLayout.BasicBlockList,
            new PowerSharp.SmartArt.SmartArtCreateOptions { Nodes = [new PowerSharp.SmartArt.SmartArtNodeSpec("aaaa")] });
        frame.Diagram.Nodes[0].Text.Paragraphs[0].Runs.Single().Properties.Fill = new SolidFill(ColorSpec.FromSrgb(0x30, 0x60, 0xB0));

        _ = deck.FixAndRecheck("PSL3823");
    }

    // White on white is 1:1; a gradient that ends light under part of the text is found where the text has too little contrast.
    [TestMethod]
    public void WhiteTextOnALightGradient_IsFound()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaaaaaaaaaaaaaaaaaa", height: 40);
        box.Format.Fill = new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(0, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(255, 255, 255))], new LinearShading(Angle.FromDegrees(0), null), null, TileFlip.None, null);
        LayoutLintDeck.Color(box, 255, 255, 255);

        LintFinding finding = deck.Findings("PSL3823").Single();

        Assert.AreEqual(ElementRef.Of(box), finding.Ref);
    }

    [TestMethod]
    public void TextOverAPictureOfItsOwnColor_IsFound()
    {
        using var deck = new LayoutLintDeck();
        using var png = new System.IO.MemoryStream();
        using (var image = PowerSharp.Imaging.RasterImage.Create(8, 8, PowerSharp.Imaging.PixelFormat.Rgba32))
        {
            for (int y = 0; y < 8; y++)
            {
                image.GetRowSpan(y).Fill(255);
            }

            image.Encode(png, new PowerSharp.Imaging.PngEncoderOptions());
        }

        PowerSharp.Pictures.PresentationImage stored = deck.Presentation.Images.Add(png.ToArray());
        _ = deck.Slide.Shapes.Shapes.AddPicture(stored.Reference, new PowerSharp.Primitives.Geometry.Rect2D(Length.FromPoints(90), Length.FromPoints(90), Length.FromPoints(240), Length.FromPoints(60)), PowerSharp.Pictures.PictureFit.Stretch);
        LayoutLintDeck.Color(deck.Box("aaaa"), 250, 250, 250);

        Assert.HasCount(1, deck.Findings("PSL3823"));
    }
}
