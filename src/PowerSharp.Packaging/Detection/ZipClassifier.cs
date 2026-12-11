// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// Classifies ZIP archives (spec 06 section 6.12, FR-PKG-401, FR-PKG-404, FR-PKG-405, FR-PKG-408, FR-PKG-410): OPC packages by the content
/// type of the main part, OpenDocument packages by their media type, Keynote packages by their index items, and every other archive as
/// <see cref="DetectedFormat.OtherZip"/>.
/// </summary>
/// <remarks>
/// <para>
/// The rules, in this order. <b>OpenDocument:</b> the physically first item is <c>mimetype</c> and its content is an OpenDocument media
/// type (<c>application/vnd.oasis.opendocument.presentation</c> is <see cref="DetectedFormat.Odp"/>, <c>...presentation-template</c>
/// is <see cref="DetectedFormat.Otp"/>, any other <c>application/vnd.oasis.opendocument.*</c> is <see cref="DetectedFormat.OtherOdf"/>);
/// an archive without a <c>mimetype</c> item (or one that cannot be read) is classified by the media type of the root
/// <c>manifest:file-entry</c> (<c>full-path="/"</c>) of <c>META-INF/manifest.xml</c> instead, with less confidence. <b>OPC:</b> the package
/// relationship of type <c>officeDocument</c> (Transitional <c>http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument</c>
/// or Strict <c>http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument</c>) in <c>/_rels/.rels</c> names the main part, and the
/// content type that <c>[Content_Types].xml</c> declares for it decides: the six PresentationML types are the presentation formats,
/// WordprocessingML and SpreadsheetML types are <see cref="DetectedFormat.Docx"/> and <see cref="DetectedFormat.Xlsx"/>, and any other type
/// is <see cref="DetectedFormat.OtherOoxml"/>. <b>Keynote:</b> an item named <c>Index.zip</c> or <c>Index/Document.iwa</c>.
/// </para>
/// <para>
/// With a seekable input the classifier reads the central directory through <see cref="ZipPackageReader"/> and opens only the items that
/// the rules need (<c>mimetype</c>, the manifest up to its root entry, <c>_rels/.rels</c>, <c>[Content_Types].xml</c>) through a private
/// operation scope. That scope has the limits of the caller's scope except that the items it decompresses are bounded by 1 MiB in total
/// (FR-PKG-401), at most 32,768 entries are accepted (the checks of the entries read 30 bytes of each local header, which keeps them
/// within the same 1 MiB), and nothing is reported to the caller's diagnostics: the reader of the format reports what it finds when the
/// file is opened. An archive whose directory cannot be used (damaged, cut off, too many entries or above a limit), or whose
/// relationships or content-types item cannot be read within the budget, is classified from the prefix like an input that cannot seek.
/// </para>
/// <para>
/// Without a directory (an input that cannot seek, a span, a damaged archive) the classifier reads the local file headers in the 64 KiB
/// prefix from the start of the input, as far as the sizes in the headers let it walk (at most 64 headers): a first item <c>mimetype</c>
/// classifies an OpenDocument package; the item <c>[Content_Types].xml</c> is decompressed from the prefix (also when its header has no
/// size because a data descriptor follows, since Deflate ends by itself) and its <c>Override</c> entries are read, up to the point where the
/// prefix cuts the document off, for the first main part content type that the table knows (FR-PKG-410); the names of the headers show a
/// Keynote package. Without the package relationships this is less sure than the directory path (<see cref="DetectionConfidence.High"/>
/// instead of <see cref="DetectionConfidence.Certain"/>), and it finds nothing when the content-types item is not among the headers that
/// the prefix holds.
/// </para>
/// <para>
/// The classifier never throws for the content of the input: a failure inside a structure is evidence and gives the next rule a turn.
/// Cancellation is the exception and passes through.
/// </para>
/// </remarks>
internal sealed partial class ZipClassifier : IContainerClassifier
{
    /// <summary>The most bytes of the items of an archive that detection decompresses (1 MiB, FR-PKG-401).</summary>
    internal const int MaxItemBytes = 1024 * 1024;

    /// <summary>The most entries of the central directory that detection accepts; the local header checks of that many entries read 960 KiB.</summary>
    internal const int MaxDetectionEntries = 32 * 1024;

    /// <summary>The Transitional relationship type of the main part of an OPC package (ECMA-376-2:2021 clause 9.3, ECMA-376-1:2016 clause 15.2.14).</summary>
    internal const string OfficeDocumentRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";

    /// <summary>The Strict relationship type of the main part of an OPC package (ISO/IEC 29500-1:2016).</summary>
    internal const string StrictOfficeDocumentRelationshipType = "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument";

    internal const string MimetypeItemName = "mimetype";
    internal const string ManifestItemName = "META-INF/manifest.xml";
    internal const string PackageRelationshipsItemName = "_rels/.rels";
    internal const string KeynoteArchiveName = "Index.zip";
    internal const string KeynoteDocumentName = "Index/Document.iwa";

    internal const string OdfMediaTypePrefix = "application/vnd.oasis.opendocument.";
    internal const string OdfPresentationMediaType = "application/vnd.oasis.opendocument.presentation";
    internal const string OdfPresentationTemplateMediaType = "application/vnd.oasis.opendocument.presentation-template";

    private const string ManifestNamespace = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private const int MaxMimeTypeBytes = 256;

    // The main part content types of OPC packages (spec 06 section 6.12). Content types compare without regard to case and parameters.
    private static readonly Dictionary<string, DetectedFormat> s_mainContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml"] = DetectedFormat.Pptx,
        ["application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml"] = DetectedFormat.Pptm,
        ["application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml"] = DetectedFormat.Ppsx,
        ["application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml"] = DetectedFormat.Ppsm,
        ["application/vnd.openxmlformats-officedocument.presentationml.template.main+xml"] = DetectedFormat.Potx,
        ["application/vnd.ms-powerpoint.template.macroEnabled.main+xml"] = DetectedFormat.Potm,
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"] = DetectedFormat.Docx,
        ["application/vnd.ms-word.document.macroEnabled.main+xml"] = DetectedFormat.Docx,
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml"] = DetectedFormat.Docx,
        ["application/vnd.ms-word.template.macroEnabledTemplate.main+xml"] = DetectedFormat.Docx,
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"] = DetectedFormat.Xlsx,
        ["application/vnd.ms-excel.sheet.macroEnabled.main+xml"] = DetectedFormat.Xlsx,
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml"] = DetectedFormat.Xlsx,
        ["application/vnd.ms-excel.template.macroEnabled.main+xml"] = DetectedFormat.Xlsx,
        ["application/vnd.ms-excel.sheet.binary.macroEnabled.main"] = DetectedFormat.Xlsx,
    };

    /// <inheritdoc />
    public ContainerKind Container => ContainerKind.Zip;

    /// <inheritdoc />
    public DetectionResult? Classify(DetectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Source is not null)
        {
            DetectionResult? byDirectory = ClassifyDirectory(context);
            if (byDirectory is not null)
            {
                return byDirectory;
            }
        }

        return ClassifyPrefix(context);
    }

    /// <summary>Gets the format that a main part content type stands for.</summary>
    /// <param name="contentType">The content type as the package declares it.</param>
    /// <returns>The format; <see cref="DetectedFormat.OtherOoxml"/> for a type that is not a main part type of PresentationML, WordprocessingML or SpreadsheetML.</returns>
    internal static DetectedFormat FormatOfMainContentType(string contentType)
    {
        return TryGetMainFormat(contentType, out DetectedFormat format) ? format : DetectedFormat.OtherOoxml;
    }

    private static bool TryGetMainFormat(string contentType, out DetectedFormat format)
    {
        format = DetectedFormat.OtherOoxml;
        return ContentType.TryParse(contentType, out ContentType parsed)
            && s_mainContentTypes.TryGetValue(parsed.Type + "/" + parsed.Subtype, out format);
    }

    // The format of an OpenDocument media type; null when the text is not an OpenDocument media type.
    private static DetectedFormat? FormatOfOdfMediaType(string mediaType)
    {
        string text = mediaType.Trim();
        if (text.Equals(OdfPresentationMediaType, StringComparison.OrdinalIgnoreCase))
        {
            return DetectedFormat.Odp;
        }

        if (text.Equals(OdfPresentationTemplateMediaType, StringComparison.OrdinalIgnoreCase))
        {
            return DetectedFormat.Otp;
        }

        return text.StartsWith(OdfMediaTypePrefix, StringComparison.OrdinalIgnoreCase) ? DetectedFormat.OtherOdf : null;
    }

    // The scope of the work that detection does on its own: the limits of the caller bounded as FR-PKG-401 says, no diagnostics, the
    // caller's cancellation.
    private static OperationScope CreateScope(DetectionContext context)
    {
        ResourceLimits caller = context.Scope?.Limits ?? new ResourceLimits();
        ResourceLimits limits = caller with
        {
            MaxInputBytes = long.MaxValue,
            MaxPackageEntries = Math.Min(caller.MaxPackageEntries, MaxDetectionEntries),
            MaxEntryUncompressedBytes = Math.Min(caller.MaxEntryUncompressedBytes, MaxItemBytes),
            MaxTotalUncompressedBytes = Math.Min(caller.MaxTotalUncompressedBytes, MaxItemBytes),
            MaxXmlPartBytes = Math.Min(caller.MaxXmlPartBytes, MaxItemBytes),
        };
        return new OperationScope(limits, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: context.Scope?.Cancellation ?? CancellationToken.None);
    }

    // What a damaged or hostile structure raises inside a reader. Cancellation and exhaustion of memory are not part of it.
    private static bool IsStructureFailure(Exception exception)
    {
        return exception is not (OperationCanceledException or OutOfMemoryException);
    }

    private static string Describe(Exception exception)
    {
        return exception is InvalidDataException or PowerSharpException or XmlException ? exception.Message : exception.GetType().Name;
    }

    // The text of an item as the media type of a mimetype item: ASCII, white space around it removed.
    private static string DecodeMimeType(ReadOnlySpan<byte> bytes)
    {
        return Encoding.ASCII.GetString(bytes).Trim();
    }

    // ------------------------------------------------------------------ the central directory

    private static DetectionResult? ClassifyDirectory(DetectionContext context)
    {
        Stream source = context.Source!;
        OffsetReadStream? offsetView = null;
        try
        {
            Stream view = source;
            if (context.Origin != 0)
            {
                offsetView = new OffsetReadStream(source, context.Origin);
                view = offsetView;
            }

            using OperationScope scope = CreateScope(context);
            ZipPackageReader archive;
            try
            {
                archive = ZipPackageReader.Open(view, scope);
            }
            catch (Exception exception) when (IsStructureFailure(exception))
            {
                context.AddEvidence("the ZIP central directory could not be used (" + Describe(exception) + ")");
                return null;
            }

            using (archive)
            {
                return ClassifyEntries(context, scope, archive);
            }
        }
        finally
        {
            offsetView?.Dispose();
        }
    }

    // The classification from a directory that was read; null when what the rules need could not be read (a damaged or oversized relationships
    // or content-types item), so that the local headers in the prefix get their turn.
    private static DetectionResult? ClassifyEntries(DetectionContext context, OperationScope scope, ZipPackageReader archive)
    {
        IReadOnlyList<ZipPackageEntry> entries = archive.Entries;
        context.AddEvidence(string.Create(CultureInfo.InvariantCulture, $"read the ZIP central directory: {entries.Count} entries"));
        if (entries.Count == 0)
        {
            context.AddEvidence("the archive is empty");
            return context.Result(DetectedFormat.OtherZip, ContainerKind.Zip, DetectionConfidence.High);
        }

        // FR-PKG-405: the mimetype item decides; without one the manifest does.
        bool mimetypeDecided = false;
        ZipPackageEntry first = FindFirstByOffset(entries);
        if (first.Name == MimetypeItemName && first.IsReadable)
        {
            string? mediaType = TryReadMimeType(context, archive, first);
            if (!string.IsNullOrEmpty(mediaType))
            {
                mimetypeDecided = true;
                context.AddEvidence("the first item is 'mimetype' with the media type " + mediaType);
                if (FormatOfOdfMediaType(mediaType) is { } odf)
                {
                    return context.Result(odf, ContainerKind.Zip, DetectionConfidence.Certain);
                }

                context.AddEvidence("that media type is not an OpenDocument media type");
            }
        }

        if (!mimetypeDecided && archive.TryGetEntry(ManifestItemName, out ZipPackageEntry? manifest))
        {
            DetectionResult? byManifest = ClassifyByManifest(context, archive, manifest);
            if (byManifest is not null)
            {
                return byManifest;
            }
        }

        DetectionResult? opc = ClassifyOpc(context, scope, archive, entries, out bool unreadable);
        if (opc is not null)
        {
            return opc;
        }

        foreach (ZipPackageEntry entry in entries)
        {
            if (!entry.IsFolder && (entry.Name == KeynoteArchiveName || entry.Name == KeynoteDocumentName))
            {
                context.AddEvidence("the item '" + entry.Name + "' is the index of a Keynote package");
                return context.Result(DetectedFormat.Keynote, ContainerKind.Zip, DetectionConfidence.High);
            }
        }

        if (unreadable)
        {
            return null;
        }

        context.AddEvidence("no 'mimetype' item with an OpenDocument media type, no officeDocument main part and no Keynote index item");
        return context.Result(DetectedFormat.OtherZip, ContainerKind.Zip, DetectionConfidence.High);
    }

    // The item that starts first in the archive: the one at the lowest local header offset (the central directory may list it elsewhere).
    private static ZipPackageEntry FindFirstByOffset(IReadOnlyList<ZipPackageEntry> entries)
    {
        ZipPackageEntry first = entries[0];
        for (int i = 1; i < entries.Count; i++)
        {
            if (entries[i].LocalHeaderOffset < first.LocalHeaderOffset)
            {
                first = entries[i];
            }
        }

        return first;
    }

    private static string? TryReadMimeType(DetectionContext context, ZipPackageReader archive, ZipPackageEntry entry)
    {
        try
        {
            using Stream stream = archive.OpenEntry(entry);
            byte[] buffer = new byte[MaxMimeTypeBytes + 1];
            int length = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            if (length > MaxMimeTypeBytes)
            {
                context.AddEvidence("the 'mimetype' item is longer than a media type");
                return null;
            }

            return DecodeMimeType(buffer.AsSpan(0, length));
        }
        catch (Exception exception) when (IsStructureFailure(exception))
        {
            context.AddEvidence("the 'mimetype' item could not be read (" + Describe(exception) + ")");
            return null;
        }
    }

    private static DetectionResult? ClassifyByManifest(DetectionContext context, ZipPackageReader archive, ZipPackageEntry manifest)
    {
        string? mediaType;
        try
        {
            var options = new SafeXmlReaderOptions(XmlDtdPolicy.Ignore) { ReportNonUtfEncoding = false };
            using XmlReader reader = archive.CreateXmlReader(manifest, options, ManifestItemName);
            mediaType = ReadRootMediaType(reader);
        }
        catch (Exception exception) when (IsStructureFailure(exception))
        {
            context.AddEvidence("the manifest could not be read (" + Describe(exception) + ")");
            return null;
        }

        if (mediaType is null)
        {
            context.AddEvidence("the manifest has no root file entry with a media type");
            return null;
        }

        context.AddEvidence("the root file entry of the manifest has the media type " + mediaType);
        if (FormatOfOdfMediaType(mediaType) is { } format)
        {
            return context.Result(format, ContainerKind.Zip, DetectionConfidence.High);
        }

        context.AddEvidence("that media type is not an OpenDocument media type");
        return null;
    }

    // The media-type of the first manifest:file-entry whose full-path is "/", looking at the children of the root only and stopping there.
    private static string? ReadRootMediaType(XmlReader reader)
    {
        if (reader.MoveToContent() != XmlNodeType.Element
            || reader.LocalName != "manifest"
            || reader.NamespaceURI != ManifestNamespace
            || reader.IsEmptyElement)
        {
            return null;
        }

        int rootDepth = reader.Depth;
        reader.Read();
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == rootDepth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.Depth == rootDepth + 1
                && reader.LocalName == "file-entry"
                && reader.NamespaceURI == ManifestNamespace
                && reader.GetAttribute("full-path", ManifestNamespace) == "/")
            {
                string? mediaType = reader.GetAttribute("media-type", ManifestNamespace);
                return string.IsNullOrWhiteSpace(mediaType) ? null : mediaType;
            }

            reader.Skip();
        }

        return null;
    }

    // FR-PKG-404: the officeDocument package relationship names the main part, and its content type decides.
    private static DetectionResult? ClassifyOpc(
        DetectionContext context,
        OperationScope scope,
        ZipPackageReader archive,
        IReadOnlyList<ZipPackageEntry> entries,
        out bool unreadable)
    {
        unreadable = false;
        ZipPackageEntry? contentTypes = null;
        ZipPackageEntry? relationships = null;
        foreach (ZipPackageEntry entry in entries)
        {
            if (!entry.IsReadable)
            {
                continue;
            }

            if (contentTypes is null && ZipPartMapper.IsContentTypesItem(entry.Name))
            {
                contentTypes = entry;
            }
            else if (relationships is null && entry.Name.Equals(PackageRelationshipsItemName, StringComparison.OrdinalIgnoreCase))
            {
                relationships = entry;
            }
        }

        if (contentTypes is null || relationships is null)
        {
            if (contentTypes is not null)
            {
                context.AddEvidence("the archive has '[Content_Types].xml' but no readable '_rels/.rels' item");
            }

            return null;
        }

        context.AddEvidence("the archive has '[Content_Types].xml' and '_rels/.rels'");
        PartName? main = FindMainPart(context, scope, archive, relationships, out unreadable);
        if (main is not { } target)
        {
            return null;
        }

        string? declared;
        try
        {
            ContentTypesReadResult types = ContentTypesReader.Read(() => archive.OpenEntry(contentTypes), [target], null, allowRecovery: true, scope);
            if (types.State != ContentTypesStreamState.Read)
            {
                context.AddEvidence("'[Content_Types].xml' could not be read as a content-types document");
                unreadable = true;
                return null;
            }

            declared = types.InferredCount == 0 ? types.Map.GetContentType(target) : null;
        }
        catch (Exception exception) when (IsStructureFailure(exception))
        {
            context.AddEvidence("'[Content_Types].xml' could not be read (" + Describe(exception) + ")");
            unreadable = true;
            return null;
        }

        if (declared is null)
        {
            context.AddEvidence("the main part " + target.Value + " has no content type in '[Content_Types].xml'");
            return context.Result(DetectedFormat.OtherOoxml, ContainerKind.Zip, DetectionConfidence.High);
        }

        DetectedFormat format = FormatOfMainContentType(declared);
        context.AddEvidence("the main part " + target.Value + " has the content type " + declared);
        return context.Result(format, ContainerKind.Zip, DetectionConfidence.Certain, mainPartContentType: declared);
    }

    // The target of the first internal package relationship of the officeDocument type, Transitional or Strict.
    private static PartName? FindMainPart(DetectionContext context, OperationScope scope, ZipPackageReader archive, ZipPackageEntry relationships, out bool unreadable)
    {
        unreadable = false;
        RelationshipCollection collection;
        try
        {
            using Stream stream = archive.OpenEntry(relationships);
            collection = RelationshipsReader.Read(stream, PartName.PackageRelationships, scope);
        }
        catch (Exception exception) when (IsStructureFailure(exception))
        {
            context.AddEvidence("'_rels/.rels' could not be read (" + Describe(exception) + ")");
            unreadable = true;
            return null;
        }

        foreach (Relationship relationship in collection)
        {
            if (relationship.TargetMode == TargetMode.Internal
                && relationship.ResolvedTarget is { } target
                && (relationship.Type == OfficeDocumentRelationshipType || relationship.Type == StrictOfficeDocumentRelationshipType))
            {
                string kind = relationship.Type == OfficeDocumentRelationshipType ? "Transitional" : "Strict";
                context.AddEvidence("the package relationship of the " + kind + " officeDocument type targets " + target.Value);
                return target;
            }
        }

        context.AddEvidence("the package relationships have no internal relationship of the officeDocument type");
        return null;
    }
}
