// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Kdf;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// Reads the encrypted entries of an ODF package (OASIS ODF 1.4 Part 2, section on encryption; FR-ODP-341, FR-ODP-342, FR-ODP-343, FR-ODP-344,
/// FR-ODP-350): it turns the start key of a password and the encryption data of a <c>manifest:file-entry</c> into the key of the entry, decrypts
/// the entry as a stream, inflates it with raw DEFLATE under the limits of the operation, and checks its size and its checksum.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keys.</b> The start key is the hash (SHA-1 or SHA-256, as <see cref="OdfEncryptionData.StartKeyHash"/> says) of the UTF-8 encoding of the
/// password; the key of an entry is PBKDF2-HMAC-SHA1 of the start key with the salt and the iteration count of the entry, 32 bytes for AES-256 and
/// 16 for Blowfish. The start keys are derived once per decryptor and kept until <see cref="Dispose"/> clears them; the keys of entries live only
/// as long as the cipher of the entry, and every buffer that held a password or a key is cleared (FR-ODP-350). The decryptor never owns the
/// password and never keeps text of it. <c>manifest:key-size</c> of <c>manifest:start-key-generation</c> is not used: the start key is the whole
/// digest, which is what producers write and read. When the manifest names Argon2id instead of PBKDF2, the key is Argon2id of the start key
/// (<see cref="OdfGcmCipher.DeriveArgon2Key"/>); such keys are cached per salt and parameters until <see cref="Dispose"/>, because producers that
/// write Argon2id use one salt for the whole package and the derivation is expensive by design, and they are derived one at a time.
/// </para>
/// <para>
/// <b>Pipeline.</b> <see cref="Open"/> chains the ciphertext through <see cref="OdfDecryptingStream"/> (CBC with padding judged by its count byte,
/// the checksum over the first 1,024 bytes of the decrypted, still compressed data), a raw <see cref="DeflateStream"/>,
/// <see cref="DecompressionMonitorStream"/> (the entry, ratio and total limits of chapter 5, on what is produced) and
/// <see cref="OdfInflatedEntryStream"/> (<c>manifest:size</c>). Everything streams: no stage holds more than a chunk. An AES-GCM entry is the
/// exception: it is read whole, its tag verified and only then inflated, as <see cref="OdfGcmCipher"/> explains.
/// </para>
/// <para>
/// <b>Failures.</b> A checksum that does not match is <see cref="InvalidPasswordException"/> until a checksum of this decryptor has matched once
/// (the first verified entry decides, FR-ODP-343), and a damaged entry (<see cref="CorruptDocumentException"/>, PS3208) afterwards; an AES-GCM
/// entry whose authentication tag does not verify is judged the same way (FR-ODP-347). The other
/// failures are damage whatever the password: a ciphertext that ends inside a block, padding that is not valid after the checksum matched, data
/// that does not inflate, a size that differs from <c>manifest:size</c>. Data that the library cannot decrypt is rejected as
/// <see cref="OdfEncryptionData.Check"/> says (PS2336, PS3208). Blowfish in CFB mode needs an <see cref="OdfEntryCipherFactory"/>; without one the
/// entry is PS2336.
/// </para>
/// <para>
/// The decryptor is thread-safe for <see cref="Open"/> and <see cref="CheckPassword"/> (the start keys are derived under a lock), and each stream
/// that it returns is used by one thread.
/// </para>
/// </remarks>
internal sealed class OdfEntryDecryptor : IDisposable
{
    /// <summary>The size of the chunks in which the ciphertext is read and decrypted: 16 KiB.</summary>
    internal const int DefaultChunkBytes = 16 * 1024;

    private readonly SecretValue? _password;
    private readonly byte[]? _sessionKey;
    private readonly OperationScope _scope;
    private readonly OdfEntryCipherFactory? _blowfish;
    private readonly int _chunkBytes;
    private readonly object _gate = new();
    private readonly object _argon2Gate = new();
    private readonly Dictionary<string, byte[]> _argon2Keys = new(StringComparer.Ordinal);
    private byte[]? _startSha1;
    private byte[]? _startSha256;
    private int _confirmed;
    private int _disposed;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="password">The password; it must stay valid as long as the decryptor derives start keys (until the first entry of each hash was opened), and the decryptor does not dispose it.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="blowfishFactory">Creates the transform of an entry that uses Blowfish in CFB mode (T23.14.02), or <see langword="null"/> to reject such entries with PS2336.</param>
    /// <param name="chunkBytes">The size of the chunks in bytes, a multiple of 16 and at least 16; tests use small values to cross chunk boundaries.</param>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="chunkBytes"/> is not a positive multiple of 16.</exception>
    internal OdfEntryDecryptor(SecretValue password, OperationScope scope, OdfEntryCipherFactory? blowfishFactory = null, int chunkBytes = DefaultChunkBytes)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(scope);
        if (chunkBytes < 16 || chunkBytes % 16 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkBytes), chunkBytes, "The chunk size must be a positive multiple of 16.");
        }

        _password = password;
        _scope = scope;
        _blowfish = blowfishFactory;
        _chunkBytes = chunkBytes;
    }

    private OdfEntryDecryptor(OperationScope scope, byte[] sessionKey)
    {
        _sessionKey = sessionKey;
        _scope = scope;
        _chunkBytes = DefaultChunkBytes;

        // The OpenPGP message has an integrity code, so the key is the right one, and what does not match it is damaged.
        _confirmed = 1;
    }

    /// <summary>Gets a value indicating whether a checksum has matched: the password is then known to be the right one.</summary>
    internal bool IsPasswordConfirmed => Volatile.Read(ref _confirmed) != 0;

    /// <summary>Creates a decryptor for a package that is encrypted to OpenPGP recipients (FR-ODP-349).</summary>
    /// <param name="sessionKey">The session key of the package; the decryptor keeps a copy until it is disposed.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The decryptor, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    internal static OdfEntryDecryptor ForSessionKey(ReadOnlySpan<byte> sessionKey, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return new OdfEntryDecryptor(scope, sessionKey.ToArray());
    }

    /// <summary>
    /// Finds the entry that tells a wrong password from a right one: the first encrypted entry of the manifest, in manifest order, that has a
    /// checksum type (FR-ODP-343) or is encrypted with AES-GCM, whose tag authenticates it (FR-ODP-347).
    /// </summary>
    /// <param name="manifest">The manifest of the package.</param>
    /// <returns>The entry, or <see langword="null"/> when no encrypted entry has a checksum.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> is <see langword="null"/>.</exception>
    internal static ManifestEntry? FindVerifiableEntry(OdfManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        foreach (ManifestEntry entry in manifest.Entries)
        {
            if (entry.Encryption is { } data && (data.ChecksumKind != OdfChecksumKind.None || data.Cipher == OdfEntryCipher.Aes256Gcm))
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>
    /// Creates the function that <see cref="OdfEncryption.Unlock"/> calls to check one password (FR-ODP-343): it derives the key of the first
    /// verifiable entry (<see cref="FindVerifiableEntry"/>) with the candidate, decrypts the first 1,024 bytes of the entry and compares their checksum
    /// (or, for AES-GCM, decrypts the entry and verifies its tag). It decrypts nothing else and keeps nothing of the password. When no entry can be
    /// verified, nothing can be checked and every password passes.
    /// </summary>
    /// <param name="manifest">The manifest of the package.</param>
    /// <param name="openEncrypted">Opens the stored bytes of an entry (the ciphertext); the verifier disposes the stream.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="blowfishFactory">Creates the transform of a Blowfish entry, or <see langword="null"/>.</param>
    /// <returns>The check for <see cref="OdfEncryption.Unlock"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="blowfishFactory"/> is <see langword="null"/>.</exception>
    internal static Func<SecretValue, bool> CreatePasswordVerifier(
        OdfManifest manifest,
        Func<ManifestEntry, Stream> openEncrypted,
        OperationScope scope,
        OdfEntryCipherFactory? blowfishFactory = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(openEncrypted);
        ArgumentNullException.ThrowIfNull(scope);
        ManifestEntry? entry = FindVerifiableEntry(manifest);
        if (entry is null)
        {
            return static _ => true;
        }

        return candidate =>
        {
            using var decryptor = new OdfEntryDecryptor(candidate, scope, blowfishFactory);
            return decryptor.CheckPassword(entry, openEncrypted(entry));
        };
    }

    /// <summary>
    /// Checks the password against the checksum of an entry: decrypts as much of the start of the entry as the checksum covers and compares it
    /// (FR-ODP-343). The result does not depend on the rest of the entry, which is not read. An AES-GCM entry is read and decrypted whole, and the
    /// result is whether its tag verifies (FR-ODP-347).
    /// </summary>
    /// <param name="entry">An encrypted entry of the manifest.</param>
    /// <param name="encrypted">The stored bytes of the entry, at their start; they are disposed with the call.</param>
    /// <returns><see langword="true"/> when the checksum matches, or the entry has no checksum type; <see langword="false"/> when it does not.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not encrypted.</exception>
    /// <exception cref="UnsupportedFormatException">The entry uses an algorithm that is not supported (PS2336).</exception>
    /// <exception cref="CorruptDocumentException">The encryption data contradicts the algorithm, or the ciphertext ends inside a block or has no block, or an AES-GCM entry is shorter than its tag (PS3208).</exception>
    /// <exception cref="ResourceLimitExceededException">The key derivation or an AES-GCM entry exceeds a limit of the operation (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal bool CheckPassword(ManifestEntry entry, Stream encrypted)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(encrypted);
        try
        {
            if (entry.Encryption?.Cipher == OdfEntryCipher.Aes256Gcm)
            {
                using RentedBuffer<byte>? plaintext = DecryptGcm(entry, encrypted, verifyOnly: true, out _);
                encrypted.Dispose();
                return plaintext is not null;
            }

            using OdfDecryptingStream stream = CreateDecryptingStream(entry, encrypted, verifyOnly: true);
            return stream.TryVerifyHead();
        }
        catch
        {
            encrypted.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Opens the plaintext of an encrypted entry: decrypted, inflated and checked (FR-ODP-343, FR-ODP-344). The stream is lazy, forward-only and
    /// bounded by the limits of the operation; the checksum is judged on the first read, the size at the end of the data.
    /// </summary>
    /// <param name="entry">An encrypted entry of the manifest.</param>
    /// <param name="encrypted">The stored bytes of the entry, at their start; they are disposed with the result (or at once when opening fails).</param>
    /// <returns>The uncompressed bytes of the entry; dispose them when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not encrypted.</exception>
    /// <exception cref="ObjectDisposedException">The decryptor is disposed.</exception>
    /// <exception cref="UnsupportedFormatException">The entry uses an algorithm that is not supported (PS2336).</exception>
    /// <exception cref="CorruptDocumentException">The encryption data contradicts the algorithm (PS3208). On reads: the ciphertext or the compressed data is damaged, or the size differs from <c>manifest:size</c> (PS3208).</exception>
    /// <exception cref="InvalidPasswordException">On the first read: the checksum of the entry does not match and no checksum matched before (the password is wrong). For AES-GCM, when the call opens the entry: its tag does not verify and no password was confirmed before.</exception>
    /// <exception cref="ResourceLimitExceededException"><c>manifest:size</c>, or what the entry inflates to, exceeds a limit of the operation (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal Stream Open(ManifestEntry entry, Stream encrypted)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(encrypted);
        Stream? decrypting = null;
        try
        {
            string partName = MessageText.Sanitize(entry.FullPath);
            RequireDeclaredSizeWithinLimit(entry, partName);
            if (entry.Encryption?.Cipher == OdfEntryCipher.Aes256Gcm)
            {
                RentedBuffer<byte> plaintext = DecryptGcm(entry, encrypted, verifyOnly: false, out int length)!;
                encrypted.Dispose();
                decrypting = new OdfGcmPlaintextStream(plaintext, length);
            }
            else
            {
                decrypting = CreateDecryptingStream(entry, encrypted, verifyOnly: false);
            }

            var counting = new CountingStream(decrypting, leaveOpen: true);
            var deflate = new DeflateStream(counting, CompressionMode.Decompress, leaveOpen: true);
            var location = new DiagnosticLocation(PartName: partName);
            var monitor = new DecompressionMonitorStream(deflate, counting, _scope.Budget, declaredSize: null, location);
            long? declared = entry.Size is { } size && size >= 0 ? size : null;
            return new OdfInflatedEntryStream(this, monitor, decrypting, [monitor, counting, decrypting], declared, partName);
        }
        catch
        {
            if (decrypting is null)
            {
                encrypted.Dispose();
            }
            else
            {
                decrypting.Dispose();
            }

            throw;
        }
    }

    /// <summary>Clears the start keys and the cached Argon2id keys. Streams that were opened stay valid; later opens fail.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        lock (_gate)
        {
            Clear(ref _startSha1);
            Clear(ref _startSha256);
            CryptographicOperations.ZeroMemory(_sessionKey);
        }

        lock (_argon2Gate)
        {
            foreach (byte[] key in _argon2Keys.Values)
            {
                CryptographicOperations.ZeroMemory(key);
            }

            _argon2Keys.Clear();
        }
    }

    /// <summary>Records that a checksum matched: a later mismatch is damage and no longer a wrong password.</summary>
    internal void ConfirmPassword()
    {
        Volatile.Write(ref _confirmed, 1);
    }

    /// <summary>Reports and throws the failure of a checksum that does not match: a wrong password until a checksum matched, damage afterwards.</summary>
    /// <param name="partName">The name of the entry, already sanitized.</param>
    [DoesNotReturn]
    internal void ThrowChecksumMismatch(string partName)
    {
        var location = new DiagnosticLocation(PartName: partName);
        if (IsPasswordConfirmed)
        {
            const string Damaged = "The checksum of the decrypted entry does not match; the entry is damaged.";
            var damage = new CorruptDocumentException(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure.Code, Damaged, location, null);
            _scope.Diagnostics.ReportAndThrow(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, damage, location);
        }

        ThrowWrongPassword("The password does not decrypt the entry: the checksum of its first 1024 bytes does not match.", location);
    }

    /// <summary>Reports and throws the failure of an AES-GCM tag that does not verify: a wrong password until a password was confirmed, damage afterwards.</summary>
    /// <param name="partName">The name of the entry, already sanitized.</param>
    [DoesNotReturn]
    internal void ThrowTagMismatch(string partName)
    {
        if (IsPasswordConfirmed)
        {
            ThrowCorrupt(partName, "The authentication tag of the encrypted entry does not verify; the entry is damaged.");
        }

        ThrowWrongPassword("The password does not decrypt the entry: its authentication tag does not verify.", new DiagnosticLocation(PartName: partName));
    }

    /// <summary>Reports PS3208 for a damaged entry and throws <see cref="CorruptDocumentException"/>.</summary>
    /// <param name="partName">The name of the entry, already sanitized.</param>
    /// <param name="message">The message; it names no text of the document.</param>
    [DoesNotReturn]
    internal void ThrowCorrupt(string partName, string message)
    {
        var location = new DiagnosticLocation(PartName: partName);
        var exception = new CorruptDocumentException(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure.Code, message, location, null);
        _scope.Diagnostics.ReportAndThrow(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, exception, location);
    }

    // The declared size is checked against the limit before anything is read (it may not be believed, and the limits bound the output anyway).
    private void RequireDeclaredSizeWithinLimit(ManifestEntry entry, string partName)
    {
        long limit = _scope.Limits.MaxEntryUncompressedBytes;
        if (entry.Size is { } declared && declared > limit)
        {
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, limit, declared, new DiagnosticLocation(PartName: partName));
        }
    }

    private OdfDecryptingStream CreateDecryptingStream(ManifestEntry entry, Stream encrypted, bool verifyOnly)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        OdfEncryptionData data = entry.Encryption ?? throw new ArgumentException("The entry is not encrypted.", nameof(entry));
        string partName = MessageText.Sanitize(entry.FullPath);
        if (data.Check(partName) is { } rejection)
        {
            ThrowRejection(rejection);
        }

        IOdfEntryCipher cipher = CreateCipher(data, partName);
        try
        {
            return new OdfDecryptingStream(this, encrypted, cipher, data, partName, _scope, _chunkBytes, verifyOnly);
        }
        catch
        {
            cipher.Dispose();
            throw;
        }
    }

    // Derives the key of the entry and gives it to the cipher; the key is cleared whatever happens.
    private IOdfEntryCipher CreateCipher(OdfEncryptionData data, string partName)
    {
        OdfEntryCipher kind = data.Cipher;
        if (kind == OdfEntryCipher.BlowfishCfb && _blowfish is null)
        {
            ThrowUnsupported(partName, "The entry is encrypted with Blowfish, which this reader cannot decrypt.");
        }

        Span<byte> key = stackalloc byte[data.ExpectedKeyLength!.Value];
        try
        {
            DeriveKey(data, partName, key);
            return kind == OdfEntryCipher.Aes256Cbc
                ? new OdfAesCbcEntryCipher(key, data.InitialisationVector.AsSpan())
                : _blowfish!(key, data.InitialisationVector.AsSpan());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    // Checks the data, derives the key and decrypts an AES-GCM entry whole. Returns the plaintext (the caller disposes it), or null when the tag does
    // not verify and only a check was asked for; otherwise a failed tag throws. The stored bytes are left for the caller to dispose.
    private RentedBuffer<byte>? DecryptGcm(ManifestEntry entry, Stream encrypted, bool verifyOnly, out int length)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        OdfEncryptionData data = entry.Encryption ?? throw new ArgumentException("The entry is not encrypted.", nameof(entry));
        string partName = MessageText.Sanitize(entry.FullPath);
        if (data.Check(partName) is { } rejection)
        {
            ThrowRejection(rejection);
        }

        Span<byte> key = stackalloc byte[OdfGcmCipher.KeyBytes];
        RentedBuffer<byte>? plaintext = null;
        try
        {
            DeriveKey(data, partName, key);
            using RentedBuffer<byte> payload = OdfGcmCipher.ReadPayload(encrypted, _scope, partName, out int stored);
            if (stored < OdfGcmCipher.TagBytes)
            {
                ThrowCorrupt(partName, "The encrypted entry is shorter than its authentication tag.");
            }

            // The nonce comes first in the stored bytes. Earlier versions of this library left it out there.
            ReadOnlySpan<byte> nonce = data.InitialisationVector.AsSpan();
            int start = stored >= OdfGcmCipher.NonceBytes + OdfGcmCipher.TagBytes && CryptographicOperations.FixedTimeEquals(payload.Span[..nonce.Length], nonce) ? nonce.Length : 0;
            length = stored - start - OdfGcmCipher.TagBytes;
            plaintext = _scope.Buffers.Rent<byte>(length, clearOnReturn: true);
            if (OdfGcmCipher.TryOpen(key, nonce, payload.Span[start..stored], plaintext.Span))
            {
                ConfirmPassword();
                RentedBuffer<byte> result = plaintext;
                plaintext = null;
                return result;
            }

            if (!verifyOnly)
            {
                ThrowTagMismatch(partName);
            }

            length = 0;
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            plaintext?.Dispose();
        }
    }

    // The key of an entry: PBKDF2-HMAC-SHA1 or Argon2id of the start key with the salt of the entry (FR-ODP-341, FR-ODP-347).
    private void DeriveKey(OdfEncryptionData data, string partName, Span<byte> key)
    {
        if ((data.KeyDerivation == OdfKeyDerivation.OpenPgp) != (_sessionKey is not null))
        {
            ThrowUnsupported(partName, "The entry is not encrypted with the kind of key that opened the package.");
        }

        if (_sessionKey is not null)
        {
            _sessionKey.CopyTo(key);
            return;
        }

        byte[] startKey = GetStartKey(data.StartKeyHash);
        if (data.KeyDerivation == OdfKeyDerivation.Argon2id)
        {
            DeriveArgon2Key(startKey, data, partName, key);
            return;
        }

        if (data.IterationCount is not >= 1)
        {
            ThrowCorrupt(partName, "The key derivation of the entry has no valid iteration count.");
        }

        // The derivation of one entry cannot be cancelled, so the number of iterations is the limit of its time.
        _scope.Cancellation.ThrowIfCancellationRequested();
        _ = _scope.Budget.Check(LimitIds.MaxEncryptionSpinCount, data.IterationCount!.Value, new DiagnosticLocation(PartName: partName));
        Rfc2898DeriveBytes.Pbkdf2(startKey, data.Salt.AsSpan(), key, data.IterationCount!.Value, HashAlgorithmName.SHA1);
    }

    // Argon2id keys are cached per start key hash, salt and parameters (the cache key holds public values only) and derived one at a time, which
    // also bounds the memory that derivations hold at once.
    private void DeriveArgon2Key(byte[] startKey, OdfEncryptionData data, string partName, Span<byte> key)
    {
        Argon2Parameters parameters = data.Argon2Parameters!.Value;
        string cacheKey = string.Create(
            CultureInfo.InvariantCulture,
            $"{(int)data.StartKeyHash}|{parameters.Iterations}|{parameters.MemoryKiB}|{parameters.Lanes}|{key.Length}|{Convert.ToBase64String(data.Salt.AsSpan())}");
        lock (_argon2Gate)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            if (!_argon2Keys.TryGetValue(cacheKey, out byte[]? derived))
            {
                derived = GC.AllocateUninitializedArray<byte>(key.Length, pinned: true);
                try
                {
                    OdfGcmCipher.DeriveArgon2Key(startKey, data.Salt.AsSpan(), parameters, derived, _scope, partName);
                }
                catch
                {
                    CryptographicOperations.ZeroMemory(derived);
                    throw;
                }

                _argon2Keys.Add(cacheKey, derived);
            }

            derived.CopyTo(key);
        }
    }

    // The start key of a hash is derived once per decryptor; the lock covers the password, which a SecretValue reads without one.
    private byte[] GetStartKey(OdfStartKeyHash hash)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            return hash == OdfStartKeyHash.Sha256
                ? _startSha256 ??= Hash(_password!, sha256: true)
                : _startSha1 ??= Hash(_password!, sha256: false);
        }
    }

    // The hash of the UTF-8 encoding of the password (FR-ODP-342); the encoded bytes are cleared as soon as they are hashed. The encryptor of the
    // writer derives its start key with the same function, so that a file that it writes is read with the key that the reader derives.
    internal static byte[] Hash(SecretValue password, bool sha256)
    {
        ReadOnlySpan<char> characters = password.AsSpan();
        byte[] utf8 = GC.AllocateUninitializedArray<byte>(Encoding.UTF8.GetByteCount(characters), pinned: true);
        try
        {
            _ = Encoding.UTF8.GetBytes(characters, utf8);
#pragma warning disable CA5350 // ODF 1.0 to 1.3 define the start key as the SHA-1 of the password; it is read-only support for files that other producers wrote.
            return sha256 ? SHA256.HashData(utf8) : SHA1.HashData(utf8);
#pragma warning restore CA5350
        }
        finally
        {
            CryptographicOperations.ZeroMemory(utf8);
        }
    }

    private static void Clear(ref byte[]? key)
    {
        if (key is not null)
        {
            CryptographicOperations.ZeroMemory(key);
            key = null;
        }
    }

    [DoesNotReturn]
    private void ThrowWrongPassword(string message, DiagnosticLocation location)
    {
        var exception = new InvalidPasswordException(PasswordResolution.FailureCode, message, location);
        var diagnostic = new Diagnostic
        {
            Code = PasswordResolution.FailureCode,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Security,
            Message = message,
            Location = location,
        };
        _scope.Diagnostics.ReportAndThrow(diagnostic, exception);
    }

    [DoesNotReturn]
    private void ThrowRejection(EncryptionRejection rejection)
    {
        var location = new DiagnosticLocation(PartName: rejection.PartName);
        PowerSharpException exception = rejection.IsStructural
            ? new CorruptDocumentException(rejection.Descriptor.Code, rejection.Message, location, null)
            : new UnsupportedFormatException(rejection.Descriptor.Code, rejection.Message, location);
        _scope.Diagnostics.ReportAndThrow(rejection.Descriptor, exception, location);
    }

    [DoesNotReturn]
    private void ThrowUnsupported(string partName, string message)
    {
        var location = new DiagnosticLocation(PartName: partName);
        var exception = new UnsupportedFormatException(DiagnosticDescriptors.UnsupportedEncryptionAlgorithm.Code, message, location);
        _scope.Diagnostics.ReportAndThrow(DiagnosticDescriptors.UnsupportedEncryptionAlgorithm, exception, location);
    }
}
