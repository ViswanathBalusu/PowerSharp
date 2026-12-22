// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Pictures;

/// <summary>What <see cref="Shapes.ShapeCollection.AddPicture"/> does with a JPEG image that carries an Exif orientation (spec 14 section 6.4.9).</summary>
public enum ImageOrientationMode
{
    /// <summary>The frame is rotated and flipped so that the picture shows upright; the image bytes stay.</summary>
    BakeIntoFrame,

    /// <summary>The pixels are turned upright and encoded again; this needs <see cref="AddPictureOptions.Transcoder"/>.</summary>
    ReencodePixels,

    /// <summary>The orientation is not applied.</summary>
    Ignore,
}

/// <summary>The options of <see cref="Shapes.ShapeCollection.AddPicture"/> and <see cref="Shapes.ShapeCollection.InsertPicture"/>.</summary>
public sealed record AddPictureOptions
{
    /// <summary>Gets what is done with the Exif orientation; <see cref="ImageOrientationMode.BakeIntoFrame"/> by default.</summary>
    public ImageOrientationMode Orientation { get; init; }

    /// <summary>Gets the service that <see cref="ImageOrientationMode.ReencodePixels"/> turns the pixels with, or <see langword="null"/>.</summary>
    public IImageTranscoder? Transcoder { get; init; }

    internal static AddPictureOptions Default { get; } = new();
}
