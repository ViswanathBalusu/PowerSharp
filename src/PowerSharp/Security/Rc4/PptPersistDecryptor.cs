// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Primitives.Operations;
using Rc4Cipher = PowerSharp.Security.Ciphers.Rc4;

namespace PowerSharp.Security.Rc4;

/// <summary>
/// The decryption of the <c>Pictures</c> stream of an RC4 CryptoAPI encrypted PPT (FR-SEC-075), next to the persist objects that
/// <see cref="IPptPersistDecryptor"/> decrypts.
/// </summary>
/// <remarks>
/// It is a separate interface so that a decryptor of persist objects that has nothing to do with pictures stays as small as it is. The one
/// implementation, <see cref="PptPersistDecryptor"/>, implements both.
/// </remarks>
internal interface IPptPictureDecryptor
{
    /// <summary>
    /// Decrypts the one <c>OfficeArtBStoreContainerFileBlock</c> record (an <c>OfficeArtFBSE</c> or an <c>OfficeArtBlip</c>) that starts at the first
    /// byte of <paramref name="encrypted"/>, field by field, each field with a fresh key of block number 0 ([MS-PPT] CryptSession10Container).
    /// The session must be open.
    /// </summary>
    /// <param name="encrypted">The <c>Pictures</c> stream from the first byte of the record (<c>OfficeArtFBSE.foDelay</c> says where) to the end of the stream.</param>
    /// <returns>
    /// The plaintext of the record, its 8-byte header and as many body bytes as the header states and the stream holds. A header that states more
    /// than the stream holds gives the bytes that exist. When the decrypted header is neither an <c>OfficeArtFBSE</c> nor an <c>OfficeArtBlip</c>
    /// (a wrong key, or damage), the result is empty and nothing was decrypted.
    /// </returns>
    ReadOnlyMemory<byte> DecryptPictureRecord(ReadOnlySequence<byte> encrypted);

    /// <summary>
    /// Decrypts a whole <c>Pictures</c> stream: the records one after the other from its first byte.
    /// </summary>
    /// <param name="encrypted">The <c>Pictures</c> stream.</param>
    /// <returns>
    /// The plaintext, as long as <paramref name="encrypted"/>. The walk stops at the first record whose decrypted header is neither an
    /// <c>OfficeArtFBSE</c> nor an <c>OfficeArtBlip</c>, and that record and everything after it are returned as the file stores them (still
    /// encrypted); the picture reader finds them damaged. Bytes that are too few for a record header are returned as stored.
    /// </returns>
    byte[] DecryptPicturesStream(ReadOnlySequence<byte> encrypted);
}

/// <summary>
/// The RC4 CryptoAPI decryptor of a PPT (spec 32 section 4.5, 6.2; FR-SEC-074, FR-SEC-075; [MS-PPT] CryptSession10Container, [MS-OFFCRYPTO] 2.3.5):
/// it finds the password against the verifier of the <c>CryptSession10Container</c>, then decrypts each persist object with the key of its persist
/// identifier and the records of the <c>Pictures</c> stream field by field with the key of block 0.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="OpenSession"/> reads the session with <see cref="CryptSessionReader"/> (PS3207 for an unsupported algorithm, PS3208 for a damaged header),
/// reports PS3201 through <see cref="Rc4PasswordVerifier"/> and finds the password with <see cref="PasswordResolution.Unlock"/>: a wrong password is
/// found from the verifier alone, before any persist object is decrypted (FR-SEC-004). The <c>H0</c> of the accepted password stays in the verifier; every
/// key is derived from it on use and cleared right after (FR-SEC-232). The accepted password itself is disposed at once: nothing else needs it.
/// </para>
/// <para>
/// <see cref="DecryptPersistObject"/> decrypts the 8-byte record header first to learn <c>recLen</c>, then the object from its first byte with a new
/// stream of the same key, so header and body are one RC4 stream, as [MS-PPT] states ("the range of bytes ... is 8 + recLen at the file offset"). The
/// length is clamped to the stream, so nothing is allocated that the file does not hold. The <c>UserEditAtom</c>, the <c>PersistDirectoryAtom</c> and the
/// session are plaintext and never reach it (<c>PersistObjectStore</c> keeps them away).
/// </para>
/// <para>
/// The <c>Pictures</c> layout is the one [MS-PPT] states in words only ("for each field of an <c>OfficeArtBStoreContainerFileBlock</c> ... block number
/// zero"); the fields are those of [MS-ODRAW] 2.2.22 to 2.2.31, in file order: the 8-byte header; for an <c>OfficeArtFBSE</c> (0xF007) its 11 fixed fields
/// of 1, 1, 16, 2, 4, 4, 4, 1, 1, 1 and 1 bytes, the <c>nameData</c> of <c>cbName</c> bytes and the header of the embedded <c>OfficeArtBlip</c>; then, for
/// a blip (0xF018 to 0xF117), <c>rgbUid1</c> (16), <c>rgbUid2</c> (16) when <c>recInstance</c> is one of the eight "two UID" values, the 34-byte metafile
/// header (EMF, WMF, PICT) or the 1-byte <c>tag</c> (every bitmap type), and the rest of the record as one field. Each field has its own RC4 stream.
/// </para>
/// <para>
/// The instance is used by one load at a time and is not thread-safe. The creator disposes it, which clears the key material.
/// </para>
/// </remarks>
internal sealed class PptPersistDecryptor : IPptPersistDecryptor, IPptPictureDecryptor, IDisposable
{
    private const int HeaderBytes = 8;
    private const ushort FbseType = 0xF007;
    private const ushort BlipFirstType = 0xF018;
    private const ushort BlipLastType = 0xF117;
    private const ushort EmfType = 0xF01A;
    private const ushort WmfType = 0xF01B;
    private const ushort PictType = 0xF01C;
    private const int FbseCbNameOffset = 33;
    private const int UidBytes = 16;
    private const int MetafileHeaderBytes = 34;
    private const int TagBytes = 1;

    // The sizes of the fixed fields of OfficeArtFBSE after its header: btWin32, btMacOS, rgbUid, tag, size, cRef, foDelay, unused1, cbName, unused2, unused3.
    private static readonly int[] s_fbseFieldSizes = [1, 1, 16, 2, 4, 4, 4, 1, 1, 1, 1];

    // The recInstance values of an OfficeArtBlip that carry a second UID: WMF, EMF, PICT, JPEG (CMYK), PNG, DIB, TIFF and JPEG ([MS-ODRAW] 2.2.23 to 2.2.30).
    private static readonly ushort[] s_twoUidInstances = [0x217, 0x3D5, 0x46B, 0x543, 0x6E1, 0x6E3, 0x6E5, 0x7A9];

    private readonly LoadOptions _options;
    private readonly OperationScope _scope;
    private readonly Rc4Cipher _cipher = new([0]);
    private Rc4PasswordVerifier? _verifier;
    private SecretValue? _password;
    private int _keyBits;
    private byte[] _key = [];
    private bool _disposed;

    /// <summary>Initializes a decryptor that finds its password from the load options.</summary>
    /// <param name="options">The load options: <see cref="LoadOptions.Password"/>, <see cref="LoadOptions.PasswordProvider"/> and the attempt limit.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    internal PptPersistDecryptor(LoadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        _options = options;
        _scope = scope;
    }

    /// <summary>Gets a value indicating whether <see cref="OpenSession"/> found and verified a password.</summary>
    internal bool IsSessionOpen => _verifier is { IsUnlocked: true };

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The decryptor is disposed.</exception>
    public void OpenSession(in PptEncryptionSession session)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CryptSessionInfo info = CryptSessionReader.Read(session.Body, _scope.Diagnostics);
        ClearSession();
        _verifier = new Rc4PasswordVerifier(info, _scope);
        _key = new byte[Rc4CryptoApiKeys.KeyLength(info.KeyBits)];

        // Decrypting needs only H0, which the verifier keeps. The password is for the next save of the presentation (FR-SEC-008).
        _password = PasswordResolution.Unlock(_options, DocumentFormat.Ppt, _scope, _verifier.Verify);
        _keyBits = info.KeyBits;
    }

    /// <summary>
    /// Records the encryption of the file and the password that opened it in the settings of the presentation, so that a save encrypts it again (FR-SEC-008). Does nothing for a
    /// file that is not encrypted.
    /// </summary>
    /// <param name="security">The settings of the presentation; they copy the password.</param>
    /// <param name="encryptsDocumentProperties">Whether the document properties were in the encrypted summary stream.</param>
    internal void RecordIn(SecuritySettings security, bool encryptsDocumentProperties)
    {
        ArgumentNullException.ThrowIfNull(security);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_password is { } password && IsSessionOpen && EncryptionDescriptorSummary.DescribeRc4(_keyBits).ToInfo() is { } encryption)
        {
            security.RecordLoaded(encryption, password, encryptsDocumentProperties);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The decryptor is disposed.</exception>
    /// <exception cref="InvalidOperationException">The session was not opened with a password.</exception>
    public ReadOnlyMemory<byte> DecryptPersistObject(uint persistId, ReadOnlySequence<byte> encrypted)
    {
        Rc4PasswordVerifier verifier = RequireSession();
        verifier.DeriveKey(persistId, _key);
        try
        {
            long available = Math.Min(encrypted.Length, Array.MaxLength);
            Span<byte> head = stackalloc byte[HeaderBytes];
            long total = available;
            if (available >= HeaderBytes)
            {
                encrypted.Slice(0, HeaderBytes).CopyTo(head);
                _cipher.Initialize(_key);
                _cipher.Process(head);
                total = Math.Min(available, HeaderBytes + (long)BinaryPrimitives.ReadUInt32LittleEndian(head[4..]));
            }

            byte[] plain = new byte[total];
            encrypted.Slice(0, total).CopyTo(plain);
            _cipher.Initialize(_key);
            _cipher.Process(plain);
            return plain;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(_key);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The decryptor is disposed.</exception>
    /// <exception cref="InvalidOperationException">The session was not opened with a password.</exception>
    public ReadOnlyMemory<byte> DecryptPictureRecord(ReadOnlySequence<byte> encrypted)
    {
        Rc4PasswordVerifier verifier = RequireSession();
        verifier.DeriveKey(0, _key);
        try
        {
            int available = (int)Math.Min(encrypted.Length, Array.MaxLength);
            if (available < HeaderBytes)
            {
                return ReadOnlyMemory<byte>.Empty;
            }

            Span<byte> stored = stackalloc byte[HeaderBytes];
            encrypted.Slice(0, HeaderBytes).CopyTo(stored);
            int length = PlainRecordLength(stored, available);
            byte[] plain = new byte[length];
            encrypted.Slice(0, length).CopyTo(plain);
            return TryDecryptRecord(plain) ? plain : ReadOnlyMemory<byte>.Empty;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(_key);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The decryptor is disposed.</exception>
    /// <exception cref="InvalidOperationException">The session was not opened with a password.</exception>
    public byte[] DecryptPicturesStream(ReadOnlySequence<byte> encrypted)
    {
        Rc4PasswordVerifier verifier = RequireSession();
        verifier.DeriveKey(0, _key);
        try
        {
            byte[] stream = new byte[(int)Math.Min(encrypted.Length, Array.MaxLength)];
            encrypted.Slice(0, stream.Length).CopyTo(stream);
            int position = 0;
            while (stream.Length - position >= HeaderBytes)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
                int length = PlainRecordLength(stream.AsSpan(position, HeaderBytes), stream.Length - position);
                if (!TryDecryptRecord(stream.AsSpan(position, length)))
                {
                    break;
                }

                position += length;
            }

            return stream;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(_key);
        }
    }

    /// <summary>
    /// Decrypts the <c>EncryptedSummary</c> stream that holds the property sets of the document (FR-SEC-076) with the keys of the open session.
    /// </summary>
    /// <param name="encryptedSummary">The <c>EncryptedSummary</c> stream.</param>
    /// <returns>The decrypted entries, or <see langword="null"/> when the stream is damaged (PS2224 was reported); the caller maps the property sets of the result with <see cref="EncryptedSummaryStream.MapProperties"/>.</returns>
    /// <exception cref="ObjectDisposedException">The decryptor is disposed.</exception>
    /// <exception cref="InvalidOperationException">The session was not opened with a password.</exception>
    internal EncryptedSummaryContent? DecryptEncryptedSummary(ReadOnlyMemory<byte> encryptedSummary)
    {
        Rc4PasswordVerifier verifier = RequireSession();
        return EncryptedSummaryStream.Read(encryptedSummary, new Rc4VerifierKeys(verifier), _scope.Diagnostics);
    }

    /// <summary>Clears the key material and the verifier.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ClearSession();
        _cipher.Dispose();
    }

    // The length of a Pictures record, 8 + recLen of its header, which is encrypted like the rest of the record (a field of block 0), clamped to what the stream holds.
    private int PlainRecordLength(ReadOnlySpan<byte> storedHeader, int available)
    {
        Span<byte> head = stackalloc byte[HeaderBytes];
        storedHeader[..HeaderBytes].CopyTo(head);
        _cipher.Initialize(_key);
        _cipher.Process(head);
        long stated = HeaderBytes + (long)BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
        return (int)Math.Min(stated, available);
    }
    private Rc4PasswordVerifier RequireSession()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _verifier is { IsUnlocked: true } verifier
            ? verifier
            : throw new InvalidOperationException("The encryption session has not been opened with a password.");
    }

    private void ClearSession()
    {
        _verifier?.Dispose();
        _verifier = null;
        _password?.Dispose();
        _password = null;
        CryptographicOperations.ZeroMemory(_key);
    }

    // Decrypts the fields of one Pictures record in place. record starts at the record header and ends where the record does (or where the stream does).
    // Returns false, with the record exactly as it was, when the decrypted header is not that of an OfficeArtFBSE or OfficeArtBlip.
    private bool TryDecryptRecord(Span<byte> record)
    {
        if (record.Length < HeaderBytes)
        {
            return false;
        }

        Field(record, 0, HeaderBytes);
        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(record[2..]);
        if (type != FbseType && type is < BlipFirstType or > BlipLastType)
        {
            Field(record, 0, HeaderBytes);
            return false;
        }

        int position = HeaderBytes;
        ushort blipType = type;
        int blipInstance = BinaryPrimitives.ReadUInt16LittleEndian(record) >> 4;
        bool hasBlip = type != FbseType;
        if (type == FbseType)
        {
            foreach (int size in s_fbseFieldSizes)
            {
                Field(record, position, size);
                position += size;
            }

            // cbName is plaintext now, when the record is long enough to hold it.
            int nameLength = record.Length > HeaderBytes + FbseCbNameOffset ? record[HeaderBytes + FbseCbNameOffset] : 0;
            Field(record, position, nameLength);
            position += nameLength;
            if (record.Length - position >= HeaderBytes)
            {
                Field(record, position, HeaderBytes);
                blipType = BinaryPrimitives.ReadUInt16LittleEndian(record[(position + 2)..]);
                blipInstance = BinaryPrimitives.ReadUInt16LittleEndian(record[position..]) >> 4;
                position += HeaderBytes;
                hasBlip = blipType is >= BlipFirstType and <= BlipLastType;
            }
        }

        if (hasBlip)
        {
            Field(record, position, UidBytes);
            position += UidBytes;
            if (Array.IndexOf(s_twoUidInstances, (ushort)blipInstance) >= 0)
            {
                Field(record, position, UidBytes);
                position += UidBytes;
            }

            int leading = blipType is EmfType or WmfType or PictType ? MetafileHeaderBytes : TagBytes;
            Field(record, position, leading);
            position += leading;
        }

        if (position < record.Length)
        {
            Field(record, position, record.Length - position);
        }

        return true;
    }

    // One field: a stream of the key of block 0 that starts at the first byte of the field. A field that the record does not hold in full is decrypted as far as it goes.
    private void Field(Span<byte> record, int start, int length)
    {
        if (start >= record.Length || length <= 0)
        {
            return;
        }

        _cipher.Initialize(_key);
        _cipher.Process(record.Slice(start, Math.Min(length, record.Length - start)));
    }
}
