// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <summary>Draws a plain slide: the same scene as an image export, with a clock that stands still, so that the same slide gives the same bytes (FR-AGT-160).</summary>
/// <param name="limits">The limit of pixels.</param>
/// <param name="cache">Where drawn images are kept, or <see langword="null"/>.</param>
internal sealed class SlideRenderer(AgentHostLimits limits, IRenderCacheStore? cache)
{
    internal VisionRenderOptions OptionsFor(Presentation deck, SlideImageOptions options, TimeProvider clock, MarkScope scope = MarkScope.TopLevelShapes)
    {
        var slide = new SizeF((float)deck.SlideSize.Width.ToPoints(), (float)deck.SlideSize.Height.ToPoints());
        var sizing = ImageSizing.Fit(options, slide, limits.MaxCanvasPixels);
        return new VisionRenderOptions
        {
            MaxLongEdge = sizing.LongEdge,
            MaxPixels = sizing.MaxPixels,
            Format = options.Format,
            Marks = false,
            MarkScope = scope,
            Render = new RenderOptions { Time = clock, Cache = cache },
        };
    }
}

/// <summary>
/// A clock that stands still in the time zone of another one. A date on a slide shows the day on which the host has loaded the deck: otherwise the image of a slide would change
/// without a change of the slide.
/// </summary>
internal sealed class StoppedClock(TimeProvider clock) : TimeProvider
{
    private readonly DateTimeOffset _now = clock.GetUtcNow();

    public override TimeZoneInfo LocalTimeZone => clock.LocalTimeZone;

    public override DateTimeOffset GetUtcNow()
    {
        return _now;
    }
}
