// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.SmartArt;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary>Automatic layouts, outlines and the text conversions as operations (T18.31.08, spec 18 section 12.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-268")]
public sealed class EnhancementOperationTests
{
    [TestMethod]
    public void AddSmartArt_WithAutoAndAnOutline_ReportsTheChoice()
    {
        using Presentation presentation = SmartArtOps.Deck();

        ApplyResult result = SmartArtOps.Applied(presentation, SmartArtOps.Add(presentation) with { Layout = "auto", Outline = "- Plan\n  - Scope\n- Build" });

        Assert.AreEqual("Plan,-Scope,Build", SmartArtOps.Tree(presentation));
        string data = result.Operations[0].Data!.Value.GetRawText();
        Assert.Contains("\"layout\":\"" + SmartArtOps.Frame(presentation).Diagram.Layout + "\"", data);
        Assert.AreEqual(2, result.Operations[0].Data!.Value.GetProperty("alternatives").GetArrayLength());
    }

    [TestMethod]
    public void Outline_ErrorsAreReported_AndNothingChanges()
    {
        using Presentation presentation = SmartArtOps.Deck();

        OpError bad = SmartArtOps.Error(presentation, SmartArtOps.Add(presentation) with { Outline = "A\n    B\n  C" });
        Assert.AreEqual(("PSA1816", "/ops/0/outline"), (bad.Code, bad.JsonPointer));
        Assert.Contains("Line 3", bad.Message);
        OpError both = SmartArtOps.Error(presentation, SmartArtOps.Add(presentation) with { Outline = "A", Nodes = [new() { Text = "B" }] });
        Assert.AreEqual("PSA3805", both.Code);
        OpError neither = SmartArtOps.Error(presentation, new SetSmartArtNodesOperation { Target = SmartArtOps.FrameRef(presentation) });
        Assert.AreEqual("PSA3805", neither.Code);
    }

    [TestMethod]
    public void SetNodesFromAnOutline_AndSetLayoutAuto()
    {
        using Presentation presentation = SmartArtOps.Deck();

        _ = SmartArtOps.Applied(presentation, new SetSmartArtNodesOperation { Target = SmartArtOps.FrameRef(presentation), Outline = "One\nTwo\nThree" });
        ApplyResult result = SmartArtOps.Applied(presentation, new SetSmartArtLayoutOperation { Target = SmartArtOps.FrameRef(presentation), Layout = "auto" });

        Assert.AreEqual("One,Two,Three", SmartArtOps.Tree(presentation));
        Assert.AreEqual(SmartArtOps.Frame(presentation).Diagram.Layout.ToString(), result.Operations[0].Data!.Value.GetProperty("layout").GetString());
    }

    [TestMethod]
    public void ConvertTextToSmartArt_AndBack_KeepsTheShapeId()
    {
        using Presentation presentation = SmartArtOps.Deck();
        AutoShape shape = TextToSmartArtTests.Box(presentation, ("Plan", 0), ("Build", 0));
        uint id = shape.Id;

        ApplyResult there = SmartArtOps.Applied(presentation, new ConvertTextToSmartArtOperation { Target = ElementRef.Of(shape).ToString() });
        SmartArtFrame frame = SmartArtOps.Frame(presentation);
        Assert.AreEqual(id, frame.Id);
        Assert.HasCount(2, there.Operations[0].Created);

        ApplyResult back = SmartArtOps.Applied(presentation, new ConvertSmartArtToTextOperation { Target = SmartArtOps.FrameRef(presentation) });
        Assert.AreEqual(id, presentation.Slides[0].Shapes.Shapes.Single(static other => other is AutoShape { IsTextBox: true }).Id);
        Assert.HasCount(2, back.Operations[0].Deleted);
    }

    [TestMethod]
    public void Conversions_ReportTheirErrors()
    {
        using Presentation presentation = SmartArtOps.Deck();
        string empty = ElementRef.Of(TextToSmartArtTests.Box(presentation, ("", 0))).ToString();

        Assert.AreEqual("PSA1817", SmartArtOps.Error(presentation, new ConvertTextToSmartArtOperation { Target = empty }).Code);
        Assert.AreEqual("PSA3804", SmartArtOps.Error(presentation, new ConvertTextToSmartArtOperation { Target = SmartArtOps.FrameRef(presentation) }).Code);
        string text = ElementRef.Of(TextToSmartArtTests.Box(presentation, ("Plan", 0))).ToString();
        Assert.AreEqual("PSA1803", SmartArtOps.Error(presentation, new ConvertTextToSmartArtOperation { Target = text, Layout = "NoSuchLayout" }).Code);
        Assert.AreEqual("PSA1801", SmartArtOps.Error(presentation, new ConvertSmartArtToTextOperation { Target = empty }).Code);
    }

    [TestMethod]
    public void DryRunAndFailingBatch_LeaveTheDeckAsItWas()
    {
        using Presentation presentation = SmartArtOps.Deck();
        string shape = ElementRef.Of(TextToSmartArtTests.Box(presentation, ("Plan", 0))).ToString();
        string before = SmartArtOps.Snapshot(presentation);
        DeckOperation[] convert = [new ConvertTextToSmartArtOperation { Target = shape }, new ConvertSmartArtToTextOperation { Target = SmartArtOps.FrameRef(presentation) }];

        ApplyResult dry = presentation.Apply(convert, ApplyOptions.Default with { DryRun = true });
        ApplyResult failed = presentation.Apply([.. convert, new ConvertSmartArtToTextOperation { Target = SmartArtOps.SlideRef(presentation) }], ApplyOptions.Default);

        Assert.AreNotEqual(ApplyStatus.Rejected, dry.Status, string.Join("; ", dry.Errors));
        Assert.AreEqual(ApplyStatus.Rejected, failed.Status);
        Assert.AreEqual(before, SmartArtOps.Snapshot(presentation));
    }
}
