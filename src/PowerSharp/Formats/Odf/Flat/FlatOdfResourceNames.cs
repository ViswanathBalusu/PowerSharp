// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Odf.Flat;

/// <summary>What an inline binary of a flat file is, which decides the folder of its path.</summary>
internal enum FlatResourceKind
{
    /// <summary>A picture, in <c>Pictures/</c>: the content of <c>draw:image</c>, <c>draw:fill-image</c>, <c>text:list-level-style-image</c> and <c>style:background-image</c>.</summary>
    Picture,

    /// <summary>An OLE object, as <c>Object &lt;n&gt;</c>: the content of <c>draw:object-ole</c>.</summary>
    Object,

    /// <summary>An embedded font, in <c>Fonts/</c>: the content of <c>svg:font-face-uri</c>.</summary>
    Font,
}

/// <summary>
/// The package paths that the inline binaries of a flat file get, so that its parts refer to them the way the parts of a package do (FR-ODP-012):
/// <c>Pictures/&lt;first 16 hex digits of SHA-256&gt;.&lt;ext&gt;</c>, <c>Fonts/&lt;hash&gt;.&lt;ext&gt;</c> and <c>Object &lt;n&gt;</c>. The extension comes
/// from the first bytes of the content (<c>bin</c> when they name nothing known).
/// </summary>
internal static class FlatOdfResourceNames
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> EmfSignature => [0x01, 0x00, 0x00, 0x00];

    private static ReadOnlySpan<byte> WmfPlaceable => [0xD7, 0xCD, 0xC6, 0x9A];

    private static ReadOnlySpan<byte> WmfMemory => [0x01, 0x00, 0x09, 0x00];

    private static ReadOnlySpan<byte> WmfDisk => [0x02, 0x00, 0x09, 0x00];

    private static ReadOnlySpan<byte> TrueTypeSignature => [0x00, 0x01, 0x00, 0x00];

    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    /// <summary>The number of hexadecimal digits of the hash in a name.</summary>
    public const int HashDigits = 16;

    /// <summary>Tells which kind of resource the content of a parent element is.</summary>
    /// <param name="parentLocalName">The local name of the element that holds <c>office:binary-data</c>.</param>
    /// <returns>The kind; a picture for every element that is not an OLE object or a font face.</returns>
    public static FlatResourceKind KindOf(string parentLocalName)
    {
        return parentLocalName switch
        {
            "object-ole" => FlatResourceKind.Object,
            "font-face-uri" => FlatResourceKind.Font,
            _ => FlatResourceKind.Picture,
        };
    }

    /// <summary>Gives the path of a picture or font.</summary>
    /// <param name="kind">The kind, <see cref="FlatResourceKind.Picture"/> or <see cref="FlatResourceKind.Font"/>.</param>
    /// <param name="id">The id of the content.</param>
    /// <param name="prefix">The first bytes of the content.</param>
    /// <param name="digits">The number of hexadecimal digits of the hash to use: <see cref="HashDigits"/>, or more after a clash.</param>
    /// <returns>The path.</returns>
    public static string FilePath(FlatResourceKind kind, BlobId id, ReadOnlySpan<byte> prefix, int digits)
    {
        string folder = kind == FlatResourceKind.Font ? "Fonts/" : "Pictures/";
        string extension = kind == FlatResourceKind.Font ? FontExtension(prefix) : PictureExtension(prefix);
        return folder + id.ToHexPrefix(digits) + "." + extension;
    }

    /// <summary>Gives the path of an object.</summary>
    /// <param name="number">The number of the object in the document, from 1.</param>
    /// <returns>The path, <c>Object 1</c> and so on.</returns>
    public static string ObjectPath(int number)
    {
        return "Object " + number.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Gives the link that a part uses for an object: the path with <c>./</c> in front, as producers write it.</summary>
    /// <param name="path">The path from <see cref="ObjectPath"/>.</param>
    /// <returns>The link.</returns>
    public static string ObjectLink(string path)
    {
        return "./" + path;
    }

    /// <summary>Names the kind of a picture from its first bytes.</summary>
    /// <param name="prefix">The first bytes, at most a few hundred are looked at.</param>
    /// <returns>The extension without a dot; <c>bin</c> for content that matches nothing known.</returns>
    public static string PictureExtension(ReadOnlySpan<byte> prefix)
    {
        if (prefix.StartsWith(PngSignature))
        {
            return "png";
        }

        if (prefix.StartsWith(JpegSignature))
        {
            return "jpg";
        }

        if (prefix.StartsWith("GIF87a"u8) || prefix.StartsWith("GIF89a"u8))
        {
            return "gif";
        }

        if (prefix.StartsWith("BM"u8))
        {
            return "bmp";
        }

        if (prefix.StartsWith("II*\0"u8) || prefix.StartsWith("MM\0*"u8))
        {
            return "tif";
        }

        if (prefix.Length >= 12 && prefix.StartsWith("RIFF"u8) && prefix[8..12].SequenceEqual("WEBP"u8))
        {
            return "webp";
        }

        if (prefix.Length >= 44 && prefix.StartsWith(EmfSignature) && prefix[40..44].SequenceEqual(" EMF"u8))
        {
            return "emf";
        }

        if (prefix.StartsWith(WmfPlaceable) || prefix.StartsWith(WmfMemory) || prefix.StartsWith(WmfDisk))
        {
            return "wmf";
        }

        return LooksLikeSvg(prefix) ? "svg" : "bin";
    }

    /// <summary>Names the kind of an embedded font from its first bytes.</summary>
    /// <param name="prefix">The first bytes.</param>
    /// <returns>The extension without a dot; <c>bin</c> for content that matches nothing known.</returns>
    public static string FontExtension(ReadOnlySpan<byte> prefix)
    {
        if (prefix.StartsWith(TrueTypeSignature) || prefix.StartsWith("true"u8))
        {
            return "ttf";
        }

        if (prefix.StartsWith("OTTO"u8))
        {
            return "otf";
        }

        if (prefix.StartsWith("wOFF"u8))
        {
            return "woff";
        }

        return prefix.StartsWith("wOF2"u8) ? "woff2" : "bin";
    }

    // SVG is text: after an optional byte order mark and white space it starts with '<', and an svg element is somewhere in the first bytes.
    private static bool LooksLikeSvg(ReadOnlySpan<byte> prefix)
    {
        if (prefix.StartsWith(Utf8Bom))
        {
            prefix = prefix[3..];
        }

        int start = 0;
        while (start < prefix.Length && prefix[start] is 0x20 or 0x09 or 0x0A or 0x0D)
        {
            start++;
        }

        prefix = prefix[start..];
        return prefix.StartsWith("<"u8) && prefix.IndexOf("<svg"u8) >= 0;
    }
}
