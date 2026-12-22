// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Media;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>The targets and times that the media operations share.</summary>
internal static class MediaTargets
{
    public static bool TryFrame<TFrame>(ValidationContext context, string target, [NotNullWhen(true)] out TFrame? frame)
        where TFrame : MediaFrame
    {
        frame = null;
        if (!context.TryResolveTarget(target, "/target", out Shape? shape))
        {
            return false;
        }

        frame = shape as TFrame;
        if (frame is null)
        {
            MediaOperationErrors.Report(
                context,
                MediaOperationErrors.UnsupportedTarget,
                "/target",
                "The target is a " + shape.Kind + ".",
                ElementRef.Of(shape).ToString(),
                [typeof(TFrame) == typeof(VideoFrame) ? "video" : "audio or video"],
                shape.Kind.ToString());
        }

        return frame is not null;
    }

    public static TimeSpan? DurationOf(MediaFrame frame)
    {
        return frame.Source.EmbeddedAsset is { } asset ? asset.Duration ?? asset.Probe?.Duration : null;
    }

    public static TimeSpan Milliseconds(long value)
    {
        return TimeSpan.FromTicks(value * TimeSpan.TicksPerMillisecond);
    }

    /// <summary>Checks one time in milliseconds against zero and the duration, when it is known (PSA1503).</summary>
    public static bool CheckTime(ValidationContext context, long? value, TimeSpan? duration, string pointer)
    {
        if (value is not { } time || (time >= 0 && time <= uint.MaxValue && (duration is not { } length || Milliseconds(time) <= length)))
        {
            return true;
        }

        MediaOperationErrors.Report(context, MediaOperationErrors.TimeOutOfRange, pointer, Known(duration), expected: ["0 or more, within the media"], found: time.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return false;
    }

    /// <summary>Checks that what is trimmed from both ends is not more than the media has.</summary>
    public static void CheckTrim(ValidationContext context, TimeSpan start, TimeSpan end, TimeSpan? duration, string pointer)
    {
        if (duration is { } length && start + end > length)
        {
            MediaOperationErrors.Report(context, MediaOperationErrors.TimeOutOfRange, pointer, "The start and the end together are longer than the media. " + Known(duration));
        }
    }

    private static string? Known(TimeSpan? duration)
    {
        return duration is { } length
            ? "The media lasts " + ((long)length.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms."
            : null;
    }
}
