// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Building;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Builds shared content away from the pages and draws it on them (FR-SCN-260).</summary>
internal static class SubListReplayer
{
    /// <summary>Draws shapes into a list of their own.</summary>
    internal static SharedSubList Build(IReadOnlyList<Shape> shapes, PageBuildState page, Action<IReadOnlyList<Shape>, PageBuildState> walk)
    {
        PageBuildState own = page.Detach();
        walk(shapes, own);

        // Content over a limit is cut where the page is full, which depends on the page.
        bool isWhole = !own.Builder.IsCommandBudgetSpent && !own.Budget.IsFull;
        return new SharedSubList(isWhole ? own.Builder.Build() : null, own.Budget.Shapes, own.Texts, own.SubElements, own.Elements.Elements, own.Reports!, own.DroppedLinks);
    }

    /// <summary>Draws a list on a page. <see langword="false"/> means that the page has no room for all of it and has to draw the shapes itself.</summary>
    internal static bool TryReplay(SharedSubList list, PageBuildState page)
    {
        if (list.Commands is null || !page.Budget.TryTakeShapes(list.Shapes))
        {
            return false;
        }

        foreach (PageReport report in list.Reports)
        {
            page.ReportOnce(report.Descriptor, report.Subject, report.ElementRef, report.Arguments);
        }

        page.Texts.AddRange(list.Texts);
        page.SubElements.AddRange(list.SubElements);
        page.DroppedLinks.AddRange(list.DroppedLinks);
        page.Elements.AddRange(list.Elements);
        if (list.Commands.CommandCount > 0)
        {
            DisplayListBuilder builder = page.Builder;
            builder.DrawList(builder.ImportSubList(list.Commands));
        }

        return true;
    }
}
