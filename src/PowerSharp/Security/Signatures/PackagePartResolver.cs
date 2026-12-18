// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Security.Signatures;

/// <summary>Why a reference of a signature does not denote a part that the package can serve (FR-SEC-111, FR-SEC-112, FR-SEC-234).</summary>
internal enum PackageReferenceError
{
    /// <summary>The reference is usable.</summary>
    None = 0,

    /// <summary>
    /// The text is not an absolute part name: it is empty, relative, a network path, has a scheme (<c>http:</c>, <c>file:</c>), a fragment (<c>#id</c>),
    /// dot segments, a backslash or a percent-encoding that a part name does not allow.
    /// </summary>
    NotAPartName,

    /// <summary>The part name has a query other than <c>ContentType=</c>, or an empty or control-character value.</summary>
    UnsupportedQuery,

    /// <summary>The package has no part with that name (and no relationships part with it).</summary>
    PartMissing,

    /// <summary>The <c>ContentType=</c> query of the reference is not the content type of the part.</summary>
    ContentTypeMismatch,

    /// <summary>The caller asked the resolver for something other than a stream.</summary>
    UnsupportedObjectType,
}

/// <summary>A reference that names a part: the part name and the content type that the reference declares, if any.</summary>
/// <param name="Part">The part name, without the query. It can be a relationships part such as <c>/ppt/_rels/presentation.xml.rels</c>.</param>
/// <param name="ContentType">The value of the <c>?ContentType=</c> query as written (percent-encoding is not removed), or <see langword="null"/> when the reference has none.</param>
internal readonly record struct PackageReference(PartName Part, string? ContentType);

/// <summary>The failure of <see cref="PackagePartResolver"/> to serve a reference; the reference text is not part of the message.</summary>
internal sealed class PackageReferenceException : InvalidOperationException
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="error">Why the reference cannot be served.</param>
    internal PackageReferenceException(PackageReferenceError error)
        : base("A reference of the signature cannot be served from the package: " + error + ".")
    {
        Error = error;
    }

    /// <summary>Gets why the reference cannot be served.</summary>
    internal PackageReferenceError Error { get; }
}

/// <summary>
/// Serves the references of a signature from the parts of one package and from nothing else (spec 32 section 4.7, FR-SEC-111, FR-SEC-112,
/// FR-SEC-234, ECMA-376-2:2021 clause 12).
/// </summary>
/// <remarks>
/// <para>
/// A reference of an OPC signature is the absolute name of a part, with the query <c>?ContentType=</c> and the content type of the part
/// (<c>/ppt/slides/slide1.xml?ContentType=application/vnd.openxmlformats-officedocument.presentationml.slide+xml</c>), or the name of a
/// relationships part. <see cref="TryResolve"/> checks the syntax with <see cref="PartName"/> (no scheme, no authority, no dot segments, no fragment,
/// no backslash) and then the package: the part must exist, and when the reference declares a content type it must be the content type of the part.
/// The content type of a relationships part is the one that the content types of the package give it. A part is found by exact name (up to the case
/// of ASCII letters, as the package compares them), never by a search, so a reference cannot reach a part that it does not name.
/// </para>
/// <para>
/// The resolver is also an <see cref="XmlResolver"/>, the one to give to <c>SignedXml.Resolver</c> and to every reader that a transform creates over a
/// referenced part. The signature library reads the XML that a transform receives with DTD processing on and the resolver that it was given, so
/// the default resolver would fetch whatever a hostile DTD names. This resolver answers only the references that <see cref="TryResolve"/> accepts: a
/// URI of another scheme, a relative or network reference, or a part that does not exist raises <see cref="PackageReferenceException"/> and nothing is
/// opened (FR-SEC-111, FR-SEC-234). It never touches the file system, the network or the registry.
/// </para>
/// <para>
/// The content of a part is the stream of <see cref="OpcPart.OpenRead"/>, so the limits of the operation apply. A relationships part is not a part of
/// the package model: <see cref="OpcPackage"/> keeps the relationships it holds, not the bytes of the part, so the resolver writes them out again
/// as XML (<c>Id</c>, <c>Type</c>, <c>Target</c> and <c>TargetMode</c> of each relationship, in the order of the part, and the type as it was
/// written even when the package was opened with Strict types normalized). The Relationships Transform of ECMA-376-2 selects, sorts and
/// normalizes these elements, so what it needs of the input is exactly what the collection holds.
/// </para>
/// <para>
/// Every reference that was served is recorded in <see cref="Served"/> in the order of service, so that a verifier can check that each reference was
/// resolved exactly once (FR-SEC-234) and compute which parts the signature covers. The resolver is for one verification and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PackagePartResolver : XmlResolver
{
    /// <summary>The prefix of the absolute URIs that <see cref="ResolveUri"/> returns; it is not a scheme that anything else understands.</summary>
    internal const string UriPrefix = "psp-package://package";

    private const string ContentTypeQuery = "ContentType=";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";

    private readonly OpcPackage _package;
    private readonly List<PackageReference> _served = [];

    /// <summary>Initializes a resolver over a package.</summary>
    /// <param name="package">The package. It must stay open while the resolver is used.</param>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> is <see langword="null"/>.</exception>
    internal PackagePartResolver(OpcPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        _package = package;
    }

    /// <summary>Gets the references that were served, in the order of service; a reference that was served twice is listed twice.</summary>
    internal IReadOnlyList<PackageReference> Served => _served;

    /// <summary>Checks the syntax of a reference: an absolute part name with an optional <c>?ContentType=</c> query (FR-SEC-112).</summary>
    /// <param name="reference">The <c>URI</c> attribute of a <c>Reference</c>.</param>
    /// <param name="parsed">The reference, or <c>default</c> when it is not usable.</param>
    /// <returns><see cref="PackageReferenceError.None"/>, <see cref="PackageReferenceError.NotAPartName"/> or <see cref="PackageReferenceError.UnsupportedQuery"/>.</returns>
    internal static PackageReferenceError TryParse(string? reference, out PackageReference parsed)
    {
        parsed = default;

        // A leading slash excludes every scheme, authority-less relative reference and Windows path; a second slash is an empty segment, which a part
        // name does not have. A fragment never names a part, and the reader must not take it for the part that precedes it.
        if (string.IsNullOrEmpty(reference) || reference[0] != '/' || reference.Contains('#', StringComparison.Ordinal))
        {
            return PackageReferenceError.NotAPartName;
        }

        int query = reference.IndexOf('?', StringComparison.Ordinal);
        ReadOnlySpan<char> path = query < 0 ? reference : reference.AsSpan(0, query);
        if (!PartName.TryParse(path, out PartName name, out _))
        {
            return PackageReferenceError.NotAPartName;
        }

        string? contentType = null;
        if (query >= 0)
        {
            ReadOnlySpan<char> text = reference.AsSpan(query + 1);
            if (!text.StartsWith(ContentTypeQuery, StringComparison.Ordinal) || text.Length == ContentTypeQuery.Length || HasControlCharacter(text))
            {
                return PackageReferenceError.UnsupportedQuery;
            }

            contentType = new string(text[ContentTypeQuery.Length..]);
        }

        parsed = new PackageReference(name, contentType);
        return PackageReferenceError.None;
    }

    /// <summary>Checks a reference against the package: the syntax, then the existence of the part, then its content type (FR-SEC-112).</summary>
    /// <param name="reference">The <c>URI</c> attribute of a <c>Reference</c>.</param>
    /// <param name="resolved">The reference, or <c>default</c> when it cannot be served.</param>
    /// <returns><see cref="PackageReferenceError.None"/> when <see cref="Open"/> can serve it, and the reason otherwise.</returns>
    /// <exception cref="ObjectDisposedException">The package was disposed or its operation has ended, and the relationships of a part were not read yet.</exception>
    internal PackageReferenceError TryResolve(string? reference, out PackageReference resolved)
    {
        PackageReferenceError error = TryParse(reference, out resolved);
        if (error != PackageReferenceError.None)
        {
            return error;
        }

        string? actual;
        if (_package.GetPart(resolved.Part) is { } part)
        {
            actual = part.ContentType;
        }
        else if (RelationshipsOf(resolved.Part) is { Count: > 0 })
        {
            actual = _package.ContentTypes.GetContentType(resolved.Part) ?? RelationshipsContentType;
        }
        else
        {
            resolved = default;
            return PackageReferenceError.PartMissing;
        }

        if (resolved.ContentType is { } declared && !ContentTypeMatches(declared, actual))
        {
            resolved = default;
            return PackageReferenceError.ContentTypeMismatch;
        }

        return PackageReferenceError.None;
    }

    /// <summary>Opens the content of a reference that <see cref="TryResolve"/> accepted, and records it in <see cref="Served"/>.</summary>
    /// <param name="reference">The reference.</param>
    /// <returns>A stream over the decompressed bytes of the part, or over the XML of the relationships; the caller disposes it.</returns>
    /// <exception cref="PackageReferenceException">The package has no such part (<see cref="PackageReferenceError.PartMissing"/>).</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed or its operation has ended.</exception>
    internal Stream Open(PackageReference reference)
    {
        if (_package.GetPart(reference.Part) is { } part)
        {
            Stream stream = part.OpenRead();
            _served.Add(reference);
            return stream;
        }

        if (RelationshipsOf(reference.Part) is not { Count: > 0 } relationships)
        {
            throw new PackageReferenceException(PackageReferenceError.PartMissing);
        }

        var buffer = new MemoryStream();
        WriteRelationships(relationships, buffer);
        buffer.Position = 0;
        _served.Add(reference);
        return buffer;
    }

    /// <summary>
    /// Maps a reference to the absolute URI under which <see cref="GetEntity"/> serves it. Only an absolute part name (or such a name already under
    /// <see cref="UriPrefix"/>) is mapped; the base URI is ignored, so a relative reference never resolves against anything.
    /// </summary>
    /// <param name="baseUri">Ignored.</param>
    /// <param name="relativeUri">The reference.</param>
    /// <returns>The absolute URI.</returns>
    /// <exception cref="PackageReferenceException">The reference is not an absolute part name.</exception>
    public override Uri ResolveUri(Uri? baseUri, string? relativeUri)
    {
        string text = relativeUri ?? string.Empty;
        if (text.StartsWith(UriPrefix, StringComparison.Ordinal))
        {
            text = text[UriPrefix.Length..];
        }

        PackageReferenceError error = TryParse(text, out _);
        if (error != PackageReferenceError.None)
        {
            throw new PackageReferenceException(error);
        }

        return Uri.TryCreate(UriPrefix + text, UriKind.Absolute, out Uri? uri)
            ? uri
            : throw new PackageReferenceException(PackageReferenceError.NotAPartName);
    }

    /// <summary>Serves the content of a part that <see cref="ResolveUri"/> mapped.</summary>
    /// <param name="absoluteUri">The URI that <see cref="ResolveUri"/> returned.</param>
    /// <param name="role">Ignored.</param>
    /// <param name="ofObjectToReturn"><see langword="null"/>, <see cref="Stream"/> or <see cref="object"/>.</param>
    /// <returns>A <see cref="Stream"/> over the content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="absoluteUri"/> is <see langword="null"/>.</exception>
    /// <exception cref="PackageReferenceException">The URI does not name a part of the package, or the content is not asked for as a stream.</exception>
    public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
    {
        ArgumentNullException.ThrowIfNull(absoluteUri);
        if (ofObjectToReturn is not null && ofObjectToReturn != typeof(Stream) && ofObjectToReturn != typeof(object))
        {
            throw new PackageReferenceException(PackageReferenceError.UnsupportedObjectType);
        }

        string text = absoluteUri.OriginalString;
        if (!text.StartsWith(UriPrefix, StringComparison.Ordinal))
        {
            throw new PackageReferenceException(PackageReferenceError.NotAPartName);
        }

        PackageReferenceError error = TryResolve(text[UriPrefix.Length..], out PackageReference resolved);
        return error == PackageReferenceError.None ? Open(resolved) : throw new PackageReferenceException(error);
    }

    // The relationships that a relationships part holds: those of the package for /_rels/.rels, those of the source part for another one. A
    // relationships part whose source part does not exist is an ordinary part of the package and is found as one.
    private RelationshipCollection? RelationshipsOf(PartName relationshipsPart)
    {
        if (relationshipsPart == PartName.PackageRelationships)
        {
            return _package.Relationships;
        }

        return relationshipsPart.GetSourcePartName() is { } source && _package.GetPart(source) is { } owner ? owner.Relationships : null;
    }

    // The same elements and attributes as RelationshipsWriter, but with the type as it was written: a package that was read with the Strict types
    // normalized holds the Transitional type in Type, and the signature covers the text that is in the part.
    private static void WriteRelationships(RelationshipCollection relationships, Stream output)
    {
        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("Relationships", RelationshipsNamespace);
        foreach (Relationship relationship in relationships)
        {
            writer.WriteStartElement("Relationship", RelationshipsNamespace);
            writer.WriteAttributeString("Id", relationship.Id);
            writer.WriteAttributeString("Type", relationship.OriginalType ?? relationship.Type);
            writer.WriteAttributeString("Target", relationship.Target);
            if (relationship.TargetMode == TargetMode.External)
            {
                writer.WriteAttributeString("TargetMode", "External");
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.Flush();
    }

    // The content type of a reference is a URI query, so it is compared as the media type that it means: percent-encoding removed, parameters
    // and case as ContentType.Equals defines (FR-PKG-135).
    private static bool ContentTypeMatches(string declared, string? actual)
    {
        if (actual is null)
        {
            return false;
        }

        string text = declared.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(declared) : declared;
        return ContentType.TryParse(text, out ContentType wanted) && ContentType.TryParse(actual, out ContentType have) && wanted.Equals(have);
    }

    private static bool HasControlCharacter(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }
}
