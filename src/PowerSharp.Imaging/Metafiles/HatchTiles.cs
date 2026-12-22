// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// The 8 by 8 tiles of hatched brushes (FR-IMG-397, FR-IMG-454). A mask holds the rows from top to bottom, one byte each, with the left
/// pixel in the highest bit.
/// </summary>
/// <remarks>
/// The six GDI hatches were read back from areas that Windows filled with them. The hatch styles of EMF+ have the names of the preset
/// patterns of DrawingML and use the masks that the library measured for those (spec 10 section 6.8).
/// </remarks>
internal static class HatchTiles
{
    private static readonly ulong[] s_gdi =
    [
        0x000000FF_00000000, 0x08080808_08080808, 0x80402010_08040201, 0x01020408_10204080, 0x080808FF_08080808, 0x81422418_18244281,
    ];

    // In the order of the HatchStyle enumeration of [MS-EMFPLUS] section 2.1.1.13.
    private static readonly ulong[] s_emfPlus =
    [
        0xFF000000_00000000, 0x80808080_80808080, 0x80402010_08040201, 0x01020408_10204080, 0xFF808080_80808080, 0x81422418_18244281,
        0x80000000_08000000, 0x80000800_80000800, 0x88002200_88002200, 0x88228822_88228822, 0xAA44AA11_AA44AA11, 0xAA55AA51_AA55AA15,
        0xAA55AA55_AA55AA55, 0xEE55BB55_EE55BB55, 0x77DD77DD_77DD77DD, 0x77FFDDFF_77FFDDFF, 0xEFFFFEFF_EFFFFEFF, 0xFFFFFFF7_FFFFFF7F,
        0x88442211_88442211, 0x11224488_11224488, 0xCC663399_CC663399, 0x3366CC99_3366CC99, 0xC1E07038_1C0E0783, 0x83070E1C_3870E0C1,
        0x88888888_88888888, 0xFF000000_FF000000, 0x55555555_55555555, 0xFF00FF00_FF00FF00, 0xCCCCCCCC_CCCCCCCC, 0xFFFF0000_FFFF0000,
        0x00008844_22110000, 0x00001122_44880000, 0xF0000000_0F000000, 0x80808080_08080808, 0x80084002_10012004, 0xB130031B_D8C00C8D,
        0x81422418_81422418, 0x001825C0_001825C0, 0x01020408_18244281, 0xFF808080_FF080808, 0x88542245_88142251, 0xAA55AA55_F0F0F0F0,
        0x00100810_00800180, 0xAA008000_80008000, 0x80002200_08002200, 0x03844830_0C020101, 0xFF66FF99_FF66FF99, 0x77898F8F_7798F8F8,
        0xFF888888_FF888888, 0x99666699_99666699, 0xF0F0F0F0_0F0F0F0F, 0x82442810_28448201, 0x10387CFE_7C381000,
    ];

    /// <summary>Gets the mask of a hatch of GDI, or <see langword="null"/> for an unknown one.</summary>
    internal static ulong? Gdi(uint hatch)
    {
        return hatch < (uint)s_gdi.Length ? s_gdi[hatch] : null;
    }

    /// <summary>Gets the mask of a hatch style of EMF+, or <see langword="null"/> for an unknown one.</summary>
    internal static ulong? EmfPlus(uint style)
    {
        return style < (uint)s_emfPlus.Length ? s_emfPlus[style] : null;
    }

    /// <summary>Creates the paint of a mask: a tile of 8 by 8 units of the user space whose corner is at the origin.</summary>
    internal static PatternPaint CreatePaint(DisplayListBuilder builder, ulong mask, ColorF foreground, ColorF? background, Vector2 origin)
    {
        var tileBounds = new RectangleF(0, 0, 8, 8);
        DisplayListBuilder tile = builder.BeginSubList();
        if (background is { } color && color.A > 0)
        {
            tile.FillPath(tile.AddPath(ClipRegion.BuildPath([tileBounds])), tile.AddPaint(new SolidPaint(color)));
        }

        // One rectangle per run of pixels.
        Span<RectangleF> runs = stackalloc RectangleF[32];
        int count = 0;
        for (int y = 0; y < 8; y++)
        {
            int row = (int)(mask >> (56 - (8 * y))) & 0xFF;
            for (int x = 0; x < 8; x++)
            {
                int start = x;
                while (x < 8 && (row & (0x80 >> x)) != 0)
                {
                    x++;
                }

                if (x > start)
                {
                    runs[count++] = new RectangleF(start, y, x - start, 1);
                }
            }
        }

        if (count > 0)
        {
            tile.FillPath(tile.AddPath(ClipRegion.BuildPath(runs[..count])), tile.AddPaint(new SolidPaint(foreground)));
        }

        SubListId id = tile.EndSubList();
        return PatternPaint.FromSubList(id, tileBounds, Matrix3x2.CreateTranslation(origin));
    }
}
