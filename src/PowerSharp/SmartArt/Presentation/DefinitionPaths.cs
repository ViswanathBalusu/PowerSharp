// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.SmartArt;

/// <summary>
/// The paths of the elements of a layout definition, such as <c>layoutNode[@name='diagram']/constrLst/constr[3]</c>. Elements are found by reference; an
/// iteration stands for the <c>forEach</c> or <c>presOf</c> that has it. Made only for a trace.
/// </summary>
internal sealed class DefinitionPaths
{
    private readonly Dictionary<object, string> _paths = new(ReferenceEqualityComparer.Instance);

    internal DefinitionPaths(LayoutNode root)
    {
        var pending = new Stack<(LayoutElement Element, string Path)>();
        pending.Push((root, Named("layoutNode", root.Name, 0)));
        while (pending.TryPop(out (LayoutElement Element, string Path) next))
        {
            _ = _paths.TryAdd(next.Element, next.Path);
            switch (next.Element)
            {
                case LayoutNode node:
                    Push(node.Children, next.Path);
                    break;
                case ForEachElement loop:
                    Push(loop.Children, next.Path);
                    break;
                case ChooseElement choose:
                    for (int i = 0; i < choose.Branches.Count; i++)
                    {
                        IfElement branch = choose.Branches[i];
                        string path = next.Path + "/" + Named("if", branch.Name, i + 1);
                        _ = _paths.TryAdd(branch, path);
                        Push(branch.Children, path);
                    }

                    if (choose.Else is { } otherwise)
                    {
                        Push(otherwise.Children, next.Path + "/else");
                    }

                    break;
                case PresentationOfElement:
                    break;
                case ConstraintListElement constraints:
                    for (int i = 0; i < constraints.Constraints.Count; i++)
                    {
                        _ = _paths.TryAdd(constraints.Constraints[i], next.Path + "/constr[" + Number(i + 1) + "]");
                    }

                    break;
                case RuleListElement rules:
                    for (int i = 0; i < rules.Rules.Count; i++)
                    {
                        _ = _paths.TryAdd(rules.Rules[i], next.Path + "/rule[" + Number(i + 1) + "]");
                    }

                    break;
            }
        }

        void Push(IReadOnlyList<LayoutElement> children, string parent)
        {
            var seen = new Dictionary<string, int>();
            foreach (LayoutElement child in children)
            {
                (string kind, string? name) = child switch
                {
                    LayoutNode node => ("layoutNode", node.Name),
                    ForEachElement loop => ("forEach", loop.Name),
                    ChooseElement choose => ("choose", choose.Name),
                    PresentationOfElement => ("presOf", null),
                    ConstraintListElement => ("constrLst", null),
                    RuleListElement => ("ruleLst", null),
                    _ => (string.Empty, null),
                };
                if (kind.Length == 0)
                {
                    continue;
                }

                int position = seen.GetValueOrDefault(kind) + 1;
                seen[kind] = position;
                string segment = kind is "presOf" or "constrLst" or "ruleLst" ? kind : Named(kind, name, position);
                pending.Push((child, parent + "/" + segment));
            }
        }
    }

    /// <summary>Gets the path of an element, a branch, a constraint or a rule; empty for one that the definition does not have.</summary>
    internal string Of(object element)
    {
        return _paths.GetValueOrDefault(element) ?? string.Empty;
    }

    private static string Named(string kind, string? name, int position)
    {
        return string.IsNullOrEmpty(name) ? kind + "[" + Number(position) + "]" : kind + "[@name='" + name + "']";
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
