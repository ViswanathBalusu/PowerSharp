// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// AES in cipher-block-chaining mode as the PDF crypt filters use it (ISO 32000-2 section 7.6.3, spec 27 FR-PDF-370): the data of a
/// string or stream starts with a random 16-byte initialization vector and is followed by the ciphertext of the data padded with
/// PKCS#7 (always at least one byte of padding, so a multiple of 16 bytes grows by a whole block). It encrypts under any AES key size,
/// so the <c>AESV2</c> filter of revision 4 (16-byte per-object keys, T27.18.02) and the <c>AESV3</c> filter of revision 6 (the 32-byte file
/// key, T27.18.03) share it.
/// </summary>
/// <remarks>
/// <para>
/// The cipher is the platform's <see cref="Aes"/>; where the platform has none (browser-wasm) the constructor fails with
/// <c>PS2735</c> (FR-PDF-373). One instance serves every object of a document: the key is set for each call, which is a key schedule
/// and nothing else. An instance is not thread-safe.
/// </para>
/// <para>
/// The initialization vector is the only randomness in the file data. It comes from the <see cref="SecurityRandom"/> that is passed to
/// each call, so a deterministic source (FR-PDF-379) gives byte-identical output; the library never reuses a vector within a call.
/// </para>
/// </remarks>
internal sealed class AesCbc : IDisposable
{
    /// <summary>The AES block size and the length of the initialization vector, in bytes.</summary>
    public const int BlockSize = 16;

    private readonly Aes _aes;

    /// <summary>Creates a cipher.</summary>
    /// <param name="reporter">The reporter that receives <c>PS2735</c> before the exception is thrown, or <see langword="null"/> when the caller has none.</param>
    /// <exception cref="PowerSharpException">The platform has no AES, code <c>PS2735</c>.</exception>
    public AesCbc(DiagnosticsReporter? reporter = null)
    {
        _aes = CreatePlatformAes(reporter);
    }

    /// <summary>Creates a cipher over the AES that a factory returns; tests use it to stand in for a platform that has none.</summary>
    /// <param name="reporter">The reporter that receives <c>PS2735</c> before the exception is thrown, or <see langword="null"/> when the caller has none.</param>
    /// <param name="factory">Returns the AES instance, or throws <see cref="PlatformNotSupportedException"/>.</param>
    /// <exception cref="PowerSharpException">The factory throws <see cref="PlatformNotSupportedException"/>, code <c>PS2735</c>.</exception>
    internal AesCbc(DiagnosticsReporter? reporter, Func<Aes> factory)
    {
        _aes = CreatePlatformAes(reporter, factory);
    }

    /// <summary>Creates the platform's AES implementation, for the revision 6 key algorithms that need raw CBC and ECB without this class's framing.</summary>
    /// <param name="reporter">The reporter that receives <c>PS2735</c> before the exception is thrown, or <see langword="null"/> when the caller has none.</param>
    /// <returns>A new AES instance that the caller disposes.</returns>
    /// <exception cref="PowerSharpException">The platform has no AES, code <c>PS2735</c>.</exception>
    internal static Aes CreatePlatformAes(DiagnosticsReporter? reporter = null)
    {
        return CreatePlatformAes(reporter, static () => Aes.Create());
    }

    /// <summary>Creates the AES instance that a factory returns, reporting <c>PS2735</c> when the factory says that the platform has none.</summary>
    /// <param name="reporter">The reporter that receives <c>PS2735</c> before the exception is thrown, or <see langword="null"/> when the caller has none.</param>
    /// <param name="factory">Returns the AES instance, or throws <see cref="PlatformNotSupportedException"/>.</param>
    /// <returns>A new AES instance that the caller disposes.</returns>
    /// <exception cref="PowerSharpException">The platform has no AES, code <c>PS2735</c>.</exception>
    internal static Aes CreatePlatformAes(DiagnosticsReporter? reporter, Func<Aes> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Aes? aes = null;
        try
        {
            aes = factory();
        }
        catch (PlatformNotSupportedException)
        {
            // Reported below, outside the handler.
        }

        if (aes is null)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.EncryptionNotAvailableOnThisPlatform;
            (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(
                descriptor,
                new PowerSharpException(descriptor.Code, descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty)));
        }

        return aes;
    }

    /// <summary>Gets the length of the encrypted form of some data: the initialization vector, the data and 1 to 16 bytes of padding.</summary>
    /// <param name="plainLength">The length of the data, 0 or more.</param>
    /// <returns>The length in bytes, a multiple of 16.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="plainLength"/> is negative or so long that the result exceeds <see cref="int.MaxValue"/>.</exception>
    public static int EncryptedLength(int plainLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(plainLength);
        long length = BlockSize + ((((long)plainLength / BlockSize) + 1) * BlockSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, int.MaxValue, nameof(plainLength));
        return (int)length;
    }

    /// <summary>Encrypts data into a buffer: a random initialization vector, then the PKCS#7-padded ciphertext.</summary>
    /// <param name="key">The AES key: 16, 24 or 32 bytes.</param>
    /// <param name="plain">The data.</param>
    /// <param name="random">The source of the initialization vector.</param>
    /// <param name="destination">Receives <see cref="EncryptedLength"/> bytes; it must not overlap <paramref name="plain"/>.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not a valid AES key, or <paramref name="destination"/> is too short.</exception>
    public int Encrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plain, SecurityRandom random, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (key.Length is not (16 or 24 or 32))
        {
            throw new ArgumentException("An AES key has 16, 24 or 32 bytes.", nameof(key));
        }

        int total = EncryptedLength(plain.Length);
        if (destination.Length < total)
        {
            throw new ArgumentException("The destination is shorter than the encrypted data.", nameof(destination));
        }

        Span<byte> iv = destination[..BlockSize];
        random.Fill(iv);
        _aes.SetKey(key);
        if (!_aes.TryEncryptCbc(plain, iv, destination[BlockSize..total], out int written, PaddingMode.PKCS7) || written != total - BlockSize)
        {
            throw new InvalidOperationException("The AES encryption produced an unexpected length.");
        }

        return total;
    }

    /// <summary>Encrypts data and appends the result to a buffer writer.</summary>
    /// <param name="key">The AES key: 16, 24 or 32 bytes.</param>
    /// <param name="plain">The data.</param>
    /// <param name="random">The source of the initialization vector.</param>
    /// <param name="destination">Receives the initialization vector and the ciphertext.</param>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not a valid AES key.</exception>
    public void Encrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plain, SecurityRandom random, IBufferWriter<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        int total = EncryptedLength(plain.Length);
        Span<byte> span = destination.GetSpan(total);
        int written = Encrypt(key, plain, random, span);
        destination.Advance(written);
    }

    /// <summary>Releases the platform cipher.</summary>
    public void Dispose()
    {
        _aes.Dispose();
    }
}
