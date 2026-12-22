// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests of <see cref="EncryptedPackageReader"/> (T32.01.04, FR-SEC-010, FR-SEC-026, FR-SEC-029, FR-SEC-043, NFR-SEC-003). The plaintext of every case is
/// <c>byte i = (i * 37 + 11) mod 251</c>. The expected hashes are literals computed by an independent implementation of [MS-OFFCRYPTO] 2.3.4.15 in Python
/// (hashlib and the <c>cryptography</c> package, a program that shares no code with the library): the SHA-256 of the whole <c>EncryptedPackage</c> stream
/// and of the plaintext of each case, and the stream itself for four small cases. The tests build the streams with their own encryptor (the primitives
/// of the platform, no library code) and first check its output against the Python hash, so a stream that the library decrypts is one that the reference
/// produced; the plaintext hash is the identifier that the library has to return. No file written by PowerPoint is in the repository.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-010")]
[Requirement("FR-SEC-026")]
[Requirement("FR-SEC-029")]
[Requirement("FR-SEC-043")]
[Requirement("NFR-SEC-003")]
public sealed class EncryptedPackageReaderTests
{
    private const int Segment = 4096;
    private static readonly byte[] s_salt = Convert.FromHexString("a0a1a2a3a4a5a6a7a8a9aaabacadaeaf");
    private static readonly byte[] s_key128 = Convert.FromHexString("505152535455565758595a5b5c5d5e5f");
    private static readonly byte[] s_key192 = Convert.FromHexString("707172737475767778797a7b7c7d7e7f8081828384858687");
    private static readonly byte[] s_key256 = Convert.FromHexString("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f");
    private static readonly byte[] s_block = BuildBlock();

    private sealed record AgileCase(
        string Name,
        int Size,
        byte[] Key,
        EncryptionHashAlgorithm Hash,
        bool Cfb,
        string StreamHash,
        string PlainHash);

    private static readonly AgileCase[] s_agile =
    [
        new("sha512 aes256 cbc 10000", 10000, s_key256, EncryptionHashAlgorithm.Sha512, false, "aed9de579d15bc39d0a642cf4d0107db0e284420486e27d9faa89ca4466d210d", "8222c7f1e397e48a7fc931ed068069bc2baf8a5efbbe8f8aa9b29cc8d3ecd5f3"),
        new("sha256 aes128 cbc 4096", 4096, s_key128, EncryptionHashAlgorithm.Sha256, false, "8cea85b7b7f7a08696e45e68c5ed4e61b822eb92be4476149e5644b5663aeb9a", "b7334dd1ec16d37dea26d574d23f09da6a898c9786b79d13fcf67a8133f76d2a"),
        new("sha1 aes192 cbc 4097", 4097, s_key192, EncryptionHashAlgorithm.Sha1, false, "947e1a60c54875b30abb1a23fe5555ced71e7e38ef71a3ef3faa0500cc0510dc", "0d2ed2999feff1f54fbc758579ed8bab25495419f70fbbd374fe720f46136dd6"),
        new("sha384 aes256 cfb 5000", 5000, s_key256, EncryptionHashAlgorithm.Sha384, true, "692e68a1898a97dd638ab90743b0441e1a64f8c7acd933a2320beeaf772a464b", "1bb7b6c08afe27eb79cba6406edb2da016ac4e751b75f2bfbfc0892b83dfeaa9"),
        new("sha512 aes256 cbc 0", 0, s_key256, EncryptionHashAlgorithm.Sha512, false, "af5570f5a1810b7af78caf4bc70a660f0df51e42baf91d4de5b2328de0e83dfc", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"),
        new("sha512 aes256 cbc 1", 1, s_key256, EncryptionHashAlgorithm.Sha512, false, "076197376c9ffe9c3cfada0823cf349ca324485b46ce8b88e4c67977a31c1869", "e7cf46a078fed4fafd0b5e3aff144802b853f8ae459a4f0c14add3314b7cc3a6"),
        new("sha512 aes256 cbc 8192", 8192, s_key256, EncryptionHashAlgorithm.Sha512, false, "3fc10cc576bda1f6f2704640c5b0a72bccd674cbdd5bf95e54ef60aace255eba", "b932ede372a30185f9f506e6962af2ad4005271683a32520a03715cb48942e61"),
        new("sha256 aes256 cfb 20", 20, s_key256, EncryptionHashAlgorithm.Sha256, true, "2fad1a1c6fea368dfd8cd771f09fc7dd0083e33a6be71c20df793cb49449644d", "49eb641fbb7400e79b636727c3166e18549afea9550e7efcbf808b9d36323816"),
        new("sha512 aes256 cbc 4095", 4095, s_key256, EncryptionHashAlgorithm.Sha512, false, "af135767d963a9360ae074bde2664d48de5cb53e33ebf4a1ec6a0cb74ce37c13", "d4e1de690b87e9229116ff1261e1c2171d2e97ea33471de63fa24af60ebbbe19"),
    ];

    private sealed record StandardCase(string Name, int Size, byte[] Key, string StreamHash, string PlainHash);

    private static readonly StandardCase[] s_standard =
    [
        new("aes128 10000", 10000, s_key128, "3b334ad800392faffbc21bed998149409ea44f4791c398960d73f27bc45bcd41", "8222c7f1e397e48a7fc931ed068069bc2baf8a5efbbe8f8aa9b29cc8d3ecd5f3"),
        new("aes256 4097", 4097, s_key256, "b77c4eac180747db2b01cfbea9805ca803fea46b8bcb425840b9ab55ae9aadf6", "0d2ed2999feff1f54fbc758579ed8bab25495419f70fbbd374fe720f46136dd6"),
        new("aes192 20", 20, s_key192, "48972cf235d1c8da738ef2c2cc9f70e1f5cf736f8a522928e867ed41436eeefa", "49eb641fbb7400e79b636727c3166e18549afea9550e7efcbf808b9d36323816"),
        new("aes128 0", 0, s_key128, "af5570f5a1810b7af78caf4bc70a660f0df51e42baf91d4de5b2328de0e83dfc", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"),
        new("aes128 1", 1, s_key128, "6bb66ece33d88ee11272a9051cca55131cc565c517762df456df2d2e6b662b44", "e7cf46a078fed4fafd0b5e3aff144802b853f8ae459a4f0c14add3314b7cc3a6"),
    ];

    // The streams of four small cases, as the Python reference wrote them (hex of StreamSize and the ciphertext).
    private const string AgileOneByteStream = "01000000000000001fc8a2106bfd00bfdaaaf0ae82693c80";
    private const string AgileTwentyBytesCfbStream = "1400000000000000dbaafe6dc1affa4b9faee8a1849d65552443c050aaf0200e96681a18f69ab457";
    private const string StandardOneByteStream = "010000000000000044dd33cf37dd34b5bafb4c8f62a3469e";
    private const string StandardTwentyBytesStream = "140000000000000073e640479dbcba8966687a161d3948cf91e527e2745fabf4676f32e9d3f42496";

    // The case C stream with a block of 16 bytes after the last segment, and the plaintext it stands for.
    private const string TrailingStreamHash = "01b74edce4c0a06d359669da5332bf1ca34276bbdec6cbb387b204ed0e3a8125";
    private const string TrailingPlainHash = "0d2ed2999feff1f54fbc758579ed8bab25495419f70fbbd374fe720f46136dd6";

    // 200 MiB + 777 bytes of the pattern.
    private const long BigSize = (200L * 1024 * 1024) + 777;
    private const string BigPlainHash = "6f8230ffe242fe59a19560a84ff68510a7dbdc76ba3f022f5d420254fa046fe4";

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null, IProgress<ProgressInfo>? progress = null, TimeProvider? time = null, BlobStoreOptions? blobOptions = null, CancellationToken cancellation = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), progress, time, cancellation: cancellation);
            Blobs = new BlobStore(blobOptions);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
            Blobs.Dispose();
        }
    }

    private sealed class Collector : IProgress<ProgressInfo>
    {
        public List<ProgressInfo> Reports { get; } = [];

        public void Report(ProgressInfo value)
        {
            Reports.Add(value);
        }
    }

    // Every call of the clock is a second later, so that no report is held back by the 50 ms throttle.
    private sealed class SteppingClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            _ticks += TimeSpan.TicksPerSecond;
            return _ticks;
        }
    }

    // Records the bytes it is offered and when it is asked to decide.
    private sealed class RecordingIntegrity : IEncryptedPackageIntegrity
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public Exception? FailWith { get; set; }

        public long Bytes { get; private set; }

        public int Completions { get; private set; }

        public string? StreamHash { get; private set; }

        public void Append(ReadOnlySpan<byte> ciphertext)
        {
            Assert.AreEqual(0, Completions, "Bytes were offered after the check was asked to decide.");
            _hash.AppendData(ciphertext);
            Bytes += ciphertext.Length;
        }

        public void Complete()
        {
            Completions++;
            StreamHash = Convert.ToHexStringLower(_hash.GetHashAndReset());
            if (FailWith is not null)
            {
                throw FailWith;
            }
        }
    }

    // A stream that counts what is read from it and can cancel the operation once enough was read.
    private sealed class WatchedStream(Stream inner, bool seekable = true, long cancelAfter = long.MaxValue, CancellationTokenSource? cancel = null) : Stream
    {
        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => seekable && inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => seekable ? inner.Length : throw new NotSupportedException();

        public override long Position
        {
            get => seekable ? inner.Position : throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int read = inner.Read(buffer);
            BytesRead += read;
            if (BytesRead >= cancelAfter)
            {
                cancel?.Cancel();
            }

            return read;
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
    }

    // The encrypted stream of the big case, produced one segment at a time without allocating, with the encryptor of this file.
    private sealed class GeneratedPackageStream : Stream
    {
        private readonly Aes _aes = Aes.Create();
        private readonly byte[] _buffer = new byte[Segment + 16];
        private readonly byte[] _hashInput = new byte[s_salt.Length + sizeof(uint)];
        private readonly byte[] _digest = new byte[64];
        private readonly byte[] _plain = new byte[Segment];
        private readonly long _size;
        private long _produced;
        private long _total;
        private int _offset;
        private int _count;
        private uint _segment;

        public GeneratedPackageStream(long size, byte[] key)
        {
            _size = size;
            _aes.SetKey(key);
            s_salt.CopyTo(_hashInput, 0);
            _total = 8 + PaddedSize(size);
            BinaryPrimitives.WriteUInt64LittleEndian(_buffer, (ulong)size);
            _count = 8;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => _total;

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            if (_offset == _count)
            {
                if (_produced >= _size)
                {
                    return 0;
                }

                Next();
            }

            int n = Math.Min(buffer.Length, _count - _offset);
            _buffer.AsSpan(_offset, n).CopyTo(buffer);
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
                _aes.Dispose();
            }

            base.Dispose(disposing);
        }

        private void Next()
        {
            int take = (int)Math.Min(Segment, _size - _produced);
            int padded = (take + 15) & ~15;
            long index = _produced % 251;
            for (int i = 0; i < padded; i++)
            {
                _plain[i] = i < take ? s_block[index] : (byte)0;
                index = index == 250 ? 0 : index + 1;
            }

            BinaryPrimitives.WriteUInt32LittleEndian(_hashInput.AsSpan(s_salt.Length), _segment);
            _ = SHA512.HashData(_hashInput, _digest);
            _ = _aes.EncryptCbc(_plain.AsSpan(0, padded), _digest.AsSpan(0, 16), _buffer.AsSpan(0, padded), PaddingMode.None);
            _segment++;
            _produced += take;
            _offset = 0;
            _count = padded;
        }
    }

    // ------------------------------------------------------------------ the encryptor of the tests

    private static byte[] BuildBlock()
    {
        byte[] block = new byte[251];
        for (int i = 0; i < block.Length; i++)
        {
            block[i] = (byte)(((i * 37) + 11) % 251);
        }

        return block;
    }

    private static long PaddedSize(long size)
    {
        return (size + 15) & ~15L;
    }

    private static byte[] Plain(int size)
    {
        byte[] plain = new byte[size];
        for (int i = 0; i < size; i++)
        {
            plain[i] = s_block[i % 251];
        }

        return plain;
    }

    private static byte[] HashOf(EncryptionHashAlgorithm hash, byte[] data)
    {
        return hash switch
        {
#pragma warning disable CA5350 // The reference vectors cover SHA-1 key data, which [MS-OFFCRYPTO] allows.
            EncryptionHashAlgorithm.Sha1 => SHA1.HashData(data),
#pragma warning restore CA5350
            EncryptionHashAlgorithm.Sha256 => SHA256.HashData(data),
            EncryptionHashAlgorithm.Sha384 => SHA384.HashData(data),
            _ => SHA512.HashData(data),
        };
    }

    private static byte[] EncryptAgile(AgileCase c, byte[]? trailing = null)
    {
        byte[] plain = Plain(c.Size);
        using var aes = Aes.Create();
        aes.SetKey(c.Key);
        List<byte> stream = [];
        stream.AddRange(BitConverter.GetBytes((ulong)c.Size));
        int segments = (c.Size + Segment - 1) / Segment;
        for (int i = 0; i < segments; i++)
        {
            int take = Math.Min(Segment, c.Size - (i * Segment));
            byte[] padded = new byte[(take + 15) & ~15];
            Array.Copy(plain, i * Segment, padded, 0, take);
            byte[] input = [.. s_salt, .. BitConverter.GetBytes((uint)i)];
            byte[] iv = HashOf(c.Hash, input)[..16];
            stream.AddRange(c.Cfb ? aes.EncryptCfb(padded, iv, PaddingMode.None, 8) : aes.EncryptCbc(padded, iv, PaddingMode.None));
        }

        if (trailing is not null)
        {
            stream.AddRange(trailing);
        }

        return [.. stream];
    }

    private static byte[] EncryptStandard(StandardCase c)
    {
        byte[] plain = Plain(c.Size);
        byte[] padded = new byte[(int)PaddedSize(c.Size)];
        plain.CopyTo(padded, 0);
        using var aes = Aes.Create();
        aes.SetKey(c.Key);
        return [.. BitConverter.GetBytes((ulong)c.Size), .. aes.EncryptEcb(padded, PaddingMode.None)];
    }

    private static string Sha256Hex(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    private static AgileCipherParameters KeyDataOf(AgileCase c)
    {
        return KeyData(c.Key.Length * 8, c.Hash, c.Cfb ? EncryptionCipherChaining.Cfb : EncryptionCipherChaining.Cbc);
    }

    private static AgileCipherParameters KeyData(
        int keyBits,
        EncryptionHashAlgorithm hash,
        EncryptionCipherChaining chaining,
        EncryptionCipherAlgorithm cipher = EncryptionCipherAlgorithm.Aes)
    {
        int hashSize = hash switch
        {
            EncryptionHashAlgorithm.Sha1 => 20,
            EncryptionHashAlgorithm.Sha256 => 32,
            EncryptionHashAlgorithm.Sha384 => 48,
            _ => 64,
        };
        return new AgileCipherParameters(16, 16, keyBits, hashSize, cipher, chaining, hash, [.. s_salt]);
    }

    private static AgileEncryptionInfo AgileInfo(AgileCipherParameters keyData)
    {
        return new AgileEncryptionInfo(keyData, null, null, 0, 0);
    }

    private static StandardEncryptionInfo StandardInfo(int keySize, uint algorithmId = 0x660E, uint hashId = 0x8004)
    {
        return new StandardEncryptionInfo(
            new EncryptionVersion(4, 2, 0x24),
            0x24,
            algorithmId,
            hashId,
            keySize,
            0x18,
            string.Empty,
            [.. new byte[16]],
            [.. new byte[16]],
            20,
            [.. new byte[32]]);
    }

    private static BlobId Expected(string plainHash)
    {
        return BlobId.Parse(plainHash);
    }

    private static byte[] Content(Run run, BlobId id)
    {
        using Stream stream = run.Blobs.Get(id).OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static T Throws<T>(Action action)
        where T : Exception
    {
        return Assert.Throws<T>(action);
    }

    // ------------------------------------------------------------------ the reference vectors

    [TestMethod]
    public void DecryptAgile_EveryCase_ReturnsTheBlobOfThePlaintextTheReferenceHashes()
    {
        foreach (AgileCase c in s_agile)
        {
            byte[] stream = EncryptAgile(c);
            Assert.AreEqual(c.StreamHash, Sha256Hex(stream), "The test encryptor disagrees with the reference: " + c.Name);

            using var run = new Run();
            BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope);

            Assert.AreEqual(Expected(c.PlainHash), id, c.Name);
            Assert.AreEqual(c.Size, run.Blobs.Get(id).Length, c.Name);
            Assert.AreEqual(c.PlainHash, Sha256Hex(Content(run, id)), c.Name);
        }
    }

    [TestMethod]
    public void DecryptAgile_StreamsOfTheReference_DecryptToThePattern()
    {
        // The streams as the reference wrote them, not as the test encryptor does: one byte (the size cuts the block) and twenty bytes with CFB.
        using var run = new Run();
        AgileCase one = s_agile.Single(static c => c.Name == "sha512 aes256 cbc 1");
        AgileCase twenty = s_agile.Single(static c => c.Name == "sha256 aes256 cfb 20");

        BlobId first = EncryptedPackageReader.DecryptAgile(new MemoryStream(Convert.FromHexString(AgileOneByteStream)), AgileInfo(KeyDataOf(one)), one.Key, run.Blobs, run.Scope);
        BlobId second = EncryptedPackageReader.DecryptAgile(new MemoryStream(Convert.FromHexString(AgileTwentyBytesCfbStream)), AgileInfo(KeyDataOf(twenty)), twenty.Key, run.Blobs, run.Scope);

        CollectionAssert.AreEqual(Plain(1), Content(run, first));
        CollectionAssert.AreEqual(Plain(20), Content(run, second));
    }

    [TestMethod]
    public void DecryptStandard_EveryCase_ReturnsTheBlobOfThePlaintextTheReferenceHashes()
    {
        foreach (StandardCase c in s_standard)
        {
            byte[] stream = EncryptStandard(c);
            Assert.AreEqual(c.StreamHash, Sha256Hex(stream), "The test encryptor disagrees with the reference: " + c.Name);

            using var run = new Run();
            BlobId id = EncryptedPackageReader.DecryptStandard(new MemoryStream(stream), StandardInfo(c.Key.Length * 8), c.Key, run.Blobs, run.Scope);

            Assert.AreEqual(Expected(c.PlainHash), id, c.Name);
            Assert.AreEqual(c.Size, run.Blobs.Get(id).Length, c.Name);
        }
    }

    [TestMethod]
    public void DecryptStandard_StreamsOfTheReference_DecryptToThePattern()
    {
        using var run = new Run();

        BlobId one = EncryptedPackageReader.DecryptStandard(new MemoryStream(Convert.FromHexString(StandardOneByteStream)), StandardInfo(128), s_key128, run.Blobs, run.Scope);
        BlobId twenty = EncryptedPackageReader.DecryptStandard(new MemoryStream(Convert.FromHexString(StandardTwentyBytesStream)), StandardInfo(192), s_key192, run.Blobs, run.Scope);

        CollectionAssert.AreEqual(Plain(1), Content(run, one));
        CollectionAssert.AreEqual(Plain(20), Content(run, twenty));
    }

    [TestMethod]
    public void DecryptAgile_ANonSeekableSource_GivesTheSameBlob()
    {
        AgileCase c = s_agile[0];
        using var run = new Run();

        BlobId id = EncryptedPackageReader.DecryptAgile(new WatchedStream(new MemoryStream(EncryptAgile(c)), seekable: false), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope);

        Assert.AreEqual(Expected(c.PlainHash), id);
    }

    [TestMethod]
    public void DecryptAgile_TheSourceIsReadFromItsPositionAndIsNotClosed()
    {
        AgileCase c = s_agile[0];
        byte[] stream = [.. new byte[7], .. EncryptAgile(c)];
        var source = new MemoryStream(stream) { Position = 7 };
        using var run = new Run();

        BlobId id = EncryptedPackageReader.DecryptAgile(source, AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope);

        Assert.AreEqual(Expected(c.PlainHash), id);
        Assert.IsTrue(source.CanRead, "The reader closed the source.");
        Assert.AreEqual(stream.Length, source.Position);
    }

    // ------------------------------------------------------------------ integrity

    [TestMethod]
    public void DecryptAgile_TheIntegrityCheckSeesEveryByteOnceAndDecidesBeforeTheBlobIsReturned()
    {
        AgileCase c = s_agile[2];
        byte[] stream = EncryptAgile(c, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]);
        Assert.AreEqual(TrailingStreamHash, Sha256Hex(stream), "The test encryptor disagrees with the reference.");
        var integrity = new RecordingIntegrity();
        using var run = new Run();

        BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope, integrity: integrity);

        Assert.AreEqual(1, integrity.Completions);
        Assert.AreEqual(stream.Length, integrity.Bytes);
        Assert.AreEqual(TrailingStreamHash, integrity.StreamHash, "The size field, the segments and the trailing bytes, in order.");
        Assert.AreEqual(Expected(TrailingPlainHash), id, "Bytes after the padded size are not part of the package.");
        Assert.AreEqual(c.Size, run.Blobs.Get(id).Length);
    }

    [TestMethod]
    public void DecryptAgile_AnEmptyPackage_StillGoesThroughTheIntegrityCheck()
    {
        AgileCase c = s_agile.Single(static x => x.Size == 0);
        var integrity = new RecordingIntegrity();
        using var run = new Run();

        BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope, integrity: integrity);

        Assert.AreEqual(1, integrity.Completions);
        Assert.AreEqual(8, integrity.Bytes);
        Assert.AreEqual(0, run.Blobs.Get(id).Length);
    }

    [TestMethod]
    public void DecryptAgile_AFailedIntegrityCheck_StoresNoBlobAndShowsNoPlaintext()
    {
        AgileCase c = s_agile[0];
        var failure = new CorruptDocumentException(DiagnosticCode.Parse("PS3202"), "The integrity check failed.");
        var integrity = new RecordingIntegrity { FailWith = failure };
        using var run = new Run();

        CorruptDocumentException thrown = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope, integrity: integrity));

        Assert.AreSame(failure, thrown);
        Assert.AreEqual(1, integrity.Completions);
        Assert.AreEqual(0, run.Blobs.Count, "The blob of a package that failed the check must not be published.");
        Assert.AreEqual(0, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void DecryptAgile_AFailedIntegrityCheckOfASpilledPackage_DeletesTheTemporaryFile()
    {
        AgileCase c = s_agile[0];
        var integrity = new RecordingIntegrity { FailWith = new CorruptDocumentException(DiagnosticCode.Parse("PS3202"), "The integrity check failed.") };
        using var run = new Run(blobOptions: new BlobStoreOptions { MaxInMemoryBytes = 1024, AllowTemporaryFiles = true });

        _ = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope, integrity: integrity));

        Assert.AreEqual(0, run.Blobs.Count);
        Assert.AreEqual(0, run.Blobs.TemporaryFileCount);
        Assert.AreEqual(0, run.Blobs.TemporaryFileBytes);
    }

    // ------------------------------------------------------------------ damaged streams and limits

    [TestMethod]
    public void DecryptAgile_AStreamShorterThanTheSizeField_IsDamaged()
    {
        AgileCase c = s_agile[0];
        using var run = new Run();

        CorruptDocumentException exception = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(new MemoryStream(new byte[5]), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope));

        Assert.AreEqual("PS3208", exception.Code.Value);
        CollectionAssert.Contains(run.Codes, "PS3208");
    }

    [TestMethod]
    public void DecryptAgile_ASeekableStreamThatIsTooShort_FailsBeforeAnythingIsDecrypted()
    {
        AgileCase c = s_agile[0];
        byte[] stream = EncryptAgile(c);
        var watched = new WatchedStream(new MemoryStream(stream[..(stream.Length - 16)]));
        var integrity = new RecordingIntegrity();
        using var run = new Run();

        CorruptDocumentException exception = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(watched, AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope, integrity: integrity));

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual(8, watched.BytesRead, "Only the size field was read.");
        Assert.AreEqual(0, integrity.Completions);
        Assert.AreEqual(0, run.Blobs.Count);
    }

    [TestMethod]
    public void DecryptAgile_ANonSeekableStreamThatEndsEarly_IsDamagedAndNothingIsStored()
    {
        AgileCase c = s_agile[0];
        byte[] stream = EncryptAgile(c);
        var integrity = new RecordingIntegrity();
        using var run = new Run();

        CorruptDocumentException exception = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(new WatchedStream(new MemoryStream(stream[..(stream.Length - 100)]), seekable: false), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope, integrity: integrity));

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual(0, integrity.Completions, "A damaged stream is not judged by the integrity check.");
        Assert.AreEqual(0, run.Blobs.Count);
    }

    [TestMethod]
    public void DecryptStandard_AStreamThatIsTooShort_IsDamaged()
    {
        StandardCase c = s_standard[0];
        byte[] stream = EncryptStandard(c);
        using var run = new Run();

        CorruptDocumentException exception = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptStandard(new MemoryStream(stream[..(stream.Length - 1)]), StandardInfo(128), c.Key, run.Blobs, run.Scope));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void DecryptAgile_AStreamSizeAboveMaxInputBytes_IsRefusedBeforeAnythingIsDecrypted()
    {
        AgileCase c = s_agile[0];
        var watched = new WatchedStream(new MemoryStream(EncryptAgile(c)));
        using var run = new Run(ResourceLimits.Server with { MaxInputBytes = 9999 });

        ResourceLimitExceededException exception = Throws<ResourceLimitExceededException>(
            () => EncryptedPackageReader.DecryptAgile(watched, AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.AreEqual(9999, exception.ConfiguredValue);
        Assert.AreEqual(10000, exception.ObservedValue);
        Assert.AreEqual(8, watched.BytesRead);
        CollectionAssert.Contains(run.Codes, "PS0511");
    }

    [TestMethod]
    public void DecryptAgile_AStreamSizeAtMaxInputBytes_IsAccepted()
    {
        AgileCase c = s_agile[0];
        using var run = new Run(ResourceLimits.Server with { MaxInputBytes = 10000 });

        BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope);

        Assert.AreEqual(Expected(c.PlainHash), id);
    }

    [TestMethod]
    public void DecryptAgile_AHugeStreamSize_IsALimitErrorAndNotAnOverflow()
    {
        AgileCase c = s_agile[0];
        foreach (ulong declared in new[] { ulong.MaxValue, (ulong)long.MaxValue, (ulong)long.MaxValue - 7, (ulong)long.MaxValue + 1 })
        {
            byte[] stream = new byte[24];
            BinaryPrimitives.WriteUInt64LittleEndian(stream, declared);
            using var run = new Run(ResourceLimits.Server with { MaxInputBytes = long.MaxValue });

            ResourceLimitExceededException exception = Throws<ResourceLimitExceededException>(
                () => EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope));

            Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId, declared.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void DecryptAgile_AStreamSizeThatTheStreamCannotHold_IsDamagedWithoutAllocatingForIt()
    {
        AgileCase c = s_agile[0];
        byte[] stream = new byte[8 + 32];
        BinaryPrimitives.WriteUInt64LittleEndian(stream, 1_000_000_000_000UL);
        using var run = new Run(ResourceLimits.Server with { MaxInputBytes = long.MaxValue });

        CorruptDocumentException exception = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope));

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual(0, run.Blobs.MemoryBytes);
    }

    // ------------------------------------------------------------------ parameters

    [TestMethod]
    public void DecryptAgile_AnAlgorithmThatIsNotSupported_IsRefusedWithPs3207()
    {
        AgileCase c = s_agile[0];
        using var run = new Run();
        AgileCipherParameters[] unsupported =
        [
            KeyData(256, EncryptionHashAlgorithm.Sha512, EncryptionCipherChaining.Cbc, EncryptionCipherAlgorithm.Des),
            KeyData(256, EncryptionHashAlgorithm.Sha512, EncryptionCipherChaining.Cbc, EncryptionCipherAlgorithm.Rc2),
            KeyData(256, EncryptionHashAlgorithm.Sha512, EncryptionCipherChaining.Unknown),
            KeyData(256, EncryptionHashAlgorithm.Md5, EncryptionCipherChaining.Cbc),
        ];

        foreach (AgileCipherParameters keyData in unsupported)
        {
            UnsupportedFormatException exception = Throws<UnsupportedFormatException>(
                () => EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(keyData), c.Key, run.Blobs, run.Scope));

            Assert.AreEqual("PS3207", exception.Code.Value);
        }
    }

    [TestMethod]
    public void DecryptAgile_AKeyDataThatDoesNotFitAes_IsDamaged()
    {
        AgileCase c = s_agile[0];
        using var run = new Run();
        AgileCipherParameters good = KeyDataOf(c);

        CorruptDocumentException badBlock = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(good with { BlockSize = 8 }), c.Key, run.Blobs, run.Scope));
        CorruptDocumentException badKeyBits = Throws<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(good with { KeyBits = 200 }), c.Key, run.Blobs, run.Scope));

        Assert.AreEqual("PS3208", badBlock.Code.Value);
        Assert.AreEqual("PS3208", badKeyBits.Code.Value);
    }

    [TestMethod]
    public void Decrypt_AKeyOfTheWrongLength_IsAnArgumentError()
    {
        AgileCase c = s_agile[0];
        using var run = new Run();

        _ = Throws<ArgumentException>(() => EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(KeyDataOf(c)), s_key128, run.Blobs, run.Scope));
        _ = Throws<ArgumentException>(() => EncryptedPackageReader.DecryptStandard(new MemoryStream(EncryptStandard(s_standard[0])), StandardInfo(256), s_key128, run.Blobs, run.Scope));
    }

    [TestMethod]
    public void DecryptStandard_ASchemeThatIsNotAesWithSha1_IsRefusedWithPs3207()
    {
        using var run = new Run();

        UnsupportedFormatException cipher = Throws<UnsupportedFormatException>(
            () => EncryptedPackageReader.DecryptStandard(new MemoryStream(EncryptStandard(s_standard[0])), StandardInfo(128, algorithmId: 0x6801), s_key128, run.Blobs, run.Scope));
        UnsupportedFormatException hash = Throws<UnsupportedFormatException>(
            () => EncryptedPackageReader.DecryptStandard(new MemoryStream(EncryptStandard(s_standard[0])), StandardInfo(128, hashId: 0x8003), s_key128, run.Blobs, run.Scope));

        Assert.AreEqual("PS3207", cipher.Code.Value);
        Assert.AreEqual("PS3207", hash.Code.Value);
    }

    [TestMethod]
    public void Decrypt_NullArguments_AreRejected()
    {
        AgileCase c = s_agile[0];
        using var run = new Run();
        AgileEncryptionInfo info = AgileInfo(KeyDataOf(c));

        _ = Throws<ArgumentNullException>(() => EncryptedPackageReader.DecryptAgile(null!, info, c.Key, run.Blobs, run.Scope));
        _ = Throws<ArgumentNullException>(() => EncryptedPackageReader.DecryptAgile(new MemoryStream(), null!, c.Key, run.Blobs, run.Scope));
        _ = Throws<ArgumentNullException>(() => EncryptedPackageReader.DecryptAgile(new MemoryStream(), info, c.Key, null!, run.Scope));
        _ = Throws<ArgumentNullException>(() => EncryptedPackageReader.DecryptAgile(new MemoryStream(), info, c.Key, run.Blobs, null!));
        _ = Throws<ArgumentNullException>(() => EncryptedPackageReader.DecryptStandard(new MemoryStream(), null!, s_key128, run.Blobs, run.Scope));
    }

    // ------------------------------------------------------------------ blob store policy

    [TestMethod]
    public void DecryptAgile_APackageBeyondTheMemoryBudget_GoesToATemporaryFile()
    {
        AgileCase c = s_agile[0];
        using var run = new Run(blobOptions: new BlobStoreOptions { MaxInMemoryBytes = 4096, AllowTemporaryFiles = true });

        BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope);

        Assert.IsTrue(run.Blobs.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.TemporaryFile, kind);
        Assert.AreEqual(c.PlainHash, Sha256Hex(Content(run, id)));
    }

    [TestMethod]
    public void DecryptAgile_APackageBeyondTheMemoryBudgetWithoutTemporaryFiles_IsALimitError()
    {
        AgileCase c = s_agile[0];
        using var run = new Run(blobOptions: new BlobStoreOptions { MaxInMemoryBytes = 4096, AllowTemporaryFiles = false });

        ResourceLimitExceededException exception = Throws<ResourceLimitExceededException>(
            () => EncryptedPackageReader.DecryptAgile(new MemoryStream(EncryptAgile(c)), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, exception.LimitId);
        Assert.AreEqual(0, run.Blobs.Count);
    }

    // ------------------------------------------------------------------ progress and cancellation (FR-SEC-010)

    [TestMethod]
    public void DecryptAgile_ProgressCountsTheBytesOfTheStreamOncePerGroupOfSixtyFourKibibytes()
    {
        const int Size = 1024 * 1024;
        AgileCase c = new("progress", Size, s_key256, EncryptionHashAlgorithm.Sha512, false, string.Empty, string.Empty);
        byte[] stream = EncryptAgile(c);
        var collector = new Collector();
        using var run = new Run(progress: collector, time: new SteppingClock());
        using ProgressScope phase = run.Scope.Progress.BeginPhase(ProgressPhase.Decrypting, 1, stream.Length, ProgressUnit.Bytes);

        _ = EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope, phase);
        phase.Complete();

        Assert.AreEqual(stream.Length, phase.Completed);
        Assert.IsTrue(collector.Reports.All(static r => r.Phase == ProgressPhase.Decrypting));
        Assert.IsTrue(collector.Reports.Count >= 16, "Expected a report per 64 KiB of a 1 MiB package, got " + collector.Reports.Count);
        for (int i = 1; i < collector.Reports.Count; i++)
        {
            Assert.IsTrue(collector.Reports[i].Fraction >= collector.Reports[i - 1].Fraction, "The fraction decreased.");
            Assert.IsTrue(collector.Reports[i].Completed - collector.Reports[i - 1].Completed <= (2 * EncryptedPackageReader.ProgressGroupBytes), "A report skipped a group.");
        }

        Assert.AreEqual(1.0, collector.Reports[^1].Fraction);
    }

    [TestMethod]
    public void DecryptAgile_CancellationDuringTheStream_StopsWithinOneGroupAndStoresNothing()
    {
        const int Size = 4 * 1024 * 1024;
        AgileCase c = new("cancel", Size, s_key256, EncryptionHashAlgorithm.Sha512, false, string.Empty, string.Empty);
        byte[] stream = EncryptAgile(c);
        using var cancel = new CancellationTokenSource();
        var watched = new WatchedStream(new MemoryStream(stream), cancelAfter: 1024 * 1024, cancel: cancel);
        var integrity = new RecordingIntegrity();
        using var run = new Run(cancellation: cancel.Token);

        _ = Assert.Throws<OperationCanceledException>(
            () => EncryptedPackageReader.DecryptAgile(watched, AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope, integrity: integrity));

        Assert.IsGreaterThanOrEqualTo(1024 * 1024, watched.BytesRead);
        Assert.IsLessThanOrEqualTo((1024 * 1024) + EncryptedPackageReader.ProgressGroupBytes + EncryptedPackageReader.SegmentSize, watched.BytesRead, "The reader went on for more than a group after the cancellation.");
        Assert.AreEqual(0, integrity.Completions);
        Assert.AreEqual(0, run.Blobs.Count);
        Assert.AreEqual(0, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void DecryptAgile_ACancelledOperation_ReadsNothing()
    {
        AgileCase c = s_agile[0];
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var watched = new WatchedStream(new MemoryStream(EncryptAgile(c)));
        using var run = new Run(cancellation: cancel.Token);

        _ = Assert.Throws<OperationCanceledException>(
            () => EncryptedPackageReader.DecryptAgile(watched, AgileInfo(KeyDataOf(c)), c.Key, run.Blobs, run.Scope));

        Assert.AreEqual(0, watched.BytesRead);
    }

    // ------------------------------------------------------------------ memory (NFR-SEC-003)

    // Samples the live managed memory (after a full collection) at every progress report, which comes about once per two megabytes.
    private sealed class MemorySampler : IProgress<ProgressInfo>
    {
        public long Samples { get; private set; }

        public long MaxLiveBytes { get; private set; }

        public void Report(ProgressInfo value)
        {
            Samples++;
            MaxLiveBytes = Math.Max(MaxLiveBytes, GC.GetTotalMemory(forceFullCollection: true));
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DoNotParallelize] // GC.GetTotalMemory is process-wide: tests running beside this one would count against its bound.
    public void DecryptAgile_TwoHundredMegabytePackage_StaysUnderSixteenMegabytesOfManagedMemoryAndMatchesTheReference()
    {
        byte[] key = s_key256;
        AgileEncryptionInfo info = AgileInfo(KeyData(256, EncryptionHashAlgorithm.Sha512, EncryptionCipherChaining.Cbc));
        var sampler = new MemorySampler();
        using var run = new Run(
            ResourceLimits.Server with { MaxInputBytes = 1L << 31 },
            sampler,
            new SteppingClock(),
            new BlobStoreOptions { MaxInMemoryBytes = 1024 * 1024, AllowTemporaryFiles = true });

        // A small package first, so that the code that runs once (the JIT, the pools) is not counted.
        using (var warmRun = new Run())
        {
            using var warm = new GeneratedPackageStream(65536, key);
            _ = EncryptedPackageReader.DecryptAgile(warm, info, key, warmRun.Blobs, warmRun.Scope);
        }

        using var source = new GeneratedPackageStream(BigSize, key);
        using ProgressScope phase = run.Scope.Progress.BeginPhase(ProgressPhase.Decrypting, 1, source.Length, ProgressUnit.Bytes);
        long baseline = GC.GetTotalMemory(forceFullCollection: true);
        long before = GC.GetAllocatedBytesForCurrentThread();

        BlobId id = EncryptedPackageReader.DecryptAgile(source, info, key, run.Blobs, run.Scope, phase);

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(Expected(BigPlainHash), id);
        Assert.AreEqual(BigSize, run.Blobs.Get(id).Length);
        Assert.IsTrue(run.Blobs.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.TemporaryFile, kind);
        Assert.IsGreaterThan(20, sampler.Samples, "The memory was sampled too rarely to say anything.");
        Assert.IsLessThan(16L * 1024 * 1024, sampler.MaxLiveBytes - baseline, "Decrypting 200 MiB held " + (sampler.MaxLiveBytes - baseline) + " bytes.");

        // Not a bound of its own: a reader that buffered the package would allocate more than its size, and one that streams allocates a few small objects per segment.
        Assert.IsLessThan(64L * 1024 * 1024, allocated, "Decrypting 200 MiB allocated " + allocated + " bytes.");
    }
}
