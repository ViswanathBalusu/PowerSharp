// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using Rc4Cipher = PowerSharp.Security.Ciphers.Rc4;

namespace PowerSharp.Security.Rc4;

/// <summary>
/// The RC4 CryptoAPI encryptor of a PPT that is saved with a password (spec 32 section 4.5, 6.2; FR-SEC-077, FR-SEC-079; [MS-PPT] CryptSession10Container,
/// [MS-OFFCRYPTO] 2.3.5): the mirror of <see cref="PptPersistDecryptor"/>. It is step 6 of the save pipeline of chapter 22 (FR-PPT-340).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create"/> refuses the save when the caller requires strong encryption (<c>RequireStrongEncryption</c>, FR-SEC-079: PS3201 is reported and
/// <see cref="FeatureNotSupportedException"/> is thrown before anything is derived), reports PS3201 otherwise (the encryption is weak legacy encryption without
/// integrity), draws a fresh 16-byte salt and a fresh 16-byte verifier from the random source of the save and builds the <c>CryptSession10Container</c> body:
/// <c>EncryptionVersionInfo</c> 3.2, <c>fCryptoAPI</c> (and <c>fDocProps</c> when the document properties stay in plaintext, [MS-OFFCRYPTO] 2.3.5.1),
/// <c>EncryptionHeader</c> with RC4, SHA-1 and the key size <c>Rc4KeyBits</c> of the settings, and the <c>EncryptionVerifier</c> that
/// <see cref="Rc4CryptoApiKeys.TryUnlock"/> accepts. The base hash <c>H0</c> stays in the instance and every block key is derived from it on use and cleared right
/// after (FR-SEC-232); <see cref="Dispose"/> clears <c>H0</c>.
/// </para>
/// <para>
/// The pipeline uses it in four steps. When it allocates the persist identifiers it allocates <see cref="PersistObjectKind.EncryptionSession"/> as the last one
/// (the <c>UserEditAtom</c> then carries <c>encryptSessionPersistIdRef</c>); when it serializes that object it calls <see cref="WriteSession"/>, which writes
/// the <c>CryptSession10Container</c> record in plaintext; after <see cref="PersistWriter.Complete"/> it calls <see cref="EncryptPersistObjects"/> on the
/// temporary <c>PowerPoint Document</c> blob, which encrypts every persist object but the session in place, header and body as one RC4 stream with the key of the
/// persist identifier ([MS-PPT]: block number is the persist identifier), and leaves the <c>PersistDirectoryAtom</c> and the <c>UserEditAtom</c> in plaintext;
/// and it calls <see cref="EncryptPicturesStream"/> on the <c>Pictures</c> blob, which encrypts each <c>OfficeArtBStoreContainerFileBlock</c> field by field, each field
/// with a fresh key of block 0, in the layout that <see cref="PptPersistDecryptor"/> reads. <see cref="BuildCurrentUser"/> writes the <c>Current User</c> stream with
/// the encrypted <c>headerToken</c> 0xF3D1C4DF.
/// </para>
/// <para>
/// The streams are read and written in place through a bounded buffer, so a spilled blob never has to fit in memory. The plaintext structures are the writer's own
/// output, so a stream that is not what the writer produces (a directory that does not match the user edit, an object outside the stream, a record in the
/// <c>Pictures</c> stream that is neither an <c>OfficeArtFBSE</c> nor an <c>OfficeArtBlip</c>) stops the save with <see cref="InvalidOperationException"/> instead of
/// writing a file that would not open or that would leave plaintext behind. The instance is used by one save at a time and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PptPersistEncryptor : IDisposable
{
    /// <summary>The <c>recType</c> of the <c>CryptSession10Container</c>.</summary>
    internal const ushort SessionRecordType = (ushort)RecordType.CryptSession10Container;

    /// <summary>The <c>fDocProps</c> flag: set when the document properties are not encrypted ([MS-OFFCRYPTO] 2.3.5.1).</summary>
    internal const uint DocPropsFlag = 0x08;

    /// <summary>The version of the encryption session that is written: <c>vMajor</c> 3 and <c>vMinor</c> 2.</summary>
    internal const ushort SessionMajorVersion = 3;

    /// <summary>The CSP name of a 40-bit session.</summary>
    internal const string BaseProviderName = "Microsoft Base Cryptographic Provider v1.0";

    /// <summary>The CSP name of a session with a longer key.</summary>
    internal const string EnhancedProviderName = "Microsoft Enhanced Cryptographic Provider v1.0";

    private const ushort SessionMinorVersion = 2;
    private const uint ProviderTypeRsaFull = 1;
    private const int HeaderBytes = RecordHeader.Size;
    private const int FixedHeaderBytes = 32;
    private const int VersionAndFlagsBytes = 8;
    private const int BufferBytes = 64 * 1024;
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
    private const int UserEditEncryptSessionOffset = 28;
    private const int PackedCountShift = 20;
    private const uint PackedIdMask = 0xFFFFF;

    // The sizes of the fixed fields of OfficeArtFBSE after its header, as the decryptor has them.
    private static readonly int[] s_fbseFieldSizes = [1, 1, 16, 2, 4, 4, 4, 1, 1, 1, 1];

    // The recInstance values of an OfficeArtBlip that carry a second UID, as the decryptor has them.
    private static readonly ushort[] s_twoUidInstances = [0x217, 0x3D5, 0x46B, 0x543, 0x6E1, 0x6E3, 0x6E5, 0x7A9];

    private readonly OperationScope _scope;
    private readonly int _keyBits;
    private readonly byte[] _sessionBody;
    private readonly Rc4Cipher _cipher = new([0]);
    private readonly byte[] _key;
    private byte[] _baseHash;
    private byte[]? _buffer;
    private bool _disposed;

    private PptPersistEncryptor(OperationScope scope, int keyBits, byte[] baseHash, byte[] sessionBody)
    {
        _scope = scope;
        _keyBits = keyBits;
        _baseHash = baseHash;
        _sessionBody = sessionBody;
        _key = new byte[Rc4CryptoApiKeys.KeyLength(keyBits)];
    }

    /// <summary>Gets the RC4 key size in bits of the session.</summary>
    internal int KeyBits => _keyBits;

    /// <summary>Gets the body of the <c>CryptSession10Container</c> record that <see cref="WriteSession"/> writes (FR-SEC-070, SR-SEC-006).</summary>
    internal ReadOnlyMemory<byte> SessionBody => _sessionBody;

    /// <summary>Gets the length in bytes of the key of a block: <see cref="Rc4CryptoApiKeys.KeyLength"/> of <see cref="KeyBits"/>.</summary>
    internal int KeyLength => _key.Length;

    /// <summary>
    /// Starts the encryption of a save: draws the salt and the verifier, derives <c>H0</c> from the password and builds the session (FR-SEC-077, FR-SEC-079).
    /// </summary>
    /// <param name="password">The password; it is read and not disposed.</param>
    /// <param name="settings">The encryption settings; <see cref="EncryptionSettings.Rc4KeyBits"/> is the key size (a PPT is always RC4 whatever the <see cref="EncryptionSettings.Kind"/> says).</param>
    /// <param name="random">The random source of the save (<c>IRandomSource</c> of FR-SEC-057); the salt is drawn first, then the verifier, so the same source gives the same session.</param>
    /// <param name="scope">The operation scope of the save: diagnostics and cancellation.</param>
    /// <param name="requireStrongEncryption"><see langword="true"/> to refuse the save (<c>SaveOptions.Security.RequireStrongEncryption</c>, FR-SEC-079).</param>
    /// <param name="encryptDocumentProperties"><see langword="false"/> when the property sets stay in plaintext, which sets <c>fDocProps</c> (FR-SEC-078).</param>
    /// <returns>The encryptor; the caller disposes it, which clears the key material.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The password is empty or too long, or a value of <paramref name="settings"/> is invalid.</exception>
    /// <exception cref="FeatureNotSupportedException"><paramref name="requireStrongEncryption"/> is set (PS3201): RC4 CryptoAPI is weak legacy encryption.</exception>
    /// <exception cref="ObjectDisposedException">The password is disposed.</exception>
    internal static PptPersistEncryptor Create(
        SecretValue password,
        EncryptionSettings settings,
        IRandomSource random,
        OperationScope scope,
        bool requireStrongEncryption = false,
        bool encryptDocumentProperties = true)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(scope);
        SecretValue.ValidatePassword(password);
        settings.Validate();

        var location = new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName);
        if (requireStrongEncryption)
        {
            throw Refused(scope.Diagnostics, location);
        }

        scope.Diagnostics.Report(DiagnosticDescriptors.WeakLegacyEncryptionReadOrWritten, location);

        int bits = settings.Rc4KeyBits;
        byte[] salt = RandomSource.GetBytes(random, CryptSessionReader.SaltSize);
        byte[] verifier = RandomSource.GetBytes(random, CryptSessionReader.VerifierSize);
        byte[] baseHash = Rc4CryptoApiKeys.DeriveBaseHash(salt, password.AsSpan());
        try
        {
            byte[] body = BuildSessionBody(bits, salt, verifier, baseHash, encryptDocumentProperties);
            var encryptor = new PptPersistEncryptor(scope, bits, baseHash, body);
            baseHash = [];
            return encryptor;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(baseHash);
            CryptographicOperations.ZeroMemory(verifier);
        }
    }

    /// <summary>Writes the <c>CryptSession10Container</c> as the persist object that was allocated last (FR-SEC-077); the caller has registered its offset with <see cref="PersistWriter.BeginObject"/>.</summary>
    /// <param name="records">The record writer of the <c>PowerPoint Document</c> blob.</param>
    /// <exception cref="ArgumentNullException"><paramref name="records"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The encryptor is disposed.</exception>
    internal void WriteSession(RecordWriter records)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(records);
        records.WriteAtom(SessionRecordType, _sessionBody);
    }

    /// <summary>
    /// Builds the <c>Current User</c> stream of the encrypted presentation: <see cref="PersistWriter.BuildCurrentUser"/> with the <c>headerToken</c> 0xF3D1C4DF (FR-SEC-077).
    /// </summary>
    /// <param name="lastModifiedBy">The "last modified by" property, or <see langword="null"/>.</param>
    /// <param name="offsetToCurrentEdit">The offset of the <c>UserEditAtom</c>.</param>
    /// <returns>The bytes of the stream.</returns>
    internal static byte[] BuildCurrentUser(string? lastModifiedBy, uint offsetToCurrentEdit)
    {
        return PersistWriter.BuildCurrentUser(lastModifiedBy, offsetToCurrentEdit, encrypted: true);
    }

    /// <summary>
    /// Derives the RC4 key of a block from <c>H0</c> (FR-SEC-071), for the streams that need their own block numbers, such as <c>EncryptedSummary</c>.
    /// </summary>
    /// <param name="block">The block number.</param>
    /// <param name="destination">Receives the key; it is <see cref="KeyLength"/> bytes long and the caller clears it.</param>
    /// <exception cref="ObjectDisposedException">The encryptor is disposed.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> has the wrong length.</exception>
    internal void DeriveBlockKey(uint block, Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Rc4CryptoApiKeys.DeriveKey(_baseHash, block, _keyBits, destination);
    }

    /// <summary>
    /// Encrypts every persist object of the <c>PowerPoint Document</c> blob except the encryption session, in place (FR-SEC-077): the whole record, header and body,
    /// is one RC4 stream with the key of the persist identifier, from the object's first byte. The persist directory and the user edit stay in plaintext.
    /// </summary>
    /// <param name="document">The temporary <c>PowerPoint Document</c> blob after <see cref="PersistWriter.Complete"/>: readable, writable and seekable.</param>
    /// <param name="written">What <see cref="PersistWriter.Complete"/> returned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not readable, writable and seekable.</exception>
    /// <exception cref="InvalidOperationException">The user edit has no <c>encryptSessionPersistIdRef</c>, the directory does not match <paramref name="written"/>, the session is not a <c>CryptSession10Container</c>, or an object lies outside the objects area.</exception>
    /// <exception cref="ObjectDisposedException">The encryptor is disposed.</exception>
    /// <exception cref="OperationCanceledException">The save was cancelled.</exception>
    internal void EncryptPersistObjects(Stream document, PersistWriteResult written)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RequireReadWriteSeek(document);
        long length = document.Length;
        Span<byte> header = stackalloc byte[HeaderBytes];

        // The session is named by the plaintext user edit: it is the one object that is not encrypted.
        long editBody = ReadHeader(document, written.UserEditOffset, header, RecordType.UserEditAtom, "UserEditAtom");
        if (BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != UserEditAtom.EncryptedLength)
        {
            throw new InvalidOperationException("The user edit has no encryptSessionPersistIdRef: allocate the encryption session before the user edit is written.");
        }

        Span<byte> reference = stackalloc byte[sizeof(uint)];
        ReadAt(document, editBody + UserEditEncryptSessionOffset, reference);
        uint sessionId = BinaryPrimitives.ReadUInt32LittleEndian(reference);

        long directoryBody = ReadHeader(document, written.PersistDirectoryOffset, header, RecordType.PersistDirectoryAtom, "PersistDirectoryAtom");
        long directoryLength = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (directoryLength != ((long)written.PersistObjectCount + written.RunCount) * sizeof(uint) || directoryBody + directoryLength > length)
        {
            throw new InvalidOperationException("The persist directory does not match the persist objects that were written.");
        }

        byte[] directory = new byte[directoryLength];
        ReadAt(document, directoryBody, directory);
        bool sessionSeen = false;
        int position = 0;
        while (position < directory.Length)
        {
            uint packed = BinaryPrimitives.ReadUInt32LittleEndian(directory.AsSpan(position));
            position += sizeof(uint);
            uint firstId = packed & PackedIdMask;
            int count = (int)(packed >> PackedCountShift);
            if (position + ((long)count * sizeof(uint)) > directory.Length)
            {
                throw new InvalidOperationException("The persist directory is cut short.");
            }

            for (int index = 0; index < count; index++)
            {
                uint persistId = firstId + (uint)index;
                long offset = BinaryPrimitives.ReadUInt32LittleEndian(directory.AsSpan(position));
                position += sizeof(uint);
                _scope.Cancellation.ThrowIfCancellationRequested();
                if (persistId == sessionId)
                {
                    sessionSeen = true;
                    _ = ReadHeader(document, offset, header, RecordType.CryptSession10Container, "CryptSession10Container");
                    continue;
                }

                EncryptPersistObject(document, persistId, offset, written.PersistDirectoryOffset, header);
            }
        }

        if (!sessionSeen)
        {
            throw new InvalidOperationException("The persist directory does not list the encryption session.");
        }
    }

    /// <summary>
    /// Encrypts the <c>Pictures</c> blob in place (FR-SEC-077, FR-SEC-075): every record, an <c>OfficeArtFBSE</c> or an <c>OfficeArtBlip</c>, field by field, each field with
    /// a fresh RC4 stream of the key of block 0, in the layout that <see cref="PptPersistDecryptor.DecryptPicturesStream"/> reads.
    /// </summary>
    /// <param name="pictures">The temporary <c>Pictures</c> blob: readable, writable and seekable.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pictures"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="pictures"/> is not readable, writable and seekable.</exception>
    /// <exception cref="InvalidOperationException">The blob holds a record that is neither an <c>OfficeArtFBSE</c> nor an <c>OfficeArtBlip</c>, or bytes after the last record that are too few for a header.</exception>
    /// <exception cref="ObjectDisposedException">The encryptor is disposed.</exception>
    /// <exception cref="OperationCanceledException">The save was cancelled.</exception>
    internal void EncryptPicturesStream(Stream pictures)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RequireReadWriteSeek(pictures);
        long length = pictures.Length;
        Span<byte> header = stackalloc byte[HeaderBytes];
        Rc4CryptoApiKeys.DeriveKey(_baseHash, 0, _keyBits, _key);
        try
        {
            long start = 0;
            while (length - start >= HeaderBytes)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
                ReadAt(pictures, start, header);
                ushort type = BinaryPrimitives.ReadUInt16LittleEndian(header[2..]);
                if (type != FbseType && type is < BlipFirstType or > BlipLastType)
                {
                    throw new InvalidOperationException("The Pictures stream holds a record that is neither an OfficeArtFBSE nor an OfficeArtBlip.");
                }

                long recordLength = Math.Min(HeaderBytes + (long)BinaryPrimitives.ReadUInt32LittleEndian(header[4..]), length - start);
                EncryptPictureRecord(pictures, start, start + recordLength, type, BinaryPrimitives.ReadUInt16LittleEndian(header) >> 4);
                start += recordLength;
            }

            if (start != length)
            {
                throw new InvalidOperationException("The Pictures stream has bytes after its last record that are too few for a record header.");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(_key);
        }
    }

    /// <summary>Clears <c>H0</c>, the key and the buffer.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CryptographicOperations.ZeroMemory(_baseHash);
        _baseHash = [];
        CryptographicOperations.ZeroMemory(_key);
        if (_buffer is { } buffer)
        {
            CryptographicOperations.ZeroMemory(buffer);
        }

        _cipher.Dispose();
    }

    /// <summary>Reports PS3201 as an error, for a save that requires strong encryption (FR-SEC-079).</summary>
    /// <param name="reporter">The reporter of the save.</param>
    /// <param name="location">The place that the diagnostic names.</param>
    /// <returns>The exception to throw.</returns>
    internal static FeatureNotSupportedException Refused(DiagnosticsReporter reporter, DiagnosticLocation location)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.WeakLegacyEncryptionReadOrWritten;
        var exception = new FeatureNotSupportedException(
            descriptor.Code,
            "A password-protected PPT is encrypted with RC4 CryptoAPI, which is weak legacy encryption, and the save options require strong encryption.",
            location);
        reporter.ReportAndThrow(descriptor, exception, location);
        return exception;
    }

    // The CryptSession10Container body ([MS-OFFCRYPTO] 2.3.5.1): version, flags, header size, EncryptionHeader, EncryptionVerifier. The verifier and its SHA-1 hash are
    // encrypted with one RC4 stream of the key of block 0 (2.3.5.6).
    private static byte[] BuildSessionBody(int bits, byte[] salt, byte[] verifier, byte[] baseHash, bool encryptDocumentProperties)
    {
        string provider = bits == Rc4CryptoApiKeys.ExtendedKeyBits ? BaseProviderName : EnhancedProviderName;
        int providerBytes = (provider.Length + 1) * sizeof(char);
        int headerSize = FixedHeaderBytes + providerBytes;
        uint flags = EncryptedContainerDetector.CryptoApiFlag | (encryptDocumentProperties ? 0u : DocPropsFlag);
        byte[] body = new byte[VersionAndFlagsBytes + sizeof(uint) + headerSize + CryptSessionReader.VerifierBytes];
        Span<byte> data = body;
        BinaryPrimitives.WriteUInt16LittleEndian(data, SessionMajorVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(data[2..], SessionMinorVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(data[4..], flags);
        BinaryPrimitives.WriteUInt32LittleEndian(data[VersionAndFlagsBytes..], (uint)headerSize);

        Span<byte> header = data[(VersionAndFlagsBytes + sizeof(uint))..];
        BinaryPrimitives.WriteUInt32LittleEndian(header, flags);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..], CryptSessionReader.AlgIdRc4);
        BinaryPrimitives.WriteUInt32LittleEndian(header[12..], CryptSessionReader.AlgIdSha1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], (uint)bits);
        BinaryPrimitives.WriteUInt32LittleEndian(header[20..], ProviderTypeRsaFull);

        // Reserved1 and Reserved2 (24..31) stay zero; the null-terminated UTF-16LE CSP name follows.
        _ = Encoding.Unicode.GetBytes(provider, header[FixedHeaderBytes..]);

        Span<byte> verifierData = header[headerSize..];
        BinaryPrimitives.WriteUInt32LittleEndian(verifierData, CryptSessionReader.SaltSize);
        salt.CopyTo(verifierData[sizeof(uint)..]);
        int offset = sizeof(uint) + CryptSessionReader.SaltSize;
        Span<byte> encrypted = verifierData.Slice(offset, CryptSessionReader.VerifierSize);
        verifier.CopyTo(encrypted);
        BinaryPrimitives.WriteUInt32LittleEndian(verifierData[(offset + CryptSessionReader.VerifierSize)..], CryptSessionReader.VerifierHashSize);

        // The verifier and the hash are adjacent in the file but separated by the size field, so they are encrypted in one buffer and copied out.
        Span<byte> plain = stackalloc byte[CryptSessionReader.VerifierSize + CryptSessionReader.VerifierHashSize];
        Span<byte> key = stackalloc byte[Rc4CryptoApiKeys.ExtendedKeyBytes];
        try
        {
            verifier.CopyTo(plain);
            Sha1(verifier, plain[CryptSessionReader.VerifierSize..]);
            Span<byte> blockKey = key[..Rc4CryptoApiKeys.KeyLength(bits)];
            Rc4CryptoApiKeys.DeriveKey(baseHash, 0, bits, blockKey);
            using (var cipher = new Rc4Cipher(blockKey))
            {
                cipher.Process(plain);
            }

            plain[..CryptSessionReader.VerifierSize].CopyTo(encrypted);
            plain[CryptSessionReader.VerifierSize..].CopyTo(verifierData[(offset + CryptSessionReader.VerifierSize + sizeof(uint))..]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            CryptographicOperations.ZeroMemory(key);
        }

        return body;
    }

#pragma warning disable CA5350 // [MS-OFFCRYPTO] 2.3.5.2 fixes RC4 CryptoAPI to SHA-1; this is the verifier of a file that is written on request.
    private static void Sha1(ReadOnlySpan<byte> data, Span<byte> destination)
    {
        _ = SHA1.HashData(data, destination);
    }
#pragma warning restore CA5350

    private static void RequireReadWriteSeek(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanWrite || !stream.CanSeek)
        {
            throw new ArgumentException("The stream must be readable, writable and seekable so that it can be encrypted in place.", nameof(stream));
        }
    }

    private static void ReadAt(Stream stream, long position, Span<byte> destination)
    {
        if (position < 0 || position + destination.Length > stream.Length)
        {
            throw new InvalidOperationException("A structure lies outside the stream that is encrypted.");
        }

        stream.Position = position;
        stream.ReadExactly(destination);
    }

    // Reads the header at an offset, checks its type and that the body is inside the stream, and returns the offset of the body.
    private static long ReadHeader(Stream stream, long offset, Span<byte> header, RecordType expected, string name)
    {
        ReadAt(stream, offset, header);
        if (BinaryPrimitives.ReadUInt16LittleEndian(header[2..]) != (ushort)expected)
        {
            throw new InvalidOperationException($"The record at the offset that the writer stored for the {name} is not a {name}.");
        }

        long body = offset + HeaderBytes;
        if (body + BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) > stream.Length)
        {
            throw new InvalidOperationException($"The {name} lies outside the stream that is encrypted.");
        }

        return body;
    }

    private void EncryptPersistObject(Stream document, uint persistId, long offset, long limit, Span<byte> header)
    {
        ReadAt(document, offset, header);
        long length = HeaderBytes + (long)BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (offset + length > limit)
        {
            throw new InvalidOperationException("A persist object lies outside the area before the persist directory.");
        }

        Rc4CryptoApiKeys.DeriveKey(_baseHash, persistId, _keyBits, _key);
        try
        {
            _cipher.Initialize(_key);
            Process(document, offset, length);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(_key);
        }
    }

    // Mirror of PptPersistDecryptor.TryDecryptRecord: the plaintext tells where the fields are, so each piece of layout information is read before the field that holds it
    // is encrypted. end is the end of the record, or of the stream when the record states more than the stream holds.
    private void EncryptPictureRecord(Stream stream, long start, long end, ushort type, int instance)
    {
        Span<byte> embedded = stackalloc byte[HeaderBytes];
        Field(stream, start, HeaderBytes, end);
        long position = start + HeaderBytes;
        ushort blipType = type;
        int blipInstance = instance;
        bool hasBlip = type != FbseType;
        if (type == FbseType)
        {
            int nameLength = 0;
            if (end - start > HeaderBytes + FbseCbNameOffset)
            {
                Span<byte> one = stackalloc byte[1];
                ReadAt(stream, start + HeaderBytes + FbseCbNameOffset, one);
                nameLength = one[0];
            }

            foreach (int size in s_fbseFieldSizes)
            {
                Field(stream, position, size, end);
                position += size;
            }

            Field(stream, position, nameLength, end);
            position += nameLength;
            if (end - position >= HeaderBytes)
            {
                ReadAt(stream, position, embedded);
                blipType = BinaryPrimitives.ReadUInt16LittleEndian(embedded[2..]);
                blipInstance = BinaryPrimitives.ReadUInt16LittleEndian(embedded) >> 4;
                Field(stream, position, HeaderBytes, end);
                position += HeaderBytes;
                hasBlip = blipType is >= BlipFirstType and <= BlipLastType;
            }
        }

        if (hasBlip)
        {
            Field(stream, position, UidBytes, end);
            position += UidBytes;
            if (Array.IndexOf(s_twoUidInstances, (ushort)blipInstance) >= 0)
            {
                Field(stream, position, UidBytes, end);
                position += UidBytes;
            }

            int leading = blipType is EmfType or WmfType or PictType ? MetafileHeaderBytes : TagBytes;
            Field(stream, position, leading, end);
            position += leading;
        }

        if (position < end)
        {
            Field(stream, position, end - position, end);
        }
    }

    // One field: a stream of the key of block 0 that starts at the first byte of the field. A field that the record does not hold in full is encrypted as far as it goes.
    private void Field(Stream stream, long start, long length, long end)
    {
        if (start >= end || length <= 0)
        {
            return;
        }

        _cipher.Initialize(_key);
        Process(stream, start, Math.Min(length, end - start));
    }

    // Applies the running keystream of the cipher to a range of the stream, in place, through the bounded buffer.
    private void Process(Stream stream, long start, long length)
    {
        byte[] buffer = _buffer ??= new byte[BufferBytes];
        long position = start;
        long remaining = length;
        while (remaining > 0)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            int chunk = (int)Math.Min(buffer.Length, remaining);
            Span<byte> window = buffer.AsSpan(0, chunk);
            stream.Position = position;
            stream.ReadExactly(window);
            _cipher.Process(window);
            stream.Position = position;
            stream.Write(window);
            position += chunk;
            remaining -= chunk;
        }
    }
}
