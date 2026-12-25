// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>
/// The pictures of QuickDraw (PICT) that the load of a PPT file keeps as they are in it, with an <see cref="MetafileHeader"/> in front and often compressed (FR-PPT-175). A PPT file gets them
/// back like that. Files of other formats get the picture itself, because no other program looks for that header.
/// </summary>
internal static class KeptPict
{
    /// <summary>The content type that the load gives them.</summary>
    internal const string ContentType = "image/x-pict";

    private const byte NoFilter = 0xFE;
    private const int VersionOffset = 10;
    private const int ApplicationHeaderLength = 512;

    // The version opcode of a picture of version 2, behind its size and frame.
    private static ReadOnlySpan<byte> Version => [0x00, 0x11, 0x02, 0xFF];

    /// <summary>Tells whether an image is a PICT with the header of a metafile in front.</summary>
    /// <param name="image">The image.</param>
    /// <returns><see langword="true"/> for what the load of a PPT file kept, also when a file of another format has it.</returns>
    internal static bool IsKept(PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.ContentType != ContentType && image.Format != ImageFormat.Pict)
        {
            return false;
        }

        Span<byte> head = stackalloc byte[MetafileHeader.Size];
        using Stream content = image.OpenRead();
        return content.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length
            && head[^1] == NoFilter
            && head[^2] is (byte)MetafileCompression.Deflate or (byte)MetafileCompression.None
            && !head[VersionOffset..].StartsWith(Version);
    }

    /// <summary>Gives the file of an image for another format than PPT.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The picture without the header and not compressed, or the image as it is when it has no such header or cannot be inflated.</returns>
    internal static IBlobSource GetFile(PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        IBlobSource source = image.Owner.GetSource(image.Id);

        // Only what is a picture behind the header has the format.
        return image.Format == ImageFormat.Pict && IsKept(image) && TryUnwrap(image.ReadAllBytes(), out byte[] picture) ? new Unwrapped(picture) : source;
    }

    /// <summary>Takes away the 512 bytes in front of a picture that comes from a PICT file; a PPT file has the picture without them.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The picture.</returns>
    internal static ReadOnlyMemory<byte> TrimFile(ReadOnlyMemory<byte> file)
    {
        return !HasVersion(file.Span) && file.Length > ApplicationHeaderLength && HasVersion(file.Span[ApplicationHeaderLength..]) ? file[ApplicationHeaderLength..] : file;
    }

    private static bool HasVersion(ReadOnlySpan<byte> picture)
    {
        return picture.Length > VersionOffset && picture[VersionOffset..].StartsWith(Version);
    }

    private static bool TryUnwrap(ReadOnlyMemory<byte> kept, out byte[] picture)
    {
        var header = MetafileHeader.Read(kept.Span);
        ReadOnlyMemory<byte> stored = kept[MetafileHeader.Size..];
        stored = stored[..(int)Math.Min(header.StoredSize, (uint)stored.Length)];
        if (header.Compression == MetafileCompression.None)
        {
            picture = stored.ToArray();
            return picture.Length > 0;
        }

        try
        {
            return BoundedZlib.TryInflate(new ReadOnlySequence<byte>(stored), header.UncompressedSize, PptLimits.Default, new DiagnosticsReporter(DiagnosticsSinks.Null), null, default, out picture)
                == ZlibInflateStatus.Ok;
        }
        catch (ResourceLimitExceededException)
        {
            // Nothing asks for the picture itself here; the file keeps what it had.
            picture = [];
            return false;
        }
    }

    private sealed class Unwrapped(byte[] picture) : IBlobSource
    {
        public long Length => picture.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(picture, writable: false);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = picture;
            return true;
        }
    }
}
