// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws fade, cut through black, newsflash and zoom (FR-ANI-515, FR-ANI-518, FR-ANI-519, FR-ANI-530), and a fade for every kind without an algorithm (FR-ANI-504).</summary>
internal static class OpacityScaleTransitions
{
    /// <summary>How far a newsflash turns, in radians.</summary>
    internal const double NewsflashTurn = 400 * Math.PI / 180;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        double q = frame.Progress;
        switch (kind)
        {
            case TransitionKind.Cut:
                // The composer asks for the black half only.
                frame.Fill(TransitionFrame.Black);
                break;
            case TransitionKind.Newsflash:
                frame.Draw(TransitionPage.Outgoing);
                frame.Draw(TransitionPage.Incoming, Scale(frame, q, NewsflashTurn * (1 - q)), opacity: Math.Min(1, 3.4 * q));
                break;
            case TransitionKind.Zoom:
                // One page is seen in a box that closes in the first half of the time, or opens in the second one; nothing is scaled.
                bool isIn = frame.Options is InOutOptions { Direction: InOutDirection.In };
                double open = isIn ? 1 - (2 * q) : (2 * q) - 1;
                frame.Draw(isIn ? TransitionPage.Incoming : TransitionPage.Outgoing);
                if (open > 0)
                {
                    frame.DrawIn(isIn ? TransitionPage.Outgoing : TransitionPage.Incoming, RevealMasks.Box(new SizeF(frame.Width, frame.Height), open));
                }

                break;
            case TransitionKind.Fade when frame.Options is ThroughBlackOptions { ThroughBlack: true }:
                DrawThrough(frame, isWhite: false);
                break;
            default:
                frame.Draw(TransitionPage.Outgoing);
                frame.Draw(TransitionPage.Incoming, opacity: q);
                break;
        }
    }

    /// <summary>Draws a fade that goes over a page of one color.</summary>
    internal static void DrawThrough(TransitionFrame frame, bool isWhite)
    {
        double q = frame.Time;
        frame.Draw(q < 0.5 ? TransitionPage.Outgoing : TransitionPage.Incoming);
        frame.Fill(isWhite ? TransitionFrame.White : TransitionFrame.Black, q < 0.5 ? 2 * q : 2 - (2 * q));
    }

    /// <summary>Gets a matrix that scales and turns clockwise about the center of the frame.</summary>
    internal static Matrix3x2 Scale(TransitionFrame frame, double scale, double radians)
    {
        return About(frame.Center, scale, scale, radians);
    }

    /// <summary>Gets a matrix that scales and then turns clockwise about a point.</summary>
    internal static Matrix3x2 About(Vector2 center, double scaleX, double scaleY, double radians)
    {
        (double sin, double cos) = DeterministicMath.SinCos(radians);
        double a = scaleX * cos;
        double b = scaleX * sin;
        double c = -scaleY * sin;
        double d = scaleY * cos;
        return new Matrix3x2((float)a, (float)b, (float)c, (float)d, (float)(center.X - (a * center.X) - (c * center.Y)), (float)(center.Y - (b * center.X) - (d * center.Y)));
    }
}
