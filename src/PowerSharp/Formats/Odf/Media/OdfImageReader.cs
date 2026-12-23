// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Formats.Odf.Media;

/// <summary>
/// Finds the images that pages, fills and previews name (FR-ODP-250, FR-ODP-251, FR-ODP-253, FR-ODP-257, T23.10.01): an image of the document becomes an
/// image of the presentation, and what it is comes from its bytes, not from its name or the manifest.
/// </summary>
internal sealed class OdfImageReader
{
    // SVG is found within the first 64 KiB, everything else within less.
    private const int HeadBytes = 64 * 1024;

    // SVM, the metafile of the OpenOffice.org lineage: its files start with this name, which the header record repeats.
    private static readonly byte[] s_svmSignature = "VCLMTF"u8.ToArray();

    private readonly OdfReadContext _document;
    private readonly OdfDocumentContent _content;
    private readonly Dictionary<string, ImageReference?> _known = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BlobId> _undecoded = new(StringComparer.Ordinal);

    private OdfImageReader(OdfReadContext document, OdfDocumentContent content)
    {
        _document = document;
        _content = content;
    }

    /// <summary>Gets the images that are kept as they are because the library does not decode them, by their path in the document (FR-ODP-257).</summary>
    public IReadOnlyDictionary<string, BlobId> Undecoded => _undecoded;

    /// <summary>
    /// Connects a document with its files: the images, sounds, media and objects that its pages name are found from here on. A document without this call reads
    /// everything but its files.
    /// </summary>
    /// <param name="document">The context of the document.</param>
    /// <param name="content">The files.</param>
    /// <returns>The image reader.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static OdfImageReader Attach(OdfReadContext document, OdfDocumentContent content)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(content);
        var images = new OdfImageReader(document, content);
        document.Content = content;
        document.Images = images;
        document.ImageLookup = images.Find;
        document.SoundLookup = images.FindSound;
        return images;
    }

    /// <summary>Finds an image.</summary>
    /// <param name="href">The value of <c>xlink:href</c>.</param>
    /// <returns>The image, or <see langword="null"/> when the document has no such file or it is no image that the library knows.</returns>
    public ImageReference? Find(string href)
    {
        ArgumentNullException.ThrowIfNull(href);
        if (_known.TryGetValue(href, out ImageReference? known))
        {
            return known;
        }

        ImageReference? found = null;
        if (_content.TryGetFile(href, out BlobId id, out string path))
        {
            byte[] head = _content.ReadPrefix(id, HeadBytes);
            ImageFormat format = ImageSniffer.DetectFormat(head);
            if (format != ImageFormat.Unknown)
            {
                found = _document.Presentation.Images.RegisterLoaded(id, ImageSniffer.GetContentType(format)).Reference;
            }
            else if (IsSvm(head))
            {
                _undecoded[path] = id;
                _document.Scope.Diagnostics.Report(DiagnosticDescriptors.ReplacementImageFormatNotDecodable, new(PartName: path), deduplicationKey: "odf.svm");
            }
        }

        _known.Add(href, found);
        return found;
    }

    /// <summary>Tells whether a reference names a file that is kept without being decoded, which has been reported.</summary>
    /// <param name="href">The value of <c>xlink:href</c>.</param>
    /// <returns><see langword="true"/> for such a file.</returns>
    public bool IsUndecoded(string href)
    {
        return _content.TryGetFile(href, out _, out string path) && _undecoded.ContainsKey(path);
    }

    /// <summary>Tells whether bytes start like an SVM metafile.</summary>
    /// <param name="head">The first bytes of the file.</param>
    /// <returns><see langword="true"/> for SVM.</returns>
    public static bool IsSvm(ReadOnlySpan<byte> head)
    {
        return head.StartsWith(s_svmSignature);
    }

    // The sound of a click is a WAV file in the model; any other sound stays a reference that the caller reports.
    private HyperlinkSound? FindSound(string href)
    {
        if (!_content.TryGetFile(href, out BlobId id, out string path))
        {
            return null;
        }

        IBlobSource source = _document.Presentation.Blobs.Get(id);
        if (PowerSharp.Media.MediaSniffer.Detect(_content.ReadPrefix(id, HeadBytes)) is not { ContentType: "audio/wav" } || source.Length > Array.MaxLength)
        {
            return null;
        }

        byte[] data = new byte[source.Length];
        using Stream content = source.OpenRead();
        content.ReadExactly(data);
        return HyperlinkSound.FromWav(Path.GetFileName(path), data);
    }
}
