// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The view of the presentation's slide order that a <see cref="Slide"/> reads its <see cref="Slide.Index"/> and
/// <see cref="Slide.Number"/> from. The presentation's <see cref="SlideCollection"/> provides it to the slides it holds
/// (T07.01.02), with the first slide number of <see cref="Presentation.FirstSlideNumber"/> (T07.01.04).
/// Tests inject their own order, which keeps the derivation of <c>Number</c> in one place.
/// </summary>
internal interface ISlidePositions
{
    /// <summary>Gets the first slide number of the presentation (<c>firstSlideNum</c>, default 1; a loaded value is kept as read).</summary>
    int FirstSlideNumber { get; }

    /// <summary>Returns the zero-based position of <paramref name="slide"/> in the presentation's slides.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The position, or -1 when the slide is not one of the presentation's slides.</returns>
    int IndexOf(Slide slide);
}
