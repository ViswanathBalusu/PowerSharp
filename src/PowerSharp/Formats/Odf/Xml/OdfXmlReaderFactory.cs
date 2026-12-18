// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Xml;

/// <summary>
/// Creates the <see cref="XmlReader"/> of every ODF part (FR-ODP-030): the hardened reader of <see cref="SafeXml"/> with the settings that ODF
/// needs, and, for the root of a part, the checks that belong to the start of reading (the OpenOffice.org 1.x namespaces and
/// <c>office:version</c>).
/// </summary>
/// <remarks>
/// <para>
/// The readers are those of chapter 06: a document type declaration is skipped without being processed, no entity is declared and nothing is
/// ever fetched, the depth, attribute count, name length and attribute value length limits of the operation apply, a part larger than the byte
/// limit fails with PS0511, and characters that XML 1.0 forbids are replaced and reported (PS0692) when the part can be opened again. ODF
/// allows other encodings than UTF-8 and UTF-16, so a declared one is read leniently without PS0690. There is no DOM: every reader is a forward
/// <see cref="XmlReader"/> (FR-ODP-030).
/// </para>
/// <para>
/// <see cref="OpenPart(Stream, OperationScope, string?, out OdfDocumentVersion)"/> and its twin for a ZIP entry also read the root element.
/// The OpenOffice.org 1.x namespaces raise <see cref="UnsupportedFormatException"/> there (FR-ODP-032), and <c>office:version</c> is resolved
/// by <see cref="OdfVersions"/> (FR-ODP-031). Malformed XML surfaces as <see cref="XmlException"/> for the caller to turn into its own error.
/// </para>
/// </remarks>
internal static class OdfXmlReaderFactory
{
    /// <summary>The options of every ODF reader: DTDs ignored (chapter 06 allows them for ODF), other encodings read without PS0690.</summary>
    public static SafeXmlReaderOptions Options { get; } = new(XmlDtdPolicy.Ignore) { ReportNonUtfEncoding = false };

    /// <summary>Creates the hardened reader of an XML stream, positioned before the first node.</summary>
    /// <param name="input">The XML bytes. The reader does not close the stream.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="partName">The part name that diagnostics and limit failures name, or <see langword="null"/>.</param>
    /// <returns>The reader.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    public static XmlReader Create(Stream input, OperationScope scope, string? partName = null)
    {
        return SafeXml.CreateReader(input, Options, scope, partName);
    }

    /// <summary>Creates the hardened reader of an entry of the archive, positioned before the first node. Disposing it closes the entry.</summary>
    /// <param name="zip">The reader of the archive.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="partName">The part name that diagnostics and limit failures name, or <see langword="null"/> for the entry name.</param>
    /// <returns>The reader.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zip"/> or <paramref name="entry"/> is <see langword="null"/>.</exception>
    public static XmlReader Create(ZipPackageReader zip, ZipPackageEntry entry, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(zip);
        return zip.CreateXmlReader(entry, Options, partName);
    }

    /// <summary>
    /// Creates the reader of an XML stream and reads up to the root element: the OpenOffice.org 1.x namespaces are refused and
    /// <c>office:version</c> is resolved.
    /// </summary>
    /// <param name="input">The XML bytes. The reader does not close the stream.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="partName">The part name for diagnostics, or <see langword="null"/>.</param>
    /// <param name="version">The version of the document (FR-ODP-031).</param>
    /// <returns>The reader, positioned on the root element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The root element is in an OpenOffice.org 1.x namespace (FR-ODP-032).</exception>
    /// <exception cref="XmlException">The part has no root element or is not well-formed up to it.</exception>
    public static XmlReader OpenPart(Stream input, OperationScope scope, string? partName, out OdfDocumentVersion version)
    {
        XmlReader reader = Create(input, scope, partName);
        return Prepare(reader, scope, partName, out version);
    }

    /// <summary>
    /// Creates the reader of an entry of the archive and reads up to the root element: the OpenOffice.org 1.x namespaces are refused and
    /// <c>office:version</c> is resolved.
    /// </summary>
    /// <param name="zip">The reader of the archive.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="scope">The operation scope that receives the diagnostics of the version.</param>
    /// <param name="version">The version of the document (FR-ODP-031).</param>
    /// <returns>The reader, positioned on the root element.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The root element is in an OpenOffice.org 1.x namespace (FR-ODP-032).</exception>
    /// <exception cref="XmlException">The part has no root element or is not well-formed up to it.</exception>
    public static XmlReader OpenPart(ZipPackageReader zip, ZipPackageEntry entry, OperationScope scope, out OdfDocumentVersion version)
    {
        ArgumentNullException.ThrowIfNull(scope);
        XmlReader reader = Create(zip, entry);
        return Prepare(reader, scope, entry.Name, out version);
    }

    /// <summary>
    /// Checks the root element a reader is on: raises <see cref="UnsupportedFormatException"/> when it is in an OpenOffice.org 1.x namespace
    /// (FR-ODP-032). The reader is not moved.
    /// </summary>
    /// <param name="reader">A reader on the root element.</param>
    /// <param name="scope">The operation scope that receives the diagnostic.</param>
    /// <param name="partName">The part name for diagnostics, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The element is in an OpenOffice.org 1.x namespace.</exception>
    public static void ThrowIfLegacy(XmlReader reader, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(scope);
        if (reader.NodeType == XmlNodeType.Element && OdfNamespaces.IsLegacy(reader.NamespaceURI))
        {
            ThrowLegacy(scope, Locate(reader, partName));
        }
    }

    private static XmlReader Prepare(XmlReader reader, OperationScope scope, string? partName, out OdfDocumentVersion version)
    {
        try
        {
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                version = OdfVersions.Default;
                return reader;
            }

            DiagnosticLocation? location = Locate(reader, partName);
            ThrowIfLegacy(reader, scope, partName);
            version = OdfVersions.Resolve(OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "version"), scope, location);
            return reader;
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    private static DiagnosticLocation? Locate(XmlReader reader, string? partName)
    {
        if (reader is IXmlLineInfo info && info.HasLineInfo())
        {
            return new DiagnosticLocation(PartName: partName, Line: info.LineNumber, Column: info.LinePosition);
        }

        return partName is null ? null : new DiagnosticLocation(PartName: partName);
    }

    [DoesNotReturn]
    private static void ThrowLegacy(OperationScope scope, DiagnosticLocation? location)
    {
        const string Message = "The document uses the OpenOffice.org 1.x format, which PowerSharp does not read.";
        var exception = new UnsupportedFormatException(FormatErrorCodes.Read, Message, location);
        var diagnostic = new Diagnostic
        {
            Code = FormatErrorCodes.Read,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Compatibility,
            Message = Message,
            Location = location,
        };
        scope.Diagnostics.ReportAndThrow(diagnostic, exception);
    }
}
