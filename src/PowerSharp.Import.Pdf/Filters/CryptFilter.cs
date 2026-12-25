// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The <c>Crypt</c> filter of a stream (ISO 32000-2 section 7.4.10, spec 31 FR-IMP-070): it is the first of the filters, and it names the crypt filter of
/// the document that replaces the default for this stream.
/// </summary>
/// <remarks>
/// The object decryptor asks here which crypt filter applies and decrypts the data, so the <see cref="FilterPipeline"/> passes over the filter. In a
/// document that is not encrypted nothing decrypts, and the filter does nothing. A <c>Crypt</c> filter in another place makes the stream unavailable (PS3105).
/// </remarks>
internal static class CryptFilter
{
    /// <summary>Tells whether a stream has the filter, and which crypt filter it names.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="resolve">Resolves an indirect value.</param>
    /// <param name="name">The <c>/Name</c> of its parameters; <see langword="null"/> without one, which means <c>Identity</c>.</param>
    /// <returns><see langword="true"/> when the first filter is <c>Crypt</c>.</returns>
    public static bool TryRead(PdfDictionary dictionary, Func<PdfObject?, PdfObject> resolve, out PdfName? name)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(resolve);
        name = null;
        PdfObject filter = resolve(dictionary.Get("Filter"u8));
        PdfObject first = filter.AsArray() is { } names ? resolve(names[0]) : filter;
        if (first.AsName() is not { } kind || !kind.Equals("Crypt"u8))
        {
            return false;
        }

        PdfObject parameters = resolve(dictionary.Get("DecodeParms"u8));
        PdfDictionary? own = (parameters.AsArray() is { } list ? resolve(list[0]) : parameters).AsDictionary();
        name = resolve(own?.Get("Name"u8)).AsName();
        return true;
    }
}
