// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// The stock objects of [MS-EMF] section 2.1.31 (FR-IMG-395). The document leaves the faces of the stock fonts and the colors of the default
/// palette to the implementation; the values here were read back from the stock objects of Windows.
/// </summary>
internal static class StockObjects
{
    internal const uint Flag = 0x80000000;

    internal static GdiPen BlackPen { get; } = new() { Color = 0 };

    internal static GdiBrush WhiteBrush { get; } = GdiBrush.Solid(0xFFFFFF);

    internal static LogFont SystemFont { get; } = Font(16, 700, 0, 34, "System");

    /// <summary>Gets the object of an index with the stock flag, or <see langword="null"/> when none has it.</summary>
    internal static object? Get(uint index)
    {
        return (index & ~Flag) switch
        {
            0 or 0x12 => WhiteBrush,
            1 => GdiBrush.Solid(0xC0C0C0),
            2 => GdiBrush.Solid(0x808080),
            3 => GdiBrush.Solid(0x404040),
            4 => GdiBrush.Solid(0),
            5 => GdiBrush.Null,
            6 => new GdiPen { Color = 0xFFFFFF },
            7 or 0x13 => BlackPen,
            8 => new GdiPen { Style = PenLineStyle.Null },
            0xA => Font(12, 400, 255, 49, "Terminal"),
            0xB => Font(12, 400, 0, 1, "Courier"),
            0xC => Font(12, 400, 0, 2, "MS Sans Serif"),
            0xD or 0xE => SystemFont,
            0xF => LogicalPalette.Default,
            0x10 => Font(15, 400, 0, 49, "Fixedsys"),
            0x11 => Font(-11, 400, 0, 0, "MS Shell Dlg"),
            _ => null,
        };
    }

    private static LogFont Font(int height, int weight, byte charset, byte pitch, string face)
    {
        return new LogFont { Height = height, Weight = weight, Charset = charset, PitchAndFamily = pitch, Face = face };
    }
}
