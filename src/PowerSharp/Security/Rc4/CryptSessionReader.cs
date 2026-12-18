// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Security.Rc4;

/// <summary>
/// The RC4 CryptoAPI encryption header of an encrypted PPT as typed values (spec 32 section 4.5, FR-SEC-070, SR-SEC-006; [MS-OFFCRYPTO] 2.3.5.1):
/// the version, the flags, the <c>EncryptionHeader</c> and the <c>EncryptionVerifier</c> that make the body of the <c>CryptSession10Container</c>. The
/// reader has checked that they agree with each other and with RC4 (PS3207, PS3208); the record holds nothing that a password makes known.
/// </summary>
/// <param name="Version">The version and the flags of the container: 2.2, 3.2 or 4.2, <c>fCryptoAPI</c> set and <c>fAES</c> clear, equal to <paramref name="HeaderFlags"/>.</param>
/// <param name="HeaderFlags">The <c>Flags</c> of the <c>EncryptionHeader</c>.</param>
/// <param name="AlgorithmId">The <c>AlgID</c> as the file has it: <c>0x6801</c> (RC4) or 0, which means RC4.</param>
/// <param name="HashAlgorithmId">The <c>AlgIDHash</c> as the file has it: <c>0x8004</c> (SHA-1) or 0, which means SHA-1.</param>
/// <param name="KeySize">The <c>KeySize</c> as the file has it: 0, or 40 to 128 in multiples of 8. 0 stands for 40 bits (see <see cref="KeyBits"/>).</param>
/// <param name="ProviderType">The <c>ProviderType</c> as the file has it.</param>
/// <param name="CspName">The <c>CSPName</c> without its terminator; it is informational and is never used in a message or a description.</param>
/// <param name="Salt">The <c>Salt</c> of the verifier: 16 bytes.</param>
/// <param name="EncryptedVerifier">The <c>EncryptedVerifier</c>: 16 bytes.</param>
/// <param name="VerifierHashSize">The <c>VerifierHashSize</c>: 20, the size of a SHA-1 hash.</param>
/// <param name="EncryptedVerifierHash">The <c>EncryptedVerifierHash</c>: 20 bytes, because RC4 is a stream cipher and does not pad.</param>
internal sealed record CryptSessionInfo(
    EncryptionVersion Version,
    uint HeaderFlags,
    uint AlgorithmId,
    uint HashAlgorithmId,
    int KeySize,
    uint ProviderType,
    string CspName,
    ImmutableArray<byte> Salt,
    ImmutableArray<byte> EncryptedVerifier,
    int VerifierHashSize,
    ImmutableArray<byte> EncryptedVerifierHash)
{
    /// <summary>Gets the key size in bits: <see cref="KeySize"/>, with the 0 of the file read as 40 (FR-SEC-070); 40 to 128 in multiples of 8.</summary>
    internal int KeyBits => KeySize == 0 ? CryptSessionReader.DefaultKeyBits : KeySize;

    /// <summary>Gets the number of key bytes that the key derivation takes from the hash: <see cref="KeyBits"/> / 8 (FR-SEC-071).</summary>
    internal int KeyBytes => KeyBits / 8;
}

/// <summary>
/// What <see cref="CryptSessionReader"/> made of the body of a <c>CryptSession10Container</c>: the classification of the version and flags with the
/// session, or with the reason the body cannot be used.
/// </summary>
/// <param name="Container">
/// The classification of the version and flags (FR-SEC-011, FR-SEC-070), with <see cref="EncryptedContainerInfo.Rejection"/> set when the body cannot
/// be used: PS3207 for a scheme or an algorithm that is not supported, PS3208 for a damaged or inconsistent header.
/// </param>
/// <param name="Session">The typed header, or <see langword="null"/> when the body is rejected.</param>
internal sealed record CryptSessionReadResult(EncryptedContainerInfo Container, CryptSessionInfo? Session)
{
    /// <summary>Gets the reason the body cannot be used, or <see langword="null"/> when a header was read.</summary>
    internal EncryptionRejection? Rejection => Container.Rejection;
}

/// <summary>
/// Reads the body of the <c>CryptSession10Container</c> record (<c>recType</c> 0x2F14) of an encrypted PPT into a typed header, the single source of
/// the RC4 CryptoAPI parameters for the persist-object decryptor, the encryption on save and <c>Inspect</c> (spec 32 section 4.5, FR-SEC-070,
/// FR-SEC-235, SR-SEC-006; [MS-OFFCRYPTO] 2.3.5.1).
/// </summary>
/// <remarks>
/// <para>
/// The body is <c>EncryptionVersionInfo</c> (major, minor), the 32-bit <c>Flags</c>, the 32-bit <c>EncryptionHeaderSize</c>, the
/// <c>EncryptionHeader</c> (<c>Flags</c> again, <c>SizeExtra</c>, <c>AlgID</c>, <c>AlgIDHash</c>, <c>KeySize</c>, <c>ProviderType</c>, two reserved
/// fields and the null-terminated UTF-16LE <c>CSPName</c>) and the <c>EncryptionVerifier</c> (<c>SaltSize</c> 16, the salt, the encrypted verifier,
/// <c>VerifierHashSize</c> 20 and the encrypted verifier hash of 20 bytes). The layout is that of the standard OOXML header, which
/// <see cref="EncryptionInfoReader"/> reads for AES; the differences are the scheme (<see cref="EncryptedContainerDetector.ClassifyCryptSession"/>
/// accepts only <c>fCryptoAPI</c> without <c>fAES</c>), RC4 and the 20-byte verifier hash, because a stream cipher does not pad.
/// </para>
/// <para>
/// The version and flags go through <see cref="EncryptedContainerDetector.ClassifyCryptSession"/> first, so a body that a decryptor could not handle
/// is rejected with the same PS3207 as in <c>PersistObjectStore</c>. Then the rest is checked: <c>AlgID</c> must be RC4 (<c>0x6801</c>) or 0 and
/// <c>AlgIDHash</c> SHA-1 (<c>0x8004</c>) or 0, otherwise the algorithm is not supported (PS3207, FR-SEC-070); a header whose flags differ from the
/// flags of the container, whose <c>SizeExtra</c> is not 0, whose size is outside the fixed fields and 4,096 bytes, whose <c>KeySize</c> is not 0 or
/// 40 to 128 in multiples of 8, whose salt or verifier hash have another size, or which is cut short is damaged (PS3208). Bytes after the verifier
/// are ignored. Nothing is allocated from a value of the file before it is checked against its limit, so a damaged body never reads past its buffer
/// or allocates more than a few kilobytes.
/// </para>
/// <para>
/// <see cref="TryRead(ReadOnlySpan{byte})"/> reports a rejection in the result, which is what an inspection wants; <see cref="Read(ReadOnlySpan{byte}, DiagnosticsReporter)"/>
/// reports it to the diagnostics and throws it, which is what a load does. No message carries a value of the document: the salt and the encrypted
/// values are what the file stores and are never part of a message.
/// </para>
/// </remarks>
internal static class CryptSessionReader
{
    /// <summary>The <c>recType</c> of the <c>CryptSession10Container</c> record ([MS-PPT] 2.4.2.1).</summary>
    internal const ushort RecordType = 0x2F14;

    /// <summary>The key size in bits that a <c>KeySize</c> of 0 stands for ([MS-OFFCRYPTO] 2.3.5.1).</summary>
    internal const int DefaultKeyBits = 40;

    /// <summary>The largest key size in bits.</summary>
    internal const int MaxKeyBits = 128;

    /// <summary>The <c>AlgID</c> of RC4.</summary>
    internal const uint AlgIdRc4 = 0x6801;

    /// <summary>The <c>AlgIDHash</c> of SHA-1.</summary>
    internal const uint AlgIdSha1 = EncryptionInfoReader.AlgIdSha1;

    /// <summary>The size of the salt of the verifier.</summary>
    internal const int SaltSize = 16;

    /// <summary>The size of the encrypted verifier.</summary>
    internal const int VerifierSize = 16;

    /// <summary>The size of the verifier hash and so of its encrypted form: a SHA-1 hash, which RC4 does not pad.</summary>
    internal const int VerifierHashSize = 20;

    /// <summary>The size of the <c>EncryptionVerifier</c>: salt size, salt, encrypted verifier, hash size and the encrypted hash.</summary>
    internal const int VerifierBytes = sizeof(uint) + SaltSize + VerifierSize + sizeof(uint) + VerifierHashSize;

    /// <summary>The size of the largest body that is read: the version, the flags, the header size, the largest header and the verifier.</summary>
    internal const int MaxBodyBytes = EncryptedContainerDetector.EncryptionInfoHeadLength + sizeof(uint) + EncryptionInfoReader.MaxStandardHeaderBytes + VerifierBytes;

    private const int FixedHeaderBytes = 32;
    private const int HeaderSizeEnd = EncryptedContainerDetector.EncryptionInfoHeadLength + sizeof(uint);

    /// <summary>
    /// Reads the body of a <c>CryptSession10Container</c> and throws when it cannot be used (a load).
    /// </summary>
    /// <param name="body">The body of the record, as the file has it; bytes after the verifier are ignored.</param>
    /// <param name="reporter">The reporter of the operation, which receives the diagnostic of the rejection.</param>
    /// <returns>The typed header.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The scheme or an algorithm is not supported (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The body is damaged or its parameters contradict each other (PS3208).</exception>
    internal static CryptSessionInfo Read(ReadOnlySpan<byte> body, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        return Unwrap(TryRead(body), reporter);
    }

    /// <summary>
    /// Reads the body of a <c>CryptSession10Container</c> as <c>PptEncryptionSession.Body</c> hands it over and throws when it cannot be used.
    /// </summary>
    /// <param name="body">The body of the record, in one or more segments.</param>
    /// <param name="reporter">The reporter of the operation, which receives the diagnostic of the rejection.</param>
    /// <returns>The typed header.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The scheme or an algorithm is not supported (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The body is damaged or its parameters contradict each other (PS3208).</exception>
    internal static CryptSessionInfo Read(ReadOnlySequence<byte> body, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        return Unwrap(TryRead(body), reporter);
    }

    /// <summary>
    /// Reads the body of a <c>CryptSession10Container</c> and reports what is wrong with it in the result instead of throwing (an inspection).
    /// </summary>
    /// <param name="body">The body of the record, in one or more segments; at most <see cref="MaxBodyBytes"/> of it are read.</param>
    /// <returns>The scheme and the header, or the scheme with the rejection; nothing is reported to the diagnostics.</returns>
    internal static CryptSessionReadResult TryRead(ReadOnlySequence<byte> body)
    {
        if (body.IsSingleSegment)
        {
            return TryRead(body.FirstSpan);
        }

        int length = (int)Math.Min(body.Length, MaxBodyBytes);
        Span<byte> buffer = stackalloc byte[MaxBodyBytes];
        body.Slice(0, length).CopyTo(buffer);
        return TryRead(buffer[..length]);
    }

    /// <summary>
    /// Reads the body of a <c>CryptSession10Container</c> and reports what is wrong with it in the result instead of throwing (an inspection).
    /// </summary>
    /// <param name="body">The body of the record; bytes after the verifier are ignored.</param>
    /// <returns>The scheme and the header, or the scheme with the rejection; nothing is reported to the diagnostics.</returns>
    internal static CryptSessionReadResult TryRead(ReadOnlySpan<byte> body)
    {
        if (body.Length < EncryptedContainerDetector.EncryptionInfoHeadLength)
        {
            return Damaged(
                new EncryptedContainerInfo(EncryptedContainerScheme.Unrecognized, DocumentFormat.Ppt),
                "The encryption session is too short to hold its version and flags.");
        }

        ushort major = BinaryPrimitives.ReadUInt16LittleEndian(body);
        ushort minor = BinaryPrimitives.ReadUInt16LittleEndian(body[sizeof(ushort)..]);
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(body[(2 * sizeof(ushort))..]);
        EncryptedContainerInfo container = EncryptedContainerDetector.ClassifyCryptSession(major, minor, flags);
        if (container.Rejection is not null)
        {
            return new CryptSessionReadResult(container, null);
        }

        if (body.Length < HeaderSizeEnd)
        {
            return Damaged(container, "The encryption session is too short to hold the size of its header.");
        }

        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(body[EncryptedContainerDetector.EncryptionInfoHeadLength..]);
        if (headerSize < FixedHeaderBytes || headerSize > EncryptionInfoReader.MaxStandardHeaderBytes)
        {
            return Damaged(container, "The header of the encryption session has an invalid size.");
        }

        int verifierStart = HeaderSizeEnd + (int)headerSize;
        if (body.Length < verifierStart)
        {
            return Damaged(container, "The encryption session is too short to hold its header.");
        }

        ReadOnlySpan<byte> header = body.Slice(HeaderSizeEnd, (int)headerSize);
        uint headerFlags = BinaryPrimitives.ReadUInt32LittleEndian(header);
        uint sizeExtra = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        uint algorithm = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        uint hash = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        uint keySize = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
        uint providerType = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
        if (headerFlags != flags)
        {
            return Damaged(container, "The flags of the encryption header differ from the flags of the encryption session.");
        }

        if (sizeExtra != 0)
        {
            return Damaged(container, "The SizeExtra of the encryption header is not 0.");
        }

        if (algorithm is not (0 or AlgIdRc4))
        {
            return Unsupported(
                container,
                string.Create(CultureInfo.InvariantCulture, $"The encryption header names the algorithm 0x{algorithm:X}, not RC4; only RC4 is supported for binary presentations."));
        }

        if (hash is not (0 or AlgIdSha1))
        {
            return Unsupported(
                container,
                string.Create(CultureInfo.InvariantCulture, $"The encryption header names the hash algorithm 0x{hash:X}, not SHA-1; only SHA-1 is supported for binary presentations."));
        }

        if (keySize != 0 && (keySize is < DefaultKeyBits or > MaxKeyBits || keySize % 8 != 0))
        {
            return Damaged(container, "The key size of the encryption header is not 0 or 40 to 128 bits in multiples of 8.");
        }

        ReadOnlySpan<byte> cspBytes = header[FixedHeaderBytes..];
        if ((cspBytes.Length & 1) != 0)
        {
            return Damaged(container, "The CSP name of the encryption header is not whole UTF-16 code units.");
        }

        ReadOnlySpan<byte> verifier = body[verifierStart..];
        if (verifier.Length < VerifierBytes)
        {
            return Damaged(container, "The encryption session is too short to hold its verifier.");
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(verifier) != SaltSize)
        {
            return Damaged(container, "The salt of the encryption verifier is not 16 bytes.");
        }

        int offset = sizeof(uint);
        byte[] salt = verifier.Slice(offset, SaltSize).ToArray();
        offset += SaltSize;
        byte[] encryptedVerifier = verifier.Slice(offset, VerifierSize).ToArray();
        offset += VerifierSize;
        uint verifierHashSize = BinaryPrimitives.ReadUInt32LittleEndian(verifier[offset..]);
        offset += sizeof(uint);
        if (verifierHashSize != VerifierHashSize)
        {
            return Damaged(container, "The verifier hash of the encryption verifier is not 20 bytes.");
        }

        byte[] encryptedHash = verifier.Slice(offset, VerifierHashSize).ToArray();
        var session = new CryptSessionInfo(
            container.Version ?? new EncryptionVersion(major, minor, flags),
            headerFlags,
            algorithm,
            hash,
            (int)keySize,
            providerType,
            EncryptionInfoReader.CspNameOf(cspBytes),
            ImmutableCollectionsMarshal.AsImmutableArray(salt),
            ImmutableCollectionsMarshal.AsImmutableArray(encryptedVerifier),
            (int)verifierHashSize,
            ImmutableCollectionsMarshal.AsImmutableArray(encryptedHash));
        return new CryptSessionReadResult(container, session);
    }

    private static CryptSessionInfo Unwrap(CryptSessionReadResult result, DiagnosticsReporter reporter)
    {
        EncryptedContainerDetector.ThrowIfRejected(result.Container, reporter);
        return result.Session!;
    }

    private static CryptSessionReadResult Damaged(EncryptedContainerInfo container, string message)
    {
        return Rejected(container, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, message, isStructural: true);
    }

    private static CryptSessionReadResult Unsupported(EncryptedContainerInfo container, string message)
    {
        return Rejected(container, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, message, isStructural: false);
    }

    private static CryptSessionReadResult Rejected(EncryptedContainerInfo container, DiagnosticDescriptor descriptor, string message, bool isStructural)
    {
        return new CryptSessionReadResult(
            container with { Rejection = new EncryptionRejection(descriptor, message, PptStreamSet.PowerPointDocumentName, isStructural) },
            null);
    }
}
