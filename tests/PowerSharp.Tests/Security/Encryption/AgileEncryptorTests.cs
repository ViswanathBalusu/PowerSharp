// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests of <see cref="AgileEncryptor"/>, <see cref="DataSpacesWriter"/> and <see cref="EncryptedContainerWriter"/> (T32.01.07, FR-SEC-050 to FR-SEC-053,
/// FR-SEC-055 to FR-SEC-058, SR-SEC-001, SR-SEC-002, SR-SEC-005).
/// </summary>
/// <remarks>
/// <para>
/// The expected <c>EncryptionInfo</c> and <c>EncryptedPackage</c> bytes come from an independent Python implementation of [MS-OFFCRYPTO] 2.3.4.10 to 2.3.4.15
/// (<c>ref3.py</c>: hashlib, hmac and the <c>cryptography</c> package, no code of the library) that draws its random values from the same SplitMix64 stream as
/// the deterministic source, in the documented order: the <c>keyData</c> salt, the encryptor salt, the verifier input, the package key and the HMAC key. The
/// tests compare the SHA-256 of both streams with the reference, and the whole XML text for the default parameters. The plaintext of every case is
/// <c>byte i = (i mod 251) * 37 + 11 mod 251</c>.
/// </para>
/// <para>
/// The data-space streams are compared byte for byte with bytes built from the structure definitions of [MS-OFFCRYPTO] 2.1.2 to 2.1.9 and 2.3.4.1 to 2.3.4.3 (the
/// <c>Version</c> stream also equals the example of [MS-OFFCRYPTO] 3.1). No file written by PowerPoint is in the repository, so the comparison with a PowerPoint
/// fixture that the task names is still owed; the <c>\006Primary</c> block size of 0 follows Office's output as remembered, not a fixture.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-050")]
[Requirement("FR-SEC-051")]
[Requirement("FR-SEC-052")]
[Requirement("FR-SEC-053")]
[Requirement("FR-SEC-055")]
[Requirement("FR-SEC-056")]
[Requirement("FR-SEC-057")]
[Requirement("FR-SEC-058")]
[Requirement("SR-SEC-001")]
[Requirement("SR-SEC-002")]
[Requirement("SR-SEC-005")]
public sealed class AgileEncryptorTests
{
    private const string Password = "Password1!";

    // [MS-OFFCRYPTO] 2.1.5 and the example of 3.1: "Microsoft.Container.DataSpaces" as UNICODE-LP-P4, then versions 1.0, 1.0, 1.0.
    private const string ExpectedVersion =
        "3C0000004D006900630072006F0073006F00660074002E0043006F006E007400" +
        "610069006E00650072002E004400610074006100530070006100630065007300" +
        "010000000100000001000000";

    // [MS-OFFCRYPTO] 2.1.6 and 2.3.4.1: header length 8, one entry of 0x68 bytes, one stream component "EncryptedPackage", data space "StrongEncryptionDataSpace" (padded).
    private const string ExpectedDataSpaceMap =
        "08000000010000006800000001000000000000002000000045006E0063007200" +
        "790070007400650064005000610063006B006100670065003200000053007400" +
        "72006F006E00670045006E006300720079007000740069006F006E0044006100" +
        "74006100530070006100630065000000";

    // [MS-OFFCRYPTO] 2.1.7 and 2.3.4.2: header length 8, one transform reference "StrongEncryptionTransform" (padded).
    private const string ExpectedStrongEncryptionDataSpace =
        "0800000001000000320000005300740072006F006E00670045006E0063007200" +
        "79007000740069006F006E005400720061006E00730066006F0072006D000000";

    // [MS-OFFCRYPTO] 2.1.8, 2.1.9 and 2.3.4.3: transform length 0x58, type 1, the transform ID, the name (padded), versions 1.0, then the empty
    // EncryptionTransformInfo: null name, block size 0, cipher mode 0, reserved 4.
    private const string ExpectedPrimary =
        "58000000010000004C0000007B00460046003900410033004600300033002D00" +
        "35003600450046002D0034003600310033002D0042004400440035002D003500" +
        "410034003100430031004400300037003200340036007D004E0000004D006900" +
        "630072006F0073006F00660074002E0043006F006E007400610069006E006500" +
        "72002E0045006E006300720079007000740069006F006E005400720061006E00" +
        "730066006F0072006D0000000100000001000000010000000000000000000000" +
        "0000000004000000";

    // The descriptor of case 1 (seed 1, SHA-512, AES-256-CBC, spin count 100,000) as the Python reference wrote it.
    private const string ExpectedDefaultXml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n" +
        "<encryption xmlns=\"http://schemas.microsoft.com/office/2006/encryption\" xmlns:p=\"http://schemas.microsoft.com/office/2006/keyEncryptor/password\" " +
        "xmlns:c=\"http://schemas.microsoft.com/office/2006/keyEncryptor/certificate\">" +
        "<keyData saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" " +
        "saltValue=\"wVwCiewtCpFn7I5loY3rvg==\"/>" +
        "<dataIntegrity encryptedHmacKey=\"iRVF0wZJ6QSXGLN4P0OMTXIETRhl4IAu3a5F1qgRjzG0SWuR8CGJqJooSRi8hqZZwejGEcGcnSgGl0ZiYkxzEg==\" " +
        "encryptedHmacValue=\"YoEURiTtt0kQfdgGWhOPA6CnTgApPJDRNVCPcDRsG3lEsqDiZ9/GKQLSjKSqETLhF4H9OmPUYffrtwVcm79e7w==\"/>" +
        "<keyEncryptors><keyEncryptor uri=\"http://schemas.microsoft.com/office/2006/keyEncryptor/password\">" +
        "<p:encryptedKey spinCount=\"100000\" saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" " +
        "hashAlgorithm=\"SHA512\" saltValue=\"XlUy++6ik/gLyULukIbBcQ==\" encryptedVerifierHashInput=\"iA8w+g3VjRMFG5FpHEt4qQ==\" " +
        "encryptedVerifierHashValue=\"XTH+ozM+3HtsK6cequDErDSArVoovzRePB/OvLDDaTLQ4CwvJxhZsuzvEuIv5tmnYkRYT21SxEH/SyJpmhYDhQ==\" " +
        "encryptedKeyValue=\"N0OT2xgpjYLVt5OeC4R9tERnNA15ilWInC8wU2DpfdE=\"/></keyEncryptor></keyEncryptors></encryption>";

    private static readonly DocumentFormat[] s_packageFormats =
        [DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm, DocumentFormat.Potx, DocumentFormat.Potm];

    private static readonly string[] s_rootNames = ["\u0006DataSpaces", "EncryptionInfo", "EncryptedPackage"];

    private static readonly string[] s_dataSpacesNames = ["Version", "DataSpaceMap", "DataSpaceInfo", "TransformInfo"];

    private sealed record Case(
        ulong Seed,
        string Password,
        EncryptionCipherAlgorithm Cipher,
        EncryptionCipherChaining Chaining,
        EncryptionHashAlgorithm Hash,
        int KeyBits,
        int SpinCount,
        int Size,
        int InfoLength,
        string InfoHash,
        int PackageLength,
        string PackageHash)
    {
        public AgileEncryptionParameters Parameters => new(Cipher, Chaining, Hash, KeyBits, SpinCount);

        public override string ToString()
        {
            return FormattableString.Invariant($"seed {Seed} {Cipher} {KeyBits} {Chaining} {Hash} size {Size}");
        }
    }

    // ref3.py: seed, password, algorithms, spin count, plaintext size, then the length and SHA-256 of EncryptionInfo and of EncryptedPackage.
    private static readonly Case[] s_cases =
    [
        new(1, Password, EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, 256, 100_000, 10000,
            1289, "32435f22777b3b7e72dc5570a9396f33a89106ef8eca13882ddd1525384e30b8", 10008, "6af15ba093c2a3d11ca8ebf70ff2198cf8af22e696fde35ca64b3d8a6807f179"),
        new(2, "p\u00e4ssw\u00f6rd \u20ac", EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1, 128, 10_000, 4096,
            1132, "7df5877a9b5fd9f0497b7f46bb82a10ac53c15cc365c45a440ff932674de5763", 4104, "4c18961e5be39ce969e103a9b27fc814edd2048614b93fe8df2130515c2b347a"),
        new(3, Password, EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cfb, EncryptionHashAlgorithm.Sha256, 192, 10_000, 4097,
            1156, "0988cac5400eadddd3717a6adda76c82854a659fd26dd171691d06c16eb663eb", 4120, "9d79820b1ff004b1bb2371776155841ecf39d2e7db7975747b9d1b73de20d76b"),
        new(4, Password, EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha384, 256, 10_000, 0,
            1216, "56ed329a966d8be5717fb04e94f95bb462797f555d9ec26de8fd44408cbb337d", 8, "af5570f5a1810b7af78caf4bc70a660f0df51e42baf91d4de5b2328de0e83dfc"),
        new(5, Password, EncryptionCipherAlgorithm.TripleDes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1, 192, 10_000, 5000,
            1104, "f72d1b60060778ca8fed69fca478c80c737c66bb57ee78e78735612745a6d2a1", 5008, "bf804cebe3bd9a27739d0dde21850388a24286c8af4f09d42dd12db6ce351c2b"),
        new(6, Password, EncryptionCipherAlgorithm.TripleDes112, EncryptionCipherChaining.Cfb, EncryptionHashAlgorithm.Sha512, 128, 10_000, 21,
            1276, "5b810e99f03a511c51013280e7e137b914201b770764b8cf108a39d9f13dabc5", 32, "ee06baf5022738bb41a530508476acc2d2311a9f7d60720a7681d947a4a02d46"),
        new(7, Password, EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cfb, EncryptionHashAlgorithm.Sha256, 256, 10_000, 8193,
            1156, "9638bfa6fe8d9ce04d10a47fb297083c4ca6ef0ba3f01d743174d349da26299f", 8216, "f9e97ea7f910d42f845b2cf1d21929c46802f6fb13026e1e19515698014cbb1c"),
    ];

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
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
        EncryptedContainerWriter.WriteAgile(
            run.Plaintext(c.Size), c.Parameters, c.Password, output, run.Scope, RandomSource.CreateDeterministic(seed ?? c.Seed));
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

    // Decrypts a written container with the reader side of T32.01.02 to T32.01.05: the verifier, the integrity check and the package reader.
    private static byte[]? Decrypt(Run run, byte[] container, string password)
    {
        using var input = new MemoryStream(container, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        byte[] info = ReadStream(file.Root, EncryptedContainerWriter.EncryptionInfoStreamName);
        AgileEncryptionInfo agile = EncryptionInfoReader.Read(info, run.Scope).Agile ?? throw new AssertFailedException("The EncryptionInfo is not agile.");
        using var verifier = new AgilePasswordVerifier(agile, run.Scope);
        using var secret = SecretValue.FromChars(password);
        if (!verifier.Verify(secret))
        {
            return null;
        }

        using var integrity = DataIntegrityVerifier.Create(agile, verifier.PackageKey, run.Scope);
        Assert.IsNotNull(integrity, "The written descriptor has dataIntegrity.");
        using Stream package = file.Root.GetStream(EncryptedContainerWriter.EncryptedPackageStreamName)!.OpenRead();
        BlobId id = EncryptedPackageReader.DecryptAgile(package, agile, verifier.PackageKey, run.Blobs, run.Scope, null, integrity);
        using Stream plain = run.Blobs.Get(id).OpenRead();
        using var copy = new MemoryStream();
        plain.CopyTo(copy);
        return copy.ToArray();
    }

    private static Presentation PresentationWithPassword(EncryptionSettings? settings = null)
    {
        var presentation = new Presentation();
        using var secret = SecretValue.FromChars(Password);
        presentation.Security.SetPassword(secret, settings);
        return presentation;
    }

    // ------------------------------------------------------------------ data spaces (SR-SEC-005)

    [TestMethod]
    public void DataSpaces_Streams_AreTheBytesOfTheSpecification()
    {
        Assert.AreEqual(ExpectedVersion, Convert.ToHexString(DataSpacesWriter.BuildVersion()));
        Assert.AreEqual(ExpectedDataSpaceMap, Convert.ToHexString(DataSpacesWriter.BuildDataSpaceMap()));
        Assert.AreEqual(ExpectedStrongEncryptionDataSpace, Convert.ToHexString(DataSpacesWriter.BuildStrongEncryptionDataSpace()));
        Assert.AreEqual(ExpectedPrimary, Convert.ToHexString(DataSpacesWriter.BuildPrimary()));
    }

    [TestMethod]
    public void WriteAgile_Container_HasTheDataSpacesStorageAndTheTwoStreams()
    {
        using var run = new Run();
        byte[] container = Encrypt(run, s_cases[1]);

        using var input = new MemoryStream(container, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        CollectionAssert.AreEquivalent(
            s_rootNames,
            file.Root.Entries.Select(static e => e.Name).ToArray());
        CfbStorage dataSpaces = file.Root.GetStorage("\u0006DataSpaces")!;
        CollectionAssert.AreEquivalent(
            s_dataSpacesNames,
            dataSpaces.Entries.Select(static e => e.Name).ToArray());
        Assert.AreEqual(ExpectedVersion, Convert.ToHexString(ReadStream(dataSpaces, "Version")));
        Assert.AreEqual(ExpectedDataSpaceMap, Convert.ToHexString(ReadStream(dataSpaces, "DataSpaceMap")));
        Assert.AreEqual(ExpectedStrongEncryptionDataSpace, Convert.ToHexString(ReadStream(dataSpaces, "DataSpaceInfo", "StrongEncryptionDataSpace")));
        Assert.AreEqual(ExpectedPrimary, Convert.ToHexString(ReadStream(dataSpaces, "TransformInfo", "StrongEncryptionTransform", "\u0006Primary")));
        CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes);
    }

    // ------------------------------------------------------------------ the reference vectors (SR-SEC-001, SR-SEC-002, FR-SEC-051 to FR-SEC-053)

    [TestMethod]
    public void WriteAgile_EveryCase_WritesTheStreamsOfTheReference()
    {
        foreach (Case c in s_cases)
        {
            using var run = new Run();
            byte[] container = Encrypt(run, c);

            using var input = new MemoryStream(container, writable: false);
            using var file = CompoundFile.Open(input, run.Scope);
            byte[] info = ReadStream(file.Root, "EncryptionInfo");
            byte[] package = ReadStream(file.Root, "EncryptedPackage");
            Assert.AreEqual(c.InfoLength, info.Length, c.ToString());
            Assert.AreEqual(c.InfoHash, Sha256Hex(info), c.ToString());
            Assert.AreEqual(c.PackageLength, package.Length, c.ToString());
            Assert.AreEqual(c.PackageHash, Sha256Hex(package), c.ToString());
        }
    }

    [TestMethod]
    public void WriteEncryptionInfo_DefaultParameters_IsTheXmlLayoutOfOffice()
    {
        using var run = new Run();
        byte[] container = Encrypt(run, s_cases[0]);

        using var input = new MemoryStream(container, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        byte[] info = ReadStream(file.Root, "EncryptionInfo");
        Assert.AreEqual("0400040040000000", Convert.ToHexString(info.AsSpan(0, 8)));
        Assert.AreEqual(ExpectedDefaultXml, Encoding.UTF8.GetString(info.AsSpan(8)));
        Assert.IsFalse(info.AsSpan(8).StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]), "No byte order mark.");
    }

    // ------------------------------------------------------------------ round trip through the reader

    [TestMethod]
    public void WriteAgile_EveryCipherAndHash_RoundTripsThroughTheReader()
    {
        foreach (Case c in s_cases)
        {
            using var run = new Run();
            byte[] container = Encrypt(run, c);

            byte[]? plain = Decrypt(run, container, c.Password);

            Assert.IsNotNull(plain, c.ToString());
            CollectionAssert.AreEqual(Plain(c.Size), plain, c.ToString());
            CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes, c.ToString());
        }
    }

    [TestMethod]
    public void WriteAgile_WrongPassword_IsRejectedByTheVerifier()
    {
        using var run = new Run();
        byte[] container = Encrypt(run, s_cases[1]);

        Assert.IsNull(Decrypt(run, container, "password1!"));
        Assert.IsNull(Decrypt(run, container, Password));
    }

    [TestMethod]
    public void WriteAgile_DescriptorReadBack_HasTheWrittenParameters()
    {
        foreach (Case c in s_cases)
        {
            using var run = new Run();
            byte[] container = Encrypt(run, c);
            using var input = new MemoryStream(container, writable: false);
            using var file = CompoundFile.Open(input, run.Scope);
            AgileEncryptionInfo agile = EncryptionInfoReader.Read(ReadStream(file.Root, "EncryptionInfo"), run.Scope).Agile!;

            int block = c.Cipher == EncryptionCipherAlgorithm.Aes ? 16 : 8;
            int hashSize = c.Hash switch
            {
                EncryptionHashAlgorithm.Sha1 => 20,
                EncryptionHashAlgorithm.Sha256 => 32,
                EncryptionHashAlgorithm.Sha384 => 48,
                _ => 64,
            };
            foreach (AgileCipherParameters parameters in new[] { agile.KeyData, agile.PasswordKeyEncryptor!.Parameters })
            {
                Assert.AreEqual(16, parameters.SaltSize, c.ToString());
                Assert.AreEqual(16, parameters.Salt.Length, c.ToString());
                Assert.AreEqual(block, parameters.BlockSize, c.ToString());
                Assert.AreEqual(c.KeyBits, parameters.KeyBits, c.ToString());
                Assert.AreEqual(hashSize, parameters.HashSize, c.ToString());
                Assert.AreEqual(c.Cipher, parameters.Cipher, c.ToString());
                Assert.AreEqual(c.Chaining, parameters.Chaining, c.ToString());
                Assert.AreEqual(c.Hash, parameters.Hash, c.ToString());
            }

            Assert.AreEqual((uint)c.SpinCount, agile.PasswordKeyEncryptor.SpinCount, c.ToString());
            Assert.IsFalse(agile.KeyData.Salt.SequenceEqual(agile.PasswordKeyEncryptor.Parameters.Salt), "The two salts are drawn separately.");
            int Padded(int n)
            {
                return (n + block - 1) / block * block;
            }

            Assert.AreEqual(Padded(16), agile.PasswordKeyEncryptor.EncryptedVerifierHashInput.Length, c.ToString());
            Assert.AreEqual(Padded(hashSize), agile.PasswordKeyEncryptor.EncryptedVerifierHashValue.Length, c.ToString());
            Assert.AreEqual(Padded(c.KeyBits / 8), agile.PasswordKeyEncryptor.EncryptedKeyValue.Length, c.ToString());
            Assert.AreEqual(Padded(hashSize), agile.DataIntegrity!.EncryptedHmacKey.Length, c.ToString());
            Assert.AreEqual(Padded(hashSize), agile.DataIntegrity.EncryptedHmacValue.Length, c.ToString());
            Assert.AreEqual(0, agile.CertificateKeyEncryptorCount);
            Assert.AreEqual(0, agile.IgnoredKeyEncryptorCount);
        }
    }

    // ------------------------------------------------------------------ determinism (FR-SEC-057)

    [TestMethod]
    public void WriteAgile_SameSeed_GivesByteIdenticalContainers()
    {
        using var first = new Run();
        using var second = new Run();

        byte[] a = Encrypt(first, s_cases[2]);
        byte[] b = Encrypt(second, s_cases[2]);

        CollectionAssert.AreEqual(a, b);
    }

    [TestMethod]
    public void WriteAgile_OtherSeed_GivesOtherSaltsAndKeys()
    {
        using var run = new Run();

        byte[] a = Encrypt(run, s_cases[2], seed: 100);
        byte[] b = Encrypt(run, s_cases[2], seed: 101);

        CollectionAssert.AreNotEqual(a, b);
        CollectionAssert.AreEqual(Plain(s_cases[2].Size), Decrypt(run, b, s_cases[2].Password));
    }

    // ------------------------------------------------------------------ the save step (FR-SEC-050, FR-SEC-056, FR-SEC-058)

    [TestMethod]
    public void Write_WithPassword_EncryptsWithTheSettingsOfThePresentation()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword(
            new EncryptionSettings { Hash = HashAlgorithmName.SHA512, KeyBits = 256, SpinCount = 100_000 });
        using var output = new MemoryStream();

        EncryptedContainerWriter.Write(run.Plaintext(10000), DocumentFormat.Pptx, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(1));

        // The same parameters, seed and password as case 1 of the reference.
        using var input = new MemoryStream(output.ToArray(), writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        Assert.AreEqual(s_cases[0].InfoHash, Sha256Hex(ReadStream(file.Root, "EncryptionInfo")));
        Assert.AreEqual(s_cases[0].PackageHash, Sha256Hex(ReadStream(file.Root, "EncryptedPackage")));
    }

    [TestMethod]
    public void Write_WithPassword_IsDetectedAndCheckedAsAnAgilePackage()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword(new EncryptionSettings { Hash = HashAlgorithmName.SHA256, KeyBits = 128, SpinCount = 10_000 });
        using var output = new MemoryStream();
        EncryptedContainerWriter.Write(run.Plaintext(3000), DocumentFormat.Pptx, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(9));
        output.Position = 0;

        EncryptedContainerInfo container = EncryptedContainerDetector.Detect(output, run.Scope);
        output.Position = 0;
        bool accepted = SecurityInspector.CheckPassword(output, run.Scope, null, Password);
        output.Position = 0;
        bool rejected = SecurityInspector.CheckPassword(output, run.Scope, null, "wrong");

        Assert.AreEqual(EncryptedContainerScheme.Agile, container.Scheme);
        Assert.IsTrue(accepted);
        Assert.IsFalse(rejected);
        CollectionAssert.AreEqual(Plain(3000), Decrypt(run, output.ToArray(), Password));
    }

    [TestMethod]
    public void Write_DefaultSettings_UsesSha512Aes256AndSpinCount100000()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword();
        using var output = new MemoryStream();
        EncryptedContainerWriter.Write(run.Plaintext(100), DocumentFormat.Pptx, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(3));

        using var input = new MemoryStream(output.ToArray(), writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        AgileEncryptionInfo agile = EncryptionInfoReader.Read(ReadStream(file.Root, "EncryptionInfo"), run.Scope).Agile!;
        Assert.AreEqual(EncryptionHashAlgorithm.Sha512, agile.KeyData.Hash);
        Assert.AreEqual(EncryptionCipherAlgorithm.Aes, agile.KeyData.Cipher);
        Assert.AreEqual(EncryptionCipherChaining.Cbc, agile.KeyData.Chaining);
        Assert.AreEqual(256, agile.KeyData.KeyBits);
        Assert.AreEqual(100_000u, agile.PasswordKeyEncryptor!.SpinCount);
    }

    [TestMethod]
    public void Write_EveryPackageFormat_EncryptsTheSameWay()
    {
        byte[]? first = null;
        foreach (DocumentFormat format in s_packageFormats)
        {
            using var run = new Run();
            using Presentation presentation = PresentationWithPassword(new EncryptionSettings { SpinCount = 10_000 });
            using var output = new MemoryStream();

            EncryptedContainerWriter.Write(run.Plaintext(5000), format, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(42));

            byte[] bytes = output.ToArray();
            first ??= bytes;
            CollectionAssert.AreEqual(first, bytes, format.ToString());
            CollectionAssert.AreEqual(Plain(5000), Decrypt(run, bytes, Password), format.ToString());
        }
    }

    [TestMethod]
    public void Write_FormatThatIsNotAPackage_IsRefused()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword();
        foreach (DocumentFormat format in new[] { DocumentFormat.PptxFlatXml, DocumentFormat.Ppt, DocumentFormat.Odp, DocumentFormat.Unknown })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(
                () => EncryptedContainerWriter.Write(run.Plaintext(10), format, presentation.Security, Stream.Null, run.Scope),
                format.ToString());
        }
    }

    [TestMethod]
    public void Write_AfterRemovePassword_WritesThePlainPackage()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword();
        presentation.Security.RemovePassword();
        using var output = new MemoryStream();

        EncryptedContainerWriter.Write(run.Plaintext(70_000), DocumentFormat.Pptm, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(1));

        CollectionAssert.AreEqual(Plain(70_000), output.ToArray());
    }

    [TestMethod]
    public void Write_WithoutSecuritySettings_WritesThePlainPackage()
    {
        using var run = new Run();
        using var output = new MemoryStream();

        using var presentation = new Presentation();

        EncryptedContainerWriter.Write(run.Plaintext(0), DocumentFormat.Pptx, null, output, run.Scope);
        EncryptedContainerWriter.Write(run.Plaintext(1234), DocumentFormat.Potx, presentation.Security, output, run.Scope);

        CollectionAssert.AreEqual(Plain(1234), output.ToArray());
    }

    [TestMethod]
    public void Write_Rc4KindOnAPackage_IsWrittenAsAgileEncryption()
    {
        using var run = new Run();
        using Presentation presentation = PresentationWithPassword(new EncryptionSettings { Kind = EncryptionKind.Rc4CryptoApi, SpinCount = 10_000 });
        using var output = new MemoryStream();

        EncryptedContainerWriter.Write(run.Plaintext(600), DocumentFormat.Pptx, presentation.Security, output, run.Scope, RandomSource.CreateDeterministic(5));

        CollectionAssert.AreEqual(Plain(600), Decrypt(run, output.ToArray(), Password));
    }

    // ------------------------------------------------------------------ streaming (FR-SEC-055)

    [TestMethod]
    public void PackageSource_ReadWithSeeksAndSmallReads_GivesTheSameBytesAsOneRead()
    {
        using var run = new Run();
        Case c = s_cases[6];
        using var encryptor = AgileEncryptor.Create(c.Parameters, c.Password, RandomSource.CreateDeterministic(c.Seed), run.Scope);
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
        foreach (long position in new long[] { 8200, 0, 4104, 4103, 8215, 7 })
        {
            seeking.Position = position;
            byte[] piece = new byte[Math.Min(13, whole.Length - (int)position)];
            seeking.ReadExactly(piece);
            CollectionAssert.AreEqual(whole.AsSpan((int)position, piece.Length).ToArray(), piece, position.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [DataRow(65_535)]
    [DataRow(65_536)]
    [DataRow(65_537)]
    [DataRow(262_144)]
    [DataRow(262_145)]
    [DataRow(700_001)]
    public void PackageSource_SegmentsThatAreEncryptedAtTheSameTime_AreEachThatOfTheirNumber(int size)
    {
        using var run = new Run();
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, 256, 1);
        using var encryptor = AgileEncryptor.Create(parameters, Password, RandomSource.CreateDeterministic(1), run.Scope);
        using Stream stream = encryptor.CreatePackageSource(new PatternSource(size), run.Scope).OpenRead();
        byte[] whole = new byte[stream.Length];
        stream.ReadExactly(whole);

        // The package key is the fourth value that is drawn, after three of 16 bytes.
        IRandomSource random = RandomSource.CreateDeterministic(1);
        byte[] salt = RandomSource.GetBytes(random, 16);
        _ = RandomSource.GetBytes(random, 16);
        _ = RandomSource.GetBytes(random, 16);
        using var aes = Aes.Create();
        aes.SetKey(RandomSource.GetBytes(random, 32));
        byte[] plain = new byte[size];
        using (Stream pattern = new PatternSource(size).OpenRead())
        {
            pattern.ReadExactly(plain);
        }

        for (int segment = 0; segment * 4096 < size; segment++)
        {
            byte[] vector = SHA512.HashData([.. salt, .. BitConverter.GetBytes(segment)]);
            int count = Math.Min(4096, size - (segment * 4096));
            byte[] padded = new byte[(count + 15) / 16 * 16];
            plain.AsSpan(segment * 4096, count).CopyTo(padded);
            byte[] expected = aes.EncryptCbc(padded, vector.AsSpan(0, 16), PaddingMode.None);
            Assert.IsTrue(expected.AsSpan().SequenceEqual(whole.AsSpan(8 + (segment * 4096), padded.Length)), "Segment " + segment.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void WriteAgile_LargePackage_NeverHoldsACopyOfThePackage()
    {
        using var run = new Run();
        const int Size = 32 * 1024 * 1024;
        var plaintext = new PatternSource(Size);
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, 256, 10_000);

        // A first run warms up the code paths; the second is measured.
        EncryptedContainerWriter.WriteAgile(new PatternSource(10_000), parameters, Password, Stream.Null, run.Scope, RandomSource.CreateDeterministic(1));
        long before = GC.GetAllocatedBytesForCurrentThread();
        EncryptedContainerWriter.WriteAgile(plaintext, parameters, Password, Stream.Null, run.Scope, RandomSource.CreateDeterministic(1));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // The platform's one-shot cipher calls allocate a little per segment (garbage, not held); a copy of the package would be at least its size.
        Assert.IsLessThan(Size / 4L, allocated, FormattableString.Invariant($"{allocated} bytes were allocated to encrypt {Size} bytes."));
        Assert.AreEqual(2, plaintext.Opened, "The package is read twice: for the HMAC and into the file.");
    }

    [TestMethod]
    public void WriteAgile_PackageShorterThanItsLength_FailsWithPS0553()
    {
        using var run = new Run();
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha256, 128, 10_000);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => EncryptedContainerWriter.WriteAgile(new PatternSource(10_000, actual: 9_000), parameters, Password, Stream.Null, run.Scope, RandomSource.CreateDeterministic(1)));

        Assert.AreEqual("PS0553", exception.Code.Value);
    }

    [TestMethod]
    public void WriteAgile_PackageLongerThanItsLength_FailsWithPS0553()
    {
        using var run = new Run();
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha256, 128, 10_000);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => EncryptedContainerWriter.WriteAgile(new PatternSource(8192, actual: 8193), parameters, Password, Stream.Null, run.Scope, RandomSource.CreateDeterministic(1)));

        Assert.AreEqual("PS0553", exception.Code.Value);
    }

    // ------------------------------------------------------------------ parameters and limits

    [TestMethod]
    public void Create_SpinCountAboveTheLimit_FailsWithPS0511()
    {
        using var run = new Run(ResourceLimits.Server with { MaxEncryptionSpinCount = 50_000 });
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, 256, 50_001);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => AgileEncryptor.Create(parameters, Password, RandomSource.CreateDeterministic(1), run.Scope));

        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Create_AlgorithmOutsideTheMatrix_FailsWithPS3207()
    {
        using var run = new Run();
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Des, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha256, 64, 10_000);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => AgileEncryptor.Create(parameters, Password, RandomSource.CreateDeterministic(1), run.Scope));

        Assert.AreEqual("PS3207", exception.Code.Value);
    }

    [TestMethod]
    public void FromSettings_MapsTheHashKeySizeAndSpinCount_ToAesCbc()
    {
        var parameters = AgileEncryptionParameters.FromSettings(
            new EncryptionSettings { Hash = HashAlgorithmName.SHA384, KeyBits = 192, SpinCount = 20_000 });

        Assert.AreEqual(
            new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha384, 192, 20_000),
            parameters);
    }

    [TestMethod]
    public void Dispose_ClearsTheKeys_AndThePackageSourceCannotBeReadAfterwards()
    {
        using var run = new Run();
        Case c = s_cases[1];
        var encryptor = AgileEncryptor.Create(c.Parameters, c.Password, RandomSource.CreateDeterministic(c.Seed), run.Scope);
        IBlobSource source = encryptor.CreatePackageSource(run.Plaintext(c.Size), run.Scope);

        encryptor.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => source.OpenRead());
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
