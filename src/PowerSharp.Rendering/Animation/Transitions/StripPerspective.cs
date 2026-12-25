// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Animation;

/// <summary>A page that stands in space, turned about an upright axis. Depths grow away from the eye; the page of the frame lies at depth 0.</summary>
/// <param name="X">Where the left edge of the page is.</param>
/// <param name="Z">How deep it is.</param>
/// <param name="Cos">The cosine of the angle between the page and the frame.</param>
/// <param name="Sin">The sine; a positive one has the right edge deeper than the left one.</param>
internal readonly record struct TurnedPage(double X, double Z, double Cos, double Sin)
{
    /// <summary>Turns a page.</summary>
    /// <param name="axis">The place of the axis on the page, from its left edge.</param>
    /// <param name="x">Where the axis is in the frame.</param>
    /// <param name="z">How deep the axis is.</param>
    /// <param name="radians">The angle; a positive one moves what is right of the axis away from the eye.</param>
    /// <returns>The page.</returns>
    internal static TurnedPage About(double axis, double x, double z, double radians)
    {
        (double sin, double cos) = DeterministicMath.SinCos(radians);
        return new TurnedPage(x - (axis * cos), z - (axis * sin), cos, sin);
    }
}

/// <summary>
/// Draws a page that turns in space with flat strips (FR-ANI-505): each strip has a transform of its own, and all of them are cut off at the exact outline of the turned page. A turn about a level axis is one in a frame that has been turned.
/// </summary>
internal static class StripPerspective
{
    /// <summary>The number of strips.</summary>
    internal const int StripCount = 24;

    /// <summary>The distance of the eye in lengths of the longer side of the page.</summary>
    internal const double CameraDistance = 2;

    // How far a strip reaches below the next one, in lengths of the longer side of the page, so that no light comes through the seam. It is more than a pixel in frames of 200 pixels and more.
    private const float Overlap = 1 / 200f;

    // The outline of a page seen from its edge has no area.
    private const double Thin = 0.01;

    /// <summary>Gets the distance of the eye from the frame, in points.</summary>
    internal static double GetDistance(TransitionFrame frame)
    {
        return CameraDistance * Math.Max(frame.Width, frame.Height);
    }

    /// <summary>Gets how far a strip reaches below the next one, in points.</summary>
    internal static float GetOverlap(TransitionFrame frame)
    {
        return Overlap * Math.Max(frame.Width, frame.Height);
    }

    /// <summary>Gets where a point of a turned page is seen.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="page">The turned page.</param>
    /// <param name="point">The point on the page.</param>
    /// <param name="distance">The distance of the eye.</param>
    /// <returns>The point in the frame.</returns>
    internal static Vector2 Project(TransitionFrame frame, TurnedPage page, Vector2 point, double distance)
    {
        double scale = GetScale(page, point.X, distance);
        double centerX = frame.Width / 2.0;
        double centerY = frame.Height / 2.0;
        return new Vector2((float)(centerX + ((page.X + (point.X * page.Cos) - centerX) * scale)), (float)(centerY + ((point.Y - centerY) * scale)));
    }

    /// <summary>Draws a turned page.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="page">Which page.</param>
    /// <param name="turned">Where it stands.</param>
    /// <param name="contentOnly">Whether the page is drawn without its background, and then without a shade.</param>
    /// <param name="strips">The number of strips.</param>
    /// <param name="distance">The distance of the eye, or <see langword="null"/> for the usual one.</param>
    /// <param name="opacity">The opacity of the page.</param>
    /// <param name="part">The bounds of the part of the frame that is seen, or <see langword="null"/> for all of it.</param>
    internal static void Draw(TransitionFrame frame, TransitionPage page, TurnedPage turned, bool contentOnly = false, int strips = StripCount, double? distance = null, double opacity = 1, RectangleF? part = null)
    {
        double eye = distance ?? GetDistance(frame);
        double width = frame.Width;
        Vector2 topLeft = Project(frame, turned, default, eye);
        Vector2 topRight = Project(frame, turned, new Vector2(frame.Width, 0), eye);

        // A page behind the eye, or seen from its edge, shows nothing.
        if (!(eye + turned.Z > 0 && eye + turned.Z + (width * turned.Sin) > 0) || !(Math.Abs(topRight.X - topLeft.X) > Thin) || !(opacity > 0))
        {
            return;
        }

        Vector2[] corners = [topLeft, topRight, Project(frame, turned, new Vector2(frame.Width, frame.Height), eye), Project(frame, turned, new Vector2(0, frame.Height), eye)];
        Path outline = TransitionFrame.Polygon(corners);
        if (!frame.IsSeen(outline, Matrix3x2.Identity, part))
        {
            return;
        }

        using BuilderScope clip = frame.Builder.Clip(frame.Builder.AddPath(outline));
        bool isLayer = opacity < 1;
        if (isLayer)
        {
            frame.Builder.PushLayer(new Graphics.Layers.LayerParams((float)opacity, isolated: true));
        }

        float centerY = frame.Height / 2;
        float overlap = GetOverlap(frame);
        for (int i = 0; i < strips; i++)
        {
            double from = width * i / strips;
            double to = width * (i + 1) / strips;
            float left = Project(frame, turned, new Vector2((float)from, 0), eye).X;
            float right = Project(frame, turned, new Vector2((float)to, 0), eye).X;

            // The larger end decides, so that the content reaches the outline everywhere.
            double scaleY = Math.Max(GetScale(turned, from, eye), GetScale(turned, to, eye));
            double scaleX = (right - left) / (to - from);
            var place = new Matrix3x2((float)scaleX, 0, 0, (float)scaleY, (float)(left - (from * scaleX)), (float)(centerY - (centerY * scaleY)));
            float end = i == strips - 1 ? right : right + (right > left ? overlap : -overlap);
            Path area = TransitionFrame.Rectangle(Math.Min(left, end), Math.Min(corners[0].Y, corners[1].Y), Math.Max(left, end), Math.Max(corners[2].Y, corners[3].Y));
            if (!frame.IsSeen(area, Matrix3x2.Identity, part))
            {
                continue;
            }

            using BuilderScope strip = frame.Builder.Clip(frame.Builder.AddPath(area));

            // The strip is drawn as a whole before it is cut, so that its edge is blended once and not with every object on the page.
            using BuilderScope whole = frame.Builder.Layer(new Graphics.Layers.LayerParams(1, isolated: true));
            if (contentOnly)
            {
                frame.DrawContent(page, place);
            }
            else
            {
                frame.Draw(page, place);
            }
        }

        if (!contentOnly)
        {
            frame.Fill(TransitionFrame.Black, GetShade(turned.Cos), outline);
        }

        if (isLayer)
        {
            frame.Builder.PopLayer();
        }
    }

    // Measured by eye: a page stays bright until it is turned far.
    private static double GetShade(double cos)
    {
        double turned = 1 - Math.Abs(cos);
        return 0.5 * turned * turned;
    }

    private static double GetScale(TurnedPage page, double x, double distance)
    {
        return distance / (distance + page.Z + (x * page.Sin));
    }
}
