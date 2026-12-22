// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Rendering.Vision;

/// <summary>
/// Finds a place for the badge of each element (FR-AIX-171): inside the image, off other badges, and off text where there is room. The same input always
/// gives the same places.
/// </summary>
internal static class MarkPlacer
{
    // The costs of a place. Its position in the list of places adds a little, so that the corner at the top left wins when nothing is in the way.
    private const double TextCost = 100;
    private const double SmallElementCost = 40;
    private const double DetachedCost = 25;
    private const double OrderCost = 0.25;
    private const int MostSteps = 24;

    /// <summary>Gets the height of badges in an image: a sixty-fourth of its long edge, from 16 to 26 pixels, and never more than its short edge.</summary>
    internal static int GetBadgeHeight(int width, int height)
    {
        int wanted = Math.Clamp((int)Math.Round(Math.Max(width, height) / 64.0, MidpointRounding.ToEven), 16, 26);
        return Math.Min(wanted, Math.Min(width, height));
    }

    /// <summary>Places the badges.</summary>
    /// <param name="entries">The elements, without badges.</param>
    /// <param name="text">Where the image shows text.</param>
    /// <param name="width">The width of the image.</param>
    /// <param name="height">The height of the image.</param>
    /// <returns>The elements with their badges, in the order given; one for which the image has no room has none.</returns>
    internal static MarkMapEntry[] Place(IReadOnlyList<MarkMapEntry> entries, IReadOnlyList<PixelBounds> text, int width, int height)
    {
        int badgeHeight = GetBadgeHeight(width, height);
        var image = new PixelBounds(0, 0, width, height);
        MarkMapEntry[] placed = [.. entries];
        var badges = new List<PixelBounds>(placed.Length);

        // Small elements have the fewest places that belong to them alone, so they choose first.
        foreach (int index in Enumerable.Range(0, placed.Length).OrderBy(i => (long)placed[i].Bounds.Width * placed[i].Bounds.Height).ThenBy(static i => i))
        {
            int badgeWidth = MarkGlyphs.GetBadgeWidth(placed[index].Mark, badgeHeight);
            if (badgeWidth <= width && Find(placed, index, badgeWidth, badgeHeight, text, badges, image) is { } badge)
            {
                badges.Add(badge);
                placed[index] = placed[index] with { Badge = badge };
            }
        }

        return placed;
    }

    private static PixelBounds? Find(MarkMapEntry[] entries, int index, int w, int h, IReadOnlyList<PixelBounds> text, List<PixelBounds> badges, PixelBounds image)
    {
        PixelBounds element = Cut(entries[index].Bounds, image);
        PixelBounds? best = null;
        double bestCost = double.PositiveInfinity;
        int order = 0;
        foreach ((int x, int y) in GetNearPlaces(element, w, h))
        {
            Try(x, y, order++ * OrderCost);
        }

        if (bestCost < DetachedCost)
        {
            return best;
        }

        // Everything near the element is taken: go over the whole image and prefer what is close.
        int step = Math.Max(h / 2, 1);
        for (int y = 0; y + h <= image.Height; y += step)
        {
            for (int x = 0; x + w <= image.Width; x += step)
            {
                Try(x, y, DetachedCost + (GetDistance(new PixelBounds(x, y, w, h), element) * 2 / h));
            }
        }

        return best;

        void Try(int x, int y, double cost)
        {
            // A place that only sticks out of the image is moved inside.
            var place = new PixelBounds(Math.Clamp(x, 0, image.Width - w), Math.Clamp(y, 0, image.Height - h), w, h);
            if (cost >= bestCost)
            {
                return;
            }

            PixelBounds around = place.Inflate(1);
            foreach (PixelBounds badge in badges)
            {
                if (around.Intersects(badge))
                {
                    return;
                }
            }

            double area = (double)w * h;
            foreach (PixelBounds run in text)
            {
                cost += TextCost * place.GetOverlap(run) / area;
            }

            for (int i = 0; i < entries.Length && cost < bestCost; i++)
            {
                // A badge must not hide most of a small element, its own included.
                PixelBounds other = entries[i].Bounds;
                double size = (double)other.Width * other.Height;
                if (size < 6 * area)
                {
                    cost += SmallElementCost * place.GetOverlap(other) / size;
                }
            }

            if (cost < bestCost)
            {
                (best, bestCost) = (place, cost);
            }
        }
    }

    private static IEnumerable<(int X, int Y)> GetNearPlaces(PixelBounds e, int w, int h)
    {
        int right = e.Right - w;
        int bottom = e.Bottom - h;

        // On the corners, then beside them, then inside of them.
        yield return (e.X - (w / 2), e.Y - (h / 2));
        yield return (e.X, e.Y - h);
        yield return (e.X - w, e.Y);
        yield return (e.X, e.Y);
        yield return (e.Right - (w / 2), e.Y - (h / 2));
        yield return (right, e.Y - h);
        yield return (e.Right, e.Y);
        yield return (right, e.Y);
        yield return (e.X - (w / 2), e.Bottom - (h / 2));
        yield return (e.X, e.Bottom);
        yield return (e.X - w, bottom);
        yield return (e.X, bottom);
        yield return (e.Right - (w / 2), e.Bottom - (h / 2));
        yield return (right, e.Bottom);
        yield return (e.Right, bottom);
        yield return (right, bottom);

        // Along the edges, outside and then inside.
        foreach (int x in Steps(e.X, right, w))
        {
            yield return (x, e.Y - h);
            yield return (x, e.Bottom);
        }

        foreach (int y in Steps(e.Y, bottom, h))
        {
            yield return (e.X - w, y);
            yield return (e.Right, y);
        }

        foreach (int x in Steps(e.X, right, w))
        {
            yield return (x, e.Y);
            yield return (x, bottom);
        }

        foreach (int y in Steps(e.Y, bottom, h))
        {
            yield return (e.X, y);
            yield return (right, y);
        }
    }

    private static IEnumerable<int> Steps(int from, int to, int size)
    {
        int step = Math.Max((size / 2) + 1, (to - from) / MostSteps);
        for (int at = from + step; at < to; at += step)
        {
            yield return at;
        }
    }

    /// <summary>Gets the part of an element that is in the image; the element touches it.</summary>
    internal static PixelBounds Cut(PixelBounds element, PixelBounds image)
    {
        int x = Math.Clamp(element.X, 0, image.Width - 1);
        int y = Math.Clamp(element.Y, 0, image.Height - 1);
        return new PixelBounds(x, y, Math.Max(Math.Min(element.Right, image.Width) - x, 1), Math.Max(Math.Min(element.Bottom, image.Height) - y, 1));
    }

    /// <summary>Gets how far two rectangles are apart; 0 when they touch.</summary>
    internal static double GetDistance(PixelBounds a, PixelBounds b)
    {
        double x = Math.Max(0, Math.Max(a.X - b.Right, b.X - a.Right));
        double y = Math.Max(0, Math.Max(a.Y - b.Bottom, b.Y - a.Bottom));
        return Math.Sqrt((x * x) + (y * y));
    }
}
