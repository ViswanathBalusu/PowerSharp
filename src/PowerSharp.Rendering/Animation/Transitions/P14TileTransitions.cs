// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws vortex, shred and glitter (FR-ANI-543). Tiles that move alike are drawn together, so that a page is drawn a few dozen times and not once for each of thousands of tiles.</summary>
internal static class P14TileTransitions
{
    private const int VortexColumns = 80;
    private const int VortexBands = 6;
    private const int VortexSwarms = 3;
    private const int GlitterColumns = 34;
    private const int ShredStrips = 26;
    private const int ShredSwarms = 16;

    // When the pieces are farthest apart and the page changes.
    private const double ShredTurn = 0.57;

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        switch (kind)
        {
            case TransitionKind.Vortex:
                DrawVortex(frame);
                break;
            case TransitionKind.Shred:
                DrawShred(frame);
                break;
            default:
                DrawGlitter(frame);
                break;
        }
    }

    // One page is blown away tile by tile from the side where the motion starts; the other one gathers in the same way in the second half.
    private static void DrawVortex(TransitionFrame frame)
    {
        frame.Turn(((SideDirectionOptions)frame.Options).Direction);
        frame.Fill(TransitionFrame.Black);
        bool isOut = frame.Time < 0.5;
        double t = isOut ? frame.Time : 1 - frame.Time;
        TransitionPage page = isOut ? TransitionPage.Outgoing : TransitionPage.Incoming;
        float size = Math.Max(frame.Width, frame.Height) / VortexColumns;
        int columns = (int)MathF.Ceiling(frame.Width / size);
        int rows = (int)MathF.Ceiling(frame.Height / size);
        var still = new PathBuilder();
        var swarms = new PathBuilder[VortexBands * VortexSwarms];
        for (int i = 0; i < swarms.Length; i++)
        {
            swarms[i] = new PathBuilder();
        }

        for (int column = 0; column < columns; column++)
        {
            double x = (column + 0.5) / columns;
            for (int row = 0; row < rows; row++)
            {
                ulong cell = (ulong)((row * columns) + column);
                double age = (t - (0.26 * (1 - x)) - (0.1 * frame.Random.DoubleAt(cell))) / 0.16;
                float half = size / 2 * (float)(1 - Math.Max(0, age));
                if (half > 0)
                {
                    int swarm = ((int)(x * VortexBands) * VortexSwarms) + (int)(frame.Random.DoubleAt(cell + 100_000) * VortexSwarms);
                    var center = new Vector2((column + 0.5f) * size, (row + 0.5f) * size);
                    TileGrids.AddRectangle(age <= 0 ? still : swarms[swarm], center.X - half, center.Y - half, center.X + half, center.Y + half);
                }
            }
        }

        PagePieces.Draw(frame, page, still.ToPath(), Matrix3x2.Identity);
        for (int i = 0; i < swarms.Length; i++)
        {
            double begin = 0.26 * (1 - ((i / VortexSwarms) + 1.0) / VortexBands);
            double flown = Math.Max(0, t - begin);
            double turn = flown * (0.4 + (0.5 * frame.Random.DoubleAt((ulong)i + 200_000)));
            PagePieces.Draw(frame, page, swarms[i].ToPath(), OpacityScaleTransitions.Scale(frame, 1 + (0.5 * flown), turn));
        }
    }

    private static void DrawShred(TransitionFrame frame)
    {
        var options = (ShredOptions)frame.Options;
        frame.Fill(TransitionFrame.Black);
        bool isOut = frame.Time < ShredTurn;
        TransitionPage page = isOut ? TransitionPage.Outgoing : TransitionPage.Incoming;
        double apart = TransitionEasing.SmoothStep(isOut ? frame.Time / ShredTurn : (1 - frame.Time) / (1 - ShredTurn));

        // In: the pieces go away from the eye and the new ones come from before it. Out: the other way round.
        bool isAway = options.Direction == InOutDirection.In == isOut;
        PathBuilder[] swarms = options.Pattern == ShredPattern.Strip ? Strips(frame, apart) : Rectangles(frame, apart);
        for (int i = 0; i < swarms.Length; i++)
        {
            double depth = 0.14 + (0.12 * frame.Random.DoubleAt((ulong)i + 300_000));
            double scale = 1 + ((isAway ? -depth : depth) * apart);
            Matrix3x2 place = OpacityScaleTransitions.Scale(frame, scale, 0);
            place.Translation += new Vector2(
                (float)((frame.Random.DoubleAt((ulong)i + 400_000) - 0.5) * 0.05 * apart * frame.Width),
                (float)((frame.Random.DoubleAt((ulong)i + 500_000) - 0.5) * 0.12 * apart * frame.Height));
            PagePieces.Draw(frame, page, swarms[i].ToPath(), place);
        }
    }

    // Strips of different widths, each torn at two heights.
    private static PathBuilder[] Strips(TransitionFrame frame, double apart)
    {
        const int Parts = 3;
        var pieces = new PathBuilder[ShredStrips * Parts];
        double gap = 0.12 * apart * frame.Width / ShredStrips;
        for (int strip = 0; strip < ShredStrips; strip++)
        {
            double left = Edge(strip);
            double right = Edge(strip + 1);
            double first = 0.2 + (0.25 * frame.Random.DoubleAt((ulong)strip + 600_000));
            double second = 0.55 + (0.25 * frame.Random.DoubleAt((ulong)strip + 700_000));
            double[] cuts = [0, first, second, 1];
            for (int part = 0; part < Parts; part++)
            {
                PathBuilder piece = pieces[(strip * Parts) + part] = new PathBuilder();
                TileGrids.AddRectangle(piece, (float)(left + gap), (float)(cuts[part] * frame.Height), (float)(right - gap), (float)(cuts[part + 1] * frame.Height));
            }
        }

        return pieces;

        double Edge(int strip)
        {
            double jitter = strip is 0 or ShredStrips ? 0 : 0.7 * (frame.Random.DoubleAt((ulong)strip + 800_000) - 0.5);
            return (strip + jitter) * frame.Width / ShredStrips;
        }
    }

    private static PathBuilder[] Rectangles(TransitionFrame frame, double apart)
    {
        const int Columns = 80;
        const int Rows = 30;
        var swarms = new PathBuilder[ShredSwarms];
        for (int i = 0; i < swarms.Length; i++)
        {
            swarms[i] = new PathBuilder();
        }

        float width = frame.Width / Columns;
        float height = frame.Height / Rows;
        float inset = (float)(0.2 * apart);
        for (int cell = 0; cell < Columns * Rows; cell++)
        {
            float x = cell % Columns * width;
            float y = cell / Columns * height;
            PathBuilder swarm = swarms[(int)(frame.Random.DoubleAt((ulong)cell) * ShredSwarms)];
            TileGrids.AddRectangle(swarm, x + (inset * width), y + (inset * height), x + ((1 - inset) * width), y + ((1 - inset) * height));
        }

        return swarms;
    }

    // Each cell turns over: it closes to black and opens with the other page.
    private static void DrawGlitter(TransitionFrame frame)
    {
        const double Close = 0.08;
        const double Dark = 0.1;
        var options = (GlitterOptions)frame.Options;

        // Measured: the direction of glitter names the side where it begins, not the one to which it goes.
        frame.Turn(options.Direction switch
        {
            SideDirection.Left => SideDirection.Right,
            SideDirection.Right => SideDirection.Left,
            SideDirection.Up => SideDirection.Down,
            _ => SideDirection.Up,
        });
        bool isDiamond = options.Pattern == GlitterPattern.Diamond;
        var turned = new PathBuilder();
        var closing = new PathBuilder();
        var opening = new PathBuilder();
        float width = Math.Max(frame.Width, frame.Height) / GlitterColumns;
        float radius = width / 2;
        ulong index = 0;
        foreach (Vector2 center in isDiamond ? TileGrids.Diamonds(frame, width) : TileGrids.Hexagons(frame, width, out radius))
        {
            double start = (0.55 * (1 - Math.Clamp(center.X / frame.Width, 0, 1))) + (0.25 * frame.Random.DoubleAt(index++));
            double age = frame.Time - start;
            if (age <= 0)
            {
                continue;
            }

            Add(turned, center, radius);
            if (age < Close)
            {
                Add(closing, center, (float)(radius * (1 - (age / Close))));
            }
            else if (age > Dark)
            {
                Add(opening, center, (float)(radius * Math.Min(1, (age - Dark) / Close)));
            }
        }

        frame.Draw(TransitionPage.Outgoing);
        var dark = turned.ToPath();
        if (!dark.IsEmpty)
        {
            frame.Fill(TransitionFrame.Black, region: dark);
        }

        PagePieces.Draw(frame, TransitionPage.Outgoing, closing.ToPath(), Matrix3x2.Identity);
        PagePieces.Draw(frame, TransitionPage.Incoming, opening.ToPath(), Matrix3x2.Identity);

        void Add(PathBuilder path, Vector2 center, float size)
        {
            if (isDiamond)
            {
                TileGrids.AddDiamond(path, center, size);
            }
            else
            {
                TileGrids.AddHexagon(path, center, size);
            }
        }
    }
}
