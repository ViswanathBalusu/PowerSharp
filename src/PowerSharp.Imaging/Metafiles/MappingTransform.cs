// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>The mapping modes of [MS-WMF] section 2.1.1.16.</summary>
internal enum MapMode
{
    Text = 1,
    LoMetric = 2,
    HiMetric = 3,
    LoEnglish = 4,
    HiEnglish = 5,
    Twips = 6,
    Isotropic = 7,
    Anisotropic = 8,
}

/// <summary>The resolution of the reference device, in pixels per millimetre on both axes.</summary>
internal readonly record struct DeviceResolution(double X, double Y)
{
    /// <summary>The resolution that is assumed when a file does not state one: 96 pixels per inch.</summary>
    internal static DeviceResolution Default { get; } = new(96 / 25.4, 96 / 25.4);
}

/// <summary>The transform from page space to device space (spec 14 section 6.7.2).</summary>
internal static class MappingTransform
{
    /// <summary>Gets the millimetres of one logical unit of a fixed mode, or 0 for the modes without one.</summary>
    internal static double UnitMillimetres(MapMode mode)
    {
        return mode switch
        {
            MapMode.LoMetric => 0.1,
            MapMode.HiMetric => 0.01,
            MapMode.LoEnglish => 0.254,
            MapMode.HiEnglish => 0.0254,
            MapMode.Twips => 25.4 / 1440,
            _ => 0,
        };
    }

    /// <summary>Computes the transform from page space to device space.</summary>
    internal static Matrix3x2 PageToDevice(DeviceContext dc, DeviceResolution resolution)
    {
        (double x, double y) = Scales(dc, resolution);
        double dx = dc.ViewportOrigin.X - (dc.WindowOrigin.X * x);
        double dy = dc.ViewportOrigin.Y - (dc.WindowOrigin.Y * y);
        var matrix = new Matrix3x2((float)x, 0, 0, (float)y, (float)dx, (float)dy);
        return IsFinite(matrix) ? matrix : default;
    }

    /// <summary>Tells whether every entry of a matrix is finite.</summary>
    internal static bool IsFinite(in Matrix3x2 m)
    {
        return float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M21) && float.IsFinite(m.M22)
            && float.IsFinite(m.M31) && float.IsFinite(m.M32);
    }

    /// <summary>Multiplies two matrices; a product that is not finite leaves the first as it is.</summary>
    internal static Matrix3x2 Multiply(in Matrix3x2 first, in Matrix3x2 second)
    {
        Matrix3x2 product = first * second;
        return IsFinite(product) ? product : first;
    }

    private static (double X, double Y) Scales(DeviceContext dc, DeviceResolution resolution)
    {
        double unit = UnitMillimetres(dc.MapMode);
        if (unit > 0)
        {
            // The metric modes have y upwards.
            return (unit * resolution.X, -unit * resolution.Y);
        }

        if (dc.MapMode == MapMode.Text)
        {
            return (1, 1);
        }

        double x = Ratio(dc.ViewportExtent.X, dc.WindowExtent.X);
        double y = Ratio(dc.ViewportExtent.Y, dc.WindowExtent.Y);
        if (dc.MapMode == MapMode.Isotropic)
        {
            double scale = Math.Min(Math.Abs(x), Math.Abs(y));
            x = Math.CopySign(scale, x);
            y = Math.CopySign(scale, y);
        }

        return (x, y);
    }

    private static double Ratio(double viewport, double window)
    {
        return window == 0 ? 0 : viewport / window;
    }
}
