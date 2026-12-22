// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Media;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// Reads and writes the playback of media in the timing of the page (FR-ANI-113): the settings are on the media node, and the start is an effect of the main sequence or of the sequence that a click
/// on the frame starts. The markup is the one that PowerPoint writes (corpus/animation/timing/README.md).
/// </summary>
internal sealed class MediaPlaybackTiming : IMediaTimingService
{
    /// <summary>The number of slides that PowerPoint writes for a sound that goes on to the end.</summary>
    private const uint AllSlides = 999;

    private const int PlayPreset = 1;
    private const int TogglePreset = 2;

    private MediaPlaybackTiming()
    {
    }

    /// <summary>Gets the service. It has no state.</summary>
    public static MediaPlaybackTiming Instance { get; } = new();

    /// <inheritdoc/>
    public MediaPlayback GetPlayback(MediaFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (PageOf(frame) is not { } page || SlideTiming.Of(page) is not { RootOrNull: not null } timing)
        {
            return MediaPlayback.Default;
        }

        uint id = frame.Id;
        MediaTimeNode? media = FindMedia(timing, id);
        List<Call> calls = CallsOf(timing, id);
        if (media is null)
        {
            return calls.Count == 0 ? MediaPlayback.Default : MediaPlayback.Default with { Start = StartOf(null, calls) };
        }

        return new MediaPlayback(
            StartOf(media, calls),
            new MediaVolume(media.Volume ?? MediaPlayback.Default.Volume.Level, media.Mute == true),
            media.Timing.RepeatCount?.IsIndefinite == true,
            media.Timing.Fill == TimeNodeFill.Remove,
            media.ShowWhenStopped == false,
            media.NumberOfSlides is not { } slides ? 1 : slides >= AllSlides ? int.MaxValue : (int)slides,
            media.FullScreen == true);
    }

    /// <inheritdoc/>
    public void SetPlayback(MediaFrame frame, MediaPlayback playback)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(playback);
        SlideBase page = PageOf(frame) ?? throw new InvalidOperationException("The playback is in the timing of a page, and the frame is on none.");
        var existing = SlideTiming.Of(page);
        existing?.ThrowIfReadOnly();
        MediaPlayback current = GetPlayback(frame);
        MediaTimeNode? media = existing is null ? null : FindMedia(existing, frame.Id);
        if (media is not null && current == playback)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(page);
        SlideTiming timing = existing ?? Create(page);
        bool isNew = media is null;
        if (media is null)
        {
            media = CanonicalNodes.Media(frame.MediaKind == MediaKind.Video ? MediaNodeKind.Video : MediaNodeKind.Audio, frame.Id);
            timing.Root.Children.Add(media);
        }

        SetSettings(media, playback, isNew);
        if (playback.Start != MediaStart.Custom && (isNew || playback.Start != current.Start))
        {
            SetStart(timing, frame, playback.Start);
        }
    }

    /// <inheritdoc/>
    public bool IsNarration(MediaFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return PageOf(frame) is { } page && SlideTiming.Of(page) is { } timing && FindMedia(timing, frame.Id)?.IsNarration == true;
    }

    private static SlideBase? PageOf(MediaFrame frame)
    {
        return frame.HasId ? frame.FindAncestor<SlideBase>() : null;
    }

    private static SlideTiming Create(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.GetOrCreateTiming(),
            SlideLayout layout => layout.GetOrCreateTiming(),
            SlideMaster master => master.GetOrCreateTiming(),
            _ => throw new InvalidOperationException("The page has no timing."),
        };
    }

    private static MediaTimeNode? FindMedia(SlideTiming timing, uint id)
    {
        return timing.RootOrNull is { } root ? EffectNodes.NodesOf(root).OfType<MediaTimeNode>().FirstOrDefault(node => EffectNodes.ShapeOf(node.Target) == id) : null;
    }

    // The effects that do nothing but send a command that starts the media.
    private static List<Call> CallsOf(SlideTiming timing, uint id)
    {
        SequenceTimeNode? main = CanonicalNodes.FindMainSequence(timing);
        SequenceTimeNode? own = CanonicalNodes.FindInteractiveSequence(timing, id);
        var calls = new List<Call>();
        foreach (TimeNode effect in EffectNodes.Of(timing))
        {
            if (effect.ChildrenOrNull is not { Count: 1 } children
                || children[0] is not CommandBehavior call
                || EffectNodes.ShapeOf(call.GetEffectiveTarget()) != id
                || !call.TryGetMediaCommand(out MediaCommand command)
                || command.Kind is not (MediaCommandKind.Play or MediaCommandKind.PlayFrom or MediaCommandKind.TogglePause))
            {
                continue;
            }

            SequenceTimeNode? sequence = SequenceOf(effect);
            bool isToggle = command.Kind == MediaCommandKind.TogglePause;
            CallPlace place = sequence is not null && ReferenceEquals(sequence, own) ? CallPlace.Own : sequence is not null && ReferenceEquals(sequence, main) ? CallPlace.Main : CallPlace.Other;

            // Outside of the click on the frame, a pause does not start the media.
            if (!isToggle || place == CallPlace.Own)
            {
                calls.Add(new Call(effect, place, isToggle));
            }
        }

        return calls;
    }

    private static SequenceTimeNode? SequenceOf(TimeNode node)
    {
        for (ModelNode? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is SequenceTimeNode sequence)
            {
                return sequence;
            }
        }

        return null;
    }

    private static MediaStart StartOf(MediaTimeNode? media, List<Call> calls)
    {
        Call[] main = [.. calls.Where(static call => call.Place == CallPlace.Main)];
        if (main.Length > 1 || calls.Exists(static call => call.Place == CallPlace.Other))
        {
            return MediaStart.Custom;
        }

        if (main.Length == 1)
        {
            return main[0].Effect.Timing.NodeType == TimeNodeType.ClickEffect ? MediaStart.InClickSequence : MediaStart.Automatically;
        }

        if (calls.Count > 0)
        {
            return MediaStart.WhenClicked;
        }

        return media?.Timing.StartConditionsOrNull is { Count: > 0 } conditions && conditions[0].Event is null && !conditions[0].EffectiveDelay.IsIndefinite ? MediaStart.Automatically : MediaStart.Custom;
    }

    private static void SetSettings(MediaTimeNode media, MediaPlayback playback, bool isNew)
    {
        if (isNew || (media.Volume ?? MediaPlayback.Default.Volume.Level) != playback.Volume.Level)
        {
            media.Volume = playback.Volume.Level;
        }

        if ((media.Mute == true) != playback.Volume.Muted)
        {
            media.Mute = playback.Volume.Muted ? true : null;
        }

        if ((media.Timing.RepeatCount?.IsIndefinite == true) != playback.Loop)
        {
            media.Timing.RepeatCount = playback.Loop ? RepeatCount.Indefinite : null;
        }

        if ((media.Timing.Fill == TimeNodeFill.Remove) != playback.Rewind)
        {
            media.Timing.Fill = playback.Rewind ? TimeNodeFill.Remove : TimeNodeFill.Hold;
        }

        if ((media.ShowWhenStopped == false) != playback.HideWhenNotPlaying)
        {
            media.ShowWhenStopped = playback.HideWhenNotPlaying ? false : null;
        }

        uint slides = (uint)Math.Min(playback.PlayAcrossSlides, AllSlides);
        if (Math.Min(media.NumberOfSlides ?? 1, AllSlides) != slides)
        {
            media.NumberOfSlides = slides == 1 ? null : slides;
        }

        if ((media.FullScreen == true) != playback.FullScreen)
        {
            media.FullScreen = playback.FullScreen ? true : null;
        }
    }

    // A video always has the click that pauses it, a sound only the one that starts it.
    private static void SetStart(SlideTiming timing, MediaFrame frame, MediaStart start)
    {
        uint id = frame.Id;
        bool isVideo = frame.MediaKind == MediaKind.Video;
        int index = -1;
        foreach (Call call in CallsOf(timing, id))
        {
            if (call.Place == CallPlace.Own && (isVideo || start == MediaStart.WhenClicked))
            {
                continue;
            }

            if (call.Place == CallPlace.Main && call.Effect.Parent?.Parent is TimeNode clickGroup && clickGroup.Parent is SequenceTimeNode sequence)
            {
                // Where the effect was: its click group is gone when it was alone, and stays before the place otherwise.
                index = sequence.Children.IndexOf(clickGroup) + 1;
                EffectNodes.Remove(timing, call.Effect);
                index -= clickGroup.Parent is null ? 1 : 0;
            }
            else
            {
                EffectNodes.Remove(timing, call.Effect);
            }
        }

        TimeValue duration = frame.KnownDuration is { } known ? TimeValue.FromMilliseconds((uint)Math.Clamp(known.TotalMilliseconds, 1, TimeValue.MaxMilliseconds)) : TimeValue.FromMilliseconds(1);
        if (start != MediaStart.WhenClicked)
        {
            SequenceTimeNode main = CanonicalNodes.MainSequence(timing);
            int place = index < 0 ? main.Children.Count : Math.Min(index, main.Children.Count);
            ParallelTimeNode play = CanonicalNodes.MediaCall(id, PlayPreset, "playFrom(0.0)", duration);
            if (start == MediaStart.InClickSequence)
            {
                CanonicalNodes.InsertClickGroup(main, place, play);
            }
            else
            {
                CanonicalNodes.InsertAfter(main, place, play);
            }
        }

        if ((isVideo || start == MediaStart.WhenClicked) && !CallsOf(timing, id).Exists(static call => call.Place == CallPlace.Own))
        {
            SequenceTimeNode own = CanonicalNodes.InteractiveSequence(timing, id);
            CanonicalNodes.InsertClickGroup(
                own,
                own.Children.Count,
                isVideo ? CanonicalNodes.MediaCall(id, TogglePreset, "togglePause", TimeValue.FromMilliseconds(1)) : CanonicalNodes.MediaCall(id, PlayPreset, "playFrom(0.0)", duration));
        }
    }

    private enum CallPlace
    {
        Main,
        Own,
        Other,
    }

    private readonly record struct Call(TimeNode Effect, CallPlace Place, bool IsToggle);
}
