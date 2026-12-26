// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// An OpenDocument file that is embedded in a presentation, such as a spreadsheet: the reader keeps it as a package of its own (FR-ODP-255), and a save as ODF writes the files of that
/// package as a document in the document again.
/// </summary>
/// <param name="MediaType">The media type of the document.</param>
/// <param name="Files">The files with their paths in the document, and its folders that have a media type.</param>
internal sealed record OdfEmbeddedDocument(string MediaType, IReadOnlyList<OdfObjectFile> Files)
{
    private const string MediaTypePrefix = "application/vnd.oasis.opendocument.";
    private const string MetaInfPrefix = "META-INF/";

    /// <summary>Reads the package.</summary>
    /// <param name="package">The bytes of the object.</param>
    /// <param name="mediaType">The media type that the object has.</param>
    /// <param name="scope">The operation scope: the limits, the diagnostics and the cancellation.</param>
    /// <param name="document">The document, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the object is no OpenDocument file, is damaged, or is encrypted: another document cannot hold it as a part then.</returns>
    /// <exception cref="ResourceLimitExceededException">The package exceeds a limit.</exception>
    public static bool TryRead(IBlobSource package, string? mediaType, OperationScope scope, [NotNullWhen(true)] out OdfEmbeddedDocument? document)
    {
        document = null;
        if (mediaType?.StartsWith(MediaTypePrefix, StringComparison.OrdinalIgnoreCase) != true)
        {
            return false;
        }

        try
        {
            document = Read(package, mediaType, scope);
        }
        catch (CorruptDocumentException)
        {
            return false;
        }

        return document is not null;
    }

    private static OdfEmbeddedDocument? Read(IBlobSource package, string mediaType, OperationScope scope)
    {
        using Stream stream = package.OpenRead();
        using var zip = ZipPackageReader.Open(stream, scope);
        OdfManifest manifest = ManifestReader.Read(zip, scope, mediaType);
        if (manifest.IsEncrypted || !zip.TryGetEntry("content.xml", out _))
        {
            return null;
        }

        var files = new List<OdfObjectFile>();
        foreach (ManifestEntry entry in manifest.Entries)
        {
            // The kind of a document inside this one is in the entry of its folder.
            if (entry.IsDirectory && entry.MediaType.Length > 0 && OdfPackageWriter.FindPathError(entry.FullPath, directory: true) is null)
            {
                files.Add(new OdfObjectFile(entry.FullPath, entry.MediaType, null));
            }
        }

        foreach (ZipPackageEntry entry in zip.Entries)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (entry.IsFolder || !entry.IsReadable || entry.Name == OdfFormatDetection.MimetypeEntryName || entry.Name.StartsWith(MetaInfPrefix, StringComparison.Ordinal)
                || OdfPackageWriter.FindPathError(entry.Name, directory: false) is not null)
            {
                continue;
            }

            using var content = new MemoryStream();
            using (Stream source = zip.OpenEntry(entry))
            {
                source.CopyTo(content);
            }

            string type = manifest.TryGetEntry(entry.Name, out ManifestEntry? listed) ? listed.MediaType : string.Empty;
            files.Add(new OdfObjectFile(entry.Name, type, new OdfMediaWriter.BytesSource(content.ToArray())));
        }

        return new OdfEmbeddedDocument(mediaType, files);
    }
}
