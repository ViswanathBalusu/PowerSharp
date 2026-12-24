// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>Which colors the frames of a GIF file share.</summary>
public enum GifPalette
{
    /// <summary>All frames have one palette. The slides are drawn twice, first to choose it. Files are smaller, and colors that few frames have can be less exact.</summary>
    Global,

    /// <summary>Each frame has a palette of its own.</summary>
    PerFrame,
}

/// <summary>How a GIF file shows colors that are not in its palette.</summary>
public enum GifDither
{
    /// <summary>With the nearest color of the palette.</summary>
    None,

    /// <summary>With the error diffusion of Floyd and Steinberg, which keeps gradients smooth.</summary>
    FloydSteinberg,
}

/// <summary>The options of <see cref="GifExport"/> (spec 30 section 3.8, FR-WEB-301 to FR-WEB-306). The record is immutable; change a copy with a <c>with</c> expression.</summary>
public sealed record GifExportOptions
{
    /// <summary>The longest side of a frame without a <see cref="FrameSize"/>.</summary>
    internal const int LongestDefaultSide = 1280;

    /// <summary>The most pixels of a frame.</summary>
    internal const long MaxFramePixels = 64L * 1024 * 1024;

    /// <summary>The longest side of a frame that can be asked for. The rasterizer draws no longer one than twice this.</summary>
    internal const int LongestSide = 16_384;

    /// <summary>Gets the size of the frames, or <see langword="null"/> for that of the slides at 96 dots per inch, made smaller until no side is longer than 1,280 pixels. A side has at most 16,384 pixels, and a frame at most 67,108,864. A slide of another proportion is centered on the color of its background, which is white when it is not one opaque color.</summary>
    public PixelSize? FrameSize { get; init; }

    /// <summary>Gets a value indicating whether hidden slides are shown.</summary>
    public bool IncludeHiddenSlides { get; init; }

    /// <summary>Gets the number of frames per second during transitions and animations, 1 to 50. A slide at rest is one frame.</summary>
    public int TransitionFramesPerSecond { get; init; } = 25;

    /// <summary>Gets how long a slide is shown that has no time after which it advances: above 0, at most a day.</summary>
    public TimeSpan DefaultSlideDuration { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets a value indicating whether the animations of the shapes are shown, and not only the transitions between the slides.</summary>
    public bool AnimateShapes { get; init; }

    /// <summary>Gets how long a slide rests after each click step: above 0, at most a day.</summary>
    public TimeSpan ClickStepDuration { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets how many times the show plays, 0 to 65,535. The default is 0: forever.</summary>
    public int LoopCount { get; init; }

    /// <summary>Gets which colors the frames share.</summary>
    public GifPalette Palette { get; init; } = GifPalette.PerFrame;

    /// <summary>Gets how colors are shown that are not in the palette.</summary>
    public GifDither Dither { get; init; } = GifDither.FloydSteinberg;

    /// <summary>Gets a value indicating whether a frame has only what differs from the frame before it. The file looks the same without it and is larger.</summary>
    public bool OptimizeFrames { get; init; } = true;

    /// <summary>Gets the slides.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets how the slides are drawn, such as the fonts. The layout of the pages and the state of the animations in it are not used.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets the settings that do not change the file: diagnostics and progress.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A value is not allowed; <see cref="ArgumentException.ParamName"/> names the property.</exception>
    public void Validate()
    {
        if (FrameSize is { } size)
        {
            WebOptionsValidation.RequireRange(size.Width, 1, LongestSide, "The width of a frame", nameof(FrameSize));
            WebOptionsValidation.RequireRange(size.Height, 1, LongestSide, "The height of a frame", nameof(FrameSize));
            WebOptionsValidation.RequireRange((long)size.Width * size.Height, 1, MaxFramePixels, "The number of pixels of a frame", nameof(FrameSize));
        }

        WebOptionsValidation.RequireGifTransitionRate(TransitionFramesPerSecond, nameof(TransitionFramesPerSecond));
        WebOptionsValidation.RequireRange(LoopCount, 0, ushort.MaxValue, "The loop count", nameof(LoopCount));
        WebOptionsValidation.RequireDefined(Palette, nameof(Palette));
        WebOptionsValidation.RequireDefined(Dither, nameof(Dither));
        WebOptionsValidation.RequireNotNull(Runtime, nameof(Runtime));

        // The rest is checked where it is used.
        GifFramePlanner.ToFrameOptions(this).Validate();
    }
}
