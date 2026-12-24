// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Animation;

/// <summary>A frame of a show, drawn (spec 30 section 3.8, FR-WEB-324). The one who reads the frames disposes each of them, which gives its pixels back.</summary>
public sealed class RenderedFrame : IDisposable
{
    private readonly RenderedImage? _image;

    internal RenderedFrame(ScheduledFrame frame, RenderedImage? image, DisplayList? displayList)
    {
        _image = image;
        DisplayList = displayList;
        Index = frame.State.Index;
        SlideNumber = frame.Slide.Number;
        Slide = ElementRef.Of(frame.Slide);
        Time = frame.State.Time;
        SlideTime = frame.SlideTime;
        Duration = frame.Duration;
        Phase = frame.Phase;
        State = frame.State;
    }

    /// <summary>Gets the number of the frame in the show, from 0: its time multiplied by the frames per second. The frame that shows the rest of a slide stands for many, so the next number can be much higher.</summary>
    public long Index { get; }

    /// <summary>Gets the number of the slide as the presentation counts them.</summary>
    public int SlideNumber { get; }

    /// <summary>Gets the ref of the slide.</summary>
    public ElementRef Slide { get; }

    /// <summary>Gets the time since the start of the show.</summary>
    public TimeSpan Time { get; }

    /// <summary>Gets the time since the start of the slide, which begins with its transition.</summary>
    public TimeSpan SlideTime { get; }

    /// <summary>Gets how long the frame is shown: until the next one, or until the end of the show.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Gets what happens during the frame.</summary>
    public FramePhase Phase { get; }

    /// <summary>Gets the frame of the timeline: the state of the shapes, the progress of the transition and, on the last frame of the animations of a slide, why they end.</summary>
    public AnimationFrame State { get; }

    /// <summary>Gets a value indicating whether the frame looks the same as the one before, so that an encoder can join them.</summary>
    public bool SameAsPrevious => State.SameAsPrevious;

    /// <summary>Gets the picture, which can be used until the frame is disposed, or <see langword="null"/> for <see cref="FrameContent.DisplayLists"/>.</summary>
    public RasterImage? Image => _image?.Pixels;

    /// <summary>Gets the drawing commands, or <see langword="null"/> for <see cref="FrameContent.Images"/>.</summary>
    public DisplayList? DisplayList { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _image?.Dispose();
    }
}
