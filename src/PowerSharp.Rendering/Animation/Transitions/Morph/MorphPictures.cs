// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Animation;

/// <summary>Finds the picture between those of two matched picture frames (FR-ANI-573).</summary>
internal static class MorphPictures
{
    /// <summary>Gets the picture at a part of the way: the same image with the crop in between.</summary>
    /// <returns>The picture, or <see langword="null"/> when the images or the way they fill the frame differ, so that they are cross-faded.</returns>
    internal static PictureFill? Mix(PictureFill from, PictureFill to, double s)
    {
        if (!Equals(from.Blip, to.Blip) || !Equals(from.Mode, to.Mode) || from.RotateWithShape != to.RotateWithShape)
        {
            return null;
        }

        RelativeRect start = from.SourceRect ?? default;
        RelativeRect end = to.SourceRect ?? default;
        return start == end
            ? to
            : to with { SourceRect = new RelativeRect(Between(start.Left, end.Left), Between(start.Top, end.Top), Between(start.Right, end.Right), Between(start.Bottom, end.Bottom)) };

        Ratio Between(Ratio a, Ratio b)
        {
            return Ratio.FromFraction(MorphBox.Mix(a.ToFraction(), b.ToFraction(), s));
        }
    }
}
