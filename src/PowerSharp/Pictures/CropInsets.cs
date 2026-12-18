// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Pictures;

/// <summary>
/// The crop of a picture: four insets as <see cref="Ratio"/> values (1/100,000) of the image width and height, the
/// <c>l</c>, <c>t</c>, <c>r</c> and <c>b</c> of <c>a:srcRect</c> (spec 14 section 3.3, chapter 10 FR-FMT-055). The default
/// value is <see cref="None"/>, an uncropped picture.
/// </summary>
/// <remarks>
/// A positive inset crops inward; a negative inset pads the image outward with transparency. Insets are stored exactly as
/// given and are not clamped, so a file round-trips unchanged. The crop of a picture frame is the
/// <see cref="Formatting.PictureFill.SourceRect"/> of its fill; <see cref="ToRelativeRect"/> and <see cref="FromRelativeRect"/>
/// convert between the two.
/// </remarks>
/// <param name="Left">The part of the image width cut from the left.</param>
/// <param name="Top">The part of the image height cut from the top.</param>
/// <param name="Right">The part of the image width cut from the right.</param>
/// <param name="Bottom">The part of the image height cut from the bottom.</param>
public readonly record struct CropInsets(Ratio Left, Ratio Top, Ratio Right, Ratio Bottom)
{
    /// <summary>The crop with zero insets on every side, an uncropped picture. Equal to <see langword="default"/>.</summary>
    public static readonly CropInsets None = new(Ratio.Zero, Ratio.Zero, Ratio.Zero, Ratio.Zero);

    /// <summary>Gets a value that tells whether all four insets are zero.</summary>
    public bool IsNone => Left.Units == 0 && Top.Units == 0 && Right.Units == 0 && Bottom.Units == 0;

    /// <summary>Creates a crop from the source rectangle of a picture fill (<c>a:srcRect</c>).</summary>
    /// <param name="rect">The source rectangle.</param>
    /// <returns>The crop with the same four ratios.</returns>
    public static CropInsets FromRelativeRect(RelativeRect rect)
    {
        return new CropInsets(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }

    /// <summary>Converts the crop to the source rectangle of a picture fill (<c>a:srcRect</c>).</summary>
    /// <returns>The relative rectangle with the same four ratios.</returns>
    public RelativeRect ToRelativeRect()
    {
        return new RelativeRect(Left, Top, Right, Bottom);
    }
}
