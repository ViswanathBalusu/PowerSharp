// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.SmartArt;

/// <summary>How the subordinates of a node hang in an organization chart: its layout variable <c>hierBranch</c> (spec 18 section 6.10).</summary>
public sealed partial class SmartArtNode
{
    /// <summary>
    /// Gets the branch style that the node declares, or <see langword="null"/> when it declares none and inherits. A token that the schema does not define is
    /// <see cref="OrgChartBranchStyle.Unknown"/>.
    /// </summary>
    public OrgChartBranchStyle? BranchStyle => Point.FindAncestor<SmartArtDiagram>()?.FindBranchPoint(Point)?.PropertySet?.LayoutVariables is { } stored ? DeclaredBranch(stored) : null;

    private static string BranchName => VariableResolver.NameOf(LayoutVariableKind.HierarchyBranch);

    /// <summary>
    /// Returns the branch style that counts for the node: its own, else that of the nearest ancestor that declares one, else that of the layout, else
    /// <see cref="OrgChartBranchStyle.Standard"/>.
    /// </summary>
    /// <returns>The branch style.</returns>
    /// <remarks>
    /// PowerPoint gives every node of an organization chart a declaration of its own, <see cref="OrgChartBranchStyle.Initial"/> at first, which the layout shows
    /// as <see cref="OrgChartBranchStyle.Standard"/> or by the number of children.
    /// </remarks>
    public OrgChartBranchStyle GetEffectiveBranchStyle()
    {
        for (SmartArtNode? node = this; node is not null; node = node.ParentNode)
        {
            if (node.BranchStyle is { } declared)
            {
                return declared;
            }
        }

        return Point.FindAncestor<SmartArtDiagram>()?.Definitions?.Layout is { } layout
            ? SmartArtDiagram.FindBranchVariables(layout.Root)?.HierarchyBranch ?? OrgChartBranchStyle.Standard
            : OrgChartBranchStyle.Standard;
    }

    /// <summary>
    /// Sets how the subordinates of the node hang (FR-SMA-231). The call records one change and makes the cached drawing stale. A layout that is no organization
    /// chart keeps the value and shows no difference.
    /// </summary>
    /// <param name="style">The branch style, or <see langword="null"/> to remove the declaration, so that the node inherits.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is <see cref="OrgChartBranchStyle.Unknown"/> or not a defined value.</exception>
    /// <exception cref="InvalidOperationException">The layout shows nothing for the node, or the node was removed from its diagram.</exception>
    public void SetBranchStyle(OrgChartBranchStyle? style)
    {
        if (style is { } value && (value == OrgChartBranchStyle.Unknown || !Enum.IsDefined(value)))
        {
            throw new ArgumentOutOfRangeException(nameof(style), value, "The branch style must be a value that a file can hold.");
        }

        SmartArtDiagram diagram = Diagram;
        using var batch = ChangeBatch.Begin(diagram);
        SmartArtPoint? point = diagram.FindBranchPoint(Point);
        if (point is null && diagram.Presentation is not null && diagram.RebuildPresentation())
        {
            point = diagram.FindBranchPoint(Point);
        }

        PointPropertySet set = point?.PropertySet
            ?? throw new InvalidOperationException("The node " + ModelId + " has no presentation point to keep the branch style: the layout shows none for it.");
        if (set.LayoutVariables is null && style is null)
        {
            return;
        }

        PointLayoutVariables variables = set.LayoutVariables ??= VariableResolver.ToPoint(diagram.FindVariablesOf(set.PresentationName) ?? new LayoutVariables());
        PointLayoutVariable? known = variables.Find(BranchName);
        string? token = style is { } wanted ? DiagramTokens.ToToken(wanted) : null;
        if (token is null)
        {
            if (known is null || !variables.Remove(known))
            {
                return;
            }
        }
        else if (known is null)
        {
            variables.Insert(new PointLayoutVariable(BranchName, token));
        }
        else if (known.Value == token)
        {
            return;
        }
        else
        {
            known.Value = token;
        }

        // The conditions of the definition read the variable.
        diagram.Data.OnIndexedChanging();
        diagram.MarkStale(SmartArtStaleReason.BranchStyle);
    }

    private static OrgChartBranchStyle? DeclaredBranch(PointLayoutVariables variables)
    {
        return variables.Find(BranchName) is not { } variable ? null
            : variable.Value?.Trim() switch
            {
                // The schema default of an element without val.
                null or "std" => OrgChartBranchStyle.Standard,
                "hang" => OrgChartBranchStyle.BothHanging,
                "l" => OrgChartBranchStyle.LeftHanging,
                "r" => OrgChartBranchStyle.RightHanging,
                "init" => OrgChartBranchStyle.Initial,
                _ => OrgChartBranchStyle.Unknown,
            };
    }
}
