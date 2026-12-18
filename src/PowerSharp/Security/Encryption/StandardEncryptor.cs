// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// Encrypts an OOXML package with standard encryption: AES-128 in ECB mode with SHA-1, the key derived from the password with 50,000 hash iterations, and the
/// <c>EncryptionInfo</c> stream laid out as [MS-OFFCRYPTO] 2.3.4.5 to 2.3.4.9 define it (spec 32 sections 4.3 and 4.4, FR-SEC-054, SR-SEC-004). It is the inverse
/// of <see cref="StandardKeyDerivation"/>, <see cref="StandardPasswordVerifier"/> and <see cref="EncryptedPackageReader.DecryptStandard"/>, and shares the key
/// derivation with them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create"/> takes every random value from the <see cref="IRandomSource"/> it is given, in this order: the salt of the verifier (16 bytes) and the
/// verifier (16 bytes). The key of the package is not random: it is derived from the password and the salt, so there is nothing else to draw
/// (FR-SEC-057). The verifier is encrypted with the key in ECB mode, and so is its SHA-1 hash, padded with zeros from 20 to 32 bytes ([MS-OFFCRYPTO] 2.3.4.9).
/// Creating the encryptor reports <c>PS3201</c> (weak legacy encryption, FR-SEC-054).
/// </para>
/// <para>
/// <see cref="WriteEncryptionInfo"/> writes version 4.2 with the flags <c>fCryptoAPI</c> and <c>fAES</c> (0x24), which the header repeats, a header of the
/// algorithms <c>AES-128</c> (0x660E) and <c>SHA-1</c> (0x8004) with <c>KeySize</c> 128, the provider type <c>PROV_RSA_AES</c> (0x18) and the provider name
/// <c>Microsoft Enhanced RSA and AES Cryptographic Provider</c> as a null-terminated UTF-16LE string, and the verifier. Version 4.2 is the version that
/// FR-SEC-054 fixes, that [MS-OFFCRYPTO] 2.3.4.5 allows next to 2.2 and 3.2 for the same layout, and that <see cref="EncryptedContainerDetector"/> classifies as
/// standard encryption together with them; the layout does not depend on the minor version of the major versions 2 to 4.
/// </para>
/// <para>
/// The <c>EncryptedPackage</c> stream (<see cref="CreatePackageSource"/>) is the 8-byte little-endian plaintext length, which is not encrypted, followed by the
/// package padded with zeros to a whole number of 16-byte blocks and encrypted with AES-ECB ([MS-OFFCRYPTO] 2.3.4.4). ECB has no chaining, so the stream is
/// produced on demand in chunks of 4,096 bytes from the plaintext blob, whenever it is read: nothing but two chunk buffers is held, whatever the size of the
/// package (FR-SEC-055). Standard encryption has no integrity value, so the stream is read once, by the compound-file writer.
/// </para>
/// <para>
/// Every buffer that holds the password, a hash derived from it, a key or the verifier is cleared when it is no longer needed; the key of the package is cleared
/// by <see cref="Dispose"/>, after which the package source cannot be read (FR-SEC-232). An instance is used by one save.
/// </para>
/// </remarks>
internal sealed class StandardEncryptor : IDisposable
{
    /// <summary>The name of the cryptographic provider that standard AES encryption names in its header.</summary>
    internal const string ProviderName = "Microsoft Enhanced RSA and AES Cryptographic Provider";

    /// <summary>The major version of the <c>EncryptionInfo</c> stream that is written (FR-SEC-054).</summary>
    internal const ushort VersionMajor = 4;

    /// <summary>The minor version of the <c>EncryptionInfo</c> stream that is written.</summary>
    internal const ushort VersionMinor = 2;

    /// <summary>The flags of the version and of the header: <c>fCryptoAPI</c> (0x04) and <c>fAES</c> (0x20).</summary>
    internal const uint Flags = 0x24;

    /// <summary>The <c>ProviderType</c> of the header: <c>PROV_RSA_AES</c>.</summary>
    internal const uint ProviderTypeRsaAes = 0x18;

    /// <summary>The size of the key in bits: standard encryption of PowerSharp is AES-128.</summary>
    internal const int KeyBits = 128;

    private const int SaltSize = 16;
    private const int BlockSize = 16;
    private const int VerifierHashSize = 20;
    private const int EncryptedVerifierHashSize = 32;
    private const int FixedHeaderBytes = 32;
    private const int VersionAndHeaderSizeBytes = 12;
    private const string EncryptionInfoPartName = "EncryptionInfo";
    private const string EncryptedPackageName = "EncryptedPackage";

    private readonly byte[] _key;
    private readonly byte[] _salt;
    private readonly byte[] _encryptedVerifier;
    private readonly byte[] _encryptedVerifierHash;
    private bool _disposed;

    private StandardEncryptor(byte[] key, byte[] salt, byte[] encryptedVerifier, byte[] encryptedVerifierHash)
    {
        _key = key;
        _salt = salt;
        _encryptedVerifier = encryptedVerifier;
        _encryptedVerifierHash = encryptedVerifierHash;
    }

    /// <summary>Draws the salt and the verifier, derives the key of a password and encrypts the verifier; reports <c>PS3201</c>.</summary>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005). It is not kept.</param>
    /// <param name="random">The source of the random values.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation, which is observed while the hash is iterated.</param>
    /// <returns>The encryptor, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static StandardEncryptor Create(ReadOnlySpan<char> password, IRandomSource random, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Diagnostics.Report(DiagnosticDescriptors.WeakLegacyEncryptionReadOrWritten, new DiagnosticLocation(PartName: EncryptionInfoPartName));

        byte[] salt = RandomSource.GetBytes(random, SaltSize);
        byte[] verifier = RandomSource.GetBytes(random, SaltSize);
        byte[]? finalHash = null;
        byte[]? key = null;
        byte[]? verifierHash = null;
        try
        {
            finalHash = StandardKeyDerivation.DeriveFinalHash(salt, password, 0, scope);
            key = StandardKeyDerivation.DeriveKey(finalHash, KeyBits);

            // The hash of the verifier is 20 bytes; the encrypted hash is 32, so the hash is padded with zeros to two blocks (2.3.4.9).
            verifierHash = new byte[EncryptedVerifierHashSize];
            Sha1(verifier, verifierHash);
            using var aes = Aes.Create();
            aes.SetKey(key);
            byte[] encryptedVerifier = EncryptEcb(aes, verifier);
            byte[] encryptedHash = EncryptEcb(aes, verifierHash);
            var result = new StandardEncryptor(key, salt, encryptedVerifier, encryptedHash);
            key = null;
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(verifier);
            Clear(finalHash);
            Clear(key);
            Clear(verifierHash);
        }
    }

    /// <summary>
    /// Gets the content of the <c>EncryptedPackage</c> stream of a plaintext package: a source that encrypts the package chunk by chunk whenever it is read
    /// (FR-SEC-054, FR-SEC-055). It reads the plaintext source and needs this encryptor until it is no longer read.
    /// </summary>
    /// <param name="plaintext">The plaintext package; it must not change while the source is used.</param>
    /// <param name="scope">The operation scope: diagnostics (PS0553 when the plaintext changed its length) and cancellation.</param>
    /// <returns>The source; its length is 8 plus the plaintext length rounded up to 16 bytes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The encryptor was disposed.</exception>
    /// <exception cref="ArgumentException">The plaintext has more segments than a 32-bit segment number counts.</exception>
    internal IBlobSource CreatePackageSource(IBlobSource plaintext, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(scope);
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new EncryptedPackageSource(this, plaintext, scope);
    }

    /// <summary>
    /// Writes the standard <c>EncryptionInfo</c> stream (SR-SEC-004): version 4.2, the flags, the size of the header, the <c>EncryptionHeader</c> with its
    /// null-terminated provider name, and the <c>EncryptionVerifier</c>.
    /// </summary>
    /// <returns>The bytes of the stream: 224 bytes.</returns>
    /// <exception cref="ObjectDisposedException">The encryptor was disposed.</exception>
    internal byte[] WriteEncryptionInfo()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        byte[] provider = Encoding.Unicode.GetBytes(ProviderName + "\0");
        int headerSize = FixedHeaderBytes + provider.Length;
        int verifierStart = VersionAndHeaderSizeBytes + headerSize;
        byte[] bytes = new byte[verifierStart + sizeof(uint) + SaltSize + SaltSize + sizeof(uint) + EncryptedVerifierHashSize];
        Span<byte> span = bytes;
        BinaryPrimitives.WriteUInt16LittleEndian(span, VersionMajor);
        BinaryPrimitives.WriteUInt16LittleEndian(span[sizeof(ushort)..], VersionMinor);
        BinaryPrimitives.WriteUInt32LittleEndian(span[sizeof(uint)..], Flags);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)headerSize);

        // EncryptionHeader: Flags, SizeExtra 0, AlgID AES-128, AlgIDHash SHA-1, KeySize, ProviderType, Reserved1 and Reserved2 0, then CSPName.
        Span<byte> header = span[VersionAndHeaderSizeBytes..verifierStart];
        BinaryPrimitives.WriteUInt32LittleEndian(header, Flags);
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..], EncryptionInfoReader.AlgIdAes128);
        BinaryPrimitives.WriteUInt32LittleEndian(header[12..], EncryptionInfoReader.AlgIdSha1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], KeyBits);
        BinaryPrimitives.WriteUInt32LittleEndian(header[20..], ProviderTypeRsaAes);
        provider.CopyTo(header[FixedHeaderBytes..]);

        // EncryptionVerifier: SaltSize, Salt, EncryptedVerifier, VerifierHashSize, EncryptedVerifierHash.
        Span<byte> verifier = span[verifierStart..];
        BinaryPrimitives.WriteUInt32LittleEndian(verifier, SaltSize);
        _salt.CopyTo(verifier[sizeof(uint)..]);
        _encryptedVerifier.CopyTo(verifier[(sizeof(uint) + SaltSize)..]);
        BinaryPrimitives.WriteUInt32LittleEndian(verifier[(sizeof(uint) + SaltSize + SaltSize)..], VerifierHashSize);
        _encryptedVerifierHash.CopyTo(verifier[(sizeof(uint) + SaltSize + SaltSize + sizeof(uint))..]);
        return bytes;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CryptographicOperations.ZeroMemory(_key);
    }

#pragma warning disable CA5350 // [MS-OFFCRYPTO] 2.3.4.7 and 2.3.4.9 fix standard encryption to SHA-1; FR-SEC-054 asks for it to be written.
    private static void Sha1(ReadOnlySpan<byte> data, Span<byte> destination)
    {
        _ = SHA1.HashData(data, destination);
    }
#pragma warning restore CA5350

#pragma warning disable CA5358 // [MS-OFFCRYPTO] 2.3.4.4 and 2.3.4.9 fix standard encryption to AES in ECB mode; FR-SEC-054 asks for it to be written.
    private static byte[] EncryptEcb(Aes aes, ReadOnlySpan<byte> data)
    {
        return aes.EncryptEcb(data, PaddingMode.None);
    }

    private static int EncryptEcb(Aes aes, ReadOnlySpan<byte> data, Span<byte> destination)
    {
        return aes.EncryptEcb(data, destination, PaddingMode.None);
    }
#pragma warning restore CA5358

    private static void Clear(byte[]? bytes)
    {
        if (bytes is not null)
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>The <c>EncryptedPackage</c> stream of a plaintext package, encrypted whenever it is read.</summary>
    private sealed class EncryptedPackageSource : IBlobSource
    {
        private readonly StandardEncryptor _owner;
        private readonly IBlobSource _plaintext;
        private readonly OperationScope _scope;
        private readonly long _plaintextLength;

        internal EncryptedPackageSource(StandardEncryptor owner, IBlobSource plaintext, OperationScope scope)
        {
            _owner = owner;
            _plaintext = plaintext;
            _scope = scope;
            _plaintextLength = plaintext.Length;
            long padded = (_plaintextLength + BlockSize - 1) / BlockSize * BlockSize;
            if ((_plaintextLength + EncryptedPackageReader.SegmentSize - 1) / EncryptedPackageReader.SegmentSize > uint.MaxValue)
            {
                throw new ArgumentException("The package has more segments than a 32-bit segment number counts.", nameof(plaintext));
            }

            Length = EncryptedPackageReader.StreamSizeBytes + padded;
        }

        public long Length { get; }

        public Stream OpenRead()
        {
            ObjectDisposedException.ThrowIf(_owner._disposed, _owner);
            var aes = Aes.Create();
            try
            {
                aes.SetKey(_owner._key);
                return new EncryptingStream(aes, _plaintext.OpenRead(), _plaintextLength, Length, _scope);
            }
            catch
            {
                aes.Dispose();
                throw;
            }
        }
    }

    /// <summary>
    /// The encrypted package as a read-only, seekable stream: the 8-byte size, then the data in chunks of 4,096 bytes, each encrypted from the plaintext when it
    /// is first read at its position. One plaintext and one ciphertext chunk are held.
    /// </summary>
    private sealed class EncryptingStream : Stream
    {
        private const int CheckpointSegments = EncryptedPackageReader.ProgressGroupBytes / EncryptedPackageReader.SegmentSize;

        private readonly Aes _aes;
        private readonly Stream _plaintext;
        private readonly long _plaintextLength;
        private readonly long _length;
        private readonly OperationScope _scope;
        private readonly byte[] _header = new byte[EncryptedPackageReader.StreamSizeBytes];
        private readonly byte[] _input = new byte[EncryptedPackageReader.SegmentSize];
        private readonly byte[] _output = new byte[EncryptedPackageReader.SegmentSize];
        private readonly byte[] _probe = new byte[1];
        private CancellationCheckpoint _checkpoint;
        private long _position;
        private long _plaintextPosition;
        private long _segment = -1;
        private int _segmentBytes;
        private bool _disposed;

        internal EncryptingStream(Aes aes, Stream plaintext, long plaintextLength, long length, OperationScope scope)
        {
            _aes = aes;
            _plaintext = plaintext;
            _plaintextLength = plaintextLength;
            _length = length;
            _scope = scope;
            _checkpoint = scope.CreateCheckpoint(CheckpointSegments);
            BinaryPrimitives.WriteUInt64LittleEndian(_header, (ulong)plaintextLength);
            _plaintextPosition = plaintext.CanSeek ? plaintext.Position : 0;
        }

        public override bool CanRead => !_disposed;

        public override bool CanSeek => !_disposed;

        public override bool CanWrite => false;

        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (buffer.IsEmpty || _position >= _length)
            {
                return 0;
            }

            int count;
            if (_position < EncryptedPackageReader.StreamSizeBytes)
            {
                count = (int)Math.Min(buffer.Length, EncryptedPackageReader.StreamSizeBytes - _position);
                _header.AsSpan((int)_position, count).CopyTo(buffer);
            }
            else
            {
                long offset = _position - EncryptedPackageReader.StreamSizeBytes;
                long segment = offset / EncryptedPackageReader.SegmentSize;
                int within = (int)(offset % EncryptedPackageReader.SegmentSize);
                if (segment != _segment)
                {
                    Encrypt(segment);
                }

                count = Math.Min(buffer.Length, _segmentBytes - within);
                _output.AsSpan(within, count).CopyTo(buffer);
            }

            _position += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            long target = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            Position = target;
            return target;
        }

        public override void Flush()
        {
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
            if (disposing && !_disposed)
            {
                _disposed = true;
                _aes.Dispose();
                _plaintext.Dispose();
                CryptographicOperations.ZeroMemory(_input);
                CryptographicOperations.ZeroMemory(_output);
            }

            base.Dispose(disposing);
        }

        // Reads chunk `segment` of the plaintext, pads it with zeros to the block size and encrypts it (the chunks are whole blocks, so ECB gives the same
        // bytes as one pass over the package).
        private void Encrypt(long segment)
        {
            _checkpoint.Tick();
            long start = segment * EncryptedPackageReader.SegmentSize;
            int plainBytes = (int)Math.Min(EncryptedPackageReader.SegmentSize, _plaintextLength - start);
            int paddedBytes = (plainBytes + BlockSize - 1) / BlockSize * BlockSize;
            if (_plaintextPosition != start)
            {
                _plaintext.Position = start;
                _plaintextPosition = start;
            }

            Span<byte> input = _input.AsSpan(0, paddedBytes);
            int read = _plaintext.ReadAtLeast(input[..plainBytes], plainBytes, throwOnEndOfStream: false);
            _plaintextPosition += read;
            bool last = start + plainBytes == _plaintextLength;
            if (read != plainBytes || (last && _plaintext.Read(_probe, 0, 1) != 0))
            {
                // The source ended before its length or goes on after it: it changed after the length was taken.
                _segment = -1;
                _plaintextPosition = -1;
                _scope.Diagnostics.ThrowSourceModified(EncryptedPackageName);
            }

            input[plainBytes..].Clear();
            _ = EncryptEcb(_aes, input, _output.AsSpan(0, paddedBytes));
            CryptographicOperations.ZeroMemory(input);
            _segment = segment;
            _segmentBytes = paddedBytes;
        }
    }
}
