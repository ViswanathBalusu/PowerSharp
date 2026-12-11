// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security.Cryptography;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;

namespace PowerSharp.Provenance.Binding;

/// <summary>
/// A <c>c2pa.hash.data</c> assertion as read from a manifest: the exclusion ranges, the hash algorithm and the hash that
/// bind a manifest to the bytes of its asset. <see cref="Verify(ReadOnlySpan{byte})"/> recomputes the hash.
/// </summary>
/// <remarks>This checks the hard binding only. That the claim covers the assertion and that the claim signature holds belongs to the validator.</remarks>
public sealed class DataHashAssertion
{
    private readonly DataHashRange[] _exclusions;
    private readonly byte[] _hash;

    private DataHashAssertion(DataHashRange[] exclusions, string? algorithm, byte[] hash, string? name)
    {
        _exclusions = exclusions;
        Algorithm = algorithm;
        _hash = hash;
        Name = name;
    }

    /// <summary>Gets the exclusion ranges, in the order of the assertion.</summary>
    public IReadOnlyList<DataHashRange> Exclusions => _exclusions;

    /// <summary>Gets the hash algorithm identifier (<c>sha256</c>, <c>sha384</c> or <c>sha512</c>), or <see langword="null"/> when the assertion names none.</summary>
    public string? Algorithm { get; }

    /// <summary>Gets the hash stored in the assertion.</summary>
    public ReadOnlyMemory<byte> Hash => _hash;

    /// <summary>Gets the <c>name</c> of the assertion, or <see langword="null"/>.</summary>
    public string? Name { get; }

    /// <summary>Reads the assertion from its CBOR content.</summary>
    /// <param name="content">The decoded content of the assertion box.</param>
    /// <param name="assertion">The assertion when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the content is a map with a hash and well-formed exclusions.</returns>
    public static bool TryParse(CborValue content, [NotNullWhen(true)] out DataHashAssertion? assertion)
    {
        ArgumentNullException.ThrowIfNull(content);
        assertion = null;
        if (content.Kind != CborKind.Map
            || !content.TryGetValue("hash", out CborValue? hash)
            || hash.Kind != CborKind.ByteString)
        {
            return false;
        }

        List<DataHashRange> exclusions = [];
        if (content.TryGetValue("exclusions", out CborValue? listValue))
        {
            if (listValue.Kind != CborKind.Array)
            {
                return false;
            }

            foreach (CborValue item in listValue.Items)
            {
                if (!item.TryGetValue("start", out CborValue? start)
                    || !item.TryGetValue("length", out CborValue? length)
                    || start.Kind != CborKind.Integral
                    || length.Kind != CborKind.Integral
                    || start.IntegerValue < 0
                    || length.IntegerValue < 0
                    || length.IntegerValue > long.MaxValue - start.IntegerValue)
                {
                    return false;
                }

                exclusions.Add(new DataHashRange(start.IntegerValue, length.IntegerValue));
            }
        }

        string? algorithm = content.TryGetValue("alg", out CborValue? alg) && alg.Kind == CborKind.TextString ? alg.TextValue : null;
        string? name = content.TryGetValue("name", out CborValue? nameValue) && nameValue.Kind == CborKind.TextString ? nameValue.TextValue : null;
        assertion = new DataHashAssertion([.. exclusions], algorithm, hash.ByteStringValue.ToArray(), name);
        return true;
    }

    /// <summary>Finds the data hash assertion of the active (last) manifest of a manifest store.</summary>
    /// <param name="manifestStore">The JUMBF bytes of the <c>c2pa</c> manifest store.</param>
    /// <param name="assertion">The assertion when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the store is well-formed JUMBF and its active manifest has a readable <c>c2pa.hash.data</c> assertion.</returns>
    public static bool TryReadFromManifestStore(ReadOnlyMemory<byte> manifestStore, [NotNullWhen(true)] out DataHashAssertion? assertion)
    {
        assertion = null;
        if (!JumbfReader.TryRead(manifestStore, null, out IReadOnlyList<JumbfBox> boxes, out _)
            || boxes.Count != 1
            || boxes[0].Children.Count == 0)
        {
            return false;
        }

        JumbfBox active = boxes[0].Children[^1];
        if (!active.TryGetChildByLabel("c2pa.assertions", out JumbfBox assertions)
            || !assertions.TryGetChildByLabel(DataHashBinding.AssertionLabel, out JumbfBox box)
            || !box.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox cbor)
            || !CborCodec.TryDecode(cbor.Payload, null, out CborValue? content, out _))
        {
            return false;
        }

        return TryParse(content, out assertion);
    }

    /// <summary>Recomputes the hash of an asset without the exclusion ranges and compares it with the stored hash.</summary>
    /// <param name="asset">The asset bytes as they are now, including the (excluded) manifest.</param>
    /// <returns>The outcome.</returns>
    public DataHashStatus Verify(ReadOnlySpan<byte> asset)
    {
        if (!DataHashing.TryGetAlgorithm(Algorithm, out HashAlgorithmName algorithm))
        {
            return DataHashStatus.UnsupportedAlgorithm;
        }

        if (!DataHashing.AreValid(_exclusions, asset.Length))
        {
            return DataHashStatus.InvalidExclusions;
        }

        byte[] actual = DataHashing.Compute(algorithm, asset, _exclusions);
        return CryptographicOperations.FixedTimeEquals(actual, _hash) ? DataHashStatus.Valid : DataHashStatus.HashMismatch;
    }

    /// <summary>Recomputes the hash of a stream, from its current position to its end, without the exclusion ranges.</summary>
    /// <param name="asset">The asset stream positioned at the first byte of the asset; the exclusion offsets are relative to that position.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="asset"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="asset"/> cannot be read.</exception>
    public DataHashStatus Verify(Stream asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (!asset.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(asset));
        }

        if (!DataHashing.TryGetAlgorithm(Algorithm, out HashAlgorithmName algorithm))
        {
            return DataHashStatus.UnsupportedAlgorithm;
        }

        if (!DataHashing.AreValid(_exclusions, -1))
        {
            return DataHashStatus.InvalidExclusions;
        }

        byte[]? actual = DataHashing.Compute(algorithm, asset, _exclusions);
        if (actual is null)
        {
            return DataHashStatus.InvalidExclusions;
        }

        return CryptographicOperations.FixedTimeEquals(actual, _hash) ? DataHashStatus.Valid : DataHashStatus.HashMismatch;
    }
}
