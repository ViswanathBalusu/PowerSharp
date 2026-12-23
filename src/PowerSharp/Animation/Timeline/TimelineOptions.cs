// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Animation;

/// <summary>How the timing of a slide is compiled (spec 20 section 3.9). The record is immutable and safe to share between threads.</summary>
public sealed record TimelineOptions : OptionsBase
{
    /// <summary>Gets the options that are used when none are given.</summary>
    public static TimelineOptions Default { get; } = new();

    /// <summary>
    /// Gets whether effects that move, scale, rotate or wipe become fades with the same times, motion of emphasis is left out and flashing is slowed to at most three times per second (FR-ANI-587).
    /// <see cref="SlideTimeline.ReducedMotion"/> lists what was changed.
    /// </summary>
    public bool ReducedMotion { get; init; }

    /// <summary>Gets where problems are reported: PS2016 for a node that the engine leaves out, and PS2014 for a filter of events that it ignores.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>Gets the limits; <see cref="ResourceLimits.MaxAnimationFrames"/> bounds how many frames one enumeration gives.</summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Server;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Diagnostics, nameof(Diagnostics));
        Diagnostics.Validate();
        RequireNotNull(Limits, nameof(Limits));
        Limits.Validate();
    }
}
