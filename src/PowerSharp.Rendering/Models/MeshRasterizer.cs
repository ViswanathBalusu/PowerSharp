// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Models;

/// <summary>A light of a scene with its color in linear light.</summary>
/// <param name="Light">The light.</param>
/// <param name="Red">The red.</param>
/// <param name="Green">The green.</param>
/// <param name="Blue">The blue.</param>
internal sealed record MeshLight(Model3DLight Light, double Red, double Green, double Blue);

/// <summary>
/// Draws the triangles of a model with a depth buffer and Lambert shading, as the camera of a frame sees them (T15.24.02, FR-MED-207).
/// </summary>
/// <remarks>
/// <para>
/// <b>Simple shading.</b> A surface has the base color of its material and scatters the light evenly: there are no textures, reflections, shadows and no transparency. Four points of every pixel are
/// drawn, which smooths the edges.
/// </para>
/// <para>
/// <b>Deterministic.</b> The work is done on one thread with the basic operations and the square root, which have one result on every processor.
/// </para>
/// <para>
/// <b>Bounded.</b> A model can cover the picture with every triangle, so the points that are looked at are counted; past <see cref="MostLooksPerPoint"/> for each point of the picture there is no picture.
/// </para>
/// </remarks>
internal static class MeshRasterizer
{
    /// <summary>How often a point of the picture is looked at, on average.</summary>
    internal const int MostLooksPerPoint = 64;

    // A small picture of a large model still needs a look for each triangle.
    private const long FreeLooks = 32_000_000;
    private const double EmuPerMeter = 36_000_000;
    private const int Samples = 2;
    private const int EncodedLevels = 4096;
    private const double MostLight = 8;

    // Fitted to the posters that PowerPoint 16.0 (build 20625) drew of a cube with the lights of a new model (corpus deck team-authored/model3d-views).
    private const double AmbientGain = 4.7;

    // Light of any strength gives a color: 1 - exp(-light). The table is over the square root, which has more steps in the dark.
    private static readonly byte[] s_encoded = [.. Enumerable.Range(0, EncodedLevels + 1).Select(static level =>
    {
        double root = (double)level / EncodedLevels;
        return (byte)((SrgbTransfer.Encode(1 - DeterministicMath.Exp(-MostLight * root * root)) * 255) + 0.5);
    })];

    /// <summary>Draws a scene.</summary>
    /// <param name="scene">The triangles.</param>
    /// <param name="view">The camera and the transform of the model.</param>
    /// <param name="lights">The lights.</param>
    /// <param name="viewport">The side of the square that the field of view covers, in pixels; it is around the center of the picture.</param>
    /// <param name="width">The width of the picture in pixels.</param>
    /// <param name="height">The height of the picture in pixels.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>The picture, which is transparent around the model and which the caller disposes, or <see langword="null"/> when the camera sees nothing or the work is over its bound.</returns>
    internal static RasterImage? Render(GltfScene scene, Model3DView view, IReadOnlyList<MeshLight> lights, double viewport, int width, int height, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (Camera.Create(view, viewport * Samples, width * Samples, height * Samples) is not { } camera)
        {
            return null;
        }

        var target = new Target(width * Samples, height * Samples);
        double[] model = GetModelMatrix(view);
        foreach (GltfInstance instance in scene.Instances)
        {
            double[] matrix = GltfJson.Multiply(model, instance.Matrix);
            foreach (GltfPrimitive primitive in instance.Mesh)
            {
                if (primitive.Material.IsVisible && !Draw(primitive, matrix, camera, lights, target, cancellationToken))
                {
                    return null;
                }
            }
        }

        return target.IsEmpty ? null : Downsample(target, width, height);
    }

    // The model in metres is moved, scaled, turned and moved again. PowerPoint turns it about the x axis, then the y axis, then the z axis.
    private static double[] GetModelMatrix(Model3DView view)
    {
        double unit = view.MetersPerModelUnit;
        Scale3D scale = view.ModelScale;
        (double sinX, double cosX) = DeterministicMath.SinCosDegrees(view.ModelRotation.Latitude.Degrees);
        (double sinY, double cosY) = DeterministicMath.SinCosDegrees(view.ModelRotation.Longitude.Degrees);
        (double sinZ, double cosZ) = DeterministicMath.SinCosDegrees(view.ModelRotation.Revolution.Degrees);
        double[] matrix = [unit, 0, 0, 0, 0, unit, 0, 0, 0, 0, unit, 0, Meters(view.PreTranslation.Dx), Meters(view.PreTranslation.Dy), Meters(view.PreTranslation.Dz), 1];
        foreach (double[] step in new double[][]
        {
            [scale.X, 0, 0, 0, 0, scale.Y, 0, 0, 0, 0, scale.Z, 0, 0, 0, 0, 1],
            [1, 0, 0, 0, 0, cosX, sinX, 0, 0, -sinX, cosX, 0, 0, 0, 0, 1],
            [cosY, 0, -sinY, 0, 0, 1, 0, 0, sinY, 0, cosY, 0, 0, 0, 0, 1],
            [cosZ, sinZ, 0, 0, -sinZ, cosZ, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1],
            [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, Meters(view.PostTranslation.Dx), Meters(view.PostTranslation.Dy), Meters(view.PostTranslation.Dz), 1],
        })
        {
            matrix = GltfJson.Multiply(step, matrix);
        }

        return matrix;
    }

    private static double Meters(Length length)
    {
        return length.Emu / EmuPerMeter;
    }

    private static Vector Meters(Point3D point)
    {
        return new Vector(Meters(point.X), Meters(point.Y), Meters(point.Z));
    }

    private static bool Draw(GltfPrimitive primitive, double[] matrix, Camera camera, IReadOnlyList<MeshLight> lights, Target target, CancellationToken cancellationToken)
    {
        // The normals turn with the cofactors of the matrix, which are its inverse transposed but for a factor. A mirrored model has the other direction of rotation.
        double[] cofactors = GetCofactors(matrix);
        double mirror = (matrix[0] * cofactors[0]) + (matrix[1] * cofactors[1]) + (matrix[2] * cofactors[2]) < 0 ? -1 : 1;
        ReadOnlySpan<int> indices = primitive.Indices;
        Span<Vertex> corners = stackalloc Vertex[4];
        for (int i = 0; i < indices.Length; i += 3)
        {
            if (i % 12_288 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            Vector a = GetPlace(primitive, matrix, indices[i]);
            Vector b = GetPlace(primitive, matrix, indices[i + 1]);
            Vector c = GetPlace(primitive, matrix, indices[i + 2]);
            Vector flat = (b - a).Cross(c - a) * mirror;

            // Seen from behind.
            bool isBack = camera.IsBehind(flat, a);
            if (!flat.IsFinite || (isBack && !primitive.Material.IsDoubleSided))
            {
                continue;
            }

            double side = isBack ? -1 : 1;
            int count = camera.Clip(
                new Vertex(a, GetNormal(primitive, cofactors, indices[i], mirror, flat) * side),
                new Vertex(b, GetNormal(primitive, cofactors, indices[i + 1], mirror, flat) * side),
                new Vertex(c, GetNormal(primitive, cofactors, indices[i + 2], mirror, flat) * side), corners);
            for (int corner = 2; corner < count; corner++)
            {
                if (!Fill(corners[0], corners[corner - 1], corners[corner], primitive.Material, camera, lights, target))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static Vector GetPlace(GltfPrimitive primitive, double[] matrix, int index)
    {
        (double x, double y, double z) = (primitive.Positions[3 * index], primitive.Positions[(3 * index) + 1], primitive.Positions[(3 * index) + 2]);
        return new Vector(
            (matrix[0] * x) + (matrix[4] * y) + (matrix[8] * z) + matrix[12],
            (matrix[1] * x) + (matrix[5] * y) + (matrix[9] * z) + matrix[13],
            (matrix[2] * x) + (matrix[6] * y) + (matrix[10] * z) + matrix[14]);
    }

    private static Vector GetNormal(GltfPrimitive primitive, double[] cofactors, int index, double mirror, Vector flat)
    {
        if (primitive.Normals is not { } normals)
        {
            return flat.Normalize();
        }

        (double x, double y, double z) = (normals[3 * index], normals[(3 * index) + 1], normals[(3 * index) + 2]);
        var normal = new Vector(
            (cofactors[0] * x) + (cofactors[3] * y) + (cofactors[6] * z),
            (cofactors[1] * x) + (cofactors[4] * y) + (cofactors[7] * z),
            (cofactors[2] * x) + (cofactors[5] * y) + (cofactors[8] * z));
        return (normal * mirror).Normalize();
    }

    private static double[] GetCofactors(double[] m)
    {
        return
        [
            (m[5] * m[10]) - (m[6] * m[9]), (m[6] * m[8]) - (m[4] * m[10]), (m[4] * m[9]) - (m[5] * m[8]),
            (m[2] * m[9]) - (m[1] * m[10]), (m[0] * m[10]) - (m[2] * m[8]), (m[1] * m[8]) - (m[0] * m[9]),
            (m[1] * m[6]) - (m[2] * m[5]), (m[2] * m[4]) - (m[0] * m[6]), (m[0] * m[5]) - (m[1] * m[4]),
        ];
    }

    // The points whose center is in the triangle or on its edge. False when the bound of the work is reached.
    private static bool Fill(in Vertex a, in Vertex b, in Vertex c, GltfMaterial material, Camera camera, IReadOnlyList<MeshLight> lights, Target target)
    {
        (double X, double Y, double Weight) p = camera.Project(a.Place);
        (double X, double Y, double Weight) q = camera.Project(b.Place);
        (double X, double Y, double Weight) r = camera.Project(c.Place);
        double left = Math.Ceiling(Math.Max(Math.Min(p.X, Math.Min(q.X, r.X)) - 0.5, 0));
        double top = Math.Ceiling(Math.Max(Math.Min(p.Y, Math.Min(q.Y, r.Y)) - 0.5, 0));
        double right = Math.Floor(Math.Min(Math.Max(p.X, Math.Max(q.X, r.X)) - 0.5, target.Width - 1));
        double bottom = Math.Floor(Math.Min(Math.Max(p.Y, Math.Max(q.Y, r.Y)) - 0.5, target.Height - 1));
        double area = ((q.X - p.X) * (r.Y - p.Y)) - ((q.Y - p.Y) * (r.X - p.X));
        if (!(left <= right && top <= bottom) || area == 0 || !double.IsFinite(area))
        {
            return true;
        }

        if (!target.TryLook((long)(right - left + 1) * (long)(bottom - top + 1)))
        {
            return false;
        }

        for (int row = (int)top; row <= (int)bottom; row++)
        {
            double y = row + 0.5;
            for (int column = (int)left; column <= (int)right; column++)
            {
                double x = column + 0.5;
                double u = (((r.X - q.X) * (y - q.Y)) - ((r.Y - q.Y) * (x - q.X))) / area;
                double v = (((p.X - r.X) * (y - r.Y)) - ((p.Y - r.Y) * (x - r.X))) / area;
                double w = 1 - u - v;
                if (u < 0 || v < 0 || w < 0)
                {
                    continue;
                }

                // The weights are one over the depth, so the nearest point has the largest.
                double nearness = (u * p.Weight) + (v * q.Weight) + (w * r.Weight);
                ref float depth = ref target.Nearness[(row * target.Width) + column];
                if (!((float)nearness > depth))
                {
                    continue;
                }

                depth = (float)nearness;
                (double ofA, double ofB, double ofC) = camera.IsPerspective ? (u * p.Weight / nearness, v * q.Weight / nearness, w * r.Weight / nearness) : (u, v, w);
                target.Colors[(row * target.Width) + column] = Shade(
                    (a.Place * ofA) + (b.Place * ofB) + (c.Place * ofC),
                    ((a.Normal * ofA) + (b.Normal * ofB) + (c.Normal * ofC)).Normalize(), material, lights);
            }
        }

        return true;
    }

    private static uint Shade(Vector place, Vector normal, GltfMaterial material, IReadOnlyList<MeshLight> lights)
    {
        double red = 0;
        double green = 0;
        double blue = 0;
        for (int i = 0; i < lights.Count; i++)
        {
            MeshLight light = lights[i];
            double amount = GetAmount(light.Light, place, normal);
            red += light.Red * amount;
            green += light.Green * amount;
            blue += light.Blue * amount;
        }

        return Encode(red * material.Red) | (Encode(green * material.Green) << 8) | (Encode(blue * material.Blue) << 16) | 0xFF000000;
    }

    private static double GetAmount(Model3DLight light, Vector place, Vector normal)
    {
        switch (light.Kind)
        {
            case Model3DLightKind.Ambient:
                return AmbientGain * light.Strength;
            case Model3DLightKind.Directional when light.Position is { } from:
                return light.Strength * Math.Max(0, (Meters(from) - Meters(light.LookAt ?? default)).Normalize().Dot(normal));
            case Model3DLightKind.Point or Model3DLightKind.Spot when light.Position is { } position:
                Vector way = Meters(position) - place;
                double square = Math.Max(way.Dot(way), 1e-4);
                Vector toLight = way.Normalize();
                if (light is { Kind: Model3DLightKind.Spot, LookAt: { } aim, Angle: { } cone }
                    && (Meters(position) - Meters(aim)).Normalize().Dot(toLight) < DeterministicMath.SinCosDegrees(cone.Degrees / 2).Cos)
                {
                    return 0;
                }

                return light.Strength * Math.Max(0, toLight.Dot(normal)) / square;
            default:
                return 0;
        }
    }

    private static uint Encode(double light)
    {
        return s_encoded[(int)((Math.Sqrt(Math.Clamp(double.IsNaN(light) ? 0 : light, 0, MostLight) / MostLight) * EncodedLevels) + 0.5)];
    }

    // The mean of the four points of a pixel; PNG has colors that are not multiplied by their opacity.
    private static RasterImage Downsample(Target target, int width, int height)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32, 96, 96, budget: null);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                uint red = 0;
                uint green = 0;
                uint blue = 0;
                uint count = 0;
                for (int sample = 0; sample < Samples * Samples; sample++)
                {
                    uint color = target.Colors[(((y * Samples) + (sample / Samples)) * target.Width) + (x * Samples) + (sample % Samples)];
                    if (color != 0)
                    {
                        red += color & 0xFF;
                        green += (color >> 8) & 0xFF;
                        blue += (color >> 16) & 0xFF;
                        count++;
                    }
                }

                if (count > 0)
                {
                    row[x * 4] = (byte)((red + (count / 2)) / count);
                    row[(x * 4) + 1] = (byte)((green + (count / 2)) / count);
                    row[(x * 4) + 2] = (byte)((blue + (count / 2)) / count);
                    row[(x * 4) + 3] = (byte)(((count * 255) + 2) / 4);
                }
                else
                {
                    row.Slice(x * 4, 4).Clear();
                }
            }
        }

        return image;
    }

    private readonly record struct Vertex(Vector Place, Vector Normal);

    private readonly record struct Vector(double X, double Y, double Z)
    {
        public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);

        public static Vector operator +(Vector a, Vector b)
        {
            return new Vector(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        }

        public static Vector operator -(Vector a, Vector b)
        {
            return new Vector(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }

        public static Vector operator *(Vector a, double factor)
        {
            return new Vector(a.X * factor, a.Y * factor, a.Z * factor);
        }

        public double Dot(Vector other)
        {
            return (X * other.X) + (Y * other.Y) + (Z * other.Z);
        }

        public Vector Cross(Vector other)
        {
            return new Vector((Y * other.Z) - (Z * other.Y), (Z * other.X) - (X * other.Z), (X * other.Y) - (Y * other.X));
        }

        // Nothing has no direction.
        public Vector Normalize()
        {
            double length = Math.Sqrt(Dot(this));
            return length > 0 && double.IsFinite(length) ? new Vector(X / length, Y / length, Z / length) : default;
        }
    }

    private sealed class Target(int width, int height)
    {
        private long _looksLeft = FreeLooks + ((long)width * height * MostLooksPerPoint);

        public int Width { get; } = width;

        public int Height { get; } = height;

        public float[] Nearness { get; } = Clear(new float[width * height]);

        public uint[] Colors { get; } = new uint[width * height];

        public bool IsEmpty => Colors.AsSpan().IndexOfAnyExcept(0u) < 0;

        public bool TryLook(long count)
        {
            _looksLeft -= count;
            return _looksLeft >= 0;
        }

        private static float[] Clear(float[] nearness)
        {
            nearness.AsSpan().Fill(float.NegativeInfinity);
            return nearness;
        }
    }

    private sealed class Camera
    {
        private readonly Vector _eye;
        private readonly Vector _right;
        private readonly Vector _up;
        private readonly Vector _ahead;
        private readonly double _near;
        private readonly double _scale;
        private readonly double _centerX;
        private readonly double _centerY;

        private Camera(Vector eye, Vector right, Vector up, Vector ahead, double near, double scale, bool isPerspective, int width, int height)
        {
            (_eye, _right, _up, _ahead, _near, _scale, IsPerspective) = (eye, right, up, ahead, near, scale, isPerspective);
            (_centerX, _centerY) = (width / 2.0, height / 2.0);
        }

        public bool IsPerspective { get; }

        // Null for a camera that looks nowhere.
        public static Camera? Create(Model3DView view, double viewport, int width, int height)
        {
            Vector eye = Meters(view.CameraPosition);
            Vector way = Meters(view.LookAt) - eye;
            Vector ahead = way.Normalize();
            Vector right = ahead.Cross(new Vector(Meters(view.CameraUp.Dx), Meters(view.CameraUp.Dy), Meters(view.CameraUp.Dz)).Normalize()).Normalize();
            double scale = viewport / view.OrthographicSize;
            if (view.FieldOfView is { } field)
            {
                (double sin, double cos) = DeterministicMath.SinCosDegrees(field.Degrees / 2);
                scale = viewport / 2 * cos / sin;
            }

            return right == default || !(scale > 0) || !double.IsFinite(scale) ? null
                : new Camera(eye, right, right.Cross(ahead), ahead, 0.001 * Math.Sqrt(way.Dot(way)), scale, view.FieldOfView is not null, width, height);
        }

        public bool IsBehind(Vector normal, Vector place)
        {
            return normal.Dot(IsPerspective ? place - _eye : _ahead) >= 0;
        }

        // The part of a triangle in front of the camera: nothing, or 3 or 4 corners.
        public int Clip(in Vertex a, in Vertex b, in Vertex c, Span<Vertex> corners)
        {
            ReadOnlySpan<Vertex> given = [a, b, c];
            int count = 0;
            for (int i = 0; i < 3; i++)
            {
                Vertex from = given[i];
                Vertex to = given[(i + 1) % 3];
                double before = (from.Place - _eye).Dot(_ahead) - _near;
                double after = (to.Place - _eye).Dot(_ahead) - _near;
                if (before >= 0)
                {
                    corners[count++] = from;
                }

                if (before >= 0 != after >= 0)
                {
                    double part = before / (before - after);
                    corners[count++] = new Vertex(from.Place + ((to.Place - from.Place) * part), from.Normal + ((to.Normal - from.Normal) * part));
                }
            }

            return count;
        }

        public (double X, double Y, double Weight) Project(Vector place)
        {
            Vector way = place - _eye;
            double depth = way.Dot(_ahead);
            double weight = IsPerspective ? 1 / depth : -depth;
            double size = IsPerspective ? _scale / depth : _scale;
            return (_centerX + (way.Dot(_right) * size), _centerY - (way.Dot(_up) * size), weight);
        }
    }
}
