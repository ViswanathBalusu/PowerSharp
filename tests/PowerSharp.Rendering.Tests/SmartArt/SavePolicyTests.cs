// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>The drawing at save (T18.22.03, spec 18 section 6.9).</summary>
[TestClass]
[Requirement("FR-SMA-204")]
[Requirement("FR-SMA-206")]
[Requirement("FR-SMA-207")]
[Requirement("FR-SMA-208")]
[Requirement("FR-SMA-210")]
public sealed class SavePolicyTests
{
    private const string Drawing = "ppt/diagrams/drawing1.xml";
    private const string Data = "ppt/diagrams/data1.xml";

    [TestMethod]
    public void NewDiagram_IsSavedWithADrawing()
    {
        using var deck = new SmartArtTestDeck();

        SmartArtTestDeck.Saved saved = deck.Save();

        Assert.AreEqual(string.Empty, saved.Codes);
        Assert.AreEqual(SmartArtDrawingState.Fresh, deck.Diagram.DrawingState);
        AssertLinked(saved);
        using Presentation loaded = saved.Load();
        Assert.AreEqual(SmartArtDrawingState.Fresh, Frame(loaded).Diagram.DrawingState);
        Assert.AreEqual("Alpha", Frame(loaded).Diagram.Drawing!.Shapes[0].Node!.Text.GetPlainText());
    }

    [TestMethod]
    public void WithoutService_TheDrawingIsLeftOutAndCounted()
    {
        using var deck = new SmartArtTestDeck();
        _ = deck.Slide.Shapes.Shapes.AddSmartArt(deck.Slide.Shapes.Shapes[0].GetSlideBounds(), SmartArtLayout.BasicBlockList);

        SmartArtTestDeck.Saved saved = deck.Save(withService: false);

        Assert.AreEqual("PS1806", saved.Codes);
        Assert.IsTrue(saved.Diagnostics[0].Message.StartsWith("2 ", StringComparison.Ordinal), saved.Diagnostics[0].Message);
        Assert.IsFalse(saved.Parts.Any(static part => part.Contains("drawing", StringComparison.Ordinal)));
        Assert.IsEmpty(saved.Xml(Data).Descendants(SmartArtTestDeck.Dsp + "dataModelExt"));
        Assert.AreEqual(SmartArtDrawingState.Absent, deck.Diagram.DrawingState);
    }

    [TestMethod]
    public void UneditedDiagram_KeepsItsPartsWithoutALayout()
    {
        using var deck = new SmartArtTestDeck();
        SmartArtTestDeck.Saved first = deck.Save();
        using Presentation loaded = first.Load();
        var service = new SmartArtTestDeck.CountingService(deck.Service);

        SmartArtTestDeck.Saved second = SmartArtTestDeck.Save(loaded, service);

        Assert.AreEqual((0, string.Empty), (service.Calls, second.Codes));
        Assert.AreSequenceEqual(first.Bytes(Drawing), second.Bytes(Drawing));
        Assert.AreSequenceEqual(first.Bytes(Data), second.Bytes(Data));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EditedDiagram_IsLaidOutAgain(bool hadDrawing)
    {
        using var deck = new SmartArtTestDeck();
        using Presentation loaded = deck.Save(withService: hadDrawing).Load();
        SmartArtFrame frame = Frame(loaded);
        frame.Diagram.Nodes[0].Text.SetText("Changed");
        _ = frame.Diagram.AddNode("Delta");
        Assert.IsTrue(frame.Diagram.IsPresentationStale);

        SmartArtTestDeck.Saved saved = SmartArtTestDeck.Save(loaded, deck.Service);

        Assert.AreEqual(string.Empty, saved.Codes);
        Assert.HasCount(5, saved.Parts);
        AssertLinked(saved);
        XElement drawing = saved.Xml(Drawing);
        Assert.AreEqual("Changed Beta Gamma Delta", string.Join(' ', drawing.Descendants(SmartArtTestDeck.A + "t").Select(static text => text.Value)));

        // Every shape belongs to a presentation point of the data part.
        HashSet<string> points = [.. saved.Xml(Data).Descendants(SmartArtTestDeck.Dgm + "pt").Select(static point => point.Attribute("modelId")!.Value)];
        Assert.IsTrue(drawing.Descendants(SmartArtTestDeck.Dsp + "sp").All(shape => points.Contains(shape.Attribute("modelId")!.Value)));
    }

    [TestMethod]
    public void EditWithoutService_StillUpdatesThePresentationPoints()
    {
        using var deck = new SmartArtTestDeck();
        using Presentation loaded = deck.Save().Load();
        SmartArtNode added = Frame(loaded).Diagram.AddNode("Delta");

        SmartArtTestDeck.Saved saved = SmartArtTestDeck.Save(loaded, service: null);

        Assert.AreEqual("PS1806", saved.Codes);
        Assert.HasCount(4, saved.Parts);
        Assert.Contains(added.ModelId, saved.Xml(Data).Descendants(SmartArtTestDeck.Dgm + "prSet").Select(static set => set.Attribute("presAssocID")?.Value));
    }

    [TestMethod]
    public void ResizedFrame_IsLaidOutAgain()
    {
        using var deck = new SmartArtTestDeck();
        SmartArtTestDeck.Saved first = deck.Save();
        using Presentation loaded = first.Load();
        Frame(loaded).Transform = new DeclaredTransform(default(Point2D), new Size2D(Length.FromPoints(240), Length.FromPoints(160)), null, null, null);

        SmartArtTestDeck.Saved saved = SmartArtTestDeck.Save(loaded, deck.Service);

        Assert.AreEqual(string.Empty, saved.Codes);
        Assert.AreEqual(Width(first) / 2, Width(saved), 2);
    }

    [TestMethod]
    public void KeepStale_WritesTheOldDrawing()
    {
        using var deck = new SmartArtTestDeck();
        SmartArtTestDeck.Saved first = deck.Save();
        using Presentation loaded = first.Load();
        Frame(loaded).Diagram.Nodes[0].Text.SetText("Changed");

        SmartArtTestDeck.Saved saved = SmartArtTestDeck.Save(loaded, deck.Service, SmartArtSavePolicy.KeepStale);

        Assert.AreEqual(string.Empty, saved.Codes);
        Assert.AreSequenceEqual(first.Bytes(Drawing), saved.Bytes(Drawing));
        Assert.Contains("Changed", saved.Xml(Data).Descendants(SmartArtTestDeck.A + "t").Select(static text => text.Value));
        AssertLinked(saved);
        Assert.AreEqual(SmartArtDrawingState.Stale, Frame(loaded).Diagram.DrawingState);
    }

    [TestMethod]
    public void KeepStale_WithoutADrawing_CountsTheDiagram()
    {
        using var deck = new SmartArtTestDeck();

        Assert.AreEqual("PS1806", deck.Save(SmartArtSavePolicy.KeepStale).Codes);
        Assert.AreEqual(0, deck.Service.Calls);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Omit_LeavesOutEveryDrawing(bool isLoaded)
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        using Presentation? loaded = isLoaded ? deck.Save().Load() : null;

        SmartArtTestDeck.Saved saved = SmartArtTestDeck.Save(loaded ?? deck.Presentation, deck.Service, SmartArtSavePolicy.Omit);

        Assert.AreEqual("PS1806", saved.Codes);
        Assert.HasCount(4, saved.Parts);
        Assert.IsEmpty(saved.Xml(Data).Descendants(SmartArtTestDeck.Dsp + "dataModelExt"));
        Assert.AreEqual(SmartArtDrawingState.Fresh, Frame(loaded ?? deck.Presentation).Diagram.DrawingState);
    }

    [TestMethod]
    public void SecondSave_HasTheSameBytes()
    {
        using var deck = new SmartArtTestDeck();
        using Presentation loaded = deck.Save().Load();
        _ = Frame(loaded).Diagram.AddNode("Delta");

        byte[] first = SmartArtTestDeck.Save(loaded, deck.Service).Package;
        int calls = deck.Service.Calls;

        Assert.AreSequenceEqual(first, SmartArtTestDeck.Save(loaded, deck.Service).Package);
        Assert.AreEqual(calls, deck.Service.Calls);
    }

    [TestMethod]
    public void UndefinedPolicy_IsRefused()
    {
        Assert.AreEqual("SmartArtDrawing", Assert.ThrowsExactly<ArgumentException>(() => new PptxSaveOptions { SmartArtDrawing = (SmartArtSavePolicy)3 }.Validate()).ParamName);
    }

    private static SmartArtFrame Frame(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().First();
    }

    private static double Width(SmartArtTestDeck.Saved saved)
    {
        return double.Parse(saved.Xml(Drawing).Descendants(SmartArtTestDeck.A + "ext").First(static element => element.Attribute("cx") is not null).Attribute("cx")!.Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    // dataModelExt names the relationship of the slide to the drawing part.
    private static void AssertLinked(SmartArtTestDeck.Saved saved)
    {
        string id = saved.Xml(Data).Descendants(SmartArtTestDeck.Dsp + "dataModelExt").Single().Attribute("relId")!.Value;
        XElement relationship = saved.Xml("ppt/slides/_rels/slide1.xml.rels").Elements().Single(relationship => relationship.Attribute("Id")!.Value == id);
        Assert.AreEqual("../diagrams/drawing1.xml", relationship.Attribute("Target")!.Value);
    }
}
