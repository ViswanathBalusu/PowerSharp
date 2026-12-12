// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.FlatOpc;

/// <summary>
/// Reads a flat OPC document, the single-file XML form of a package that Office saves as "PowerPoint XML Presentation" (root <c>pkg:package</c> in
/// <c>http://schemas.microsoft.com/office/2006/xmlPackage</c>), into the <see cref="OpcPackage"/> model that ZIP packages use (spec 06 sections 4.16
/// and 6.14; FR-PKG-380 to FR-PKG-383, FR-PKG-386, FR-PKG-387). No standard defines the format, so the behaviour follows the files that Office saves.
/// </summary>
/// <remarks>
/// <para>
/// The document is read once, forward, through the safe XML reader stack (DTDs prohibited, nothing resolved, the XML limits of the operation) with
/// <c>MaxFlatOpcBytes</c> and <c>MaxInputBytes</c> bounding the whole document instead of <c>MaxXmlPartBytes</c>. Every <c>pkg:part</c> becomes a
/// part of the package, in document order: its <c>pkg:name</c> is the part name (checked by <see cref="PartName"/>) and its
/// <c>pkg:contentType</c> the content type; a part without a usable content type gets an inferred one with PS0623, as in a ZIP package. The
/// content is written into the blob store of the package while the XML is read, so a large binary part never sits in memory as text: a
/// <c>pkg:binaryData</c> element is base64-decoded in chunks (white space ignored), and the first element of a <c>pkg:xmlData</c> element is
/// serialized as UTF-8 with an XML declaration and with the namespace declarations that were in scope for it, so that part readers see a
/// standalone XML document (what <c>mc:Ignorable</c> names stays declared). The flat OPC namespace itself is not declared in a part. A part with
/// neither element has empty content, and a <c>pkg:xmlData</c> without an element too.
/// </para>
/// <para>
/// Parts whose names end with <c>.rels</c> are ordinary <c>pkg:part</c> elements in the file; as in a ZIP package they become the
/// <see cref="OpcPackage.Relationships"/> and <see cref="OpcPart.Relationships"/> of their source parts and are not parts themselves, except that a
/// relationships part whose source part does not exist stays an ordinary part. There is no content-types stream: <see cref="OpcPackage.ContentTypes"/>
/// holds one override per part. A <c>pkg:part</c> with a name that is not a part name is ignored with PS0613, a repeated name keeps the first part
/// and reports PS0612 (FR-PKG-386), and a name that is the folder of another part reports PS0621. A <c>pkg:binaryData</c> whose text is not base64
/// is reported with PS0410 and its part is ignored. <c>pkg:compression</c> and <c>pkg:padding</c> are kept on the part for the flat OPC writer
/// (FR-PKG-385); nothing else of the document, such as unknown attributes or elements, is.
/// </para>
/// <para>
/// The package owns the content it read, so the source can be closed when <c>Read</c> returns. A document that is not well-formed XML, or whose root
/// is not <c>pkg:package</c>, fails (see the exceptions); a character that XML 1.0 forbids fails too, as the document cannot be read again.
/// </para>
/// </remarks>
public static class FlatOpcReader
{
    /// <summary>The namespace of the elements and attributes of a flat OPC document (SR-PKG-011).</summary>
    internal const string PackageNamespace = "http://schemas.microsoft.com/office/2006/xmlPackage";

    private static readonly SafeXmlReaderOptions s_xmlOptions = new(XmlDtdPolicy.Prohibit, RecoverInvalidCharacters: false);

    /// <summary>Reads a flat OPC document from a package source.</summary>
    /// <param name="source">The source of the document. Its content is copied into the package, so the source may be disposed afterwards; the package does not dispose it.</param>
    /// <param name="options">The options of the read; <see cref="PackageReadOptions.Blobs"/> is the policy of the blob store that holds the part content, and <see cref="PackageReadOptions.KnownRelationshipTypes"/> and <see cref="PackageReadOptions.NormalizeStrictRelationshipTypes"/> apply to the relationships parts.</param>
    /// <param name="scope">The operation that the read runs in: limits, diagnostics and cancellation.</param>
    /// <returns>The package, with <see cref="OpcPackage.Format"/> set to <see cref="PackageFormat.FlatOpc"/>; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> or <paramref name="scope"/> was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// A limit is exceeded (PS0511): <c>MaxInputBytes</c> or <c>MaxFlatOpcBytes</c> by the document, <c>MaxPackageEntries</c> by the number of parts,
    /// <c>MaxXmlPartBytes</c> by the XML of one <c>pkg:xmlData</c>, <c>MaxEntryUncompressedBytes</c> by one decoded <c>pkg:binaryData</c>, a limit of the
    /// XML reader, or <c>MaxRelationshipsPerPart</c>.
    /// </exception>
    /// <exception cref="CorruptDocumentException">The document is not well-formed XML, or contains a character that XML 1.0 forbids (PS0610, PS0692).</exception>
    /// <exception cref="UnsupportedFormatException">The root element is not <c>pkg:package</c> (PS0610).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static OpcPackage Read(PackageSource source, PackageReadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        using Stream stream = source.OpenRead();
        return Read(stream, options, scope);
    }

    /// <summary>Reads a flat OPC document from a stream, from its current position to its end.</summary>
    /// <param name="source">The document, readable. It is not closed, and nothing of it is used after the call returns.</param>
    /// <param name="options">The options of the read; see <see cref="Read(PackageSource, PackageReadOptions, OperationScope)"/>.</param>
    /// <param name="scope">The operation that the read runs in: limits, diagnostics and cancellation.</param>
    /// <returns>The package, with <see cref="OpcPackage.Format"/> set to <see cref="PackageFormat.FlatOpc"/>; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="scope"/> was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded; see <see cref="Read(PackageSource, PackageReadOptions, OperationScope)"/>.</exception>
    /// <exception cref="CorruptDocumentException">The document is not well-formed XML, or contains a character that XML 1.0 forbids (PS0610, PS0692).</exception>
    /// <exception cref="UnsupportedFormatException">The root element is not <c>pkg:package</c> (PS0610).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static OpcPackage Read(Stream source, PackageReadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!source.CanRead)
        {
            throw new ArgumentException("The source must be readable.", nameof(source));
        }

        options.Validate();
        ObjectDisposedException.ThrowIf(scope.IsClosed, scope);
        scope.Cancellation.ThrowIfCancellationRequested();
        CheckSize(source, scope);

        var package = OpcPackage.CreateForFlatRead(options, scope);
        try
        {
            using LimitedXmlReader reader = CreateXmlReader(source, scope);
            new FlatOpcSession(package, scope).Run(reader);
            return package;
        }
        catch
        {
            package.Dispose();
            throw;
        }
    }

    // FR-PKG-387, FR-PKG-520: the size of a document that can tell it is checked before anything is read; the streams below check the rest.
    private static void CheckSize(Stream source, OperationScope scope)
    {
        if (!source.CanSeek)
        {
            return;
        }

        long remaining = Math.Max(0, source.Length - source.Position);
        ResourceLimits limits = scope.Limits;
        if (remaining > limits.MaxInputBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxInputBytes, limits.MaxInputBytes, remaining);
        }

        if (remaining > limits.MaxFlatOpcBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxFlatOpcBytes, limits.MaxFlatOpcBytes, remaining);
        }
    }

    // The reader stack of spec 06 section 6.15 with the document limit of a flat package in place of the one of a single XML part: the byte limits
    // of the input and of the flat document, the encoding policy, the framework reader, and the wrapper of the XML limits.
    private static LimitedXmlReader CreateXmlReader(Stream source, OperationScope scope)
    {
        var input = new LimitedReadStream(source, scope.Budget, LimitIds.MaxInputBytes, leaveOpen: true);
        var document = new LimitedReadStream(input, scope.Budget, LimitIds.MaxFlatOpcBytes, leaveOpen: true);
        XmlEncodingPolicy.PreparedInput prepared = XmlEncodingPolicy.Prepare(document, s_xmlOptions, scope.Diagnostics, null);
        XmlReaderSettings settings = SafeXml.CreateReaderSettings(s_xmlOptions, scope.Limits);
        settings.MaxCharactersInDocument = scope.Limits.MaxFlatOpcBytes;
        XmlReader inner = prepared.Text is { } text ? XmlReader.Create(text, settings) : XmlReader.Create(prepared.Stream!, settings);
        return new LimitedXmlReader(inner, scope, partName: null);
    }
}
