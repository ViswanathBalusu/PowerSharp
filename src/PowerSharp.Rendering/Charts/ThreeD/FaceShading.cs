// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>How a light changes a color: it is multiplied by a factor, and a highlight is added.</summary>
internal readonly record struct FaceLight(double Factor, double Highlight)
{
    /// <summary>Gets the light that changes nothing.</summary>
    internal static FaceLight None { get; } = new(1, 0);

    /// <summary>Gets the gray with an opacity that has the same result over any color, or <see langword="null"/> for none.</summary>
    internal (byte Gray, double Opacity)? GetOverlay()
    {
        double opacity = Math.Clamp(Math.Max(1 - Factor, Highlight), 0, 1);
        return opacity < 0.5 / 255 ? null : ((byte)Math.Round(255 * Math.Min(1, Highlight / opacity)), opacity);
    }
}

/// <summary>The lights that PowerPoint has for its 3D charts.</summary>
internal enum SceneLightKind
{
    /// <summary>The light of bars, lines, areas and their walls: it turns with the chart.</summary>
    Solids = 0,

    /// <summary>The light of a pie: from the upper left of the viewer.</summary>
    Pie = 1,

    /// <summary>The light of surfaces and their walls: from the upper right of the viewer.</summary>
    Surface = 2,
}

/// <summary>Lights the faces of a 3D chart (T17.14.04, RR-CHR-153). The numbers were fitted to the pictures of PowerPoint.</summary>
internal sealed class FaceShading
{
    private const double HighlightStrength = 0.2027;
    private const double HighlightPower = 30;
    private static readonly double s_diagonal = 1 / Math.Sqrt(3);
    private readonly ChartProjection _projection;
    private readonly ScenePoint _light;
    private readonly bool _isTurned;
    private readonly double _ambient;
    private readonly double _diffuse;

    internal FaceShading(ChartProjection projection, SceneLightKind kind, ChartGeometryParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(parameters);
        _projection = projection;
        (_ambient, _diffuse) = (parameters.AmbientLight, parameters.DiffuseLight);
        _isTurned = kind != SceneLightKind.Solids;
        if (_isTurned)
        {
            _light = new ScenePoint(kind == SceneLightKind.Pie ? -s_diagonal : s_diagonal, s_diagonal, -s_diagonal);
            return;
        }

        // The light stays with the chart, but always on the side of the viewer.
        (double sin, double cos) = projection.View.IsRightAngle ? (0, 1) : projection.View.GetTurn();
        _light = new ScenePoint(sin < 0 ? -0.3197 : 0.3197, 0.4775, cos < 0 ? 0.8184 : -0.8184);
    }

    /// <summary>Gets the light on a face.</summary>
    /// <param name="point">A point of the face.</param>
    /// <param name="normal">Its normal with the length 1.</param>
    internal FaceLight Get(ScenePoint point, ScenePoint normal)
    {
        ScenePoint camera = _projection.ToCamera(point).Normalize();
        if (_isTurned)
        {
            (normal, camera) = (_projection.Turn(normal), _projection.Turn(camera));
        }

        double factor = _ambient + (_diffuse * Math.Max(0, normal.Dot(_light)));
        double shine = Math.Max(0, normal.Dot((_light + camera).Normalize()));
        double highlight = HighlightStrength * DeterministicMath.Pow(shine, HighlightPower);
        return double.IsFinite(factor + highlight) ? new FaceLight(Math.Min(1, factor), highlight) : FaceLight.None;
    }

    /// <summary>Applies a light to the colors of a fill. A picture keeps its own; <see cref="FaceLight.GetOverlay"/> goes over it.</summary>
    internal static Fill? Shade(Fill? fill, FaceLight light, Func<ColorSpec, ColorF> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        return fill switch
        {
            SolidFill solid => new SolidFill(Shade(solid.Color, light, resolve)),
            GradientFill gradient => gradient with { Stops = [.. gradient.Stops.Select(stop => stop with { Color = Shade(stop.Color, light, resolve) })] },
            PatternFill pattern => pattern with
            {
                Foreground = pattern.Foreground is { } front ? Shade(front, light, resolve) : null,
                Background = pattern.Background is { } back ? Shade(back, light, resolve) : null,
            },
            _ => fill,
        };
    }

    /// <summary>Applies a light to a color.</summary>
    internal static ColorSpec Shade(ColorSpec color, FaceLight light, Func<ColorSpec, ColorF> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        ColorF plain = resolve(color);
        var lit = ColorSpec.FromSrgb(Channel(plain.R), Channel(plain.G), Channel(plain.B));
        return plain.A >= 1 ? lit : lit.WithAlpha(Ratio.FromFraction(plain.A));

        byte Channel(float value)
        {
            return (byte)Math.Round(255 * Math.Clamp((value * light.Factor) + light.Highlight, 0, 1));
        }
    }
}
