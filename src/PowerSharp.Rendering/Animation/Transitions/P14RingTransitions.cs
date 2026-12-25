// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws ripple and honeycomb (FR-ANI-542). The bending of the pages in the wave is left out.</summary>
internal static class P14RingTransitions
{
    /// <summary>The width of the wave as a part of the way from its origin to the farthest corner.</summary>
    internal const double WaveWidth = 0.3;

    private const double WaveShade = 0.3;
    private const int WaveSamples = 24;
    private const int CellsAcross = 9;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        if (kind == TransitionKind.Ripple)
        {
            DrawRipple(frame);
        }
        else
        {
            DrawHoneycomb(frame);
        }
    }

    /// <summary>Gets how far the front of the wave has come, as a part of the way to the farthest corner.</summary>
    internal static double GetFront(double time)
    {
        return (1 + WaveWidth) * DeterministicMath.Pow(time, 1.15);
    }

    private static void DrawRipple(TransitionFrame frame)
    {
        // Measured: a corner in the file is the one to which the wave goes; it begins at the opposite one.
        Vector2 origin = ((RippleOptions)frame.Options).Origin switch
        {
            RippleOrigin.LeftUp => new Vector2(frame.Width, frame.Height),
            RippleOrigin.RightUp => new Vector2(0, frame.Height),
            RippleOrigin.LeftDown => new Vector2(frame.Width, 0),
            RippleOrigin.RightDown => Vector2.Zero,
            _ => frame.Center,
        };
        float reach = new Vector2(Math.Max(origin.X, frame.Width - origin.X), Math.Max(origin.Y, frame.Height - origin.Y)).Length();
        double front = GetFront(frame.Time);
        Path page = TransitionFrame.Rectangle(0, 0, frame.Width, frame.Height);
        frame.Draw(TransitionPage.Outgoing);
        frame.DrawMasked(TransitionPage.Incoming, mask => mask.FillPath(mask.AddPath(page), mask.AddPaint(Rings(origin, reach, d => new ColorF(1, 1, 1, (float)Behind(front, d))))));

        // The wave is darkest where both pages are half seen.
        frame.Builder.FillPath(frame.Builder.AddPath(page), frame.Builder.AddPaint(Rings(origin, reach, d =>
        {
            double alpha = Behind(front, d);
            return new ColorF(0, 0, 0, (float)(4 * alpha * (1 - alpha) * WaveShade));
        })));
    }

    private static double Behind(double front, double distance)
    {
        return TransitionEasing.SmoothStep((front - distance) / WaveWidth);
    }

    private static RadialGradientPaint Rings(Vector2 origin, float reach, Func<double, ColorF> color)
    {
        var stops = new GradientStop[WaveSamples + 1];
        for (int i = 0; i <= WaveSamples; i++)
        {
            stops[i] = new GradientStop(i / (float)WaveSamples, color(i / (double)WaveSamples));
        }

        var center = new PointF(origin.X, origin.Y);
        return new RadialGradientPaint(center, 0, center, reach, GradientStops.Create(stops));
    }

    // The page that leaves breaks into cells that come toward the eye; the other one gathers from far away.
    private static void DrawHoneycomb(TransitionFrame frame)
    {
        double t = frame.Time;
        frame.Fill(TransitionFrame.Black);
        double gather = TransitionEasing.Part(t, 0.33, 0.55);
        if (gather > 0)
        {
            double scale = 0.3 + (0.7 * TransitionEasing.SmoothStep(gather));
            double gap = 0.12 * (1 - TransitionEasing.Part(t, 0.8, 0.2));
            PagePieces.Draw(frame, TransitionPage.Incoming, Cells(frame, gap, i => t >= 0.33 + (0.5 * frame.Random.DoubleAt((ulong)i))), OpacityScaleTransitions.Scale(frame, scale, 0));
        }

        double leave = TransitionEasing.Part(t, 0, 0.45);
        if (leave < 1)
        {
            double near = 1 + (5 * leave * leave * leave);
            PagePieces.Draw(frame, TransitionPage.Outgoing, Cells(frame, 0.3 * leave, i => t < 0.1 + (0.35 * frame.Random.DoubleAt((ulong)i + 1000))), OpacityScaleTransitions.Scale(frame, near, -0.35 * leave));
        }
    }

    private static Path Cells(TransitionFrame frame, double gap, Func<int, bool> isSeen)
    {
        var path = new PathBuilder();
        int index = 0;
        foreach (Vector2 center in TileGrids.Hexagons(frame, frame.Width / CellsAcross, out float radius))
        {
            if (isSeen(index++))
            {
                TileGrids.AddHexagon(path, center, (float)(radius * (1 - gap)));
            }
        }

        return path.ToPath();
    }
}
