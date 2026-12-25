// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Binding;

/// <summary>
/// The hard binding of a manifest to the bytes of its asset (FR-ENH-167): a <c>c2pa.hash.data</c> assertion that holds the
/// SHA-256 of every byte of the output except the range where the manifest store itself sits, written in two passes
/// (C2PA, "Multiple Step Processing").
/// </summary>
/// <remarks>
/// <para>
/// <b>Reserve.</b> The binding is created with the offset where the manifest store will sit in the output and the exact
/// number of bytes to reserve for it. <see cref="CreatePlaceholder"/> returns a well-formed store of exactly that size
/// to put into the output, so that every other offset in the file is final.
/// </para>
/// <para>
/// <b>Hash, sign, fill.</b> <see cref="Complete(ReadOnlySpan{byte})"/> (or the stream overload) hashes the output without
/// the reserved range, puts the hash into the assertion, signs the claim (and, when a client is configured, has the
/// signature time-stamped) and returns the final manifest store. It is exactly as large as the reservation: the space
/// the signature does not need is filled with zero bytes in the unprotected <c>pad</c> header of the signature, which is
/// not signed, and, where the length prefix of a CBOR byte string makes one size impossible, with the <c>pad</c> field of
/// the assertion. The caller writes the result over the placeholder; nothing else in the output changes.
/// </para>
/// <para>
/// The type works on a buffer or a stream and knows nothing about the file format: the embedding step (JPEG, PNG, PDF
/// and others) decides where the store sits and how it is wrapped. When the format wraps the store in headers that must be
/// excluded as well, set <see cref="DataHashBindingOptions.Exclusion"/>. The library makes no network access of its own;
/// a time-stamp comes only from a caller-supplied <see cref="ITimestampClient"/>.
/// </para>
/// <para>Instances are immutable and may be reused; each <see cref="Complete(ReadOnlySpan{byte})"/> signs anew.</para>
/// </remarks>
public sealed class DataHashBinding
{
    /// <summary>The label of the data hash assertion.</summary>
    public const string AssertionLabel = "c2pa.hash.data";

    /// <summary>The default <c>name</c> of the assertion.</summary>
    public const string DefaultName = "jumbf manifest";

    private const string AlgorithmIdentifier = "sha256";
    private const int MaxFitAttempts = 8;

    private readonly ProvenanceManifest _manifest;
    private readonly IProvenanceSigner _signer;
    private readonly TimeProvider _timeProvider;
    private readonly ITimestampClient? _timestampClient;
    private readonly DataHashRange[] _exclusions;

    /// <summary>Initializes a binding and reserves a range for the manifest store.</summary>
    /// <param name="manifest">The manifest to bind; it must not have a <c>c2pa.hash.data</c> assertion, this type adds it (last).</param>
    /// <param name="signer">Signs the claim.</param>
    /// <param name="manifestOffset">The offset in the output where the manifest store will sit.</param>
    /// <param name="reservedSize">The exact size in bytes of the manifest store in the output. C2PA recommends starting with about 25 KiB of space for the signature and a time-stamp when the certificate chain is not known to be short.</param>
    /// <param name="options">Optional settings, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> or <paramref name="signer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="manifestOffset"/> is negative or <paramref name="reservedSize"/> is not positive.</exception>
    /// <exception cref="ArgumentException">The manifest already has a data hash assertion, the name is empty, or the exclusion does not contain the reserved range.</exception>
    public DataHashBinding(
        ProvenanceManifest manifest,
        IProvenanceSigner signer,
        long manifestOffset,
        int reservedSize,
        DataHashBindingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentOutOfRangeException.ThrowIfNegative(manifestOffset);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(reservedSize, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)reservedSize, long.MaxValue - manifestOffset, nameof(reservedSize));
        ThrowIfBound(manifest);

        string name = options?.Name ?? DefaultName;
        if (name.Length == 0)
        {
            throw new ArgumentException("The name must not be empty.", nameof(options));
        }

        DataHashRange exclusion = options?.Exclusion ?? new DataHashRange(manifestOffset, reservedSize);
        if (exclusion.Start > manifestOffset || exclusion.End < manifestOffset + reservedSize)
        {
            throw new ArgumentException("The exclusion must contain the whole reserved manifest range.", nameof(options));
        }

        DataHashRange[] exclusions = [.. (options?.FurtherExclusions ?? []).Append(exclusion).OrderBy(static range => range.Start)];
        if (!DataHashing.AreValid(exclusions, -1))
        {
            throw new ArgumentException("The exclusions must not overlap.", nameof(options));
        }

        _manifest = manifest;
        _signer = signer;
        _timeProvider = options?.TimeProvider ?? TimeProvider.System;
        _timestampClient = options?.TimestampClient;
        ManifestOffset = manifestOffset;
        ReservedSize = reservedSize;
        Exclusion = exclusion;
        _exclusions = exclusions;
        Name = name;
    }

    /// <summary>Gets the offset in the output where the manifest store sits.</summary>
    public long ManifestOffset { get; }

    /// <summary>Gets the exact size of the manifest store in bytes.</summary>
    public int ReservedSize { get; }

    /// <summary>Gets the range of the output that the hash leaves out.</summary>
    public DataHashRange Exclusion { get; }

    /// <summary>Gets the <c>name</c> of the assertion.</summary>
    public string Name { get; }

    /// <summary>
    /// Creates a well-formed manifest store of exactly <see cref="ReservedSize"/> bytes to write at <see cref="ManifestOffset"/>
    /// before hashing (pass 1). It holds the final assertions with an all-zero hash and a signature of the expected size that
    /// no validator accepts; the call does not use the signer's key and makes no network access.
    /// </summary>
    /// <returns>The placeholder store.</returns>
    /// <exception cref="InvalidOperationException">The reservation is too small for the manifest, the certificate chain and the signature.</exception>
    public byte[] CreatePlaceholder()
    {
        return BuildStore(new byte[SHA256.HashSizeInBytes], _ => CoseSign1.CreatePlaceholderParts(_signer));
    }

    /// <summary>Computes the SHA-256 of an output without the exclusion range.</summary>
    /// <param name="output">The whole output with the placeholder (or anything else) in the reserved range.</param>
    /// <returns>The 32-byte digest.</returns>
    /// <exception cref="ArgumentException"><paramref name="output"/> ends before the exclusion range does.</exception>
    public byte[] ComputeHash(ReadOnlySpan<byte> output)
    {
        if (output.Length < _exclusions[^1].End)
        {
            throw new ArgumentException("The output ends before the end of the exclusion range.", nameof(output));
        }

        return DataHashing.Compute(HashAlgorithmName.SHA256, output, _exclusions);
    }

    /// <summary>Computes the SHA-256 of a stream, from its current position to its end, without the exclusion range.</summary>
    /// <param name="output">The output positioned at its first byte; the offsets are relative to that position.</param>
    /// <returns>The 32-byte digest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be read or ends before the exclusion range does.</exception>
    public byte[] ComputeHash(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(output));
        }

        return DataHashing.Compute(HashAlgorithmName.SHA256, output, _exclusions)
            ?? throw new ArgumentException("The output ends before the end of the exclusion range.", nameof(output));
    }

    /// <summary>Hashes the output, signs the claim and returns the final manifest store (pass 2).</summary>
    /// <param name="output">The whole output, with the placeholder in the reserved range. Its bytes outside the exclusion range must be final.</param>
    /// <returns>The manifest store, exactly <see cref="ReservedSize"/> bytes, to write over the placeholder at <see cref="ManifestOffset"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="output"/> ends before the exclusion range does.</exception>
    /// <exception cref="InvalidOperationException">The manifest does not fit into the reservation, or the signer or the time-stamp client returned something unusable.</exception>
    public byte[] Complete(ReadOnlySpan<byte> output)
    {
        return CompleteWithHash(ComputeHash(output));
    }

    /// <summary>Hashes the output stream, signs the claim and returns the final manifest store (pass 2).</summary>
    /// <param name="output">The whole output positioned at its first byte, with the placeholder in the reserved range.</param>
    /// <returns>The manifest store, exactly <see cref="ReservedSize"/> bytes, to write over the placeholder at <see cref="ManifestOffset"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be read or ends before the exclusion range does.</exception>
    /// <exception cref="InvalidOperationException">The manifest does not fit into the reservation, or the signer or the time-stamp client returned something unusable.</exception>
    public byte[] Complete(Stream output)
    {
        return CompleteWithHash(ComputeHash(output));
    }

    private static void ThrowIfBound(ProvenanceManifest manifest)
    {
        if (manifest.Assertions.Any(static assertion => string.Equals(assertion.Label, AssertionLabel, StringComparison.Ordinal)))
        {
            throw new ArgumentException("The manifest already has a data hash assertion; the binding adds it.", nameof(manifest));
        }
    }

    private byte[] CompleteWithHash(byte[] hash)
    {
        return BuildStore(hash, claim => CoseSign1.SignParts(_signer, claim, _timestampClient));
    }

    private ProvenanceManifest CreateBoundManifest(byte[] hash, int assertionPad)
    {
        return Bind(_manifest, hash, _exclusions, Name, assertionPad);
    }

    /// <summary>Adds the data hash assertion to a manifest, as its last one.</summary>
    /// <param name="manifest">The manifest, which must not have one.</param>
    /// <param name="hash">The SHA-256 of the output without the exclusions.</param>
    /// <param name="exclusions">The ranges that the hash leaves out; none for a manifest that lies outside of its file.</param>
    /// <param name="name">The name of the assertion.</param>
    /// <param name="pad">The number of zero bytes that the assertion has more.</param>
    /// <returns>The manifest with the assertion.</returns>
    /// <exception cref="ArgumentException">The manifest already has a data hash.</exception>
    internal static ProvenanceManifest Bind(ProvenanceManifest manifest, byte[] hash, IReadOnlyList<DataHashRange> exclusions, string name = DefaultName, int pad = 0)
    {
        ThrowIfBound(manifest);
        List<KeyValuePair<string, CborValue>> entries = [];
        if (exclusions.Count > 0)
        {
            entries.Add(new("exclusions", CborValue.CreateArray([.. exclusions.Select(static range => CborValue.CreateTextMap(
                [
                    new("start", CborValue.FromInteger(range.Start)),
                    new("length", CborValue.FromInteger(range.Length)),
                ]))])));
        }

        entries.Add(new("name", CborValue.FromText(name)));
        entries.Add(new("alg", CborValue.FromText(AlgorithmIdentifier)));
        entries.Add(new("hash", CborValue.FromByteString(hash)));
        entries.Add(new("pad", CborValue.FromByteString(new byte[pad])));
        List<ManifestAssertion> assertions = [.. manifest.Assertions, new CborAssertion(AssertionLabel, CborValue.CreateTextMap(entries))];
        return new ProvenanceManifest(manifest.ContentHash.Span, assertions, manifest.Title, manifest.ClaimGenerator);
    }

    /// <summary>
    /// Builds the store and pads it to the reserved size. The signature is built from its parts, so the size is known
    /// before anything is filled in, and the unsigned <c>pad</c> header takes the difference.
    /// </summary>
    private byte[] BuildStore(byte[] hash, Func<byte[], CoseSignatureParts> sign)
    {
        // The store is built more than once, and signing can wait for a time-stamp server in between. A time that went on would change the claim that was signed.
        var clock = new StoppedClock(_timeProvider.GetUtcNow());
        int assertionPad = 0;
        for (int attempt = 0; attempt < MaxFitAttempts; attempt++)
        {
            ProvenanceManifest bound = CreateBoundManifest(hash, assertionPad);
            List<(byte[] Claim, CoseSignatureParts Parts)> signed = [];
            var writer = new ManifestStoreWriter(
                clock,
                claim =>
                {
                    byte[] claimBytes = claim.ToArray();
                    CoseSignatureParts parts = sign(claimBytes);
                    signed.Add((claimBytes, parts));
                    return parts.Encode();
                });
            byte[] store = writer.Write(bound);

            long extra = ReservedSize - store.Length;
            if (extra < 0)
            {
                throw ReservationTooSmall(store.Length);
            }

            if (extra == 0)
            {
                return store;
            }

            if (CoseSignatureParts.TryGetPadLength(extra, out int padLength))
            {
                return Fill(bound, signed, padLength, clock);
            }

            // The pad entry takes 0 or at least 5 bytes, and not every size in between (a 24-byte pad takes 26 bytes). Move a
            // few bytes into the pad field of the assertion, which changes the claim, so the next attempt signs again.
            int shift = 1;
            while (shift <= extra && extra != shift && !CoseSignatureParts.TryGetPadLength(extra - shift, out _))
            {
                shift++;
            }

            if (shift > extra)
            {
                throw ReservationTooSmall(store.Length);
            }

            assertionPad += shift;
        }

        throw new InvalidOperationException("The manifest store could not be fitted exactly into the reserved range; reserve a little more space.");
    }

    private byte[] Fill(ProvenanceManifest bound, List<(byte[] Claim, CoseSignatureParts Parts)> signed, int padLength, StoppedClock clock)
    {
        // Rebuild the store with the signatures that already exist (nothing is signed or time-stamped twice); only the
        // active manifest, the last one signed, gets the pad entry.
        CoseSignatureParts active = signed[^1].Parts;
        var writer = new ManifestStoreWriter(
            clock,
            claim =>
            {
                foreach ((byte[] known, CoseSignatureParts parts) in signed)
                {
                    if (claim.SequenceEqual(known))
                    {
                        return ReferenceEquals(parts, active) ? parts.Encode(padLength) : parts.Encode();
                    }
                }

                throw new InvalidOperationException("The claim changed between the two passes of the store.");
            });
        byte[] store = writer.Write(bound);
        if (store.Length != ReservedSize)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The padded manifest store is {store.Length} bytes, not the reserved {ReservedSize}."));
        }

        return store;
    }

    private sealed class StoppedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }

    private InvalidOperationException ReservationTooSmall(int needed)
    {
        return new InvalidOperationException(
            string.Create(
                CultureInfo.InvariantCulture,
                $"The manifest store needs {needed} bytes but only {ReservedSize} are reserved. Reserve more space for the manifest (C2PA suggests starting with 25 KiB), or shorten the certificate chain or the assertions."));
    }
}
