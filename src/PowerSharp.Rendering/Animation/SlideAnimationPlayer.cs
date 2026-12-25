// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Animation;

/// <summary>
/// Shows one slide at any time of its show, with a click after each step (spec 30 section 3.8, FR-WEB-327). <see cref="FrameGenerator.CreatePlayers"/> makes one for each slide.
/// </summary>
/// <remarks>
/// <para>
/// Times count from the start of the slide, as <see cref="RenderedFrame.SlideTime"/> does: they begin with the transition, during which a player shows the slide as it looks at its start. At the time of a frame of <see cref="FrameGenerator"/> that is not
/// part of the transition, the player shows the same picture.
/// </para>
/// <para>A player belongs to the version of the presentation that it was made from and throws <see cref="InvalidOperationException"/> after a change. It is for one thread at a time. Dispose it to free its fonts and pictures.</para>
/// </remarks>
public sealed class SlideAnimationPlayer : IDisposable
{
    private readonly SlideSchedule _schedule;
    private readonly FrameGenerationOptions _options;
    private readonly Presentation _presentation;
    private FrameRenderer? _renderer;
    private bool _isDisposed;

    internal SlideAnimationPlayer(Presentation presentation, SlideSchedule schedule, FrameGenerationOptions options)
    {
        _presentation = presentation;
        _schedule = schedule;
        _options = options;
        Duration = TimelineTime.ToTimeSpan(schedule.Duration);
        StepStarts = Array.AsReadOnly([.. schedule.StepStarts.Select(TimelineTime.ToTimeSpan)]);
    }

    /// <summary>Gets the slide.</summary>
    public Slide Slide => _schedule.Slide;

    /// <summary>Gets the timeline of its animations.</summary>
    public SlideTimeline Timeline => _schedule.Timeline;

    /// <summary>Gets how long the slide is shown.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Gets when each click step starts. The first one starts by itself after the transition.</summary>
    public IReadOnlyList<TimeSpan> StepStarts { get; }

    /// <summary>Gets how long the transition and the animations take until all has settled, in milliseconds.</summary>
    internal double Settled => _schedule.Settled;

    /// <summary>Gets the look of the slide at a time, for a renderer with other options than the player.</summary>
    /// <param name="milliseconds">The time since the start of the slide.</param>
    internal SlideAnimationState GetState(double milliseconds)
    {
        return _schedule.GetState(milliseconds);
    }

    /// <summary>Gets the drawing commands of the slide at a time.</summary>
    /// <param name="time">The time; one before the start or after the end is moved there.</param>
    /// <returns>The drawing commands, in points.</returns>
    /// <exception cref="InvalidOperationException">The presentation was changed.</exception>
    /// <exception cref="ObjectDisposedException">The player was disposed.</exception>
    public DisplayList GetDisplayList(TimeSpan time)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        _renderer ??= new FrameRenderer(_presentation, _options);
        double milliseconds = Math.Clamp(time.TotalMilliseconds, 0, _schedule.Duration);
        return _renderer.Build(Slide, _schedule.GetState(milliseconds), CancellationToken.None);
    }

    /// <summary>Draws the slide at a time with the managed rasterizer.</summary>
    /// <param name="time">The time; one before the start or after the end is moved there.</param>
    /// <param name="options">The size and other options of the picture, or <see langword="null"/> for those of the frames. The backend in them is not used.</param>
    /// <returns>The picture. The caller disposes it.</returns>
    /// <exception cref="ArgumentException">An option is not valid.</exception>
    /// <exception cref="InvalidOperationException">The presentation was changed.</exception>
    /// <exception cref="ObjectDisposedException">The player was disposed.</exception>
    public RasterImage RenderFrame(TimeSpan time, RasterOptions? options = null)
    {
        DisplayList list = GetDisplayList(time);
        return _renderer!.Render(list, options, CancellationToken.None).Pixels;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _isDisposed = true;
        _renderer?.Dispose();
        _renderer = null;
    }
}
