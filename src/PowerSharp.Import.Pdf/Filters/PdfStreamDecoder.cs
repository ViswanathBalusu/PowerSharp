// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>Decodes the streams of a document: fetches external data, decrypts, and applies the filters. Everything that reads page content, images, profiles or functions uses it.</summary>
internal sealed class PdfStreamDecoder
{
    private readonly PdfObjectStore _store;
    private readonly ExternalStreams _external;

    /// <summary>Initializes a decoder.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="external">The reader of external streams, or <see langword="null"/> when there is no resolver.</param>
    public PdfStreamDecoder(PdfObjectStore store, ExternalStreams? external = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _external = external ?? new ExternalStreams(store);
        Pipeline = new FilterPipeline(store.Guard, store.Limits, store.Resolve, stream => Decode(stream).Data);
    }

    /// <summary>Gets the filters.</summary>
    public FilterPipeline Pipeline { get; }

    /// <summary>Decodes a stream completely.</summary>
    /// <param name="stream">The stream.</param>
    /// <returns>The data; empty when it is not available.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The import decodes more than <see cref="PdfImportLimits.MaxTotalDecodedBytes"/>.</exception>
    public PdfDecodedData Decode(PdfStream stream)
    {
        return Open(stream, out PdfDictionary dictionary, out ReadOnlyMemory<byte> data) ? Pipeline.Decode(dictionary, data) : Unavailable();
    }

    /// <summary>Decodes an image stream up to its image filter (see <see cref="FilterPipeline.DecodeImageData"/>).</summary>
    /// <param name="stream">The stream.</param>
    /// <returns>The input of the image filter, or the decoded data when the last filter is not one.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The import decodes more than <see cref="PdfImportLimits.MaxTotalDecodedBytes"/>.</exception>
    public PdfDecodedData DecodeImageData(PdfStream stream)
    {
        return Open(stream, out PdfDictionary dictionary, out ReadOnlyMemory<byte> data) ? Pipeline.DecodeImageData(dictionary, data) : Unavailable();
    }

    private static PdfDecodedData Unavailable()
    {
        return new PdfDecodedData(default, PdfDecodeStatus.Unavailable);
    }

    private bool Open(PdfStream stream, out PdfDictionary dictionary, out ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(stream);
        dictionary = stream.Dictionary;
        if (!_external.IsExternal(dictionary))
        {
            data = _store.GetEncodedData(stream);
            return true;
        }

        if (!_external.TryRead(dictionary, out data))
        {
            return false;
        }

        dictionary = _external.Effective(dictionary);
        return true;
    }
}
