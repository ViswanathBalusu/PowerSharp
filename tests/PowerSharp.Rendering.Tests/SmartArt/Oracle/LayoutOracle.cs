// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>A shape of a drawing as the oracle compares it. Lengths are EMU, angles degrees and font sizes points.</summary>
/// <param name="Name">What the report calls it.</param>
/// <param name="Geometry">The token of its preset.</param>
/// <param name="FirstSize">The size of its first text of the first level, or <see langword="null"/>.</param>
/// <param name="BulletSize">The size of its first bulleted text, or <see langword="null"/>.</param>
/// <param name="Fill">The color of a solid fill, or <see langword="null"/> when the drawing does not say it.</param>
internal sealed record OracleShape(
    string Name, string Geometry, double X, double Y, double Width, double Height, double Rotation = 0, double? FirstSize = null, double? BulletSize = null, Rgb24? Fill = null);

/// <summary>
/// Compares a diagram that PowerSharp laid out with the drawing that PowerPoint saved for it, within the tolerances of TR-SMA-005: the same number of shapes
/// and the same presets, bounds within 1.5 % of the larger dimension of the frame, rotations within 0.5°, font sizes within 1 pt and colors within ΔE2000 1.
/// </summary>
internal static class LayoutOracle
{
    public const double BoundsTolerance = 0.015;
    public const double RotationTolerance = 0.5;
    public const double FontTolerance = 1;
    public const double ColorTolerance = 1;

    /// <summary>Compares two drawings whose shapes are in z-order.</summary>
    /// <param name="expected">The shapes of PowerPoint.</param>
    /// <param name="actual">The shapes of PowerSharp.</param>
    /// <param name="frameSize">The larger dimension of the frame.</param>
    /// <param name="fonts">Whether to compare the font sizes, which needs the fonts of the original.</param>
    public static OracleReport Compare(IReadOnlyList<OracleShape> expected, IReadOnlyList<OracleShape> actual, double frameSize, bool fonts = true)
    {
        var report = new OracleReport(frameSize);
        if (expected.Count != actual.Count)
        {
            report.Add(null, "shape count", expected.Count, actual.Count);
        }

        for (int i = 0; i < Math.Min(expected.Count, actual.Count); i++)
        {
            (OracleShape one, OracleShape other) = (expected[i], actual[i]);
            string name = string.Create(CultureInfo.InvariantCulture, $"shape {i + 1} ({one.Name})");
            if (one.Geometry != other.Geometry)
            {
                report.Add(name, "geometry", one.Geometry, other.Geometry);
            }

            report.CheckBounds(name, "left", one.X, other.X);
            report.CheckBounds(name, "top", one.Y, other.Y);
            report.CheckBounds(name, "right", one.X + one.Width, other.X + other.Width);
            report.CheckBounds(name, "bottom", one.Y + one.Height, other.Y + other.Height);
            double turn = Math.Abs(one.Rotation - other.Rotation) % 360;
            if (Math.Min(turn, 360 - turn) > RotationTolerance)
            {
                report.Add(name, "rotation", one.Rotation, other.Rotation);
            }

            if (fonts)
            {
                report.CheckFont(name, "font size", one.FirstSize, other.FirstSize);
                report.CheckFont(name, "font size of bullets", one.BulletSize, other.BulletSize);
            }

            if (one.Fill is { } fill && other.Fill is { } color && ColorMetrics.DeltaE2000(fill, color) > ColorTolerance)
            {
                report.Add(name, "fill", fill, color);
            }
        }

        return report;
    }

    /// <summary>Reads the shapes of a case of corpus/smartart/oracle.</summary>
    public static OracleShape[] Read(JsonElement test)
    {
        return [.. test.GetProperty("shapes").EnumerateArray().Select(static shape =>
        {
            double[] box = [.. shape.GetProperty("box").EnumerateArray().Select(static value => value.GetDouble())];
            (double? first, double? bullet) = (null, null);
            if (shape.TryGetProperty("paragraphs", out JsonElement paragraphs))
            {
                foreach (JsonElement paragraph in paragraphs.EnumerateArray().Where(static paragraph => paragraph.GetProperty("text").GetString()!.Length > 0))
                {
                    double size = paragraph.GetProperty("size").GetDouble() / 100;
                    if (paragraph.GetProperty("bullet").GetString() == "none")
                    {
                        first ??= size;
                    }
                    else
                    {
                        bullet ??= size;
                    }
                }
            }

            return new OracleShape(
                shape.GetProperty("label").GetString()!, shape.GetProperty("geometry").GetString()!, box[0], box[1], box[2], box[3], shape.GetProperty("rotation").GetDouble() / 60000, first, bullet);
        })];
    }

    /// <summary>Reads the shapes that the engine made.</summary>
    public static OracleShape[] Read(IReadOnlyList<OutputShape> shapes)
    {
        return [.. shapes.Select(static shape => new OracleShape(
            shape.Item.Name,
            PresetShapeTokens.ToToken(shape.Geometry.Preset),
            shape.Bounds.X.Emu,
            shape.Bounds.Y.Emu,
            shape.Bounds.Width.Emu,
            shape.Bounds.Height.Emu,
            shape.Rotation.Degrees,
            shape.Block.PrimaryPt > 0 && shape.Text.Any(static text => !text.HasBullet && text.Source.Inlines.Count > 0) ? shape.Block.PrimaryPt : null,
            shape.Block.PrimaryPt > 0 && shape.Text.Any(static text => text.HasBullet && text.Source.Inlines.Count > 0) ? shape.Block.SecondaryPt : null))];
    }
}
