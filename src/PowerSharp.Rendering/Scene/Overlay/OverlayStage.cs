// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Calls the overlay of the options once for a page, after its content, comments and metrics (FR-SCN-432). It records in a list of its own, which the
/// page draws as an artifact only when the overlay returned normally and closed its scopes (FR-SCN-512).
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
            overlay.Render(list, page.Metrics, page.Request.Page);
            if (list.ScopeDepth == 0)
            {
                if (list.CommandCount > 0)
                {
                    SubListId recorded = list.EndSubList();
                    using BuilderScope artifact = page.Builder.Artifact(ArtifactKind.Layout);
                    page.Builder.DrawList(recorded);
                }

                return;
            }

            failure = "UnbalancedScopes";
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
