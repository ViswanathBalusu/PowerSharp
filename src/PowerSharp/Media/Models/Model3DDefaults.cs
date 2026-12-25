// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Objects;

/// <summary>
/// The view, the lights and the placeholder poster of a new 3D model. The view and the lights are those that PowerPoint 16.0 build 20625 gives a model that it adds: the model is scaled so that its largest side
/// is one metre, turned about the center of its bounds, and seen with a field of view of 45 degrees from the distance at which the sphere around it fills the view.
/// </summary>
internal static class Model3DDefaults
{
    // PowerPoint places the scene with 36,000,000 EMU for a metre.
    private const double EmuPerMeter = 36_000_000;
    private const double HalfFieldOfView = Math.PI / 8;

    /// <summary>Gets the lights: an ambient light and three point lights.</summary>
    public static ImmutableArray<Model3DLight> Lights { get; } =
    [
        new(Model3DLightKind.Ambient, true, Color(50, 50, 50), 0.5),
        Point(Color(100, 75, 50), 9.765625, 21_959_998, 70_920_001, 16_344_003),
        Point(Color(40, 60, 95), 12.25, -37_964_106, 51_130_435, 57_631_972),
        Point(Color(86.837, 72.7, 100), 3.125, -37_739_122, 58_056_624, -34_769_649),
    ];

    /// <summary>Makes the view of a model.</summary>
    /// <param name="bounds">The bounds of the model in metres, or <see langword="null"/> when the model states none.</param>
    /// <param name="frame">The size of the frame.</param>
    /// <returns>The view and the size of the viewport.</returns>
    public static (Model3DView View, Length Viewport) View(Box3D? bounds, Size2D frame)
    {
        Box3D box = bounds is { } given && IsUsable(given) ? given : new Box3D(-0.5, -0.5, -0.5, 0.5, 0.5, 0.5);
        double largest = Math.Max(box.MaxX - box.MinX, Math.Max(box.MaxY - box.MinY, box.MaxZ - box.MinZ));
        double scale = 1 / largest;
        double halfX = (box.MaxX - box.MinX) * scale / 2;
        double halfY = (box.MaxY - box.MinY) * scale / 2;
        double halfZ = (box.MaxZ - box.MinZ) * scale / 2;
        double radius = Math.Sqrt((halfX * halfX) + (halfY * halfY) + (halfZ * halfZ));
        double distance = radius / DeterministicMath.Sin(HalfFieldOfView);
        var view = new Model3DView(
            new Point3D(default, default, Meters(distance)),
            new Vector3D(default, Meters(1), default),
            default,
            Angle.FromDegrees(45),
            default,
            Scale3D.Identity,
            new Vector3D(Meters(-(box.MinX + box.MaxX) / 2 * scale), Meters(-(box.MinY + box.MaxY) / 2 * scale), Meters(-(box.MinZ + box.MaxZ) / 2 * scale)),
            default,
            scale);

        // The frame holds the face of the box that is nearest to the camera; the viewport is that of the sphere.
        double near = distance / (distance - halfZ);
        double unit = Math.Min(
            halfX > 0 ? frame.Width.Emu / (2 * halfX * near) : double.MaxValue,
            halfY > 0 ? frame.Height.Emu / (2 * halfY * near) : double.MaxValue);
        double viewport = unit < double.MaxValue ? unit * 2 * radius / DeterministicMath.Cos(HalfFieldOfView) : Math.Max(frame.Width.Emu, frame.Height.Emu);
        return (view, new Length((long)Math.Round(Math.Clamp(viewport, 1, int.MaxValue))));
    }

    /// <summary>Draws the placeholder poster: a cube seen from a corner.</summary>
    /// <returns>A gray-scale PNG.</returns>
    public static byte[] Placeholder()
    {
        const int Size = 128;
        byte[] rows = new byte[(Size + 1) * Size];
        for (int y = 0; y < Size; y++)
        {
            rows.AsSpan((y * (Size + 1)) + 1, Size).Fill(0xF2);
        }

        // The corners of an isometric cube.
        ReadOnlySpan<(int X, int Y)> corners = [(64, 20), (102, 42), (102, 86), (64, 108), (26, 86), (26, 42), (64, 64)];
        ReadOnlySpan<(int From, int To)> edges = [(0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (5, 0), (6, 1), (6, 3), (6, 5)];
        foreach ((int from, int to) in edges)
        {
            (int x0, int y0) = corners[from];
            (int x1, int y1) = corners[to];
            int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
            for (int i = 0; i <= steps; i++)
            {
                int x = x0 + ((x1 - x0) * i / steps);
                int y = y0 + ((y1 - y0) * i / steps);
                rows[(y * (Size + 1)) + 1 + x] = 0x60;
                rows[(y * (Size + 1)) + 2 + x] = 0x60;
            }
        }

        return OleEmbeddingFactory.EncodeGrayPng(Size, Size, rows);
    }

    // A box that gives finite distances: not inverted, not a point and not beyond what a scene can hold.
    private static bool IsUsable(Box3D box)
    {
        double largest = Math.Max(box.MaxX - box.MinX, Math.Max(box.MaxY - box.MinY, box.MaxZ - box.MinZ));
        return box.MaxX >= box.MinX && box.MaxY >= box.MinY && box.MaxZ >= box.MinZ && largest is > 1e-9 and < 1e9
            && Math.Abs(box.MinX + box.MaxX) < 1e9 && Math.Abs(box.MinY + box.MaxY) < 1e9 && Math.Abs(box.MinZ + box.MaxZ) < 1e9;
    }

    private static Length Meters(double value)
    {
        return new Length((long)Math.Round(Math.Clamp(value * EmuPerMeter, -2e11, 2e11)));
    }

    private static ColorSpec Color(double r, double g, double b)
    {
        return ColorSpec.FromScRgb(Ratio.FromPercent(r), Ratio.FromPercent(g), Ratio.FromPercent(b));
    }

    private static Model3DLight Point(ColorSpec color, double intensity, long x, long y, long z)
    {
        return new Model3DLight(Model3DLightKind.Point, true, color, intensity, new Point3D(new Length(x), new Length(y), new Length(z)), null, default(Length));
    }
}
