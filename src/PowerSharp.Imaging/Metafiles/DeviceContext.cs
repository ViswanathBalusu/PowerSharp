// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// The state of the playback device context (FR-IMG-392). The initial values are those of a new memory device context of Windows, which
/// [MS-EMF] and [MS-WMF] leave to the device; they were read back from one.
/// </summary>
internal sealed class DeviceContext
{
    internal const int Transparent = 1;
    internal const int CopyPen = 13;

    internal Matrix3x2 World { get; set; } = Matrix3x2.Identity;

    internal MapMode MapMode { get; set; } = MapMode.Text;

    internal Vector2 WindowOrigin { get; set; }

    internal Vector2 WindowExtent { get; set; } = Vector2.One;

    internal Vector2 ViewportOrigin { get; set; }

    internal Vector2 ViewportExtent { get; set; } = Vector2.One;

    /// <summary>Gets or sets the current position in logical units.</summary>
    internal Vector2 Position { get; set; }

    internal GdiPen Pen { get; set; } = StockObjects.BlackPen;

    internal GdiBrush Brush { get; set; } = StockObjects.WhiteBrush;

    internal LogFont Font { get; set; } = StockObjects.SystemFont;

    internal LogicalPalette Palette { get; set; } = LogicalPalette.Default;

    internal int BackgroundMode { get; set; } = 2;

    internal uint BackgroundColor { get; set; } = 0xFFFFFF;

    internal uint TextColor { get; set; }

    internal uint TextAlign { get; set; }

    internal float CharacterExtra { get; set; }

    /// <summary>Gets or sets the extra space of one break character: the total of the justification record divided by its count.</summary>
    internal float BreakExtra { get; set; }

    internal int PolygonFillMode { get; set; } = 1;

    internal int Rop2 { get; set; } = CopyPen;

    internal int StretchMode { get; set; } = 1;

    internal float MiterLimit { get; set; } = 10f;

    internal bool ArcClockwise { get; set; }

    internal ClipRegion Clip { get; set; } = ClipRegion.Unbounded;

    internal ClipRegion MetaRegion { get; set; } = ClipRegion.Unbounded;

    internal Vector2 BrushOrigin { get; set; }

    internal uint Layout { get; set; }

    internal bool IsOpaque => BackgroundMode != Transparent;

    internal DeviceContext Clone()
    {
        return (DeviceContext)MemberwiseClone();
    }

    /// <summary>Writes the numbers of the state, for tests.</summary>
    internal string Describe()
    {
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"world {World.M11} {World.M12} {World.M21} {World.M22} {World.M31} {World.M32}; mode {MapMode}");
        _ = text.Append(CultureInfo.InvariantCulture, $"; window {WindowOrigin.X},{WindowOrigin.Y} {WindowExtent.X}x{WindowExtent.Y}");
        _ = text.Append(CultureInfo.InvariantCulture, $"; viewport {ViewportOrigin.X},{ViewportOrigin.Y} {ViewportExtent.X}x{ViewportExtent.Y}");
        _ = text.Append(CultureInfo.InvariantCulture, $"; at {Position.X},{Position.Y}; bk {BackgroundMode} {BackgroundColor:X6}; text {TextColor:X6} {TextAlign}");
        _ = text.Append(CultureInfo.InvariantCulture, $"; fill {PolygonFillMode}; rop2 {Rop2}; stretch {StretchMode}; miter {MiterLimit}; arc {(ArcClockwise ? 2 : 1)}");
        _ = text.Append(CultureInfo.InvariantCulture, $"; origin {BrushOrigin.X},{BrushOrigin.Y}; layout {Layout}");
        return text.ToString();
    }
}
