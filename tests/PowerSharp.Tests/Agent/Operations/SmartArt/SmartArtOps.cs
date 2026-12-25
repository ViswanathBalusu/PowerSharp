// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary>The deck and the helpers that the tests of the SmartArt operations share.</summary>
internal static class SmartArtOps
{
    public static OperationTestKit Kit { get; } = new(new OperationEngine(OperationRegistry.Core));

    /// <summary>One slide with a diagram of two top nodes, the first with a child.</summary>
    public static Presentation Deck(SmartArtLayout layout = SmartArtLayout.BasicBlockList)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));
        _ = slide.Shapes.Shapes.AddSmartArt(bounds, layout, new SmartArtCreateOptions { Nodes = [new("Plan", [new("Scope")]), new("Build")] });
        return presentation;
    }

    public static SmartArtFrame Frame(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Last();
    }

    public static string FrameRef(Presentation presentation)
    {
        return ElementRef.Of(Frame(presentation)).ToString();
    }

    public static string SlideRef(Presentation presentation)
    {
        return ElementRef.Of(presentation.Slides[0]).ToString();
    }

    public static string NodeRef(Presentation presentation, string text)
    {
        return ElementRef.Of(Node(presentation, text)).ToString();
    }

    public static SmartArtNode Node(Presentation presentation, string text)
    {
        return Frame(presentation).Diagram.GetAllNodes().Single(node => SmartArtTextScope.TextOf(node) == text);
    }

    /// <summary>The nodes in pre-order, each with its level as dashes.</summary>
    public static string Tree(Presentation presentation)
    {
        return string.Join(',', Frame(presentation).Diagram.GetAllNodes().Select(static node => new string('-', node.Level - 1) + SmartArtTextScope.TextOf(node)));
    }

    public static AddSmartArtOperation Add(Presentation presentation)
    {
        var bounds = new BoundsJson { X = LengthJson.FromEmu(0), Y = LengthJson.FromEmu(0), Width = LengthJson.FromEmu(6096000), Height = LengthJson.FromEmu(4064000) };
        return new AddSmartArtOperation { Target = SlideRef(presentation), Bounds = bounds };
    }

    public static ApplyResult Applied(Presentation presentation, DeckOperation operation)
    {
        ApplyResult result = presentation.Apply([operation], ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        return result;
    }

    /// <summary>Applies an operation that fails with one error, which it returns.</summary>
    public static OpError Error(Presentation presentation, DeckOperation operation)
    {
        long version = presentation.Version;
        ApplyResult result = presentation.Apply([operation], ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.HasCount(1, result.Errors, string.Join("; ", result.Errors));
        Assert.AreEqual(version, presentation.Version);
        return result.Errors[0];
    }

    public static string Snapshot(Presentation presentation)
    {
        return Convert.ToBase64String(ObjectDecks.Save(presentation));
    }
}
