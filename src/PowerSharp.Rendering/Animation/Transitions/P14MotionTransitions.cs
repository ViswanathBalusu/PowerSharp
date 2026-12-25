// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws gallery, conveyor, pan, warp and fly through (FR-ANI-545). The places were read from exported videos.</summary>
internal static class P14MotionTransitions
{
    /// <summary>How far a fly-through goes beyond its end when it bounces.</summary>
    internal const double Bounce = 0.05;

    /// <summary>When the bounce begins to settle.</summary>
    internal const double BounceTime = 0.8;

    // The measured way of a pan at each tenth of its time.
    private static readonly double[] s_pan = [0, 0.078, 0.245, 0.435, 0.61, 0.75, 0.85, 0.915, 0.955, 0.985, 1];

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        switch (kind)
        {
            case TransitionKind.Gallery or TransitionKind.Conveyor:
                frame.Turn(((LeftRightOptions)frame.Options).Direction);
                DrawRow(frame, contentOnly: kind == TransitionKind.Conveyor);
                break;
            case TransitionKind.Pan:
                frame.Turn(((SideDirectionOptions)frame.Options).Direction);
                float way = (float)GetPan(frame.Time) * frame.Width;
                frame.FillBackground();
                frame.DrawContent(TransitionPage.Outgoing, Matrix3x2.CreateTranslation(-way, 0));
                frame.DrawContent(TransitionPage.Incoming, Matrix3x2.CreateTranslation(frame.Width - way, 0));
                break;
            case TransitionKind.Warp:
                DrawFlight(frame, ((InOutOptions)frame.Options).Direction, bounce: false, contentOnly: false);
                break;
            default:
                var options = (FlyThroughOptions)frame.Options;
                DrawFlight(frame, options.Direction, options.Bounce, contentOnly: true);
                break;
        }
    }

    /// <summary>Gets the part of the way that a pan has gone.</summary>
    internal static double GetPan(double time)
    {
        double at = Math.Clamp(time, 0, 1) * (s_pan.Length - 1);
        int index = Math.Min((int)at, s_pan.Length - 2);
        return s_pan[index] + ((s_pan[index + 1] - s_pan[index]) * (at - index));
    }

    // The pages stand side by side on a wall that turns a little while it passes.
    private static void DrawRow(TransitionFrame frame, bool contentOnly)
    {
        double t = frame.Time;
        double turned = TransitionEasing.SmoothStep(t / 0.32) * TransitionEasing.SmoothStep((1 - t) / 0.32);
        double angle = 0.35 * turned;
        double spacing = 1.12 * frame.Width;
        double way = TransitionEasing.Sigmoid(t, 0.51, 21) * spacing;
        double depth = (contentOnly ? 0.17 : 0.27) * turned * frame.Width;
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        if (contentOnly)
        {
            frame.FillBackground();
        }
        else
        {
            frame.Fill(TransitionFrame.Black);
        }

        Stand(TransitionPage.Incoming, spacing - way);
        Stand(TransitionPage.Outgoing, -way);

        void Stand(TransitionPage page, double along)
        {
            StripPerspective.Draw(frame, page, TurnedPage.About(frame.Width / 2, (frame.Width / 2) + (along * cos), depth - (along * sin), -angle), contentOnly, distance: (contentOnly ? 1.25 : 1.1) * frame.Width);
        }
    }

    // One page comes from far away while the other one passes the eye; out is the same backward.
    private static void DrawFlight(TransitionFrame frame, InOutDirection direction, bool bounce, bool contentOnly)
    {
        bool isIn = direction == InOutDirection.In;
        double t = isIn ? frame.Time : 1 - frame.Time;
        TransitionPage far = isIn ? TransitionPage.Incoming : TransitionPage.Outgoing;
        TransitionPage near = isIn ? TransitionPage.Outgoing : TransitionPage.Incoming;
        double beyond = bounce ? GetBounce(frame.Time) : 0;
        double farScale = 0.52 + (0.48 * TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.2, 0.75))) + (isIn ? beyond : 0);
        double nearScale = 1 + (1.4 * t * t) + (isIn ? 0 : beyond);
        double passed = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.1, 0.65));
        double come = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0, 0.7));
        if (contentOnly)
        {
            frame.FillBackground();
            frame.DrawContent(near, OpacityScaleTransitions.Scale(frame, nearScale, 0), 1 - passed);
            frame.DrawContent(far, OpacityScaleTransitions.Scale(frame, farScale, 0), come);
        }
        else
        {
            frame.Fill(TransitionFrame.Black);
            frame.Draw(near, OpacityScaleTransitions.Scale(frame, nearScale, 0), 1 - passed);
            frame.Draw(far, OpacityScaleTransitions.Scale(frame, farScale, 0), come);
        }
    }

    // Grows to the full overshoot and settles over the last fifth of the time.
    private static double GetBounce(double time)
    {
        return Bounce * (time < BounceTime ? TransitionEasing.SmoothStep(time / BounceTime) : 1 - TransitionEasing.SmoothStep((time - BounceTime) / (1 - BounceTime)));
    }
}
