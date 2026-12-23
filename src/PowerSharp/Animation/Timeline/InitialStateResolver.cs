// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>Finds what is hidden before anything ran (FR-ANI-422): what the first change of its visibility, in the order of the file, lets appear.</summary>
internal static class InitialStateResolver
{
    /// <summary>Sets the first state of the slots of a graph.</summary>
    /// <param name="graph">The graph.</param>
    public static void Resolve(TimeGraph graph)
    {
        foreach (TimeGraphNode node in graph.Nodes)
        {
            if (node.Program?.FirstVisibility is not { } isShown)
            {
                continue;
            }

            if (graph.PlanOf(node) is { } plan)
            {
                foreach (TargetSlots part in plan.Parts)
                {
                    Set(graph, node, part, isShown);
                }
            }
            else
            {
                Set(graph, node, node.Slots, isShown);
            }
        }
    }

    private static void Set(TimeGraph graph, TimeGraphNode node, TargetSlots slots, bool isShown)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            Set(graph.Slots[slots.First + i], node, isShown);
        }

        if (slots.Background >= 0)
        {
            Set(graph.Slots[slots.Background], node, isShown);
        }
    }

    private static void Set(Slot slot, TimeGraphNode node, bool isShown)
    {
        if (slot.InitialNode < 0)
        {
            slot.InitialNode = node.Index;
            slot.IsInitiallyVisible = !isShown;
        }
    }
}
