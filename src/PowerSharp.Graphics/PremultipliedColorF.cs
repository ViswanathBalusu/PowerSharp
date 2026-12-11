// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics;

/// <summary>
/// A <see cref="ColorF"/> whose red, green and blue components have been multiplied by its alpha (IR-DLS-002). The
/// components are gamma-encoded sRGB, so the product is formed on the encoded values, as in the reference evaluators and
/// the raster backend. The default value is transparent black.
/// </summary>
/// <remarks>
/// <see cref="ColorFExtensions.Premultiply(ColorF)"/> creates a value and <see cref="ColorFExtensions.Unpremultiply(PremultipliedColorF)"/>
/// converts it back. The constructor stores the components as given; values built by hand are expected to satisfy
/// <c>R, G, B &lt;= A</c> in [0, 1].
/// </remarks>
/// <param name="R">The encoded red component multiplied by <paramref name="A"/>.</param>
/// <param name="G">The encoded green component multiplied by <paramref name="A"/>.</param>
/// <param name="B">The encoded blue component multiplied by <paramref name="A"/>.</param>
/// <param name="A">The alpha in [0, 1].</param>
public readonly record struct PremultipliedColorF(float R, float G, float B, float A);
