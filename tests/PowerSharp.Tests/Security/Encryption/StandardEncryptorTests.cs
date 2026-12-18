// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests of <see cref="StandardEncryptor"/> and of the standard path of <see cref="EncryptedContainerWriter"/> (T32.01.08, FR-SEC-054, FR-SEC-055, FR-SEC-057,
/// SR-SEC-004). The interop job that opens the output in PowerPoint is not part of this task: no PowerPoint is available to the unit tests, so the comparison
/// with a file that Office wrote is still owed.
/// </summary>
/// <remarks>
/// The expected <c>EncryptionInfo</c> and <c>EncryptedPackage</c> bytes come from an independent Python implementation of [MS-OFFCRYPTO] 2.3.4.4 to 2.3.4.9
/// (<c>ref4.py</c>: hashlib and the <c>cryptography</c> package, no code of the library) that draws its random values from the same SplitMix64 stream as the
/// deterministic source, in the documented order: the salt and the verifier. The tests compare the SHA-256 of both streams with the reference, and the whole
/// <c>EncryptionInfo</c> of the first case as hexadecimal text. The plaintext of every case is <c>byte i = (i mod 251) * 37 + 11 mod 251</c>.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-054")]
[Requirement("FR-SEC-055")]
[Requirement("FR-SEC-057")]
[Requirement("SR-SEC-004")]
public sealed class StandardEncryptorTests
{
    private const string Password = "Password1!";

    // ref4.py, case 1 (seed 1, "Password1!"): version 4.2, flags 0x24, header size 0x8C, the header with the provider name, and the verifier.
    private const string ExpectedInfoCase1 =
        "04000200240000008c00000024000000000000000e66000004800000800000001800000000000000000000004d006900630072006f0073006f0066007400200045006e00680061" +
        "006e006300650064002000520053004100200061006e00640020004100450053002000430072007900700074006f0067007200610070006800690063002000500072006f007600" +
        "6900640065007200000010000000c15c0289ec2d0a9167ec8e65a18debbe2d7bac5a08e01b25eb0706e99ce9a43d14000000a3096ef7118dc91f6af252ea5c3eb164df6487f9bfa2" +
        "7240a0b6df4168198fb3";

    private static readonly string[] s_ps3201 = ["PS3201"];

    private static readonly string[] s_rootNames = ["\u0006DataSpaces", "EncryptionInfo", "EncryptedPackage"];

    private static readonly DocumentFormat[] s_packageFormats =
        [DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm, DocumentFormat.Potx, DocumentFormat.Potm];

    private sealed record Case(ulong Seed, string Password, int Size, string InfoHash, int PackageLength, string PackageHash)
    {
        public override string ToString()
        {
            return FormattableString.Invariant($"seed {Seed} size {Size}");
        }
    }

    // ref4.py: seed, password, plaintext size, then the SHA-256 of EncryptionInfo (224 bytes) and the length and SHA-256 of EncryptedPackage.
    private static readonly Case[] s_cases =
    [
        new(1, Password, 10000, "085518675e2c9c8ea80237f695962cc4b4046f0112d42899d7ad22aecb35332f", 10008, "8aeb5783ad9989ae4245056fb507e30ce490ee2b80f0ebe86c4997f3d840f763"),
        new(2, "p\u00e4ssw\u00f6rd \u20ac", 4096, "f9f3e3799bf846b7c236ebb70a3fbf91ca68875da19e87f410ab92afcb7fdb4a", 4104, "89e10bc5d77f7f04e7c5048d41be4126ea978ad4806831fd7a62af8081a64b4e"),
        new(3, "k\U0001d11e", 4097, "02b6361a6b0b2f2bc5a77b59e19f38262279a1935cd8f8f9ad47e29120e55f2f", 4120, "2c6121472ac89e8c3d89f97b75f4a00d5589937202311f55cecf19a673234082"),
        new(4, Password, 0, "f42e89c4b2d2c1f2b2b53ffe4c96be1096440481ebc543e682b1b01ca67b17f8", 8, "af5570f5a1810b7af78caf4bc70a660f0df51e42baf91d4de5b2328de0e83dfc"),
        new(5, Password, 1, "3ad6df4345720227fb62019a08564289cf0b14ed745f9883d2adb7aa9056b60e", 24, "61e1144264b4254134e6a9812abe756290a65d77bf7efd56506418657ba69b8f"),
        new(6, Password, 15, "478d06147a4f1bd2b088873747cc6cfd47dfc5be83000c18e0c1d4b5f43abba5", 24, "f130b92fe0caa6a2609dd4eea77acade8724553d5bba0fbb6d2813530da67f4b"),
        new(7, Password, 16, "38adb587eb16180c4fa14f868b716d838a130a07724a2851e9e42ef86a3fc81f", 24, "58d62fa9a6e794cb12d5ba00bdd6029ef08d56c0d05119464882928e60e0ca0f"),
        new(8, Password, 8192, "6d023224f0a22681c836b2cfd6e544f739c1989c4f1f4cf1d3ad542dc2861f2b", 8200, "f5fbbf5de389ad73ee3f7f24938eeb57cc503be19018d38ed97ec253d615e006"),
    ];

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(PowerSharp.Primitives.Limits.ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore();
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public IBlobSource Plaintext(int size)
        {
            return Blobs.Get(Blobs.Add(Plain(size)));
        }

        public void Dispose()
        {
            Scope.Dispose();
            Blobs.Dispose();
        }
    }

    // ------------------------------------------------------------------ helpers

    private static byte[] Plain(int size)
    {
        byte[] plain = new byte[size];
        for (int i = 0; i < size; i++)
        {
            plain[i] = (byte)((((i % 251) * 37) + 11) % 251);
        }

        return plain;
    }

    private static byte[] Encrypt(Run run, Case c, ulong? seed = null)
    {
        using var output = new MemoryStream();
        EncryptedContainerWriter.WriteStandard(run.Plaintext(c.Size), c.Password, output, run.Scope, RandomSource.CreateDeterministic(seed ?? c.Seed));
        return output.ToArray();
    }

    private static byte[] ReadStream(CfbStorage storage, params string[] path)
    {
        CfbStorage current = storage;
        for (int i = 0; i < path.Length - 1; i++)
        {
            current = current.GetStorage(path[i]) ?? throw new AssertFailedException("The storage " + path[i] + " is missing.");
        }

        CfbStreamEntry entry = current.GetStream(path[^1]) ?? throw new AssertFailedException("The stream " + path[^1] + " is missing.");
        using Stream stream = entry.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Sha256Hex(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    // Decrypts a written container with the reader side of T32.01.02 and T32.01.03: the descriptor, the key of the password and the package reader.
    private static byte[]? Decrypt(Run run, byte[] container, string password)
    {
        using var input = new MemoryStream(container, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        byte[] info = ReadStream(file.Root, EncryptedContainerWriter.EncryptionInfoStreamName);
        StandardEncryptionInfo standard = EncryptionInfoReader.Read(info, run.Scope).Standard ?? throw new AssertFailedException("The EncryptionInfo is not standard.");
        byte[]? key = StandardKeyDerivation.TryUnlock(standard, password, run.Scope);
        if (key is null)
        {
            return null;
        }

        try
        {
            using Stream package = file.Root.GetStream(EncryptedContainerWriter.EncryptedPackageStreamName)!.OpenRead();
            BlobId id = EncryptedPackageReader.DecryptStandard(package, standard, key, run.Blobs, run.Scope);
            using Stream plain = run.Blobs.Get(id).OpenRead();
            using var copy = new MemoryStream();
            plain.CopyTo(copy);
            return copy.ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static Presentation PresentationWithPassword(EncryptionSettings settings)
    {
        var presentation = new Presentation();
        using var secret = SecretValue.FromChars(Password);
        presentation.Security.SetPassword(secret, settings);
        return presentation;
    }

    // ------------------------------------------------------------------ the reference vectors (FR-SEC-054, SR-SEC-004)

    [TestMethod]
    public void WriteStandard_EveryCase_WritesTheStreamsOfTheReference()
    {
        foreach (Case c in s_cases)
        {
            using var run = new Run();
            byte[] container = Encrypt(run, c);

            using var input = new MemoryStream(container, writable: false);
            using var file = CompoundFile.Open(input, run.Scope);
            byte[] info = ReadStream(file.Root, "EncryptionInfo");
            byte[] package = ReadStream(file.Root, "EncryptedPackage");
            Assert.AreEqual(224, info.Length, c.ToString());
            Assert.AreEqual(c.InfoHash, Sha256Hex(info), c.ToString());
            Assert.AreEqual(c.PackageLength, package.Length, c.ToString());
            Assert.AreEqual(c.PackageHash, Sha256Hex(package), c.ToString());
        }
    }

    [TestMethod]
    public void WriteEncryptionInfo_FirstCase_IsTheLayoutOfTheSpecification()
    {
        using var run = new Run();
        using var encryptor = StandardEncryptor.Create(Password, RandomSource.CreateDeterministic(1), run.Scope);

        byte[] info = encryptor.WriteEncryptionInfo();

        Assert.AreEqual(ExpectedInfoCase1, Convert.ToHexStringLower(info));
    }

    [TestMethod]
    public void WriteEncryptionInfo_ReadBack_HasAes128Sha1AndTheAesProvider()
    {
        using var run = new Run();
        byte[] container = Encrypt(run, s_cases[0]);
        using var input = new MemoryStream(container, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        byte[] bytes = ReadStream(file.Root, "EncryptionInfo");

        EncryptionInfoReadResult result = EncryptionInfoReader.Read(bytes, run.Scope);

        StandardEncryptionInfo info = result.Standard!;
        Assert.AreEqual(EncryptedContainerScheme.Standard, result.Container.Scheme);
        Assert.AreEqual((ushort)4, info.Version.Major);
        Assert.AreEqual((ushort)2, info.Version.Minor);
        Assert.AreEqual(0x24u, info.Version.Flags, "fCryptoAPI | fAES");
        Assert.AreEqual(0x24u, info.HeaderFlags);
        Assert.AreEqual(0x660Eu, info.AlgorithmId);
        Assert.AreEqual(0x8004u, info.HashAlgorithmId);
        Assert.AreEqual(EncryptionCipherAlgorithm.Aes, info.Cipher);
        Assert.AreEqual(EncryptionHashAlgorithm.Sha1, info.Hash);
        Assert.AreEqual(128, info.KeySize);
        Assert.AreEqual(0x18u, info.ProviderType);
        Assert.AreEqual("Microsoft Enhanced RSA and AES Cryptographic Provider", info.CspName);
        Assert.AreEqual(16, info.Salt.Length);
        Assert.AreEqual(16, info.EncryptedVerifier.Length);
        Assert.AreEqual(20, info.VerifierHashSize);
        Assert.AreEqual(32, info.EncryptedVerifierHash.Length);

        // The CSPName ends in a UTF-16 null terminator, which the header size includes (SR-SEC-004), and Reserved1 and Reserved2 are 0.
        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        Assert.AreEqual(32u + ((uint)info.CspName.Length + 1) * 2, headerSize);
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12 + 4)), "SizeExtra");
        Assert.AreEqual(0ul, BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(12 + 24)), "Reserved1 and Reserved2");
        Assert.AreEqual(0, bytes[12 + (int)headerSize - 1]);
        Assert.AreEqual(0, bytes[12 + (int)headerSize - 2]);
    }

    [TestMethod]
    public void WriteStandard_Container_HasTheDataSpacesStorageAndTheTwoStreams()
    {
        using var run = new Run();
        byte[] container = Encrypt(run, s_cases[1]);

        using var input = new MemoryStream(container, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        CollectionAssert.AreEquivalent(
            s_rootNames,
            file.Root.Entries.Select(static e => e.Name).ToArray());
        CfbStorage dataSpaces = file.Root.GetStorage("\u0006DataSpaces")!;
        CollectionAssert.AreEqual(DataSpacesWriter.BuildVersion(), ReadStream(dataSpaces, "Version"));
        CollectionAssert.AreEqual(DataSpacesWriter.BuildDataSpaceMap(), ReadStream(dataSpaces, "DataSpaceMap"));
        CollectionAssert.AreEqual(DataSpacesWriter.BuildPrimary(), ReadStream(dataSpaces, "TransformInfo", "StrongEncryptionTransform", "\u0006Primary"));
    }

    // ------------------------------------------------------------------ round trip through the reader

    [TestMethod]
    public void WriteStandard_EveryCase_RoundTripsThroughTheReader()
    {
        foreach (Case c in s_cases)
        {
            using var writing = new Run();
            byte[] container = Encrypt(writing, c);
            using var reading = new Run();

            byte[]? plain = Decrypt(reading, container, c.Password);

            Assert.IsNotNull(plain, c.ToString());
            CollectionAssert.AreEqual(Plain(c.Size), plain, c.ToString());
            CollectionAssert.AreEqual(Array.Empty<string>(), reading.Codes, c.ToString());
        }
    }

    [TestMethod]
    public void WriteStandard_WrongPassword_IsRejectedByTheVerifier()
    {
        using var writing = new Run();
        byte[] container = Encrypt(writing, s_cases[1]);
        using var reading = new Run();

        Assert.IsNull(Decrypt(reading, container, "password1!"));
        Assert.IsNull(Decrypt(reading, container, Password));
    }

    [TestMethod]
    public void Write_Standard_IsDetectedAndCheckedAsAStandardPackage()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword(new EncryptionSettings { Kind = EncryptionKind.Standard });
        using var output = new MemoryStream();
        EncryptedContainerWriter.Write(run.Plaintext(3000), DocumentFormat.Pptx, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(9));
        output.Position = 0;

        using var reading = new Run();
        EncryptedContainerInfo container = EncryptedContainerDetector.Detect(output, reading.Scope);
        output.Position = 0;
        bool accepted = SecurityInspector.CheckPassword(output, reading.Scope, null, Password);
        output.Position = 0;
        bool rejected = SecurityInspector.CheckPassword(output, reading.Scope, null, "wrong");

        Assert.AreEqual(EncryptedContainerScheme.Standard, container.Scheme);
        Assert.IsTrue(accepted);
        Assert.IsFalse(rejected);
        CollectionAssert.AreEqual(Plain(3000), Decrypt(reading, output.ToArray(), Password));
    }

    // ------------------------------------------------------------------ PS3201 and the settings (FR-SEC-054)

    [TestMethod]
    public void Write_Standard_ReportsPS3201OnceAtSave()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword(new EncryptionSettings { Kind = EncryptionKind.Standard });

        EncryptedContainerWriter.Write(run.Plaintext(100), DocumentFormat.Pptx, presentation.Security, new MemoryStream(), run.Scope, RandomSource.CreateDeterministic(3));

        CollectionAssert.AreEqual(s_ps3201, run.Codes);
        Diagnostic diagnostic = run.Sink.Diagnostics.Single();
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.AreEqual("EncryptionInfo", diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void Write_Agile_DoesNotReportPS3201()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword(new EncryptionSettings { SpinCount = 10_000 });

        EncryptedContainerWriter.Write(run.Plaintext(100), DocumentFormat.Pptx, presentation.Security, new MemoryStream(), run.Scope, RandomSource.CreateDeterministic(3));

        CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes);
    }

    [TestMethod]
    public void Write_Standard_IgnoresTheAgileValuesOfTheSettings()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword(
            new EncryptionSettings { Kind = EncryptionKind.Standard, KeyBits = 256, SpinCount = 20_000, Hash = HashAlgorithmName.SHA512 });
        using var output = new MemoryStream();

        EncryptedContainerWriter.Write(run.Plaintext(10000), DocumentFormat.Pptx, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(1));

        // The same seed, password and package as case 1 of the reference: AES-128, SHA-1 and 50,000 iterations whatever the other values say.
        using var input = new MemoryStream(output.ToArray(), writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        Assert.AreEqual(s_cases[0].InfoHash, Sha256Hex(ReadStream(file.Root, "EncryptionInfo")));
        Assert.AreEqual(s_cases[0].PackageHash, Sha256Hex(ReadStream(file.Root, "EncryptedPackage")));
    }

    [TestMethod]
    public void Write_Standard_EveryPackageFormat_EncryptsTheSameWay()
    {
        byte[]? first = null;
        foreach (DocumentFormat format in s_packageFormats)
        {
            using var run = new Run();
            using Presentation presentation = PresentationWithPassword(new EncryptionSettings { Kind = EncryptionKind.Standard });
            using var output = new MemoryStream();

            EncryptedContainerWriter.Write(run.Plaintext(5000), format, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(42));

            byte[] bytes = output.ToArray();
            first ??= bytes;
            CollectionAssert.AreEqual(first, bytes, format.ToString());
            using var reading = new Run();
            CollectionAssert.AreEqual(Plain(5000), Decrypt(reading, bytes, Password), format.ToString());
        }
    }

    // ------------------------------------------------------------------ determinism (FR-SEC-057)

    [TestMethod]
    public void WriteStandard_SameSeed_GivesByteIdenticalContainers()
    {
        using var first = new Run();
        using var second = new Run();

        byte[] a = Encrypt(first, s_cases[2]);
        byte[] b = Encrypt(second, s_cases[2]);

        CollectionAssert.AreEqual(a, b);
    }

    [TestMethod]
    public void WriteStandard_OtherSeed_GivesOtherSaltAndKey()
    {
        using var run = new Run();

        byte[] a = Encrypt(run, s_cases[2], seed: 100);
        byte[] b = Encrypt(run, s_cases[2], seed: 101);

        CollectionAssert.AreNotEqual(a, b);
        using var reading = new Run();
        CollectionAssert.AreEqual(Plain(s_cases[2].Size), Decrypt(reading, b, s_cases[2].Password));
    }

    // ------------------------------------------------------------------ streaming (FR-SEC-055)

    [TestMethod]
    public void PackageSource_ReadWithSeeksAndSmallReads_GivesTheSameBytesAsOneRead()
    {
        using var run = new Run();
        Case c = s_cases[2];
        using var encryptor = StandardEncryptor.Create(c.Password, RandomSource.CreateDeterministic(c.Seed), run.Scope);
        IBlobSource source = encryptor.CreatePackageSource(run.Plaintext(c.Size), run.Scope);

        byte[] whole;
        using (Stream stream = source.OpenRead())
        using (var copy = new MemoryStream())
        {
            stream.CopyTo(copy);
            whole = copy.ToArray();
        }

        Assert.AreEqual(source.Length, whole.Length);
        Assert.AreEqual(c.PackageHash, Sha256Hex(whole));
        using Stream seeking = source.OpenRead();
        foreach (long position in new long[] { 4104, 0, 4103, 4112, 7, 8, 100 })
        {
            seeking.Position = position;
            byte[] piece = new byte[Math.Min(13, whole.Length - (int)position)];
            seeking.ReadExactly(piece);
            CollectionAssert.AreEqual(whole.AsSpan((int)position, piece.Length).ToArray(), piece, position.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void WriteStandard_LargePackage_NeverHoldsACopyOfThePackage()
    {
        using var run = new Run();
        const int Size = 32 * 1024 * 1024;
        var plaintext = new PatternSource(Size);

        // A first run warms up the code paths; the second is measured.
        EncryptedContainerWriter.WriteStandard(new PatternSource(10_000), Password, Stream.Null, run.Scope, RandomSource.CreateDeterministic(1));
        long before = GC.GetAllocatedBytesForCurrentThread();
        EncryptedContainerWriter.WriteStandard(plaintext, Password, Stream.Null, run.Scope, RandomSource.CreateDeterministic(1));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // The platform's one-shot cipher calls allocate a little per chunk (garbage, not held); a copy of the package would be at least its size.
        Assert.IsLessThan(Size / 4L, allocated, FormattableString.Invariant($"{allocated} bytes were allocated to encrypt {Size} bytes."));
        Assert.AreEqual(1, plaintext.Opened, "Standard encryption has no integrity value, so the package is read once.");
    }

    [TestMethod]
    public void WriteStandard_PackageShorterThanItsLength_FailsWithPS0553()
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => EncryptedContainerWriter.WriteStandard(new PatternSource(10_000, actual: 9_000), Password, Stream.Null, run.Scope, RandomSource.CreateDeterministic(1)));

        Assert.AreEqual("PS0553", exception.Code.Value);
    }

    [TestMethod]
    public void WriteStandard_PackageLongerThanItsLength_FailsWithPS0553()
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => EncryptedContainerWriter.WriteStandard(new PatternSource(8192, actual: 8193), Password, Stream.Null, run.Scope, RandomSource.CreateDeterministic(1)));

        Assert.AreEqual("PS0553", exception.Code.Value);
    }

    // ------------------------------------------------------------------ lifetime and cancellation

    [TestMethod]
    public void Dispose_ClearsTheKey_AndThePackageSourceCannotBeReadAfterwards()
    {
        using var run = new Run();
        var encryptor = StandardEncryptor.Create(Password, RandomSource.CreateDeterministic(1), run.Scope);
        IBlobSource source = encryptor.CreatePackageSource(run.Plaintext(100), run.Scope);

        encryptor.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => source.OpenRead());
        Assert.ThrowsExactly<ObjectDisposedException>(() => encryptor.WriteEncryptionInfo());
        Assert.ThrowsExactly<ObjectDisposedException>(() => encryptor.CreatePackageSource(run.Plaintext(1), run.Scope));
    }

    [TestMethod]
    public void Create_CancelledOperation_StopsWhileTheHashIsIterated()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var scope = new OperationScope(PowerSharp.Primitives.Limits.ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: cancellation.Token);

        Assert.ThrowsExactly<OperationCanceledException>(() => StandardEncryptor.Create(Password, RandomSource.CreateDeterministic(1), scope));
    }

    /// <summary>A plaintext package that is not in memory: the pattern of the tests, produced on demand; it may yield fewer or more bytes than its length.</summary>
    private sealed class PatternSource : IBlobSource
    {
        private readonly long _actual;

        public PatternSource(long length, long? actual = null)
        {
            Length = length;
            _actual = actual ?? length;
        }

        public long Length { get; }

        public int Opened { get; private set; }

        public Stream OpenRead()
        {
            Opened++;
            return new PatternStream(_actual);
        }
    }

    private sealed class PatternStream : Stream
    {
        private readonly long _length;
        private long _position;

        public PatternStream(long length)
        {
            _length = length;
        }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set => _position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = (int)Math.Max(0, Math.Min(count, _length - _position));
            for (int i = 0; i < n; i++)
            {
                buffer[offset + i] = (byte)(((((_position + i) % 251) * 37) + 11) % 251);
            }

            _position += n;
            return n;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            _position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                _ => _length + offset,
            };
            return _position;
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
    }
}
