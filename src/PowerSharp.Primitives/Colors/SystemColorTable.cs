// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// The built-in RGB values of the 30 system colors (spec 04 section 6.11): the default Windows 10 values that PowerPoint
/// typically records in <c>lastClr</c>. There is no standard table; this one is PowerSharp's definition, and
/// <see cref="SystemColorPolicy.Overrides"/> replaces entries of it. Nothing here reads the operating system (FR-CORE-194).
/// </summary>
internal static class SystemColorTable
{
    /// <summary>Gets the built-in value of a system color.</summary>
    /// <param name="color">The system color.</param>
    /// <param name="value">The value, or black when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="false"/> for <see cref="SystemColor.Unknown"/> and for a value that is not a defined member.</returns>
    internal static bool TryGetRgb(SystemColor color, out Rgb24 value)
    {
        int packed = color switch
        {
            SystemColor.ScrollBar => 0xC8C8C8,
            SystemColor.Background => 0x000000,
            SystemColor.ActiveCaption => 0x99B4D1,
            SystemColor.InactiveCaption => 0xBFCDDB,
            SystemColor.Menu => 0xF0F0F0,
            SystemColor.Window => 0xFFFFFF,
            SystemColor.WindowFrame => 0x646464,
            SystemColor.MenuText => 0x000000,
            SystemColor.WindowText => 0x000000,
            SystemColor.CaptionText => 0x000000,
            SystemColor.ActiveBorder => 0xB4B4B4,
            SystemColor.InactiveBorder => 0xF4F7FC,
            SystemColor.AppWorkspace => 0xABABAB,
            SystemColor.Highlight => 0x0078D7,
            SystemColor.HighlightText => 0xFFFFFF,
            SystemColor.ButtonFace => 0xF0F0F0,
            SystemColor.ButtonShadow => 0xA0A0A0,
            SystemColor.GrayText => 0x6D6D6D,
            SystemColor.ButtonText => 0x000000,
            SystemColor.InactiveCaptionText => 0x000000,
            SystemColor.ButtonHighlight => 0xFFFFFF,
            SystemColor.ThreeDDarkShadow => 0x696969,
            SystemColor.ThreeDLight => 0xE3E3E3,
            SystemColor.InfoText => 0x000000,
            SystemColor.InfoBackground => 0xFFFFE1,
            SystemColor.HotLight => 0x0066CC,
            SystemColor.GradientActiveCaption => 0xB9D1EA,
            SystemColor.GradientInactiveCaption => 0xD7E4F2,
            SystemColor.MenuHighlight => 0x3399FF,
            SystemColor.MenuBar => 0xF0F0F0,
            _ => -1,
        };

        if (packed < 0)
        {
            value = default;
            return false;
        }

        value = new Rgb24((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);
        return true;
    }
}
