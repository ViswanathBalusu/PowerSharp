// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// A point of an animation in fractions of the slide: motion path coordinates and the points of motion and scale behaviors (spec 20
/// section 3.2, FR-ANI-068, FR-ANI-230). The values are <see cref="double"/> so that path strings round-trip at full precision.
/// </summary>
/// <param name="X">The position as a fraction of the slide width; 0.25 is a quarter of the width to the right.</param>
/// <param name="Y">The position as a fraction of the slide height; 0.25 is a quarter of the height down.</param>
public readonly record struct SlidePoint(double X, double Y);
