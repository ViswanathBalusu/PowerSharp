// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Metafiles;

namespace PowerSharp.Imaging.Codecs.Pict;

/// <summary>
/// Takes the picture out of a PICT that is kept with its <c>OfficeArtMetafileHeader</c> ([MS-ODRAW] 2.2.31), as the reader of PPT files keeps it
/// (FR-PPT-175, FR-IMG-384).
/// </summary>
internal static class PictBlip
{
    /// <summary>The most bytes of a picture that are inflated. A larger one is not drawn.</summary>
    internal const int MaxPictureBytes = 64 * 1024 * 1024;

    private const int HeaderLength = 34;
    private const int StoredSizeOffset = 28;
    private const int CompressionOffset = 32;
    private const byte Deflated = 0;

    /// <summary>Gets the picture.</summary>
    /// <param name="data">The header and what follows it, which <see cref="Primitives.Imaging.ImageSniffer"/> has recognized.</param>
    /// <param name="session">The reporter of the playback.</param>
    /// <returns>The picture without the header, or an empty span when it cannot be inflated.</returns>
    internal static ReadOnlySpan<byte> GetPicture(ReadOnlySpan<byte> data, MetafileSession session)
    {
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint stored = BinaryPrimitives.ReadUInt32LittleEndian(data[StoredSizeOffset..]);
        ReadOnlySpan<byte> content = data[HeaderLength..];
        content = stored < (uint)content.Length ? content[..(int)stored] : content;
        if (data[CompressionOffset] != Deflated)
        {
            return content;
        }

        PngInflateStatus status = PngInflate.TryInflate(content, Math.Min(size, MaxPictureBytes), out byte[] picture);
        if (status == PngInflateStatus.TooLarge && size > MaxPictureBytes)
        {
            session.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, deduplicationKey: "pict-size");
        }

        return picture;
    }
}
