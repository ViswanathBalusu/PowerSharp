// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Pictures;

/// <summary>How <see cref="Shapes.ShapeCollection.AddPicture"/> places an image in its bounds (spec 14 FR-IMG-118).</summary>
public enum PictureFit
{
    /// <summary>The natural size, scaled down to fit the slide when larger, centred in the bounds or on the slide.</summary>
    Natural,

    /// <summary>The frame takes the aspect of the image and lies inside the bounds, centred.</summary>
    Contain,

    /// <summary>The frame is the bounds and the image is cropped to fill it.</summary>
    Cover,

    /// <summary>The frame is the bounds and the image is stretched over it.</summary>
    Stretch,
}
