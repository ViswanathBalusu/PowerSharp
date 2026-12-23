// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Pictures;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>
/// Maps the three properties that name a picture, an index of the BLIP store, a name and flags, to a picture of the model (FR-PPT-179, T22.11.05).
/// The target of a link is stored only; nothing here opens it.
/// </summary>
internal static class LinkedPictureMapper
{
    private const uint FileName = 0x1;
    private const uint Url = 0x2;
    private const uint LinkToFile = 0x8;

    /// <summary>Maps a picture.</summary>
    /// <param name="context">The shape.</param>
    /// <param name="index">The property with the index of the picture.</param>
    /// <param name="name">The property with the name or the target.</param>
    /// <param name="flags">The property with the <c>MSOBLIPFLAGS</c>.</param>
    /// <returns>The picture; without an image when the index is 0 or dangling.</returns>
    internal static Blip Map(ShapeFormatContext context, ushort index, ushort name, ushort flags)
    {
        ArgumentNullException.ThrowIfNull(context);
        OfficeArtProperties properties = context.Properties;
        uint blip = properties.GetUInt32(index, 0);
        ImageReference? image = blip == 0 ? null : context.Blips.GetImage(blip);
        return new Blip(image, GetTarget(properties.GetString(name), properties.GetUInt32(flags, 0)));
    }

    /// <summary>Gets the target of a linked picture.</summary>
    /// <param name="name">The name of the picture.</param>
    /// <param name="flags">The <c>MSOBLIPFLAGS</c> ([MS-ODRAW] 2.4.9).</param>
    /// <returns>The target; <see langword="null"/> when the name only describes the picture or is no address.</returns>
    internal static Uri? GetTarget(string? name, uint flags)
    {
        if (string.IsNullOrEmpty(name) || (flags & LinkToFile) == 0 || (flags & (FileName | Url)) == 0)
        {
            return null;
        }

        return Uri.TryCreate(name, UriKind.RelativeOrAbsolute, out Uri? target) ? target : null;
    }
}
