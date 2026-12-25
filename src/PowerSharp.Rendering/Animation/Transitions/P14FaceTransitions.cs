// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws the kinds whose pages turn in space (FR-ANI-544), with the strips of FR-ANI-505. The angles and places were read from exported videos.</summary>
internal static class P14FaceTransitions
{
    // Fitted to the frames of the videos. Lengths are parts of the width of the page, or of its height when it turns about a level axis.
    private const double OuterEye = 1.4;
    private const double InnerEye = 0.75;
    private const double OuterRetreat = 0.57;
    private const double InnerRetreat = 1;
    private const double InnerGap = 0.07;
    private const double FlipEye = 0.8;
    private const double FlipRetreat = 0.27;
    private const double SwitchEye = 1.1;
    private const double SwitchRetreat = 0.12;
    private const double SwitchTurn = 0.25;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        double t = frame.Time;
        switch (kind)
        {
            case TransitionKind.Cube or TransitionKind.Box or TransitionKind.Rotate or TransitionKind.Orbit:
                frame.Turn(((SideDirectionOptions)frame.Options).Direction);
                DrawPrism(frame, isInside: kind is TransitionKind.Box or TransitionKind.Orbit, contentOnly: kind is TransitionKind.Rotate or TransitionKind.Orbit, Math.PI / 2 * TransitionEasing.Sigmoid(t, 0.5, 6));
                break;
            case TransitionKind.Switch:
                frame.Turn(((LeftRightOptions)frame.Options).Direction);
                DrawSwitch(frame, DeterministicMath.Sin(Math.PI * t));
                break;
            case TransitionKind.Flip:
                frame.Turn(((LeftRightOptions)frame.Options).Direction);
                double turned = Math.PI * TransitionEasing.Sigmoid(t, 0.45, 13);
                bool isFront = turned < Math.PI / 2;
                double angle = isFront ? turned : turned - Math.PI;
                frame.Fill(TransitionFrame.Black);
                StripPerspective.Draw(frame, isFront ? TransitionPage.Outgoing : TransitionPage.Incoming, TurnedPage.About(frame.Width / 2, frame.Width / 2, FlipRetreat * frame.Width * Math.Abs(DeterministicMath.Sin(turned)), -angle), distance: FlipEye * frame.Width);
                break;
            case TransitionKind.Doors or TransitionKind.Window:
                if (((OrientationOptions)frame.Options).Orientation == TransitionOrientation.Horizontal)
                {
                    frame.Turn(SideDirection.Up);
                }

                DrawDoors(frame, contentOnly: kind == TransitionKind.Window);
                break;
            default:
                frame.Turn(((LeftRightOptions)frame.Options).Direction);
                DrawFerris(frame);
                break;
        }
    }

    private static void DrawPrism(TransitionFrame frame, bool isInside, bool contentOnly, double angle)
    {
        if (contentOnly)
        {
            frame.FillBackground();
        }
        else
        {
            frame.Fill(TransitionFrame.Black);
        }

        double radius = frame.Width * (isInside ? 0.5 + InnerGap : 0.5);
        (double sin, double cos) = DeterministicMath.SinCos(angle);

        // The prism steps back while it turns, so that its nearest edge stays in the frame.
        double back = (isInside ? InnerRetreat : OuterRetreat) * frame.Width * (sin + cos - 1);
        double eye = (isInside ? InnerEye : OuterEye) * Math.Max(frame.Width, frame.Height);
        double rest = (Math.PI / 2) - angle;
        if (angle < Math.PI / 4)
        {
            Face(TransitionPage.Incoming, rest);
            Face(TransitionPage.Outgoing, -angle);
        }
        else
        {
            Face(TransitionPage.Outgoing, -angle);
            Face(TransitionPage.Incoming, rest);
        }

        void Face(TransitionPage page, double at)
        {
            (double s, double c) = DeterministicMath.SinCos(at);
            double depth = back + (radius * (isInside ? c - 1 : 1 - c));
            var place = TurnedPage.About(frame.Width / 2, (frame.Width / 2) + (radius * s), depth, isInside ? -at : at);

            // A face that is seen from behind is hidden by the other one, also where that one is transparent.
            if (StripPerspective.Project(frame, place, Vector2.Zero, eye).X < StripPerspective.Project(frame, place, new Vector2(frame.Width, 0), eye).X)
            {
                StripPerspective.Draw(frame, page, place, contentOnly, distance: eye);
            }
        }
    }

    // Both pages step aside, change their order in the middle and step back.
    private static void DrawSwitch(TransitionFrame frame, double sine)
    {
        double aside = sine * sine;
        double shift = 0.5 * aside * frame.Width;
        double turn = SwitchTurn * aside;
        double depth = SwitchRetreat * aside * frame.Width;
        frame.Fill(TransitionFrame.Black);
        if (frame.Time < 0.5)
        {
            Incoming();
            Outgoing();
        }
        else
        {
            Outgoing();
            Incoming();
        }

        void Outgoing()
        {
            StripPerspective.Draw(frame, TransitionPage.Outgoing, TurnedPage.About(frame.Width / 2, (frame.Width / 2) - shift, depth, turn), distance: SwitchEye * frame.Width);
        }

        void Incoming()
        {
            StripPerspective.Draw(frame, TransitionPage.Incoming, TurnedPage.About(frame.Width / 2, (frame.Width / 2) + shift, depth, -turn), distance: SwitchEye * frame.Width);
        }
    }

    private static void DrawDoors(TransitionFrame frame, bool contentOnly)
    {
        double t = frame.Time;
        if (contentOnly)
        {
            frame.FillBackground();
        }
        else
        {
            frame.Fill(TransitionFrame.Black);
        }

        double near = TransitionEasing.Part(t, 0, 0.77);
        Matrix3x2 place = OpacityScaleTransitions.Scale(frame, 0.45 + (0.55 * near * near), 0);
        double seen = TransitionEasing.Part(t, 0.03, 0.25);
        if (contentOnly)
        {
            frame.DrawContent(TransitionPage.Incoming, place, seen);
        }
        else
        {
            frame.Draw(TransitionPage.Incoming, place, seen);
        }

        // The wings are fixed at the sides of the page and open toward the eye.
        double opacity = 1 - TransitionEasing.Part(t, 0.3, 0.35);
        double angle = 2.6 * Math.Max(0, t - 0.16);
        double eye = StripPerspective.GetDistance(frame);
        float middle = frame.Width / 2;
        Wing(TurnedPage.About(0, 0, 0, -angle), 0, middle);
        Wing(TurnedPage.About(frame.Width, frame.Width, 0, angle), middle, frame.Width);

        void Wing(TurnedPage page, float left, float right)
        {
            if (opacity <= 0)
            {
                return;
            }

            Vector2[] half =
            [
                StripPerspective.Project(frame, page, new Vector2(left, 0), eye),
                StripPerspective.Project(frame, page, new Vector2(right, 0), eye),
                StripPerspective.Project(frame, page, new Vector2(right, frame.Height), eye),
                StripPerspective.Project(frame, page, new Vector2(left, frame.Height), eye),
            ];
            Path wing = TransitionFrame.Polygon(half);
            RectangleF bounds = wing.Bounds;
            using BuilderScope clip = frame.Builder.Clip(frame.Builder.AddPath(wing));
            StripPerspective.Draw(frame, TransitionPage.Outgoing, page, contentOnly, opacity: opacity, part: RectangleF.FromEdges(Math.Max(0, bounds.X), Math.Max(0, bounds.Y), Math.Min(frame.Width, bounds.Right), Math.Min(frame.Height, bounds.Bottom)));
        }
    }

    // The contents hang on a large wheel whose hub is beside the page.
    private static void DrawFerris(TransitionFrame frame)
    {
        const double Between = 32 * Math.PI / 180;
        double angle = Between * TransitionEasing.Accelerate(frame.Time);
        var hub = new Vector2(-1.5f * frame.Width, frame.Height / 2);
        frame.FillBackground();
        frame.DrawContent(TransitionPage.Outgoing, OpacityScaleTransitions.About(hub, 1, 1, angle));
        frame.DrawContent(TransitionPage.Incoming, OpacityScaleTransitions.About(hub, 1, 1, angle - Between));
    }
}
