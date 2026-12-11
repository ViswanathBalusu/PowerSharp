// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Opc;

/// <summary>What the content-types stream of a package turned out to be.</summary>
internal enum ContentTypesStreamState
{
    /// <summary>The stream was read; its entries are the map.</summary>
    Read,

    /// <summary>The package has no usable <c>[Content_Types].xml</c> item (FR-PKG-136).</summary>
    Missing,

    /// <summary>The stream is not well-formed XML or is not a content-types document (SR-PKG-001, FR-PKG-136); none of it was used.</summary>
    Unreadable,
}

/// <summary>
/// The outcome of reading the content types of a package.
/// </summary>
/// <param name="Map">The content types: the entries of the stream and an override for each part whose type was inferred.</param>
/// <param name="State">What the stream was. For <see cref="ContentTypesStreamState.Missing"/> and <see cref="ContentTypesStreamState.Unreadable"/> every content type in the map was inferred.</param>
/// <param name="InferredCount">The number of parts that had no content type and got an inferred one (PS0623 each).</param>
/// <param name="SignatureMismatchCount">The number of parts whose declared content type contradicts their signature (PS0681 each); the declared types are kept.</param>
internal sealed record ContentTypesReadResult(ContentTypeMap Map, ContentTypesStreamState State, int InferredCount, int SignatureMismatchCount = 0);

/// <summary>
/// Reads the first bytes of a part for the media sniffer.
/// </summary>
/// <param name="part">The part.</param>
/// <param name="buffer">The buffer to fill; its length is <see cref="MediaSniffer.MaxBytes"/>.</param>
/// <returns>The number of bytes written to <paramref name="buffer"/>; 0 when the part cannot be read.</returns>
internal delegate int PartHeaderReader(PartName part, Span<byte> buffer);

/// <summary>
/// Reads the content-types stream <c>[Content_Types].xml</c> into a <see cref="ContentTypeMap"/> and gives every part a content type
/// (ECMA-376-2:2021 clause 10.1.2.2; FR-PKG-130 to FR-PKG-136, FR-PKG-139, SR-PKG-001; spec 06 section 6.5).
/// </summary>
/// <remarks>
/// <para>
/// The stream is read with the safe XML reader. Its root is <c>Types</c> in the content-types namespace; its children <c>Default</c>
/// (<c>Extension</c>, <c>ContentType</c>) and <c>Override</c> (<c>PartName</c>, <c>ContentType</c>) in that namespace are the entries, in
/// document order; other children and other content are skipped. The rules for the entries:
/// </para>
/// <list type="bullet">
/// <item><description>An entry without one of its attributes, with an extension or a part name that is not valid, or with a content type that is not a media type (<see cref="ContentType.TryParse"/>) is ignored. The part it would have covered has no content type and gets an inferred one.</description></item>
/// <item><description>A <c>Default</c> extension is normalized: a leading dot is removed and uppercase letters become lowercase (PS0627, FR-PKG-139). A repeated <c>Default</c> extension or <c>Override</c> part name keeps the first entry (PS0624, FR-PKG-133).</description></item>
/// <item><description>An <c>Override</c> of a part that the package does not have is dropped (PS0625, FR-PKG-134); an override of a name that is no part name at all is dropped the same way.</description></item>
/// <item><description>Content types are kept as read, whatever the case of their names (FR-PKG-135).</description></item>
/// </list>
/// <para>
/// A part that has neither an override nor a default gets a content type from <see cref="ContentTypeSniffing.Infer"/> (the media sniffer, then the
/// table of spec 06 section 6.5, else <c>application/octet-stream</c>), recorded as an override of the part, with PS0623 (FR-PKG-132). A stream that
/// is missing or unreadable is PS0626: an error with a <see cref="CorruptDocumentException"/> when recovery is not allowed, a warning when it is, and
/// then no entry of the stream is used and every part gets an inferred type (FR-PKG-136). Since the table ends in <c>application/octet-stream</c>,
/// the inference never fails, so with recovery allowed the package always opens.
/// </para>
/// <para>
/// Memory is linear in the size of the stream, which <c>MaxXmlPartBytes</c> bounds; the entries of overrides that name no part are not kept.
/// </para>
/// </remarks>
internal static class ContentTypesReader
{
    /// <summary>The namespace of the content-types stream (SR-PKG-001).</summary>
    public const string Namespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string StreamName = ZipPartMapper.ContentTypesItemName;

    // A longer extension names no part that a package can hold in practice; it keeps the probe name below short.
    private const int MaxExtensionLength = 256;

    private static readonly SafeXmlReaderOptions s_xmlOptions = new();

    /// <summary>
    /// Reads the content types of a ZIP package: the first <c>[Content_Types].xml</c> item of the mapped items is the stream, and the mapped parts are
    /// the parts that exist.
    /// </summary>
    /// <param name="zip">The reader of the archive.</param>
    /// <param name="mappings">The verdicts of <see cref="ZipPartMapper.Map"/> for the entries of <paramref name="zip"/>, in directory order.</param>
    /// <param name="allowRecovery">Whether a missing or unreadable stream is recovered by inference (FR-PKG-136).</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="checkSignatures">Whether parts with a declared media type are read now to check their signature (PS0681); a package that opens lazily passes <see langword="false"/> and checks on first read.</param>
    /// <returns>The map and what the stream was.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zip"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="mappings"/> does not belong to the entries of <paramref name="zip"/>.</exception>
    /// <exception cref="CorruptDocumentException">The stream is missing or unreadable and <paramref name="allowRecovery"/> is <see langword="false"/> (PS0626).</exception>
    public static ContentTypesReadResult Read(ZipReader zip, ImmutableArray<ZipItemMapping> mappings, bool allowRecovery, OperationScope scope, bool checkSignatures = true)
    {
        ArgumentNullException.ThrowIfNull(zip);
        ArgumentNullException.ThrowIfNull(scope);
        ImmutableArray<ZipEntryInfo> entries = zip.Directory.Entries;
        if (mappings.IsDefault || mappings.Length != entries.Length)
        {
            throw new ArgumentException("The mappings do not belong to the entries of the archive.", nameof(mappings));
        }

        ZipEntryInfo? stream = null;
        var parts = new List<PartName>();
        var readable = new Dictionary<PartName, ZipEntryInfo>();
        for (int i = 0; i < entries.Length; i++)
        {
            ZipItemMapping mapping = mappings[i];
            if (mapping.Kind == ZipItemKind.ContentTypes && zip.Validity.Entries[i].IsReadable)
            {
                stream = entries[i];
            }
            else if (mapping.Kind == ZipItemKind.Part)
            {
                parts.Add(mapping.Name);
                if (zip.Validity.Entries[i].IsReadable)
                {
                    readable[mapping.Name] = entries[i];
                }
            }
        }

        Func<Stream>? open = stream is { } item ? () => zip.OpenEntry(item) : null;
        return Read(open, parts, (PartName part, Span<byte> buffer) => ReadHeader(zip, readable, part, buffer), allowRecovery, scope, checkSignatures);
    }

    /// <summary>Reads the content types of a package whose stream and parts are given.</summary>
    /// <param name="openStream">Opens the content-types stream (it may be called twice, for the recovery of forbidden characters; the reader disposes what it gets), or <see langword="null"/> when the package has none.</param>
    /// <param name="parts">The names of the parts of the package, without duplicates, in package order.</param>
    /// <param name="readHeader">Reads the first bytes of a part for the media sniffer, or <see langword="null"/> to infer from the extension alone.</param>
    /// <param name="allowRecovery">Whether a missing or unreadable stream is recovered by inference (FR-PKG-136).</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="checkSignatures">Whether <paramref name="readHeader"/> is also called for parts with a declared media type, to check their signature (PS0681); with <see langword="false"/> it is called only for parts without a content type.</param>
    /// <returns>The map and what the stream was.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The stream is missing or unreadable and <paramref name="allowRecovery"/> is <see langword="false"/> (PS0626).</exception>
    public static ContentTypesReadResult Read(
        Func<Stream>? openStream,
        IReadOnlyList<PartName> parts,
        PartHeaderReader? readHeader,
        bool allowRecovery,
        OperationScope scope,
        bool checkSignatures = true)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(scope);

        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var overrides = new Dictionary<PartName, string>();
        ContentTypesStreamState state = ContentTypesStreamState.Missing;
        if (openStream is not null)
        {
            var existing = new HashSet<PartName>(parts);
            state = TryReadEntries(openStream, existing, defaults, overrides, scope, out XmlException? failure)
                ? ContentTypesStreamState.Read
                : ContentTypesStreamState.Unreadable;
            if (state == ContentTypesStreamState.Unreadable)
            {
                // Nothing of a stream that is damaged is trusted.
                defaults.Clear();
                overrides.Clear();
                HandleStreamFailure(state, failure, allowRecovery, scope);
            }
        }
        else
        {
            HandleStreamFailure(state, null, allowRecovery, scope);
        }

        int inferred = ResolveParts(parts, readHeader, checkSignatures, defaults, overrides, scope, out int mismatched);
        return new ContentTypesReadResult(new ContentTypeMap(defaults, overrides), state, inferred, mismatched);
    }

    private static bool TryReadEntries(
        Func<Stream> openStream,
        HashSet<PartName> existing,
        Dictionary<string, string> defaults,
        Dictionary<PartName, string> overrides,
        OperationScope scope,
        out XmlException? failure)
    {
        failure = null;
        try
        {
            using XmlReader reader = SafeXml.CreateReader(openStream, s_xmlOptions, scope, StreamName);
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "Types" || reader.NamespaceURI != Namespace)
            {
                return false;
            }

            var lineInfo = reader as IXmlLineInfo;
            int rootDepth = reader.Depth;
            bool empty = reader.IsEmptyElement;
            reader.Read();
            while (!empty && !reader.EOF)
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

                if (reader.Depth == rootDepth + 1 && reader.NamespaceURI == Namespace)
                {
                    if (reader.LocalName == "Default")
                    {
                        ReadDefault(reader, lineInfo, defaults, scope);
                    }
                    else if (reader.LocalName == "Override")
                    {
                        ReadOverride(reader, lineInfo, existing, overrides, scope);
                    }
                }

                reader.Skip();
            }

            // The rest of the document (comments, whitespace) must be well-formed too.
            while (reader.Read())
            {
            }

            return true;
        }
        catch (XmlException exception)
        {
            failure = exception;
            return false;
        }
    }

    private static void ReadDefault(XmlReader reader, IXmlLineInfo? lineInfo, Dictionary<string, string> defaults, OperationScope scope)
    {
        string? extension = reader.GetAttribute("Extension");
        string? contentType = reader.GetAttribute("ContentType");
        if (extension is null || contentType is null || !ContentType.TryParse(contentType, out _) || !TryNormalizeExtension(extension, out string? normalized))
        {
            return;
        }

        bool nonCanonical = extension[0] == '.';
        foreach (char c in extension)
        {
            nonCanonical |= char.IsAsciiLetterUpper(c);
        }

        if (nonCanonical)
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.NonCanonicalContentTypes,
                Location(lineInfo, "/Types/Default"),
                deduplicationKey: Key("Default", extension, lineInfo));
        }

        if (!defaults.TryAdd(normalized, contentType))
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.DuplicateContentTypeEntry,
                Location(lineInfo, "/Types/Default"),
                deduplicationKey: Key("Default", normalized, lineInfo));
        }
    }

    private static void ReadOverride(
        XmlReader reader,
        IXmlLineInfo? lineInfo,
        HashSet<PartName> existing,
        Dictionary<PartName, string> overrides,
        OperationScope scope)
    {
        string? partText = reader.GetAttribute("PartName");
        string? contentType = reader.GetAttribute("ContentType");
        if (partText is null || contentType is null || !ContentType.TryParse(contentType, out _))
        {
            return;
        }

        string key = Key("Override", partText, lineInfo);
        if (!PartName.TryParse(partText, out PartName part, out _) || !existing.Contains(part))
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.OverrideForMissingPart, Location(lineInfo, "/Types/Override"), deduplicationKey: key);
            return;
        }

        if (!overrides.TryAdd(part, contentType))
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.DuplicateContentTypeEntry, Location(lineInfo, "/Types/Override"), deduplicationKey: key);
        }
    }

    // Removes one leading dot and folds the letters; the extension must be a valid last part of a part name's last segment.
    private static bool TryNormalizeExtension(string extension, [NotNullWhen(true)] out string? normalized)
    {
        normalized = null;
        string text = extension.Length > 0 && extension[0] == '.' ? extension.Substring(1) : extension;
        if (text.Length == 0 || text.Contains('.', StringComparison.Ordinal) || text.Contains('/', StringComparison.Ordinal) || text.Length > MaxExtensionLength)
        {
            return false;
        }

        if (!PartName.TryParse("/x." + text, out PartName probe, out _))
        {
            return false;
        }

        normalized = probe.Extension;
        return normalized.Length > 0;
    }

    // Two entries that repeat the same name are two problems, so the key names the line as well.
    private static string Key(string kind, string text, IXmlLineInfo? lineInfo)
    {
        int line = lineInfo is not null && lineInfo.HasLineInfo() ? lineInfo.LineNumber : 0;
        return string.Create(CultureInfo.InvariantCulture, $"{kind}:{MessageText.Sanitize(text)}:{line}:{(lineInfo is not null && lineInfo.HasLineInfo() ? lineInfo.LinePosition : 0)}");
    }

    private static DiagnosticLocation Location(IXmlLineInfo? lineInfo, string xmlPath)
    {
        bool hasLine = lineInfo is not null && lineInfo.HasLineInfo();
        return new DiagnosticLocation(
            PartName: StreamName,
            Line: hasLine ? lineInfo!.LineNumber : null,
            Column: hasLine ? lineInfo!.LinePosition : null,
            XmlPath: xmlPath);
    }

    private static void HandleStreamFailure(ContentTypesStreamState state, XmlException? failure, bool allowRecovery, OperationScope scope)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ContentTypesMissing;
        string reason = state == ContentTypesStreamState.Missing
            ? "The package has no [Content_Types].xml item that can be read."
            : "The [Content_Types].xml item is not a well-formed content-types document.";
        DiagnosticLocation location = failure is { LineNumber: > 0 }
            ? new DiagnosticLocation(PartName: StreamName, Line: failure.LineNumber, Column: failure.LinePosition > 0 ? failure.LinePosition : null)
            : new DiagnosticLocation(PartName: StreamName);

        if (!allowRecovery)
        {
            scope.Diagnostics.ReportAndThrow(descriptor, new CorruptDocumentException(descriptor.Code, reason, location), location);
        }

        // Recovered: the same code at warning severity (FR-PKG-136); the content types are inferred below.
        scope.Diagnostics.Report(new Diagnostic
        {
            Code = descriptor.Code,
            Severity = DiagnosticSeverity.Warning,
            Category = descriptor.Category,
            Message = reason + " The content types were inferred.",
            Location = location,
        });
    }

    // Gives every part without a content type an inferred one (PS0623) and reports every part whose declared type contradicts its signature
    // (PS0681; FR-PKG-132, FR-PKG-422). A declared type is never changed; the first bytes of a part are read only for a part that has no type
    // or whose declared type is in a media family that the sniffer tells, so that XML parts cost nothing.
    private static int ResolveParts(
        IReadOnlyList<PartName> parts,
        PartHeaderReader? readHeader,
        bool checkSignatures,
        Dictionary<string, string> defaults,
        Dictionary<PartName, string> overrides,
        OperationScope scope,
        out int mismatched)
    {
        int inferred = 0;
        mismatched = 0;
        Span<byte> buffer = stackalloc byte[MediaSniffer.MaxBytes];
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint();
        foreach (PartName part in parts)
        {
            checkpoint.Tick();
            string extension = part.Extension;
            if (overrides.TryGetValue(part, out string? declared) || (extension.Length > 0 && defaults.TryGetValue(extension, out declared)))
            {
                if (readHeader is not null && checkSignatures && ContentTypeSniffing.IsChecked(declared))
                {
                    int count = Math.Clamp(readHeader(part, buffer), 0, buffer.Length);
                    if (ReportIfContradicts(part, declared, buffer[..count], scope))
                    {
                        mismatched++;
                    }
                }

                continue;
            }

            int length = readHeader is null ? 0 : Math.Clamp(readHeader(part, buffer), 0, buffer.Length);
            overrides.Add(part, ContentTypeSniffing.Infer(extension, buffer[..length]));
            inferred++;
            scope.Diagnostics.Report(DiagnosticDescriptors.MissingContentType, new DiagnosticLocation(PartName: MessageText.Sanitize(part.Value)));
        }

        return inferred;
    }

    /// <summary>
    /// Reports PS0681 when the signature of a part contradicts its declared content type (FR-PKG-422); the declared type is not changed.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="declared">The declared content type, as read.</param>
    /// <param name="header">The first bytes of the part.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns><see langword="true"/> when the signature contradicts the type and PS0681 was reported.</returns>
    internal static bool ReportIfContradicts(PartName part, string declared, ReadOnlySpan<byte> header, OperationScope scope)
    {
        if (!ContentTypeSniffing.Contradicts(declared, header, out string? sniffed))
        {
            return false;
        }

        string name = MessageText.Sanitize(part.Value);
        scope.Diagnostics.Report(
            DiagnosticDescriptors.ContentTypeSignatureMismatch,
            new DiagnosticLocation(PartName: name),
            [new KeyValuePair<string, string>("declared", MessageText.Sanitize(declared)), new KeyValuePair<string, string>("signature", sniffed)],
            deduplicationKey: name);
        return true;
    }

    // The first bytes of a part of the archive; nothing for a part that cannot be read or whose data is damaged (the zip layer has reported that).
    private static int ReadHeader(ZipReader zip, Dictionary<PartName, ZipEntryInfo> readable, PartName part, Span<byte> buffer)
    {
        return readable.TryGetValue(part, out ZipEntryInfo? entry) ? ReadHeader(zip, entry, buffer) : 0;
    }

    /// <summary>Reads the first bytes of a readable entry into a buffer; what was read before damaged compressed data counts.</summary>
    /// <param name="zip">The reader of the archive.</param>
    /// <param name="entry">A readable entry of <paramref name="zip"/>.</param>
    /// <param name="buffer">The buffer to fill.</param>
    /// <returns>The number of bytes read.</returns>
    internal static int ReadHeader(ZipReader zip, ZipEntryInfo entry, Span<byte> buffer)
    {
        int total = 0;
        try
        {
            using Stream stream = zip.OpenEntry(entry);
            while (total < buffer.Length)
            {
                int read = stream.Read(buffer[total..]);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }
        }
        catch (CorruptDocumentException)
        {
            // Damaged compressed data: sniff what was read.
        }

        return total;
    }
}
