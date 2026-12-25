// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <content>Changing the slide size by a mode.</content>
public sealed partial class Presentation
{
    /// <summary>Changes the size of the slides and brings the content of the slides, layouts and masters to it (FR-ENH-120). Notes and handouts stay.</summary>
    /// <param name="size">The new size; width and height are each from 914,400 to 51,206,400 EMU.</param>
    /// <param name="mode">How the content follows.</param>
    /// <remarks>The call is one change that undo takes back as a whole.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is out of range, or the preset or <paramref name="mode"/> is not a member of its enumeration.</exception>
    /// <exception cref="NotSupportedException"><paramref name="mode"/> is <see cref="SlideResizeMode.Reflow"/>, which measures text: use <c>ReflowSlides</c> of <c>PowerSharp.Rendering</c>.</exception>
    public void ResizeSlides(SlideSize size, SlideResizeMode mode)
    {
        ModelProperty.ThrowIfUndefined(mode, nameof(mode));
        switch (mode)
        {
            case SlideResizeMode.Scale:
                SetSlideSize(size, SlideSizeScaling.Maximize);
                break;
            case SlideResizeMode.Fit:
                SetSlideSize(size, SlideSizeScaling.EnsureFit);
                break;
            case SlideResizeMode.Stretch:
                if (!SlideSize.IsSlideExtent(size.Width) || !SlideSize.IsSlideExtent(size.Height))
                {
                    throw new ArgumentOutOfRangeException(nameof(size), size, "The width and height of a slide are each from 914400 to 51206400 EMU.");
                }

                ModelProperty.ThrowIfUndefined(size.Preset, nameof(size));
                StretchSlides(size);
                break;
            default:
                throw new NotSupportedException("Reflow measures text. Use ReflowSlides of the package PowerSharp.Rendering, or the mode Scale, Fit or Stretch.");
        }
    }
}
