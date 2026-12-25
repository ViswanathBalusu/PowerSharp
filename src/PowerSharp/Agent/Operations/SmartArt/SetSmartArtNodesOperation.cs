// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class SetSmartArtNodesOperations
{
    public static void Validate(SetSmartArtNodesOperation operation, ValidationContext context)
    {
        if (SmartArtTargets.TryFrame(context, operation.Target, out SmartArtFrame? frame))
        {
            if (operation.Nodes is null && operation.Outline is null)
            {
                context.Report(PsaCodes.SchemaViolation, "", "setSmartArtNodes needs nodes or outline.", null, ["nodes", "outline"], "none", "Give one of them.");
            }

            _ = SmartArtTargets.Tree(context, operation.Nodes, operation.Outline, frame.Diagram, out _);
        }
    }

    public static void Apply(SetSmartArtNodesOperation operation, ApplyContext context)
    {
        SmartArtFrame frame = context.ResolveReference<SmartArtFrame>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, frame);
        var validation = new ValidationContext(context.Presentation, context.OperationIndex);
        frame.Diagram.SetNodes(SmartArtTargets.SpecsOf(SmartArtTargets.Tree(validation, operation.Nodes, operation.Outline, frame.Diagram, out _)!));
        changes.Report(context);
    }
}
