// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Agents;

/// <summary>What a file is, by its content.</summary>
/// <param name="Type">The type.</param>
/// <param name="MediaType">The media type.</param>
/// <param name="Extensions">The extensions that a name for it may have; the first one is given to a name without one of them.</param>
internal sealed record ContentType(UploadType Type, string MediaType, params string[] Extensions)
{
    /// <summary>Gets what the reader said about a deck.</summary>
    internal UploadCheck? Check { get; init; }

    /// <summary>Makes a name for people whose extension does not claim another type.</summary>
    internal string NameFor(string? fileName)
    {
        const string Unnamed = "upload";
        string name = HostText.ToFileName(fileName) ?? Unnamed;
        return Extensions.Any(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) && name.Length > extension.Length)
            ? name
            : (HostText.Truncate(name, HostText.MaxFileNameLength - Extensions[0].Length) ?? Unnamed) + Extensions[0];
    }
}

/// <summary>
/// Finds out what an uploaded file is (FR-AGT-164): one of the types that the host takes, or nothing. The name of the file and what the client says about it are not even asked for.
/// </summary>
/// <param name="limits">The limits for decks and pictures.</param>
internal sealed class ContentTypeSniffer(ResourceLimits limits)
{
    /// <summary>How many of the first bytes tell whether a file can be a deck.</summary>
    internal const int HeadBytes = 8;

    private static ReadOnlySpan<byte> ZipSignature => "PK"u8;

    private static ReadOnlySpan<byte> CompoundFileSignature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Tells from the first bytes whether a file can be a deck: a ZIP package, a compound file or XML. Others need not be read any further than a picture or a text may go.</summary>
    internal static bool CanBeDeck(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            head = head[3..];
        }

        return head.StartsWith(ZipSignature) || head.StartsWith(CompoundFileSignature) || head.TrimStart(" \t\r\n"u8).StartsWith("<"u8);
    }

    /// <summary>Finds the type.</summary>
    /// <param name="content">The file, which can seek and is at its start.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The type, or <see langword="null"/> when the host does not take the file.</returns>
    internal async ValueTask<ContentType?> FindAsync(Stream content, CancellationToken cancellationToken)
    {
        // A file that begins as a picture is a picture, whatever comes after it: it is never read as anything else later on.
        byte[] head = new byte[HeadBytes];
        int count = await content.ReadAtLeastAsync(head, HeadBytes, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        content.Position = 0;
        if (ImageSniffer.TryIdentify(content, out ImageInfo? image))
        {
            return OfImage(image);
        }

        content.Position = 0;
        if (CanBeDeck(head.AsSpan(0, count)) && await FindDeckAsync(content, cancellationToken).ConfigureAwait(false) is { } deck)
        {
            return deck;
        }

        content.Position = 0;
        return await TextSniffer.FindAsync(content, cancellationToken).ConfigureAwait(false);
    }

    private ContentType? OfImage(ImageInfo image)
    {
        bool isSmallEnough = image.PixelWidth <= limits.MaxImageDimension
            && image.PixelHeight <= limits.MaxImageDimension
            && (long)image.PixelWidth * image.PixelHeight <= limits.MaxImagePixels;
        if (!isSmallEnough || !(image.Format == ImageFormat.Svg || ImageCodecs.CanDecode(image.Format)))
        {
            return null;
        }

        string extension = "." + ImageContentTypes.GetFileExtension(image.Format);
        string[] extensions = image.Format switch
        {
            ImageFormat.Jpeg => [".jpg", ".jpeg", ".jpe", ".jfif"],
            ImageFormat.Tiff => [".tiff", ".tif"],
            ImageFormat.Svg => [".svg", ".svgz"],
            _ => [extension],
        };
        return new ContentType(UploadType.Image, ImageContentTypes.GetContentType(image.Format), extensions);
    }

    // Only a deck that opens is one: what is not read here would fail later, when a person counts on it.
    private async ValueTask<ContentType?> FindDeckAsync(Stream content, CancellationToken cancellationToken)
    {
        try
        {
            using Presentation deck = await Presentation.LoadAsync(content, new LoadOptions { Limits = limits }, cancellationToken).ConfigureAwait(false);
            (string extension, string mediaType) = DeckFormats.Of(deck.SourceFormat);
            return mediaType == ImageContentTypes.UnknownContentType ? null : new ContentType(UploadType.Deck, mediaType, extension) { Check = UploadCheck.Of(deck) };
        }
        catch (PowerSharpException)
        {
            return null;
        }
    }
}
