// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

/// <summary>Whether the layout of a diagram reads <c>hierBranch</c>, the variable that holds a branch style (FR-SMA-318).</summary>
internal static class SmartArtBranchSupport
{
    /// <summary>A diagram without a definition gets the benefit of the doubt: nothing says that it ignores the variable.</summary>
    internal static bool Reads(SmartArtDiagram diagram)
    {
        if (diagram.Definitions?.Layout is not { } layout)
        {
            return true;
        }

        var pending = new Stack<LayoutElement>();
        pending.Push(layout.Root);
        while (pending.TryPop(out LayoutElement? element))
        {
            IEnumerable<LayoutElement> children = [];
            switch (element)
            {
                case LayoutNode node:
                    children = node.Children;
                    break;
                case ForEachElement loop:
                    children = loop.Children;
                    break;
                case VariableListElement variables when variables.Variables.HierarchyBranch is not null:
                    return true;
                case ChooseElement choose:
                    if (choose.Branches.Any(static branch => branch.Argument == LayoutVariableKind.HierarchyBranch))
                    {
                        return true;
                    }

                    children = choose.Branches.SelectMany(static branch => branch.Children).Concat(choose.Else?.Children ?? []);
                    break;
                default:
                    break;
            }

            foreach (LayoutElement child in children)
            {
                pending.Push(child);
            }
        }

        return false;
    }
}
