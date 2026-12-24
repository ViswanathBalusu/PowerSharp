// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Animation;

/// <summary>
/// Draws a show of slides with their transitions and animations as a sequence of frames, for videos and previews (spec 30 section 4.16, FR-WEB-320). No player runs: a frame depends on its time only, and the same presentation gives the same frames.
/// </summary>
/// <remarks>
/// <para>
/// A slide has frames for its transition and for its animations, at multiples of 1/<see cref="FrameGenerationOptions.FramesPerSecond"/> without drift, and one frame for the rest of the time that it is shown. That frame has a long
/// <see cref="RenderedFrame.Duration"/>, and the number of the next frame is higher by as many as it stands for.
/// </para>
/// <para>Frames are drawn one by one while they are read. Dispose each one before the next is read, and nothing but the current frame is kept.</para>
/// </remarks>
/// <example>
/// <code>
/// foreach (RenderedFrame frame in FrameGenerator.Generate(presentation, new FrameGenerationOptions { FramesPerSecond = 25 }))
/// {
///     using (frame)
///     {
///         encoder.Add(frame.Image!, frame.Duration);
///     }
/// }
/// </code>
/// </example>
public static class FrameGenerator
{
    /// <summary>Gets the frames of a show.</summary>
    /// <param name="presentation">The presentation. It must not change while the frames are read.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that is checked before each frame and while it is drawn.</param>
    /// <returns>The frames in the order of their times. The one who reads them disposes them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is not valid; <see cref="ArgumentException.ParamName"/> names it.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="PowerSharpException">The show has more frames than <see cref="FrameGenerationOptions.MaxFrames"/> (<c>PS3020</c>).</exception>
    /// <exception cref="InvalidOperationException">The presentation was changed; it is thrown while the frames are read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static IEnumerable<RenderedFrame> Generate(Presentation presentation, FrameGenerationOptions? options = null, CancellationToken ct = default)
    {
        FrameGenerationOptions used = Check(presentation, options);
        return Draw(presentation, used, new FrameSchedule(presentation, used, ct), ct);
    }

    /// <summary>Gets the frames of a show without blocking the thread that reads them: each frame is drawn on a thread of the pool when it is asked for. They are those of <see cref="Generate"/>.</summary>
    /// <param name="presentation">The presentation. It must not change while the frames are read.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that is checked before each frame and while it is drawn.</param>
    /// <returns>The frames in the order of their times. The one who reads them disposes them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is not valid; <see cref="ArgumentException.ParamName"/> names it.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="PowerSharpException">The show has more frames than <see cref="FrameGenerationOptions.MaxFrames"/> (<c>PS3020</c>).</exception>
    /// <exception cref="InvalidOperationException">The presentation was changed; it is thrown while the frames are read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static IAsyncEnumerable<RenderedFrame> GenerateAsync(Presentation presentation, FrameGenerationOptions? options = null, CancellationToken ct = default)
    {
        FrameGenerationOptions used = Check(presentation, options);
        var schedule = new FrameSchedule(presentation, used, ct);
        return DrawAsync(presentation, used, schedule, ct);
    }

    /// <summary>Makes a player for each slide that the options select (FR-WEB-328).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults. A player shows no transition, but its times count from the start of the one that <see cref="FrameGenerationOptions.IncludeTransitions"/> includes.</param>
    /// <returns>The players in the order of the slides. The caller disposes them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is not valid; <see cref="ArgumentException.ParamName"/> names it.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    public static IReadOnlyList<SlideAnimationPlayer> CreatePlayers(Presentation presentation, FrameGenerationOptions? options = null)
    {
        FrameGenerationOptions used = Check(presentation, options);
        return Array.AsReadOnly(
        [
            .. FrameSchedule.GetSlides(presentation, used)
                .Select(slide => new SlideAnimationPlayer(presentation, new SlideSchedule(slide, used, FrameSchedule.GetFrameOptions(used), FrameSchedule.GetTimelineOptions(used)), used)),
        ]);
    }

    /// <summary>Gets the slides that the options select, in the order of the show, for the exporters that say how far they are.</summary>
    internal static IEnumerable<Slide> GetSlides(Presentation presentation, FrameGenerationOptions options)
    {
        return FrameSchedule.GetSlides(presentation, options);
    }

    private static FrameGenerationOptions Check(Presentation presentation, FrameGenerationOptions? options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        FrameGenerationOptions used = options ?? new FrameGenerationOptions();
        used.Validate();
        return used;
    }

    private static IEnumerable<RenderedFrame> Draw(Presentation presentation, FrameGenerationOptions options, FrameSchedule schedule, CancellationToken ct)
    {
        using var renderer = new FrameRenderer(presentation, options);
        var transitions = new TransitionFrameRenderer(renderer, options.ReducedMotion);
        SlideSchedule? before = null;
        SlideSchedule? current = null;
        DisplayList? list = null;
        foreach ((SlideSchedule slide, ScheduledFrame frame) in schedule.GetFrames(ct))
        {
            if (!ReferenceEquals(slide, current))
            {
                (before, current) = (current, slide);
            }

            if (list is null || !frame.State.SameAsPrevious)
            {
                if (frame.State.TransitionProgress is not null)
                {
                    list = transitions.Compose(before, slide, frame.State, ct);
                }
                else
                {
                    transitions.Clear();
                    list = renderer.Build(slide.Slide, frame.State.State, ct);
                }
            }

            yield return options.Content == FrameContent.Images
                ? new RenderedFrame(frame, renderer.Render(list, null, ct, transitions.PageColor), null)
                : new RenderedFrame(frame, null, list);
        }
    }

    private static async IAsyncEnumerable<RenderedFrame> DrawAsync(
        Presentation presentation, FrameGenerationOptions options, FrameSchedule schedule, CancellationToken given, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var both = CancellationTokenSource.CreateLinkedTokenSource(given, ct);
        CancellationToken token = both.Token;
        using IEnumerator<RenderedFrame> frames = Draw(presentation, options, schedule, token).GetEnumerator();
        while (await Task.Run(frames.MoveNext, token).ConfigureAwait(false))
        {
            yield return frames.Current;
        }
    }
}
