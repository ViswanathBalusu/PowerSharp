// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Rendering.Animation;

/// <summary>A frame that is to be drawn.</summary>
/// <param name="Slide">The slide.</param>
/// <param name="State">The frame of the timeline.</param>
/// <param name="SlideTime">The time since the start of the slide.</param>
/// <param name="Duration">The time until the next frame.</param>
/// <param name="Phase">What happens.</param>
internal sealed record ScheduledFrame(Slide Slide, AnimationFrame State, TimeSpan SlideTime, TimeSpan Duration, FramePhase Phase);

/// <summary>The part of a show that belongs to one slide. Times are milliseconds.</summary>
internal sealed class SlideSchedule
{
    private readonly SlideTimeline.FramePlan _plan;
    private readonly bool _isAnimated;
    private readonly TimelineInput _clicks;

    /// <summary>Plans the frames of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options of the show.</param>
    /// <param name="frames">The options of the timeline that they give.</param>
    /// <param name="timeline">How the slide is compiled.</param>
    public SlideSchedule(Slide slide, FrameGenerationOptions options, FrameEnumerationOptions frames, TimelineOptions timeline)
    {
        Slide = slide;
        Timeline = SlideTimeline.Compile(slide, timeline);
        _isAnimated = options.AnimateShapes;
        SlideTimeline.FramePlan plan = Timeline.PlanFrames(frames);

        // The plan ends with the time before a click that does not come. What is shown then is the frame that holds.
        double pause = TimelineTime.Snap(options.ClickStepDuration.TotalMilliseconds);
        double settled = _isAnimated ? plan.Duration - plan.Transition - pause : 0;
        List<double> starts = _isAnimated ? plan.Starts : [0];
        _plan = plan with { Starts = starts, Duration = plan.Transition + settled };
        double shown = starts.Count > 1 ? settled + pause : settled;
        Duration = plan.Transition + Math.Max(shown, (Timeline.Transition.AdvanceAfter ?? options.DefaultSlideDuration).TotalMilliseconds);
        _clicks = new TimelineInput { StepDurations = [.. starts.Skip(1).Select((start, step) => TimelineTime.ToTimeSpan(start - starts[step]))] };
    }

    public Slide Slide { get; }

    public SlideTimeline Timeline { get; }

    /// <summary>Gets how long the slide is shown, with its transition.</summary>
    public double Duration { get; }

    /// <summary>Gets how long its transition takes.</summary>
    public double Transition => _plan.Transition;

    /// <summary>Gets when each click step starts, counted from the start of the slide.</summary>
    public IEnumerable<double> StepStarts => _plan.Starts.Select(start => _plan.Transition + start);

    /// <summary>Gets how long the transition and the animations take until all has settled.</summary>
    public double Settled => _plan.Duration;

    /// <summary>Gets the look of the slide at a time, which is that of the frame at this time. After the animations nothing changes, and before the end of the transition the slide looks as at its start.</summary>
    /// <param name="time">The time since the start of the slide.</param>
    public SlideAnimationState GetState(double time)
    {
        if (!_isAnimated)
        {
            return Still;
        }

        double inShow = Math.Clamp(time - _plan.Transition, 0, _plan.Duration - _plan.Transition);
        int step = _plan.Starts.FindLastIndex(start => start <= inShow);
        return Timeline.Evaluate(new TimelinePosition(step, TimelineTime.ToTimeSpan(inShow - _plan.Starts[step])), _clicks);
    }

    /// <summary>Gets the frames up to the first one at which all has settled.</summary>
    public IEnumerable<AnimationFrame> GetFrames(FrameEnumerationOptions options, long first, double start, CancellationToken ct)
    {
        IEnumerable<AnimationFrame> frames = Timeline.Frames(_plan, options, first, start, long.MaxValue, isLast: true, null, ct);
        return _isAnimated ? frames : frames.Select(static frame => frame with { State = Still });
    }

    // A slide without animations, whose shapes are all there.
    private static SlideAnimationState Still { get; } = new(default, ReadOnlyDictionary<uint, TargetAnimationState>.Empty, []);
}

/// <summary>
/// When which slide is shown (T30.22.01, spec 30 section 6.16). The frames are those of <see cref="PresentationTimeline.EnumerateFrames"/> at the same times and with the same numbers, but the time until a slide has been shown long enough is one
/// frame.
/// </summary>
internal sealed class FrameSchedule
{
    private readonly FrameEnumerationOptions _frames;
    private readonly List<Entry> _entries = [];
    private readonly double _end;

    /// <summary>Plans a show and checks the number of its frames.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, which are valid.</param>
    /// <param name="ct">Cancels the planning.</param>
    /// <exception cref="PowerSharpException">There are more frames than the options allow (<c>PS3020</c>).</exception>
    public FrameSchedule(Presentation presentation, FrameGenerationOptions options, CancellationToken ct)
    {
        _frames = GetFrameOptions(options);
        TimelineOptions compile = GetTimelineOptions(options);
        long count = 0;
        Slide[] slides = [.. GetSlides(presentation, options)];
        foreach (Slide slide in slides)
        {
            ct.ThrowIfCancellationRequested();
            var plan = new SlideSchedule(slide, options, _frames, compile);
            long first = FrameAt(_end);
            long settled = Math.Max(first, FrameAt(_end + plan.Settled));
            double end = _end + plan.Duration;

            // The next slide comes at once when there is no time left. The show ends with what is seen at its end in any case (FR-ANI-580).
            bool holds = _entries.Count == slides.Length - 1 || SlideTimeline.TimeOf(settled, _frames) < end;
            long last = holds ? settled : settled - 1;
            _entries.Add(new Entry(plan, _end, first, last));
            count += last - first + 1;
            _end = end;
        }

        if (count > options.MaxFrames)
        {
            string detail = string.Create(CultureInfo.InvariantCulture, $"The show needs {count} frames, but MaxFrames is {options.MaxFrames}. Lower FramesPerSecond, select fewer slides or raise MaxFrames.");
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.FrameCountExceedsMaxFrames;
            new DiagnosticsReporter(options.Rendering.Diagnostics ?? DiagnosticsSinks.Null)
                .ReportAndThrow(descriptor, new PowerSharpException(descriptor.Code, detail));
        }

        Count = count;
    }

    /// <summary>Gets the number of frames.</summary>
    public long Count { get; }

    /// <summary>Gets the slides in the order of the show.</summary>
    public IEnumerable<SlideSchedule> Slides => _entries.Select(static entry => entry.Plan);

    /// <summary>Gets the slides that the options select.</summary>
    public static IEnumerable<Slide> GetSlides(Presentation presentation, FrameGenerationOptions options)
    {
        ExportPageSelection pages = options.IncludeHiddenSlides ? options.Pages with { IncludeHidden = true } : options.Pages;
        return pages.Resolve(presentation).Select(position => presentation.Slides[position - 1]);
    }

    /// <summary>Gets the options of the timeline that enumerates the frames. A slide is never cut: <see cref="FrameGenerationOptions.MaxFrames"/> bounds the whole show.</summary>
    public static FrameEnumerationOptions GetFrameOptions(FrameGenerationOptions options)
    {
        return new FrameEnumerationOptions
        {
            FramesPerSecond = options.FramesPerSecond,
            Advance = AdvancePolicy.ClickAfterDelay,
            ClickDelay = options.ClickStepDuration,
            IncludeTransition = options.IncludeTransitions,
            MaxDuration = TimeSpan.MaxValue,
        };
    }

    /// <summary>Gets the options with which the slides are compiled.</summary>
    public static TimelineOptions GetTimelineOptions(FrameGenerationOptions options)
    {
        return new TimelineOptions
        {
            ReducedMotion = options.ReducedMotion,
            Diagnostics = options.Rendering.Diagnostics is { } sink ? DiagnosticsOptions.Default with { Sink = sink } : DiagnosticsOptions.Default,
        };
    }

    /// <summary>Gets the frames in their order, evaluated while they are read.</summary>
    /// <param name="ct">Is checked before each frame.</param>
    public IEnumerable<(SlideSchedule Slide, ScheduledFrame Frame)> GetFrames(CancellationToken ct)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            Entry entry = _entries[i];
            if (entry.Last < entry.First)
            {
                // The slide is over before its first frame.
                continue;
            }

            foreach (AnimationFrame frame in entry.Plan.GetFrames(_frames, entry.First, entry.Start, ct))
            {
                if (frame.Index > entry.Last)
                {
                    break;
                }

                double time = SlideTimeline.TimeOf(frame.Index, _frames);
                bool isSettled = time >= entry.Start + entry.Plan.Settled;
                var next = TimelineTime.ToTimeSpan(frame.Index < entry.Last ? SlideTimeline.TimeOf(frame.Index + 1, _frames) : GetEnd(i));
                FramePhase phase = frame.TransitionProgress is not null ? FramePhase.Transition : !isSettled && frame.State.RunningEffects.Count > 0 ? FramePhase.Animation : FramePhase.Hold;
                yield return (entry.Plan, new ScheduledFrame(entry.Plan.Slide, frame, TimelineTime.ToTimeSpan(time - entry.Start), next - frame.Time, phase));
            }
        }
    }

    // When the frame after the last one of a slide comes, or when the show is over.
    private double GetEnd(int index)
    {
        for (int i = index + 1; i < _entries.Count; i++)
        {
            if (_entries[i].Last >= _entries[i].First)
            {
                return SlideTimeline.TimeOf(_entries[i].First, _frames);
            }
        }

        double last = SlideTimeline.TimeOf(_entries[index].Last, _frames);
        return last < _end ? _end : SlideTimeline.TimeOf(_entries[index].Last + 1, _frames);
    }

    // The first frame that is not before a time.
    private long FrameAt(double time)
    {
        long frame = (long)Math.Ceiling(time * _frames.FramesPerSecond / 1000);
        while (frame > 0 && SlideTimeline.TimeOf(frame - 1, _frames) >= time)
        {
            frame--;
        }

        while (SlideTimeline.TimeOf(frame, _frames) < time)
        {
            frame++;
        }

        return frame;
    }

    /// <summary>A slide with its place in the show.</summary>
    /// <param name="Plan">The slide.</param>
    /// <param name="Start">When it starts.</param>
    /// <param name="First">Its first frame.</param>
    /// <param name="Last">Its last frame, which is before the first one when it has none.</param>
    private sealed record Entry(SlideSchedule Plan, double Start, long First, long Last);
}
