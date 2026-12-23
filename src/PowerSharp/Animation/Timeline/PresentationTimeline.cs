// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PowerSharp.Animation;

/// <summary>A frame of a show of several slides. The record is immutable.</summary>
/// <param name="Slide">The position of the slide in the list that was given.</param>
/// <param name="SlideId">The ID of the slide.</param>
/// <param name="Frame">The frame. Its number and its time count from the start of the show.</param>
public sealed record PresentationFrame(int Slide, uint SlideId, AnimationFrame Frame);

/// <summary>The frames of a show of several slides, one after the other (FR-ANI-586).</summary>
public static class PresentationTimeline
{
    /// <summary>Gets the frames of slides in the order in which they are given, each with the transition with which it comes in. Hidden slides are not left out; give only the slides that are to be shown.</summary>
    /// <param name="slides">The slides of one presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="FrameEnumerationOptions.Default"/>.</param>
    /// <param name="timelineOptions">How the slides are compiled, or <see langword="null"/> for <see cref="TimelineOptions.Default"/>. Its limit of frames is for the whole show.</param>
    /// <param name="cancellationToken">A token that is checked before each frame.</param>
    /// <returns>The frames, evaluated one by one while they are read. A slide is compiled when its first frame is read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slides"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are not valid, or a slide is <see langword="null"/>.</exception>
    public static IEnumerable<PresentationFrame> EnumerateFrames(IEnumerable<Slide> slides, FrameEnumerationOptions? options = null, TimelineOptions? timelineOptions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(slides);
        Slide[] list = [.. slides];
        if (Array.IndexOf(list, null) >= 0)
        {
            throw new ArgumentException("The list of slides must not contain null.", nameof(slides));
        }

        FrameEnumerationOptions effective = options ?? FrameEnumerationOptions.Default;
        effective.Validate();
        TimelineOptions compile = timelineOptions ?? TimelineOptions.Default;
        compile.Validate();
        return Frames(list, effective, compile, cancellationToken);
    }

    private static IEnumerable<PresentationFrame> Frames(Slide[] slides, FrameEnumerationOptions options, TimelineOptions compile, CancellationToken cancellationToken)
    {
        long next = 0;
        double start = 0;
        for (int i = 0; i < slides.Length && (next == 0 || next < compile.Limits.MaxAnimationFrames); i++)
        {
            var timeline = SlideTimeline.Compile(slides[i], compile);
            SlideTimeline.FramePlan plan = timeline.PlanFrames(options);
            SlideTimeline.CheckFrameLimit(compile, (long)Math.Ceiling((start + plan.Duration) * options.FramesPerSecond / 1000) + (i == slides.Length - 1 ? 1 : 0));
            foreach (AnimationFrame frame in timeline.Frames(plan, options, next, start, compile.Limits.MaxAnimationFrames, i == slides.Length - 1, null, cancellationToken))
            {
                next = frame.Index + 1;
                yield return new PresentationFrame(i, slides[i].Id, frame);
            }

            start += plan.Duration;
        }
    }
}
