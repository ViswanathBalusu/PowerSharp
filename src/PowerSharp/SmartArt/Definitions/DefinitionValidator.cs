// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;

namespace PowerSharp.SmartArt;

/// <summary>
/// Checks the structure and the references of a layout definition (FR-SMA-079).
/// </summary>
/// <remarks>
/// ECMA-376 Part 1 does not list the parameters of each algorithm. The assignment here is that of spec 18 (FR-SMA-170 to FR-SMA-179),
/// plus <c>stElem</c> (cycle) and <c>rtShortDist</c> (conn) from the descriptions of the parameters; <c>chDir</c> and <c>alignTx</c>, which
/// neither assigns, are accepted by every algorithm. A layout node name may repeat in different branches of one <c>choose</c>, which never exist together.
/// </remarks>
internal sealed class DefinitionValidator
{
    private readonly List<DefinitionValidationFinding> _findings = [];
    private readonly HashSet<string> _nodeNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loopNames = new(StringComparer.Ordinal);

    public static DefinitionValidationResult Validate(LayoutDefinition definition)
    {
        var validator = new DefinitionValidator();
        validator.CollectNames(definition.Root);
        _ = validator.VisitNode(definition.Root, "layoutDef/" + NodeSegment(definition.Root, 1), ImmutableHashSet.Create<string>(StringComparer.Ordinal));
        return new DefinitionValidationResult(validator._findings);
    }

    private static string Segment(string name, int ordinal)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{name}[{ordinal}]");
    }

    private static string NodeSegment(LayoutNode node, int ordinal)
    {
        return node.Name.Length == 0 ? Segment("layoutNode", ordinal) : "layoutNode[@name='" + node.Name + "']";
    }

    private static bool Accepts(AlgorithmType algorithm, ParameterId parameter)
    {
        return parameter switch
        {
            ParameterId.Unknown => false,
            ParameterId.ChildDirection or ParameterId.AlignText => true,
            ParameterId.AspectRatio => algorithm is AlgorithmType.Composite,
            ParameterId.LinearDirection => algorithm is AlgorithmType.Linear or AlgorithmType.Pyramid or AlgorithmType.HierarchyChild,
            ParameterId.ChildAlignment => algorithm is AlgorithmType.Linear or AlgorithmType.HierarchyChild,
            ParameterId.NodeHorizontalAlignment or ParameterId.NodeVerticalAlignment or ParameterId.HorizontalAlignment
                or ParameterId.VerticalAlignment or ParameterId.Fallback => algorithm is AlgorithmType.Linear,
            ParameterId.GrowDirection or ParameterId.FlowDirection or ParameterId.ContinueDirection or ParameterId.Breakpoint
                or ParameterId.BreakpointFixedValue or ParameterId.Offset => algorithm is AlgorithmType.Snake,
            ParameterId.StartAngle or ParameterId.SpanAngle or ParameterId.CenterShapeMapping or ParameterId.RotationPath
                or ParameterId.StartingElement => algorithm is AlgorithmType.Cycle,
            ParameterId.TextDirection or ParameterId.PyramidAccentPosition or ParameterId.PyramidAccentTextMargin or ParameterId.PyramidLevelNode
                or ParameterId.PyramidAccentBackgroundNode or ParameterId.PyramidAccentTextNode => algorithm is AlgorithmType.Pyramid,
            ParameterId.HierarchyAlignment => algorithm is AlgorithmType.HierarchyRoot,
            ParameterId.SecondaryLinearDirection or ParameterId.SecondaryChildAlignment => algorithm is AlgorithmType.HierarchyChild,
            ParameterId.SourceNode or ParameterId.DestinationNode or ParameterId.ConnectorRouting or ParameterId.BeginArrowheadStyle
                or ParameterId.EndArrowheadStyle or ParameterId.ConnectorDimension or ParameterId.BendPoint or ParameterId.BeginPoints
                or ParameterId.EndPoints or ParameterId.RouteShortestDistance => algorithm is AlgorithmType.Connector,
            _ => algorithm is AlgorithmType.Text,
        };
    }

    private void Add(DefinitionValidationKind kind, string path, string message)
    {
        _findings.Add(new DefinitionValidationFinding(kind, path, message));
    }

    private void CollectNames(LayoutElement element)
    {
        switch (element)
        {
            case LayoutNode node:
                _ = _nodeNames.Add(node.Name);
                CollectNames(node.Children);
                break;
            case ForEachElement loop:
                if (loop.Name is not null)
                {
                    _ = _loopNames.Add(loop.Name);
                }

                CollectNames(loop.Children);
                break;
            case ChooseElement choose:
                foreach (IfElement branch in choose.Branches)
                {
                    CollectNames(branch.Children);
                }

                CollectNames(choose.Else?.Children ?? []);
                break;
            default:
                break;
        }
    }

    private void CollectNames(IReadOnlyList<LayoutElement> elements)
    {
        foreach (LayoutElement element in elements)
        {
            CollectNames(element);
        }
    }

    // names holds the layout node names that exist together with the next element; the result adds those of the subtree.
    private ImmutableHashSet<string> VisitNode(LayoutNode node, string path, ImmutableHashSet<string> names)
    {
        if (node.Name.Length > 0)
        {
            if (names.Contains(node.Name))
            {
                Add(DefinitionValidationKind.DuplicateLayoutNodeName, path, "The layout node name '" + node.Name + "' is used twice.");
            }

            names = names.Add(node.Name);
        }

        return Visit(node.Children, path, names);
    }

    private ImmutableHashSet<string> Visit(
        IReadOnlyList<LayoutElement> elements, string path, ImmutableHashSet<string> names)
    {
        var ordinals = new Dictionary<Type, int>();
        foreach (LayoutElement element in elements)
        {
            int ordinal = ordinals.GetValueOrDefault(element.GetType()) + 1;
            ordinals[element.GetType()] = ordinal;
            switch (element)
            {
                case LayoutNode node:
                    names = VisitNode(node, path + "/" + NodeSegment(node, ordinal), names);
                    break;
                case AlgorithmElement alg:
                    CheckAlgorithm(alg, path + "/" + Segment("alg", ordinal));
                    break;
                case ConstraintListElement list:
                    for (int i = 0; i < list.Constraints.Count; i++)
                    {
                        string at = path + "/" + Segment("constrLst", ordinal) + "/" + Segment("constr", i + 1);
                        CheckName(list.Constraints[i].ForName, "forName", at);
                        CheckName(list.Constraints[i].ReferenceForName, "refForName", at);
                    }

                    break;
                case RuleListElement list:
                    for (int i = 0; i < list.Rules.Count; i++)
                    {
                        CheckName(list.Rules[i].ForName, "forName", path + "/" + Segment("ruleLst", ordinal) + "/" + Segment("rule", i + 1));
                    }

                    break;
                case ForEachElement loop:
                    string loopPath = path + "/" + Segment("forEach", ordinal);
                    if (loop.Ref is not null && !_loopNames.Contains(loop.Ref))
                    {
                        Add(DefinitionValidationKind.UnresolvedForEachReference, loopPath, "No forEach has the name '" + loop.Ref + "'.");
                    }

                    names = Visit(loop.Children, loopPath, names);
                    break;
                case ChooseElement choose:
                    names = VisitChoose(choose, path + "/" + Segment("choose", ordinal), names);
                    break;
                default:
                    break;
            }
        }

        return names;
    }

    private ImmutableHashSet<string> VisitChoose(ChooseElement choose, string path, ImmutableHashSet<string> names)
    {
        ImmutableHashSet<string> all = names;
        for (int i = 0; i < choose.Branches.Count; i++)
        {
            all = all.Union(Visit(choose.Branches[i].Children, path + "/" + Segment("if", i + 1), names));
        }

        return choose.Else is null ? all : all.Union(Visit(choose.Else.Children, path + "/else[1]", names));
    }

    private void CheckAlgorithm(AlgorithmElement algorithm, string path)
    {
        if (algorithm.Type == AlgorithmType.Unknown)
        {
            Add(DefinitionValidationKind.UnknownAlgorithm, path, "The algorithm type is unknown.");
            return;
        }

        for (int i = 0; i < algorithm.Parameters.Count; i++)
        {
            ParameterId id = algorithm.Parameters[i].Id;
            if (!Accepts(algorithm.Type, id))
            {
                string name = id == ParameterId.Unknown
                    ? algorithm.Parameters[i].Preservation.RawValues.GetValueOrDefault("type", string.Empty)
                    : DiagramTokens.ToToken(id);
                Add(
                    DefinitionValidationKind.InvalidParameter,
                    path + "/" + Segment("param", i + 1),
                    "The parameter '" + name + "' is not one of the algorithm '" + DiagramTokens.ToToken(algorithm.Type) + "'.");
            }
        }
    }

    private void CheckName(string? name, string attribute, string path)
    {
        if (name is not null && !_nodeNames.Contains(name))
        {
            Add(DefinitionValidationKind.UnknownConstraintName, path + "/@" + attribute, "No layout node has the name '" + name + "'.");
        }
    }
}
