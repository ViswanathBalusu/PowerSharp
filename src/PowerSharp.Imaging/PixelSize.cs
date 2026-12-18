// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>
/// The size of a grid of whole pixels, for example the size of the <see cref="RasterImage"/> that an <see cref="IDisplayListRasterizer"/>
/// is asked to produce (spec 14 section 3.5).
/// </summary>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
public readonly record struct PixelSize(int Width, int Height);
