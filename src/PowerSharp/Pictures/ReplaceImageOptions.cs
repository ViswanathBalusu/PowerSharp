// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Pictures;

/// <summary>How a new image of <see cref="PictureFrame.ReplaceImage"/> takes the frame of the old one (spec 14 FR-IMG-117).</summary>
public enum ReplaceImageFit
{
    /// <summary>The image is cropped to fill the frame around the focal point.</summary>
    Cover,

    /// <summary>The whole image is shown inside the frame, with a negative crop.</summary>
    Contain,

    /// <summary>The crop is cleared and the image is stretched over the frame.</summary>
    Stretch,

    /// <summary>The crop fractions stay as they are.</summary>
    KeepCrop,
}

/// <summary>The options of <see cref="PictureFrame.ReplaceImage"/>.</summary>
public sealed record ReplaceImageOptions
{
    /// <summary>Gets how the image takes the frame; <see cref="ReplaceImageFit.Cover"/> by default.</summary>
    public ReplaceImageFit Fit { get; init; }

    /// <summary>Gets the point that <see cref="ReplaceImageFit.Cover"/> keeps in view; the centre when <see langword="null"/>.</summary>
    public FocalPoint? Focus { get; init; }
}
