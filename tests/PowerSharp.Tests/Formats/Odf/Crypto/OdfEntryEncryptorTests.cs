// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Crypto;

/// <summary>
/// Tests of <see cref="OdfEntryEncryptor"/>, <see cref="OdfEncryptingStream"/> and the encrypting save of <see cref="OdfPackageWriter"/> (T23.14.04,
/// FR-ODP-346, FR-ODP-350, NFR-ODP-004): AES-256-CBC with PKCS#7 padding after raw DEFLATE, a start key that is the SHA-256 of the password, a salt
/// and an IV per entry drawn in order from the injected random source, the <c>sha256-1k</c> checksum, which entries are encrypted, the thumbnail left
/// out, cleared key material, and identical output whatever the number of threads.
/// </summary>
/// <remarks>
/// The ciphertexts are checked twice: by a decryption written here from framework primitives only (<see cref="SHA256"/>,
/// <see cref="Rfc2898DeriveBytes"/>, <see cref="Aes"/> with <see cref="PaddingMode.PKCS7"/>, which judges the padding strictly, and
/// <see cref="DeflateStream"/>), and by the reading side of the library (<see cref="OdfEntryDecryptor"/>). The expected sizes, padding lengths,
/// checksums and plaintexts are literals or computed here with the framework, not read from the code under test.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-346")]
public sealed class OdfEntryEncryptorTests
{
    private const string Password = "correct horse battery";
    private const int Iterations = 10_000;
    private const ulong Seed = 0x0DF1_2026;
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private const string DrawNs = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string ChecksumUrn = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k";

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

    private sealed class Run : IDisposable
    {
        private readonly List<IDisposable> _disposables = [];

        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server with { MaxCompressionRatio = 100_000 }, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore();
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public IBlobSource Blob(byte[] content)
        {
            return Blobs.Get(Blobs.Add(content));
        }

        public SecretValue Secret(string password = Password)
        {
            var secret = SecretValue.FromChars(password);
            _disposables.Add(secret);
            return secret;
        }

        public OdfEntryEncryptor Encryptor(
            OdfEncryptionOptions? options = null,
            IRandomSource? random = null,
            int? degree = null,
            OperationScope? scope = null,
            string password = Password)
        {
            var encryptor = new OdfEntryEncryptor(
                Secret(password),
                options ?? new OdfEncryptionOptions { Pbkdf2Iterations = Iterations },
                Blobs,
                scope ?? Scope,
                random,
                maxDegreeOfParallelism: degree);
            _disposables.Add(encryptor);
            return encryptor;
        }

        public OdfEntryDecryptor Decryptor(string password = Password)
        {
            var decryptor = new OdfEntryDecryptor(Secret(password), Scope);
            _disposables.Add(decryptor);
            return decryptor;
        }

        public void Dispose()
        {
            foreach (IDisposable disposable in _disposables)
            {
                disposable.Dispose();
            }

            Blobs.Dispose();
            Scope.Dispose();
        }
    }

    private sealed record CentralEntry(string Name, ushort Method);

    // ---- helpers ----

    private static OdfEncryptionOptions Options(bool encryptThumbnail = false, OdfCipher cipher = OdfCipher.Aes256Cbc)
    {
        return new OdfEncryptionOptions { Pbkdf2Iterations = Iterations, EncryptThumbnail = encryptThumbnail, Cipher = cipher };
    }

    // x(i+1) = (1103515245 x(i) + 12345) mod 2^31, bits 16 to 23: bytes that DEFLATE cannot shrink.
    private static byte[] Noise(int length, long seed = 7)
    {
        byte[] bytes = new byte[length];
        long x = seed;
        for (int i = 0; i < bytes.Length; i++)
        {
            x = ((1103515245L * x) + 12345L) & 0x7FFFFFFFL;
            bytes[i] = (byte)((x >> 16) & 0xFF);
        }

        return bytes;
    }

    private static byte[] Text(int length)
    {
        const string Line = "Revenue grew by twelve percent across every region. ";
        var builder = new StringBuilder();
        while (builder.Length < length)
        {
            _ = builder.Append(Line);
        }

        return Encoding.UTF8.GetBytes(builder.ToString(0, length));
    }

    private static byte[] ReadAll(Stream stream)
    {
        using (stream)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    private static byte[] Cipher(OdfEncryptedEntry entry)
    {
        return ReadAll(entry.Ciphertext.OpenRead());
    }

    // Decryption written from framework primitives: the start key is SHA-256 of the UTF-8 password, the key PBKDF2-HMAC-SHA1 of the start key.
    private static byte[] IndependentCompressed(OdfEncryptionData data, byte[] cipher, string password = Password)
    {
        byte[] start = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(start, data.Salt.ToArray(), data.IterationCount!.Value, HashAlgorithmName.SHA1, 32);
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.DecryptCbc(cipher, data.InitialisationVector.AsSpan(), PaddingMode.PKCS7);
    }

    private static byte[] Inflate(byte[] compressed)
    {
        using var source = new MemoryStream(compressed, writable: false);
        using var deflate = new DeflateStream(source, CompressionMode.Decompress);
        using var copy = new MemoryStream();
        deflate.CopyTo(copy);
        return copy.ToArray();
    }

    private static ManifestEntry ManifestOf(OdfEncryptedEntry entry)
    {
        return new ManifestEntry(entry.Path, "text/xml", Size: entry.Size, Encryption: entry.Data);
    }

    private static byte[] DecryptWithTheLibrary(Run run, OdfEncryptedEntry entry, string password = Password)
    {
        return ReadAll(run.Decryptor(password).Open(ManifestOf(entry), entry.Ciphertext.OpenRead()));
    }

    // ImmutableArray compares by reference, so the records are compared member by member.
    private static void AssertSameData(OdfEncryptionData expected, OdfEncryptionData actual)
    {
        Assert.AreEqual(expected.ChecksumType, actual.ChecksumType);
        CollectionAssert.AreEqual(expected.Checksum.ToArray(), actual.Checksum.ToArray());
        Assert.AreEqual(expected.AlgorithmName, actual.AlgorithmName);
        CollectionAssert.AreEqual(expected.InitialisationVector.ToArray(), actual.InitialisationVector.ToArray());
        Assert.AreEqual(expected.StartKeyGenerationName, actual.StartKeyGenerationName);
        Assert.AreEqual(expected.StartKeySize, actual.StartKeySize);
        Assert.AreEqual(expected.KeyDerivationName, actual.KeyDerivationName);
        Assert.AreEqual(expected.KeySize, actual.KeySize);
        Assert.AreEqual(expected.IterationCount, actual.IterationCount);
        CollectionAssert.AreEqual(expected.Salt.ToArray(), actual.Salt.ToArray());
    }

    private static void AssertDescribesAes256Cbc(OdfEncryptedEntry entry, int iterations = Iterations)
    {
        OdfEncryptionData data = entry.Data;
        Assert.AreEqual("http://www.w3.org/2001/04/xmlenc#aes256-cbc", data.AlgorithmName);
        Assert.AreEqual(ChecksumUrn, data.ChecksumType);
        Assert.AreEqual("PBKDF2", data.KeyDerivationName);
        Assert.AreEqual(32, data.KeySize);
        Assert.AreEqual(iterations, data.IterationCount);
        Assert.AreEqual("http://www.w3.org/2001/04/xmlenc#sha256", data.StartKeyGenerationName);
        Assert.AreEqual(32, data.StartKeySize);
        Assert.AreEqual(16, data.Salt.Length);
        Assert.AreEqual(16, data.InitialisationVector.Length);
        Assert.AreEqual(32, data.Checksum.Length);
        Assert.IsFalse(data.HasKeyInfo);
        Assert.IsNull(data.Check(entry.Path), "a reader of this library accepts the data");
    }

    // ---- one entry, checked without the code under test (FR-ODP-346) ----

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(1023)]
    [DataRow(1024)]
    [DataRow(1025)]
    [DataRow(16383)]
    [DataRow(16384)]
    [DataRow(16385)]
    [DataRow(100_000)]
    public void Encrypt_AnEntryOfAnySizeDecryptsWithPlainFrameworkPrimitives(int length)
    {
        foreach (byte[] plaintext in new[] { Noise(length), Text(length) })
        {
            using var run = new Run();
            OdfEncryptedEntry entry = run.Encryptor().Encrypt("Pictures/a.bin", run.Blob(plaintext));

            byte[] cipher = Cipher(entry);
            byte[] compressed = IndependentCompressed(entry.Data, cipher);
            CollectionAssert.AreEqual(plaintext, Inflate(compressed));
            Assert.AreEqual(length, entry.Size);
            Assert.AreEqual(((compressed.Length / 16) + 1) * 16, cipher.Length, "PKCS#7 pads to the next block and adds a whole block to a multiple of 16");
            AssertDescribesAes256Cbc(entry);
            byte[] expectedChecksum = SHA256.HashData(compressed.AsSpan(0, Math.Min(1024, compressed.Length)));
            CollectionAssert.AreEqual(expectedChecksum, entry.Data.Checksum.ToArray());
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(1024)]
    [DataRow(16385)]
    [DataRow(100_000)]
    public void Encrypt_TheLibraryDecryptorReadsTheEntryBack(int length)
    {
        using var run = new Run();
        byte[] plaintext = length % 2 == 0 ? Noise(length) : Text(length);
        OdfEncryptedEntry entry = run.Encryptor().Encrypt("content.xml", run.Blob(plaintext));

        CollectionAssert.AreEqual(plaintext, DecryptWithTheLibrary(run, entry));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(",", run.Sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    public void Encrypt_APasswordThatIsNotTheOneIsRejectedByTheChecksumOfTheReader()
    {
        using var run = new Run();
        OdfEncryptedEntry entry = run.Encryptor().Encrypt("content.xml", run.Blob(Text(5000)));
        OdfEntryDecryptor wrong = run.Decryptor("not the password");

        Stream stream = wrong.Open(ManifestOf(entry), entry.Ciphertext.OpenRead());
        InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(() => ReadAll(stream));

        Assert.AreEqual("PSA3103", exception.Code.Value);
    }

    [TestMethod]
    public void Encrypt_APasswordWithNonAsciiCharactersUsesTheUtf8BytesForTheStartKey()
    {
        using var run = new Run();
        const string Unicode = "pa\u00df\u00fcw\u00f6rd \u2713";
        OdfEncryptedEntry entry = run.Encryptor(password: Unicode).Encrypt("content.xml", run.Blob(Text(300)));

        CollectionAssert.AreEqual(Text(300), Inflate(IndependentCompressed(entry.Data, Cipher(entry), Unicode)));
    }

    // ---- salts and IVs: injectable source, fresh per entry (FR-ODP-346, FR-ODP-350) ----

    [TestMethod]
    [Requirement("FR-ODP-350")]
    public void EncryptAll_DrawsTheSaltThenTheIvOfEveryEntryInOrderFromTheInjectedSource()
    {
        using var run = new Run();
        OdfEntryEncryptor encryptor = run.Encryptor(random: RandomSource.CreateDeterministic(Seed));
        OdfEntryInput[] inputs =
        [
            new("content.xml", run.Blob(Text(400))),
            new("styles.xml", run.Blob(Text(400))),
            new("Pictures/a.png", run.Blob(s_png)),
        ];

        IReadOnlyList<OdfEncryptedEntry> entries = encryptor.EncryptAll(inputs);

        IRandomSource reference = RandomSource.CreateDeterministic(Seed);
        for (int i = 0; i < inputs.Length; i++)
        {
            Assert.AreEqual(inputs[i].Path, entries[i].Path);
            CollectionAssert.AreEqual(RandomSource.GetBytes(reference, 16), entries[i].Data.Salt.ToArray(), "salt of entry " + i);
            CollectionAssert.AreEqual(RandomSource.GetBytes(reference, 16), entries[i].Data.InitialisationVector.ToArray(), "IV of entry " + i);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-350")]
    public void EncryptAll_TheSameSeedGivesTheSameBytesAndAnotherSeedDoesNot()
    {
        byte[] Encrypt(ulong seed, out OdfEncryptionData data)
        {
            using var run = new Run();
            OdfEncryptedEntry entry = run.Encryptor(random: RandomSource.CreateDeterministic(seed)).Encrypt("content.xml", run.Blob(Text(3000)));
            data = entry.Data;
            return Cipher(entry);
        }

        byte[] first = Encrypt(Seed, out OdfEncryptionData firstData);
        byte[] second = Encrypt(Seed, out OdfEncryptionData secondData);
        byte[] other = Encrypt(Seed + 1, out OdfEncryptionData otherData);

        CollectionAssert.AreEqual(first, second);
        AssertSameData(firstData, secondData);
        CollectionAssert.AreNotEqual(first, other);
        CollectionAssert.AreNotEqual(firstData.Salt.ToArray(), otherData.Salt.ToArray());
    }

    [TestMethod]
    [Requirement("FR-ODP-350")]
    public void EncryptAll_TheSystemSourceGivesEveryEntryAndEveryRunAFreshSaltAndIv()
    {
        using var run = new Run();
        byte[] same = Text(2000);
        OdfEntryEncryptor encryptor = run.Encryptor();

        IReadOnlyList<OdfEncryptedEntry> first = encryptor.EncryptAll([new("a.xml", run.Blob(same)), new("b.xml", run.Blob(same))]);
        IReadOnlyList<OdfEncryptedEntry> again = encryptor.EncryptAll([new("a.xml", run.Blob(same))]);

        Assert.AreEqual(first[0].Data.ChecksumType, first[1].Data.ChecksumType);
        CollectionAssert.AreNotEqual(first[0].Data.Salt.ToArray(), first[1].Data.Salt.ToArray());
        CollectionAssert.AreNotEqual(first[0].Data.InitialisationVector.ToArray(), first[1].Data.InitialisationVector.ToArray());
        CollectionAssert.AreNotEqual(Cipher(first[0]), Cipher(first[1]), "equal plaintexts must not give equal ciphertexts");
        CollectionAssert.AreNotEqual(first[0].Data.Salt.ToArray(), again[0].Data.Salt.ToArray());
        CollectionAssert.AreNotEqual(Cipher(first[0]), Cipher(again[0]));
    }

    // ---- threads (NFR-ODP-004) ----

    [TestMethod]
    [Requirement("NFR-ODP-004")]
    public void EncryptAll_TheResultDoesNotDependOnTheNumberOfThreads()
    {
        List<byte[]> Encrypt(int? degree)
        {
            using var run = new Run();
            OdfEntryEncryptor encryptor = run.Encryptor(random: RandomSource.CreateDeterministic(Seed), degree: degree);
            var inputs = new List<OdfEntryInput>();
            for (int i = 0; i < 12; i++)
            {
                inputs.Add(new OdfEntryInput("Pictures/p" + i + ".bin", run.Blob(i % 2 == 0 ? Noise(500 + (i * 997), i) : Text(2000 + (i * 313)))));
            }

            return [.. encryptor.EncryptAll(inputs).Select(static e => Cipher(e).Concat(e.Data.Checksum).ToArray())];
        }

        List<byte[]> sequential = Encrypt(1);
        List<byte[]> parallel = Encrypt(null);
        List<byte[]> limited = Encrypt(3);

        Assert.AreEqual(12, sequential.Count);
        for (int i = 0; i < sequential.Count; i++)
        {
            CollectionAssert.AreEqual(sequential[i], parallel[i], "entry " + i + " with every processor");
            CollectionAssert.AreEqual(sequential[i], limited[i], "entry " + i + " with three threads");
        }
    }

    [TestMethod]
    public void EncryptAll_AnEmptyListGivesAnEmptyResult()
    {
        using var run = new Run();

        Assert.AreEqual(0, run.Encryptor().EncryptAll([]).Count);
    }

    // ---- which entries ----

    [TestMethod]
    [DataRow("content.xml", true)]
    [DataRow("styles.xml", true)]
    [DataRow("meta.xml", true)]
    [DataRow("settings.xml", true)]
    [DataRow("Pictures/a.png", true)]
    [DataRow("Thumbnails/thumbnail.png", true)]
    [DataRow("Object 1/content.xml", true)]
    [DataRow("Configurations2/accelerator/current.xml", true)]
    [DataRow("mimetype", false)]
    [DataRow("META-INF/manifest.xml", false)]
    [DataRow("META-INF/documentsignatures.xml", false)]
    [DataRow("META-INF/macrosignatures.xml", false)]
    [DataRow("Object 1/", false)]
    [DataRow("", false)]
    public void IsEncrypted_EveryEntryExceptMimetypeManifestAndMetaInfFiles(string path, bool expected)
    {
        Assert.AreEqual(expected, OdfEntryEncryptor.IsEncrypted(path));
    }

    [TestMethod]
    public void IsOmitted_TheThumbnailUnlessTheOptionsEncryptIt()
    {
        using var run = new Run();

        Assert.IsTrue(run.Encryptor(Options()).IsOmitted("Thumbnails/thumbnail.png"));
        Assert.IsFalse(run.Encryptor(Options(encryptThumbnail: true)).IsOmitted("Thumbnails/thumbnail.png"));
        Assert.IsFalse(run.Encryptor(Options()).IsOmitted("Pictures/a.png"));
    }

    [TestMethod]
    public void EncryptAll_RefusesAPathThatThePackageDoesNotEncrypt()
    {
        using var run = new Run();
        OdfEntryEncryptor encryptor = run.Encryptor();

        _ = Assert.ThrowsExactly<ArgumentException>(() => encryptor.Encrypt("META-INF/documentsignatures.xml", run.Blob(s_png)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => encryptor.Encrypt("mimetype", run.Blob(s_png)));
    }

    // ---- failures ----

    [TestMethod]
    [Requirement("FR-ODP-347")]
    public void EncryptAll_Aes256GcmIsNotWrittenYetAndFailsWithPS2336()
    {
        using var run = new Run();
        OdfEntryEncryptor encryptor = run.Encryptor(Options(cipher: OdfCipher.Aes256Gcm));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => encryptor.Encrypt("content.xml", run.Blob(s_png)));

        Assert.AreEqual("PS2336", exception.Code.Value);
        Assert.IsTrue(run.Sink.Diagnostics.Any(static d => d.Code.Value == "PS2336"));
    }

    [TestMethod]
    public void EncryptAll_AnEntryAboveTheEntryLimitFailsBeforeAnythingIsRead()
    {
        using var run = new Run();
        using var small = new OperationScope(ResourceLimits.Server with { MaxEntryUncompressedBytes = 1000 }, new DiagnosticsReporter(run.Sink));
        OdfEntryEncryptor encryptor = run.Encryptor(scope: small);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => encryptor.Encrypt("Pictures/a.bin", run.Blob(Noise(1001))));

        Assert.AreEqual("PS0511", exception.Code.Value);
        _ = encryptor.Encrypt("Pictures/a.bin", run.Blob(Noise(1000)));
    }

    [TestMethod]
    public void EncryptAll_AFailureInAParallelWorkerIsThrownAsItself()
    {
        using var run = new Run();
        using var small = new OperationScope(ResourceLimits.Server with { MaxEntryUncompressedBytes = 5000 }, new DiagnosticsReporter(run.Sink));
        OdfEntryEncryptor encryptor = run.Encryptor(scope: small);

        // The size that the source claims passes the check up front; the stream then yields more than the limit.
        var inputs = new List<OdfEntryInput>();
        for (int i = 0; i < 6; i++)
        {
            inputs.Add(new OdfEntryInput("Pictures/p" + i + ".bin", new UnderstatedSource(Noise(20_000))));
        }

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => encryptor.EncryptAll(inputs));
    }

    [TestMethod]
    public void EncryptAll_CancellationStopsTheWork()
    {
        using var run = new Run();
        using var cts = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(run.Sink), cancellation: cts.Token);
        OdfEntryEncryptor encryptor = run.Encryptor(scope: scope);
        cts.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => encryptor.Encrypt("content.xml", run.Blob(Text(100))));
    }

    [TestMethod]
    public void Constructor_RejectsAnEmptyPasswordAndInvalidOptions()
    {
        using var run = new Run();
        using var empty = SecretValue.FromChars([]);

        _ = Assert.ThrowsExactly<ArgumentException>(() => new OdfEntryEncryptor(empty, new OdfEncryptionOptions(), run.Blobs, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentException>(() => run.Encryptor(new OdfEncryptionOptions { Pbkdf2Iterations = 5 }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new OdfEntryEncryptor(run.Secret(), new OdfEncryptionOptions(), run.Blobs, run.Scope, compressionLevel: 10));
    }

    // ---- keys are cleared (FR-ODP-350) ----

    [TestMethod]
    [Requirement("FR-ODP-350")]
    public void Dispose_ClearsTheStartKeyAndLaterCallsFail()
    {
        using var run = new Run();
        var encryptor = new OdfEntryEncryptor(run.Secret(), Options(), run.Blobs, run.Scope);
        byte[] startKey = (byte[])typeof(OdfEntryEncryptor).GetField("_startKey", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(encryptor)!;
        CollectionAssert.AreEqual(SHA256.HashData(Encoding.UTF8.GetBytes(Password)), startKey, "the start key is the SHA-256 of the UTF-8 password");

        encryptor.Dispose();

        Assert.IsTrue(startKey.All(static b => b == 0), "the start key is cleared");
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => encryptor.Encrypt("content.xml", run.Blob(s_png)));
        encryptor.Dispose();
    }

    [TestMethod]
    [Requirement("FR-ODP-350")]
    public void Constructor_DoesNotKeepThePassword()
    {
        using var run = new Run();
        SecretValue password = run.Secret();
        OdfEntryEncryptor encryptor = run.Encryptor();
        password.Dispose();

        OdfEncryptedEntry entry = encryptor.Encrypt("content.xml", run.Blob(Text(100)));

        CollectionAssert.AreEqual(Text(100), Inflate(IndependentCompressed(entry.Data, Cipher(entry))));
    }

    [TestMethod]
    [Requirement("FR-ODP-350")]
    public void EncryptingStream_ClearsEveryBufferThatHeldPlaintextCompressedDataOrTheChain()
    {
        using var run = new Run();
        var stream = new OdfEncryptingStream(new MemoryStream(Text(40_000)), new byte[32], new byte[16], 6, "content.xml", run.Scope);
        _ = ReadAllWithoutDisposing(stream);
        Assert.IsTrue(stream.IsFinished);
        string[] names = ["_input", "_work", "_output", "_carry", "_chain", "_head"];
        byte[][] buffers = [.. names.Select(name => (byte[])typeof(OdfEncryptingStream).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(stream)!)];
        Assert.IsTrue(buffers.Take(3).All(static b => b.Any(static x => x != 0)), "the buffers held data before the dispose");

        stream.Dispose();

        for (int i = 0; i < buffers.Length; i++)
        {
            Assert.IsTrue(buffers[i].All(static b => b == 0), names[i] + " is cleared");
        }
    }

    [TestMethod]
    public void EncryptingStream_TheChecksumIsKnownOnlyAtTheEnd()
    {
        using var run = new Run();
        using var stream = new OdfEncryptingStream(new MemoryStream(Noise(40_000)), new byte[32], new byte[16], 6, "content.xml", run.Scope);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => stream.Checksum);
        _ = stream.Read(new byte[16]);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => stream.Checksum);
        _ = ReadAllWithoutDisposing(stream);

        Assert.AreEqual(32, stream.Checksum.Length);
        Assert.AreEqual(40_000L, stream.PlainLength);
    }

    private static byte[] ReadAllWithoutDisposing(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // ---- the package (FR-ODP-346: which entries, the manifest, the thumbnail) ----

    private static void SetCore(OdfPackageWriter writer)
    {
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "body", OfficeNs);
            xml.WriteStartElement("office", "presentation", OfficeNs);
            xml.WriteStartElement("draw", "page", DrawNs);
            xml.WriteAttributeString("draw", "name", DrawNs, "page1");
            xml.WriteStartElement("text", "p", TextNs);
            xml.WriteString("Confidential figures");
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Styles, static xml =>
        {
            xml.WriteStartElement("office", "styles", OfficeNs);
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Meta, static xml =>
        {
            xml.WriteStartElement("office", "meta", OfficeNs);
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Settings, static xml =>
        {
            xml.WriteStartElement("office", "settings", OfficeNs);
            xml.WriteEndElement();
        });
    }

    private static OdfPackageWriter Package(Run run, OdfEntryEncryptor? encryptor)
    {
        var writer = new OdfPackageWriter(OdfVersion.Odf13, template: false, run.Scope);
        SetCore(writer);
        writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_png));
        writer.AddFile("Thumbnails/thumbnail.png", "image/png", run.Blob(s_png));
        writer.AddDirectory("Object 1/", "application/vnd.oasis.opendocument.chart");
        writer.AddFile("Object 1/content.xml", "text/xml", run.Blob("<chart/>"u8.ToArray()));
        writer.AddFile("META-INF/documentsignatures.xml", string.Empty, run.Blob("<signatures/>"u8.ToArray()));
        writer.SetEncryption(encryptor);
        return writer;
    }

    private static byte[] Save(OdfPackageWriter writer)
    {
        using var output = new MemoryStream();
        writer.Write(output);
        return output.ToArray();
    }

    // The same package without encryption: the plaintext that the encrypted entries must decrypt to (a scope takes one package, so a run of its own).
    private static byte[] PlainPackage()
    {
        using var run = new Run();
        return Save(Package(run, encryptor: null));
    }

    private static List<CentralEntry> Central(byte[] zip)
    {
        int end = zip.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        int count = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(end + 10));
        int position = (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end + 16));
        var entries = new List<CentralEntry>();
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> header = zip.AsSpan(position);
            Assert.AreEqual(0x02014B50u, BinaryPrimitives.ReadUInt32LittleEndian(header), "central header signature");
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            entries.Add(new CentralEntry(Encoding.UTF8.GetString(header.Slice(46, nameLength)), BinaryPrimitives.ReadUInt16LittleEndian(header[10..])));
            position += 46 + nameLength + extraLength + commentLength;
        }

        return entries;
    }

    private static byte[] ReadZipEntry(byte[] zip, string name)
    {
        using var stream = new MemoryStream(zip, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        entry.CopyTo(copy);
        return copy.ToArray();
    }

    private static readonly string[] s_archiveOrder = ["mimetype", "META-INF/manifest.xml", "content.xml", "styles.xml", "meta.xml", "settings.xml", "META-INF/documentsignatures.xml", "Object 1/content.xml", "Pictures/a.png"];

    private static string[] EncryptedPaths { get; } = ["content.xml", "styles.xml", "meta.xml", "settings.xml", "Object 1/content.xml", "Pictures/a.png"];

    [TestMethod]
    public void Write_EncryptsEveryEntryExceptMimetypeManifestAndSignaturesAndLeavesTheThumbnailOut()
    {
        byte[] plainZip = PlainPackage();
        using var run = new Run();
        byte[] zip = Save(Package(run, run.Encryptor(random: RandomSource.CreateDeterministic(Seed))));

        // The order of FR-ODP-010 holds; the thumbnail is neither in the archive nor in the manifest.
        string[] names = [.. Central(zip).Select(static e => e.Name)];
        CollectionAssert.AreEqual(s_archiveOrder, names);
        CollectionAssert.AreEqual(ReadZipEntry(plainZip, "mimetype"), ReadZipEntry(zip, "mimetype"));
        CollectionAssert.AreEqual(ReadZipEntry(plainZip, "META-INF/documentsignatures.xml"), ReadZipEntry(zip, "META-INF/documentsignatures.xml"));
        string manifestText = Encoding.UTF8.GetString(ReadZipEntry(zip, "META-INF/manifest.xml"));
        Assert.IsFalse(manifestText.Contains("Thumbnails", StringComparison.Ordinal));
        Assert.IsFalse(manifestText.Contains("documentsignatures", StringComparison.Ordinal));
        Assert.AreEqual(EncryptedPaths.Length, CountOf(manifestText, "<manifest:encryption-data "));

        // Encrypted entries are stored in the ZIP (they were deflated before they were encrypted) and hold no readable text.
        var methods = Central(zip).ToDictionary(static e => e.Name, static e => e.Method);
        foreach (string path in EncryptedPaths)
        {
            Assert.AreEqual((ushort)0, methods[path], path + " is stored");
        }

        Assert.IsFalse(ReadZipEntry(zip, "content.xml").AsSpan().IndexOf("Confidential"u8) >= 0);
        Assert.IsFalse(ReadZipEntry(zip, "Pictures/a.png").AsSpan().IndexOf(s_png.AsSpan(0, 12)) >= 0);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Write_TheManifestRecordsTheEncryptionDataAndTheEntriesDecryptToTheirPlaintext()
    {
        byte[] plainZip = PlainPackage();
        using var run = new Run();
        byte[] zip = Save(Package(run, run.Encryptor(random: RandomSource.CreateDeterministic(Seed))));

        using var source = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(source, run.Scope);
        OdfManifest manifest = package.GetManifest();
        Assert.IsFalse(manifest.IsReconstructed);
        Assert.AreEqual(EncryptedContainerScheme.Odf, OdfEncryption.Classify(manifest, DocumentFormat.Odp).Scheme);
        using OdfEntryDecryptor decryptor = run.Decryptor();
        foreach (string path in EncryptedPaths)
        {
            Assert.IsTrue(manifest.TryGetEntry(path, out ManifestEntry? entry), path);
            Assert.IsNotNull(entry.Encryption, path);
            Assert.AreEqual("http://www.w3.org/2001/04/xmlenc#aes256-cbc", entry.Encryption.AlgorithmName);
            Assert.AreEqual(ChecksumUrn, entry.Encryption.ChecksumType);
            Assert.AreEqual(Iterations, entry.Encryption.IterationCount);
            Assert.IsNull(entry.Encryption.Check(path), path);

            byte[] expected = path == "Pictures/a.png" ? s_png : ReadZipEntry(plainZip, path);
            Assert.AreEqual(expected.Length, entry.Size, path + " manifest:size");
            Assert.IsTrue(package.TryGetEntry(path, out ZipPackageEntry? zipEntry));
            CollectionAssert.AreEqual(expected, ReadAll(decryptor.Open(entry, package.Zip.OpenEntry(zipEntry))), path);

            // The checksum is the one of the compressed data, as an independent decryption finds it.
            byte[] compressed = IndependentCompressed(entry.Encryption, ReadZipEntry(zip, path));
            CollectionAssert.AreEqual(SHA256.HashData(compressed.AsSpan(0, Math.Min(1024, compressed.Length))), entry.Encryption.Checksum.ToArray(), path);
        }

        Assert.IsFalse(manifest.TryGetEntry("Thumbnails/thumbnail.png", out _));
        Assert.IsFalse(manifest.TryGetEntry("META-INF/documentsignatures.xml", out _));
    }

    [TestMethod]
    public void Write_EveryEntryHasASaltAndAnIvOfItsOwn()
    {
        using var run = new Run();
        byte[] zip = Save(Package(run, run.Encryptor()));

        using var source = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(source, run.Scope);
        OdfManifest manifest = package.GetManifest();
        var salts = new HashSet<string>();
        var vectors = new HashSet<string>();
        foreach (string path in EncryptedPaths)
        {
            Assert.IsTrue(manifest.TryGetEntry(path, out ManifestEntry? entry));
            _ = salts.Add(Convert.ToBase64String(entry.Encryption!.Salt.AsSpan()));
            _ = vectors.Add(Convert.ToBase64String(entry.Encryption.InitialisationVector.AsSpan()));
        }

        Assert.AreEqual(EncryptedPaths.Length, salts.Count);
        Assert.AreEqual(EncryptedPaths.Length, vectors.Count);
    }

    [TestMethod]
    [Requirement("FR-ODP-350")]
    public void Write_WithTheDeterministicSourceTheArchiveIsByteIdenticalAcrossRunsAndThreadCounts()
    {
        byte[] Build(int? degree)
        {
            using var run = new Run();
            return Save(Package(run, run.Encryptor(random: RandomSource.CreateDeterministic(Seed), degree: degree)));
        }

        byte[] first = Build(1);

        CollectionAssert.AreEqual(first, Build(1));
        CollectionAssert.AreEqual(first, Build(null));
    }

    [TestMethod]
    public void Write_WithTheSystemSourceTwoSavesDiffer()
    {
        static byte[] Build()
        {
            using var run = new Run();
            return Save(Package(run, run.Encryptor()));
        }

        CollectionAssert.AreNotEqual(Build(), Build());
    }

    [TestMethod]
    public void Write_TheThumbnailIsEncryptedWhenTheOptionsSaySo()
    {
        using var run = new Run();
        byte[] zip = Save(Package(run, run.Encryptor(Options(encryptThumbnail: true))));

        using var source = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(source, run.Scope);
        OdfManifest manifest = package.GetManifest();
        Assert.IsTrue(manifest.TryGetEntry("Thumbnails/thumbnail.png", out ManifestEntry? entry));
        Assert.IsNotNull(entry.Encryption);
        Assert.AreEqual(s_png.Length, entry.Size);
        Assert.IsTrue(package.TryGetEntry("Thumbnails/thumbnail.png", out ZipPackageEntry? zipEntry));
        CollectionAssert.AreEqual(s_png, ReadAll(run.Decryptor().Open(entry, package.Zip.OpenEntry(zipEntry))));
    }

    [TestMethod]
    public void Write_AFileThatCameEncryptedIsNotEncryptedAgain()
    {
        using var run = new Run();
        OdfEntryEncryptor encryptor = run.Encryptor(random: RandomSource.CreateDeterministic(Seed));
        OdfEncryptedEntry ready = encryptor.Encrypt("Pictures/ready.png", run.Blob(s_png));
        var writer = new OdfPackageWriter(OdfVersion.Odf13, template: false, run.Scope);
        SetCore(writer);
        writer.AddFile("Pictures/ready.png", "image/png", ready.Ciphertext, ready.Data, ready.Size);
        writer.SetEncryption(encryptor);

        byte[] zip = Save(writer);

        CollectionAssert.AreEqual(Cipher(ready), ReadZipEntry(zip, "Pictures/ready.png"));
        using var source = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(source, run.Scope);
        Assert.IsTrue(package.GetManifest().TryGetEntry("Pictures/ready.png", out ManifestEntry? entry));
        AssertSameData(ready.Data, entry.Encryption!);
        Assert.AreEqual(s_png.Length, entry.Size);
    }

    [TestMethod]
    public void Write_AnEncryptedSaveNeedsNoSeekableOutput()
    {
        using var run = new Run();
        OdfPackageWriter writer = Package(run, run.Encryptor(random: RandomSource.CreateDeterministic(Seed)));
        using var inner = new MemoryStream();

        writer.Write(new ForwardOnlyStream(inner));

        using var again = new Run();
        CollectionAssert.AreEqual(Save(Package(again, again.Encryptor(random: RandomSource.CreateDeterministic(Seed)))), inner.ToArray());
    }

    [TestMethod]
    public void GetManifestEntries_LeavesOutTheThumbnailOfAnEncryptingSave()
    {
        using var run = new Run();

        Assert.IsTrue(Package(run, encryptor: null).GetManifestEntries().Any(static e => e.FullPath == "Thumbnails/thumbnail.png"));
        Assert.IsFalse(Package(run, run.Encryptor()).GetManifestEntries().Any(static e => e.FullPath == "Thumbnails/thumbnail.png"));
        Assert.IsTrue(Package(run, run.Encryptor(Options(encryptThumbnail: true))).GetManifestEntries().Any(static e => e.FullPath == "Thumbnails/thumbnail.png"));
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    // A source whose Length understates what its stream yields: only the stream is bounded by the limit while it is read.
    private sealed class UnderstatedSource(byte[] content) : IBlobSource
    {
        public long Length => 100;

        public Stream OpenRead()
        {
            return new MemoryStream(content, writable: false);
        }
    }

    // A stream that cannot seek, to prove that the archive is written forward only.
    private sealed class ForwardOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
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
            inner.Write(buffer, offset, count);
        }
    }
}
