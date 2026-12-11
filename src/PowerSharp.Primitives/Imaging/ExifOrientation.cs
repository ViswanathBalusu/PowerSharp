// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Imaging;

/// <summary>
/// The orientation an image asks to be displayed in; the values of the Exif and TIFF <c>Orientation</c> tag
/// (spec 14 section 3.4).
/// </summary>
public enum ExifOrientation
{
    /// <summary>The image carries no orientation, or states a value outside 1 to 8.</summary>
    Unspecified = 0,

    /// <summary>The stored rows and columns are the display rows and columns.</summary>
    Normal = 1,

    /// <summary>Mirrored left to right.</summary>
    FlipHorizontal = 2,

    /// <summary>Rotated by 180 degrees.</summary>
    Rotate180 = 3,

    /// <summary>Mirrored top to bottom.</summary>
    FlipVertical = 4,

    /// <summary>Mirrored about the main diagonal (top-left to bottom-right).</summary>
    Transpose = 5,

    /// <summary>Displayed after a rotation of 90 degrees clockwise.</summary>
    Rotate90 = 6,

    /// <summary>Mirrored about the anti-diagonal (top-right to bottom-left).</summary>
    Transverse = 7,

    /// <summary>Displayed after a rotation of 270 degrees clockwise (90 degrees anticlockwise).</summary>
    Rotate270 = 8,
}
