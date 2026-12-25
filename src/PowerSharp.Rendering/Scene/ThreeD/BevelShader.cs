// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using GradientStop = PowerSharp.Graphics.Paints.GradientStop;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The front of a shape with its top bevel (RR-FMT-036): a band along every side of the silhouette, whose light changes across it with the
/// <see cref="BevelProfiles"/>, around a face that looks at the viewer.
/// </summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625: the band lies inside of the silhouette, line included; its corners are mitered, reentrant ones too; and a bevel wider than the
/// shape allows is cut off where the bands of opposite sides meet.
/// </remarks>
internal sealed class BevelShader
{
    /// <summary>How far bands reach over their edges, so that none shows between two of them. The clip of the caller or the content below ends them.</summary>
    private const float Overlap = 0.2f;

    /// <summary>
    /// The same along a curve, whose sides have nearly one color: more than a pixel at 72 dpi, so that the smooth edge of a band lies on the band before it and not on the face below.
    /// </summary>
    private const float OverlapOfCurves = 1;

    /// <summary>The narrowest detail across a band, a pixel at 96 dpi. A gradient is sampled once for each pixel, so that a narrower line would become a row of dots.</summary>
    private const float Detail = 0.75f;

    private const int MaxSteps = 24;

    /// <summary>The schema default of the width and the height of a bevel.</summary>
    private static readonly Length s_defaultSize = new(76_200);

    private readonly Silhouette _silhouette;
    private readonly MaterialShading _shading;
    private readonly List<Side> _sides = [];
    private readonly List<List<(float Depth, SurfaceLight Light)>> _bands = [];
    private readonly float _lineWidth;

    /// <summary>Prepares the bands.</summary>
    /// <param name="silhouette">The silhouette, in points of the shape.</param>
    /// <param name="shading">The light and the material.</param>
    /// <param name="bevel">The bevel, or <see langword="null"/> for a flat front.</param>
    /// <param name="flip">Minus 1 for each axis on which the shape is flipped, else 1. A rotation turns the lights with the shape, a flip does not flip them.</param>
    /// <param name="lineWidth">The width of the line inside of the silhouette, or 0.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    internal BevelShader(Silhouette silhouette, MaterialShading shading, Bevel3D? bevel, Vector2 flip, float lineWidth, CancellationToken cancellationToken)
    {
        _silhouette = silhouette;
        _shading = shading;
        _lineWidth = lineWidth;
        float width = bevel is null ? 0 : Math.Max((bevel.Width ?? s_defaultSize).ToPagePoints(), 0);
        float height = bevel is null ? 0 : Math.Max((bevel.Height ?? s_defaultSize).ToPagePoints(), 0);
        if (width > 0 && height > 0 && silhouette.SideCount <= Silhouette.MaxSides)
        {
            Width = width;
        }

        // A line that is wider than the bevel, or without one, is a band of its color.
        Depth = Math.Max(Width, lineWidth);
        if (!(Depth > 0) || silhouette.SideCount > Silhouette.MaxSides)
        {
            Depth = 0;
            return;
        }

        // No band is deeper than the largest circle in the shape; its radius is sampled and gets a margin.
        const float Margin = 1.25f;
        Depth = Math.Min(Depth, silhouette.GetInradius(cancellationToken) * Margin);

        (double Rise, double Run, double Length)[] profile = Width > 0 ? GetSlopes(BevelProfiles.Get(bevel?.Preset ?? BevelPreset.Circle), Width, height) : [];
        foreach (Vector2[] loop in silhouette.Loops)
        {
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 start = loop[i];
                Vector2 end = loop[(i + 1) % loop.Length];
                var along = Vector2.Normalize(end - start);
                var before = Vector2.Normalize(start - loop[(i + loop.Length - 1) % loop.Length]);
                var after = Vector2.Normalize(loop[(i + 2) % loop.Length] - end);
                Vector2 startMiter = Silhouette.GetMiter(before, along);
                Vector2 endMiter = Silhouette.GetMiter(along, after);
                float closing = Vector2.Dot(startMiter - endMiter, along);
                float end0 = closing > 0 ? Math.Min(Depth, Vector2.Distance(start, end) / closing) : Depth;
                _sides.Add(new Side(start, end, along, startMiter, endMiter, end0));
                _bands.Add(GetBand(profile, new Vector2(along.Y, -along.X) * flip));
            }
        }

        FindCrossings(cancellationToken);
    }

    /// <summary>Gets the width of the bevel in points; 0 for a flat front.</summary>
    internal float Width { get; }

    /// <summary>Gets the width of the bands: that of the bevel or that of the line, the larger one.</summary>
    internal float Depth { get; }

    /// <summary>Draws the front.</summary>
    /// <param name="builder">The builder, in the space of the shape.</param>
    /// <param name="face">Gets the color of the face for a light on it.</param>
    /// <param name="line">The same for the line, or <see langword="null"/> when it has the colors of the face.</param>
    internal void Draw(DisplayListBuilder builder, Func<SurfaceLight, ColorF> face, Func<SurfaceLight, ColorF>? line)
    {
        ColorF front = face(_shading.Facing);
        builder.FillPath(builder.AddPath(_silhouette.ToPath()), builder.AddPaint(new SolidPaint(front)));
        if (!(Depth > 0))
        {
            return;
        }

        var paints = new PaintId?[_sides.Count];
        for (int i = 0; i < paints.Length; i++)
        {
            if (GetPaint(_sides[i], _bands[i], face, line) is { } paint && !(paint is SolidPaint solid && solid.Color == front))
            {
                paints[i] = builder.AddPaint(paint);
            }
        }

        // Where bands cross, the nearest side wins: their parts are drawn from the inside to the outside.
        int steps = Math.Clamp((int)MathF.Ceiling(Depth * 2), 4, MaxSteps);
        for (int step = steps - 1; step >= 0; step--)
        {
            for (int i = 0; i < paints.Length; i++)
            {
                Side side = _sides[i];
                float from = Depth * step / steps;
                if (from >= side.Depth || (!side.IsCrossed && step > 0))
                {
                    continue;
                }

                float to = side.IsCrossed ? Math.Min(side.Depth, Depth * (step + 2) / steps) : side.Depth;
                Fill(builder, side, step == 0 ? -2 * Overlap : from, to, paints[i] ?? builder.AddPaint(new SolidPaint(front)));
            }
        }
    }

    /// <summary>Tells whether the front has any other color than the given one.</summary>
    internal bool IsVisible(Func<SurfaceLight, ColorF> colorOf, ColorF neutral)
    {
        return colorOf(_shading.Facing) != neutral || _bands.Exists(band => band.Exists(point => colorOf(point.Light) != neutral));
    }

    private static void Fill(DisplayListBuilder builder, Side side, float from, float to, PaintId paint)
    {
        Vector2 over = side.Along * (Silhouette.IsSmooth(side.EndMiter) ? OverlapOfCurves : Overlap);
        var path = new PathBuilder()
            .MoveTo(side.StartAt(from))
            .LineTo(side.EndAt(from) + over)
            .LineTo(side.EndAt(to) + over)
            .LineTo(side.StartAt(to))
            .Close()
            .ToPath();
        builder.FillPath(builder.AddPath(path), paint);
    }

    // The slopes along the profile, which are the same for all sides: how far each part rises and runs, and its length.
    private static (double Rise, double Run, double Length)[] GetSlopes(ReadOnlySpan<double> profile, float width, float height)
    {
        var slopes = new (double Rise, double Run, double Length)[profile.Length];
        for (int i = 0; i < slopes.Length; i++)
        {
            double tilt = profile[i] * Math.PI / 180;
            double rise = DeterministicMath.Sin(tilt) * height;
            double run = DeterministicMath.Cos(tilt) * width;
            slopes[i] = (rise, run, Math.Sqrt((rise * rise) + (run * run)));
        }

        return slopes;
    }

    /// <summary>Gets the light across the band of a side with the given normal to the outside.</summary>
    private List<(float Depth, SurfaceLight Light)> GetBand(ReadOnlySpan<(double Rise, double Run, double Length)> profile, Vector2 normal)
    {
        var band = new List<(float Depth, SurfaceLight Light)>(profile.Length + 2);
        if (Width > 0)
        {
            var lights = new SurfaceLight[profile.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                (double rise, double run, double length) = profile[i];
                lights[i] = _shading.Shade(normal.X * rise / length, normal.Y * rise / length, run / length);
            }

            // How many parts on each side of one take part in its light.
            int reach = (int)(Detail * profile.Length / Width / 2);
            for (int i = 0; i < lights.Length && Width * i <= Depth * lights.Length; i++)
            {
                band.Add((Width * (i + 0.75f) / lights.Length, GetMean(lights.AsSpan(Math.Max(i - reach, 0)..Math.Min(i + reach + 1, lights.Length)))));
            }

            band.Add((Math.Min(Width, Depth), band[^1].Light));
        }

        if (Depth > Width)
        {
            band.Add((Width, _shading.Facing));
            band.Add((Depth, _shading.Facing));
        }

        return band;
    }

    private static SurfaceLight GetMean(ReadOnlySpan<SurfaceLight> lights)
    {
        SurfaceLight mean = lights[0];
        for (int i = 1; i < lights.Length; i++)
        {
            mean = SurfaceLight.Lerp(mean, lights[i], 1f / (i + 1));
        }

        return mean;
    }

    private Paint GetPaint(Side side, List<(float Depth, SurfaceLight Light)> band, Func<SurfaceLight, ColorF> face, Func<SurfaceLight, ColorF>? line)
    {
        var stops = new List<GradientStop>(band.Count + 2);
        bool isLine = line is not null && _lineWidth > 0;
        SurfaceLight last = band[0].Light;
        float lastDepth = 0;
        foreach ((float depth, SurfaceLight light) in band)
        {
            if (isLine && depth > _lineWidth)
            {
                SurfaceLight between = depth > lastDepth ? SurfaceLight.Lerp(last, light, (_lineWidth - lastDepth) / (depth - lastDepth)) : light;
                Add(_lineWidth, line!(between));
                Add(_lineWidth, face(between));
                isLine = false;
            }

            Add(depth, isLine ? line!(light) : face(light));
            (last, lastDepth) = (light, depth);
        }

        if (stops.TrueForAll(stop => stop.Color == stops[0].Color))
        {
            return new SolidPaint(stops[0].Color);
        }

        var inward = new Vector2(-side.Along.Y, side.Along.X);
        return new LinearGradientPaint(side.Start, side.Start + (inward * Depth), GradientStops.Create([.. stops]));

        void Add(float depth, ColorF color)
        {
            // Of equal colors in a row only the first and the last count.
            if (stops.Count > 1 && stops[^1].Color == color && stops[^2].Color == color)
            {
                stops.RemoveAt(stops.Count - 1);
            }

            stops.Add(new GradientStop(Math.Clamp(depth / Depth, 0, 1), color));
        }
    }

    /// <summary>Finds the sides whose bands lie over those of others; neighbors only touch.</summary>
    private void FindCrossings(CancellationToken cancellationToken)
    {
        Span<Vector2> first = stackalloc Vector2[4];
        Span<Vector2> second = stackalloc Vector2[4];
        for (int i = 0; i < _sides.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _sides[i].GetCorners(first);
            for (int j = i + 1; j < _sides.Count; j++)
            {
                if ((_sides[i].Max.X <= _sides[j].Min.X) || (_sides[j].Max.X <= _sides[i].Min.X) || (_sides[i].Max.Y <= _sides[j].Min.Y) || (_sides[j].Max.Y <= _sides[i].Min.Y))
                {
                    continue;
                }

                _sides[j].GetCorners(second);
                if (!IsSeparated(first, second) && !IsSeparated(second, first))
                {
                    _sides[i] = _sides[i] with { IsCrossed = true };
                    _sides[j] = _sides[j] with { IsCrossed = true };
                }
            }
        }
    }

    /// <summary>Tells whether a side of the first convex polygon has the second one on its outside.</summary>
    private static bool IsSeparated(ReadOnlySpan<Vector2> polygon, ReadOnlySpan<Vector2> other)
    {
        const float Touch = 0.02f;
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 side = polygon[(i + 1) % polygon.Length] - polygon[i];
            float length = side.Length();
            if (length < 1e-4f)
            {
                continue;
            }

            float nearest = float.MinValue;
            foreach (Vector2 point in other)
            {
                Vector2 offset = point - polygon[i];
                nearest = Math.Max(nearest, ((side.X * offset.Y) - (side.Y * offset.X)) / length);
            }

            if (nearest <= Touch)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>One side of the silhouette with its band.</summary>
    /// <param name="Start">The start of the side.</param>
    /// <param name="End">The end.</param>
    /// <param name="Along">The direction.</param>
    /// <param name="StartMiter">How the start moves for each point of depth.</param>
    /// <param name="EndMiter">How the end moves.</param>
    /// <param name="Depth">The depth of the band, which ends where its miters meet.</param>
    private readonly record struct Side(Vector2 Start, Vector2 End, Vector2 Along, Vector2 StartMiter, Vector2 EndMiter, float Depth)
    {
        /// <summary>Gets a value indicating whether the band lies over another one.</summary>
        internal bool IsCrossed { get; init; }

        internal Vector2 Min { get; } = Vector2.Min(Vector2.Min(Start, End), Vector2.Min(Start + (StartMiter * Depth), End + (EndMiter * Depth)));

        internal Vector2 Max { get; } = Vector2.Max(Vector2.Max(Start, End), Vector2.Max(Start + (StartMiter * Depth), End + (EndMiter * Depth)));

        internal Vector2 StartAt(float depth)
        {
            return Start + (StartMiter * depth);
        }

        internal Vector2 EndAt(float depth)
        {
            return End + (EndMiter * depth);
        }

        internal void GetCorners(Span<Vector2> corners)
        {
            corners[0] = Start;
            corners[1] = End;
            corners[2] = EndAt(Depth);
            corners[3] = StartAt(Depth);
        }
    }
}
