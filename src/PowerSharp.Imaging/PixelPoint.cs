// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>
/// A position in the grid of whole pixels of an image or a canvas, for example where <see cref="GifWriter.AddFrame"/> places a frame
/// (spec 14 section 3.5). Row 0 is the top row.
/// </summary>
/// <param name="X">The column.</param>
/// <param name="Y">The row.</param>
public readonly record struct PixelPoint(int X, int Y);
