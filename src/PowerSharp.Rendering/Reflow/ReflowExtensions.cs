// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Rendering.Text;

namespace PowerSharp.Rendering.Reflow;

/// <summary>Lays a deck out for another slide size (spec 40 FR-ENH-121).</summary>
public static class ReflowExtensions
{
    /// <summary>
    /// Changes the size of the slides and lays the content of the slides, layouts and masters out for it, instead of scaling it as <see cref="Presentation.ResizeSlides"/> does: placeholders follow those
    /// of the layouts, other shapes keep their distance to the nearest edges, text keeps its size and is fitted where it has less room. Notes and handouts stay.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="size">The new size; width and height are each from 914,400 to 51,206,400 EMU.</param>
    /// <param name="cancellationToken">Cancels before the first change. Later the call goes on to its end, so that no deck stays half changed.</param>
    /// <returns>What was done, and the shapes that then lie outside the slide or over a placeholder.</returns>
    /// <remarks>The call is one change that undo takes back as a whole. The text is measured with the fonts that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>) and those that the presentation embeds.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is out of range, or the preset is not a member of its enumeration.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled before the first change.</exception>
    public static ReflowReport ReflowSlides(this Presentation presentation, SlideSize size, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return ReflowPass.Reflow(presentation, size, SharedFonts.For(presentation, null), cancellationToken);
    }
}
