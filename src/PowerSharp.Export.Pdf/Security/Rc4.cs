// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The RC4 stream cipher in managed code (spec 27 FR-PDF-373), for the revision 2 to 4 encryption of the standard security handler
/// (ISO 32000-2 section 7.6.4). The platform has no RC4, and the writer must not depend on a package for it.
/// </summary>
/// <remarks>
/// <para>
/// RC4 is broken as a cipher and ISO 32000-2 deprecates it. This class exists so that the writer can produce the legacy files that
/// FR-PDF-360 asks for (<c>Rc4With40BitKey</c>, <c>Rc4With128BitKey</c>) and for nothing else: it is internal, it is used on the
/// write side only (the reader of chapter 31 and the PPT encryption of chapter 32 keep their own copies), and choosing it makes the
/// writer report <c>PS2736</c>. It makes no attempt at constant-time behaviour.
/// </para>
/// <para>
/// An instance holds the 256-byte state and the two indices; it is a keystream, so encrypting and decrypting are the same operation and
/// successive calls continue where the last one ended. <see cref="Initialize"/> re-keys the instance so that one object can serve every
/// string and stream of a document without allocating again. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class Rc4
{
    /// <summary>The shortest key RC4 accepts, in bytes.</summary>
    public const int MinimumKeyLength = 1;

    /// <summary>The longest key RC4 accepts, in bytes.</summary>
    public const int MaximumKeyLength = 256;

    private readonly byte[] _state = new byte[256];
    private int _i;
    private int _j;

    /// <summary>Creates a cipher keyed with <paramref name="key"/>.</summary>
    /// <param name="key">The key, 1 to 256 bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or longer than 256 bytes.</exception>
    public Rc4(ReadOnlySpan<byte> key)
    {
        Initialize(key);
    }

    /// <summary>Encrypts or decrypts one message with a fresh keystream.</summary>
    /// <param name="key">The key, 1 to 256 bytes.</param>
    /// <param name="source">The input.</param>
    /// <param name="destination">Receives the output; it must be at least as long as <paramref name="source"/> and either not overlap it or start at the same place.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or longer than 256 bytes, or <paramref name="destination"/> is too short.</exception>
    public static void Transform(ReadOnlySpan<byte> key, ReadOnlySpan<byte> source, Span<byte> destination)
    {
        new Rc4(key).Process(source, destination);
    }

    /// <summary>Starts a new keystream with a new key (the key scheduling algorithm).</summary>
    /// <param name="key">The key, 1 to 256 bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or longer than 256 bytes.</exception>
    public void Initialize(ReadOnlySpan<byte> key)
    {
        if (key.Length is < MinimumKeyLength or > MaximumKeyLength)
        {
            throw new ArgumentException("An RC4 key has 1 to 256 bytes.", nameof(key));
        }

        byte[] state = _state;
        for (int index = 0; index < 256; index++)
        {
            state[index] = (byte)index;
        }

        int j = 0;
        for (int index = 0; index < 256; index++)
        {
            j = (j + state[index] + key[index % key.Length]) & 0xFF;
            (state[index], state[j]) = (state[j], state[index]);
        }

        _i = 0;
        _j = 0;
    }

    /// <summary>XORs the next bytes of the keystream into the data.</summary>
    /// <param name="source">The input.</param>
    /// <param name="destination">Receives the output; it must be at least as long as <paramref name="source"/> and either not overlap it or start at the same place (in-place use is allowed).</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="source"/>.</exception>
    public void Process(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (destination.Length < source.Length)
        {
            throw new ArgumentException("The destination is shorter than the source.", nameof(destination));
        }

        byte[] state = _state;
        int i = _i;
        int j = _j;
        for (int index = 0; index < source.Length; index++)
        {
            i = (i + 1) & 0xFF;
            j = (j + state[i]) & 0xFF;
            (state[i], state[j]) = (state[j], state[i]);
            destination[index] = (byte)(source[index] ^ state[(state[i] + state[j]) & 0xFF]);
        }

        _i = i;
        _j = j;
    }
}
