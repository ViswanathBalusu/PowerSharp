// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Media;
using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>What starts media in a slide show.</summary>
public enum MediaStartJson
{
    /// <summary>In the sequence of clicks of the slide.</summary>
    InClickSequence,

    /// <summary>With the slide.</summary>
    Automatically,

    /// <summary>When the frame is clicked.</summary>
    WhenClicked,
}

/// <summary>The playback settings; what is left out stays as it is.</summary>
public sealed record MediaPlaybackJson
{
    /// <summary>Gets what starts the media.</summary>
    [JsonConverter(typeof(MediaStartJsonConverter))]
    public MediaStartJson? Start { get; init; }

    /// <summary>Gets the volume: a number from 0 to 1, or mute, low, medium or loud.</summary>
    public MediaVolumeJson? Volume { get; init; }

    /// <summary>Gets whether the media starts again at its end.</summary>
    public bool? Loop { get; init; }

    /// <summary>Gets whether it returns to its start after playing.</summary>
    public bool? Rewind { get; init; }

    /// <summary>Gets whether the frame is hidden while the media does not play.</summary>
    public bool? HideWhenNotPlaying { get; init; }

    /// <summary>Gets the number of slides that it plays on, 1 or more, or the string all.</summary>
    public SlideCountJson? PlayAcrossSlides { get; init; }

    /// <summary>Gets whether a video fills the screen.</summary>
    public bool? FullScreen { get; init; }
}

/// <summary>Changes how a sound or video plays in a slide show (FR-MED-411).</summary>
public sealed record SetMediaPlaybackOperation() : DeckOperation("setMediaPlayback")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets what starts the media.</summary>
    [JsonConverter(typeof(MediaStartJsonConverter))]
    public MediaStartJson? Start { get; init; }

    /// <summary>Gets the volume: a number from 0 to 1, or mute, low, medium or loud.</summary>
    public MediaVolumeJson? Volume { get; init; }

    /// <summary>Gets whether the media starts again at its end.</summary>
    public bool? Loop { get; init; }

    /// <summary>Gets whether it returns to its start after playing.</summary>
    public bool? Rewind { get; init; }

    /// <summary>Gets whether the frame is hidden while the media does not play.</summary>
    public bool? HideWhenNotPlaying { get; init; }

    /// <summary>Gets the number of slides that it plays on, 1 or more, or the string all.</summary>
    public SlideCountJson? PlayAcrossSlides { get; init; }

    /// <summary>Gets whether a video fills the screen.</summary>
    public bool? FullScreen { get; init; }

    internal MediaPlaybackJson ToSettings()
    {
        return new MediaPlaybackJson { Start = Start, Volume = Volume, Loop = Loop, Rewind = Rewind, HideWhenNotPlaying = HideWhenNotPlaying, PlayAcrossSlides = PlayAcrossSlides, FullScreen = FullScreen };
    }
}

internal sealed class MediaStartJsonConverter() : JsonStringEnumConverter<MediaStartJson>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class SetMediaPlaybackOperations
{
    public static void Validate(SetMediaPlaybackOperation operation, ValidationContext context)
    {
        if (MediaTargets.TryFrame(context, operation.Target, out MediaFrame? frame))
        {
            Check(context, operation.ToSettings(), frame.MediaKind, string.Empty);
            if (frame.FindAncestor<SlideBase>() is { } page && Animation.SlideTiming.Of(page) is { IsReadOnly: true })
            {
                MediaOperationErrors.OutOfRange(context, string.Empty, "The timing of the slide is beyond a limit of the library and kept as the file has it, so the playback cannot be changed.", "Leave the playback of this frame as it is.");
            }
        }
    }

    public static void Apply(SetMediaPlaybackOperation operation, ApplyContext context)
    {
        MediaFrame frame = context.ResolveTarget<MediaFrame>(operation.Target);
        context.ReportChanged(ElementRef.Of(frame));
        MediaPlaybackApplier.Apply(frame, ChangeOf(operation.ToSettings()));
    }

    public static void Check(ValidationContext context, MediaPlaybackJson settings, MediaKind kind, string pointer)
    {
        if (context.Presentation.MediaTimingService is null)
        {
            MediaOperationErrors.OutOfRange(context, pointer, "Playback is in the timing of the slide, which the host has no service for (IMediaTimingService).", "Leave the playback settings out; they cannot be changed here.");
        }

        if (settings.Volume is { } volume && !TryVolume(volume.Value, out _, out _))
        {
            MediaOperationErrors.OutOfRange(context, pointer + "/volume", "The volume is not a number from 0 to 1 or mute, low, medium or loud.", "Give such a value.");
        }

        if (settings.PlayAcrossSlides is { } across && !TryAcross(across.Value, out _))
        {
            MediaOperationErrors.OutOfRange(context, pointer + "/playAcrossSlides", "playAcrossSlides is not a number of slides of 1 or more, or all.", "Give such a value.");
        }

        if (settings.FullScreen == true && kind != MediaKind.Video)
        {
            MediaOperationErrors.Report(context, MediaOperationErrors.UnsupportedTarget, pointer + "/fullScreen", "Only a video fills the screen.");
        }
    }

    public static MediaPlaybackChange ChangeOf(MediaPlaybackJson settings)
    {
        Ratio? level = null;
        bool? muted = null;
        if (settings.Volume is { } volume)
        {
            _ = TryVolume(volume.Value, out level, out muted);
        }

        int? across = null;
        if (settings.PlayAcrossSlides is { } value && TryAcross(value.Value, out int count))
        {
            across = count;
        }

        MediaStart? start = settings.Start switch
        {
            MediaStartJson.InClickSequence => MediaStart.InClickSequence,
            MediaStartJson.Automatically => MediaStart.Automatically,
            MediaStartJson.WhenClicked => MediaStart.WhenClicked,
            _ => null,
        };
        return new MediaPlaybackChange
        {
            Start = start,
            Volume = level,
            Muted = muted,
            Loop = settings.Loop,
            Rewind = settings.Rewind,
            HideWhenNotPlaying = settings.HideWhenNotPlaying,
            PlayAcrossSlides = across,
            FullScreen = settings.FullScreen,
        };
    }

    // A number sets the level and unmutes; mute keeps the level.
    private static bool TryVolume(JsonElement value, out Ratio? level, out bool? muted)
    {
        level = null;
        muted = false;
        if (value.ValueKind == JsonValueKind.Number)
        {
            double fraction = value.GetDouble();
            if (fraction is < 0 or > 1)
            {
                return false;
            }

            level = Ratio.FromFraction(fraction);
            return true;
        }

        switch (value.ValueKind == JsonValueKind.String ? value.GetString() : null)
        {
            case "mute":
                muted = true;
                return true;
            case "low":
                level = MediaVolume.Low.Level;
                return true;
            case "medium":
                level = MediaVolume.Medium.Level;
                return true;
            case "loud":
                level = MediaVolume.Loud.Level;
                return true;
            default:
                return false;
        }
    }

    private static bool TryAcross(JsonElement value, out int count)
    {
        if (value.ValueKind == JsonValueKind.String && value.ValueEquals("all"))
        {
            count = int.MaxValue;
            return true;
        }

        count = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out count) && count >= 1;
    }
}
