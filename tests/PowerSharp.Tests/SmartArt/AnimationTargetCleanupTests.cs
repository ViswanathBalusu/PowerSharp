// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>What animates an element of a diagram goes with the element (T18.22.06).</summary>
[TestClass]
public sealed class AnimationTargetCleanupTests
{
    [TestMethod]
    [Requirement("FR-SMA-245")]
    public void DeletedNode_TakesItsAnimationsAlong()
    {
        using var deck = new Deck();
        SmartArtNode[] nodes = [.. deck.Diagram.Nodes];
        string presentationId = deck.Diagram.Data.GetPresentationPoints(nodes[1].ModelId)[0].ModelId;
        _ = deck.Animate(nodes[0].ModelId);
        _ = deck.Animate(nodes[1].ModelId);
        _ = deck.Animate(presentationId);
        SetBehavior whole = deck.Animate(null);

        nodes[1].Remove();

        Assert.AreSequenceEqual([nodes[0].ModelId.ToUpperInvariant(), string.Empty], deck.Targets);
        Assert.IsNotNull(whole.Parent);
        Assert.AreEqual("PS1814", deck.Codes);

        // The effect around it went along, the build of the others stays.
        Assert.HasCount(2, deck.Slide.Timing!.Root.Children);
        Assert.HasCount(1, deck.Slide.Timing.Builds);
    }

    [TestMethod]
    [Requirement("FR-SMA-245")]
    public void DeletedNodeWithoutAnimation_ChangesNoTiming()
    {
        using var deck = new Deck();
        SmartArtNode[] nodes = [.. deck.Diagram.Nodes];
        _ = deck.Animate(nodes[0].ModelId);

        nodes[1].Remove();

        Assert.HasCount(1, deck.Targets);
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    [Requirement("FR-SMA-245")]
    public void LastAnimation_TakesTheBuildAndTheTreeAlong()
    {
        using var deck = new Deck();
        SmartArtNode node = deck.Diagram.Nodes[2];
        _ = deck.Animate(node.ModelId);

        node.Remove();

        Assert.IsFalse(deck.Slide.Timing!.HasRoot);
        Assert.IsEmpty(deck.Slide.Timing.Builds);
        using var output = new MemoryStream();
        deck.Presentation.Save(output, DocumentFormat.Pptx);
        using var loaded = Presentation.Load(new MemoryStream(output.ToArray()));
        Assert.IsTrue(loaded.Slides[0].Timing is null or { HasRoot: false });
    }

    [TestMethod]
    [Requirement("FR-SMA-245")]
    public void ConditionOnARemovedEffect_Goes()
    {
        using var deck = new Deck();
        SetBehavior gone = deck.Animate(deck.Diagram.Nodes[0].ModelId);
        SetBehavior after = deck.Animate(deck.Diagram.Nodes[1].ModelId);
        after.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnEnd, null, new TimeNodeReference(gone.Timing.Id)));
        after.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin, null, new TimeNodeReference(after.Timing.Id)));

        deck.Diagram.Nodes[0].Remove();

        Assert.AreEqual(new TimeNodeReference(after.Timing.Id), after.Timing.StartConditions.Single().Target);
    }

    [TestMethod]
    [Requirement("FR-SMA-225")]
    public void Conversion_KeepsTheAnimationOfTheFrame()
    {
        using var deck = new Deck();
        _ = deck.Animate(deck.Diagram.Nodes[0].ModelId);
        _ = deck.Animate("{00000000-0000-4000-8000-000000000000}", DiagramBuildStep.Background);
        SetBehavior whole = deck.Animate(null);
        uint id = deck.Frame.Id;
        deck.Diagram.LoadDrawing(new SmartArtDrawing([]));
        deck.Diagram.LoadLater(static () => new SmartArtDrawing([]));

        GroupShape group = deck.Frame.ConvertToShapes();

        Assert.AreEqual(id, group.Id);
        Assert.AreEqual(new ShapeTarget(id), whole.Target);
        Assert.HasCount(1, deck.Targets);
        Assert.IsEmpty(deck.Slide.Timing!.Builds);
        Assert.AreEqual("PS1814", deck.Codes);
    }

    private sealed class Deck : IDisposable
    {
        private readonly CollectingDiagnosticsSink _sink = new();
        private readonly uint _group = 7;

        public Deck()
        {
            Presentation = Presentation.Create(new CreateOptions { Diagnostics = new DiagnosticsOptions { Sink = _sink } });
            Slide = Presentation.Slides.Add(Presentation.Layouts[0]);
            Frame = Slide.Shapes.Shapes.AddSmartArt(
                new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(400), Length.FromPoints(200)),
                SmartArtLayout.BasicProcess,
                new SmartArtCreateOptions { Nodes = [new("A"), new("B"), new("C")] });
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public SmartArtFrame Frame { get; }

        public SmartArtDiagram Diagram => Frame.Diagram;

        public string Codes => string.Join(' ', _sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()));

        // The model IDs that behaviors target, or an empty text for the whole frame.
        public string[] Targets => [.. Slide.Timing!.Root.Children.Cast<ParallelTimeNode>().SelectMany(static effect => effect.Children).Cast<SetBehavior>()
            .Select(static behavior => ((ShapeTarget)behavior.Target!).Sub is DiagramElementSubTarget element ? element.ModelId.ToString("B").ToUpperInvariant() : string.Empty)];

        public SetBehavior Animate(string? modelId, DiagramBuildStep? step = null)
        {
            SlideTiming timing = Slide.GetOrCreateTiming();
            var effect = new ParallelTimeNode();
            effect.Timing.GroupId = _group;
            timing.Root.Children.Add(effect);
            if (timing.Builds.Count == 0)
            {
                timing.Builds.Add(new GraphicBuild(Frame.Id, _group) { Diagram = new DiagramBuildProperties(DiagramBuildKind.One) });
            }

            return effect.Timing.Behaviors.AddSet(new ShapeTarget(Frame.Id, modelId is null ? null : new DiagramElementSubTarget(Guid.Parse(modelId), step)));
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }
}
