// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using PowerSharp.Security.OpenPgp;

namespace PowerSharp.Security;

/// <summary>
/// A private key that opens OpenDocument presentations which are encrypted to an OpenPGP key (FR-ODP-349). See
/// <see cref="Formats.Odf.OdpLoadOptions.OpenPgpKeys"/>.
/// </summary>
/// <remarks>The private key stays the caller's: the library uses it while a document loads, never exports it and does not dispose it.</remarks>
public sealed class OpenPgpPrivateKey
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="publicKey">
    /// The public key in binary form as OpenPGP programs export it. The private key belongs to it or to one of its subkeys, and the ID and the parameters of the key come from there.
    /// </param>
    /// <param name="privateKey">The private key: <see cref="RSA"/> or <see cref="ECDiffieHellman"/>. It can be one that a device or a key store holds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="privateKey"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The data is not a public key, or the private key belongs to none of its keys that encrypt with RSA, or with ECDH and a NIST or Brainpool curve.
    /// </exception>
    public OpenPgpPrivateKey(ReadOnlySpan<byte> publicKey, AsymmetricAlgorithm privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        PrivateKey = privateKey;
        var reader = new OpenPgpPacketReader(publicKey);
        while (reader.TryRead(out int type, out ReadOnlySpan<byte> body))
        {
            if (type is OpenPgpPacketType.PublicKey or OpenPgpPacketType.PublicSubkey && OpenPgpKeyPacket.TryParse(body) is { } key && key.Matches(privateKey))
            {
                Key = key;
                KeyId = Convert.ToHexString(key.KeyId);
                return;
            }
        }

        throw new ArgumentException("The private key belongs to none of the encryption keys in the OpenPGP public key.", nameof(privateKey));
    }

    /// <summary>Gets the ID of the key or subkey that the private key belongs to: 16 hexadecimal digits.</summary>
    public string KeyId { get; }

    /// <summary>Gets the public part.</summary>
    internal OpenPgpKeyPacket Key { get; }

    /// <summary>Gets the private key.</summary>
    internal AsymmetricAlgorithm PrivateKey { get; }
}
