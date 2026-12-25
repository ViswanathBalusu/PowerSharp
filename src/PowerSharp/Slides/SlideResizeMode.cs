// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>How <see cref="Presentation.ResizeSlides"/> brings the content to a new slide size (spec 40, FR-ENH-120).</summary>
public enum SlideResizeMode
{
    /// <summary>Content is scaled by one factor so that it fills the new size, as <see cref="SlideSizeScaling.Maximize"/> does.</summary>
    Scale = 0,

    /// <summary>Content is scaled by one factor so that all of it fits the new size, as <see cref="SlideSizeScaling.EnsureFit"/> does.</summary>
    Fit = 1,

    /// <summary>Content is scaled by one factor per axis; font sizes, line widths and effect lengths take the smaller one.</summary>
    Stretch = 2,

    /// <summary>Content is laid out again for the new size (FR-ENH-121). It measures text, so it needs <c>PowerSharp.Rendering</c>: <c>ReflowSlides</c>, or the operation <c>resizeSlides</c> with its layout services.</summary>
    Reflow = 3,
}
