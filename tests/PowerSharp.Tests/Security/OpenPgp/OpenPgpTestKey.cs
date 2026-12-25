// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Security;
using PowerSharp.Security.OpenPgp;

namespace PowerSharp.Tests.Security.OpenPgp;

/// <summary>
/// An OpenPGP key that a test makes for itself: a primary key that only signs and a subkey for encryption. The signatures have the fields that say what a key is for, and no
/// signature value, because the library leaves the check of the key to the caller.
/// </summary>
internal sealed class OpenPgpTestKey : IDisposable
{
    private readonly RSA _primary = RSA.Create(2048);

    private OpenPgpTestKey(AsymmetricAlgorithm key, uint created, byte flags, uint lifetime, bool isRevoked)
    {
        PrivateKey = key;
        using var stream = new MemoryStream();
        OpenPgpPacketWriter.WritePacket(stream, OpenPgpPacketType.PublicKey, KeyBody(_primary, created));
        OpenPgpPacketWriter.WritePacket(stream, 13, "test"u8);
        OpenPgpPacketWriter.WritePacket(stream, OpenPgpPacketType.Signature, SignatureBody(0x13, created, flags: 3, lifetime: 0));
        OpenPgpPacketWriter.WritePacket(stream, OpenPgpPacketType.PublicSubkey, KeyBody(key, created));
        OpenPgpPacketWriter.WritePacket(stream, OpenPgpPacketType.Signature, SignatureBody(0x18, created, flags, lifetime));
        if (isRevoked)
        {
            OpenPgpPacketWriter.WritePacket(stream, OpenPgpPacketType.Signature, SignatureBody(0x28, created, flags: null, lifetime: 0));
        }

        PublicKey = stream.ToArray();
    }

    /// <summary>Gets the public key as a program exports it.</summary>
    internal byte[] PublicKey { get; }

    /// <summary>Gets the private key of the subkey.</summary>
    internal AsymmetricAlgorithm PrivateKey { get; }

    /// <summary>Gets the key for a load.</summary>
    internal OpenPgpPrivateKey ForLoad => new(PublicKey, PrivateKey);

    /// <summary>Gets the key for a save.</summary>
    internal OpenPgpRecipient ForSave => OpenPgpRecipient.FromPublicKey(PublicKey);

    /// <summary>Makes a key.</summary>
    /// <param name="kind">"rsa" or the name of a NIST curve.</param>
    /// <param name="flags">What the subkey is for (RFC 9580 section 5.2.3.29).</param>
    /// <param name="lifetime">How many seconds the subkey is valid, or 0 for ever.</param>
    /// <param name="isRevoked">Whether the subkey is revoked.</param>
    /// <returns>The key.</returns>
    internal static OpenPgpTestKey Create(string kind = "nistP256", byte flags = 0x0C, uint lifetime = 0, bool isRevoked = false)
    {
        AsymmetricAlgorithm key = kind == "rsa" ? RSA.Create(2048) : ECDiffieHellman.Create(ECCurve.CreateFromFriendlyName(kind));
        return new OpenPgpTestKey(key, created: 1_767_225_600, flags, lifetime, isRevoked);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _primary.Dispose();
        PrivateKey.Dispose();
    }

    private static byte[] KeyBody(AsymmetricAlgorithm key, uint created)
    {
        using var stream = new MemoryStream();
        stream.WriteByte(4);
        stream.Write(Number(created));
        if (key is RSA rsa)
        {
            RSAParameters parameters = rsa.ExportParameters(includePrivateParameters: false);
            stream.WriteByte(1);
            OpenPgpPacketWriter.WriteInteger(stream, parameters.Modulus);
            OpenPgpPacketWriter.WriteInteger(stream, parameters.Exponent);
            return stream.ToArray();
        }

        ECParameters point = ((ECDiffieHellman)key).ExportParameters(includePrivateParameters: false);
        (byte[] oid, byte hash, byte cipher) = point.Q.X!.Length switch
        {
            32 => ((byte[])[0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07], (byte)8, (byte)7),
            48 => ([0x2B, 0x81, 0x04, 0x00, 0x22], (byte)9, (byte)8),
            _ => ([0x2B, 0x81, 0x04, 0x00, 0x23], (byte)10, (byte)9),
        };
        stream.WriteByte(18);
        stream.WriteByte((byte)oid.Length);
        stream.Write(oid);
        OpenPgpPacketWriter.WriteInteger(stream, [4, .. point.Q.X!, .. point.Q.Y!]);
        stream.Write([3, 1, hash, cipher]);
        return stream.ToArray();
    }

    private static byte[] SignatureBody(byte type, uint created, byte? flags, uint lifetime)
    {
        byte[] hashed =
        [
            5, 2, .. Number(created),
            .. (byte[])(flags is { } value ? [2, 27, value] : []),
            .. (byte[])(lifetime != 0 ? [5, 9, .. Number(lifetime)] : []),
        ];
        return [4, type, 1, 8, 0, (byte)hashed.Length, .. hashed, 0, 0, 0, 0];
    }

    private static byte[] Number(uint value)
    {
        byte[] octets = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(octets, value);
        return octets;
    }
}
