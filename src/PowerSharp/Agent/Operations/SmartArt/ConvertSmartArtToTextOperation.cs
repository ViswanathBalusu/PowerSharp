// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class ConvertSmartArtToTextOperations
{
    public static void Validate(ConvertSmartArtToTextOperation operation, ValidationContext context)
    {
        _ = SmartArtTargets.TryFrame(context, operation.Target, out _);
    }

    public static void Apply(ConvertSmartArtToTextOperation operation, ApplyContext context)
    {
        SmartArtFrame frame = context.ResolveReference<SmartArtFrame>(operation.Target);
        var reference = ElementRef.Of(frame);
        List<(ElementRef Reference, bool Hidden)> nodes = SmartArtChangeReporter.Nodes(frame);
        context.ReportChanging(reference);
        AutoShape box = frame.ConvertToText(new ConvertToTextOptions(operation.IncludeHiddenNodes == true));
        context.ReportChanged(ElementRef.Of(box));
        foreach ((ElementRef node, _) in nodes)
        {
            context.ReportDeleted(node);
        }
    }
}
