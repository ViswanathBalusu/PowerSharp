// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives;

/// <summary>
/// The units in which a <see cref="Length"/> can be created and read (FR-CORE-029).
/// <see cref="Pixel"/> depends on a DPI value that the caller passes; every other unit has a fixed size in EMU.
/// </summary>
public enum LengthUnit
{
    /// <summary>English metric unit: 1/914,400 inch. The storage unit of <see cref="Length"/>.</summary>
    Emu,

    /// <summary>Typographic point: 1/72 inch, 12,700 EMU.</summary>
    Point,

    /// <summary>Inch: 914,400 EMU.</summary>
    Inch,

    /// <summary>Centimeter: 360,000 EMU.</summary>
    Centimeter,

    /// <summary>Millimeter: 36,000 EMU.</summary>
    Millimeter,

    /// <summary>Pica: 12 points, 152,400 EMU.</summary>
    Pica,

    /// <summary>Twip: 1/20 point, 635 EMU.</summary>
    Twip,

    /// <summary>Centipoint: 1/100 point, 127 EMU.</summary>
    Centipoint,

    /// <summary>Hundredth of a millimeter: 360 EMU.</summary>
    HundredthMillimeter,

    /// <summary>PPT master unit: 1/576 inch, 1,587.5 EMU.</summary>
    MasterUnit,

    /// <summary>Pixel at a caller-supplied DPI (96 by default): 914,400 / DPI EMU.</summary>
    Pixel,
}
