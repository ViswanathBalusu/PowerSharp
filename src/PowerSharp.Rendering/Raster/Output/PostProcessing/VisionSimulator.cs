// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Rendering.Raster.Output.PostProcessing;

/// <summary>Changes a rendered surface to how it is seen (FR-RAS-304, T25.09.07). Alpha is kept.</summary>
internal static class VisionSimulator
{
    /// <summary>Tells whether a simulation changes the rendered pixels; <see cref="VisionSimulation.PowerPointGrayscale"/> changes the scene instead (<see cref="RasterSimulation"/>).</summary>
    internal static bool IsPostProcess(VisionSimulation simulation)
    {
        return simulation is not (VisionSimulation.None or VisionSimulation.PowerPointGrayscale);
    }

    /// <summary>Simulates on the premultiplied pixels of a surface, in place.</summary>
    internal static void Apply(IRasterSurface surface, VisionSimulation simulation, CancellationToken ct)
    {
        if (!IsPostProcess(simulation))
        {
            return;
        }

        int length = checked(surface.Width * 4);
        byte[] rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            Span<byte> straight = rented.AsSpan(0, length);
            for (int y = 0; y < surface.Height; y++)
            {
                ct.ThrowIfCancellationRequested();
                Span<byte> row = surface.GetRow(y);
                Premultiply.RemoveRow(row, straight);
                if (simulation == VisionSimulation.Luminance)
                {
                    ToLuma(straight);
                }
                else
                {
                    ColorVisionSimulator.SimulateRgba(straight, straight, KindOf(simulation));
                }

                Premultiply.ApplyRow(straight, row);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    // The BT.709 luma of the encoded values, with weights of 8 bits that sum to 256.
    private static void ToLuma(Span<byte> rgba)
    {
        for (int i = 0; i < rgba.Length; i += 4)
        {
            byte luma = (byte)(((54 * rgba[i]) + (183 * rgba[i + 1]) + (19 * rgba[i + 2]) + 128) >> 8);
            rgba.Slice(i, 3).Fill(luma);
        }
    }

    private static ColorVisionKind KindOf(VisionSimulation simulation)
    {
        return simulation switch
        {
            VisionSimulation.Protanopia => ColorVisionKind.Protanopia,
            VisionSimulation.Deuteranopia => ColorVisionKind.Deuteranopia,
            VisionSimulation.Tritanopia => ColorVisionKind.Tritanopia,
            _ => ColorVisionKind.Achromatopsia,
        };
    }
}
