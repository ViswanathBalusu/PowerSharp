// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Resources;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Runs a contributor so that it cannot spoil the page (FR-SCN-512): its output is recorded in a list of its own, which the page draws only when
/// the contributor returned normally and closed every scope that it opened.
/// </summary>
internal static class ContributorIsolation
{
    /// <summary>Draws what a contributor records.</summary>
    /// <returns><see langword="false"/> when nothing was drawn, which was reported with PS2405.</returns>
    internal static bool TryRender(
        ElementContext element,
        string kind,
        Func<bool> canRender,
        Action<SceneContext, DisplayListBuilder> render,
        EffectProperties? effects)
    {
        return TryRender(element, kind, canRender, list => render(new SceneContext(element), list), element.Transform, effects);
    }

    /// <summary>Draws what a contributor records in a space of its own.</summary>
    /// <returns><see langword="false"/> when nothing was drawn, which was reported with PS2405.</returns>
    internal static bool TryRender(
        ElementContext element,
        string kind,
        Func<bool> canRender,
        Action<DisplayListBuilder> render,
        Matrix3x2 transform,
        EffectProperties? effects)
    {
        PageBuildState page = element.Page;
        int parts = page.SubElements.Count;
        string? failure = null;
        try
        {
            if (canRender())
            {
                DisplayListBuilder list = page.Builder.BeginSubList();
                render(list);
                if (list.ScopeDepth == 0)
                {
                    SubListId recorded = list.EndSubList();
                    using var scope = EmissionScope.Open(page.Builder);
                    if (effects is not null)
                    {
                        _ = EffectScope.Open(element, effects, staysInside: true);
                    }

                    page.Builder.DrawList(recorded, transform);
                    return true;
                }

                failure = "UnbalancedScopes";
            }
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            failure = exception.GetType().Name;
        }

        page.SubElements.RemoveRange(parts, page.SubElements.Count - parts);
        Report(element, kind, failure);
        return false;
    }

    /// <summary>Reports that a frame is not drawn by its contributor.</summary>
    /// <param name="element">The frame.</param>
    /// <param name="kind">The kind of the contributor.</param>
    /// <param name="exception">The type of what it threw, or <see langword="null"/> when there is no contributor or it declines the frame.</param>
    internal static void Report(ElementContext element, string kind, string? exception)
    {
        element.Page.ReportOnce(
            DiagnosticDescriptors.ContributorFallback,
            kind + " " + element.Ref,
            element.Ref,
            [new KeyValuePair<string, string>("contributor", kind), new KeyValuePair<string, string>("exception", exception ?? "none")]);
    }
}
