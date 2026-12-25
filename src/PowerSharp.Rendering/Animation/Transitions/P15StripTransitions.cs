// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws fall over, drape, curtains and wind with bent pages (FR-ANI-560). Their times and outlines were read from exported videos; folds and light are simplified.</summary>
internal static class P15StripTransitions
{
    private const int Strips = 32;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        var options = (PresetTransitionOptions)frame.Options;
        switch (kind)
        {
            case TransitionKind.FallOver:
                frame.Turn(options.InvertY ? SideDirection.Up : SideDirection.Down);
                DrawFallOver(frame, options.InvertX);
                break;
            case TransitionKind.Drape:
                frame.Turn(options.InvertY ? SideDirection.Down : SideDirection.Up);
                DrawDrape(frame, options.InvertX);
                break;
            case TransitionKind.Curtains:
                frame.Mirror(options.InvertX, options.InvertY);
                DrawCurtains(frame);
                break;
            default:
                // The motion is written to the left; as made in PowerPoint without inversion the flag goes to the right.
                frame.Mirror(!options.InvertX, options.InvertY);
                DrawWind(frame);
                break;
        }
    }

    // The space is turned: what is left here is the bottom of the page. The page falls backward and leans a little to one side.
    private static void DrawFallOver(TransitionFrame frame, bool isMirrored)
    {
        double q = TransitionEasing.Part(frame.Time, 0.15, 0.75);
        double angle = Math.PI / 2 * q * q * q;
        float lean = (float)((isMirrored ? -0.12 : 0.12) * q * q);
        frame.Draw(TransitionPage.Incoming);
        using BuilderScope side = frame.Hang(new Matrix3x2(1, lean, 0, 1, 0, 0));
        StripPerspective.Draw(frame, TransitionPage.Outgoing, TurnedPage.About(0, 0, 0, angle));
    }

    // The space is turned: what is left here is the top. The cloth comes down with its lower end rolled back and swings out.
    private static void DrawDrape(TransitionFrame frame, bool isMirrored)
    {
        double t = frame.Time;
        double fallen = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.25, 0.32));
        double swing = 0.09 * (1 - TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.5, 0.4)));
        frame.Draw(TransitionPage.Outgoing);
        if (fallen > 0)
        {
            PagePieces.DrawBent(
                frame,
                TransitionPage.Incoming,
                Strips,
                u => new Vector3(
                    (float)(frame.Width * fallen * u),
                    (float)(frame.Height * (isMirrored ? -0.04 : 0.04) * (1 - fallen) * u),
                    (float)(frame.Width * swing * DeterministicMath.Sin(Math.PI * 1.5 * u))),
                u => 0.45 * (1 - fallen) * u);
        }
    }

    // Two halves are gathered in pleats and then drawn out of the page.
    private static void DrawCurtains(TransitionFrame frame)
    {
        double t = frame.Time;
        double gathered = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0, 0.35));
        double gone = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.6, 0.27));
        double width = (0.5 - (0.22 * gathered)) * frame.Width;
        double away = gone * (width + (0.1 * frame.Width));
        float slant = (float)(0.16 * ((4 * gathered * (1 - gathered)) - gone));
        frame.Draw(TransitionPage.Incoming);
        Half(isLeft: true);
        Half(isLeft: false);

        void Half(bool isLeft)
        {
            float sign = isLeft ? 1 : -1;
            using BuilderScope hang = frame.Hang(new Matrix3x2(1, 0, -sign * slant, 1, 0, 0));
            PagePieces.DrawBent(
                frame,
                TransitionPage.Outgoing,
                Strips,
                u => new Vector3((float)(isLeft ? (2 * u * width) - away : frame.Width + away - (2 * (1 - u) * width)), 0, 0),
                u => 0.35 * gathered * (0.5 + (0.5 * DeterministicMath.Sin((u * 44) + (isLeft ? 0 : 1.3)))),
                isLeft ? 0 : 0.5,
                isLeft ? 0.5 : 1);
        }
    }

    // A flag that waves more the farther it is from its pole, and then is blown out over the pole.
    private static void DrawWind(TransitionFrame frame)
    {
        double t = frame.Time;
        double strength = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0, 0.45));
        double part = TransitionEasing.Part(t, 0.3, 0.5);
        double blown = part * part;
        frame.Draw(TransitionPage.Incoming);
        PagePieces.DrawBent(
            frame,
            TransitionPage.Outgoing,
            Strips,
            u => new Vector3(
                (float)(frame.Width * ((u * (1 - (0.05 * strength))) - (1.05 * blown))),
                (float)(frame.Height * 0.06 * strength * u * DeterministicMath.Sin(2 * Math.PI * ((1.2 * u) - (2.5 * t)))),
                (float)(frame.Width * 0.05 * strength * u * DeterministicMath.Sin(2 * Math.PI * ((1.5 * u) - (2.5 * t))))),
            u => 0.12 * strength * (0.5 + (0.5 * DeterministicMath.Sin(2 * Math.PI * ((1.5 * u) - (2.5 * t))))));
    }
}
