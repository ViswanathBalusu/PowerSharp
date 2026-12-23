// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>Visits the packets of a tile in the five progression orders (ITU-T T.800 section B.12).</summary>
internal static class Progression
{
    /// <summary>Handles one packet.</summary>
    /// <param name="component">The tile-component.</param>
    /// <param name="resolution">The resolution level.</param>
    /// <param name="precinct">The index of the precinct.</param>
    /// <param name="layer">The layer.</param>
    /// <returns><see langword="false"/> to stop.</returns>
    public delegate bool PacketHandler(JpxTileComponent component, JpxResolution resolution, long precinct, int layer);

    /// <summary>Gets the volumes of a tile: those of its progression order changes, or one with everything.</summary>
    /// <param name="header">The headers.</param>
    /// <param name="tile">The tile.</param>
    /// <returns>The volumes in their order.</returns>
    public static IReadOnlyList<JpxProgressionVolume> VolumesOf(CodestreamHeader header, JpxTile tile)
    {
        if (tile.Parameters.Volumes.Count > 0)
        {
            return tile.Parameters.Volumes;
        }

        if (tile.Parameters.Default is null && header.Parameters.Volumes.Count > 0)
        {
            return header.Parameters.Volumes;
        }

        JpxCodingDefault coding = tile.Parameters.Default ?? header.Parameters.Default!;
        return [new JpxProgressionVolume(0, 0, coding.Layers, int.MaxValue, header.Components.Count, coding.Order)];
    }

    /// <summary>Leaves out the packets at the end that only have resolution levels which are not decoded.</summary>
    /// <param name="layout">The partition of the tile.</param>
    /// <param name="volumes">The volumes.</param>
    /// <param name="reduction">The number of levels that are not decoded.</param>
    /// <returns>The volumes that are left.</returns>
    public static IReadOnlyList<JpxProgressionVolume> Needed(TileLayout layout, IReadOnlyList<JpxProgressionVolume> volumes, int reduction)
    {
        if (reduction == 0)
        {
            return volumes;
        }

        int end = layout.Components.Max(component => component.Target(reduction)) + 1;
        List<JpxProgressionVolume> needed = [.. volumes];
        while (needed.Count > 0 && needed[^1].ResolutionStart >= end)
        {
            needed.RemoveAt(needed.Count - 1);
        }

        if (needed.Count > 0
            && needed[^1].Order is JpxProgressionOrder.ResolutionLayerComponentPosition or JpxProgressionOrder.ResolutionPositionComponentLayer)
        {
            needed[^1] = needed[^1] with { ResolutionEnd = Math.Min(needed[^1].ResolutionEnd, end) };
        }

        return needed;
    }

    /// <summary>Visits the packets of a volume.</summary>
    /// <param name="layout">The partition of the tile.</param>
    /// <param name="volume">The volume.</param>
    /// <param name="work">Pays for each step.</param>
    /// <param name="packet">Handles a packet.</param>
    /// <returns><see langword="false"/> when the handler or the budget stopped it.</returns>
    public static bool Visit(TileLayout layout, JpxProgressionVolume volume, JpxWork work, PacketHandler packet)
    {
        int layers = Math.Min(volume.LayerEnd, layout.Layers);
        int resolutions = Math.Min(volume.ResolutionEnd, layout.Components.Max(static component => component.Resolutions.Length));
        Range components = Math.Min(volume.ComponentStart, volume.ComponentEnd)..volume.ComponentEnd;
        switch (volume.Order)
        {
            case JpxProgressionOrder.LayerResolutionComponentPosition:
                for (int l = 0; l < layers; l++)
                {
                    for (int r = volume.ResolutionStart; r < resolutions; r++)
                    {
                        if (!VisitComponents(layout, components, r, l, work, packet))
                        {
                            return false;
                        }
                    }
                }

                return true;

            case JpxProgressionOrder.ResolutionLayerComponentPosition:
                for (int r = volume.ResolutionStart; r < resolutions; r++)
                {
                    for (int l = 0; l < layers; l++)
                    {
                        if (!VisitComponents(layout, components, r, l, work, packet))
                        {
                            return false;
                        }
                    }
                }

                return true;

            case JpxProgressionOrder.ResolutionPositionComponentLayer:
                for (int r = volume.ResolutionStart; r < resolutions; r++)
                {
                    if (!VisitPositions(layout, components, r..(r + 1), layers, work, packet))
                    {
                        return false;
                    }
                }

                return true;

            case JpxProgressionOrder.PositionComponentResolutionLayer:
                return VisitPositions(layout, components, volume.ResolutionStart..Math.Max(volume.ResolutionStart, resolutions), layers, work, packet);

            default:
                for (int c = components.Start.Value; c < components.End.Value; c++)
                {
                    if (!VisitPositions(layout, c..(c + 1), volume.ResolutionStart..Math.Max(volume.ResolutionStart, resolutions), layers, work, packet))
                    {
                        return false;
                    }
                }

                return true;
        }
    }

    private static bool VisitComponents(TileLayout layout, Range components, int r, int layer, JpxWork work, PacketHandler packet)
    {
        foreach (JpxTileComponent component in layout.Components.AsSpan(components))
        {
            if (!work.Pay(1))
            {
                return false;
            }

            if (r >= component.Resolutions.Length)
            {
                continue;
            }

            JpxResolution resolution = component.Resolutions[r];
            long count = resolution.PrecinctsWide * resolution.PrecinctsHigh;
            for (long k = 0; k < count; k++)
            {
                if (!work.Pay(1) || !packet(component, resolution, k, layer))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // The three orders by position visit every point of the reference grid. Only the corners of precincts have packets, so the loops go from one multiple of
    // the size of a precinct to the next.
    private static bool VisitPositions(TileLayout layout, Range components, Range resolutions, int layers, JpxWork work, PacketHandler packet)
    {
        JpxRectangle area = layout.Area;
        for (long y = area.Y0; y < area.Y1;)
        {
            long nextY = area.Y1;
            for (long x = area.X0; x < area.X1;)
            {
                long nextX = area.X1;
                foreach (JpxTileComponent component in layout.Components.AsSpan(components))
                {
                    if (!work.Pay(1))
                    {
                        return false;
                    }

                    int end = Math.Min(resolutions.End.Value, component.Resolutions.Length);
                    for (int r = resolutions.Start.Value; r < end; r++)
                    {
                        JpxResolution resolution = component.Resolutions[r];
                        int level = component.Style.Levels - r;
                        long stepX = (long)component.Component.StepX << (resolution.PrecinctWidthBits + level);
                        long stepY = (long)component.Component.StepY << (resolution.PrecinctHeightBits + level);
                        nextX = Math.Min(nextX, ((x / stepX) + 1) * stepX);
                        nextY = Math.Min(nextY, ((y / stepY) + 1) * stepY);
                        if (!work.Pay(1))
                        {
                            return false;
                        }

                        if (resolution.PrecinctsWide == 0
                            || !IsCorner(x, stepX, area.X0, resolution.Area.X0, resolution.PrecinctWidthBits)
                            || !IsCorner(y, stepY, area.Y0, resolution.Area.Y0, resolution.PrecinctHeightBits))
                        {
                            continue;
                        }

                        // Equation B-20.
                        long column = Precinct(x, component.Component.StepX, level, resolution.PrecinctWidthBits, resolution.Area.X0);
                        long row = Precinct(y, component.Component.StepY, level, resolution.PrecinctHeightBits, resolution.Area.Y0);
                        if (column >= resolution.PrecinctsWide || row >= resolution.PrecinctsHigh)
                        {
                            continue;
                        }

                        for (int l = 0; l < layers; l++)
                        {
                            if (!work.Pay(1) || !packet(component, resolution, column + (row * resolution.PrecinctsWide), l))
                            {
                                return false;
                            }
                        }
                    }
                }

                x = nextX;
            }

            y = nextY;
        }

        return true;
    }

    // A precinct begins at a multiple of its size, or at the edge of the tile when the tile begins inside it.
    private static bool IsCorner(long position, long step, long tileStart, long resolutionStart, int precinctBits)
    {
        return position % step == 0 || (position == tileStart && (resolutionStart & ((1L << precinctBits) - 1)) != 0);
    }

    private static long Precinct(long position, int step, int level, int precinctBits, long resolutionStart)
    {
        return (JpxRectangle.Divide(position, (long)step << level) >> precinctBits) - (resolutionStart >> precinctBits);
    }
}
