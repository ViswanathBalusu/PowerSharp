// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Output.PostProcessing;

/// <summary>Removes the transparency of a rendered surface for outputs without alpha (FR-RAS-283, T25.09.03).</summary>
internal static class AlphaFlattener
{
    /// <summary>Composites the premultiplied pixels of a surface over an opaque colour, in place: c = c' + div255(bg × (255 − α)).</summary>
    /// <returns>Whether any pixel was transparent or translucent.</returns>
    internal static bool Flatten(IRasterSurface surface, Rgba32 onto)
    {
        bool changed = false;
        for (int y = 0; y < surface.Height; y++)
        {
            Span<byte> row = surface.GetRow(y);
            for (int x = 0; x < row.Length; x += Surface.BytesPerPixel)
            {
                int rest = 255 - row[x + 3];
                if (rest == 0)
                {
                    continue;
                }

                changed = true;
                row[x] = (byte)(row[x] + Div255.Divide(onto.R * rest));
                row[x + 1] = (byte)(row[x + 1] + Div255.Divide(onto.G * rest));
                row[x + 2] = (byte)(row[x + 2] + Div255.Divide(onto.B * rest));
                row[x + 3] = 255;
            }
        }

        return changed;
    }
}
