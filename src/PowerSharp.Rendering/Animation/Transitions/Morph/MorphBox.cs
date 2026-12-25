// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Animation;

/// <summary>Where a shape is on a slide: its center, its size before it is turned, its clockwise angle in radians, and whether it is mirrored before that.</summary>
internal readonly record struct MorphBox(double X, double Y, double Width, double Height, double Angle, bool FlipsX, bool FlipsY)
{
    /// <summary>Gets the box of a shape.</summary>
    /// <param name="transform">The matrix from its local box to the slide, which turns and mirrors it but does not skew it.</param>
    /// <param name="size">The size of its local box.</param>
    internal static MorphBox Of(Matrix3x2 transform, SizeF size)
    {
        var center = Vector2.Transform(new Vector2(size.Width / 2, size.Height / 2), transform);
        bool isMirrored = transform.GetDeterminant() < 0;
        double sign = isMirrored ? -1 : 1;
        double angle = DeterministicMath.Atan2(sign * transform.M12, sign * transform.M11);
        return new MorphBox(center.X, center.Y, size.Width, size.Height, angle, isMirrored, FlipsY: false);
    }

    /// <summary>Gets the box at a part of the way: center and size run in straight lines and the angle takes the shorter arc (FR-ANI-571).</summary>
    /// <returns>The box, mirrored as <paramref name="from"/>, and as <paramref name="to"/>.</returns>
    internal static (MorphBox Outgoing, MorphBox Incoming) Between(MorphBox from, MorphBox to, double s)
    {
        double turn = Shorter(to.Angle - from.Angle);
        if (from.FlipsX != to.FlipsX && Math.Abs(turn) > Math.PI / 2)
        {
            // To mirror left and right and turn by 180 degrees is to mirror top and bottom. The way with the smaller turn counts.
            to = to with { Angle = to.Angle + Math.PI, FlipsX = !to.FlipsX, FlipsY = !to.FlipsY };
            turn = Shorter(to.Angle - from.Angle);
        }

        var box = new MorphBox(Mix(from.X, to.X, s), Mix(from.Y, to.Y, s), Mix(from.Width, to.Width, s), Mix(from.Height, to.Height, s), from.Angle + (turn * s), from.FlipsX, from.FlipsY);
        return (box, box with { FlipsX = to.FlipsX, FlipsY = to.FlipsY });
    }

    /// <summary>Gets the size of the local box.</summary>
    internal SizeF Size => new((float)Width, (float)Height);

    /// <summary>Gets the matrix from the local box to the slide.</summary>
    internal Matrix3x2 ToMatrix()
    {
        (double sin, double cos) = DeterministicMath.SinCos(Angle);
        double x = FlipsX ? -1 : 1;
        double y = FlipsY ? -1 : 1;
        double m11 = x * cos;
        double m12 = x * sin;
        double m21 = -y * sin;
        double m22 = y * cos;
        return new Matrix3x2(
            (float)m11,
            (float)m12,
            (float)m21,
            (float)m22,
            (float)(X - (Width / 2 * m11) - (Height / 2 * m21)),
            (float)(Y - (Width / 2 * m12) - (Height / 2 * m22)));
    }

    /// <summary>Gets the matrix that takes what fills one box to another one.</summary>
    internal static Matrix3x2 Stretch(MorphBox from, MorphBox to)
    {
        var scale = Matrix3x2.CreateScale(from.Width > 0 ? (float)(to.Width / from.Width) : 1, from.Height > 0 ? (float)(to.Height / from.Height) : 1);
        return Matrix3x2.Invert(from.ToMatrix(), out Matrix3x2 local) ? local * scale * to.ToMatrix() : Matrix3x2.Identity;
    }

    /// <summary>Gets the matrix that takes the center and the direction of one box to those of another one, without a change of size.</summary>
    internal static Matrix3x2 Move(MorphBox from, MorphBox to)
    {
        MorphBox own = @from with { FlipsX = false, FlipsY = false };
        return Stretch(own, own with { X = to.X, Y = to.Y, Angle = to.Angle });
    }

    internal static double Mix(double from, double to, double s)
    {
        return from + ((to - from) * s);
    }

    private static double Shorter(double angle)
    {
        double turn = Math.IEEERemainder(angle, 2 * Math.PI);
        return turn;
    }
}
