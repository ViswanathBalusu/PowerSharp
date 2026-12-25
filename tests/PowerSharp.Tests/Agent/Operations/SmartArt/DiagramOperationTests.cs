// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.SmartArt;
using static PowerSharp.Tests.Agent.Operations.SmartArt.SmartArtOps;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary>The operations on a whole diagram (T18.25.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-313")]
[Requirement("FR-SMA-320")]
public sealed class DiagramOperationTests
{
    [TestMethod]
    public void DiagramOperations_ChangeStyleLayoutAndDirection()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);

        _ = Applied(presentation, new SetSmartArtStyleOperation { Target = frame, ColorStyle = "DarkFill", QuickStyle = "WhiteOutline" });
        _ = Applied(presentation, new SetSmartArtLayoutOperation { Target = frame, Layout = "BasicProcess" });
        _ = Applied(presentation, new SetSmartArtReversedOperation { Target = frame, Reversed = true });

        SmartArtDiagram diagram = Frame(presentation).Diagram;
        Assert.AreEqual((SmartArtColorStyle.DarkFill, SmartArtQuickStyle.WhiteOutline), (diagram.ColorStyle!.Value, diagram.QuickStyle!.Value));
        Assert.AreEqual(SmartArtLayout.BasicProcess, diagram.Layout);
        Assert.IsTrue(diagram.IsReversed);
        Assert.AreEqual("Plan,-Scope,Build", Tree(presentation));
        Assert.AreEqual("PSA3805", Error(presentation, new SetSmartArtStyleOperation { Target = frame }).Code);
    }

    [TestMethod]
    public void ANodeThatTheLayoutDoesNotShow_IsWarned()
    {
        using var deck = new LayoutKit.Deck("A B", LayoutKit.Node("root", LayoutKit.Each(LayoutKit.On("ch", "node", count: "2"), LayoutKit.Shown("item", LayoutKit.On("self", "node")))));

        ApplyResult result = Applied(deck.Presentation, new AddSmartArtNodeOperation { Target = FrameRef(deck.Presentation), Text = "C" });

        Assert.IsTrue(deck.Diagram.GetAllNodes().Any(static node => node.IsHidden));
        Assert.AreEqual("PSA1818", result.Operations[0].Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void SetSmartArtBackground_SetsWhatIsGivenAndKeepsTheRest()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);

        _ = Applied(presentation, new SetSmartArtBackgroundOperation { Target = frame, Fill = Fill("\"accent2\""), Line = Line("""{ "width": "3pt", "fill": "accent1" }""") });
        _ = Applied(presentation, new SetSmartArtBackgroundOperation { Target = frame, Effects = Effects("""{ "glow": { "radius": "5pt", "color": "accent3" } }""") });

        SmartArtBackground background = Frame(presentation).Diagram.Background;
        Assert.IsInstanceOfType<SolidFill>(background.Fill);
        Assert.AreEqual(38100L, background.Line!.Width!.Value.Emu);
        Assert.IsInstanceOfType<EffectList>(background.Effects);
        using var reopened = Presentation.Load(new MemoryStream(ObjectDecks.Save(presentation)));
        Assert.IsInstanceOfType<SolidFill>(Frame(reopened).Diagram.Background.Fill);
        _ = Applied(presentation, new SetSmartArtBackgroundOperation { Target = frame, Fill = Fill("\"inherit\"") });
        Assert.IsNull(background.Fill);
        Assert.IsNotNull(background.Line);
    }

    [TestMethod]
    public void SetSmartArtBackground_RefusesWrongPayloadsAndRollsBack()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);
        string before = Snapshot(presentation);

        Assert.AreEqual("PSA3805", Error(presentation, new SetSmartArtBackgroundOperation { Target = frame }).Code);
        Assert.AreEqual("PSA1801", Error(presentation, new SetSmartArtBackgroundOperation { Target = SlideRef(presentation), Fill = Fill("\"accent2\"") }).Code);
        Assert.AreEqual("/ops/0/fill", Error(presentation, new SetSmartArtBackgroundOperation { Target = frame, Fill = Fill("\"group\"") }).JsonPointer);
        ApplyResult dry = presentation.Apply([new SetSmartArtBackgroundOperation { Target = frame, Fill = Fill("\"accent2\"") }], ApplyOptions.Default with { DryRun = true });

        Assert.AreEqual(ApplyStatus.Applied, dry.Status, string.Join("; ", dry.Errors));
        Assert.AreEqual(before, Snapshot(presentation));
    }

    private static FillSpecJson Fill(string json)
    {
        return new FillSpecJson(JsonElement.Parse(json));
    }

    private static LineSpecJson Line(string json)
    {
        return new LineSpecJson(JsonElement.Parse(json));
    }

    private static EffectsSpecJson Effects(string json)
    {
        return new EffectsSpecJson(JsonElement.Parse(json));
    }
}
