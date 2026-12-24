// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>What the faces of a 3D chart are drawn with.</summary>
internal sealed class SolidPainter(ChartScene scene, ChartProjection projection, FaceShading shading)
{
    /// <summary>Draws the faces of a solid that the camera sees.</summary>
    /// <param name="solid">The solid.</param>
    /// <param name="style">Its format.</param>
    /// <param name="pictures">Where a picture goes, or <see langword="null"/> for every face.</param>
    /// <param name="unit">The length of the unit of stacked pictures in the space of the chart, or 0.</param>
    internal void Draw(SceneSolid solid, ChartElementStyle style, PictureOptions? pictures = null, double unit = 0)
    {
        ArgumentNullException.ThrowIfNull(solid);
        ArgumentNullException.ThrowIfNull(style);
        List<SolidFace> visible = [.. solid.Faces.Where(face => projection.IsFacing(face.Points[0], face.Normal))];
        if (visible.Count == 0 || style.IsEmpty)
        {
            return;
        }

        if (style.Fill is PictureFill picture)
        {
            foreach (SolidFace face in visible)
            {
                DrawPicture(face, style, picture, pictures ?? new PictureOptions(), solid.IsHorizontal, unit);
            }

            return;
        }

        List<SolidFace> sides = solid.IsRound ? Connect(visible) : [];
        bool isOpaque = IsOpaque(style.Fill);
        if (isOpaque && visible.Count > 1)
        {
            // Under the edges between two faces there is a color of the solid, not what is behind it.
            Fill(GetHull(visible), style with { Overlay = null }, visible[0]);
        }

        for (int i = 0; i < sides.Count; i++)
        {
            // Each part of a round side goes on under the ones after it.
            Fill(GetSide(sides, i, isOpaque ? sides.Count - 1 : i), style with { Overlay = null }, sides[i]);
        }

        if (sides.Count > 0 && style is { Overlay: { } overlay, Fill: not (null or NoFill) })
        {
            // A pattern goes on around the side.
            scene.Paint(GetSide(sides, 0, sides.Count - 1), new ChartElementStyle(overlay.GetFill(style.Fill, scene.Resolve)));
        }

        foreach (SolidFace face in solid.IsRound ? visible.Where(static face => face.Side == SolidSide.End) : visible)
        {
            Fill(ToPath(face.Points), style, face);
        }

        if (style.Line is { Fill: not (null or NoFill) })
        {
            ChartElementStyle line = SpaceLine.Get(new ChartElementStyle(null, style.Line));
            if (solid.IsRound)
            {
                scene.Paint(GetHull(visible), line);
            }

            foreach (SolidFace face in solid.IsRound ? visible.Where(static face => face.Side == SolidSide.End) : visible)
            {
                scene.Paint(ToPath(face.Points), line);
            }
        }
    }

    /// <summary>Draws a flat shape that can be seen from both sides.</summary>
    /// <param name="points">The corners.</param>
    /// <param name="style">The format.</param>
    /// <param name="normal">The direction outwards, or <see langword="null"/> for the side of the camera.</param>
    internal void DrawSheet(IReadOnlyList<ScenePoint> points, ChartElementStyle style, ScenePoint? normal = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(style);
        if (points.Count > 2 && (normal ?? BarSolids.GetNormal(points)) is { } outwards)
        {
            FaceLight light = GetLight(points[0], outwards);
            Path path = ToPath(points);
            scene.Paint(path, SpaceLine.Get(style) with { Fill = FaceShading.Shade(style.Fill, light, scene.Resolve) });
            Overlay(path, style.Fill, light);
        }
    }

    /// <summary>Gets the light on a flat shape as the camera sees it.</summary>
    internal FaceLight GetLight(ScenePoint point, ScenePoint normal)
    {
        return shading.Get(point, projection.IsFacing(point, normal) ? normal : normal * -1);
    }

    /// <summary>Projects a polygon.</summary>
    internal Path ToPath(IReadOnlyList<ScenePoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var path = new PathBuilder();
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 place = ToVector(points[i]);
            _ = i == 0 ? path.MoveTo(place) : path.LineTo(place);
        }

        return path.Close().ToPath();
    }

    internal static bool IsOpaque(Fill? fill, Func<ColorSpec, float> getAlpha)
    {
        ArgumentNullException.ThrowIfNull(getAlpha);
        return fill is SolidFill solid && getAlpha(solid.Color) >= 1;
    }

    private bool IsOpaque(Fill? fill)
    {
        return IsOpaque(fill, color => scene.Resolve(color).A);
    }

    private void Fill(Path path, ChartElementStyle style, SolidFace face)
    {
        scene.Paint(path, new ChartElementStyle(FaceShading.Shade(style.Fill, shading.Get(face.Points[0], face.IsLitFromBehind ? face.Normal * -1 : face.Normal), scene.Resolve), null, style.Effects) { Overlay = style.Overlay });
    }

    private Path GetSide(List<SolidFace> sides, int first, int last)
    {
        return ToPath([.. sides[first..(last + 1)].Select(static face => face.Points[0]), sides[last].Points[1], sides[last].Points[2], .. sides[first..(last + 1)].AsEnumerable().Reverse().Select(static face => face.Points[3])]);
    }

    private void DrawPicture(SolidFace face, ChartElementStyle style, PictureFill picture, PictureOptions options, bool isHorizontal, double unit)
    {
        bool isShown = face.Side switch
        {
            SolidSide.Front => options.ApplyToFront,
            SolidSide.Side => options.ApplyToSides,
            _ => options.ApplyToEnd,
        };
        Path path = ToPath(face.Points);
        FaceLight light = shading.Get(face.Points[0], face.Normal);
        if (!isShown)
        {
            // Measured: a face without the picture is black.
            scene.Paint(path, SpaceLine.Get(style) with { Fill = ChartPictureFill.Empty });
            return;
        }

        ChartPictureFill.DrawFace(scene, projection, face, picture, options, isHorizontal, unit);
        Overlay(path, picture, light);
        scene.Paint(path, SpaceLine.Get(style) with { Fill = null });
    }

    private void Overlay(Path path, Fill? fill, FaceLight light)
    {
        if (fill is PictureFill && light.GetOverlay() is var (gray, opacity))
        {
            scene.Paint(path, new ChartElementStyle(new SolidFill(ColorSpec.FromSrgb(gray, gray, gray).WithAlpha(Primitives.Ratio.FromFraction(opacity)))));
        }
    }

    // The parts of the side that are seen are next to each other, but the first one need not be the first of the list.
    private static List<SolidFace> Connect(List<SolidFace> visible)
    {
        List<SolidFace> sides = [.. visible.Where(static face => face.Side != SolidSide.End)];
        for (int i = 1; i < sides.Count; i++)
        {
            if (sides[i - 1].Points[1] != sides[i].Points[0])
            {
                return [.. sides[i..], .. sides[..i]];
            }
        }

        return sides;
    }

    private Path GetHull(List<SolidFace> faces)
    {
        Vector2[] points = [.. faces.SelectMany(static face => face.Points).Select(ToVector).Distinct().OrderBy(static point => point.X).ThenBy(static point => point.Y)];
        if (points.Length < 3)
        {
            return new PathBuilder().ToPath();
        }

        var hull = new List<Vector2>();
        Add(points);
        Array.Reverse(points);
        Add(points);
        var path = new PathBuilder();
        for (int i = 0; i < hull.Count; i++)
        {
            _ = i == 0 ? path.MoveTo(hull[i]) : path.LineTo(hull[i]);
        }

        return path.Close().ToPath();

        // Both halves end where the other one starts.
        void Add(Vector2[] sorted)
        {
            int start = hull.Count;
            foreach (Vector2 point in sorted)
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], point) <= 0)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(point);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        static double Cross(Vector2 a, Vector2 b, Vector2 c)
        {
            return (((double)b.X - a.X) * ((double)c.Y - a.Y)) - (((double)b.Y - a.Y) * ((double)c.X - a.X));
        }
    }

    /// <summary>Projects a point.</summary>
    internal Vector2 ToVector(ScenePoint point)
    {
        ChartPlace place = projection.Project(point);
        return new Vector2((float)place.X, (float)place.Y);
    }
}
