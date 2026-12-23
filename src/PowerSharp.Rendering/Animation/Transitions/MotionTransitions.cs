// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws comb, cover, pull and push (FR-ANI-513, FR-ANI-514, FR-ANI-521, FR-ANI-522).</summary>
internal static class MotionTransitions
{
    internal const int LevelTeeth = 7;
    internal const int UprightTeeth = 10;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        float q = (float)frame.Progress;
        if (kind is TransitionKind.Cover or TransitionKind.Pull && ((EightDirectionOptions)frame.Options).Direction >= EightDirection.LeftUp)
        {
            // Into or from a corner the way is longer, and most of it is done early.
            q = (float)(kind == TransitionKind.Cover ? TransitionEasing.Sigmoid(frame.Time, 0.272, 9.1) : TransitionEasing.Sigmoid(frame.Time, 0.249, 23.7));
        }

        switch (kind)
        {
            case TransitionKind.Comb:
                DrawComb(frame);
                break;
            case TransitionKind.Push:
                Vector2 push = GetExtent(frame, ((SideDirectionOptions)frame.Options).Direction);
                frame.Draw(TransitionPage.Outgoing, Matrix3x2.CreateTranslation(push * q));
                frame.Draw(TransitionPage.Incoming, Matrix3x2.CreateTranslation(push * (q - 1)));
                break;
            case TransitionKind.Cover:
                Vector2 cover = GetExtent(frame, ((EightDirectionOptions)frame.Options).Direction);
                frame.Draw(TransitionPage.Outgoing);
                frame.Draw(TransitionPage.Incoming, Matrix3x2.CreateTranslation(cover * (q - 1)));
                break;
            default:
                Vector2 pull = GetExtent(frame, ((EightDirectionOptions)frame.Options).Direction);
                frame.Draw(TransitionPage.Incoming);
                frame.Draw(TransitionPage.Outgoing, Matrix3x2.CreateTranslation(pull * q));
                break;
        }
    }

    // The slide that leaves is cut into teeth, which fall out to both sides like something that is dropped.
    private static void DrawComb(TransitionFrame frame)
    {
        bool isUpright = frame.Options is OrientationOptions { Orientation: TransitionOrientation.Vertical };
        int count = isUpright ? UprightTeeth : LevelTeeth;
        frame.Draw(TransitionPage.Incoming);
        var waiting = new PathBuilder();
        for (int i = 0; i < count; i++)
        {
            // The level teeth start one after the other from the bottom.
            double begin = isUpright ? 0.166 : 0.025 + (0.0475 * (count - 1 - i));
            double fallen = Math.Max(0, (isUpright ? 2.12 : 1.597) * (frame.Time - begin));
            float away = (float)Math.Min(1, fallen * fallen) * (i % 2 == (isUpright ? 1 : 0) ? 1 : -1);
            Vector2 start = isUpright ? new Vector2(frame.Width * i / count, 0) : new Vector2(0, frame.Height * i / count);
            Vector2 end = isUpright ? new Vector2(frame.Width * (i + 1) / count, frame.Height) : new Vector2(frame.Width, frame.Height * (i + 1) / count);
            if (away == 0)
            {
                // What rests is drawn at once, so that no lines show between the teeth.
                TransitionFrame.AddPolygon(waiting, [start, new(end.X, start.Y), end, new(start.X, end.Y)]);
                continue;
            }

            using BuilderScope place = frame.Builder.Transform(Matrix3x2.CreateTranslation(isUpright ? 0 : away * frame.Width, isUpright ? away * frame.Height : 0));
            frame.DrawIn(TransitionPage.Outgoing, TransitionFrame.Rectangle(start.X, start.Y, end.X, end.Y));
        }

        frame.DrawIn(TransitionPage.Outgoing, waiting.ToPath());
    }

    private static Vector2 GetExtent(TransitionFrame frame, SideDirection direction)
    {
        return GetExtent(frame, (EightDirection)direction);
    }

    // The first four directions have the same numbers in both enumerations.
    private static Vector2 GetExtent(TransitionFrame frame, EightDirection direction)
    {
        float x = direction switch
        {
            EightDirection.Left or EightDirection.LeftUp or EightDirection.LeftDown => -1,
            EightDirection.Right or EightDirection.RightUp or EightDirection.RightDown => 1,
            _ => 0,
        };
        float y = direction switch
        {
            EightDirection.Up or EightDirection.LeftUp or EightDirection.RightUp => -1,
            EightDirection.Down or EightDirection.LeftDown or EightDirection.RightDown => 1,
            _ => 0,
        };
        return new Vector2(x * frame.Width, y * frame.Height);
    }
}
