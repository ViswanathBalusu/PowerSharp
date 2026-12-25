// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class SetOrgChartBranchOperations
{
    public static void Validate(SetOrgChartBranchOperation operation, ValidationContext context)
    {
        // Removing is always allowed, so that a style that the layout ignores can be cleared (PSL1810).
        if (!SmartArtTargets.TryNode(context, operation.Target, out SmartArtNode? node) || operation.Branch is null)
        {
            return;
        }

        SmartArtDiagram diagram = node.Diagram;
        if (!SmartArtBranchSupport.Reads(diagram) || node.IsHidden)
        {
            SmartArtErrors.Report(
                context,
                SmartArtErrors.NotForLayout,
                "/branch",
                "Use an organization chart layout, such as OrganizationChart, and a node that it shows.",
                operation.Target,
                [nameof(SmartArtLayout.OrganizationChart)],
                MessageText.Sanitize(diagram.Layout.ToString()));
        }
    }

    public static void Apply(SetOrgChartBranchOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        if (node.BranchStyle is null && operation.Branch is null)
        {
            return;
        }

        context.ReportChanged(ElementRef.Of(node));
        node.SetBranchStyle(operation.Branch switch
        {
            SmartArtBranch.Standard => OrgChartBranchStyle.Standard,
            SmartArtBranch.BothHanging => OrgChartBranchStyle.BothHanging,
            SmartArtBranch.LeftHanging => OrgChartBranchStyle.LeftHanging,
            SmartArtBranch.RightHanging => OrgChartBranchStyle.RightHanging,
            SmartArtBranch.Initial => OrgChartBranchStyle.Initial,
            null => null,
            _ => throw new InvalidOperationException("Validation admits no other branch style."),
        });
    }
}
