// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

/// <summary>The place and size of a shape before its rotation (<c>a:off</c> and <c>a:ext</c>).</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal readonly record struct ShapeFrame(Length X, Length Y, Length Width, Length Height);

/// <summary>
/// Resizes a shape to the text rectangle that its text needs (<c>spAutoFit</c>, chapter 12 section 6.13.3, FR-LYT-264). The rules were measured in
/// PowerPoint 16.0 build 20625.
/// </summary>
internal static class ShapeAutofitGeometry
{
    // A side is the required size times a factor from 1 to 6 that is found by halving this range nine times.
    private const double MaxFactor = 6;
    private const int Halvings = 9;
    private const double EmuPerPoint = 12700;

    // Far beyond every slide, and inside the range of Length.
    private const double MaxEmu = int.MaxValue;

    /// <summary>Computes the place and size that a shape has with its text.</summary>
    /// <param name="frame">The place and size that it has.</param>
    /// <param name="isRotated">Whether the shape is rotated, by any angle; it then keeps its center.</param>
    /// <param name="geometry">The geometry, or <see langword="null"/> for a plain rectangle.</param>
    /// <param name="autofit">The result of the layout.</param>
    /// <param name="diagnostics">Receives what is wrong with the geometry.</param>
    /// <param name="cancellationToken">Cancels the evaluation of the geometry.</param>
    internal static ShapeFrame Fit(ShapeFrame frame, bool isRotated, ShapeGeometry? geometry, AutofitResult autofit, DiagnosticsReporter? diagnostics = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(autofit);
        Length width = frame.Width;
        Length height = frame.Height;
        if (autofit.RequiredWidthPt is { } neededWidth)
        {
            width = Find(neededWidth, size => TextRectangleProvider.Get(geometry, size, height, diagnostics, cancellationToken).Width);
        }

        if (autofit.RequiredHeightPt is { } neededHeight)
        {
            height = Find(neededHeight, size => TextRectangleProvider.Get(geometry, width, size, diagnostics, cancellationToken).Height);
        }

        PointF stays = isRotated ? new PointF(0.5f, 0.5f) : autofit.FixedPoint;
        return new ShapeFrame(Move(frame.X, frame.Width, width, stays.X), Move(frame.Y, frame.Height, height, stays.Y), width, height);
    }

    private static Length Find(float neededPt, Func<Length, float> getTextSize)
    {
        double needed = Math.Max(0, (double)neededPt) * EmuPerPoint;
        double low = 1;
        double high = MaxFactor;
        for (int i = 0; i < Halvings; i++)
        {
            double middle = (low + high) / 2;
            if (getTextSize(ToLength(needed * middle)) >= neededPt)
            {
                high = middle;
            }
            else
            {
                low = middle;
            }
        }

        return ToLength(needed * high);
    }

    private static Length ToLength(double emu)
    {
        return new Length((long)Math.Round(Math.Min(emu, MaxEmu), MidpointRounding.AwayFromZero));
    }

    private static Length Move(Length position, Length before, Length after, double stays)
    {
        return new Length(position.Emu + (long)Math.Round((before.Emu - after.Emu) * stays, MidpointRounding.AwayFromZero));
    }
}
