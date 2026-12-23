// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws peel off, the page curls, airplane and origami (FR-ANI-562). Their times and places were read from exported videos; the folded figures are simplified.</summary>
internal static class P15FoldTransitions
{
    private const int CurlStrips = 32;

    // How dark the back of a folded part is.
    private const double BackShade = 0.08;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        var options = (PresetTransitionOptions)frame.Options;

        // The airplane and the bird are written for the direction that they have in PowerPoint when they are inverted.
        bool isFlight = kind is TransitionKind.Airplane or TransitionKind.Origami;
        frame.Mirror(options.InvertX != isFlight, options.InvertY);
        frame.Draw(TransitionPage.Incoming);
        switch (kind)
        {
            case TransitionKind.PeelOff:
                DrawPeelOff(frame);
                break;
            case TransitionKind.PageCurlSingle:
                DrawPageCurl(frame);
                break;
            case TransitionKind.PageCurlDouble:
                DrawDoubleCurl(frame);
                break;
            case TransitionKind.Airplane:
                DrawAirplane(frame);
                break;
            default:
                DrawOrigami(frame);
                break;
        }
    }

    // The fold runs from the bottom right corner to the top left one.
    private static void DrawPeelOff(TransitionFrame frame)
    {
        double q = DeterministicMath.Pow(TransitionEasing.Part(frame.Time, 0.15, 0.68), 1.2);
        var corner = new Vector2(frame.Width, frame.Height);
        var normal = Vector2.Normalize(new Vector2(1, 1));
        Vector2 point = corner * (float)(1 - q);
        Fold[] folds = [new Fold(point, normal, -1)];
        DrawFolded(frame, folds, Matrix3x2.Identity);
    }

    // The page turns about its left edge toward the eye, its right end behind the rest.
    private static void DrawPageCurl(TransitionFrame frame)
    {
        double q = TransitionEasing.Part(frame.Time, 0.2, 0.6);
        Vector3[] shape = Bend(frame, Math.PI / 2 * DeterministicMath.Pow(q, 1.1), 1);
        if (q < 1)
        {
            PagePieces.DrawBent(frame, TransitionPage.Outgoing, CurlStrips, u => shape[(int)Math.Round(u * CurlStrips)], u => 0.35 * q * u);
        }
    }

    // A leaf of a book: its front is the right half of the page that leaves and its back the left half of the one that comes.
    private static void DrawDoubleCurl(TransitionFrame frame)
    {
        double q = DeterministicMath.Pow(TransitionEasing.Part(frame.Time, 0.08, 0.76), 1.3);
        float middle = frame.Width / 2;
        frame.DrawIn(TransitionPage.Outgoing, TransitionFrame.Rectangle(0, 0, middle, frame.Height));
        double angle = Math.PI * q;
        bool isFront = q < 0.5;
        Vector3[] shape = Bend(frame, isFront ? angle : Math.PI - angle, 0.5);
        TransitionPage page = isFront ? TransitionPage.Outgoing : TransitionPage.Incoming;
        double shade = 0.3 * (1 - Math.Abs((2 * q) - 1));

        // The bend is counted from the spine; the back lies to the other side.
        PagePieces.DrawBent(
            frame,
            page,
            CurlStrips,
            u =>
            {
                double fromSpine = Math.Abs((2 * u) - 1);
                Vector3 place = shape[(int)Math.Round(fromSpine * CurlStrips)];
                return new Vector3(isFront ? middle + place.X : middle - place.X, 0, place.Z);
            },
            _ => shade,
            isFront ? 0.5 : 0,
            isFront ? 1 : 0.5);
    }

    // The upright lines of a sheet of paper that is held at one end and lifted toward the eye: it bends most near that end.
    private static Vector3[] Bend(TransitionFrame frame, double angle, double part)
    {
        var lines = new Vector3[CurlStrips + 1];
        double step = part * frame.Width / CurlStrips;
        for (int i = 0; i < CurlStrips; i++)
        {
            double t = (i + 0.5) / CurlStrips;
            (double sin, double cos) = DeterministicMath.SinCos(Math.Min(Math.PI / 2, angle * (0.75 + (0.5 * t))));
            lines[i + 1] = lines[i] + new Vector3((float)(step * cos), 0, (float)(-step * sin));
        }

        return lines;
    }

    private static void DrawAirplane(TransitionFrame frame)
    {
        double t = frame.Time;
        double folded = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0, 0.18));
        double cos = DeterministicMath.Cos(Math.PI * folded);
        float slope = 0.42f * frame.Width;
        var nose = new Vector2(0.5f * frame.Width, 0);

        // The lines run from the middle of the top edge to the bottom edge.
        var left = Vector2.Normalize(new Vector2(-frame.Height, -slope));
        var right = Vector2.Normalize(new Vector2(frame.Height, -slope));
        Fold[] folds = [new Fold(nose, left, cos), new Fold(nose, right, cos)];

        double flown = TransitionEasing.Part(t, 0.12, 0.88);
        double scale = 1 - (0.5 * TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.12, 0.5)));
        double turn = 0.9 * TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.15, 0.5));
        ReadOnlySpan<Vector2> way = [new Vector2(0.5f, 0.5f), new Vector2(0.8f, 0.7f), new Vector2(1, 1), new Vector2(0.9f, -0.4f)];
        DrawFolded(frame, folds, Fly(frame, way, flown, scale, turn));
    }

    private static void DrawOrigami(TransitionFrame frame)
    {
        double t = frame.Time;
        double folded = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0, 0.17));
        double cos = DeterministicMath.Cos(Math.PI * folded);

        // The four corners are laid on the page, by lines that leave a kite.
        Vector2 size = new(frame.Width, frame.Height);
        Vector2 top = size * new Vector2(0.6f, 0);
        Vector2 bottom = size * new Vector2(0.45f, 1);
        Vector2 left = size * new Vector2(0, 0.35f);
        Vector2 right = size * new Vector2(1, 0.65f);
        Fold[] folds = [Line(left, top), Line(top, right), Line(right, bottom), Line(bottom, left)];

        double flown = TransitionEasing.Part(t, 0.5, 0.3);
        double scale = 1 - (0.42 * folded) - (0.2 * flown);
        ReadOnlySpan<Vector2> way = [new Vector2(0.46f, 0.5f), new Vector2(0.42f, 0.55f), new Vector2(0.2f, 0.4f), new Vector2(-0.35f, 0.05f)];
        if (flown < 1)
        {
            DrawFolded(frame, folds, Fly(frame, way, flown, scale, -0.15 * folded));
        }

        Fold Line(Vector2 from, Vector2 to)
        {
            Vector2 along = to - from;
            return new Fold(from, Vector2.Normalize(new Vector2(along.Y, -along.X)), cos);
        }
    }

    // Moves the middle of the page along a curve of the third degree, whose points are given in parts of the frame.
    private static Matrix3x2 Fly(TransitionFrame frame, ReadOnlySpan<Vector2> way, double q, double scale, double turn)
    {
        float t = (float)q;
        float s = 1 - t;
        Vector2 at = (s * s * s * way[0]) + (3 * s * s * t * way[1]) + (3 * s * t * t * way[2]) + (t * t * t * way[3]);
        Matrix3x2 place = OpacityScaleTransitions.Scale(frame, scale, turn);
        place.Translation += (at * new Vector2(frame.Width, frame.Height)) - frame.Center;
        return place;
    }

    // What no line cuts off stays; what lies beyond a line is turned about it, on top.
    private static void DrawFolded(TransitionFrame frame, IReadOnlyList<Fold> folds, Matrix3x2 place)
    {
        using BuilderScope whole = frame.Hang(place);
        Vector2[] body = PagePieces.Corners(frame);
        var flaps = new List<(Vector2[] Part, Fold Line)>(folds.Count);
        foreach (Fold fold in folds)
        {
            flaps.Add((PagePieces.Cut(body, fold.Point, -fold.Normal), fold));
            body = PagePieces.Cut(body, fold.Point, fold.Normal);
        }

        PagePieces.Draw(frame, TransitionPage.Outgoing, PagePieces.ToPath(body), Matrix3x2.Identity);
        foreach ((Vector2[] part, Fold line) in flaps)
        {
            PagePieces.Draw(frame, TransitionPage.Outgoing, PagePieces.ToPath(part), PagePieces.Fold(line.Point, line.Normal, line.Cos), shade: BackShade * (1 - line.Cos) / 2);
        }
    }

    /// <summary>A line about which a part of the page is turned.</summary>
    /// <param name="Point">A point on the line.</param>
    /// <param name="Normal">The unit vector across it to the part that is turned.</param>
    /// <param name="Cos">The cosine of the angle.</param>
    private readonly record struct Fold(Vector2 Point, Vector2 Normal, double Cos);
}
