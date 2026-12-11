// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// One sample of an analytic paint fixture: the color that the paint has at a point, derived from a closed form and not from any
/// implementation (T03.04.06, TR-DLS-005).
/// </summary>
/// <param name="Point">The point in the space of the command that uses the paint (the space that the paint transform maps into).</param>
/// <param name="Expected">The expected color: straight alpha, gamma-encoded sRGB, components in [0, 1].</param>
/// <param name="Tolerance">The largest accepted absolute difference per component for an implementation that works in floating point.</param>
/// <param name="IsBoundary">
/// <see langword="true"/> when the point lies exactly on a discontinuity of the paint (a hard stop, the seam of the repeat mode); the
/// expected color is then the value that the reference evaluator returns and another implementation may legitimately return the color of
/// the other side, so a backend test should skip the sample.
/// </param>
/// <param name="Note">What the sample shows, or <see langword="null"/>.</param>
public sealed record PaintFixtureSample(PointF Point, ColorF Expected, float Tolerance, bool IsBoundary, string? Note);
