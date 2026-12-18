// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace PowerSharp.Security.Kdf;

/// <summary>
/// BLAKE2b (RFC 7693): the hash function that Argon2 is built on (RFC 9106 section 3.2). The .NET shared framework has no BLAKE2, so this is a
/// managed implementation of the RFC, written from its text: 64-bit words, 12 rounds, digests of 1 to 64 bytes and an optional key of up to 64 bytes.
/// </summary>
/// <remarks>
/// <para>
/// An instance hashes one message at a time: <see cref="Initialize"/>, any number of <see cref="Update"/> calls, then <see cref="Finish"/>. It can
/// be initialized again for the next message, so a caller that hashes many short messages (Argon2's variable-length hash) allocates once.
/// <see cref="Dispose"/> clears the state, the buffered input and the message words, which may hold key material.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class Blake2b : IDisposable
{
    /// <summary>The size in bytes of a message block.</summary>
    internal const int BlockBytes = 128;

    /// <summary>The largest digest, and the largest key, in bytes.</summary>
    internal const int MaxDigestBytes = 64;

    private const int Rounds = 12;

    // The initialization vector: the first 64 bits of the fractional parts of the square roots of the first eight primes (RFC 7693 section 2.6).
    private static readonly ulong[] s_iv =
    [
        0x6A09E667F3BCC908UL, 0xBB67AE8584CAA73BUL, 0x3C6EF372FE94F82BUL, 0xA54FF53A5F1D36F1UL,
        0x510E527FADE682D1UL, 0x9B05688C2B3E6C1FUL, 0x1F83D9ABFB41BD6BUL, 0x5BE0CD19137E2179UL,
    ];

    // The message schedule SIGMA (RFC 7693 section 2.7); rounds 10 and 11 reuse rows 0 and 1.
    private static readonly byte[] s_sigma =
    [
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
        14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3,
        11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4,
        7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8,
        9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13,
        2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9,
        12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11,
        13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10,
        6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5,
        10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0,
    ];

    private readonly ulong[] _h = new ulong[8];
    private readonly ulong[] _m = new ulong[16];
    private readonly ulong[] _v = new ulong[16];
    private readonly byte[] _buffer = new byte[BlockBytes];
    private int _buffered;
    private ulong _counterLow;
    private ulong _counterHigh;
    private int _digestBytes;

    /// <summary>Computes the unkeyed BLAKE2b digest of a message in one call.</summary>
    /// <param name="message">The message.</param>
    /// <param name="digest">Receives the digest; its length (1 to 64) is the digest size <c>nn</c>.</param>
    /// <exception cref="ArgumentException">The length of <paramref name="digest"/> is not from 1 to 64.</exception>
    internal static void Hash(ReadOnlySpan<byte> message, Span<byte> digest)
    {
        using var hash = new Blake2b();
        hash.Initialize(digest.Length);
        hash.Update(message);
        hash.Finish(digest);
    }

    /// <summary>Starts a new message.</summary>
    /// <param name="digestBytes">The size of the digest, <c>nn</c>: 1 to 64.</param>
    /// <param name="key">The key, <c>kk</c> bytes long (0 to 64); empty for the unkeyed hash. It is padded to a block and hashed first.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="digestBytes"/> is not from 1 to 64.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is longer than 64 bytes.</exception>
    internal void Initialize(int digestBytes, ReadOnlySpan<byte> key = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(digestBytes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(digestBytes, MaxDigestBytes);
        if (key.Length > MaxDigestBytes)
        {
            throw new ArgumentException("A BLAKE2b key has at most 64 bytes.", nameof(key));
        }

        s_iv.AsSpan().CopyTo(_h);

        // The parameter block: digest length, key length, fanout 1 and depth 1 (RFC 7693 section 3.3).
        _h[0] ^= 0x01010000UL ^ ((ulong)key.Length << 8) ^ (ulong)digestBytes;
        _digestBytes = digestBytes;
        _counterLow = 0;
        _counterHigh = 0;
        _buffered = 0;
        Array.Clear(_buffer);
        if (!key.IsEmpty)
        {
            key.CopyTo(_buffer);
            _buffered = BlockBytes;
        }
    }

    /// <summary>Hashes the next bytes of the message.</summary>
    /// <param name="data">The bytes.</param>
    internal void Update(ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            // A full buffer is compressed only when more data follows, because the last block is compressed with the final flag.
            if (_buffered == BlockBytes)
            {
                AddToCounter(BlockBytes);
                Compress(_buffer, final: false);
                _buffered = 0;
            }

            int take = Math.Min(BlockBytes - _buffered, data.Length);
            data[..take].CopyTo(_buffer.AsSpan(_buffered));
            _buffered += take;
            data = data[take..];
        }
    }

    /// <summary>Compresses the last block and writes the digest.</summary>
    /// <param name="digest">Receives the digest; it is as long as the digest size given to <see cref="Initialize"/>.</param>
    /// <exception cref="ArgumentException">The length of <paramref name="digest"/> differs from the digest size.</exception>
    internal void Finish(Span<byte> digest)
    {
        if (digest.Length != _digestBytes)
        {
            throw new ArgumentException("The digest buffer must be as long as the digest size.", nameof(digest));
        }

        AddToCounter(_buffered);
        _buffer.AsSpan(_buffered).Clear();
        Compress(_buffer, final: true);
        Span<byte> full = stackalloc byte[MaxDigestBytes];
        for (int index = 0; index < 8; index++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(full[(index * 8)..], _h[index]);
        }

        full[..digest.Length].CopyTo(digest);
        CryptographicOperations.ZeroMemory(full);
        ClearState();
    }

    /// <summary>Clears the state and the buffers.</summary>
    public void Dispose()
    {
        ClearState();
    }

    private void ClearState()
    {
        Array.Clear(_h);
        Array.Clear(_m);
        Array.Clear(_v);
        CryptographicOperations.ZeroMemory(_buffer);
        _buffered = 0;
        _counterLow = 0;
        _counterHigh = 0;
    }

    private void AddToCounter(int bytes)
    {
        ulong before = _counterLow;
        _counterLow += (ulong)bytes;
        if (_counterLow < before)
        {
            _counterHigh++;
        }
    }

    // The compression function F (RFC 7693 section 3.2).
    private void Compress(ReadOnlySpan<byte> block, bool final)
    {
        Span<ulong> m = _m;
        Span<ulong> v = _v;
        for (int index = 0; index < 16; index++)
        {
            m[index] = BinaryPrimitives.ReadUInt64LittleEndian(block[(index * 8)..]);
        }

        _h.AsSpan().CopyTo(v);
        s_iv.AsSpan().CopyTo(v[8..]);
        v[12] ^= _counterLow;
        v[13] ^= _counterHigh;
        if (final)
        {
            v[14] = ~v[14];
        }

        ReadOnlySpan<byte> sigma = s_sigma;
        for (int round = 0; round < Rounds; round++)
        {
            ReadOnlySpan<byte> s = sigma.Slice((round % 10) * 16, 16);
            Mix(v, 0, 4, 8, 12, m[s[0]], m[s[1]]);
            Mix(v, 1, 5, 9, 13, m[s[2]], m[s[3]]);
            Mix(v, 2, 6, 10, 14, m[s[4]], m[s[5]]);
            Mix(v, 3, 7, 11, 15, m[s[6]], m[s[7]]);
            Mix(v, 0, 5, 10, 15, m[s[8]], m[s[9]]);
            Mix(v, 1, 6, 11, 12, m[s[10]], m[s[11]]);
            Mix(v, 2, 7, 8, 13, m[s[12]], m[s[13]]);
            Mix(v, 3, 4, 9, 14, m[s[14]], m[s[15]]);
        }

        for (int index = 0; index < 8; index++)
        {
            _h[index] ^= v[index] ^ v[index + 8];
        }
    }

    // The mixing function G (RFC 7693 section 3.1) with the rotations of BLAKE2b: 32, 24, 16 and 63.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Mix(Span<ulong> v, int a, int b, int c, int d, ulong x, ulong y)
    {
        v[a] = v[a] + v[b] + x;
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 32);
        v[c] = v[c] + v[d];
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 24);
        v[a] = v[a] + v[b] + y;
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 16);
        v[c] = v[c] + v[d];
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 63);
    }
}
