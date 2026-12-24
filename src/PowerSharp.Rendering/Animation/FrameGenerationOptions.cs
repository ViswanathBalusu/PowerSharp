// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Rendering.Animation;

/// <summary>What the frames of <see cref="FrameGenerator"/> hold.</summary>
public enum FrameContent
{
    /// <summary>A picture.</summary>
    Images,

    /// <summary>The drawing commands.</summary>
    DisplayLists,
}

/// <summary>What happens during a frame.</summary>
public enum FramePhase
{
    /// <summary>The slide comes in.</summary>
    Transition,

    /// <summary>A shape is animated.</summary>
    Animation,

    /// <summary>Nothing moves.</summary>
    Hold,
}

/// <summary>Which frames <see cref="FrameGenerator"/> makes (spec 30 section 3.8). The record is immutable; change a copy with a <c>with</c> expression.</summary>
public sealed record FrameGenerationOptions : OptionsBase
{
    /// <summary>The most frames that <see cref="MaxFrames"/> can allow.</summary>
    public const int LargestMaxFrames = 1_000_000;

    private static readonly TimeSpan s_day = TimeSpan.FromDays(1);

    /// <summary>Gets the number of frames per second, 1 to 120.</summary>
    public double FramesPerSecond { get; init; } = 30;

    /// <summary>Gets the size of the pictures, or <see langword="null"/> for that of the slides at 96 dots per inch. Slides of another proportion are centered on black.</summary>
    public PixelSize? FrameSize { get; init; }

    /// <summary>Gets a value indicating whether the transitions between the slides are shown.</summary>
    public bool IncludeTransitions { get; init; } = true;

    /// <summary>Gets a value indicating whether the animations of the shapes are shown, with a click after each step. Without them a slide looks as it is declared.</summary>
    public bool AnimateShapes { get; init; } = true;

    /// <summary>Gets a value indicating whether hidden slides are shown.</summary>
    public bool IncludeHiddenSlides { get; init; }

    /// <summary>Gets how long a slide is shown that has no time after which it advances: above 0, at most a day. Its transition does not count, and animations that take longer are not cut.</summary>
    public TimeSpan DefaultSlideDuration { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Gets the time between the end of a click step and the next click, and after the last step: above 0, at most a day.</summary>
    public TimeSpan ClickStepDuration { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets a value indicating whether transitions and effects that move become fades, for people whom motion makes ill.</summary>
    public bool ReducedMotion { get; init; }

    /// <summary>Gets what the frames hold.</summary>
    public FrameContent Content { get; init; } = FrameContent.Images;

    /// <summary>Gets the slides.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets the most frames, 1 to <see cref="LargestMaxFrames"/>. A show that needs more fails with <c>PS3020</c> before its first frame.</summary>
    public int MaxFrames { get; init; } = 100_000;

    /// <summary>Gets how the slides are drawn, and the sink for diagnostics. The layout of the pages and the state of the animations in it are not used.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets a value indicating whether what a slide leaves free of the frame has the color of its page and not black, and whether a frame that has the proportion of the slides but for whole pixels is filled (FR-WEB-303).</summary>
    internal bool ExtendsPage { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        if (!(FramesPerSecond is >= 1 and <= 120))
        {
            ThrowInvalid(nameof(FramesPerSecond), FormattableString.Invariant($"FramesPerSecond must be 1 to 120, but is {FramesPerSecond}."));
        }

        if (FrameSize is { } size && (size.Width <= 0 || size.Height <= 0))
        {
            ThrowInvalid(nameof(FrameSize), FormattableString.Invariant($"FrameSize must be positive, but is {size.Width} by {size.Height}."));
        }

        RequireTime(DefaultSlideDuration, nameof(DefaultSlideDuration));
        RequireTime(ClickStepDuration, nameof(ClickStepDuration));
        if (!Enum.IsDefined(Content))
        {
            ThrowInvalid(nameof(Content), "Content must be Images or DisplayLists.");
        }

        RequireNotNull(Pages, nameof(Pages));
        if (MaxFrames is < 1 or > LargestMaxFrames)
        {
            ThrowInvalid(nameof(MaxFrames), FormattableString.Invariant($"MaxFrames must be 1 to {LargestMaxFrames}, but is {MaxFrames}."));
        }

        RequireNotNull(Rendering, nameof(Rendering));
    }

    private static void RequireTime(TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero || value > s_day)
        {
            ThrowInvalid(name, FormattableString.Invariant($"{name} must be above 0 and at most a day, but is {value}."));
        }
    }
}
