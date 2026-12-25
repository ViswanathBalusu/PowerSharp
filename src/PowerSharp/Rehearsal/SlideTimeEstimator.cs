// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Shapes;

namespace PowerSharp.Rehearsal;

/// <summary>The time of a sound or video that plays by itself on a slide.</summary>
/// <param name="Ref">The ref of its frame.</param>
/// <param name="Duration">How long it plays, without the trimmed parts, or <see langword="null"/> when the file does not say it.</param>
public sealed record SlideMediaTime(ElementRef Ref, TimeSpan? Duration);

/// <summary>How long a slide takes, by what takes the time (spec 40 FR-ENH-280).</summary>
public sealed class SlideTimeEstimate
{
    internal SlideTimeEstimate(ElementRef reference, TimeSpan speaking, TimeSpan transition, TimeSpan animation, TimeSpan mediaTime, IReadOnlyList<SlideMediaTime> media)
    {
        Ref = reference;
        SpeakingTime = speaking;
        TransitionTime = transition;
        AnimationTime = animation;
        MediaTime = mediaTime;
        Media = media;
    }

    /// <summary>Gets the ref of the slide.</summary>
    public ElementRef Ref { get; }

    /// <summary>Gets the time to say the notes; see <see cref="SpeakingTimeModel"/>.</summary>
    public TimeSpan SpeakingTime { get; }

    /// <summary>Gets the time of the transition to the slide.</summary>
    public TimeSpan TransitionTime { get; }

    /// <summary>Gets the time of the effects of the main sequence, when the speaker clicks as soon as the effects of the last click are over.</summary>
    public TimeSpan AnimationTime { get; }

    /// <summary>Gets the time that media add: how long they play after the effects of their step are over.</summary>
    public TimeSpan MediaTime { get; }

    /// <summary>Gets the media that play by themselves, in the order in which they start.</summary>
    public IReadOnlyList<SlideMediaTime> Media { get; }

    /// <summary>Gets a value indicating whether <see cref="Total"/> is too short, because the duration of media is not known.</summary>
    public bool HasUnknownDurations => Media.Any(static media => media.Duration is null);

    /// <summary>Gets the sum of the four times.</summary>
    public TimeSpan Total => SpeakingTime + TransitionTime + AnimationTime + MediaTime;
}

/// <summary>Estimates how long a slide takes in a talk (spec 40 EN-15, FR-ENH-280): speaking, transition, animation and media, one after the other.</summary>
/// <remarks>
/// The times are added, as if the speaker were silent while something moves or plays, so the estimate is rather too long than too short. Media run with the effects of the step that starts them: only what
/// they play longer than these counts as their time, so nothing counts twice. Media that go on over the next slides hold up no slide, and media that repeat count once. Effects and media that wait for a
/// click on a shape are not in the estimate.
/// </remarks>
public static class SlideTimeEstimator
{
    // A damaged or hostile file can say anything; one step of more than a day is cut, so that the sums stay in range.
    private static readonly TimeSpan s_longest = TimeSpan.FromDays(1);

    /// <summary>Estimates the time of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options of the speaking time, or <see langword="null"/> for the defaults.</param>
    /// <returns>The estimate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slide"/> is not part of a presentation, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    public static SlideTimeEstimate Estimate(Slide slide, RehearsalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        TimeSpan speaking = SpeakingTimeModel.EstimateSlide(slide, options);
        var timeline = SlideTimeline.Compile(slide);
        var frames = slide.Shapes.Descendants().OfType<MediaFrame>().Where(static frame => frame.HasId).GroupBy(static frame => frame.Id).ToDictionary(static group => group.Key, static group => group.First());
        var media = new List<SlideMediaTime>();
        TimeSpan animation = TimeSpan.Zero;
        TimeSpan mediaTime = TimeSpan.Zero;
        for (int step = 0; step <= timeline.ClickCount; step++)
        {
            TimeSpan effects = Capped(timeline.GetSettledTime(step));
            TimeSpan last = effects;
            foreach (TimelineEvent start in timeline.GetEvents(step))
            {
                if (start is not { MediaCommand: { Kind: MediaCommandKind.Play or MediaCommandKind.PlayFrom } command, ShapeId: { } id }
                    || !frames.TryGetValue(id, out MediaFrame? frame)
                    || frame.Playback.PlayAcrossSlides > 1)
                {
                    continue;
                }

                TimeSpan? duration = DurationOf(frame, command);
                media.Add(new SlideMediaTime(ElementRef.Of(frame), duration));
                TimeSpan end = Capped(start.Offset) + (duration ?? TimeSpan.Zero);
                last = end > last ? end : last;
            }

            animation += effects;
            mediaTime += last - effects;
        }

        return new SlideTimeEstimate(ElementRef.Of(slide), speaking, timeline.Transition.Duration, animation, mediaTime, media.AsReadOnly());
    }

    private static TimeSpan Capped(TimeSpan time)
    {
        return time < s_longest ? time : s_longest;
    }

    private static TimeSpan? DurationOf(MediaFrame frame, MediaCommand command)
    {
        if (frame.Source.EmbeddedAsset is not { } asset || (asset.Probe?.Duration ?? asset.Duration) is not { } whole || whole > s_longest)
        {
            return null;
        }

        // The position of the command counts from the trimmed start.
        TimeSpan played = whole - frame.Trim.Start - frame.Trim.End - TimeSpan.FromSeconds(Math.Min(command.Seconds, s_longest.TotalSeconds));
        return played > TimeSpan.Zero ? Capped(played) : TimeSpan.Zero;
    }
}
