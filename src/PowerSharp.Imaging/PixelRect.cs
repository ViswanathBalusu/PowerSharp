// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>
/// A rectangle of whole pixels in the grid of a <see cref="RasterImage"/>: <see cref="X"/> and <see cref="Y"/> are the column and the
/// row of its top-left pixel (row 0 is the top row), <see cref="Width"/> and <see cref="Height"/> its size in pixels (spec 14
/// section 3.5, <c>ImageProcessor.Crop</c>).
/// </summary>
/// <param name="X">The column of the leftmost pixel.</param>
/// <param name="Y">The row of the topmost pixel.</param>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);
