// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>The kinds of logical brushes.</summary>
internal enum GdiBrushKind
{
    Solid,
    Null,
    Hatched,
    Pattern,
}

/// <summary>A logical brush (FR-IMG-397). A pattern brush keeps the bytes of its bitmap and decodes them when it paints first.</summary>
internal sealed class GdiBrush
{
    private byte[] _info = [];
    private byte[] _bits = [];
    private uint _usage;
    private bool _isMonochrome;

    internal static GdiBrush Null { get; } = new() { Kind = GdiBrushKind.Null };

    internal GdiBrushKind Kind { get; private init; }

    internal uint Color { get; private init; }

    internal uint Hatch { get; private init; }

    internal static GdiBrush Solid(uint color)
    {
        return new GdiBrush { Color = color };
    }

    /// <summary>Creates the brush of a LogBrush object: style, color and hatch.</summary>
    internal static GdiBrush Create(uint style, uint color, uint hatch)
    {
        return style switch
        {
            1 => Null,
            2 => new GdiBrush { Kind = GdiBrushKind.Hatched, Color = color, Hatch = hatch },
            _ => Solid(color),
        };
    }

    /// <summary>Creates a brush that repeats a bitmap.</summary>
    /// <param name="source">The bitmap.</param>
    /// <param name="monochrome">Tells whether the bitmap takes the text and the background color of the device context.</param>
    internal static GdiBrush Pattern(in DibSource source, bool monochrome)
    {
        return new GdiBrush
        {
            Kind = GdiBrushKind.Pattern,
            _info = source.Info.ToArray(),
            _bits = source.Bits.ToArray(),
            _usage = source.Usage,
            _isMonochrome = monochrome,
        };
    }

    /// <summary>Creates the paint of the brush in device space, or returns <see langword="null"/> when it paints nothing.</summary>
    internal Paint? CreatePaint(MetafileCanvas canvas, DeviceContext dc)
    {
        LogicalPalette palette = dc.Palette;
        switch (Kind)
        {
            case GdiBrushKind.Null:
                return null;
            case GdiBrushKind.Hatched:
                return CreateHatch(canvas, dc);
            case GdiBrushKind.Pattern:
                var source = new DibSource(_info, _bits, _usage);
                MetafileImage? image = _isMonochrome
                    ? canvas.Images.Get(source, palette, PixelTreatment.Monochrome, 0, palette.Resolve(dc.TextColor), palette.Resolve(dc.BackgroundColor))
                    : canvas.Images.Get(source, palette, PixelTreatment.None, 0);
                return image is { } tile
                    ? PatternPaint.FromImage(tile.Id, new RectangleF(0, 0, tile.Width, tile.Height), HatchTiles.Place(canvas, dc.BrushOrigin))
                    : null;
            default:
                return MetafileCanvas.Solid(palette.Resolve(Color));
        }
    }

    /// <summary>Gets the color that stands for the brush where only one color can be used.</summary>
    internal uint RepresentativeColor(DeviceContext dc)
    {
        return dc.Palette.Resolve(Color);
    }

    private Paint CreateHatch(MetafileCanvas canvas, DeviceContext dc)
    {
        LogicalPalette palette = dc.Palette;

        // The styles from 6 on name a solid color: that of the brush, of the text or of the background.
        if (HatchTiles.Gdi(Hatch, canvas.DrawsLikeGdi) is not { } mask)
        {
            uint solid = Hatch switch
            {
                8 or 9 => dc.TextColor,
                0xA or 0xB => dc.BackgroundColor,
                _ => Color,
            };
            return MetafileCanvas.Solid(palette.Resolve(solid));
        }

        ColorF? background = dc.IsOpaque ? MetafileCanvas.ToColor(palette.Resolve(dc.BackgroundColor)) : null;
        ulong edge = canvas.DrawsLikeGdi ? 0 : HatchTiles.GdiEdge(Hatch);
        return HatchTiles.CreatePaint(canvas, mask, MetafileCanvas.ToColor(palette.Resolve(Color)), background, dc.BrushOrigin, edge);
    }
}
