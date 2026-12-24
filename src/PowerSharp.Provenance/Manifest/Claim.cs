// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;

namespace PowerSharp.Provenance.Manifest;

/// <summary>
/// The product that made a claim (or performed an action): the <c>claim_generator_info</c> map of a C2PA 2.x claim and
/// the <c>softwareAgent</c> field of an action. <see cref="Default"/> is <c>PowerSharp</c> with the version of this
/// assembly.
/// </summary>
public sealed class ClaimGeneratorInfo
{
    /// <summary>Initializes a description of a claim generator.</summary>
    /// <param name="name">The product name; it must not be empty.</param>
    /// <param name="version">The product version, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    public ClaimGeneratorInfo(string name, string? version = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (version is { Length: 0 })
        {
            throw new ArgumentException("A version must not be empty; use null for none.", nameof(version));
        }

        Name = name;
        Version = version;
    }

    /// <summary>Gets the claim generator that identifies this library: <c>PowerSharp</c> and the version of this assembly.</summary>
    public static ClaimGeneratorInfo Default { get; } = CreateDefault();

    /// <summary>Gets the product name.</summary>
    public string Name { get; }

    /// <summary>Gets the product version, or <see langword="null"/>.</summary>
    public string? Version { get; }

    /// <summary>Gets the product token in the form <c>PowerSharp/1.2.3</c> (just the name when there is no version).</summary>
    public string UserAgent => Version is null ? Name : string.Concat(Name, "/", Version);

    /// <inheritdoc/>
    public override string ToString()
    {
        return UserAgent;
    }

    internal CborValue ToCbor()
    {
        List<KeyValuePair<string, CborValue>> entries = [new("name", CborValue.FromText(Name))];
        if (Version is not null)
        {
            entries.Add(new("version", CborValue.FromText(Version)));
        }

        return CborValue.CreateTextMap(entries);
    }

    private static ClaimGeneratorInfo CreateDefault()
    {
        Version? version = typeof(ClaimGeneratorInfo).Assembly.GetName().Version;
        return new ClaimGeneratorInfo("PowerSharp", version?.ToString(3));
    }
}

/// <summary>
/// A hashed URI (C2PA hashed-uri-map): a JUMBF URI and the SHA-256 digest of the contents of the superbox it names.
/// </summary>
/// <remarks>
/// The digest covers the description box and every content box inside the superbox, as serialized, and not the
/// superbox's own header (C2PA technical specification, hashed URIs). The hash algorithm is the claim's
/// <c>alg</c> (<c>sha256</c>), so the map holds only <c>url</c> and <c>hash</c>.
/// </remarks>
public sealed class HashedUri
{
    private readonly byte[] _hash;

    /// <summary>Initializes a hashed URI.</summary>
    /// <param name="url">The JUMBF URI, for example <c>self#jumbf=c2pa.assertions/c2pa.actions.v2</c>.</param>
    /// <param name="hash">The 32-byte SHA-256 digest.</param>
    /// <exception cref="ArgumentException"><paramref name="url"/> is empty or the digest is not 32 bytes.</exception>
    public HashedUri(string url, ReadOnlySpan<byte> hash)
    {
        ArgumentException.ThrowIfNullOrEmpty(url);
        if (hash.Length != SHA256.HashSizeInBytes)
        {
            throw new ArgumentException("A SHA-256 digest is exactly 32 bytes.", nameof(hash));
        }

        Url = url;
        _hash = hash.ToArray();
    }

    /// <summary>Gets the JUMBF URI.</summary>
    public string Url { get; }

    /// <summary>Gets the SHA-256 digest.</summary>
    public ReadOnlyMemory<byte> Hash => _hash;

    /// <summary>Computes the hashed URI of a superbox.</summary>
    /// <param name="url">The JUMBF URI that names <paramref name="superbox"/>.</param>
    /// <param name="superbox">The superbox to hash.</param>
    /// <returns>The hashed URI.</returns>
    /// <exception cref="ArgumentException"><paramref name="superbox"/> is not a superbox.</exception>
    public static HashedUri ForSuperbox(string url, JumbfBox superbox)
    {
        ArgumentNullException.ThrowIfNull(superbox);
        if (!superbox.IsSuperbox)
        {
            throw new ArgumentException("Only a superbox has hashable contents.", nameof(superbox));
        }

        return new HashedUri(url, ComputeSuperboxHash(superbox));
    }

    /// <summary>Computes the SHA-256 digest of the contents of a superbox: everything after its header.</summary>
    /// <param name="superbox">The superbox.</param>
    /// <returns>The 32-byte digest.</returns>
    /// <exception cref="ArgumentException"><paramref name="superbox"/> is not a superbox.</exception>
    public static byte[] ComputeSuperboxHash(JumbfBox superbox)
    {
        ArgumentNullException.ThrowIfNull(superbox);
        if (!superbox.IsSuperbox)
        {
            throw new ArgumentException("Only a superbox has hashable contents.", nameof(superbox));
        }

        return SHA256.HashData(ContentOf(superbox));
    }

    /// <summary>Writes a superbox and gives what its hash covers: everything after its header.</summary>
    internal static ReadOnlySpan<byte> ContentOf(JumbfBox superbox)
    {
        byte[] bytes = JumbfWriter.Write(superbox);

        // The header is 8 bytes, or 16 when the length field is 1 and an extended length follows.
        int header = BinaryPrimitives.ReadUInt32BigEndian(bytes) == 1 ? 16 : 8;
        return bytes.AsSpan(header);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Url;
    }

    internal CborValue ToCbor()
    {
        return CborValue.CreateTextMap(
        [
            new("url", CborValue.FromText(Url)),
            new("hash", CborValue.FromByteString(_hash)),
        ]);
    }
}

/// <summary>
/// A C2PA 2.x claim (<c>c2pa.claim.v2</c>): who made it, which assertions it covers (by hashed URI) and where its
/// signature is. <see cref="ToCbor"/> produces the map that the claim signature signs.
/// </summary>
public sealed class Claim
{
    /// <summary>The label of the claim box in a manifest.</summary>
    public const string Label = "c2pa.claim.v2";

    /// <summary>The label of the claim signature box in a manifest, and the URI the claim uses to point at it.</summary>
    public const string SignatureUri = "self#jumbf=c2pa.signature";

    /// <summary>The hash algorithm of every hashed URI the claim covers.</summary>
    public const string HashAlgorithm = "sha256";

    private readonly HashedUri[] _createdAssertions;

    /// <summary>Initializes a claim.</summary>
    /// <param name="instanceId">The claim's instance ID.</param>
    /// <param name="generator">The claim generator.</param>
    /// <param name="createdAssertions">The assertions the signer vouches for, in assertion-store order.</param>
    /// <param name="title">The <c>dc:title</c> of the asset, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="instanceId"/> is empty or an assertion reference is <see langword="null"/>.</exception>
    public Claim(string instanceId, ClaimGeneratorInfo generator, IEnumerable<HashedUri> createdAssertions, string? title = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(instanceId);
        ArgumentNullException.ThrowIfNull(generator);
        ArgumentNullException.ThrowIfNull(createdAssertions);
        List<HashedUri> list = [];
        foreach (HashedUri reference in createdAssertions)
        {
            ArgumentNullException.ThrowIfNull(reference, nameof(createdAssertions));
            list.Add(reference);
        }

        InstanceId = instanceId;
        Generator = generator;
        Title = title;
        _createdAssertions = [.. list];
    }

    /// <summary>Gets the claim's instance ID.</summary>
    public string InstanceId { get; }

    /// <summary>Gets the claim generator.</summary>
    public ClaimGeneratorInfo Generator { get; }

    /// <summary>Gets the <c>dc:title</c> of the asset, or <see langword="null"/>.</summary>
    public string? Title { get; }

    /// <summary>Gets the references to the assertions that the signer created.</summary>
    public IReadOnlyList<HashedUri> CreatedAssertions => _createdAssertions;

    /// <summary>Builds the claim map.</summary>
    /// <returns>A CBOR map with <c>instanceID</c>, <c>claim_generator_info</c>, <c>signature</c>, <c>created_assertions</c>, <c>alg</c> and, when set, <c>dc:title</c>.</returns>
    public CborValue ToCbor()
    {
        List<CborValue> created = new(_createdAssertions.Length);
        foreach (HashedUri reference in _createdAssertions)
        {
            created.Add(reference.ToCbor());
        }

        List<KeyValuePair<string, CborValue>> entries =
        [
            new("instanceID", CborValue.FromText(InstanceId)),
            new("claim_generator_info", Generator.ToCbor()),
            new("signature", CborValue.FromText(SignatureUri)),
            new("created_assertions", CborValue.CreateArray(created)),
            new("alg", CborValue.FromText(HashAlgorithm)),
        ];
        if (Title is not null)
        {
            entries.Add(new("dc:title", CborValue.FromText(Title)));
        }

        return CborValue.CreateTextMap(entries);
    }

    /// <summary>Encodes the claim map in deterministic CBOR: the bytes that the claim signature signs.</summary>
    /// <returns>The encoded claim.</returns>
    public byte[] Encode()
    {
        return CborCodec.Encode(ToCbor());
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Label} {InstanceId}, {_createdAssertions.Length} assertions");
    }
}
