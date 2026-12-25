// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
public sealed class StyleChangeTests
{
    [TestMethod]
    public void LayoutChange_KeepsNodes_AndFormattingOfShapesWithTheSameName()
    {
        using Presentation presentation = Deck(out SmartArtDiagram diagram);
        SmartArtShapeFormat shape = diagram.Nodes[0].Format.Primary;
        string name = shape.PresentationName;
        var fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent2));
        shape.Fill = fill;
        string[] ids = [.. diagram.GetAllNodes().Select(static node => node.ModelId)];

        diagram.SetLayout(SmartArtLayout.BasicProcess);

        Assert.AreEqual(SmartArtLayout.BasicProcess, diagram.Layout);
        CollectionAssert.AreEqual(ids, diagram.GetAllNodes().Select(static node => node.ModelId).ToArray());
        SmartArtShapeFormat changed = diagram.Nodes[0].Format.Primary;
        Assert.AreEqual(changed.PresentationName == name ? fill : null, changed.Fill);
    }

    [TestMethod]
    public void WithoutKeeping_FormattingIsCleared()
    {
        using Presentation presentation = Deck(out SmartArtDiagram diagram);
        diagram.Nodes[0].Format.Primary.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent2));

        diagram.SetLayout(SmartArtLayout.BasicBlockList, new LayoutChangeOptions(KeepNodeFormatting: false));

        Assert.IsNull(diagram.Nodes[0].Format.Primary.Fill);
    }

    [TestMethod]
    public void UnavailableLayout_LeavesTheDiagramUnchanged()
    {
        using Presentation presentation = Deck(out SmartArtDiagram diagram);
        SmartArtLayout missing = SmartArtLibrary.BuiltIn.Layouts.First(static info => !info.IsAvailable).Layout;
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => diagram.SetLayout(missing));

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(SmartArtLayout.BasicBlockList, diagram.Layout);
    }

    [TestMethod]
    public void ChangesOfALoadedDiagram_AreWrittenToItsParts()
    {
        using Presentation created = Deck(out _);
        using Presentation loaded = SmartArtDeck.Reload(created);
        SmartArtDiagram diagram = loaded.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;

        diagram.SetLayout(SmartArtLayout.BasicProcess);
        diagram.SetColorStyle(SmartArtColorStyle.DarkFill);
        diagram.SetQuickStyle(SmartArtQuickStyle.WhiteOutline);
        using Presentation again = SmartArtDeck.Reload(loaded);
        SmartArtDiagram read = again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;

        Assert.AreEqual(SmartArtLayout.BasicProcess, read.Layout);
        Assert.AreEqual(SmartArtColorStyle.DarkFill, read.ColorStyle);
        Assert.AreEqual(SmartArtQuickStyle.WhiteOutline, read.QuickStyle);
        Assert.AreEqual(SmartArtLayout.BasicProcess, SmartArtLibrary.BuiltIn.IdentifyLayout(read.Definitions!.Layout!.UniqueId));
        Assert.AreEqual(SmartArtColorStyle.DarkFill, SmartArtLibrary.BuiltIn.IdentifyColors(read.Definitions.Colors!.UniqueId));
        Assert.AreEqual(SmartArtQuickStyle.WhiteOutline, SmartArtLibrary.BuiltIn.IdentifyQuickStyle(read.Definitions.QuickStyle!.UniqueId));
    }

    [TestMethod]
    public void ChangesAfterTheFirstSaveOfANewDiagram_AreWritten()
    {
        using Presentation presentation = Deck(out SmartArtDiagram diagram);
        using Presentation first = SmartArtDeck.Reload(presentation);

        diagram.SetLayout(SmartArtLayout.BasicProcess);
        diagram.SetColorStyle(SmartArtColorStyle.DarkFill);
        using Presentation again = SmartArtDeck.Reload(presentation);
        SmartArtDiagram read = again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;

        Assert.AreEqual(SmartArtLayout.BasicProcess, read.Layout);
        Assert.AreEqual(diagram.Definitions!.Layout!.UniqueId, read.Definitions!.Layout!.UniqueId);
        Assert.AreEqual(diagram.Definitions.Colors!.UniqueId, read.Definitions.Colors!.UniqueId);
    }

    private static Presentation Deck(out SmartArtDiagram diagram)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Point2D.Zero, new Size2D(new Length(6_096_000), new Length(4_064_000)));
        diagram = slide.Shapes.Shapes.AddSmartArt(bounds, options: new SmartArtCreateOptions { Nodes = [new("a"), new("b")] }).Diagram;
        return presentation;
    }
}
