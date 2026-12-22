// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>Fits the root of a diagram into its frame (FR-SMA-182).</summary>
/// <remarks>
/// The frame is the box of the root. Its algorithm scales the content to the box, so nothing is left to scale here; a root with a size of its own gets that size,
/// at most the frame, in the corner of the frame. Its own <c>l</c> and <c>t</c> have no effect in PowerPoint 16.0 build 20625.
/// </remarks>
internal static class FrameFitter
{
    /// <summary>Gets the box of the root.</summary>
    /// <param name="solver">The values of the constraints.</param>
    /// <param name="root">The root.</param>
    /// <param name="width">The width of the frame in millimeters.</param>
    /// <param name="height">The height of the frame.</param>
    internal static (double X, double Y, double Width, double Height) Fit(ConstraintSolver solver, LayoutItem root, double width, double height)
    {
        double boxWidth = width;
        double boxHeight = height;

        // Its constraints can refer to its size, which is that of the frame then.
        solver.Give(root, double.NaN, height);
        boxWidth = SizeOf(ConstraintType.Width, width);
        solver.Give(root, boxWidth, double.NaN);
        boxHeight = SizeOf(ConstraintType.Height, height);
        solver.Give(root, double.NaN, double.NaN);
        return (0, 0, boxWidth, boxHeight);

        double SizeOf(ConstraintType type, double available)
        {
            return solver.IsSet(root, type) ? Math.Clamp(solver.Get(root, type), 0, available) : available;
        }
    }

    /// <summary>Gets the largest box of an aspect ratio in another box.</summary>
    /// <param name="width">The width of the other box.</param>
    /// <param name="height">The height of the other box.</param>
    /// <param name="ratio">Width by height; 0 for the other box itself.</param>
    internal static (double Width, double Height) FitAspect(double width, double height, double ratio)
    {
        return !double.IsFinite(ratio) || ratio <= 0 ? (width, height)
            : width > height * ratio ? (height * ratio, height)
            : (width, width / ratio);
    }
}
