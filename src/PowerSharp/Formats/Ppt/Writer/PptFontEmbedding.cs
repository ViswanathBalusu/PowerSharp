// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Finds the embedded fonts that a PPT file can have, as EOT data (FR-PPT-337, FR-PPT-367).</summary>
/// <remarks>
/// A PPT file holds embedded fonts as Embedded OpenType, as a PPTX file does. Fonts of other sources, such as an ODP file, are font files; the text package turns them into EOT
/// through <see cref="IFontEmbedder"/>. Without that service, only fonts that are EOT already can be written, and their permission is read from the header.
/// </remarks>
internal static class PptFontEmbedding
{
    private const int StyleCount = 4;
    private const int HeaderLength = 36;
    private const int PermissionOffset = 32;

    // Bits 1 to 3 of fsType are the usage permission; the least restrictive one that is set counts. A bitmap-only font must not be embedded with its outlines.
    private const int UsageMask = 0x000E;
    private const int Restricted = 0x0002;
    private const int BitmapOnly = 0x0200;

    /// <summary>Gives a font of the presentation as the file can have it.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="font">The embedded font.</param>
    /// <param name="services">Has the service of the text package.</param>
    /// <returns>The font with EOT data, or <see langword="null"/> when its permission forbids it, and when nothing can turn it into EOT.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static EmbeddedFont? Convert(Presentation presentation, EmbeddedFont font, LayoutServices services)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(services);
        if (font.Format == EmbeddedFontFormat.Eot)
        {
            return IsAllowed(font) ? font : null;
        }

        if ((services.FontEmbedding as IFontEmbedder)?.EncodeAsEot(presentation, font) is not { } data)
        {
            return null;
        }

        var styles = new IBlobSource?[StyleCount];
        for (int style = 0; style < StyleCount; style++)
        {
            styles[style] = data[style] is { } bytes ? new FontData(bytes) : null;
        }

        return new EmbeddedFont(font.Font, styles[0], styles[1], styles[2], styles[3]);
    }

    /// <summary>Gives the fonts to write and reports those that are left out.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="services">Has the service of the text package.</param>
    /// <param name="losses">Receives PS2258.</param>
    /// <returns>The fonts, in the order of the presentation.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static IReadOnlyList<EmbeddedFont> Select(Presentation presentation, LayoutServices services, PptWriteLosses losses)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(losses);
        var result = new List<EmbeddedFont>();
        foreach (EmbeddedFont font in presentation.FontsForReading.EmbeddedFonts)
        {
            if (Convert(presentation, font, services) is { } converted)
            {
                result.Add(converted);
            }
            else if (!losses.IsPlanned)
            {
                // The rules of a plan have it already.
                _ = losses.Report(
                    DiagnosticDescriptors.EmbeddedFontDropped,
                    ConversionLossKind.Dropped,
                    LossSeverity.Minor,
                    "font.embedded",
                    "omitted: the font cannot be embedded in this format, or its license does not allow it",
                    presentation,
                    key: "PS2258:" + font.Typeface);
            }
        }

        return result;
    }

    private static bool IsAllowed(EmbeddedFont font)
    {
        Span<byte> header = stackalloc byte[HeaderLength];
        for (int style = 0; style < StyleCount; style++)
        {
            if (font.GetData(style) is not { } data)
            {
                continue;
            }

            using Stream stream = data.OpenRead();
            int permission = stream.ReadAtLeast(header, HeaderLength, throwOnEndOfStream: false) < HeaderLength ? 0 : BinaryPrimitives.ReadUInt16LittleEndian(header[PermissionOffset..]);
            if ((permission & UsageMask) == Restricted || (permission & BitmapOnly) != 0)
            {
                return false;
            }
        }

        return true;
    }

    private sealed class FontData(byte[] content) : IBlobSource
    {
        public long Length => content.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(content, writable: false);
        }
    }
}
