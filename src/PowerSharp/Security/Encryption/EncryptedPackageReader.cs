// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// Receives the bytes of the <c>EncryptedPackage</c> stream while <see cref="EncryptedPackageReader"/> decrypts it, and judges them when the last
/// byte is in (FR-SEC-027, FR-SEC-029); the data integrity verifier of T32.01.05 implements it with an incremental HMAC.
/// </summary>
internal interface IEncryptedPackageIntegrity
{
    /// <summary>Adds bytes of the stream: every byte of it in order, the 8-byte size at its start included, and the bytes after the last segment too.</summary>
    /// <param name="ciphertext">The bytes, which belong to the caller; they are not kept.</param>
    void Append(ReadOnlySpan<byte> ciphertext);

    /// <summary>
    /// Ends the stream and decides: it returns when the package is accepted (also when the failure is only reported as a warning, FR-SEC-027), and throws
    /// <see cref="CorruptDocumentException"/> with PS3202 when it is not. Nothing the reader decrypted is handed on before this returns.
    /// </summary>
    void Complete();
}

/// <summary>
/// Decrypts the <c>EncryptedPackage</c> stream of an agile or a standard encrypted OOXML package segment by segment into a blob (spec 32 sections 4.2 and 4.3,
/// FR-SEC-010, FR-SEC-026, FR-SEC-029, FR-SEC-043, NFR-SEC-003; [MS-OFFCRYPTO] 2.3.4.4 and 2.3.4.15).
/// </summary>
/// <remarks>
/// <para>
/// The stream is an 8-byte little-endian <c>StreamSize</c> followed by the encrypted package in segments of 4096 bytes. Agile encryption decrypts segment
/// <c>i</c> with the key of the package and the initialization vector H(<c>keyData</c> salt ‖ <c>i</c> as 32-bit little-endian) cut to the block size,
/// chained as <c>keyData</c> says (AES or 3DES with CBC or CFB, see <see cref="AgileCipherFactory"/>); standard encryption decrypts the data with AES in
/// ECB mode, which needs no vector. The last segment is padded to the block size of the cipher (16 bytes for AES, 8 for 3DES), and the plaintext is cut to
/// <c>StreamSize</c>.
/// </para>
/// <para>
/// The plaintext goes to <see cref="BlobStore.Add(Stream, System.Threading.CancellationToken)"/> through a stream that decrypts one segment on demand and hands out at most
/// one segment per read, so that no more than two segments of plaintext (the decrypted one and the one the store is copying) are held outside the blob
/// store (NFR-SEC-003), and nothing but the segment buffers is allocated per segment. The blob is published by the store only when the stream has ended, and
/// the stream ends only after the integrity check has judged the whole <c>EncryptedPackage</c> stream: a package that fails the check leaves no blob in the
/// store, and the identifier of the blob reaches the caller only after the check (FR-SEC-029). The ciphertext is offered to the check as it is read, once.
/// </para>
/// <para>
/// <c>StreamSize</c> is checked before the first segment is decrypted: it must not exceed <c>MaxInputBytes</c> (PS0511), and a stream that is shorter than the
/// padded size, that ends early, or whose encrypted data is not a whole number of blocks is damaged (PS3208, FR-SEC-231). Bytes after the padded size are not decrypted but are part of the stream for the integrity check.
/// The stream is read once from its current position; it is not closed. Cancellation and the time budget are looked at, and progress (the bytes of the
/// <c>EncryptedPackage</c> stream that were read) is reported, once per 64 KiB (FR-SEC-010). The key buffers belong to the caller, who clears them.
/// </para>
/// </remarks>
internal static class EncryptedPackageReader
{
    /// <summary>The size of a segment of the package in bytes ([MS-OFFCRYPTO] 2.3.4.15).</summary>
    internal const int SegmentSize = 4096;

    /// <summary>The size of the <c>StreamSize</c> field at the start of the stream in bytes.</summary>
    internal const int StreamSizeBytes = sizeof(ulong);

    /// <summary>The number of bytes between two looks at cancellation and two progress reports (FR-SEC-010).</summary>
    internal const int ProgressGroupBytes = 64 * 1024;

    private const string EncryptedPackagePartName = "EncryptedPackage";
    private const int AesBlockBytes = 16;
    private const string NotWholeBlocks = "The encrypted data of the EncryptedPackage stream is not a whole number of cipher blocks.";

    /// <summary>Decrypts an agile encrypted package into a blob (FR-SEC-026).</summary>
    /// <param name="encryptedPackage">The <c>EncryptedPackage</c> stream, at its start; it is read to its end and not closed.</param>
    /// <param name="info">The agile descriptor; its <c>keyData</c> gives the salt, the hash, the chaining and the key size.</param>
    /// <param name="packageKey">The key of the package that <see cref="AgilePasswordVerifier"/> found, of <c>keyData.keyBits</c> / 8 bytes.</param>
    /// <param name="blobs">The store that receives the package.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="progress">The phase that counts the bytes of the stream, or <see langword="null"/> for no progress; the caller completes it.</param>
    /// <param name="integrity">The integrity check that judges the stream, or <see langword="null"/> when there is none (FR-SEC-028).</param>
    /// <returns>The identifier of the plaintext package in <paramref name="blobs"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="packageKey"/> is not as long as the key of <c>keyData</c>.</exception>
    /// <exception cref="UnsupportedFormatException">The cipher, the chaining or the hash of <c>keyData</c> is not supported (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The stream is shorter than its <c>StreamSize</c> says (PS3208), or the integrity check failed (PS3202).</exception>
    /// <exception cref="ResourceLimitExceededException"><c>StreamSize</c> is above <c>MaxInputBytes</c>, or the package does not fit in the store (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static BlobId DecryptAgile(
        Stream encryptedPackage,
        AgileEncryptionInfo info,
        ReadOnlySpan<byte> packageKey,
        BlobStore blobs,
        OperationScope scope,
        ProgressScope? progress = null,
        IEncryptedPackageIntegrity? integrity = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(scope);
        AgileCipherParameters keyData = info.KeyData;
        AgileCipherFactory.RequireSupported(keyData, scope);
        if (keyData.Salt.IsDefaultOrEmpty)
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The keyData parameters have no salt.", structural: true);
        }

        if (packageKey.Length != keyData.KeyBits / 8)
        {
            throw new ArgumentException("The key of the package must be as long as the key of keyData.", nameof(packageKey));
        }

        using SegmentCipher cipher = new AgileSegmentCipher(keyData, AgileCipherFactory.Create(keyData, packageKey, scope));
        return Decrypt(encryptedPackage, cipher, blobs, scope, progress, integrity);
    }

    /// <summary>Decrypts a standard encrypted package into a blob with AES in ECB mode (FR-SEC-043). Standard encryption has no integrity check.</summary>
    /// <param name="encryptedPackage">The <c>EncryptedPackage</c> stream, at its start; it is read to its end and not closed.</param>
    /// <param name="info">The standard descriptor.</param>
    /// <param name="packageKey">The key of the package that <see cref="StandardPasswordVerifier"/> found, of <c>KeySize</c> / 8 bytes.</param>
    /// <param name="blobs">The store that receives the package.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="progress">The phase that counts the bytes of the stream, or <see langword="null"/> for no progress; the caller completes it.</param>
    /// <returns>The identifier of the plaintext package in <paramref name="blobs"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="packageKey"/> is not as long as <c>KeySize</c> / 8.</exception>
    /// <exception cref="UnsupportedFormatException">The cipher or the hash of the header is not AES or SHA-1 (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The stream is shorter than its <c>StreamSize</c> says (PS3208).</exception>
    /// <exception cref="ResourceLimitExceededException"><c>StreamSize</c> is above <c>MaxInputBytes</c>, or the package does not fit in the store (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static BlobId DecryptStandard(
        Stream encryptedPackage,
        StandardEncryptionInfo info,
        ReadOnlySpan<byte> packageKey,
        BlobStore blobs,
        OperationScope scope,
        ProgressScope? progress = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(scope);
        StandardKeyDerivation.RequireSupported(info, scope);
        if (packageKey.Length != info.KeySize / 8)
        {
            throw new ArgumentException("The key of the package must be KeySize / 8 bytes long.", nameof(packageKey));
        }

        using SegmentCipher cipher = new EcbSegmentCipher(packageKey);
        return Decrypt(encryptedPackage, cipher, blobs, scope, progress, null);
    }

    private static BlobId Decrypt(
        Stream source,
        SegmentCipher cipher,
        BlobStore blobs,
        OperationScope scope,
        ProgressScope? progress,
        IEncryptedPackageIntegrity? integrity)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(blobs);

        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        checkpoint.Check();

        Span<byte> header = stackalloc byte[StreamSizeBytes];
        if (ReadUpTo(source, header) != StreamSizeBytes)
        {
            throw Fail(scope, "The EncryptedPackage stream is shorter than its size field.");
        }

        integrity?.Append(header);
        ulong declared = BinaryPrimitives.ReadUInt64LittleEndian(header);
        long size = CheckSize(declared, source, scope, cipher.BlockBytes);

        using var stream = new DecryptingStream(source, cipher, size, scope, progress, integrity, StreamSizeBytes);
        return blobs.Add(stream, scope.Cancellation);
    }

    // The declared plaintext size, checked against the limit, the padding arithmetic and the length of the stream, before anything is decrypted.
    private static long CheckSize(ulong declared, Stream source, OperationScope scope, int blockBytes)
    {
        long limit = scope.Limits.MaxInputBytes;
        if (declared > (ulong)limit || declared > (ulong)(long.MaxValue - AesBlockBytes))
        {
            scope.Diagnostics.ThrowLimitExceeded(
                LimitIds.MaxInputBytes,
                limit,
                declared > long.MaxValue ? long.MaxValue : (long)declared,
                new DiagnosticLocation(PartName: EncryptedPackagePartName));
        }

        long size = (long)declared;
        long padded = PaddedSize(size, blockBytes);
        if (padded / SegmentSize > uint.MaxValue)
        {
            throw Fail(scope, "The EncryptedPackage stream has more segments than a segment number can count.");
        }

        if (source.CanSeek && source.Length - source.Position < padded)
        {
            throw Fail(scope, "The EncryptedPackage stream is shorter than its size field says.");
        }

        if (source.CanSeek && (source.Length - source.Position) % blockBytes != 0)
        {
            throw Fail(scope, NotWholeBlocks);
        }

        return size;
    }

    // The size rounded up to a whole number of blocks: 16 bytes for AES, 8 for 3DES.
    private static long PaddedSize(long size, int blockBytes)
    {
        long remainder = size % blockBytes;
        return remainder == 0 ? size : size + (blockBytes - remainder);
    }

    // Reads until the buffer is full or the stream ends; returns the number of bytes read.
    private static int ReadUpTo(Stream source, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = source.Read(buffer[total..]);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static PowerSharpException Fail(OperationScope scope, string message)
    {
        return AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, message, structural: true, EncryptedPackagePartName);
    }

    /// <summary>Decrypts one segment: the cipher of a scheme with the key of the package.</summary>
    private abstract class SegmentCipher : IDisposable
    {
        /// <summary>Gets the block size of the cipher in bytes, to which the last segment is padded.</summary>
        internal abstract int BlockBytes { get; }

        /// <summary>Decrypts the ciphertext of segment <paramref name="segment"/>, a multiple of the block size long, into <paramref name="plaintext"/>.</summary>
        internal abstract void Decrypt(uint segment, ReadOnlySpan<byte> ciphertext, Span<byte> plaintext);

        public abstract void Dispose();
    }

    /// <summary>A cipher of the matrix of <see cref="AgileCipherFactory"/> (AES or 3DES, CBC or CFB) and the initialization vector of the segment (FR-SEC-026).</summary>
    private sealed class AgileSegmentCipher : SegmentCipher
    {
        private readonly AgileBlockCipher _cipher;
        private readonly AgileCipherParameters _keyData;
        private readonly byte[] _hashInput;
        private readonly byte[] _digest = new byte[AgileKeyDerivation.MaxHashBytes];
        private readonly byte[] _iv;

        internal AgileSegmentCipher(AgileCipherParameters keyData, AgileBlockCipher cipher)
        {
            _keyData = keyData;
            _cipher = cipher;
            _iv = new byte[cipher.BlockBytes];
            _hashInput = new byte[keyData.Salt.Length + sizeof(uint)];
            keyData.Salt.AsSpan().CopyTo(_hashInput);
        }

        internal override int BlockBytes => _cipher.BlockBytes;

        internal override void Decrypt(uint segment, ReadOnlySpan<byte> ciphertext, Span<byte> plaintext)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_hashInput.AsSpan(_keyData.Salt.Length), segment);
            int written = AgileCipherFactory.HashData(_keyData.Hash, _hashInput, _digest);

            // Every supported hash is at least as long as the block (8 or 16 bytes), so the vector is cut and never padded.
            _digest.AsSpan(0, Math.Min(written, _iv.Length)).CopyTo(_iv);
            _ = _cipher.Decrypt(_iv, ciphertext, plaintext);
        }

        public override void Dispose()
        {
            _cipher.Dispose();
            CryptographicOperations.ZeroMemory(_digest);
            CryptographicOperations.ZeroMemory(_iv);
        }
    }

    /// <summary>AES in ECB mode, which standard encryption fixes and which has no vector (FR-SEC-043).</summary>
    private sealed class EcbSegmentCipher : SegmentCipher
    {
        private readonly Aes _aes;

        internal EcbSegmentCipher(ReadOnlySpan<byte> key)
        {
            _aes = Aes.Create();
            _aes.SetKey(key);
        }

        internal override int BlockBytes => AesBlockBytes;

        internal override void Decrypt(uint segment, ReadOnlySpan<byte> ciphertext, Span<byte> plaintext)
        {
#pragma warning disable CA5358 // [MS-OFFCRYPTO] 2.3.4.4 encrypts the standard package with AES in ECB mode; this is read-only support for files that Office wrote.
            _ = _aes.DecryptEcb(ciphertext, plaintext, PaddingMode.None);
#pragma warning restore CA5358
        }

        public override void Dispose()
        {
            _aes.Dispose();
        }
    }

    /// <summary>
    /// The plaintext of the package as a forward-only stream: a read decrypts the next segment when the last one is used up and hands out at most that
    /// segment, and the read that finds the end drains the stream and lets the integrity check decide before it reports the end.
    /// </summary>
    private sealed class DecryptingStream : Stream
    {
        private readonly Stream _source;
        private readonly SegmentCipher _cipher;
        private readonly OperationScope _scope;
        private readonly ProgressScope? _progress;
        private readonly IEncryptedPackageIntegrity? _integrity;
        private readonly byte[] _ciphertext = new byte[SegmentSize];
        private readonly byte[] _plaintext = new byte[SegmentSize];
        private CancellationCheckpoint _checkpoint;
        private long _plaintextLeft;
        private long _ciphertextLeft;
        private long _consumed;
        private long _reported;
        private uint _segment;
        private int _offset;
        private int _count;
        private bool _finished;

        internal DecryptingStream(Stream source, SegmentCipher cipher, long size, OperationScope scope, ProgressScope? progress, IEncryptedPackageIntegrity? integrity, long consumed)
        {
            _source = source;
            _cipher = cipher;
            _scope = scope;
            _progress = progress;
            _integrity = integrity;
            _checkpoint = scope.CreateCheckpoint(1);
            _plaintextLeft = size;
            _ciphertextLeft = PaddedSize(size, cipher.BlockBytes);
            _consumed = consumed;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            if (_offset == _count && !Fill())
            {
                return 0;
            }

            int n = Math.Min(buffer.Length, _count - _offset);
            _plaintext.AsSpan(_offset, n).CopyTo(buffer);
            _offset += n;
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CryptographicOperations.ZeroMemory(_plaintext);
                CryptographicOperations.ZeroMemory(_ciphertext);
            }

            base.Dispose(disposing);
        }

        // Decrypts the next segment into the plaintext buffer; false at the end of the package, after the integrity check accepted the stream.
        private bool Fill()
        {
            _offset = 0;
            _count = 0;
            if (_finished)
            {
                return false;
            }

            if (_ciphertextLeft == 0)
            {
                Finish();
                return false;
            }

            int want = (int)Math.Min(SegmentSize, _ciphertextLeft);
            Span<byte> ciphertext = _ciphertext.AsSpan(0, want);
            if (ReadUpTo(_source, ciphertext) != want)
            {
                throw Fail(_scope, "The EncryptedPackage stream ends before its size field says.");
            }

            _integrity?.Append(ciphertext);
            _cipher.Decrypt(_segment, ciphertext, _plaintext.AsSpan(0, want));
            _segment++;
            _ciphertextLeft -= want;
            _count = (int)Math.Min(want, _plaintextLeft);
            _plaintextLeft -= _count;
            Consume(want);
            return true;
        }

        // Reads what follows the package, which only the integrity check wants, and lets it decide.
        private void Finish()
        {
            long trailing = 0;
            while (true)
            {
                int read = _source.Read(_ciphertext, 0, SegmentSize);
                if (read <= 0)
                {
                    break;
                }

                trailing += read;
                _integrity?.Append(_ciphertext.AsSpan(0, read));
                Consume(read);
            }

            // A stream that cannot seek was not measured before (FR-SEC-231): what follows the package is whole blocks too.
            if (trailing % _cipher.BlockBytes != 0)
            {
                throw Fail(_scope, NotWholeBlocks);
            }

            _integrity?.Complete();
            _finished = true;
            if (_progress is not null && _consumed > _reported)
            {
                _progress.Advance(_consumed - _reported);
                _reported = _consumed;
            }
        }

        // Counts bytes of the stream that were read; looks at the signals and reports progress once per group of 64 KiB.
        private void Consume(int bytes)
        {
            _consumed += bytes;
            if (_consumed - _reported < ProgressGroupBytes)
            {
                return;
            }

            _checkpoint.Check();
            _progress?.Advance(_consumed - _reported);
            _reported = _consumed;
        }
    }
}
