// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;

namespace PowerSharp.Export.Web;

/// <summary>
/// Which frames a GIF file has and when each starts (T30.23.02, FR-WEB-301 to FR-WEB-303). A start is the exact time rounded to a hundredth of a second, so that rounding errors do not add up.
/// </summary>
internal sealed class GifFramePlanner
{
    /// <summary>The shortest time of a frame in hundredths of a second. Players show a shorter one for a tenth of a second.</summary>
    public const int ShortestDelay = 2;

    private const long TicksPerUnit = TimeSpan.TicksPerMillisecond * 10;

    private long _start = -ShortestDelay;

    /// <summary>Gets when the last frame ends.</summary>
    public long End { get; private set; }

    /// <summary>Gets the options of the generator that draws the frames.</summary>
    public static FrameGenerationOptions ToFrameOptions(GifExportOptions options)
    {
        return new FrameGenerationOptions
        {
            FramesPerSecond = options.TransitionFramesPerSecond,
            FrameSize = options.FrameSize,
            AnimateShapes = options.AnimateShapes,
            IncludeHiddenSlides = options.IncludeHiddenSlides,
            DefaultSlideDuration = options.DefaultSlideDuration,
            ClickStepDuration = options.ClickStepDuration,
            Pages = options.Pages,
            Rendering = options.Rendering,
            ExtendsPage = true,
        };
    }

    /// <summary>Gets the size of the frames.</summary>
    public static PixelSize GetFrameSize(Presentation presentation, GifExportOptions options)
    {
        if (options.FrameSize is { } given)
        {
            return given;
        }

        double width = presentation.SlideSize.Width.ToPoints() * 96 / 72;
        double height = presentation.SlideSize.Height.ToPoints() * 96 / 72;
        double longest = Math.Max(width, height);
        double scale = longest > GifExportOptions.LongestDefaultSide ? GifExportOptions.LongestDefaultSide / longest : 1;
        return new PixelSize(Pixels(width * scale), Pixels(height * scale));

        static int Pixels(double side)
        {
            return Math.Max(1, (int)Math.Round(side, MidpointRounding.AwayFromZero));
        }
    }

    /// <summary>Gets when the next frame starts, in hundredths of a second.</summary>
    /// <param name="time">The exact time.</param>
    /// <param name="duration">How long it is shown.</param>
    public long Next(TimeSpan time, TimeSpan duration)
    {
        // A last frame that would be too short takes its time from the frame before it, as far as that has some to spare.
        long end = Round(time + duration);
        _start = Math.Max(Math.Min(Round(time), end - ShortestDelay), _start + ShortestDelay);
        End = Math.Max(end, _start + ShortestDelay);
        return _start;
    }

    private static long Round(TimeSpan time)
    {
        return (time.Ticks + (TicksPerUnit / 2)) / TicksPerUnit;
    }
}
