// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>Changes the trim and the fades of a sound or video, in milliseconds; what is left out stays (FR-MED-412).</summary>
public sealed record SetMediaTrimOperation() : DeckOperation("setMediaTrim")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the time left out at the start.</summary>
    public long? Start { get; init; }

    /// <summary>Gets the time left out at the end, counted back from the end.</summary>
    public long? End { get; init; }

    /// <summary>Gets the length of the fade at the start.</summary>
    public long? FadeIn { get; init; }

    /// <summary>Gets the length of the fade at the end.</summary>
    public long? FadeOut { get; init; }
}

internal static class SetMediaTrimOperations
{
    public static void Validate(SetMediaTrimOperation operation, ValidationContext context)
    {
        if (!MediaTargets.TryFrame(context, operation.Target, out MediaFrame? frame))
        {
            return;
        }

        TimeSpan? duration = MediaTargets.DurationOf(frame);
        bool ok = MediaTargets.CheckTime(context, operation.Start, duration, "/start");
        ok &= MediaTargets.CheckTime(context, operation.End, duration, "/end");
        _ = MediaTargets.CheckTime(context, operation.FadeIn, duration, "/fadeIn");
        _ = MediaTargets.CheckTime(context, operation.FadeOut, duration, "/fadeOut");
        if (ok)
        {
            MediaTrim trim = TrimOf(operation, frame.Trim);
            MediaTargets.CheckTrim(context, trim.Start, trim.End, duration, "/end");
        }
    }

    public static void Apply(SetMediaTrimOperation operation, ApplyContext context)
    {
        MediaFrame frame = context.ResolveTarget<MediaFrame>(operation.Target);
        context.ReportChanged(ElementRef.Of(frame));
        frame.Trim = TrimOf(operation, frame.Trim);
        MediaFade fade = frame.Fade;
        frame.Fade = new MediaFade(
            operation.FadeIn is { } fadeIn ? MediaTargets.Milliseconds(fadeIn) : fade.In,
            operation.FadeOut is { } fadeOut ? MediaTargets.Milliseconds(fadeOut) : fade.Out);
    }

    private static MediaTrim TrimOf(SetMediaTrimOperation operation, MediaTrim current)
    {
        return new MediaTrim(
            operation.Start is { } start ? MediaTargets.Milliseconds(start) : current.Start,
            operation.End is { } end ? MediaTargets.Milliseconds(end) : current.End);
    }
}
