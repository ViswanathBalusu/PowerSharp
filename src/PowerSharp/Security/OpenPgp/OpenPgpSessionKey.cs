// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Xml;

namespace PowerSharp.Security.OpenPgp;

/// <summary>What came of opening an OpenPGP message.</summary>
internal enum OpenPgpStatus
{
    /// <summary>The message was opened and its integrity code is right.</summary>
    Opened,

    /// <summary>None of the keys is a recipient of the message.</summary>
    NoKey,

    /// <summary>The message is damaged, or the key does not open it. Nothing says which, because the difference would help someone who sends altered messages.</summary>
    Damaged,

    /// <summary>The message uses a version or an algorithm that is not implemented.</summary>
    Unsupported,
}

/// <summary>
/// Encrypts a short secret, the session key of a package, to an OpenPGP public key and opens it with the private one (RFC 9580; FR-ODP-349).
/// </summary>
/// <remarks>
/// <para>
/// What is written is a version 3 public-key encrypted session key (section 5.1.1) for RSA (section 5.1.3) or ECDH (sections 5.1.5 and 11.5), and a literal data packet in
/// version 1 integrity protected data (section 5.13.1) with AES-256. The same is read, with AES of any size and with the compression that producers add (section 5.6).
/// Version 2 integrity protected data and encrypted data without an integrity code are not read.
/// </para>
/// <para>
/// All ciphers, hashes and key agreements are those of the framework; the wrapping of RFC 3394 is that of its XML encryption.
/// </para>
/// </remarks>
internal static class OpenPgpSessionKey
{
    /// <summary>The largest secret that is read: a session key has 32 octets, so there is room for whatever else a producer adds.</summary>
    internal const int MaxSecretBytes = 256;

    private const byte SessionKeyVersion = 3;
    private const byte DataVersion = 1;
    private const byte Aes256 = 9;
    private const int BlockBytes = 16;
    private const int IntegrityBytes = 22;
    private const int FeedbackBits = 128;

    // Section 11.5: the text that names an anonymous sender, 20 octets.
    private static ReadOnlySpan<byte> AnonymousSender => "Anonymous Sender    "u8;

    /// <summary>Encrypts a secret to a recipient.</summary>
    /// <param name="secret">The secret.</param>
    /// <param name="recipient">The public key.</param>
    /// <returns>The OpenPGP message.</returns>
    internal static byte[] Encrypt(ReadOnlySpan<byte> secret, OpenPgpKeyPacket recipient)
    {
        byte[] key = RandomSource.GetBytes(RandomSource.System, AesBytes(Aes256));
        byte[] encoded = EncodeKey(Aes256, key);
        try
        {
            using var packet = new MemoryStream();
            packet.WriteByte(SessionKeyVersion);
            packet.Write(recipient.KeyId);
            packet.WriteByte((byte)recipient.Algorithm);
            if (recipient.Rsa is { } rsa)
            {
                using var algorithm = RSA.Create(rsa);
                OpenPgpPacketWriter.WriteInteger(packet, algorithm.Encrypt(encoded, RSAEncryptionPadding.Pkcs1));
            }
            else
            {
                WriteWrapped(packet, encoded, recipient);
            }

            using var message = new MemoryStream();
            OpenPgpPacketWriter.WritePacket(message, OpenPgpPacketType.PublicKeyEncryptedSessionKey, packet.ToArray());
            OpenPgpPacketWriter.WritePacket(message, OpenPgpPacketType.IntegrityProtectedData, Protect(secret, key));
            return message.ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(encoded);
        }
    }

    /// <summary>Opens a message with one of a number of private keys.</summary>
    /// <param name="message">The OpenPGP message in binary form.</param>
    /// <param name="keys">The keys that the caller has.</param>
    /// <param name="secret">The secret, which the caller clears; empty unless the result is <see cref="OpenPgpStatus.Opened"/>.</param>
    /// <returns>What came of it.</returns>
    internal static OpenPgpStatus TryDecrypt(ReadOnlySpan<byte> message, IReadOnlyList<OpenPgpPrivateKey> keys, out byte[] secret)
    {
        secret = [];
        var reader = new OpenPgpPacketReader(message);
        var sessionKeys = new List<byte[]>();
        bool unknownVersion = false;
        try
        {
            bool isRecipient = false;
            while (reader.TryRead(out int type, out ReadOnlySpan<byte> body))
            {
                switch (type)
                {
                    case OpenPgpPacketType.PublicKeyEncryptedSessionKey when body.Length > 0 && body[0] != SessionKeyVersion:
                        unknownVersion = true;
                        break;
                    case OpenPgpPacketType.PublicKeyEncryptedSessionKey:
                        isRecipient |= Unwrap(body, keys, sessionKeys);
                        break;
                    case OpenPgpPacketType.IntegrityProtectedData when body.Length > 0 && body[0] == DataVersion:
                        return !isRecipient ? (unknownVersion ? OpenPgpStatus.Unsupported : OpenPgpStatus.NoKey) : Open(body[1..], sessionKeys, out secret);
                    case OpenPgpPacketType.Marker or OpenPgpPacketType.Padding:
                        break;
                    default:
                        // Another encryption of the data, or something that is no encrypted message.
                        return OpenPgpStatus.Unsupported;
                }
            }

            return OpenPgpStatus.Damaged;
        }
        finally
        {
            foreach (byte[] key in sessionKeys)
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
    }

    // Section 5.1.1: the version, the ID of the key (zero when the recipient stays unnamed), the algorithm and the encrypted key. Returns whether one of the keys is
    // meant; what it opens is added to the list, as the number of the cipher and the key.
    private static bool Unwrap(ReadOnlySpan<byte> body, IReadOnlyList<OpenPgpPrivateKey> keys, List<byte[]> found)
    {
        const int Head = 2 + OpenPgpKeyPacket.KeyIdBytes;
        if (body.Length < Head)
        {
            return false;
        }

        ReadOnlySpan<byte> id = body.Slice(1, OpenPgpKeyPacket.KeyIdBytes);
        bool unnamed = !id.ContainsAnyExcept((byte)0);
        bool isEcdh = body[Head - 1] == (byte)OpenPgpKeyAlgorithm.Ecdh;
        if (!isEcdh && body[Head - 1] is not ((byte)OpenPgpKeyAlgorithm.Rsa or (byte)OpenPgpKeyAlgorithm.RsaEncryptOnly))
        {
            return false;
        }

        bool isRecipient = false;
        foreach (OpenPgpPrivateKey candidate in keys)
        {
            if ((!unnamed && !CryptographicOperations.FixedTimeEquals(id, candidate.Key.KeyId)) || isEcdh != candidate.Key.Ecdh.HasValue)
            {
                continue;
            }

            isRecipient = true;
            byte[]? encoded = null;
            try
            {
                encoded = isEcdh ? UnwrapEcdh(body[Head..], candidate) : DecryptRsa(body[Head..], candidate);
                if (encoded is not null && DecodeKey(encoded, isPadded: isEcdh) is { } key)
                {
                    found.Add(key);
                }
            }
            catch (CryptographicException)
            {
                // The key does not open it; the caller learns only that the message as a whole was not opened.
            }
            finally
            {
                CryptographicOperations.ZeroMemory(encoded);
            }
        }

        return isRecipient;
    }

    private static byte[]? DecryptRsa(ReadOnlySpan<byte> values, OpenPgpPrivateKey key)
    {
        var reader = new OpenPgpPacketReader(values);
        var rsa = (RSA)key.PrivateKey;
        int size = (rsa.KeySize + 7) / 8;
        if (!reader.TryReadInteger(out ReadOnlySpan<byte> encrypted) || encrypted.Length > size)
        {
            return null;
        }

        // The integer lost its leading zeros, which the decryption needs.
        byte[] block = new byte[size];
        encrypted.CopyTo(block.AsSpan(size - encrypted.Length));
        return rsa.Decrypt(block, RSAEncryptionPadding.Pkcs1);
    }

    // Section 11.5: the point of the sender, then the wrapped key with its size in one octet.
    private static byte[]? UnwrapEcdh(ReadOnlySpan<byte> values, OpenPgpPrivateKey key)
    {
        var reader = new OpenPgpPacketReader(values);
        ECParameters own = key.Key.Ecdh!.Value;
        if (!reader.TryReadInteger(out ReadOnlySpan<byte> encoded) || OpenPgpKeyPacket.ParsePoint(encoded, own.Q.X!.Length) is not { } point
            || !reader.TryReadByte(out byte size) || !reader.TryTake(size, out ReadOnlySpan<byte> wrapped) || size < 24 || size % 8 != 0)
        {
            return null;
        }

        using ECDiffieHellman? sender = CreateSender(own.Curve, point);
        if (sender is null)
        {
            return null;
        }

        using ECDiffieHellmanPublicKey senderKey = sender.PublicKey;
        using Aes wrap = CreateWrapCipher((ECDiffieHellman)key.PrivateKey, senderKey, key.Key);
        return Unwrap(wrapped.ToArray(), wrap);
    }

    // Windows says of a point beside the curve that the platform does not support the curve. It does: the key of the recipient is on it.
    private static ECDiffieHellman? CreateSender(ECCurve curve, ECPoint point)
    {
        try
        {
            return ECDiffieHellman.Create(new ECParameters { Curve = curve, Q = point });
        }
        catch (PlatformNotSupportedException exception) when (exception.InnerException is CryptographicException)
        {
            return null;
        }
    }

    private static void WriteWrapped(MemoryStream packet, byte[] encoded, OpenPgpKeyPacket recipient)
    {
        ECParameters target = recipient.Ecdh!.Value;
        using var ephemeral = ECDiffieHellman.Create(target.Curve);
        using var receiver = ECDiffieHellman.Create(target);
        using ECDiffieHellmanPublicKey receiverKey = receiver.PublicKey;
        using ECDiffieHellmanPublicKey ownKey = ephemeral.PublicKey;
        ECPoint point = ownKey.ExportParameters().Q;
        OpenPgpPacketWriter.WriteInteger(packet, [4, .. point.X!, .. point.Y!]);

        // The padding of section 11.5 fills the last 8 octets with the number of octets that it adds.
        int padding = 8 - (encoded.Length % 8);
        byte[] padded = new byte[encoded.Length + padding];
        try
        {
            encoded.CopyTo(padded, 0);
            padded.AsSpan(encoded.Length).Fill((byte)padding);
            using Aes wrap = CreateWrapCipher(ephemeral, receiverKey, recipient);
            byte[] wrapped = Wrap(padded, wrap);
            packet.WriteByte((byte)wrapped.Length);
            packet.Write(wrapped);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(padded);
        }
    }

    // Section 11.4: the hash of the number 1, the shared secret and the parameters, which are the curve, the algorithm, the hash and the cipher of the key, the text for
    // an anonymous sender and the fingerprint of the recipient.
    private static Aes CreateWrapCipher(ECDiffieHellman own, ECDiffieHellmanPublicKey other, OpenPgpKeyPacket recipient)
    {
        byte[] shared = own.DeriveRawSecretAgreement(other);
        byte[] derived = [];
        try
        {
            using var hash = IncrementalHash.CreateHash(recipient.DerivationHash);
            hash.AppendData([0, 0, 0, 1]);
            hash.AppendData(shared);
            hash.AppendData([(byte)recipient.CurveOid.Length]);
            hash.AppendData(recipient.CurveOid);
            hash.AppendData([(byte)OpenPgpKeyAlgorithm.Ecdh, 3, 1, recipient.DerivationHashId, recipient.WrapCipherId]);
            hash.AppendData(AnonymousSender);
            hash.AppendData(recipient.Fingerprint);
            derived = hash.GetHashAndReset();
            var cipher = Aes.Create();
            cipher.SetKey(derived.AsSpan(0, AesBytes(recipient.WrapCipherId)));
            return cipher;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(shared);
            CryptographicOperations.ZeroMemory(derived);
        }
    }

    // Sections 5.1.3 and 11.5: the number of the cipher, the key and the sum of its octets.
    private static byte[] EncodeKey(byte cipher, ReadOnlySpan<byte> key)
    {
        byte[] encoded = new byte[key.Length + 3];
        encoded[0] = cipher;
        key.CopyTo(encoded.AsSpan(1));
        BinaryPrimitives.WriteUInt16BigEndian(encoded.AsSpan(key.Length + 1), Sum(key));
        return encoded;
    }

    private static byte[]? DecodeKey(ReadOnlySpan<byte> encoded, bool isPadded)
    {
        if (isPadded)
        {
            int padding = encoded.IsEmpty ? 0 : encoded[^1];
            if (padding == 0 || padding > encoded.Length || encoded[^padding..].ContainsAnyExcept((byte)padding))
            {
                return null;
            }

            encoded = encoded[..^padding];
        }

        int size = encoded.IsEmpty ? 0 : OpenPgpKeyPacket.AesKeyBytes(encoded[0]);
        return size != 0 && encoded.Length == size + 3 && BinaryPrimitives.ReadUInt16BigEndian(encoded[(size + 1)..]) == Sum(encoded.Slice(1, size))
            ? encoded.Slice(1, size).ToArray()
            : null;
    }

    private static ushort Sum(ReadOnlySpan<byte> key)
    {
        int sum = 0;
        foreach (byte octet in key)
        {
            sum += octet;
        }

        return (ushort)sum;
    }

    // Section 5.13.1: a random block whose last two octets are repeated, the literal data, and the SHA-1 of all of it and of the header of its own packet.
    private static byte[] Protect(ReadOnlySpan<byte> secret, byte[] key)
    {
        using var plain = new MemoryStream();
        byte[] prefix = RandomSource.GetBytes(RandomSource.System, BlockBytes);
        plain.Write(prefix);
        plain.Write(prefix.AsSpan(BlockBytes - 2));

        // Section 5.9: binary data without a name and a date.
        byte[] literal = [(byte)'b', 0, 0, 0, 0, 0, .. secret];
        OpenPgpPacketWriter.WritePacket(plain, OpenPgpPacketType.LiteralData, literal);
        plain.Write([0xD3, 0x14]);
        plain.Write(HashIntegrity(plain.GetBuffer().AsSpan(0, (int)plain.Length)));
        byte[] data = plain.ToArray();
        try
        {
            return [DataVersion, .. Transform(data, key, encrypt: true)];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain.GetBuffer());
            CryptographicOperations.ZeroMemory(literal);
            CryptographicOperations.ZeroMemory(data);
        }
    }

    private static OpenPgpStatus Open(ReadOnlySpan<byte> encrypted, List<byte[]> sessionKeys, out byte[] secret)
    {
        secret = [];
        if (encrypted.Length < BlockBytes + 2 + IntegrityBytes)
        {
            return OpenPgpStatus.Damaged;
        }

        foreach (byte[] key in sessionKeys)
        {
            byte[] plain = Transform(encrypted, key, encrypt: false);
            try
            {
                ReadOnlySpan<byte> integrity = plain.AsSpan(plain.Length - IntegrityBytes);
                if (integrity[0] == 0xD3 && integrity[1] == 0x14
                    && CryptographicOperations.FixedTimeEquals(HashIntegrity(plain.AsSpan(0, plain.Length - IntegrityBytes + 2)), integrity[2..]))
                {
                    return ReadLiteral(plain.AsSpan((BlockBytes + 2)..^IntegrityBytes), isCompressed: false, out secret);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }

        return OpenPgpStatus.Damaged;
    }

    private static byte[] HashIntegrity(ReadOnlySpan<byte> data)
    {
#pragma warning disable CA5350 // Version 1 integrity protected data is defined with SHA-1 (section 5.13.1), and is what every OpenPGP program reads.
        return SHA1.HashData(data);
#pragma warning restore CA5350
    }

    // The cipher feedback mode of section 5.13.1 with a vector of zeros. The framework wants whole blocks, so the data is filled up and the rest is cut off again.
    private static byte[] Transform(ReadOnlySpan<byte> data, byte[] key, bool encrypt)
    {
        using var cipher = Aes.Create();
        cipher.SetKey(key);
        byte[] blocks = new byte[(data.Length + BlockBytes - 1) / BlockBytes * BlockBytes];
        data.CopyTo(blocks);
        Span<byte> vector = stackalloc byte[BlockBytes];
        vector.Clear();
        byte[] result = encrypt ? cipher.EncryptCfb(blocks, vector, PaddingMode.None, FeedbackBits) : cipher.DecryptCfb(blocks, vector, PaddingMode.None, FeedbackBits);
        byte[] exact = result.AsSpan(0, data.Length).ToArray();
        CryptographicOperations.ZeroMemory(blocks);
        CryptographicOperations.ZeroMemory(result);
        return exact;
    }

    // The literal data, or compressed data that holds it (sections 5.6 and 5.9).
    private static OpenPgpStatus ReadLiteral(ReadOnlySpan<byte> packets, bool isCompressed, out byte[] secret)
    {
        secret = [];
        var reader = new OpenPgpPacketReader(packets);
        while (reader.TryRead(out int type, out ReadOnlySpan<byte> body))
        {
            switch (type)
            {
                case OpenPgpPacketType.Marker or OpenPgpPacketType.Padding:
                    break;
                case OpenPgpPacketType.LiteralData:
                    var literal = new OpenPgpPacketReader(body);
                    if (!literal.TryReadByte(out _) || !literal.TryReadByte(out byte name) || !literal.TryTake((uint)name + 4, out _))
                    {
                        return OpenPgpStatus.Damaged;
                    }

                    ReadOnlySpan<byte> data = body[(name + 6)..];
                    if (data.Length > MaxSecretBytes)
                    {
                        return OpenPgpStatus.Damaged;
                    }

                    secret = data.ToArray();
                    return OpenPgpStatus.Opened;
                case OpenPgpPacketType.CompressedData when !isCompressed && body.Length > 0:
                    return Decompress(body, out secret);
                default:
                    return OpenPgpStatus.Unsupported;
            }
        }

        return OpenPgpStatus.Damaged;
    }

    private static OpenPgpStatus Decompress(ReadOnlySpan<byte> body, out byte[] secret)
    {
        secret = [];
        using var compressed = new MemoryStream(body[1..].ToArray(), writable: false);

        // Section 9.4: 0 is no compression, 1 is DEFLATE and 2 is DEFLATE in a ZLIB frame.
        using Stream? plain = body[0] switch
        {
            0 => compressed,
            1 => new DeflateStream(compressed, CompressionMode.Decompress),
            2 => new ZLibStream(compressed, CompressionMode.Decompress),
            _ => null,
        };
        if (plain is null)
        {
            return OpenPgpStatus.Unsupported;
        }

        // Room for the secret, the longest file name and the headers. More than that is not a session key.
        byte[] buffer = new byte[MaxSecretBytes + 512];
        try
        {
            int read = plain.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return read == buffer.Length ? OpenPgpStatus.Damaged : ReadLiteral(buffer.AsSpan(0, read), isCompressed: true, out secret);
        }
        catch (InvalidDataException)
        {
            return OpenPgpStatus.Damaged;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private static int AesBytes(byte cipher)
    {
        return OpenPgpKeyPacket.AesKeyBytes(cipher);
    }

    private const string WrapJustification = "The method wraps bytes with the AES that it is given. It creates no algorithm by name and runs no transform, which is what the class is marked for.";

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = WrapJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = WrapJustification)]
    private static byte[] Wrap(byte[] key, Aes cipher)
    {
        return EncryptedXml.EncryptKey(key, cipher);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = WrapJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = WrapJustification)]
    private static byte[] Unwrap(byte[] wrapped, Aes cipher)
    {
        return EncryptedXml.DecryptKey(wrapped, cipher);
    }
}
