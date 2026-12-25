// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class AddSmartArtNodeOperations
{
    public static void Validate(AddSmartArtNodeOperation operation, ValidationContext context)
    {
        if (!SmartArtTargets.TryResolve(context, operation.Target, "/target", out SmartArtFrame? frame, out SmartArtNode? node))
        {
            return;
        }

        int level = node?.Level ?? 0;
        int count = node?.Children.Count ?? frame.Diagram.Nodes.Count;
        if (operation.Position is { } position && (position < 0 || position > count))
        {
            SmartArtErrors.Report(context, SmartArtErrors.PositionOutOfRange, "/position", expected: ["0 to " + SmartArtTargets.Number(count)], found: SmartArtTargets.Number(position));
        }

        int present = frame.Diagram.GetAllNodes().Count + 1;
        if (present > SmartArtTargets.MaxNodes)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/target", "A diagram has at most " + SmartArtTargets.Number(SmartArtTargets.MaxNodes) + " nodes.");
        }

        if (level >= SmartArtTargets.MaxLevels)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/target", "A diagram has at most " + SmartArtTargets.Number(SmartArtTargets.MaxLevels) + " levels.");
        }

        if (operation.IsAssistant == true && level == 0)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/isAssistant", "A node of the top level cannot be an assistant.");
        }

        _ = SmartArtTargets.CheckText(context, operation.Text, "/text");
        if (operation.Children is { } children)
        {
            _ = SmartArtTargets.CheckTree(context, children, "/children", level + 1, present, null);
        }
    }
    public static void Apply(AddSmartArtNodeOperation operation, ApplyContext context)
    {
        object target = context.ResolveReference<object>(operation.Target);
        var parent = target as SmartArtNode;
        SmartArtChangeReporter changes = parent is null ? SmartArtChangeReporter.Before(context, (SmartArtFrame)target) : SmartArtChangeReporter.Before(context, parent);
        SmartArtNode node = parent is null
            ? ((SmartArtFrame)target).Diagram.InsertNode(operation.Position ?? ((SmartArtFrame)target).Diagram.Nodes.Count, operation.Text)
            : parent.InsertChild(operation.Position ?? parent.Children.Count, operation.Text);
        if (operation.IsAssistant == true)
        {
            node.SetAssistant(true);
        }

        if (operation.Children is { } children)
        {
            Append(node, SmartArtTargets.SpecsOf(children));
        }

        changes.Report(context);
    }

    private static void Append(SmartArtNode parent, System.Collections.Generic.IReadOnlyList<SmartArtNodeSpec> specs)
    {
        foreach (SmartArtNodeSpec spec in specs)
        {
            SmartArtNode node = parent.AddChild(spec.Text);
            if (spec.IsAssistant)
            {
                node.SetAssistant(true);
            }

            if (spec.Children is { } children)
            {
                Append(node, children);
            }
        }
    }
}

internal static class DeleteSmartArtNodeOperations
{
    public static void Validate(DeleteSmartArtNodeOperation operation, ValidationContext context)
    {
        _ = SmartArtTargets.TryNode(context, operation.Target, out _);
    }

    public static void Apply(DeleteSmartArtNodeOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, node);
        node.Remove(operation.Mode == SmartArtDeleteMode.PromoteChildren ? NodeRemoval.PromoteChildren : NodeRemoval.DeleteSubtree);
        changes.Report(context);
    }
}

internal static class MoveSmartArtNodeOperations
{
    public static void Validate(MoveSmartArtNodeOperation operation, ValidationContext context)
    {
        bool found = SmartArtTargets.TryNode(context, operation.Target, out SmartArtNode? node);
        if (!SmartArtTargets.TryResolve(context, operation.Parent, "/parent", out SmartArtFrame? frame, out SmartArtNode? parent) || !found)
        {
            return;
        }

        if (!ReferenceEquals(node!.Point.FindAncestor<SmartArtDiagram>(), frame.Diagram))
        {
            SmartArtErrors.Report(context, SmartArtErrors.NodeNotFound, "/parent", "The parent is in another diagram.", operation.Parent);
            return;
        }

        for (SmartArtNode? above = parent; above is not null; above = above.ParentNode)
        {
            if (ReferenceEquals(above, node))
            {
                SmartArtErrors.Report(context, SmartArtErrors.MoveUnderItself, "/parent", target: operation.Parent);
                return;
            }
        }

        SmartArtNode target = parent ?? frame.Diagram.Document;
        bool same = ReferenceEquals(node.ParentNode, target);
        int count = target.Children.Count - (same ? 1 : 0);
        if (operation.Position < 0 || operation.Position > count)
        {
            SmartArtErrors.Report(context, SmartArtErrors.PositionOutOfRange, "/position", expected: ["0 to " + SmartArtTargets.Number(count)], found: SmartArtTargets.Number(operation.Position));
        }

        int level = parent?.Level ?? 0;
        if (level + SmartArtTargets.Height(node) > SmartArtTargets.MaxLevels)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/parent", "A diagram has at most " + SmartArtTargets.Number(SmartArtTargets.MaxLevels) + " levels.");
        }
        else if (level == 0 && node.IsAssistant)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/parent", "A node of the top level cannot be an assistant.");
        }
    }

    public static void Apply(MoveSmartArtNodeOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        var parent = context.ResolveReference<object>(operation.Parent) as SmartArtNode;
        var changes = SmartArtChangeReporter.Before(context, node);
        context.ReportChanged(ElementRef.Of(node));
        node.MoveTo(parent, operation.Position);
        changes.Report(context);
    }
}

internal static class PromoteSmartArtNodeOperations
{
    public static void Validate(PromoteSmartArtNodeOperation operation, ValidationContext context)
    {
        if (!SmartArtTargets.TryNode(context, operation.Target, out SmartArtNode? node))
        {
            return;
        }

        if (node.Level <= 1)
        {
            SmartArtErrors.Report(context, SmartArtErrors.CannotPromote, "/target", target: operation.Target);
        }
        else if (node.Level == 2 && node.IsAssistant)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/target", "A node of the top level cannot be an assistant.", operation.Target);
        }
    }

    public static void Apply(PromoteSmartArtNodeOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, node);
        context.ReportChanged(ElementRef.Of(node));
        node.Promote();
        changes.Report(context);
    }
}

internal static class DemoteSmartArtNodeOperations
{
    public static void Validate(DemoteSmartArtNodeOperation operation, ValidationContext context)
    {
        if (!SmartArtTargets.TryNode(context, operation.Target, out SmartArtNode? node))
        {
            return;
        }

        if (node.Position == 0)
        {
            SmartArtErrors.Report(context, SmartArtErrors.CannotDemote, "/target", target: operation.Target);
        }
        else if (node.Level + SmartArtTargets.Height(node) > SmartArtTargets.MaxLevels)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/target", "A diagram has at most " + SmartArtTargets.Number(SmartArtTargets.MaxLevels) + " levels.", operation.Target);
        }
    }

    public static void Apply(DemoteSmartArtNodeOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, node);
        context.ReportChanged(ElementRef.Of(node));
        node.Demote();
        changes.Report(context);
    }
}

internal static class SetSmartArtNodeAssistantOperations
{
    public static void Validate(SetSmartArtNodeAssistantOperation operation, ValidationContext context)
    {
        if (SmartArtTargets.TryNode(context, operation.Target, out SmartArtNode? node) && operation.IsAssistant && node.Level <= 1)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/isAssistant", "A node of the top level cannot be an assistant.", operation.Target);
        }
    }

    public static void Apply(SetSmartArtNodeAssistantOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, node);
        context.ReportChanged(ElementRef.Of(node));
        node.SetAssistant(operation.IsAssistant);
        changes.Report(context);
    }
}
