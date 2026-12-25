// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>The background, prompts, and shapes of which only a part is drawn (T18.23.03).</summary>
[TestClass]
public sealed class SmartArtDecorationTests
{
    [TestMethod]
    [Requirement("RR-SMA-007")]
    public void Background_IsBehindTheShapes_AndTheOutlineOnIt()
    {
        using var deck = new SmartArtTestDeck();
        string plain = Order(deck.Build());

        deck.Diagram.Background.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
        Assert.AreEqual("FillPath " + plain, Order(deck.Build()));

        deck.Diagram.Background.Line = new LineProperties(Length.FromPoints(3), fill: new SolidFill(ColorSpec.FromSrgb(0, 0, 255)));
        Assert.AreEqual("FillPath StrokePath " + plain, Order(deck.Build()));

        deck.Diagram.Background.Fill = null;
        Assert.AreEqual("StrokePath " + plain, Order(deck.Build()));
    }

    [TestMethod]
    [Requirement("RR-SMA-008")]
    public void Prompts_AreDrawnOnlyOnRequest()
    {
        using var deck = new SmartArtTestDeck(SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new(null), new("Beta")] });
        PointPropertySet properties = deck.Diagram.Nodes[0].Point.PropertySet ??= new PointPropertySet();
        properties.PlaceholderText = "[P]";
        properties.IsPlaceholder = true;

        Assert.DoesNotContain("[P]", TestSceneEnvironment.Text(deck.Build()));
        Assert.Contains("[P]", TestSceneEnvironment.Text(deck.Build(new RenderOptions { ShowPlaceholderPrompts = true })));
    }

    [TestMethod]
    [Requirement("RR-SMA-008")]
    public void PromptInTheDrawing_IsHidden_AndAnOwnTextIsNot()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        SmartArtDrawing drawing = deck.Diagram.Drawing!;
        PointPropertySet first = deck.Diagram.Nodes[0].Point.PropertySet ??= new PointPropertySet();
        first.PlaceholderText = "Alpha";
        PointPropertySet second = deck.Diagram.Nodes[1].Point.PropertySet ??= new PointPropertySet();
        second.PlaceholderText = "Beta";
        deck.Diagram.Nodes[0].Text.SetText(string.Empty);
        deck.Diagram.LoadLater(() => drawing.Copy());

        string text = TestSceneEnvironment.Text(deck.Build());

        Assert.DoesNotContain("Alpha", text);
        Assert.Contains("Beta", text);
    }

    [TestMethod]
    [Requirement("RR-SMA-009")]
    public void EmptyPicturePlaceholder_HasFillAndLineOnly()
    {
        using var diagram = new TestDiagram(
            """<layoutNode name="root"><alg type="lin"/><forEach axis="ch" ptType="node"><layoutNode name="picture"><alg type="sp"/><shape type="rect" blipPhldr="1"/><presOf/></layoutNode></forEach></layoutNode>""",
            TestDiagram.Nodes(1));

        string order = Order(diagram);

        Assert.DoesNotContain("DrawImage", order);
        Assert.DoesNotContain("DrawGlyphRun", order);
    }

    [TestMethod]
    [Requirement("RR-SMA-010")]
    public void HiddenGeometry_LeavesTheText()
    {
        using var diagram = new TestDiagram(
            """<layoutNode name="root"><alg type="lin"/><forEach axis="ch" ptType="node"><layoutNode name="text"><alg type="tx"/><shape type="rect" hideGeom="1"/><presOf axis="self"/></layoutNode></forEach></layoutNode>""",
            TestDiagram.Nodes(1));

        Assert.AreEqual("DrawGlyphRun", Order(diagram));
    }

    [TestMethod]
    [Requirement("RR-SMA-012")]
    public void HiddenNodes_AreNotDrawn()
    {
        // Basic Process shows the third level in no shape of its own; a layout that maps only the first level hides the others.
        using var diagram = new TestDiagram(
            """<layoutNode name="root"><alg type="lin"/><forEach axis="ch" ptType="node"><layoutNode name="text"><alg type="tx"/><shape type="rect" hideGeom="1"/><presOf axis="self"/></layoutNode></forEach></layoutNode>""",
            [new SmartArtNodeSpec("Shown", [new SmartArtNodeSpec("Hidden")])]);

        using var session = RenderSession.Create(diagram.Presentation, new RenderOptions(), diagram.Fonts);
        string text = TestSceneEnvironment.Text(session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]));

        Assert.Contains("Shown", text);
        Assert.DoesNotContain("Hidden", text);
    }

    private static string Order(TestDiagram diagram)
    {
        using var session = RenderSession.Create(diagram.Presentation, new RenderOptions(), diagram.Fonts);
        return Order(session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]));
    }

    // Without the shapes of the layout.
    private static string Order(ScenePage page)
    {
        return FrameScene.Order(page).Replace("BeginArtifact DrawList EndArtifact", string.Empty, StringComparison.Ordinal).TrimStart();
    }
}
