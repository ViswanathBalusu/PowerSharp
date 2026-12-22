// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class SetSmartArtNodesOperations
{
    public static void Validate(SetSmartArtNodesOperation operation, ValidationContext context)
    {
        if (SmartArtTargets.TryFrame(context, operation.Target, out SmartArtFrame? frame))
        {
            _ = SmartArtTargets.CheckTree(context, operation.Nodes, "/nodes", 0, 0, frame.Diagram);
        }
    }

    public static void Apply(SetSmartArtNodesOperation operation, ApplyContext context)
    {
        SmartArtFrame frame = context.ResolveReference<SmartArtFrame>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, frame);
        frame.Diagram.SetNodes(SmartArtTargets.SpecsOf(operation.Nodes));
        changes.Report(context);
    }
}