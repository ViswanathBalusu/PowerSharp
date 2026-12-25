// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// Reads streams whose data is in another file (ISO 32000-2 table 5: <c>/F</c>, <c>/FFilter</c>, <c>/FDecodeParms</c>; spec 31 FR-IMP-072, FR-IMP-400).
/// </summary>
/// <remarks>
/// The data comes only through the resolution service, which applies the policy, the limits and the resolver of the caller. Nothing here opens a file or a
/// connection. Without a service, and when the service does not resolve the target, the stream is empty and PS3105 is reported.
/// </remarks>
internal sealed class ExternalStreams
{
    private readonly PdfObjectStore _store;
    private readonly ResourceResolutionService? _service;
    private readonly BlobStore? _blobs;

    /// <summary>Initializes a reader.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="service">The resolution service of the import, or <see langword="null"/> when the caller gave no resolver.</param>
    /// <param name="blobs">The blob store of the service; required with a service.</param>
    public ExternalStreams(PdfObjectStore store, ResourceResolutionService? service = null, BlobStore? blobs = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (service is not null)
        {
            ArgumentNullException.ThrowIfNull(blobs);
        }

        _store = store;
        _service = service;
        _blobs = blobs;
    }

    /// <summary>Tells whether the data of a stream is in another file.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <returns><see langword="true"/> when <c>/F</c> is a file specification. A name is not one: some files write the abbreviated filter key of inline images.</returns>
    public bool IsExternal(PdfDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        return dictionary.Get("F"u8) is { } value && _store.Resolve(value) is PdfString or PdfDictionary;
    }

    /// <summary>Gets the data of an external stream.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="data">The data as the other file holds it.</param>
    /// <returns><see langword="false"/> when it is not available, which was reported.</returns>
    public bool TryRead(PdfDictionary dictionary, out ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        data = default;
        if (_service is not null && Target(_store.Resolve(dictionary.Get("F"u8))) is { Length: > 0 } target)
        {
            // The import is synchronous, like the other callers of the service that read documents.
            var reference = new ResourceReference(ResourceKind.Other, ResourcePurpose.Import, target);
            ResourceOutcome outcome = _service.ResolveAsync(reference).AsTask().GetAwaiter().GetResult();
            if (outcome.IsResolved && outcome.Blob is { } blob)
            {
                // The service has checked the length against the limit of the resources.
                using Stream content = _blobs!.Get(blob).OpenRead();
                byte[] bytes = new byte[content.Length];
                content.ReadExactly(bytes);
                data = bytes;
                return true;
            }
        }

        _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfFilterUnsupported, [new KeyValuePair<string, string>("filter", "external file")]);
        return false;
    }

    /// <summary>Makes the dictionary that the data of an external stream is decoded with: <c>/FFilter</c> and <c>/FDecodeParms</c> take the place of <c>/Filter</c> and <c>/DecodeParms</c>.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <returns>The dictionary.</returns>
    public PdfDictionary Effective(PdfDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        List<KeyValuePair<PdfName, PdfObject>> entries = [];
        for (int i = 0; i < dictionary.Count; i++)
        {
            PdfName key = dictionary.Keys[i];
            if (key.Equals("F"u8) || key.Equals("Filter"u8) || key.Equals("DecodeParms"u8))
            {
                continue;
            }

            key = key.Equals("FFilter"u8) ? _store.Names.InternDecoded("Filter"u8)
                : key.Equals("FDecodeParms"u8) ? _store.Names.InternDecoded("DecodeParms"u8)
                : key;
            entries.Add(new KeyValuePair<PdfName, PdfObject>(key, dictionary.Values[i]));
        }

        return new PdfDictionary(entries.ToArray());
    }

    // Section 7.11.2 and 7.11.5: a string, or a dictionary whose /UF comes before /F.
    private string? Target(PdfObject specification)
    {
        PdfString? text = specification is PdfDictionary dictionary
            ? _store.Resolve(dictionary.Get("UF"u8)).AsString() ?? _store.Resolve(dictionary.Get("F"u8)).AsString()
            : specification.AsString();
        return text is null ? null : PdfTextString.Decode(text).Text;
    }
}
