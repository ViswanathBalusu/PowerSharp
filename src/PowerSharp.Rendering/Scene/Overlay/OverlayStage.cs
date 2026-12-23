// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Calls the overlay of the options once for a page, after its content, comments and metrics (FR-SCN-432). It records in a list of its own, which the
/// page draws as an artifact, in an isolated layer of its own, only when the overlay returned normally, closed its scopes and asked for no tag or
/// element annotation (FR-SCN-433, FR-SCN-512).
/// </summary>
internal sealed class OverlayStage : IPageStage
{
    private const string Kind = "overlay";

    public void Run(PageBuildState page)
    {
        if (page.Options.Overlay is not { } overlay)
        {
            return;
        }

        string failure;
        try
        {
            DisplayListBuilder list = page.Builder.BeginSubList();
            System.Runtime.CompilerServices.StrongBox<bool> structure = OverlayBuilderGuard.Watch(list);
            overlay.Render(list, page.Metrics, page.Request.Page);
            if (structure.Value)
            {
                failure = "Structure";
            }
            else if (list.ScopeDepth == 0)
            {
                if (list.CommandCount > 0)
                {
                    SubListId recorded = list.EndSubList();
                    using BuilderScope artifact = page.Builder.Artifact(ArtifactKind.Layout);
                    page.Builder.PushLayer(new LayerParams(1f, isolated: true));
                    page.Builder.DrawList(recorded);
                    page.Builder.PopLayer();
                }

                return;
            }

            else
            {
                failure = "UnbalancedScopes";
            }
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            failure = exception.GetType().Name;
        }

        page.ReportOnce(
            DiagnosticDescriptors.ContributorFallback,
            Kind,
            arguments: [new KeyValuePair<string, string>("contributor", Kind), new KeyValuePair<string, string>("exception", failure)]);
    }
}
