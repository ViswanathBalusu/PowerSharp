// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Pictures;

/// <summary>
/// A region of whole pixels of an image, for <see cref="IImageProcessingService.CropAndRecode"/>: <see cref="X"/> and <see cref="Y"/> are the column and the row of its top-left pixel, where row 0
/// is the top row of the stored image.
/// </summary>
/// <param name="X">The column of the leftmost pixel.</param>
/// <param name="Y">The row of the topmost pixel.</param>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
public readonly record struct ImagePixelRect(int X, int Y, int Width, int Height);
