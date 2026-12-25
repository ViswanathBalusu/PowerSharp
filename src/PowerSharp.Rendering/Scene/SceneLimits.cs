// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering;

/// <summary>The most content that one page may have (spec 24 section 3.3). Content above a limit is left out, which is reported once per page and limit (PS2409).</summary>
/// <param name="MaxGroupDepth">The deepest nesting of groups that is drawn; a group that is not inside another one has depth 1. The default is 64.</param>
/// <param name="MaxShapesPerPage">The most shapes of a page, groups and the shapes of its layout and master included. The default is 100,000.</param>
/// <param name="MaxCommandsPerPage">The most display-list commands of a page. More than the display list itself allows has no effect. The default is 1,000,000.</param>
/// <param name="MaxZoomDepth">The deepest nesting of slides that zoom frames draw live; deeper ones show their pictures (PS2408). The default is 1.</param>
public sealed record SceneLimits(int MaxGroupDepth = 64, int MaxShapesPerPage = 100_000, long MaxCommandsPerPage = 1_000_000, int MaxZoomDepth = 1)
{
    /// <summary>Gets the default limits.</summary>
    public static SceneLimits Default { get; } = new(
        ResourceLimits.Server.MaxGroupDepth,
        (int)ResourceLimits.Server.MaxShapesPerSlide,
        ResourceLimits.Server.MaxSceneCommandsPerPage,
        ResourceLimits.Server.MaxZoomDepth);

    /// <summary>Gets the deepest nesting of groups that is drawn; a group that is not inside another one has depth 1.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxGroupDepth
    {
        get;
        init => field = (int)Positive(value, nameof(MaxGroupDepth));
    } = (int)Positive(MaxGroupDepth, nameof(MaxGroupDepth));

    /// <summary>Gets the most shapes of a page, groups and the shapes of its layout and master included.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxShapesPerPage
    {
        get;
        init => field = (int)Positive(value, nameof(MaxShapesPerPage));
    } = (int)Positive(MaxShapesPerPage, nameof(MaxShapesPerPage));

    /// <summary>Gets the most display-list commands of a page.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public long MaxCommandsPerPage
    {
        get;
        init => field = Positive(value, nameof(MaxCommandsPerPage));
    } = Positive(MaxCommandsPerPage, nameof(MaxCommandsPerPage));

    /// <summary>Gets the deepest nesting of slides that zoom frames draw live.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public int MaxZoomDepth
    {
        get;
        init => field = (int)Positive(value, nameof(MaxZoomDepth));
    } = (int)Positive(MaxZoomDepth, nameof(MaxZoomDepth));

    private static long Positive(long value, string name)
    {
        return value > 0 ? value : throw new ArgumentOutOfRangeException(name, value, "The limit must be positive.");
    }
}
