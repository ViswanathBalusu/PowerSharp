// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>SmartArt frames draw the shapes of their drawing (T18.23.01).</summary>
[TestClass]
public sealed class SmartArtSceneTests
{
    [TestMethod]
    [Requirement("RR-SMA-001")]
    [Requirement("RR-SMA-004")]
    [Requirement("RR-SMA-006")]
    [DataRow(SmartArtLayout.VerticalBulletList, "list")]
    [DataRow(SmartArtLayout.OrganizationChart, "organizationChart")]
    public void Diagram_HasTheGoldenPage(SmartArtLayout layout, string name)
    {
        using var deck = new SmartArtTestDeck(layout, new SmartArtCreateOptions { Nodes = [new("Alpha", [new("Beta"), new("Gamma")])] });

        TestSceneEnvironment.AssertSnapshot(deck.Build(), name);
        deck.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("RR-SMA-001")]
    public void Cycle_HasTheGoldenPage()
    {
        using var diagram = new TestDiagram(
            """
            <layoutNode name="cycle"><alg type="cycle"/><constrLst><constr type="w" for="ch" forName="box" val="30"/><constr type="h" for="ch" forName="box" val="15"/><constr type="primFontSz" for="ch" forName="box" val="12"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="box"><alg type="tx"/><shape type="ellipse"/><presOf axis="self"/></layoutNode></forEach></layoutNode>
            """,
            TestDiagram.Nodes(4));
        using var session = RenderSession.Create(diagram.Presentation, new RenderOptions(), diagram.Fonts);

        TestSceneEnvironment.AssertSnapshot(session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]), "cycle");
    }

    [TestMethod]
    [Requirement("RR-SMA-002")]
    public void FreshDrawing_IsDrawnWithoutTheEngine()
    {
        using var deck = new SmartArtTestDeck();
        string laidOut = TestSceneEnvironment.Text(deck.Build());
        deck.Diagram.RefreshDrawing(deck.Service);
        int calls = deck.Service.Calls;

        string cached = TestSceneEnvironment.Text(deck.Build());

        Assert.AreEqual(calls, deck.Service.Calls);
        Assert.AreEqual(laidOut, cached);
    }

    [TestMethod]
    [Requirement("RR-SMA-001")]
    public void DrawingChangesNothingInTheModel()
    {
        using var deck = new SmartArtTestDeck();
        _ = deck.Diagram.AddNode("Delta");
        long version = deck.Presentation.Version;

        _ = deck.Build();

        Assert.AreEqual((version, SmartArtDrawingState.Absent, null), (deck.Presentation.Version, deck.Diagram.DrawingState, deck.Diagram.Drawing));
    }

    [TestMethod]
    [Requirement("RR-SMA-001")]
    [Requirement("RR-SMA-011")]
    [Requirement("RR-SMA-017")]
    public void Shapes_AreInOneElementAtThePlaceOfTheFrame_WithoutAClip()
    {
        using var deck = new SmartArtTestDeck();
        ScenePage page = deck.Build();

        Command[] commands = page.DisplayList.Commands.ToArray();
        Opcode[] opcodes = [.. commands.Select(static command => command.Opcode)];
        Assert.AreEqual(1, opcodes.Count(static opcode => opcode == Opcode.BeginElement));
        Assert.IsGreaterThan(Array.IndexOf(opcodes, Opcode.BeginElement), Array.IndexOf(opcodes, Opcode.DrawGlyphRun));
        Assert.IsLessThan(Array.LastIndexOf(opcodes, Opcode.EndElement), Array.LastIndexOf(opcodes, Opcode.DrawGlyphRun));
        Assert.DoesNotContain(Opcode.PushClip, opcodes);

        // The first shape of the drawing is at (5358, 1551583) EMU in the frame, which is at (100, 100) pt.
        RectangleF first = page.Metrics.Find(ElementRef.Of(deck.Diagram.Nodes[0].Point))!.GeometryBounds;
        Assert.AreEqual(100 + (5358 / 12700f), first.X, 0.01);
        Assert.AreEqual(100 + (1551583 / 12700f), first.Y, 0.01);
    }

    [TestMethod]
    [Requirement("RR-SMA-005")]
    public void Text_IsInItsOwnRectangleAndTurned()
    {
        using var deck = new SmartArtTestDeck();
        SmartArtDrawingShape drawn = deck.Draw().Shapes[0];
        var box = new DeclaredTransform(TestSceneEnvironment.Box(300, 200, 100, 50).Location, new Size2D(Length.FromPoints(100), Length.FromPoints(50)), Angle.FromDegrees(90), null, null);
        deck.Diagram.LoadLater(() => new SmartArtDrawing([new SmartArtDrawingShape(drawn.ModelId, string.Empty, drawn.Properties.Copy(), drawn.Style!.Copy(), drawn.Text!.Clone(), box)]));

        ScenePage page = deck.Build();

        // The center of the text is that of its rectangle: (350, 225) pt in the frame.
        Assert.AreEqual(0, deck.Service.Calls - 1);
        RectangleF node = page.Metrics.Find(ElementRef.Of(deck.Diagram.Nodes[0].Point))!.GeometryBounds;
        Assert.AreEqual(100 + 350 + 25, node.Right, 0.1);
        Assert.AreEqual(100 + 225 + 50, node.Bottom, 0.1);
    }

    [TestMethod]
    [Requirement("RR-SMA-006")]
    public void Colors_FollowTheThemeOfTheSlide()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        string before = TestSceneEnvironment.Text(deck.Build());
        deck.Presentation.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(255, 0, 0);

        string after = TestSceneEnvironment.Text(deck.Build());

        Assert.AreNotEqual(before, after);
        Assert.AreEqual(1, deck.Service.Calls);
    }

    [TestMethod]
    [Requirement("RR-SMA-002")]
    [Requirement("RR-SMA-006")]
    public void TextColor_IsThatOfTheColorsDefinition()
    {
        // The drawings of PowerPoint have the font color of the quick style; what it paints is the color of the colors definition.
        using var deck = new SmartArtTestDeck();
        deck.Diagram.SetColorStyle(SmartArtColorStyle.Dark1Outline);
        string expected = TestSceneEnvironment.Text(deck.Build());
        SmartArtDrawing drawing = deck.Draw();
        foreach (SmartArtDrawingShape shape in drawing.Shapes.Where(static shape => shape.Style is not null))
        {
            shape.Style!.Font = new Themes.FontReference(shape.Style.Font.Collection, ColorSpec.FromScheme(SchemeColor.Light1));
        }

        deck.Diagram.LoadLater(() => drawing);

        Assert.AreEqual(expected, TestSceneEnvironment.Text(deck.Build()));
    }

    [TestMethod]
    [Timeout(60_000)]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("RR-SMA-002")]
    [DataRow("smartart:row")]
    [DataRow("smartart:position")]
    [DataRow("smartart:pictures")]
    public void CorpusDiagrams_DrawTheirDrawings(string tag)
    {
        CorpusFile[] files = [.. Corpus.Query("format:pptx and " + tag).Where(static file => file.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no deck tagged " + tag + " (not added to the manifests, or corpus fetch has not run).");
        }

        using var deck = new SmartArtTestDeck();
        foreach (CorpusFile file in files)
        {
            using var presentation = Presentation.Load(new MemoryStream(file.ReadAllBytes(), writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
            SceneComponents components = SceneComponents.Default with { SmartArt = new SmartArtSceneBuilder(_ => deck.Service) };
            using var session = RenderSession.Create(presentation, new RenderOptions(), new TestSceneEnvironment().Fonts, builder: new SceneBuilder(components));
            foreach (PageRef page in session.GetPages(PageSelection.AllSlides))
            {
                _ = session.BuildPage(page);
            }
        }

        Assert.AreEqual(0, deck.Service.Calls);
    }
}
