// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO.Hashing;
using System.Text;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Makes the GUIDs that a chart part needs, such as those of new field runs, so that the same chart always gets the same ones (SR-CHM-137).</summary>
internal static class ChartGuidFactory
{
    /// <summary>Makes the GUID of an element.</summary>
    /// <param name="partName">The name of the part that is written.</param>
    /// <param name="elementPath">The names of the element and those around it, from the root.</param>
    /// <param name="position">The number of the element among those with the same path, from 0 on.</param>
    /// <returns>A GUID of version 8, which RFC 9562 has for values of an own form.</returns>
    public static Guid Create(string partName, string elementPath, int position)
    {
        ArgumentException.ThrowIfNullOrEmpty(partName);
        ArgumentException.ThrowIfNullOrEmpty(elementPath);
        ArgumentOutOfRangeException.ThrowIfNegative(position);

        // Part names do not depend on case; neither has a line feed.
        string key = string.Create(CultureInfo.InvariantCulture, $"{partName.ToUpperInvariant()}\n{elementPath}\n{position}");
        byte[] bytes = XxHash128.Hash(Encoding.UTF8.GetBytes(key));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}
