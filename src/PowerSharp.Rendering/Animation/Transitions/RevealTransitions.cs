// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws the kinds that show the slide that comes in a growing region (FR-ANI-516, FR-ANI-520, FR-ANI-525 to FR-ANI-529, FR-ANI-512), and blinds and checker, whose slats and tiles turn (FR-ANI-510, FR-ANI-511).</summary>
internal static class RevealTransitions
{
    internal const int LevelSlats = 14;
    internal const int UprightSlats = 18;
    internal const int TileColumns = 7;
    internal const int TileRows = 5;

    // How dark a slat is that is seen from its edge.
    private const double SlatShade = 0.6;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        switch (kind)
        {
            case TransitionKind.Blinds:
                DrawBlinds(frame, frame.Options is OrientationOptions { Orientation: TransitionOrientation.Vertical });
                break;
            case TransitionKind.Checker:
                DrawChecker(frame, frame.Options is OrientationOptions { Orientation: TransitionOrientation.Vertical });
                break;
            default:
                frame.Draw(TransitionPage.Outgoing);
                frame.DrawMasked(TransitionPage.Incoming, mask => SoftReveals.Paint(kind, frame.Options, new SizeF(frame.Width, frame.Height), frame.Progress, mask));
                break;
        }
    }

    // The slats are bars with the slides on two neighboring faces, which turn by a quarter; those in the middle turn first. The new face comes from the right, or from below.
    private static void DrawBlinds(TransitionFrame frame, bool isUpright)
    {
        frame.Fill(TransitionFrame.Black);
        int count = isUpright ? UprightSlats : LevelSlats;
        float length = isUpright ? frame.Width : frame.Height;
        float thickness = length / count;
        var before = new PathBuilder();
        var after = new PathBuilder();
        for (int i = 0; i < count; i++)
        {
            double away = Math.Abs((2 * (i + 0.5) / count) - 1);
            double turned = TransitionEasing.SmoothStep(TransitionEasing.Part(frame.Progress, 0.13 + (0.27 * away), 0.3));
            float start = i * thickness;
            float end = (i + 1) * thickness;
            if (turned is 0 or 1)
            {
                // What rests is drawn at once, so that no lines show between the slats.
                AddSlat(turned == 0 ? before : after, start, end);
                continue;
            }

            (double sin, double cos) = DeterministicMath.SinCos(Math.PI / 2 * turned);
            double edge = cos / (sin + cos);
            DrawFace(TransitionPage.Outgoing, start, end, edge, start, SlatShade * (1 - cos));
            DrawFace(TransitionPage.Incoming, start, end, 1 - edge, end, SlatShade * (1 - sin));
        }

        frame.DrawIn(TransitionPage.Outgoing, before.ToPath());
        frame.DrawIn(TransitionPage.Incoming, after.ToPath());

        void AddSlat(PathBuilder path, float start, float end)
        {
            Vector2 first = isUpright ? new Vector2(start, 0) : new Vector2(0, start);
            Vector2 last = isUpright ? new Vector2(end, frame.Height) : new Vector2(frame.Width, end);
            TransitionFrame.AddPolygon(path, [first, new(last.X, first.Y), last, new(first.X, last.Y)]);
        }

        void DrawFace(TransitionPage page, float start, float end, double scale, float still, double shade)
        {
            if (scale * thickness > 0.01)
            {
                var face = new PathBuilder();
                AddSlat(face, start, end);
                using BuilderScope place = frame.Builder.Transform(OpacityScaleTransitions.About(new Vector2(still), isUpright ? scale : 1, isUpright ? 1 : scale, 0));
                frame.DrawIn(page, face.ToPath(), shade: shade);
            }
        }
    }

    // The tiles turn from the left to the right, or from the top down, each a little earlier or later than its neighbors.
    private static void DrawChecker(TransitionFrame frame, bool isVertical)
    {
        const double Spread = 0.14;
        var tiles = new Turning[TileRows * TileColumns];
        var size = new Vector2(frame.Width / TileColumns, frame.Height / TileRows);
        for (int i = 0; i < tiles.Length; i++)
        {
            (int row, int column) = Math.DivRem(i, TileColumns);
            double along = isVertical ? row / (TileRows - 1.0) : column / (TileColumns - 1.0);
            double start = 0.08 + (0.4 * along) + (Spread * frame.Random.DoubleAt((ulong)i));
            tiles[i] = new Turning(new Vector2(column * size.X, row * size.Y), size, TransitionEasing.Part(frame.Progress, start, 0.3));
        }

        DrawTurning(frame, tiles, !isVertical);
    }

    // Parts of the page that turn half around their middle lines over black, with the other page on their backs.
    private static void DrawTurning(TransitionFrame frame, ReadOnlySpan<Turning> parts, bool isAxisUpright)
    {
        frame.Fill(TransitionFrame.Black);
        var before = new PathBuilder();
        var after = new PathBuilder();
        foreach (Turning part in parts)
        {
            Vector2 end = part.Start + part.Size;
            if (part.Turned is 0 or 1)
            {
                // What rests is drawn at once, so that no lines show between the parts.
                TransitionFrame.AddPolygon(part.Turned == 0 ? before : after, [part.Start, new(end.X, part.Start.Y), end, new(part.Start.X, end.Y)]);
                continue;
            }

            double turned = TransitionEasing.SmoothStep(part.Turned);
            double cos = Math.Abs(DeterministicMath.Cos(Math.PI * turned));
            if (cos * Math.Min(part.Size.X, part.Size.Y) > 0.01)
            {
                Matrix3x2 place = OpacityScaleTransitions.About(part.Start + (part.Size / 2), isAxisUpright ? cos : 1, isAxisUpright ? 1 : cos, 0);
                using BuilderScope turn = frame.Builder.Transform(place);
                frame.DrawIn(turned < 0.5 ? TransitionPage.Outgoing : TransitionPage.Incoming, TransitionFrame.Rectangle(part.Start.X, part.Start.Y, end.X, end.Y), shade: SlatShade * (1 - cos));
            }
        }

        frame.DrawIn(TransitionPage.Outgoing, before.ToPath());
        frame.DrawIn(TransitionPage.Incoming, after.ToPath());
    }

    // A part and how much of its turn it has done.
    private readonly record struct Turning(Vector2 Start, Vector2 Size, double Turned);
}
