// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>
/// Appends the document security store of level B-LT (spec 27 FR-PDF-465; ISO 32000-2 section 12.8.4.3): the certificates, OCSP responses and revocation lists that
/// validation needs, each as a stream, and a catalog that names them.
/// </summary>
internal static class DssIncrementalUpdate
{
    /// <summary>Appends the update.</summary>
    /// <param name="file">The signed file.</param>
    /// <param name="previous">The file up to here.</param>
    /// <param name="data">The validation data. A value that occurs twice is written once.</param>
    /// <param name="revisionId">16 bytes that identify the revision.</param>
    /// <returns>The file with the update.</returns>
    public static PdfRevision Append(Stream file, PdfRevision previous, IReadOnlyList<PdfValidationData> data, ReadOnlySpan<byte> revisionId)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var update = new IncrementalUpdate(file, previous);
        int[] certificates = WriteAll(update, data, static item => item.Certificates);
        int[] responses = WriteAll(update, data, static item => item.OcspResponses);
        int[] lists = WriteAll(update, data, static item => item.Crls);

        int store = update.Objects.AllocateObjectNumber();
        PdfValueWriter values = update.Objects.BeginObject(store);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("DSS"u8);
        WriteList(values, "Certs"u8, certificates);
        WriteList(values, "OCSPs"u8, responses);
        WriteList(values, "CRLs"u8, lists);
        values.EndDictionary();
        update.Objects.EndObject();

        PdfCatalogEntries catalog = previous.Catalog with { DocumentSecurityStore = store };
        CatalogWriter.Write(update.Objects, catalog);
        return update.Finish(revisionId) with { Catalog = catalog };
    }

    private static int[] WriteAll(IncrementalUpdate update, IReadOnlyList<PdfValidationData> data, Func<PdfValidationData, IReadOnlyList<byte[]>> select)
    {
        var numbers = new List<int>();
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (PdfValidationData item in data)
        {
            foreach (byte[] value in select(item))
            {
                if (written.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(value))))
                {
                    int number = update.Objects.AllocateObjectNumber();
                    _ = update.Streams.Write(number, value, PdfStreamFilter.Flate);
                    numbers.Add(number);
                }
            }
        }

        return [.. numbers];
    }

    private static void WriteList(PdfValueWriter values, ReadOnlySpan<byte> key, int[] numbers)
    {
        if (numbers.Length == 0)
        {
            return;
        }

        values.WriteName(key);
        values.BeginArray();
        foreach (int number in numbers)
        {
            values.WriteReference(number);
        }

        values.EndArray();
    }
}
