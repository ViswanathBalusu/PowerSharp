// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Themes;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt.Editing;

/// <summary>What an edit of a diagram does to the version, the drawing and the history (T18.09.07, spec 18 section 6.9).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-006")]
[Requirement("FR-SMA-050")]
[Requirement("FR-SMA-053")]
public sealed class ChangeTrackingTests
{
    private static readonly Dictionary<string, Action<SmartArtDiagram>> s_edits = new(StringComparer.Ordinal)
    {
        ["add"] = static diagram => diagram.AddNode("new"),
        ["insert"] = static diagram => diagram.Nodes[0].InsertChild(0, "new"),
        ["remove"] = static diagram => diagram.Nodes[0].Remove(),
        ["remove one"] = static diagram => diagram.Nodes[0].Remove(NodeRemoval.PromoteChildren),
        ["move"] = static diagram => diagram.Nodes[1].MoveTo(diagram.Nodes[0], 0),
        ["move up"] = static diagram => diagram.Nodes[1].MoveUp(),
        ["promote"] = static diagram => diagram.Nodes[0].Children[0].Promote(),
        ["demote"] = static diagram => diagram.Nodes[1].Demote(),
        ["assistant"] = static diagram => diagram.Nodes[0].SetAssistant(true),
        ["text"] = static diagram => diagram.Nodes[0].SetText("a\nb"),
        ["text body"] = static diagram => diagram.Nodes[0].Text.SetText("other"),
        ["font size"] = static diagram => diagram.Nodes[1].Text.Paragraphs[0].EndProperties.Size = Length.FromPoints(12),
        ["picture"] = static diagram => diagram.Nodes[0].SetPicture(diagram.Presentation!.Images[0]),
        ["nodes"] = static diagram => diagram.SetNodes([new SmartArtNodeSpec("x", [new SmartArtNodeSpec(null, Key: diagram.Nodes[0].Key)])]),
        ["reversal"] = static diagram => diagram.SetReversed(true),
        ["background"] = static diagram => diagram.Background.Fill = Fill.None,
    };

    public static IEnumerable<object[]> Edits => s_edits.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Edits))]
    public void AnEdit_IsOneChange_MakesTheDrawingStale_AndIsUndone(string name)
    {
        using Deck deck = Load();
        SmartArtDiagram diagram = deck.Diagram;
        string xml = EditingDeck.Xml(diagram);
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            // Beginning can move the version on; what counts is the step of the edit.
            long before = deck.Presentation.Version;

            s_edits[name](diagram);

            Assert.AreEqual(before + 1, deck.Presentation.Version);
            Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
            Assert.AreEqual(name != "background", diagram.IsPresentationStale);
            Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
            transaction.Rollback();
        }

        Assert.AreEqual((xml, SmartArtDrawingState.Fresh, false), (EditingDeck.Xml(diagram), diagram.DrawingState, diagram.IsPresentationStale));
    }

    [TestMethod]
    public void OnlyTheSizeOfTheFrame_MattersToTheDrawing()
    {
        using Deck deck = Load();
        SmartArtFrame frame = SmartArtDeck.FrameOf(deck.Presentation);
        DeclaredTransform old = frame.Transform!;

        frame.Name = "renamed";
        frame.AltText = "other";
        frame.Transform = new DeclaredTransform(new Point2D(new Length(5), new Length(6)), null, null, null, null);
        Assert.AreEqual(SmartArtDrawingState.Fresh, frame.Diagram.DrawingState);

        frame.Transform = new DeclaredTransform(null, new Size2D(old.Extent!.Value.Width, old.Extent.Value.Height + new Length(1)), null, null, null);
        Assert.AreEqual(SmartArtDrawingState.Stale, frame.Diagram.DrawingState);
        Assert.IsFalse(frame.Diagram.IsPresentationStale);
    }

    [TestMethod]
    public void ThemeFonts_MakeTheDrawingStale()
    {
        using (Deck deck = Load())
        {
            Theme theme = deck.Presentation.Masters[0].Theme;
            theme.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, 3);
            deck.Presentation.Masters[0].Theme = theme.Clone();
            Assert.AreEqual(SmartArtDrawingState.Fresh, deck.Diagram.DrawingState, "Colors and equal fonts do not count.");

            deck.Presentation.Masters[0].Theme.Fonts.Minor.Latin = new ThemeFont("Another");
            Assert.AreEqual(SmartArtDrawingState.Stale, deck.Diagram.DrawingState);
        }

        using (Deck deck = Load())
        {
            Theme other = deck.Presentation.Masters[0].Theme.Clone();
            other.Fonts.Major.Latin = new ThemeFont("Another");
            deck.Presentation.ApplyTheme(other);
            Assert.AreEqual(SmartArtDrawingState.Stale, deck.Diagram.DrawingState);
        }

        using (Deck deck = Load())
        {
            // The slide has fonts of its own then, so that those of the master do not matter any more.
            deck.Presentation.Slides[0].ThemeOverride = new ThemeOverride { Fonts = deck.Presentation.Masters[0].Theme.Fonts.Clone() };
            Assert.AreEqual(SmartArtDrawingState.Stale, deck.Diagram.DrawingState);
            deck.Diagram.Load(null);
            deck.Diagram.Load(new SmartArtDrawing([]));
            deck.Presentation.Masters[0].Theme.Fonts.Minor.Latin = new ThemeFont("Another");
            Assert.AreEqual(SmartArtDrawingState.Fresh, deck.Diagram.DrawingState);
        }
    }

    [TestMethod]
    public void AnUntouchedNode_KeepsItsPointsAndOverrides()
    {
        using Deck deck = Load();
        SmartArtPoint item = deck.Data.Points.Single(static point => point.PropertySet is { PresentationName: "item", PresentationAssociationId: "D" });
        item.PropertySet!.CustomPlacement = new PointCustomPlacement { ScaleX = 50_000 };

        deck.Diagram.Nodes[0].SetText("edited");
        _ = deck.Diagram.AddNode("new");
        Assert.IsTrue(deck.Diagram.RebuildPresentation());

        Assert.AreEqual("0 A Ap As B Bp Bs D Dp Ds", string.Join(' ', deck.Data.Points.Take(10).Select(static point => point.ModelId)));
        Assert.AreEqual(50_000, deck.Data.FindPoint(item.ModelId)!.PropertySet!.CustomPlacement!.ScaleX);
    }

    // A diagram with a current drawing and current presentation points.
    private static Deck Load()
    {
        var deck = new Deck("A{B} D", Node(
            "root",
            Each(On("ch", "node"), Shown("item", On("desOrSelf", "node")), Node("image", new ShapeElement { Type = "rect", PicturePlaceholder = true }, Of()))));
        _ = deck.Presentation.Images.Add(SmartArtDeck.Png(9));
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
        Assert.AreEqual((SmartArtDrawingState.Fresh, false), (deck.Diagram.DrawingState, deck.Diagram.IsPresentationStale));
        return deck;
    }
}
