// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Threading;
using PowerSharp.Security;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>One file that the writer encrypts: its path in the package and its plaintext.</summary>
/// <param name="Path">The path in the package, as the manifest spells it.</param>
/// <param name="Plaintext">The plaintext, which must stay readable until the entry has been encrypted.</param>
internal readonly record struct OdfEntryInput(string Path, IBlobSource Plaintext);

/// <summary>One encrypted file: the ciphertext as the archive stores it, and what the manifest says about it.</summary>
/// <param name="Path">The path in the package.</param>
/// <param name="Ciphertext">The deflated and encrypted bytes. They live in the blob store of the encryptor.</param>
/// <param name="Data">The encryption data for <c>manifest:encryption-data</c>.</param>
/// <param name="Size">The size of the plaintext in bytes, for <c>manifest:size</c>.</param>
internal sealed record OdfEncryptedEntry(string Path, IBlobSource Ciphertext, OdfEncryptionData Data, long Size);

/// <summary>
/// Encrypts the entries of an ODF package that is saved with a password (OASIS ODF 1.4 Part 2, encryption; FR-ODP-346, FR-ODP-350, NFR-ODP-004):
/// every entry is compressed with raw DEFLATE, padded and encrypted with AES-256 in cipher-block-chaining mode under a key of its own, and
/// described by the <see cref="OdfEncryptionData"/> that the manifest records.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keys.</b> The start key is the SHA-256 of the UTF-8 encoding of the password, derived once when the encryptor is made (the encryptor does
/// not keep the password); the key of an entry is PBKDF2-HMAC-SHA1 of the start key with a random 16-byte salt of the entry and
/// <see cref="OdfEncryptionOptions.Pbkdf2Iterations"/> iterations, 32 bytes. The IV of the entry is 16 random bytes. The start key lives until
/// <see cref="Dispose"/> clears it; the key of an entry is derived into a buffer on the stack, copied into the cipher and cleared as soon as the
/// cipher exists, and the buffers of the pipeline are cleared when the entry is done (FR-ODP-350).
/// </para>
/// <para>
/// <b>Randomness.</b> Salts and IVs come from the <see cref="IRandomSource"/> of the encryptor, the system source unless a test injects the
/// deterministic one. <see cref="EncryptAll"/> draws them before any work starts, entry by entry in the order of the list (the salt, then the
/// IV), so that the output depends on the source and the order alone and not on how many threads ran.
/// </para>
/// <para>
/// <b>Output.</b> The checksum is <c>sha256-1k</c>: the SHA-256 of the first 1,024 bytes of the compressed data before it was encrypted, or of
/// all of it when it is shorter. <c>manifest:size</c> is the size of the plaintext. The ciphertext goes to the <see cref="BlobStore"/> of the
/// encryptor, which keeps it in memory or in a temporary file as its policy says, so memory does not depend on the size of the entry.
/// </para>
/// <para>
/// <b>Threads.</b> The key derivation is the slow part (100,000 iterations by default), so <see cref="EncryptAll"/> runs the entries through
/// <see cref="ParallelismPolicy"/>: in parallel where the platform has threads, in index order otherwise (NFR-ODP-004).
/// </para>
/// <para>
/// <b>AES-256-GCM.</b> With <see cref="OdfCipher.Aes256Gcm"/> (FR-ODP-347) the key is Argon2id of the start key (<see cref="OdfGcmCipher"/>,
/// with <see cref="OdfGcmCipher.DefaultArgon2"/>) and one random 16-byte salt for the whole save, derived once, on the first call that needs it,
/// and cleared by <see cref="Dispose"/>; every entry gets a random 12-byte nonce, drawn in the order of the list after the salt. The deflated entry
/// is encrypted in one piece and stored as the nonce, the ciphertext and the 16-byte tag; the manifest gets no checksum, because the tag
/// authenticates the entry, and names Argon2id as LibreOffice does.
/// </para>
/// <para>
/// Blowfish is never written (FR-ODP-345). The encryptor is thread-safe for <see cref="EncryptAll"/> calls only in so far as each call owns its
/// inputs; it is meant for one save.
/// </para>
/// </remarks>
internal sealed class OdfEntryEncryptor : IDisposable
{
    /// <summary>The <c>manifest:checksum-type</c> that is written: SHA-256 over the first 1,024 bytes of the compressed data.</summary>
    internal const string ChecksumTypeName = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k";

    /// <summary>The <c>manifest:start-key-generation-name</c> that is written: SHA-256 (XML Encryption 1.0).</summary>
    internal const string StartKeyGenerationNameSha256 = "http://www.w3.org/2001/04/xmlenc#sha256";

    /// <summary>The <c>manifest:key-derivation-name</c> that is written.</summary>
    internal const string KeyDerivationNamePbkdf2 = "PBKDF2";

    /// <summary>The size of the salt and of the IV: 16 bytes.</summary>
    internal const int SaltBytes = 16;

    /// <summary>The size of the stored bytes of an AES-GCM entry beyond its deflated plaintext: the nonce and the tag.</summary>
    internal const int GcmOverheadBytes = OdfGcmCipher.NonceBytes + OdfGcmCipher.TagBytes;

    private const string MetaInfPrefix = "META-INF/";

    private readonly OdfEncryptionOptions _options;
    private readonly OperationScope _scope;
    private readonly IRandomSource _random;
    private readonly int _compressionLevel;
    private readonly int? _maxDegreeOfParallelism;
    private readonly object _gcmGate = new();
    private readonly bool _usesSessionKey;
    private byte[]? _startKey;
    private byte[]? _gcmKey;
    private byte[]? _gcmSalt;

    /// <summary>Initializes an encryptor for one save.</summary>
    /// <param name="password">The password. Its start key is derived at once; the encryptor does not keep it and the caller disposes it.</param>
    /// <param name="options">The encryption options: the cipher, the number of PBKDF2 iterations and whether the thumbnail is encrypted.</param>
    /// <param name="store">The store that receives the ciphertext of the entries; it must outlive the encryptor and the package that is written from it.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="random">The source of salts and IVs, or <see langword="null"/> for <see cref="RandomSource.System"/>.</param>
    /// <param name="compressionLevel">The level of raw DEFLATE, 0 to 9; the default is 6, the level of the ZIP writer.</param>
    /// <param name="maxDegreeOfParallelism">The largest number of entries that are encrypted at once, or <see langword="null"/> for the number of processors.</param>
    /// <exception cref="ArgumentNullException"><paramref name="password"/>, <paramref name="options"/>, <paramref name="store"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The password is empty or too long, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="compressionLevel"/> is outside 0 to 9, or <paramref name="maxDegreeOfParallelism"/> is below 1.</exception>
    /// <exception cref="ObjectDisposedException">The password is disposed.</exception>
    internal OdfEntryEncryptor(
        SecretValue password,
        OdfEncryptionOptions options,
        BlobStore store,
        OperationScope scope,
        IRandomSource? random = null,
        int compressionLevel = 6,
        int? maxDegreeOfParallelism = null)
        : this(options, store, scope, random, compressionLevel, maxDegreeOfParallelism)
    {
        SecretValue.ValidatePassword(password);
        _startKey = OdfEntryDecryptor.Hash(password, sha256: true);
    }

    // The session key takes the place of the start key: it is the key of every entry.
    private OdfEntryEncryptor(byte[] sessionKey, OdfEncryptionOptions options, BlobStore store, OperationScope scope)
        : this(options, store, scope, random: null, compressionLevel: 6, maxDegreeOfParallelism: null)
    {
        _startKey = sessionKey;
        _usesSessionKey = true;
        EncryptedKeys = OdfPgpKeyInfo.Create(sessionKey, options.OpenPgpRecipients, scope.TimeProvider.GetUtcNow());
    }

    private OdfEntryEncryptor(OdfEncryptionOptions options, BlobStore store, OperationScope scope, IRandomSource? random, int compressionLevel, int? maxDegreeOfParallelism)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scope);
        options.Validate();
        ArgumentOutOfRangeException.ThrowIfNegative(compressionLevel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(compressionLevel, 9);
        if (maxDegreeOfParallelism is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDegreeOfParallelism), maxDegreeOfParallelism, "The degree of parallelism must be at least 1.");
        }

        _options = options;
        Store = store;
        _scope = scope;
        _random = random ?? RandomSource.System;
        _compressionLevel = compressionLevel;
        _maxDegreeOfParallelism = maxDegreeOfParallelism;
    }

    /// <summary>Gets the session key for each OpenPGP recipient, which the manifest holds (FR-ODP-349); empty when a password encrypts the package.</summary>
    internal ImmutableArray<OdfPgpKeyInfo> EncryptedKeys { get; } = [];

    /// <summary>Gets the store that holds the ciphertext of the entries. The package writer also puts what it must keep for the archive there.</summary>
    internal BlobStore Store { get; }

    /// <summary>Gets a value indicating whether the thumbnail is encrypted with the other entries; otherwise it is left out of the package.</summary>
    internal bool EncryptsThumbnail => _options.EncryptThumbnail;

    /// <summary>Creates an encryptor for the OpenPGP recipients of the options (FR-ODP-349): a random session key encrypts every entry and is itself encrypted to each recipient.</summary>
    /// <param name="options">The encryption options with the recipients.</param>
    /// <param name="store">The store that receives the ciphertext of the entries.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The encryptor.</returns>
    /// <exception cref="ArgumentException">The options are invalid, or the key of a recipient has expired.</exception>
    internal static OdfEntryEncryptor ForRecipients(OdfEncryptionOptions options, BlobStore store, OperationScope scope)
    {
        byte[] sessionKey = GC.AllocateUninitializedArray<byte>(OdfPgpKeyInfo.SessionKeyBytes, pinned: true);
        RandomSource.System.Fill(sessionKey);
        try
        {
            return new OdfEntryEncryptor(sessionKey, options, store, scope);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(sessionKey);
            throw;
        }
    }

    /// <summary>
    /// Tells whether an entry of the package is encrypted: every entry except <c>mimetype</c>, the manifest and the other files of
    /// <c>META-INF/</c>, which hold the signatures and are neither listed in the manifest nor encrypted (FR-ODP-346). A directory has no content.
    /// </summary>
    /// <param name="path">The path in the package.</param>
    /// <returns><see langword="true"/> when the entry is encrypted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    internal static bool IsEncrypted(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Length != 0
            && !path.EndsWith('/')
            && !string.Equals(path, OdfFormatDetection.MimetypeEntryName, StringComparison.Ordinal)
            && !path.StartsWith(MetaInfPrefix, StringComparison.Ordinal);
    }

    /// <summary>Tells whether the package leaves an entry out: the thumbnail, unless <see cref="OdfEncryptionOptions.EncryptThumbnail"/> is set (FR-ODP-346).</summary>
    /// <param name="path">The path in the package.</param>
    /// <returns><see langword="true"/> when the entry must not be written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    internal bool IsOmitted(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return !_options.EncryptThumbnail && string.Equals(path, OdfResourceRegistry.ThumbnailPath, StringComparison.Ordinal);
    }

    /// <summary>Encrypts one entry. See <see cref="EncryptAll"/>.</summary>
    /// <param name="path">The path in the package.</param>
    /// <param name="plaintext">The content of the file.</param>
    /// <returns>The ciphertext and its description.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The encryptor is disposed.</exception>
    /// <exception cref="UnsupportedFormatException">The cipher of the options is AES-256-GCM and the platform does not implement it (PS2336).</exception>
    /// <exception cref="ResourceLimitExceededException">The entry exceeds a limit of the operation, or the store cannot take the ciphertext (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal OdfEncryptedEntry Encrypt(string path, IBlobSource plaintext)
    {
        return EncryptAll([new OdfEntryInput(path, plaintext)])[0];
    }

    /// <summary>
    /// Encrypts entries: draws the salt and the IV of every entry in order, then derives the keys and encrypts the entries in parallel where the
    /// platform has threads.
    /// </summary>
    /// <param name="inputs">The files to encrypt, in the order that decides which random bytes each one gets.</param>
    /// <returns>The encrypted entries, in the order of <paramref name="inputs"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inputs"/> or one of its members is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A path is not one that the package encrypts (see <see cref="IsEncrypted"/>).</exception>
    /// <exception cref="ObjectDisposedException">The encryptor is disposed.</exception>
    /// <exception cref="UnsupportedFormatException">The cipher of the options is AES-256-GCM and the platform does not implement it (PS2336).</exception>
    /// <exception cref="ResourceLimitExceededException">An entry exceeds a limit of the operation, the Argon2id memory exceeds the memory budget, or the store cannot take the ciphertext (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal IReadOnlyList<OdfEncryptedEntry> EncryptAll(IReadOnlyList<OdfEntryInput> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        byte[] startKey = Volatile.Read(ref _startKey) ?? throw new ObjectDisposedException(nameof(OdfEntryEncryptor));
        bool gcm = _options.Cipher == OdfCipher.Aes256Gcm;
        if (gcm && !OdfGcmCipher.IsSupported)
        {
            ThrowUnsupported("AES-256-GCM encryption is not implemented on this platform.");
        }

        long limit = _scope.Limits.MaxEntryUncompressedBytes;
        foreach (OdfEntryInput input in inputs)
        {
            ArgumentNullException.ThrowIfNull(input.Path, nameof(inputs));
            ArgumentNullException.ThrowIfNull(input.Plaintext, nameof(inputs));
            if (!IsEncrypted(input.Path))
            {
                throw new ArgumentException("The package does not encrypt the entry " + input.Path + ".", nameof(inputs));
            }

            if (input.Plaintext.Length > limit)
            {
                _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, limit, input.Plaintext.Length, new DiagnosticLocation(PartName: MessageText.Sanitize(input.Path)));
            }
        }

        // The random values are drawn first and in order, so the output does not depend on which thread gets to an entry first. AES-GCM draws the
        // salt of the save once, before the nonces of the first call.
        byte[]? gcmKey = !gcm ? null : _usesSessionKey ? startKey : GetGcmKey(startKey);
        byte[][] salts = new byte[inputs.Count][];
        byte[][] vectors = new byte[inputs.Count][];
        for (int index = 0; index < inputs.Count; index++)
        {
            salts[index] = _usesSessionKey ? [] : gcm ? _gcmSalt! : RandomSource.GetBytes(_random, SaltBytes);
            vectors[index] = RandomSource.GetBytes(_random, gcm ? OdfGcmCipher.NonceBytes : SaltBytes);
        }

        var results = new OdfEncryptedEntry[inputs.Count];
        try
        {
            ParallelismPolicy.ForEach(
                inputs,
                _maxDegreeOfParallelism,
                (input, index) => results[index] = gcm
                    ? EncryptOneGcm(gcmKey!, input, salts[index], vectors[index])
                    : EncryptOne(startKey, input, salts[index], vectors[index]),
                _scope.Cancellation);
        }
        catch (AggregateException exception) when (exception.InnerExceptions.Count > 0)
        {
            ExceptionDispatchInfo.Capture(exception.InnerExceptions[0]).Throw();
        }

        return results;
    }

    /// <summary>Clears the start key and the AES-GCM key. Entries that were encrypted stay valid; later calls fail.</summary>
    public void Dispose()
    {
        byte[]? key = Interlocked.Exchange(ref _startKey, null);
        if (key is not null)
        {
            CryptographicOperations.ZeroMemory(key);
        }

        lock (_gcmGate)
        {
            if (_gcmKey is not null)
            {
                CryptographicOperations.ZeroMemory(_gcmKey);
                _gcmKey = null;
            }
        }
    }

    // The AES-GCM key of the save: Argon2id of the start key with one salt for the package, derived on first use (FR-ODP-347).
    private byte[] GetGcmKey(byte[] startKey)
    {
        lock (_gcmGate)
        {
            if (_gcmKey is null)
            {
                byte[] salt = RandomSource.GetBytes(_random, SaltBytes);
                byte[] key = GC.AllocateUninitializedArray<byte>(OdfGcmCipher.KeyBytes, pinned: true);
                try
                {
                    OdfGcmCipher.DeriveArgon2Key(startKey, salt, OdfGcmCipher.DefaultArgon2, key, _scope, partName: null);
                }
                catch
                {
                    CryptographicOperations.ZeroMemory(key);
                    throw;
                }

                _gcmSalt = salt;
                _gcmKey = key;
            }

            return _gcmKey;
        }
    }

    // Deflates the entry into memory, encrypts it in one piece and stores the nonce, the ciphertext and the tag; the buffers that held the compressed
    // plaintext are cleared.
    private OdfEncryptedEntry EncryptOneGcm(byte[] key, OdfEntryInput input, byte[] salt, byte[] nonce)
    {
        string partName = MessageText.Sanitize(input.Path);
        long limit = _scope.Limits.MaxEntryUncompressedBytes;
        var compressed = new MemoryStream();
        byte[] chunk = new byte[OdfEncryptingStream.ChunkBytes];
        long plainLength = 0;
        try
        {
            CancellationCheckpoint checkpoint = _scope.CreateCheckpoint(1);
            using (Stream source = input.Plaintext.OpenRead())
            using (var deflate = new DeflateStream(compressed, new ZLibCompressionOptions { CompressionLevel = _compressionLevel, CompressionStrategy = ZLibCompressionStrategy.Default }, leaveOpen: true))
            {
                int read;
                while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
                {
                    checkpoint.Check();
                    plainLength += read;
                    if (plainLength > limit)
                    {
                        _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, limit, plainLength, new DiagnosticLocation(PartName: partName));
                    }

                    deflate.Write(chunk, 0, read);
                }
            }

            ReadOnlySpan<byte> deflated = compressed.GetBuffer().AsSpan(0, (int)compressed.Length);
            byte[] sealedBytes = GC.AllocateUninitializedArray<byte>(deflated.Length + GcmOverheadBytes);
            nonce.CopyTo(sealedBytes, 0);
            OdfGcmCipher.Seal(key, nonce, deflated, sealedBytes.AsSpan(OdfGcmCipher.NonceBytes));
            BlobId id;
            using (var stored = new MemoryStream(sealedBytes, writable: false))
            {
                id = Store.Add(stored, _scope.Cancellation);
            }

            var data = new OdfEncryptionData(
                ChecksumType: null,
                Checksum: [],
                AlgorithmName: OdfEncryptionData.Aes256GcmName,
                InitialisationVector: ImmutableArray.Create(nonce),
                StartKeyGenerationName: StartKeyGenerationNameSha256,
                StartKeySize: OdfEncryptionData.Aes256KeyLength,
                KeyDerivationName: OdfGcmCipher.Argon2idName,
                KeySize: OdfEncryptionData.Aes256KeyLength,
                IterationCount: null,
                Salt: ImmutableArray.Create(salt),
                HasKeyInfo: false,
                Argon2Iterations: OdfGcmCipher.DefaultArgon2.Iterations,
                Argon2MemoryKiB: OdfGcmCipher.DefaultArgon2.MemoryKiB,
                Argon2Lanes: OdfGcmCipher.DefaultArgon2.Lanes);
            return new OdfEncryptedEntry(input.Path, Store.Get(id), _usesSessionKey ? WithSessionKey(data) : data, plainLength);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(compressed.GetBuffer());
            compressed.Dispose();
            CryptographicOperations.ZeroMemory(chunk);
        }
    }

    // The key of the entry is derived on the stack and cleared as soon as the cipher has copied it.
    private OdfEncryptedEntry EncryptOne(byte[] startKey, OdfEntryInput input, byte[] salt, byte[] vector)
    {
        string partName = MessageText.Sanitize(input.Path);
        int iterations = _options.Pbkdf2Iterations;
        Span<byte> key = stackalloc byte[OdfEncryptionData.Aes256KeyLength];
        Stream source = input.Plaintext.OpenRead();
        OdfEncryptingStream stream;
        try
        {
            if (_usesSessionKey)
            {
                startKey.CopyTo(key);
            }
            else
            {
                Rfc2898DeriveBytes.Pbkdf2(startKey, salt, key, iterations, HashAlgorithmName.SHA1);
            }

            stream = new OdfEncryptingStream(source, key, vector, _compressionLevel, partName, _scope);
        }
        catch
        {
            source.Dispose();
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        using (stream)
        {
            BlobId id = Store.Add(stream, _scope.Cancellation);
            var data = new OdfEncryptionData(
                ChecksumType: ChecksumTypeName,
                Checksum: ImmutableArray.Create(stream.Checksum),
                AlgorithmName: OdfEncryptionData.Aes256CbcName,
                InitialisationVector: ImmutableArray.Create(vector),
                StartKeyGenerationName: StartKeyGenerationNameSha256,
                StartKeySize: OdfEncryptionData.Aes256KeyLength,
                KeyDerivationName: KeyDerivationNamePbkdf2,
                KeySize: OdfEncryptionData.Aes256KeyLength,
                IterationCount: iterations,
                Salt: ImmutableArray.Create(salt),
                HasKeyInfo: false);
            return new OdfEncryptedEntry(input.Path, Store.Get(id), _usesSessionKey ? WithSessionKey(data) : data, stream.PlainLength);
        }
    }

    // The schema gives an entry under the session key a derivation of the name PGP and nothing else about its key.
    private static OdfEncryptionData WithSessionKey(OdfEncryptionData data)
    {
        return new OdfEncryptionData(
            data.ChecksumType,
            data.Checksum,
            data.AlgorithmName,
            data.InitialisationVector,
            StartKeyGenerationName: null,
            StartKeySize: null,
            KeyDerivationName: OdfPgpKeyInfo.DerivationName,
            KeySize: null,
            IterationCount: null,
            Salt: [],
            HasKeyInfo: false);
    }

    [DoesNotReturn]
    private void ThrowUnsupported(string message)
    {
        var exception = new UnsupportedFormatException(DiagnosticDescriptors.UnsupportedEncryptionAlgorithm.Code, message, null);
        _scope.Diagnostics.ReportAndThrow(DiagnosticDescriptors.UnsupportedEncryptionAlgorithm, exception);
    }
}
