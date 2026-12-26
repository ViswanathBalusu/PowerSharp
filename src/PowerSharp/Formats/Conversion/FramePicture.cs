// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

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
internal sealed record FramePicture(PictureFill? Fill, ReadOnlyMemory<byte> Data, RelativeRect? Area, FramePictureSource Source)
{
    /// <summary>Gives the frame of the picture, which can reach beyond that of its shape. The center of a turned shape moves in its own direction.</summary>
    /// <param name="frame">The frame of the shape.</param>
    /// <returns>The frame that <see cref="Area"/> asks for.</returns>
    internal ShapeFrame GetFrame(ShapeFrame frame)
    {
        if (Area is not { } area || area == default)
        {
            return frame;
        }

        double left = area.Left.ToFraction() * frame.Width.Emu;
        double top = area.Top.ToFraction() * frame.Height.Emu;
        double width = frame.Width.Emu - left - (area.Right.ToFraction() * frame.Width.Emu);
        double height = frame.Height.Emu - top - (area.Bottom.ToFraction() * frame.Height.Emu);
        double x = left + ((width - frame.Width.Emu) / 2);
        double y = top + ((height - frame.Height.Emu) / 2);
        x = frame.FlipHorizontal ? -x : x;
        y = frame.FlipVertical ? -y : y;
        (double sin, double cos) = DeterministicMath.SinCos(frame.Rotation.Radians);
        double centerX = frame.X.Emu + (frame.Width.Emu / 2d) + (x * cos) - (y * sin);
        double centerY = frame.Y.Emu + (frame.Height.Emu / 2d) + (x * sin) + (y * cos);
        return new ShapeFrame(
            new Length((long)Math.Round(centerX - (width / 2))),
            new Length((long)Math.Round(centerY - (height / 2))),
            new Length((long)Math.Round(width)),
            new Length((long)Math.Round(height)),
            frame.Rotation,
            frame.FlipHorizontal,
            frame.FlipVertical);
    }
}
