// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Security.OpenPgp;

namespace PowerSharp.Security;

/// <summary>
/// Someone who can open an encrypted OpenDocument presentation with an OpenPGP private key (FR-ODP-349): the public key that a save encrypts the session key of the
/// package to. See <see cref="Formats.Odf.OdfEncryptionOptions.OpenPgpRecipients"/>.
/// </summary>
/// <remarks>
/// The key comes from the caller, who has checked that it belongs to the recipient: the library reads what the key says about its use, its expiry and its
/// revocation, but does not verify the signatures of the key and asks no key server.
/// </remarks>
public sealed class OpenPgpRecipient
{
    private const int FlagsSubpacket = 27;
    private const int ExpirySubpacket = 9;
    private const int CreationSubpacket = 2;
    private const int EncryptionFlags = 0x0C;

    private OpenPgpRecipient(OpenPgpKeyPacket key, DateTimeOffset? expires)
    {
        Key = key;
        ExpiresAt = expires;
        KeyId = Convert.ToHexString(key.KeyId);
    }

    /// <summary>Gets the ID of the key that the session key is encrypted to: 16 hexadecimal digits. It is often that of a subkey.</summary>
    public string KeyId { get; }

    /// <summary>Gets when the key expires, or <see langword="null"/> when it does not. A save after this time refuses the recipient.</summary>
    public DateTimeOffset? ExpiresAt { get; }

    /// <summary>Gets the key.</summary>
    internal OpenPgpKeyPacket Key { get; }

    /// <summary>
    /// Reads the public key of a recipient and chooses the key in it that encrypts: the newest subkey that is meant for encryption and is not revoked, or the primary key
    /// when no subkey is.
    /// </summary>
    /// <param name="publicKey">The key in binary form as OpenPGP programs export it, with its user IDs, subkeys and signatures (a transferable public key, RFC 9580 section 10.1).</param>
    /// <returns>The recipient.</returns>
    /// <exception cref="ArgumentException">
    /// The data is not a public key, is revoked, or has no key for encryption of a supported kind: RSA, or ECDH with a NIST or Brainpool curve. Curve25519 is not supported.
    /// </exception>
    public static OpenPgpRecipient FromPublicKey(ReadOnlySpan<byte> publicKey)
    {
        var reader = new OpenPgpPacketReader(publicKey);
        Candidate? primary = null;
        Candidate? current = null;
        Candidate? best = null;
        while (reader.TryRead(out int type, out ReadOnlySpan<byte> body))
        {
            if (type is OpenPgpPacketType.PublicKey or OpenPgpPacketType.PublicSubkey)
            {
                if ((primary is null) != (type == OpenPgpPacketType.PublicKey))
                {
                    throw new ArgumentException("The data is not one OpenPGP public key with its subkeys.", nameof(publicKey));
                }

                best = Better(best, current, primary);
                current = new Candidate(OpenPgpKeyPacket.TryParse(body));
                primary ??= current;
            }
            else if (type == OpenPgpPacketType.Signature)
            {
                current?.Apply(body, isPrimary: ReferenceEquals(current, primary));
            }
        }

        if (primary is null || !reader.IsAtEnd)
        {
            throw new ArgumentException("The data is not an OpenPGP public key in binary form.", nameof(publicKey));
        }

        best = Better(best, current, primary);
        if (primary.IsRevoked)
        {
            throw new ArgumentException("The OpenPGP key is revoked.", nameof(publicKey));
        }

        Candidate chosen = best ?? (primary.CanEncrypt ? primary : throw new ArgumentException("The OpenPGP key has no key for encryption of a supported kind (RSA, or ECDH with a NIST or Brainpool curve).", nameof(publicKey)));

        // A subkey is of no use after its primary key expired.
        DateTimeOffset? expires = chosen.Expires is { } own && primary.Expires is { } outer ? (own < outer ? own : outer) : chosen.Expires ?? primary.Expires;
        return new OpenPgpRecipient(chosen.Key!, expires);
    }

    private static Candidate? Better(Candidate? best, Candidate? next, Candidate? primary)
    {
        return next is not null && !ReferenceEquals(next, primary) && next.CanEncrypt && (best is null || next.Key!.Created >= best.Key!.Created) ? next : best;
    }

    /// <summary>A key and what the newest of its signatures says about it.</summary>
    private sealed class Candidate(OpenPgpKeyPacket? key)
    {
        private uint _signed;
        private bool _isDescribed;
        private byte? _flags;
        private uint _lifetime;

        internal OpenPgpKeyPacket? Key { get; } = key;

        internal bool IsRevoked { get; private set; }

        // A key that says nothing about its use may encrypt; a subkey needs the signature that binds it.
        internal bool CanEncrypt => Key is not null && !IsRevoked && _isDescribed && (_flags is null || (_flags & EncryptionFlags) != 0);

        internal DateTimeOffset? Expires => Key is not null && _lifetime != 0 ? DateTimeOffset.FromUnixTimeSeconds((long)Key.Created + _lifetime) : null;

        // Section 5.2.3: the version, the type, the algorithms and the hashed subpackets of a signature.
        internal void Apply(ReadOnlySpan<byte> signature, bool isPrimary)
        {
            var reader = new OpenPgpPacketReader(signature);
            if (!reader.TryReadByte(out byte version) || version != 4 || !reader.TryReadByte(out byte type) || !reader.TryTake(2, out _)
                || !reader.TryReadNumber(2, out uint length) || !reader.TryTake(length, out ReadOnlySpan<byte> hashed))
            {
                return;
            }

            if (type == (isPrimary ? 0x20 : 0x28))
            {
                IsRevoked = true;
                return;
            }

            if (isPrimary ? type is not ((>= 0x10 and <= 0x13) or 0x1F) : type != 0x18)
            {
                return;
            }

            uint created = 0;
            uint lifetime = 0;
            byte? flags = null;
            var subpackets = new OpenPgpPacketReader(hashed);
            while (subpackets.TryReadSubpacket(out ReadOnlySpan<byte> subpacket))
            {
                ReadOnlySpan<byte> value = subpacket[1..];
                switch (subpacket[0] & 0x7F)
                {
                    case CreationSubpacket when value.Length == 4:
                        created = BinaryPrimitives.ReadUInt32BigEndian(value);
                        break;
                    case ExpirySubpacket when value.Length == 4:
                        lifetime = BinaryPrimitives.ReadUInt32BigEndian(value);
                        break;
                    case FlagsSubpacket:
                        flags = value.IsEmpty ? (byte)0 : value[0];
                        break;
                }
            }

            // Certifications of other people say nothing about the use of the key, so a signature without flags does not replace one with them.
            if (_isDescribed && (created < _signed || (flags is null && _flags is not null)))
            {
                return;
            }

            (_isDescribed, _signed, _flags, _lifetime) = (true, created, flags, lifetime);
        }
    }
}
