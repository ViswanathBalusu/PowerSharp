// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// The size limits of a <see cref="DisplayListBuilder"/> and the one place where they are reported (spec 03 section 10,
/// FR-DLS-017): commands, path points, resources per kind and the nesting depth of sub-lists, read from the
/// <see cref="ResourceLimits"/> of the operation (spec 05 section 8.1).
/// </summary>
/// <remarks>
/// <para>
/// The limits are <see cref="ResourceLimits.MaxDisplayListCommands"/> (per builder: the page and each sub-list count their own
/// commands, the closing command of a scope included), <see cref="ResourceLimits.MaxDisplayListPathPoints"/> (the points of all
/// paths of a page together, sub-lists included, a path that is added again counted once),
/// <see cref="ResourceLimits.MaxDisplayListResourcesPerKind"/> (per table of the page: paths, paints, strokes, images, glyph runs,
/// sub-lists, links and tags) and <see cref="ResourceLimits.MaxSubListDepth"/>. Without options the builder uses the
/// <see cref="ResourceLimits.Server"/> values, which are the defaults of the spec: 1,000,000 commands, 10,000,000 path points,
/// 100,000 resources per kind and a depth of 32.
/// </para>
/// <para>
/// A check runs before the builder records or stores anything, so a rejected call leaves the builder unchanged. Exceeding a limit
/// reports <c>PS0511</c> to the reporter of the builder, when it has one, and throws <see cref="ResourceLimitExceededException"/>
/// naming the limit, the configured value and the value that the call would have reached (FR-DIA-111, FR-DIA-112).
/// </para>
/// </remarks>
internal sealed class BuilderLimits
{
    /// <summary>The most bytes that one associated content item of a structure tag may hold (1 MiB).</summary>
    /// <remarks>
    /// Chapter 05 has no limit for associated content yet (spec gap, reported with T03.15.01), so the two limits below are fixed values of
    /// the builder. When chapter 05 §8.1 registers them, they are read from <see cref="ResourceLimits"/> like the limits above.
    /// </remarks>
    internal const long AssociatedContentItemLimit = 1L << 20;

    /// <summary>The most bytes that all associated content items of one structure tag may hold together (4 MiB).</summary>
    internal const long AssociatedContentListLimit = 4L << 20;

    private static readonly LimitId s_associatedContentItem = new("MaxAssociatedContentItemBytes");
    private static readonly LimitId s_associatedContentList = new("MaxAssociatedContentListBytes");

    private readonly DiagnosticsReporter? _reporter;
    private readonly PageInfo _page;

    /// <summary>Reads the limits of a builder.</summary>
    /// <param name="limits">The resource limits of the operation, or <see langword="null"/> for the <see cref="ResourceLimits.Server"/> values.</param>
    /// <param name="reporter">The reporter that receives <c>PS0511</c>, or <see langword="null"/> for none.</param>
    /// <param name="page">The page that the builder records; its index is the location of the diagnostic.</param>
    internal BuilderLimits(ResourceLimits? limits, DiagnosticsReporter? reporter, PageInfo page)
    {
        ResourceLimits effective = limits ?? ResourceLimits.Server;
        MaxCommands = effective.MaxDisplayListCommands;
        MaxPathPoints = effective.MaxDisplayListPathPoints;
        MaxResourcesPerKind = effective.MaxDisplayListResourcesPerKind;
        MaxSubListDepth = effective.MaxSubListDepth;
        _reporter = reporter;
        _page = page;
    }

    /// <summary>Gets the most commands that one builder records.</summary>
    internal long MaxCommands { get; }

    /// <summary>Gets the most path points that the paths of a page hold together.</summary>
    internal long MaxPathPoints { get; }

    /// <summary>Gets the most resources of one kind that a page holds.</summary>
    internal long MaxResourcesPerKind { get; }

    /// <summary>Gets the largest nesting depth of a sub-list that a command, paint or soft mask may refer to.</summary>
    internal int MaxSubListDepth { get; }

    /// <summary>Requires room for one more command.</summary>
    /// <param name="recorded">The number of commands the builder has recorded.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="recorded"/> already is the limit.</exception>
    internal void RequireCommandRoom(int recorded)
    {
        if (recorded >= MaxCommands)
        {
            Exceed(LimitIds.MaxDisplayListCommands, MaxCommands, (long)recorded + 1);
        }
    }

    /// <summary>Requires room for the points of one more path.</summary>
    /// <param name="stored">The number of path points that the stored paths hold.</param>
    /// <param name="added">The number of points of the path to store.</param>
    /// <exception cref="ResourceLimitExceededException">The paths would hold more points than the limit.</exception>
    internal void RequirePathPointRoom(long stored, int added)
    {
        if (stored + added > MaxPathPoints)
        {
            Exceed(LimitIds.MaxDisplayListPathPoints, MaxPathPoints, stored + added);
        }
    }

    /// <summary>Requires room for one more resource of a kind.</summary>
    /// <param name="stored">The number of resources of the kind that the page holds.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="stored"/> already is the limit.</exception>
    internal void RequireResourceRoom(int stored)
    {
        if (stored >= MaxResourcesPerKind)
        {
            Exceed(LimitIds.MaxDisplayListResourcesPerKind, MaxResourcesPerKind, (long)stored + 1);
        }
    }

    /// <summary>Requires that the associated content of a structure tag is within the byte limits of an item and of the whole list (FR-DLS-101).</summary>
    /// <param name="tag">The tag that is about to be stored.</param>
    /// <exception cref="ResourceLimitExceededException">An item is longer than <see cref="AssociatedContentItemLimit"/> bytes, or the items together are longer than <see cref="AssociatedContentListLimit"/> bytes.</exception>
    internal void RequireAssociatedContent(StructureTag tag)
    {
        foreach (AssociatedContent item in tag.AssociatedContent)
        {
            if (item.Length > AssociatedContentItemLimit)
            {
                Exceed(s_associatedContentItem, AssociatedContentItemLimit, item.Length);
            }
        }

        if (tag.AssociatedContentBytes > AssociatedContentListLimit)
        {
            Exceed(s_associatedContentList, AssociatedContentListLimit, tag.AssociatedContentBytes);
        }
    }

    /// <summary>Requires that something that refers to a sub-list of a nesting depth does not nest too deeply.</summary>
    /// <param name="depth">The nesting depth of the sub-list that is referred to.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="depth"/> is above the limit.</exception>
    internal void RequireDepth(int depth)
    {
        if (depth > MaxSubListDepth)
        {
            Exceed(LimitIds.MaxSubListDepth, MaxSubListDepth, depth);
        }
    }

    // The one throw site of the builder: PS0511 goes to the reporter first when there is one (FR-DIA-112); a builder without a reporter
    // throws the same exception, so the failure is the same either way.
    [DoesNotReturn]
    private void Exceed(LimitId limit, long configured, long observed)
    {
        var location = new DiagnosticLocation(PageIndex: _page.Index);
        if (_reporter is not null)
        {
            _reporter.ThrowLimitExceeded(limit, configured, observed, location);
        }

        throw new ResourceLimitExceededException(limit, configured, observed, location);
    }
}
