// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Flat;

/// <summary>
/// A virtual part of a flat OpenDocument file: the XML that a package would hold in <c>styles.xml</c>, <c>content.xml</c>, <c>meta.xml</c> or
/// <c>settings.xml</c>, rebuilt from the children of the <c>office:document</c> root. Binary content of the flat file is not in it: an element that
/// held <c>office:binary-data</c> carries an <c>xlink:href</c> to the blob instead, as in a package.
/// </summary>
internal sealed class FlatOdfPart
{
    private readonly byte[] _content;

    internal FlatOdfPart(string name, byte[] content, int length)
    {
        Name = name;
        _content = content;
        Length = length;
    }

    /// <summary>Gets the name of the part, as a package names it: <c>styles.xml</c>, <c>content.xml</c>, <c>meta.xml</c> or <c>settings.xml</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the size of the part's XML in bytes (UTF-8).</summary>
    public long Length { get; }

    /// <summary>Opens the bytes of the part: a new read-only, seekable stream each time.</summary>
    /// <returns>The stream.</returns>
    public Stream OpenRead()
    {
        return new MemoryStream(_content, 0, (int)Length, writable: false);
    }
}

/// <summary>
/// An inline binary of the flat file after it was decoded: a picture, an OLE object or an embedded font, in the blob store under the path that the
/// parts refer to.
/// </summary>
/// <param name="Path">The path in the package form: <c>Pictures/&lt;16 hex digits&gt;.&lt;ext&gt;</c>, <c>Fonts/...</c> or <c>Object &lt;n&gt;</c>, relative to the document that holds it.</param>
/// <param name="Id">The id (SHA-256) of the content in the blob store.</param>
/// <param name="Length">The size of the content in bytes.</param>
internal sealed record FlatOdfResource(string Path, BlobId Id, long Length);

/// <summary>An inline subdocument (an <c>office:document</c> inside a <c>draw:object</c>) that reads like a subdocument directory of a package (FR-ODP-022).</summary>
/// <param name="Path">The path in the package form, <c>Object &lt;n&gt;</c> (the directory name without a trailing slash), relative to the document that holds it.</param>
/// <param name="MediaType">The <c>office:mimetype</c> of the subdocument as written, or <see langword="null"/> when it has none.</param>
/// <param name="Document">The subdocument, split into virtual parts like the document that holds it.</param>
internal sealed record FlatOdfSubdocument(string Path, string? MediaType, FlatOdfDocument Document);

/// <summary>
/// A flat OpenDocument file (<c>.fodp</c>) after reading: the <c>office:document</c> root split into the virtual parts of a package, its inline
/// base64 data decoded into blobs, and its inline subdocuments read the same way (OASIS ODF 1.4 Part 3 section 3.1; FR-ODP-020 to FR-ODP-022).
/// </summary>
/// <remarks>
/// <para>
/// The members mirror those of <see cref="OdfPackage"/>, so that the mapping code reads a package and a flat file the same way: the core parts in the
/// order of <see cref="OdfPackage.CoreParts"/> (<c>styles.xml</c>, <c>content.xml</c>, <c>meta.xml</c>, <c>settings.xml</c>; a part that the document
/// has no content for is absent), an XML reader per part, the resources by path and the subdocuments by path.
/// </para>
/// <para>
/// A flat document has one <c>office:font-face-decls</c> and one <c>office:automatic-styles</c>, where a package has one of each in
/// <c>styles.xml</c> and in <c>content.xml</c>, scoped to their file. Both elements are therefore written to both parts, so that each part resolves
/// its own style references without looking into the other. <c>office:styles</c> and <c>office:master-styles</c> go to <c>styles.xml</c> only;
/// <c>office:scripts</c> and <c>office:body</c> (and an element that is not one of the root's children by ODF) go to <c>content.xml</c>;
/// <c>office:meta</c> and <c>office:settings</c> to their parts.
/// </para>
/// <para>
/// Every part begins with the XML declaration and a root element named as in a package (<c>office:document-content</c> and so on) that carries the
/// namespace declarations and the other attributes (<c>office:version</c>) of the flat root, except <c>office:mimetype</c>.
/// </para>
/// </remarks>
internal sealed class FlatOdfDocument
{
    private static readonly SafeXmlReaderOptions s_xmlOptions = new(XmlDtdPolicy.Ignore) { ReportNonUtfEncoding = false };

    private readonly OperationScope _scope;

    internal FlatOdfDocument(
        DocumentFormat? format,
        OdfMediaKind mediaKind,
        string? mediaType,
        string? version,
        ImmutableArray<FlatOdfPart> coreParts,
        ImmutableArray<FlatOdfResource> resources,
        ImmutableArray<FlatOdfSubdocument> subdocuments,
        OperationScope scope)
    {
        Format = format;
        MediaKind = mediaKind;
        MediaType = mediaType;
        Version = version;
        CoreParts = coreParts;
        Resources = resources;
        Subdocuments = subdocuments;
        _scope = scope;
    }

    /// <summary>Gets the format of the file: <see cref="DocumentFormat.Fodp"/> for the document that was read, <see langword="null"/> for an inline subdocument.</summary>
    public DocumentFormat? Format { get; }

    /// <summary>Gets what the <c>office:mimetype</c> of the root says the document is (<see cref="OdfMediaKind.NotOdf"/> when it has none).</summary>
    public OdfMediaKind MediaKind { get; }

    /// <summary>Gets the <c>office:mimetype</c> of the root as written, or <see langword="null"/> when it has none.</summary>
    public string? MediaType { get; }

    /// <summary>Gets a value indicating whether the document is a presentation template (an OTP-like flat document).</summary>
    public bool IsTemplate => MediaKind == OdfMediaKind.PresentationTemplate;

    /// <summary>Gets the <c>office:version</c> of the root as written, or <see langword="null"/> when it has none (FR-ODP-031 reads it as 1.1).</summary>
    public string? Version { get; }

    /// <summary>
    /// Gets the virtual parts that the document has, in the order in which they are read (FR-ODP-005): <c>styles.xml</c>, <c>content.xml</c>,
    /// <c>meta.xml</c>, <c>settings.xml</c>.
    /// </summary>
    public ImmutableArray<FlatOdfPart> CoreParts { get; }

    /// <summary>Gets the decoded inline binaries in the order of the document, without repeats of the same content.</summary>
    public ImmutableArray<FlatOdfResource> Resources { get; }

    /// <summary>Gets the inline subdocuments in the order of the document.</summary>
    public ImmutableArray<FlatOdfSubdocument> Subdocuments { get; }

    /// <summary>Gets <c>styles.xml</c>, or <see langword="null"/> when the document has none.</summary>
    public FlatOdfPart? Styles => Find("styles.xml");

    /// <summary>Gets <c>content.xml</c>, or <see langword="null"/> when the document has no content (a document without <c>office:body</c> is refused before this).</summary>
    public FlatOdfPart? Content => Find("content.xml");

    /// <summary>Gets <c>meta.xml</c>, or <see langword="null"/> when the document has no <c>office:meta</c>.</summary>
    public FlatOdfPart? Meta => Find("meta.xml");

    /// <summary>Gets <c>settings.xml</c>, or <see langword="null"/> when the document has no <c>office:settings</c>.</summary>
    public FlatOdfPart? Settings => Find("settings.xml");

    /// <summary>Finds a resource by its path.</summary>
    /// <param name="path">The path, for example <c>Pictures/0123456789abcdef.png</c>.</param>
    /// <returns>The resource, or <see langword="null"/> when there is none.</returns>
    public FlatOdfResource? FindResource(string path)
    {
        foreach (FlatOdfResource resource in Resources)
        {
            if (string.Equals(resource.Path, path, StringComparison.Ordinal))
            {
                return resource;
            }
        }

        return null;
    }

    /// <summary>Finds an inline subdocument by its path, with or without the leading <c>./</c> and the trailing slash that links use.</summary>
    /// <param name="path">The path or link, for example <c>./Object 1</c>.</param>
    /// <returns>The subdocument, or <see langword="null"/> when there is none.</returns>
    public FlatOdfSubdocument? FindSubdocument(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ReadOnlySpan<char> name = path.AsSpan();
        if (name.StartsWith("./", StringComparison.Ordinal))
        {
            name = name[2..];
        }

        name = name.TrimEnd('/');
        foreach (FlatOdfSubdocument subdocument in Subdocuments)
        {
            if (name.SequenceEqual(subdocument.Path))
            {
                return subdocument;
            }
        }

        return null;
    }

    /// <summary>
    /// Creates the XML reader of a part: DTDs ignored, no resolver, the XML limits of the operation. The reader reads a copy of the part, so it
    /// can be created again and again.
    /// </summary>
    /// <param name="part">A part of this document.</param>
    /// <returns>A reader positioned before the first node; disposing it does not close anything that matters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public XmlReader CreateXmlReader(FlatOdfPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return SafeXml.CreateReader(part.OpenRead(), s_xmlOptions, _scope, part.Name);
    }

    private FlatOdfPart? Find(string name)
    {
        foreach (FlatOdfPart part in CoreParts)
        {
            if (string.Equals(part.Name, name, StringComparison.Ordinal))
            {
                return part;
            }
        }

        return null;
    }
}
