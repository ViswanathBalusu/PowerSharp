// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

// PSA1811 where a layout is needed and there is no service, or the diagram has no definition to lay out.
internal static class SmartArtLayoutNeed
{
    public static void Check(ValidationContext context, SmartArtFrame frame, string target)
    {
        if (context.Layout.SmartArt is null)
        {
            SmartArtErrors.Report(context, SmartArtErrors.NoLayoutService, "/target", "Set ApplyOptions.Layout to RenderingLayoutServices.Default.", target);
        }
        else if (frame.Diagram.Definitions?.Layout is null)
        {
            SmartArtErrors.Report(context, SmartArtErrors.NoLayoutService, "/target", "The diagram has no layout definition to evaluate.", target);
        }
    }
}

internal static class ConvertSmartArtToShapesOperations
{
    public static void Validate(ConvertSmartArtToShapesOperation operation, ValidationContext context)
    {
        // A drawing that is up to date needs no layout.
        if (SmartArtTargets.TryFrame(context, operation.Target, out SmartArtFrame? frame) && frame.Diagram.DrawingState != SmartArtDrawingState.Fresh)
        {
            SmartArtLayoutNeed.Check(context, frame, operation.Target);
        }
    }

    public static void Apply(ConvertSmartArtToShapesOperation operation, ApplyContext context)
    {
        SmartArtFrame frame = context.ResolveReference<SmartArtFrame>(operation.Target);
        var reference = ElementRef.Of(frame);
        List<(ElementRef Reference, bool Hidden)> nodes = SmartArtChangeReporter.Nodes(frame);
        context.ReportChanged(reference);
        GroupShape group = frame.ConvertToShapes(context.Layout.SmartArt);
        foreach ((ElementRef node, _) in nodes)
        {
            context.ReportDeleted(node);
        }

        foreach (Shape shape in group.Shapes)
        {
            context.ReportCreated(ElementRef.Of(shape));
        }
    }
}

internal static class RefreshSmartArtDrawingOperations
{
    private const string Deck = "deck";

    public static void Validate(RefreshSmartArtDrawingOperation operation, ValidationContext context)
    {
        if (operation.Target == Deck)
        {
            foreach (SmartArtFrame each in Frames(context.Presentation))
            {
                SmartArtLayoutNeed.Check(context, each, operation.Target);
            }
        }
        else if (SmartArtTargets.TryFrame(context, operation.Target, out SmartArtFrame? frame))
        {
            SmartArtLayoutNeed.Check(context, frame, operation.Target);
        }
    }

    public static void Apply(RefreshSmartArtDrawingOperation operation, ApplyContext context)
    {
        IEnumerable<SmartArtFrame> frames = operation.Target == Deck
            ? Frames(context.Presentation)
            : [context.ResolveReference<SmartArtFrame>(operation.Target)];
        foreach (SmartArtFrame frame in frames)
        {
            context.ReportChanged(ElementRef.Of(frame));
            frame.Diagram.RefreshDrawing(context.Layout.SmartArt!);
        }
    }

    private static List<SmartArtFrame> Frames(Presentation presentation)
    {
        return [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<SmartArtFrame>()];
    }
}
