// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>Counts the shapes and commands of a page against <see cref="SceneLimits"/> (FR-SCN-048) and reports each limit once (PS2409).</summary>
/// <remarks>
/// The commands are limited by <see cref="PowerSharp.Graphics.Building.DisplayListBuilder.CommandBudget"/>, which drops what does not fit and
/// keeps room to close the open scopes; this type tells the page to stop then.
/// </remarks>
internal sealed class SceneBudget
{
    private readonly PageBuildState _page;
    private readonly SceneLimits _limits;

    internal SceneBudget(PageBuildState page, SceneLimits limits)
    {
        _page = page;
        _limits = limits;
    }

    /// <summary>Gets the number of shapes that were counted.</summary>
    internal int Shapes { get; private set; }

    /// <summary>Gets whether something was left out.</summary>
    internal bool IsFull { get; private set; }

    /// <summary>Counts shapes that are drawn together; <see langword="false"/> means that not all of them fit and none was counted.</summary>
    internal bool TryTakeShapes(int count)
    {
        if (_page.Builder.IsCommandBudgetSpent || count > _limits.MaxShapesPerPage - Shapes)
        {
            return false;
        }

        Shapes += count;
        return true;
    }

    /// <summary>Counts one shape. <see langword="false"/> means that it and everything after it is left out.</summary>
    internal bool TryTakeShape()
    {
        if (IsCommandBudgetSpent())
        {
            return false;
        }

        if (Shapes >= _limits.MaxShapesPerPage)
        {
            Report("shapes");
            return false;
        }

        Shapes++;
        return true;
    }

    /// <summary>Tells whether the children of a group at a depth are drawn; the outermost group has depth 1.</summary>
    internal bool AllowsGroupDepth(int depth)
    {
        if (depth <= _limits.MaxGroupDepth && System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return true;
        }

        Report("group depth");
        return false;
    }

    /// <summary>Tells whether commands were dropped, and reports it.</summary>
    internal bool IsCommandBudgetSpent()
    {
        if (!_page.Builder.IsCommandBudgetSpent)
        {
            return false;
        }

        Report("commands");
        return true;
    }

    private void Report(string limit)
    {
        IsFull = true;
        _page.ReportOnce(DiagnosticDescriptors.SceneLimitReached, limit);
    }
}
