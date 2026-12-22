// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Objects;

/// <summary>
/// The property bag of a new Windows Media Player control (FR-MED-134), recorded from the control that PowerPoint 16.0 build 20625 made on a slide: the names, their order and their default values.
/// <c>_cx</c> and <c>_cy</c> are the size of the control in hundredths of a millimeter (360 EMU).
/// </summary>
internal static class WindowsMediaPlayerTemplate
{
    /// <summary>The number of EMU of one hundredth of a millimeter.</summary>
    internal const long EmuPerHimetric = 360;

    private static readonly (string Name, string Value)[] s_defaults =
    [
        ("URL", ""), ("rate", "1"), ("balance", "0"), ("currentPosition", "0"), ("defaultFrame", ""), ("playCount", "1"), ("autoStart", "-1"), ("currentMarker", "0"), ("invokeURLs", "-1"), ("baseURL", ""),
        ("volume", "50"), ("mute", "0"), ("uiMode", "full"), ("stretchToFit", "0"), ("windowlessVideo", "0"), ("enabled", "-1"), ("enableContextMenu", "-1"), ("fullScreen", "0"), ("SAMIStyle", ""),
        ("SAMILang", ""), ("SAMIFilename", ""), ("captioningID", ""), ("enableErrorDialogs", "0"),
    ];

    /// <summary>Gets a gray PNG of one pixel, the team-authored picture of a new control.</summary>
    internal static byte[] CreatePicture()
    {
        return Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAACklEQVR42mNIAAAAYgBhHBADfwAAAABJRU5ErkJggg==");
    }

    /// <summary>Gives the properties of a new control.</summary>
    /// <param name="url">The media that the control plays.</param>
    /// <param name="size">The size of the control.</param>
    /// <returns>The properties in the order of PowerPoint.</returns>
    internal static ImmutableArray<ActiveXProperty> Create(string url, Size2D size)
    {
        ImmutableArray<ActiveXProperty>.Builder properties = ImmutableArray.CreateBuilder<ActiveXProperty>(s_defaults.Length + 2);
        foreach ((string name, string value) in s_defaults)
        {
            properties.Add(new ActiveXProperty(name, name == "URL" ? url : value, false));
        }

        properties.Add(new ActiveXProperty("_cx", (size.Width.Emu / EmuPerHimetric).ToString(CultureInfo.InvariantCulture), false));
        properties.Add(new ActiveXProperty("_cy", (size.Height.Emu / EmuPerHimetric).ToString(CultureInfo.InvariantCulture), false));
        return properties.MoveToImmutable();
    }
}
