// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Provenance.Manifest;

/// <summary>
/// What a C2PA manifest says about one asset: the asset's content hash, its title, the claim generator and the
/// assertions (actions, ingredients, author, ...). <see cref="ManifestStoreWriter"/> turns it into a signed manifest store.
/// </summary>
/// <remarks>
/// The manifest's <see cref="InstanceId"/> and <see cref="Label"/> are derived from the content hash, the title, the
/// claim generator and the assertion labels, so the same inputs always give the same identifiers (no random GUID, no
/// clock). They are SHA-256 based and laid out as UUIDs.
/// </remarks>
public sealed class ProvenanceManifest
{
    private readonly byte[] _contentHash;
    private readonly ManifestAssertion[] _assertions;

    /// <summary>Initializes a manifest description.</summary>
    /// <param name="contentHash">The 32-byte SHA-256 digest of the asset this manifest describes. It only feeds the derivation of the identifiers; the binding of the claim to the asset's bytes is a <c>c2pa.hash.data</c> assertion that the embedding step adds.</param>
    /// <param name="assertions">The assertions in assertion-store order, or <see langword="null"/> for none.</param>
    /// <param name="title">The <c>dc:title</c> of the asset, or <see langword="null"/>.</param>
    /// <param name="claimGenerator">The claim generator, or <see langword="null"/> for <see cref="ClaimGeneratorInfo.Default"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="contentHash"/> is not 32 bytes, or <paramref name="assertions"/> holds <see langword="null"/>.</exception>
    public ProvenanceManifest(
        ReadOnlySpan<byte> contentHash,
        IEnumerable<ManifestAssertion>? assertions = null,
        string? title = null,
        ClaimGeneratorInfo? claimGenerator = null)
    {
        if (contentHash.Length != SHA256.HashSizeInBytes)
        {
            throw new ArgumentException("A SHA-256 digest is exactly 32 bytes.", nameof(contentHash));
        }

        List<ManifestAssertion> list = [];
        if (assertions is not null)
        {
            foreach (ManifestAssertion assertion in assertions)
            {
                ArgumentNullException.ThrowIfNull(assertion, nameof(assertions));
                list.Add(assertion);
            }
        }

        _contentHash = contentHash.ToArray();
        _assertions = [.. list];
        Title = title;
        ClaimGenerator = claimGenerator ?? ClaimGeneratorInfo.Default;
        byte[] identity = DeriveIdentity();
        InstanceId = "xmp:iid:" + FormatUuid(identity, 0).ToLowerInvariant();
        Label = "urn:c2pa:" + FormatUuid(identity, 16).ToUpperInvariant();
    }

    /// <summary>Gets the SHA-256 digest of the asset this manifest describes.</summary>
    public ReadOnlyMemory<byte> ContentHash => _contentHash;

    /// <summary>Gets the assertions in assertion-store order.</summary>
    public IReadOnlyList<ManifestAssertion> Assertions => _assertions;

    /// <summary>Gets the <c>dc:title</c> of the asset, or <see langword="null"/>.</summary>
    public string? Title { get; }

    /// <summary>Gets the claim generator.</summary>
    public ClaimGeneratorInfo ClaimGenerator { get; }

    /// <summary>Gets the derived claim instance ID, of the form <c>xmp:iid:</c> and a lower-case UUID.</summary>
    public string InstanceId { get; }

    /// <summary>Gets the derived manifest label, of the form <c>urn:c2pa:</c> and an upper-case UUID.</summary>
    public string Label { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Label;
    }

    private static string FormatUuid(byte[] identity, int offset)
    {
        // 16 derived bytes in the layout of a version 4 UUID, which is what the manifest label grammar names.
        Span<byte> bytes = stackalloc byte[16];
        identity.AsSpan(offset, 16).CopyTo(bytes);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true).ToString("D", CultureInfo.InvariantCulture);
    }

    private static void AppendText(IncrementalHash hash, string? text)
    {
        Span<byte> length = stackalloc byte[4];
        if (text is null)
        {
            BinaryPrimitives.WriteInt32BigEndian(length, -1);
            hash.AppendData(length);
            return;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        BinaryPrimitives.WriteInt32BigEndian(length, utf8.Length);
        hash.AppendData(length);
        hash.AppendData(utf8);
    }

    /// <summary>Derives 32 bytes: the first 16 feed the instance ID, the last 16 the label.</summary>
    private byte[] DeriveIdentity()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendText(hash, "PowerSharp.Provenance.ManifestIdentity.v1");
        hash.AppendData(_contentHash);
        AppendText(hash, Title);
        AppendText(hash, ClaimGenerator.Name);
        AppendText(hash, ClaimGenerator.Version);
        Span<byte> count = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(count, _assertions.Length);
        hash.AppendData(count);
        foreach (ManifestAssertion assertion in _assertions)
        {
            AppendText(hash, assertion.Label);
        }

        byte[] first = hash.GetHashAndReset();

        // A second round with the first digest as input yields the label bytes, independent of the instance ID bytes.
        hash.AppendData(first);
        AppendText(hash, "label");
        byte[] second = hash.GetHashAndReset();
        byte[] identity = new byte[32];
        first.AsSpan(0, 16).CopyTo(identity);
        second.AsSpan(0, 16).CopyTo(identity.AsSpan(16));
        return identity;
    }
}
