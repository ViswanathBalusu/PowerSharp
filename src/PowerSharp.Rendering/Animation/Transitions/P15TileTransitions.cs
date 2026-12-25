// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws prestige, fracture and crush (FR-ANI-561). Their times and places were read from exported videos; the shapes of the pieces are PowerSharp's own.</summary>
internal static class P15TileTransitions
{
    private const int ClothStrips = 32;
    private const int ShardSectors = 15;
    private const int CrumpleColumns = 10;
    private const int CrumpleRows = 6;

    // The distances of the rings of shards from the place that is hit, in lengths of the diagonal of the page.
    private static readonly double[] s_rings = [0, 0.06, 0.16, 0.34, 1.2];

    internal static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        var options = (PresetTransitionOptions)frame.Options;
        frame.Mirror(options.InvertX, options.InvertY);
        frame.Draw(TransitionPage.Incoming);
        switch (kind)
        {
            case TransitionKind.Prestige:
                DrawPrestige(frame);
                break;
            case TransitionKind.Fracture:
                DrawFracture(frame);
                break;
            default:
                DrawCrush(frame);
                break;
        }
    }

    // The page is a cloth that is pulled up at a place near its middle.
    private static void DrawPrestige(TransitionFrame frame)
    {
        const double Grip = 0.55;
        double part = TransitionEasing.Part(frame.Time, 0.25, 0.53);
        double pulled = part * part * part;
        PagePieces.DrawBent(
            frame,
            TransitionPage.Outgoing,
            ClothStrips,
            u =>
            {
                double away = (u - Grip) / Grip;
                double x = Grip + (0.12 * pulled) + ((u - Grip) * (1 - (0.75 * pulled)));
                double lag = away * away * 0.9 * pulled * (1 - (0.3 * pulled));
                return new Vector3((float)(x * frame.Width), (float)(((-1.35 * pulled) + lag) * frame.Height), 0);
            });
    }

    // Shards around the place that is hit; the nearer ones fall first.
    private static void DrawFracture(TransitionFrame frame)
    {
        double t = frame.Time;
        double diagonal = Math.Sqrt(((double)frame.Width * frame.Width) + ((double)frame.Height * frame.Height));
        var hit = new Vector2(0.48f * frame.Width, 0.4f * frame.Height);
        double cracked = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.05, 0.3));
        for (int ring = 0; ring + 1 < s_rings.Length; ring++)
        {
            for (int sector = 0; sector < ShardSectors; sector++)
            {
                Vector2[] corners = [Corner(ring, sector), Corner(ring + 1, sector), Corner(ring + 1, sector + 1), Corner(ring, sector + 1)];
                Vector2 center = (corners[0] + corners[1] + corners[2] + corners[3]) / 4;
                ulong shard = (ulong)((ring * ShardSectors) + sector);
                double falling = Math.Max(0, t - 0.2 - (0.07 * ring) - (0.12 * frame.Random.DoubleAt(shard + 1000)));
                double turn = (frame.Random.DoubleAt(shard + 2000) - 0.5) * ((0.05 * cracked) + (3 * falling));
                double shrink = 1 - (0.05 * cracked * frame.Random.DoubleAt(shard + 3000));
                Matrix3x2 place = OpacityScaleTransitions.About(center, shrink, shrink, turn);
                place.Translation += new Vector2((float)((frame.Random.DoubleAt(shard + 4000) - 0.5) * falling * 0.3 * frame.Width), (float)(4.6 * falling * falling * frame.Height));
                PagePieces.Draw(frame, TransitionPage.Outgoing, TransitionFrame.Polygon(corners), place);
            }
        }

        Vector2 Corner(int ring, int sector)
        {
            int at = sector % ShardSectors;
            ulong index = (ulong)((ring * ShardSectors) + at);
            double angle = 2 * Math.PI * (at + (0.6 * (frame.Random.DoubleAt((ulong)at) - 0.5))) / ShardSectors;

            // The outermost ring is beyond the page, so its corners need no jitter.
            double jitter = ring == s_rings.Length - 1 ? 1 : 0.75 + (0.5 * frame.Random.DoubleAt(index + 500));
            (double sin, double cos) = DeterministicMath.SinCos(angle);
            double distance = s_rings[ring] * diagonal * jitter;
            return hit + new Vector2((float)(distance * cos), (float)(distance * sin));
        }
    }

    // The page is a grid of triangles whose corners are drawn to the middle by different ways; the ball then drops.
    private static void DrawCrush(TransitionFrame frame)
    {
        double t = frame.Time;
        double crushed = TransitionEasing.SmoothStep(TransitionEasing.Part(t, 0.02, 0.54));
        double part = TransitionEasing.Part(t, 0.55, 0.45);
        double dropped = part * part * 0.85 * frame.Height;
        double ball = 0.4 * frame.Height;
        Vector2 center = frame.Center + new Vector2(-0.03f * frame.Width, 0);
        for (int cell = 0; cell < CrumpleColumns * CrumpleRows; cell++)
        {
            int column = cell % CrumpleColumns;
            int row = cell / CrumpleColumns;
            Triangle((column, row), (column + 1, row), (column + 1, row + 1), cell);
            Triangle((column, row), (column + 1, row + 1), (column, row + 1), cell + 500);
        }

        void Triangle((int X, int Y) a, (int X, int Y) b, (int X, int Y) c, int index)
        {
            Vector2[] from = [Flat(a), Flat(b), Flat(c)];
            Vector2[] to = [Crumpled(a), Crumpled(b), Crumpled(c)];
            PagePieces.Draw(frame, TransitionPage.Outgoing, TransitionFrame.Polygon(from), PagePieces.FromTriangle(from, to), shade: 0.35 * crushed * frame.Random.DoubleAt((ulong)index + 5000));
        }

        Vector2 Flat((int X, int Y) node)
        {
            return new Vector2(node.X * frame.Width / CrumpleColumns, node.Y * frame.Height / CrumpleRows);
        }

        Vector2 Crumpled((int X, int Y) node)
        {
            Vector2 flat = Flat(node);
            Vector2 away = flat - center;
            ulong index = (ulong)((node.Y * (CrumpleColumns + 1)) + node.X);
            float length = away.Length();
            double angle = DeterministicMath.Atan2(away.Y, away.X) + (1.2 * (frame.Random.DoubleAt(index + 6000) - 0.5));
            double near = Math.Min(1, length / (0.5 * frame.Height)) * ball * (0.55 + (0.45 * frame.Random.DoubleAt(index + 7000)));
            (double sin, double cos) = DeterministicMath.SinCos(angle);
            var target = new Vector2((float)(center.X + (near * cos)), (float)(center.Y + (near * sin)));
            return Vector2.Lerp(flat, target, (float)crushed) + new Vector2(0, (float)dropped);
        }
    }
}
