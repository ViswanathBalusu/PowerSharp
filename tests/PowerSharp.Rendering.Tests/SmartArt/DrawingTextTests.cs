// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>The text of the drawing (T18.22.02).</summary>
[TestClass]
[Requirement("FR-SMA-202")]
[Requirement("FR-SMA-203")]
public sealed class DrawingTextTests
{
    [TestMethod]
    public void FittedSize_IsOnRunsWithoutADeclaredOne()
    {
        using var deck = new SmartArtTestDeck();
        TextBody body = deck.Diagram.Nodes[0].Text;
        Paragraph paragraph = body.Paragraphs[0];
        Run bold = paragraph.AppendRun("!");
        bold.Properties.Bold = true;
        bold.Properties.Size = Length.FromPoints(9);

        SmartArtLayoutResult result = deck.Service.Layout(deck.Frame, new SmartArtLayoutRequest(), CancellationToken.None);

        Run[] runs = [.. result.Drawing.Shapes[0].Text!.Paragraphs[0].Runs];
        Assert.AreEqual(result.Fit[0].FontSizePt * 12700.0, runs[0].Properties.Size!.Value.Emu, 1);
        Assert.AreEqual((Length.FromPoints(9), true), (runs[1].Properties.Size, runs[1].Properties.Bold));

        // The text of the node is a copy.
        Assert.IsNull(paragraph.Runs.First().Properties.Size);
    }

    [TestMethod]
    public void Insets_AreTheMarginsOfTheLayout()
    {
        using var deck = new SmartArtTestDeck();

        SmartArtDrawingShape shape = deck.Draw().Shapes[0];

        // The margins of the layout are 0.3 mm for each point of the font size: 39 pt give 11.7 pt.
        TextBodyProperties properties = shape.Text!.Properties;
        Assert.AreEqual(39 * 12700, shape.Text.Paragraphs[0].Runs.Single().Properties.Size!.Value.Emu, 1);
        Assert.AreEqual(148_590, properties.InsetLeft!.Value.Emu);
        Assert.AreEqual((properties.InsetLeft, properties.InsetLeft, properties.InsetLeft), (properties.InsetTop, properties.InsetRight, properties.InsetBottom));
        Assert.AreEqual((TextAnchor.Center, false, TextWrapping.Square), (properties.Anchor, properties.AnchorCenter, properties.Wrap));
        Assert.IsInstanceOfType<Autofit.None>(properties.Autofit);
    }

    [TestMethod]
    public void TextRectangle_LiesInsideTheRoundCorners()
    {
        using var deck = new SmartArtTestDeck();

        SmartArtDrawingShape shape = deck.Draw().Shapes[0];

        // The rectangle of a rounded rectangle is smaller by 0.29289 of its radius, which is a tenth of the short side.
        double inset = shape.Transform!.Extent!.Value.Height.Emu * 0.1 * (1 - Math.Sqrt(0.5));
        Assert.AreEqual(shape.Transform.Offset!.Value.X.Emu + inset, shape.TextTransform!.Offset!.Value.X.Emu, 2);
        Assert.AreEqual(shape.Transform.Extent.Value.Width.Emu - (2 * inset), shape.TextTransform.Extent!.Value.Width.Emu, 2);
    }

    [TestMethod]
    public void ChildrenInOneShape_HaveBulletsAndTheirOwnSize()
    {
        using var deck = new SmartArtTestDeck(SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new("One", [new("Two"), new("Three")])] });

        Paragraph[] paragraphs = [.. deck.Draw().Shapes[0].Text!.Paragraphs];

        Assert.AreSequenceEqual(["One", "Two", "Three"], paragraphs.Select(static paragraph => paragraph.Text).ToArray());
        Assert.AreSequenceEqual([0, 1, 1], paragraphs.Select(static paragraph => paragraph.Properties.Level!.Value).ToArray());
        Assert.IsInstanceOfType<Bullet.None>(paragraphs[0].Properties.Bullet);
        Assert.AreEqual(new Bullet.Character("\u2022"), paragraphs[1].Properties.Bullet);
        Assert.IsLessThan(paragraphs[0].Runs.First().Properties.Size!.Value.Emu, paragraphs[1].Runs.First().Properties.Size!.Value.Emu);
        Assert.IsTrue(paragraphs[1].Properties is { MarginLeft.Emu: > 0, Indent.Emu: < 0 });
    }

    [TestMethod]
    public void EmptyNode_HasAnEmptyParagraphWithTheSize()
    {
        using var deck = new SmartArtTestDeck(SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new(null), new("B")] });

        Paragraph paragraph = deck.Draw().Shapes[0].Text!.Paragraphs.Single();

        // The prompt is not in the drawing, as in PowerPoint.
        Assert.IsEmpty(paragraph.Items);
        Assert.IsGreaterThan(0, paragraph.EndProperties.Size!.Value.Emu);
    }
}
