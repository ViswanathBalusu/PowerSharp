// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Animation;

/// <summary>A click on a shape that triggers effects, or a bookmark that a playing sound or video reaches (FR-ANI-424).</summary>
/// <param name="Step">The click step in which it happens.</param>
/// <param name="Offset">The time since the start of the step.</param>
/// <param name="TriggerShapeId">The ID of the shape.</param>
/// <param name="BookmarkName">The name of the bookmark, or <see langword="null"/> for a click.</param>
public sealed record SimulatedTrigger(int Step, TimeSpan Offset, uint TriggerShapeId, string? BookmarkName = null);

/// <summary>What a viewer does during the show of a slide, other than clicking on when everything has settled. The record is immutable; the lists must not be changed after they are given.</summary>
public sealed record TimelineInput
{
    /// <summary>Gets the clicks on shapes and the bookmarks, in any order.</summary>
    public IReadOnlyList<SimulatedTrigger> Triggers { get; init; } = ReadOnlyCollection<SimulatedTrigger>.Empty;

    /// <summary>
    /// Gets how long each step lasted before the click that ended it, from step 0 on. A click before the effects of a step are over takes them to their end (FR-ANI-404). A step that is not in the list
    /// lasts until everything in it has settled.
    /// </summary>
    public IReadOnlyList<TimeSpan> StepDurations { get; init; } = ReadOnlyCollection<TimeSpan>.Empty;
}
