// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Attachments;

/// <summary>
/// Writes embedded files with their file specifications and lists them in <c>/EmbeddedFiles</c> and in the <c>/AF</c> of the catalog and of
/// pages (spec 27 FR-PDF-286, FR-PDF-296, FR-PDF-442, section 6.14; ISO 19005-3 section 6.8; ISO 32000-2 sections 7.11 and 14.13).
/// </summary>
/// <remarks>
/// <see cref="Add"/> numbers a file specification, so that a page can list it before the file is written. Files with the same bytes and the
/// same media type share one stream; payloads that are the same in everything share the file specification.
/// </remarks>
/// <param name="objects">The object layer.</param>
/// <param name="modified">The date of a payload that has none (<c>/ModDate</c>).</param>
/// <param name="dateForm">The spelling of dates in the version of the file.</param>
internal sealed class AssociatedFileWriter(PdfObjectWriter objects, DateTimeOffset modified, PdfDateForm dateForm)
{
    private readonly List<Entry> _entries = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<int, List<int>> _pages = [];

    /// <summary>Gets the number of file specifications.</summary>
    public int Count => _entries.Count;

    /// <summary>Tells whether a PDF/A level allows embedded files of every kind (FR-PDF-296).</summary>
    /// <param name="part">The part, or 0 for a file that is not PDF/A.</param>
    /// <param name="conformance">The level as in XMP.</param>
    /// <returns><see langword="false"/> for PDF/A-1, PDF/A-2 and PDF/A-4 without f.</returns>
    public static bool IsAllowed(int part, string? conformance)
    {
        return part is 0 or 3 || (part == 4 && conformance == "F");
    }

    /// <summary>Adds a file.</summary>
    /// <param name="payload">The file.</param>
    /// <param name="pages">The indexes of the pages that show it; none for a file of the document as a whole.</param>
    /// <returns>The object number of its file specification.</returns>
    public int Add(AssociatedFilePayload payload, params ReadOnlySpan<int> pages)
    {
        ArgumentNullException.ThrowIfNull(payload);
        string digest = Convert.ToHexString(SHA256.HashData(payload.Data.Span));
        Entry? entry = _entries.Find(other => other.Digest == digest && other.Payload.FileName == payload.FileName && other.Payload.MediaType == payload.MediaType
            && other.Payload.Relationship == payload.Relationship && other.Payload.ReservedRelationship == payload.ReservedRelationship && other.Payload.Description == payload.Description && other.Payload.Modified == payload.Modified);
        if (entry is null)
        {
            string wanted = payload.FileName ?? "object-" + (_entries.Count + 1).ToString(CultureInfo.InvariantCulture) + payload.Extension;
            entry = new Entry(payload, digest, GetFreeName(wanted), objects.AllocateObjectNumber());
            _entries.Add(entry);
        }

        foreach (int page in pages)
        {
            if (!_pages.TryGetValue(page, out List<int>? files))
            {
                _pages.Add(page, files = []);
            }

            if (!files.Contains(entry.Number))
            {
                files.Add(entry.Number);
            }
        }

        return entry.Number;
    }

    /// <summary>Gets the file specifications for the <c>/AF</c> of a page.</summary>
    /// <param name="page">The index of the page.</param>
    /// <returns>The object numbers.</returns>
    public int[] GetPageFiles(int page)
    {
        return _pages.TryGetValue(page, out List<int>? files) ? [.. files] : [];
    }

    /// <summary>Gets the file specifications for the <c>/AF</c> of the catalog: the associated ones, in the order in which they were added.</summary>
    /// <returns>The object numbers.</returns>
    public int[] GetFiles()
    {
        return [.. _entries.Where(static entry => entry.Payload.IsAssociated).Select(static entry => entry.Number)];
    }

    /// <summary>Writes the files, their specifications and the name tree.</summary>
    /// <param name="streams">The stream writer.</param>
    /// <param name="packer">The packer of the document.</param>
    /// <returns>The object number of the root of the name tree for <c>/EmbeddedFiles</c>, or 0 without files.</returns>
    public int Write(PdfStreamWriter streams, ObjectStreamPacker packer)
    {
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(packer);
        if (_entries.Count == 0)
        {
            return 0;
        }

        var written = new Dictionary<(string, string, DateTimeOffset), int>();
        var names = new List<KeyValuePair<string, int>>(_entries.Count);
        foreach (Entry entry in _entries)
        {
            AssociatedFilePayload payload = entry.Payload;
            DateTimeOffset date = payload.Modified ?? modified;
            if (!written.TryGetValue((entry.Digest, payload.MediaType, date), out int stream))
            {
                stream = objects.AllocateObjectNumber();
                written.Add((entry.Digest, payload.MediaType, date), stream);
                _ = streams.Write(stream, payload.Data.Span, payload.ReservedRelationship is null ? PdfStreamFilter.Flate : PdfStreamFilter.None, (payload, date, dateForm), WriteStreamEntries);
            }

            WriteSpecification(packer.BeginObject(entry.Number), entry, stream, dateForm == PdfDateForm.Pdf2);
            packer.EndObject();
            names.Add(new KeyValuePair<string, int>(entry.Name, entry.Number));
        }

        return NumberTreeWriter.WriteNameTree(objects, names, static (values, number) => values.WriteReference(number));
    }

    private static void WriteSpecification(PdfValueWriter values, Entry entry, int stream, bool needsDescription)
    {
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Filespec"u8);
        values.WriteName("F"u8);
        values.WriteTextString(entry.Name);
        values.WriteName("UF"u8);
        values.WriteTextString(entry.Name);

        // ISO 14289-2 section 8.14.1 asks for a description of every embedded file; its name is the least there is.
        string? description = string.IsNullOrEmpty(entry.Payload.Description) && needsDescription ? entry.Name : entry.Payload.Description;
        if (!string.IsNullOrEmpty(description))
        {
            values.WriteName("Desc"u8);
            values.WriteTextString(description);
        }

        values.WriteName("AFRelationship"u8);
        values.WriteName(entry.Payload.ReservedRelationship ?? entry.Payload.Relationship.ToString());
        values.WriteName("EF"u8);
        values.BeginDictionary();
        values.WriteName("F"u8);
        values.WriteReference(stream);
        values.WriteName("UF"u8);
        values.WriteReference(stream);
        values.EndDictionary();
        values.EndDictionary();
    }

    // ISO 32000-1 Tables 45 and 46: the checksum is the MD5 of the bytes before compression, which the format asks for; it protects nothing.
    private static void WriteStreamEntries(PdfValueWriter values, (AssociatedFilePayload Payload, DateTimeOffset Date, PdfDateForm Form) file)
    {
        values.WriteName("Type"u8);
        values.WriteName("EmbeddedFile"u8);
        values.WriteName("Subtype"u8);
        values.WriteName(file.Payload.MediaType);
        values.WriteName("Params"u8);
        values.BeginDictionary();
        values.WriteName("Size"u8);
        values.WriteInteger(file.Payload.Data.Length);
        if (file.Payload.ReservedRelationship is null)
        {
            values.WriteName("CheckSum"u8);
            Span<byte> checksum = stackalloc byte[MD5.HashSizeInBytes];
#pragma warning disable CA5351 // The PDF format defines the checksum as MD5.
            _ = MD5.HashData(file.Payload.Data.Span, checksum);
#pragma warning restore CA5351
            values.WriteHexString(checksum);
        }

        values.WriteName("ModDate"u8);
        values.WriteDate(file.Date, file.Form);
        values.EndDictionary();
    }

    // Gives the second file of a name the suffix -2 before its extension, the third one -3, and so on.
    private string GetFreeName(string wanted)
    {
        string name = wanted;
        int dot = wanted.LastIndexOf('.');
        dot = dot <= 0 ? wanted.Length : dot;
        for (int number = 2; !_names.Add(name); number++)
        {
            name = wanted.Insert(dot, "-" + number.ToString(CultureInfo.InvariantCulture));
        }

        return name;
    }

    private sealed record Entry(AssociatedFilePayload Payload, string Digest, string Name, int Number);
}
