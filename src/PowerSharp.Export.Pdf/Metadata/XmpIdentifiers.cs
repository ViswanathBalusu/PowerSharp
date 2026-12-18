// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Export.Pdf.Metadata;

/// <summary>
/// The document and instance identifiers of the XMP packet (spec 27 FR-PDF-279, section 6.3): name-based UUIDs of version 5
/// (RFC 9562 section 5.5), so that they depend only on the content and the options and two exports of the same input carry the same
/// identifiers. Nothing here uses a random source or a clock (C8).
/// </summary>
/// <remarks>
/// <para>
/// <b>Document identifier</b> (<c>xmpMM:DocumentID</c>). The identifier that the options set explicitly wins. Otherwise it is the UUID of the
/// UTF-8 bytes of the presentation's document identifier property (core property <c>dc:identifier</c>), and when the deck has none, the UUID
/// of the 32 bytes of the SHA-256 digest over every page content stream in page order (<see cref="ContentDigest"/>). The same deck, or the
/// same pages, keep the same document identifier across re-exports and across changes of options that do not change the page content.
/// </para>
/// <para>
/// <b>Instance identifier</b> (<c>xmpMM:InstanceID</c>). The UUID of the 16 bytes of the file identifier. An unencrypted file's <c>/ID</c> is
/// the MD5 of the bytes before the cross-reference section, and those bytes include the XMP stream, so the trailer identifier cannot be known
/// when the packet is written (spec gap, section 6.3). The writer therefore passes the digest of the bytes written before the packet; it is
/// fixed by the content and the options, differs between exports whose bytes differ, and is the same when the export is repeated. For
/// encrypted output, whose identifier is fixed before the first object, the caller passes that identifier.
/// </para>
/// <para>
/// <b>Namespace.</b> The spec does not name the namespace UUID of the version 5 computation, so this class defines one, <see cref="Namespace"/>:
/// the version 5 UUID of the DNS name <c>pdf.powersharp.dev</c> in the DNS namespace of RFC 9562 appendix B.
/// </para>
/// </remarks>
internal static class XmpIdentifiers
{
    /// <summary>The length of the SHA-256 digest of the page content streams, in bytes.</summary>
    public const int ContentDigestLength = 32;

    /// <summary>The length of a file identifier, in bytes.</summary>
    public const int FileIdentifierLength = 16;

    /// <summary>The DNS namespace UUID of RFC 9562 appendix B.</summary>
    public static readonly Guid DnsNamespace = new("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

    private static readonly Guid s_namespace = CreateNameBased(DnsNamespace, "pdf.powersharp.dev"u8);

    /// <summary>Gets the namespace UUID of the identifiers that the exporter derives.</summary>
    public static Guid Namespace => s_namespace;

    /// <summary>Computes the UUID version 5 of a name in a namespace (RFC 9562 section 5.5): SHA-1 of the namespace bytes followed by the name, with the version and variant bits set.</summary>
    /// <param name="namespaceId">The namespace UUID.</param>
    /// <param name="name">The bytes of the name.</param>
    /// <returns>The UUID.</returns>
    public static Guid CreateNameBased(Guid namespaceId, ReadOnlySpan<byte> name)
    {
        byte[] data = new byte[16 + name.Length];
        _ = namespaceId.TryWriteBytes(data, bigEndian: true, out _);
        name.CopyTo(data.AsSpan(16));

        Span<byte> hash = stackalloc byte[SHA1.HashSizeInBytes];
#pragma warning disable CA5350 // RFC 9562 defines UUID version 5 as SHA-1 based; this is an identifier, not a security control.
        SHA1.HashData(data, hash);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }

    /// <summary>Computes the document identifier from the presentation's document identifier property: the UUID of its UTF-8 bytes in <see cref="Namespace"/>.</summary>
    /// <param name="identifier">The value of the property; not empty.</param>
    /// <returns>The UUID.</returns>
    /// <exception cref="ArgumentException"><paramref name="identifier"/> is <see langword="null"/> or empty.</exception>
    public static Guid DocumentIdFromProperty(string identifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        return CreateNameBased(s_namespace, Encoding.UTF8.GetBytes(identifier));
    }

    /// <summary>Computes the document identifier of a deck that has no identifier property: the UUID of the SHA-256 digest of its page content streams.</summary>
    /// <param name="contentDigest">The 32 bytes of the digest (<see cref="ContentDigest.GetDigest"/>).</param>
    /// <returns>The UUID.</returns>
    /// <exception cref="ArgumentException"><paramref name="contentDigest"/> is not 32 bytes long.</exception>
    public static Guid DocumentIdFromContent(ReadOnlySpan<byte> contentDigest)
    {
        if (contentDigest.Length != ContentDigestLength)
        {
            throw new ArgumentException("The content digest is the 32 bytes of a SHA-256 digest.", nameof(contentDigest));
        }

        return CreateNameBased(s_namespace, contentDigest);
    }

    /// <summary>Resolves <c>xmpMM:DocumentID</c> (FR-PDF-279): the explicit identifier, else the one of the document identifier property, else the one of the page content.</summary>
    /// <param name="explicitId">The identifier that the options set, or <see langword="null"/>.</param>
    /// <param name="documentIdentifier">The presentation's document identifier property, or <see langword="null"/> or empty when the deck has none.</param>
    /// <param name="contentDigest">The 32 bytes of the page content digest; read only when neither of the other two is present.</param>
    /// <returns>The identifier.</returns>
    /// <exception cref="ArgumentException">Only the content digest is left and it is not 32 bytes long.</exception>
    public static Guid ResolveDocumentId(Guid? explicitId, string? documentIdentifier, ReadOnlySpan<byte> contentDigest)
    {
        if (explicitId is { } given)
        {
            return given;
        }

        return string.IsNullOrEmpty(documentIdentifier) ? DocumentIdFromContent(contentDigest) : DocumentIdFromProperty(documentIdentifier);
    }

    /// <summary>Computes <c>xmpMM:InstanceID</c> (FR-PDF-279): the UUID of the 16 bytes of the file identifier in <see cref="Namespace"/>.</summary>
    /// <param name="fileIdentifier">The 16 bytes of the identifier.</param>
    /// <returns>The UUID.</returns>
    /// <exception cref="ArgumentException"><paramref name="fileIdentifier"/> is not 16 bytes long.</exception>
    public static Guid InstanceId(ReadOnlySpan<byte> fileIdentifier)
    {
        if (fileIdentifier.Length != FileIdentifierLength)
        {
            throw new ArgumentException("A file identifier is 16 bytes long.", nameof(fileIdentifier));
        }

        return CreateNameBased(s_namespace, fileIdentifier);
    }

    /// <summary>The running SHA-256 digest over the page content streams, in page order, as they are before compression and encryption.</summary>
    public sealed class ContentDigest : IDisposable
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        /// <summary>Feeds the bytes of one content stream.</summary>
        /// <param name="content">The decoded bytes of the stream.</param>
        public void Append(ReadOnlySpan<byte> content)
        {
            _hash.AppendData(content);
        }

        /// <summary>Gets the digest of everything appended so far; more content can follow.</summary>
        /// <param name="destination">Receives 32 bytes.</param>
        /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than 32 bytes.</exception>
        public void GetDigest(Span<byte> destination)
        {
            if (destination.Length < ContentDigestLength)
            {
                throw new ArgumentException("The digest needs 32 bytes.", nameof(destination));
            }

            _ = _hash.GetCurrentHash(destination);
        }

        /// <summary>Releases the hash.</summary>
        public void Dispose()
        {
            _hash.Dispose();
        }
    }
}
