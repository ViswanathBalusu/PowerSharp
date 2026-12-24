// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Conversion;

/// <summary>Where the picture of a frame comes from.</summary>
internal enum FramePictureSource
{
    /// <summary>A service of the save drew it.</summary>
    Snapshot = 0,

    /// <summary>The file that was read has it for programs that do not know the frame.</summary>
    Fallback = 1,

    /// <summary>The model has it, as the poster of a zoom or a 3D model.</summary>
    Preview = 2,
}

/// <summary>A picture that stands for a shape that a format has no form for.</summary>
/// <param name="Fill">The picture as a fill, when an image of the presentation has it; <see langword="null"/> when <paramref name="Data"/> has the bytes.</param>
/// <param name="Data">The bytes of a picture that no image of the presentation has.</param>
/// <param name="Area">Where the picture is relative to the frame, when that is not the frame: the distances of its sides, negative ones outside.</param>
/// <param name="Source">Where it comes from.</param>
internal sealed record FramePicture(PictureFill? Fill, ReadOnlyMemory<byte> Data, RelativeRect? Area, FramePictureSource Source);
