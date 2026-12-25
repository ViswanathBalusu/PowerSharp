// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace PowerSharp.Security.OpenPgp;

/// <summary>The public-key algorithms of RFC 9580 section 9.1 that encrypt session keys here.</summary>
internal enum OpenPgpKeyAlgorithm
{
    /// <summary>RSA for signatures and encryption.</summary>
    Rsa = 1,

    /// <summary>RSA for encryption only, which old keys name.</summary>
    RsaEncryptOnly = 2,

    /// <summary>Elliptic-curve Diffie-Hellman.</summary>
    Ecdh = 18,
}

/// <summary>
/// A version 4 public key or subkey (RFC 9580 section 5.5.2) of an algorithm that encrypts: RSA, or ECDH on a NIST or Brainpool curve. Curve25519 and Curve448 have
/// no implementation in the framework and are not read.
/// </summary>
internal sealed class OpenPgpKeyPacket
{
    /// <summary>The size of a key ID: 8 octets.</summary>
    internal const int KeyIdBytes = 8;

    private const int Version4 = 4;

    private OpenPgpKeyPacket(OpenPgpKeyAlgorithm algorithm, uint created, byte[] fingerprint)
    {
        Algorithm = algorithm;
        Created = created;
        Fingerprint = fingerprint;
    }

    /// <summary>Gets the algorithm.</summary>
    internal OpenPgpKeyAlgorithm Algorithm { get; }

    /// <summary>Gets when the key was made, in seconds since 1970.</summary>
    internal uint Created { get; }

    /// <summary>Gets the fingerprint: 20 octets (section 5.5.4.2).</summary>
    internal byte[] Fingerprint { get; }

    /// <summary>Gets the key ID: the last 8 octets of the fingerprint.</summary>
    internal ReadOnlySpan<byte> KeyId => Fingerprint.AsSpan(Fingerprint.Length - KeyIdBytes);

    /// <summary>Gets the RSA public key, or <see langword="null"/>.</summary>
    internal RSAParameters? Rsa { get; private init; }

    /// <summary>Gets the ECDH public key, or <see langword="null"/>.</summary>
    internal ECParameters? Ecdh { get; private init; }

    /// <summary>Gets the octets of the object identifier of the curve.</summary>
    internal byte[] CurveOid { get; private init; } = [];

    /// <summary>Gets the hash of the key derivation of an ECDH key.</summary>
    internal HashAlgorithmName DerivationHash { get; private init; }

    /// <summary>Gets the number of the hash in <see cref="DerivationHash"/> (section 9.5).</summary>
    internal byte DerivationHashId { get; private init; }

    /// <summary>Gets the number of the cipher that wraps the session key of an ECDH key (section 9.3): 7, 8 or 9.</summary>
    internal byte WrapCipherId { get; private init; }

    /// <summary>Gets the size in octets of an AES key by the number of the cipher (section 9.3), or 0 for another cipher.</summary>
    /// <param name="cipher">The number.</param>
    /// <returns>16, 24, 32 or 0.</returns>
    internal static int AesKeyBytes(byte cipher)
    {
        return cipher switch { 7 => 16, 8 => 24, 9 => 32, _ => 0 };
    }

    /// <summary>Reads a public key packet.</summary>
    /// <param name="body">The body of the packet.</param>
    /// <returns>The key, or <see langword="null"/> when it is damaged or is not one of the supported keys.</returns>
    internal static OpenPgpKeyPacket? TryParse(ReadOnlySpan<byte> body)
    {
        var reader = new OpenPgpPacketReader(body);
        if (!reader.TryReadByte(out byte version) || version != Version4 || body.Length > ushort.MaxValue || !reader.TryReadNumber(4, out uint created) || !reader.TryReadByte(out byte algorithm))
        {
            return null;
        }

        return (OpenPgpKeyAlgorithm)algorithm switch
        {
            OpenPgpKeyAlgorithm.Rsa or OpenPgpKeyAlgorithm.RsaEncryptOnly => ParseRsa(reader, (OpenPgpKeyAlgorithm)algorithm, created, body),
            OpenPgpKeyAlgorithm.Ecdh => ParseEcdh(reader, created, body),
            _ => null,
        };
    }

    /// <summary>Tells whether an RSA or ECDH key of the framework is this key.</summary>
    /// <param name="key">The key; only its public part is read.</param>
    /// <returns><see langword="true"/> when the public parts are the same.</returns>
    internal bool Matches(AsymmetricAlgorithm key)
    {
        if (key is RSA rsa && Rsa is { } own)
        {
            RSAParameters other = rsa.ExportParameters(includePrivateParameters: false);
            return CryptographicOperations.FixedTimeEquals(other.Modulus, own.Modulus) && CryptographicOperations.FixedTimeEquals(other.Exponent, own.Exponent);
        }

        if (key is ECDiffieHellman ecdh && Ecdh is { } point)
        {
            using ECDiffieHellmanPublicKey publicKey = ecdh.PublicKey;
            ECParameters other = publicKey.ExportParameters();
            return CryptographicOperations.FixedTimeEquals(other.Q.X, point.Q.X) && CryptographicOperations.FixedTimeEquals(other.Q.Y, point.Q.Y);
        }

        return false;
    }

    /// <summary>Reads a point in the uncompressed form (section 11.2.1): 4, then the coordinates.</summary>
    /// <param name="value">The octets.</param>
    /// <param name="coordinateBytes">The size of a coordinate.</param>
    /// <returns>The point, or <see langword="null"/> when it has another form or size.</returns>
    internal static ECPoint? ParsePoint(ReadOnlySpan<byte> value, int coordinateBytes)
    {
        return value.Length == (2 * coordinateBytes) + 1 && value[0] == 4
            ? new ECPoint { X = value.Slice(1, coordinateBytes).ToArray(), Y = value[(coordinateBytes + 1)..].ToArray() }
            : null;
    }

    // Section 5.5.5.1: the modulus and the exponent.
    private static OpenPgpKeyPacket? ParseRsa(OpenPgpPacketReader reader, OpenPgpKeyAlgorithm algorithm, uint created, ReadOnlySpan<byte> body)
    {
        return reader.TryReadInteger(out ReadOnlySpan<byte> modulus) && reader.TryReadInteger(out ReadOnlySpan<byte> exponent) && !modulus.IsEmpty && !exponent.IsEmpty
            ? new OpenPgpKeyPacket(algorithm, created, ComputeFingerprint(body))
            {
                Rsa = new RSAParameters { Modulus = modulus.ToArray(), Exponent = exponent.ToArray() },
            }
            : null;
    }

    // Section 5.5.5.6: the object identifier of the curve, the point, and the hash and the cipher of the key derivation.
    private static OpenPgpKeyPacket? ParseEcdh(OpenPgpPacketReader reader, uint created, ReadOnlySpan<byte> body)
    {
        if (!reader.TryReadByte(out byte size) || !reader.TryTake(size, out ReadOnlySpan<byte> oid) || FindCurve(oid) is not { } curve
            || !reader.TryReadInteger(out ReadOnlySpan<byte> encoded) || ParsePoint(encoded, curve.CoordinateBytes) is not { } point
            || !reader.TryReadByte(out byte derivation) || derivation != 3 || !reader.TryReadByte(out byte reserved) || reserved != 1
            || !reader.TryReadByte(out byte hash) || !reader.TryReadByte(out byte cipher) || AesKeyBytes(cipher) == 0 || FindHash(hash) is not { } name)
        {
            return null;
        }

        return new OpenPgpKeyPacket(OpenPgpKeyAlgorithm.Ecdh, created, ComputeFingerprint(body))
        {
            Ecdh = new ECParameters { Curve = ECCurve.CreateFromValue(curve.Oid), Q = point },
            CurveOid = oid.ToArray(),
            DerivationHash = name,
            DerivationHashId = hash,
            WrapCipherId = cipher,
        };
    }

    // Section 5.5.4.2: SHA-1 of 0x99, the length in two octets and the body of the packet.
    private static byte[] ComputeFingerprint(ReadOnlySpan<byte> body)
    {
#pragma warning disable CA5350 // The format defines the name of a version 4 key as its SHA-1; it protects nothing.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
#pragma warning restore CA5350
        hash.AppendData([0x99, (byte)(body.Length >> 8), (byte)body.Length]);
        hash.AppendData(body);
        return hash.GetHashAndReset();
    }

    // Section 9.5; the derivation needs SHA-256 or a stronger hash (section 11.4).
    private static HashAlgorithmName? FindHash(byte id)
    {
        return id switch { 8 => HashAlgorithmName.SHA256, 9 => HashAlgorithmName.SHA384, 10 => HashAlgorithmName.SHA512, _ => null };
    }

    // Section 9.2.
    private static (string Oid, int CoordinateBytes)? FindCurve(ReadOnlySpan<byte> oid)
    {
        return Convert.ToHexString(oid) switch
        {
            "2A8648CE3D030107" => ("1.2.840.10045.3.1.7", 32),
            "2B81040022" => ("1.3.132.0.34", 48),
            "2B81040023" => ("1.3.132.0.35", 66),
            "2B2403030208010107" => ("1.3.36.3.3.2.8.1.1.7", 32),
            "2B240303020801010B" => ("1.3.36.3.3.2.8.1.1.11", 48),
            "2B240303020801010D" => ("1.3.36.3.3.2.8.1.1.13", 64),
            _ => null,
        };
    }
}
