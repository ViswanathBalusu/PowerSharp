// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests of <see cref="AgileCipherFactory"/> (T32.01.06, FR-SEC-021, FR-SEC-031). The expected values are literals computed by an independent program, Python
/// with hashlib and the <c>cryptography</c> package (<c>ref.py</c> of this task, which shares no code with the library): the ciphertext of 48 bytes of
/// <c>byte i = (i * 7 + 3) mod 256</c> for AES-128, AES-192 and AES-256, 3DES and 3DES_112 with CBC and with CFB (the 8-bit window of [MS-OFFCRYPTO] 2.3.4.11);
/// the SHA-1, SHA-256, SHA-384 and SHA-512 of <c>abc</c>; and the SHA-256 of three whole 3DES <c>EncryptedPackage</c> streams (8-byte blocks, 8-byte vectors) and one
/// of them in full. The round trips of every combination of the matrix use a derivation and a stream builder that are written again in this file from the
/// primitives of the platform, so that they do not share the code under test. No file written by PowerPoint is in the repository.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-021")]
[Requirement("FR-SEC-031")]
public sealed class AgileCipherFactoryTests
{
    private const string Ns = "http://schemas.microsoft.com/office/2006/encryption";
    private const string PasswordNs = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";
    private const string Password = "Pa55w0rd-\u00dcn\u00efcode";
    private const uint Spin = 50;

    private static readonly byte[] s_salt = Convert.FromHexString("a0a1a2a3a4a5a6a7a8a9aaabacadaeaf");

    private static readonly EncryptionHashAlgorithm[] s_hashes =
    [
        EncryptionHashAlgorithm.Sha1,
        EncryptionHashAlgorithm.Sha256,
        EncryptionHashAlgorithm.Sha384,
        EncryptionHashAlgorithm.Sha512,
    ];

    private static readonly (EncryptionCipherAlgorithm Cipher, int KeyBits)[] s_ciphers =
    [
        (EncryptionCipherAlgorithm.Aes, 128),
        (EncryptionCipherAlgorithm.Aes, 192),
        (EncryptionCipherAlgorithm.Aes, 256),
        (EncryptionCipherAlgorithm.TripleDes, 192),
        (EncryptionCipherAlgorithm.TripleDes112, 128),
    ];

    private static readonly EncryptionCipherChaining[] s_chainings = [EncryptionCipherChaining.Cbc, EncryptionCipherChaining.Cfb];

    private sealed record CipherVector(EncryptionCipherAlgorithm Cipher, int KeyBits, EncryptionCipherChaining Chaining, string Ciphertext);

    // Key 0x10, 0x11, ...; vector 0xC0, 0xC1, ... (16 bytes for AES, 8 for 3DES); plaintext Pattern(48).
    private static readonly CipherVector[] s_cipherVectors =
    [
        new(EncryptionCipherAlgorithm.Aes, 128, EncryptionCipherChaining.Cbc, "b1bd969ab870b850bfaa57bfab078e4de42789746f87a2a71f0555a62ae019de89d82cd1ae9e6e5ec2c2c7b152ca9d9f"),
        new(EncryptionCipherAlgorithm.Aes, 128, EncryptionCipherChaining.Cfb, "a91293b1ac41d0707690c3768f927753043cbfc782ce86732e8db2350f06ff5f5e618731b9e64a31432bae3544486f76"),
        new(EncryptionCipherAlgorithm.Aes, 192, EncryptionCipherChaining.Cbc, "2c8303933acc58232efea0f984088b6005b5ff9af3f831b4b5eaff7b6dbb5baeb78bda6b72d22a8e67dafe35773f0113"),
        new(EncryptionCipherAlgorithm.Aes, 192, EncryptionCipherChaining.Cfb, "ec4a662cc8c628c2cc0e6b8c593ba6e8a5b993d126e1b5f2d7d71cf529a60eb57660f896a318ca88d6c9b9d0b2d58d97"),
        new(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Cbc, "9cec5acb85d8e634784bb59b20c723417b180f5c45b0e75a3e8dfe6d22567ae83672fca483558aaef8106c5c29e3fb55"),
        new(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Cfb, "15b23b6699198ac5de36ae8142d0651af298ecc6310f375d0e162cb8b42dc89cfa52965f7a54d8a8881f27f50c1ab4e2"),
        new(EncryptionCipherAlgorithm.TripleDes, 192, EncryptionCipherChaining.Cbc, "fa31e85446d3fc87e06be670644b12880afb449d2dfebb35686512973e6ac6b96a74728337d9b81f7c47d565fabc7dcf"),
        new(EncryptionCipherAlgorithm.TripleDes, 192, EncryptionCipherChaining.Cfb, "125fd470ceb395b95fddbcd69078b61e1261cd81e791f43eaf143e5620fce375b035ea5a4894badeb8c96f605258d75d"),
        new(EncryptionCipherAlgorithm.TripleDes112, 128, EncryptionCipherChaining.Cbc, "e559fde2f36db3ea85a31c1e4593156acb6b4a8eab895867f6965acab67519b63ca6bfb5f9cce32d7d3831610bf76976"),
        new(EncryptionCipherAlgorithm.TripleDes112, 128, EncryptionCipherChaining.Cfb, "6c05f290fd945438b4e8c58ec01898fdbdb0162534f7aaa4efc635fc0b2eb11914773c3d4ba80f88723ef6eb22bbba34"),
    ];

    private sealed record StreamVector(
        string Name,
        EncryptionCipherAlgorithm Cipher,
        int KeyBits,
        EncryptionCipherChaining Chaining,
        EncryptionHashAlgorithm Hash,
        int Size,
        int StreamLength,
        string StreamHash,
        string PlainHash);

    // Key 0x30, 0x31, ...; salt s_salt; plaintext Pattern(Size); segments of 4096 bytes padded with zeros to 8 bytes.
    private static readonly StreamVector[] s_streamVectors =
    [
        new("3des sha1 cbc 5000", EncryptionCipherAlgorithm.TripleDes, 192, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1, 5000, 5008, "a769fca308c6a9584dc9e51f11b5c457323d045c6ca63762e6642491a0052975", "34398b85297bf7d9dfb59b8d511d8bbb44ab23e891570e4395e7871475fc8afb"),
        new("3des_112 sha512 cfb 21", EncryptionCipherAlgorithm.TripleDes112, 128, EncryptionCipherChaining.Cfb, EncryptionHashAlgorithm.Sha512, 21, 32, "c418322045c84b9b120003cae126dc1a58371e51259774e2b39d4e1f7c478c5d", "dd59e815a7a25db12b7764ca6a3c3c7589b5eb3cffe51b9532526832245e12a0"),
        new("3des sha256 cbc 4096", EncryptionCipherAlgorithm.TripleDes, 192, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha256, 4096, 4104, "d1fb525b27531663da6ae68e4d7f4053ae2675362b794efe453a71c1ac461ec8", "7486da8f1e13943fae21a0b043f1e99640d7d8ebafb25266478b5cddae1272b5"),
    ];

    // The whole stream of the 21-byte case: StreamSize 21, then three 8-byte blocks of 3DES_112 with CFB.
    private const string TripleDes112CfbTwentyOneBytesStream = "150000000000000003a83859a33723b801f16b55b34bc3024fd57efb3913c4c9";

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore();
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

    // ---- known answers ----

    [TestMethod]
    public void Create_EncryptsAndDecryptsLikeTheReference_ForEveryCipherAndChaining()
    {
        byte[] plain = Pattern(48, 7, 3);
        foreach (CipherVector vector in s_cipherVectors)
        {
            string name = $"{vector.Cipher} {vector.KeyBits} {vector.Chaining}";
            using var run = new Run();
            AgileCipherParameters parameters = Parameters(vector.Cipher, vector.KeyBits, vector.Chaining, EncryptionHashAlgorithm.Sha256);
            byte[] key = Ascending(0x10, vector.KeyBits / 8);
            byte[] iv = Ascending(0xC0, BlockOf(vector.Cipher));
            byte[] expected = Convert.FromHexString(vector.Ciphertext);

            using AgileBlockCipher cipher = AgileCipherFactory.Create(parameters, key, run.Scope);

            Assert.AreEqual(BlockOf(vector.Cipher), cipher.BlockBytes, name);
            CollectionAssert.AreEqual(expected, cipher.Encrypt(iv, plain), name);
            CollectionAssert.AreEqual(plain, cipher.Decrypt(iv, expected), name);

            // The span overloads write into the buffer of the caller, and in place.
            byte[] inPlace = [.. expected];
            Assert.AreEqual(plain.Length, cipher.Decrypt(iv, inPlace, inPlace), name);
            CollectionAssert.AreEqual(plain, inPlace, name);
        }
    }

    [TestMethod]
    public void HashData_MatchesTheReference_ForEverySupportedHash()
    {
        (EncryptionHashAlgorithm Hash, int Size, string Digest)[] cases =
        [
            (EncryptionHashAlgorithm.Sha1, 20, "a9993e364706816aba3e25717850c26c9cd0d89d"),
            (EncryptionHashAlgorithm.Sha256, 32, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"),
            (EncryptionHashAlgorithm.Sha384, 48, "cb00753f45a35e8bb5a03d699ac65007272c32ab0eded1631a8b605a43ff5bed8086072ba1e7cc2358baeca134c825a7"),
            (EncryptionHashAlgorithm.Sha512, 64, "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f"),
        ];

        foreach ((EncryptionHashAlgorithm hash, int size, string digest) in cases)
        {
            byte[] destination = new byte[AgileKeyDerivation.MaxHashBytes];

            int written = AgileCipherFactory.HashData(hash, "abc"u8, destination);

            Assert.AreEqual(size, written, hash.ToString());
            Assert.AreEqual(digest, Convert.ToHexStringLower(destination.AsSpan(0, written)), hash.ToString());
            Assert.IsTrue(AgileCipherFactory.IsSupported(hash));
            Assert.AreEqual(Convert.ToHexStringLower(IncrementalHashOf(hash, "abc"u8)), digest, "NameOf must name the same hash.");
        }
    }

    [TestMethod]
    public void DecryptAgile_ReadsTheThreeDesStreamsOfTheReference()
    {
        foreach (StreamVector vector in s_streamVectors)
        {
            using var run = new Run();
            byte[] key = Ascending(0x30, vector.KeyBits / 8);
            byte[] plain = Pattern(vector.Size, 7, 3);
            byte[] stream = BuildStream(plain, key, vector.Cipher, vector.Chaining, vector.Hash);

            // The builder of this file is checked against the reference first, so that the stream is one that the reference wrote.
            Assert.AreEqual(vector.StreamLength, stream.Length, vector.Name);
            Assert.AreEqual(vector.StreamHash, Convert.ToHexStringLower(SHA256.HashData(stream)), vector.Name);
            Assert.AreEqual(vector.PlainHash, Convert.ToHexStringLower(SHA256.HashData(plain)), vector.Name);

            BlobId id = EncryptedPackageReader.DecryptAgile(
                new MemoryStream(stream),
                Info(Parameters(vector.Cipher, vector.KeyBits, vector.Chaining, vector.Hash)),
                key,
                run.Blobs,
                run.Scope);

            Assert.AreEqual(BlobId.Parse(vector.PlainHash), id, vector.Name);
            Assert.AreEqual(vector.Size, run.Blobs.Get(id).Length, vector.Name);
        }
    }

    [TestMethod]
    public void DecryptAgile_ReadsTheWholeStreamOfTheReference_WithAnEightByteLastBlock()
    {
        using var run = new Run();
        StreamVector vector = s_streamVectors[1];
        byte[] key = Ascending(0x30, vector.KeyBits / 8);

        BlobId id = EncryptedPackageReader.DecryptAgile(
            new MemoryStream(Convert.FromHexString(TripleDes112CfbTwentyOneBytesStream)),
            Info(Parameters(vector.Cipher, vector.KeyBits, vector.Chaining, vector.Hash)),
            key,
            run.Blobs,
            run.Scope);

        Assert.AreEqual(BlobId.Parse(vector.PlainHash), id);
    }

    [TestMethod]
    public void DecryptAgile_AThreeDesStreamShorterThanItsPaddedSize_IsDamaged()
    {
        using var run = new Run();
        StreamVector vector = s_streamVectors[1];
        byte[] key = Ascending(0x30, vector.KeyBits / 8);
        byte[] stream = Convert.FromHexString(TripleDes112CfbTwentyOneBytesStream);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => EncryptedPackageReader.DecryptAgile(
                new MemoryStream(stream[..^1]),
                Info(Parameters(vector.Cipher, vector.KeyBits, vector.Chaining, vector.Hash)),
                key,
                run.Blobs,
                run.Scope));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    // ---- the whole matrix, through the verifier and the package reader ----

    [TestMethod]
    public void EveryCombinationOfTheMatrix_UnlocksWithItsPasswordAndDecryptsAPackage()
    {
        int combinations = 0;
        foreach ((EncryptionCipherAlgorithm cipher, int keyBits) in s_ciphers)
        {
            foreach (EncryptionCipherChaining chaining in s_chainings)
            {
                foreach (EncryptionHashAlgorithm hash in s_hashes)
                {
                    string name = $"{cipher} {keyBits} {chaining} {hash}";
                    using var run = new Run();
                    byte[] packageKey = Ascending(0x40, keyBits / 8);
                    AgileEncryptionInfo info = BuildInfo(cipher, keyBits, chaining, hash, packageKey, ignored: 0);
                    using var right = SecretValue.FromChars(Password);
                    using var wrong = SecretValue.FromChars(Password + "x");
                    using var verifier = new AgilePasswordVerifier(info, run.Scope);

                    Assert.IsFalse(verifier.Verify(wrong), name);
                    Assert.IsTrue(verifier.Verify(right), name);
                    CollectionAssert.AreEqual(packageKey, verifier.PackageKey.ToArray(), name);

                    byte[] plain = Pattern(5000, 7, 3);
                    byte[] stream = BuildStream(plain, packageKey, cipher, chaining, hash);
                    BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), info, verifier.PackageKey, run.Blobs, run.Scope);

                    Assert.AreEqual(BlobId.Parse(Convert.ToHexStringLower(SHA256.HashData(plain))), id, name);
                    Assert.IsEmpty(run.Codes, name);
                    combinations++;
                }
            }
        }

        Assert.AreEqual(40, combinations);
    }

    // ---- what is refused ----

    [TestMethod]
    public void RequireSupported_Rc2AndDesAndTheRest_RaisePs3207()
    {
        (string Name, AgileCipherParameters Parameters)[] cases =
        [
            ("RC2 128", Parameters(EncryptionCipherAlgorithm.Rc2, 128, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1, blockSize: 8)),
            ("RC2 40", Parameters(EncryptionCipherAlgorithm.Rc2, 40, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1, blockSize: 8)),
            ("DES", Parameters(EncryptionCipherAlgorithm.Des, 64, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1, blockSize: 8)),
            ("DES CFB", Parameters(EncryptionCipherAlgorithm.Des, 64, EncryptionCipherChaining.Cfb, EncryptionHashAlgorithm.Sha512, blockSize: 8)),
            ("unknown cipher", Parameters(EncryptionCipherAlgorithm.Unknown, 256, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512)),
            ("unknown chaining", Parameters(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Unknown, EncryptionHashAlgorithm.Sha512)),
            ("MD5", Parameters(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Md5)),
            ("unknown hash", Parameters(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Unknown)),
            ("RIPEMD-160", Parameters(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Cfb, EncryptionHashAlgorithm.Ripemd160)),
            ("WHIRLPOOL", Parameters(EncryptionCipherAlgorithm.TripleDes, 192, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Whirlpool)),
        ];

        foreach ((string name, AgileCipherParameters parameters) in cases)
        {
            using var run = new Run();
            UnsupportedFormatException required = Assert.ThrowsExactly<UnsupportedFormatException>(() => AgileCipherFactory.RequireSupported(parameters, run.Scope), name);
            UnsupportedFormatException created = Assert.ThrowsExactly<UnsupportedFormatException>(() => AgileCipherFactory.Create(parameters, new byte[parameters.KeyBits / 8], run.Scope), name);

            Assert.AreEqual("PS3207", required.Code.Value, name);
            Assert.AreEqual("PS3207", created.Code.Value, name);

            // Both raises are the same diagnostic, which the reporter de-duplicates into one with two occurrences.
            Assert.IsNotEmpty(run.Codes, name);
            Assert.IsTrue(run.Codes.All(static code => code == "PS3207"), name);
        }

        Assert.IsFalse(AgileCipherFactory.IsSupported(EncryptionCipherAlgorithm.Rc2));
        Assert.IsFalse(AgileCipherFactory.IsSupported(EncryptionCipherAlgorithm.Des));
        Assert.IsFalse(AgileCipherFactory.IsSupported(EncryptionCipherChaining.Unknown));
        Assert.IsFalse(AgileCipherFactory.IsSupported(EncryptionHashAlgorithm.Md5));
    }

    [TestMethod]
    public void VerifierAndPackageReader_RefuseRc2AndDesWithPs3207()
    {
        foreach ((EncryptionCipherAlgorithm cipher, int keyBits) in new[] { (EncryptionCipherAlgorithm.Rc2, 128), (EncryptionCipherAlgorithm.Des, 64) })
        {
            using var run = new Run();
            AgileCipherParameters parameters = Parameters(cipher, keyBits, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1, blockSize: 8);
            AgileEncryptionInfo info = new(
                parameters,
                null,
                new AgilePasswordKeyEncryptor(Spin, parameters, [.. new byte[16]], [.. new byte[24]], [.. new byte[16]]),
                0,
                0);
            using var secret = SecretValue.FromChars(Password);
            using var verifier = new AgilePasswordVerifier(info, run.Scope);

            UnsupportedFormatException unlock = Assert.ThrowsExactly<UnsupportedFormatException>(() => verifier.Verify(secret), cipher.ToString());
            UnsupportedFormatException package = Assert.ThrowsExactly<UnsupportedFormatException>(
                () => EncryptedPackageReader.DecryptAgile(new MemoryStream(new byte[64]), info, new byte[keyBits / 8], run.Blobs, run.Scope),
                cipher.ToString());

            Assert.AreEqual("PS3207", unlock.Code.Value, cipher.ToString());
            Assert.AreEqual("PS3207", package.Code.Value, cipher.ToString());
        }
    }

    [TestMethod]
    public void RequireSupported_ASizeThatDoesNotFitTheCipher_IsDamagedWithPs3208()
    {
        (string Name, AgileCipherParameters Parameters)[] cases =
        [
            ("AES block 8", Parameters(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, blockSize: 8)),
            ("AES key 200", Parameters(EncryptionCipherAlgorithm.Aes, 200, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512)),
            ("3DES block 16", Parameters(EncryptionCipherAlgorithm.TripleDes, 192, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1, blockSize: 16)),
            ("3DES key 128", Parameters(EncryptionCipherAlgorithm.TripleDes, 128, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1)),
            ("3DES_112 key 192", Parameters(EncryptionCipherAlgorithm.TripleDes112, 192, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1)),
        ];

        foreach ((string name, AgileCipherParameters parameters) in cases)
        {
            using var run = new Run();

            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => AgileCipherFactory.RequireSupported(parameters, run.Scope), name);

            Assert.AreEqual("PS3208", exception.Code.Value, name);
        }
    }

    [TestMethod]
    public void Create_AWeakThreeDesKey_IsDamagedWithPs3208()
    {
        using var run = new Run();
        AgileCipherParameters parameters = Parameters(EncryptionCipherAlgorithm.TripleDes, 192, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha1);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => AgileCipherFactory.Create(parameters, [.. Enumerable.Repeat((byte)0x11, 24)], run.Scope));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void Create_ValidatesItsArguments()
    {
        using var run = new Run();
        AgileCipherParameters parameters = Parameters(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512);
        using AgileBlockCipher cipher = AgileCipherFactory.Create(parameters, new byte[32], run.Scope);

        Assert.ThrowsExactly<ArgumentNullException>(() => AgileCipherFactory.Create(null!, new byte[32], run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgileCipherFactory.Create(parameters, new byte[32], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgileCipherFactory.RequireSupported(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => AgileCipherFactory.ReportIgnoredKeyEncryptors(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentException>(() => AgileCipherFactory.Create(parameters, new byte[16], run.Scope), "A key of the wrong length.");
        Assert.ThrowsExactly<ArgumentException>(() => cipher.Decrypt(new byte[8], new byte[16]), "A vector of the wrong length.");
        Assert.ThrowsExactly<ArgumentException>(() => cipher.Encrypt(new byte[16], new byte[15]), "CBC data that is not whole blocks.");
        Assert.ThrowsExactly<ArgumentException>(() => AgileCipherFactory.HashData(EncryptionHashAlgorithm.Md5, "abc"u8, new byte[64]));
        Assert.ThrowsExactly<ArgumentException>(() => AgileCipherFactory.NameOf(EncryptionHashAlgorithm.Unknown));
        Assert.ThrowsExactly<ArgumentException>(() => AgileCipherFactory.BlockBytes(EncryptionCipherAlgorithm.Rc2));
    }

    // ---- unknown key encryptors (FR-SEC-031) ----

    [TestMethod]
    public void UnknownKeyEncryptorNextToThePassword_IsIgnoredWithPs3210AndThePasswordStillOpens()
    {
        using var run = new Run();
        byte[] packageKey = Ascending(0x40, 32);
        AgileEncryptionInfo built = BuildInfo(EncryptionCipherAlgorithm.Aes, 256, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, packageKey, ignored: 0);
        byte[] descriptor = DescriptorWithUnknownEncryptors(built);

        AgileEncryptionInfo info = EncryptionInfoReader.Read(descriptor, run.Scope).Agile!;
        using var secret = SecretValue.FromChars(Password);
        using var verifier = new AgilePasswordVerifier(info, run.Scope);

        Assert.AreEqual(2, info.IgnoredKeyEncryptorCount);
        Assert.IsTrue(verifier.Verify(secret));
        CollectionAssert.AreEqual(packageKey, verifier.PackageKey.ToArray());
        Assert.HasCount(1, run.Sink.Diagnostics);
        Diagnostic diagnostic = run.Sink.Diagnostics[0];
        Assert.AreEqual("PS3210", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.AreEqual("EncryptionInfo", diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void NoUnknownKeyEncryptor_ReportsNothing_AndACertificateEncryptorIsNotUnknown()
    {
        using var run = new Run();
        AgileEncryptionInfo built = BuildInfo(EncryptionCipherAlgorithm.Aes, 128, EncryptionCipherChaining.Cfb, EncryptionHashAlgorithm.Sha1, Ascending(0x40, 16), ignored: 0);
        AgileEncryptionInfo withCertificate = built with { CertificateKeyEncryptorCount = 1 };

        using var plain = new AgilePasswordVerifier(built, run.Scope);
        using var certificate = new AgilePasswordVerifier(withCertificate, run.Scope);

        Assert.IsEmpty(run.Codes);
    }

    // ---- helpers: the expected side, written again from the primitives of the platform ----

    private static AgileCipherParameters Parameters(
        EncryptionCipherAlgorithm cipher,
        int keyBits,
        EncryptionCipherChaining chaining,
        EncryptionHashAlgorithm hash,
        int? blockSize = null)
    {
        int block = blockSize ?? (cipher == EncryptionCipherAlgorithm.Aes ? 16 : 8);
        return new AgileCipherParameters(16, block, keyBits, HashSizeOf(hash), cipher, chaining, hash, [.. s_salt]);
    }

    private static AgileEncryptionInfo Info(AgileCipherParameters keyData)
    {
        return new AgileEncryptionInfo(keyData, null, null, 0, 0);
    }

    private static int HashSizeOf(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 or EncryptionHashAlgorithm.Ripemd160 => 20,
            EncryptionHashAlgorithm.Sha256 => 32,
            EncryptionHashAlgorithm.Sha384 => 48,
            EncryptionHashAlgorithm.Md5 => 16,
            _ => 64,
        };
    }

    private static int BlockOf(EncryptionCipherAlgorithm cipher)
    {
        return cipher == EncryptionCipherAlgorithm.Aes ? 16 : 8;
    }

    private static byte[] Pattern(int length, int multiplier, int offset)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * multiplier) + offset);
        }

        return bytes;
    }

    private static byte[] Ascending(int start, int length)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)(start + i);
        }

        return bytes;
    }

#pragma warning disable CA5350, CA5351 // The tests produce SHA-1 and 3DES values on purpose: they are what the files of Office hold.
    private static byte[] HashOf(EncryptionHashAlgorithm hash, ReadOnlySpan<byte> data)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => SHA1.HashData(data),
            EncryptionHashAlgorithm.Sha256 => SHA256.HashData(data),
            EncryptionHashAlgorithm.Sha384 => SHA384.HashData(data),
            _ => SHA512.HashData(data),
        };
    }

    private static byte[] IncrementalHashOf(EncryptionHashAlgorithm hash, ReadOnlySpan<byte> data)
    {
        using var incremental = IncrementalHash.CreateHash(AgileCipherFactory.NameOf(hash));
        incremental.AppendData(data);
        return incremental.GetHashAndReset();
    }

    private static byte[] Encrypt(EncryptionCipherAlgorithm cipher, EncryptionCipherChaining chaining, byte[] key, byte[] iv, byte[] data)
    {
        using SymmetricAlgorithm algorithm = cipher == EncryptionCipherAlgorithm.Aes ? Aes.Create() : TripleDES.Create();

        // The Windows provider takes no 16-byte 3DES key; the two-key form is K1, K2, K1 (RFC 1851), written out here.
        algorithm.Key = cipher == EncryptionCipherAlgorithm.TripleDes112 ? [.. key, .. key[..8]] : key;
        return chaining == EncryptionCipherChaining.Cbc
            ? algorithm.EncryptCbc(data, iv, PaddingMode.None)
            : algorithm.EncryptCfb(data, iv, PaddingMode.None, 8);
    }
#pragma warning restore CA5350, CA5351

    private static byte[] ZeroPadded(byte[] data, int block)
    {
        byte[] padded = new byte[(data.Length + block - 1) / block * block];
        data.CopyTo(padded, 0);
        return padded;
    }

    // [MS-OFFCRYPTO] 2.3.4.11: H0 = H(salt + password), Hn = H(n + Hn-1) for n = 0 .. spinCount - 1, a key = H(Hfinal + block key) cut or padded with 0x36.
    private static byte[] DeriveKey(EncryptionHashAlgorithm hash, byte[] blockKey, int keyBytes)
    {
        byte[] digest = HashOf(hash, [.. s_salt, .. Encoding.Unicode.GetBytes(Password)]);
        for (uint i = 0; i < Spin; i++)
        {
            byte[] counter = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(counter, i);
            digest = HashOf(hash, [.. counter, .. digest]);
        }

        byte[] keyHash = HashOf(hash, [.. digest, .. blockKey]);
        byte[] key = new byte[keyBytes];
        Array.Fill(key, (byte)0x36);
        Array.Copy(keyHash, key, Math.Min(keyHash.Length, keyBytes));
        return key;
    }

    private static AgileEncryptionInfo BuildInfo(
        EncryptionCipherAlgorithm cipher,
        int keyBits,
        EncryptionCipherChaining chaining,
        EncryptionHashAlgorithm hash,
        byte[] packageKey,
        int ignored)
    {
        AgileCipherParameters parameters = Parameters(cipher, keyBits, chaining, hash);
        int block = BlockOf(cipher);
        byte[] iv = s_salt[..block];
        byte[] verifierInput = Ascending(0x11, 16);
        byte[] verifierHash = ZeroPadded(HashOf(hash, verifierInput), block);

        byte[] encryptedInput = Encrypt(cipher, chaining, DeriveKey(hash, [0xFE, 0xA7, 0xD2, 0x76, 0x3B, 0x4B, 0x9E, 0x79], keyBits / 8), iv, ZeroPadded(verifierInput, block));
        byte[] encryptedValue = Encrypt(cipher, chaining, DeriveKey(hash, [0xD7, 0xAA, 0x0F, 0x6D, 0x30, 0x61, 0x34, 0x4E], keyBits / 8), iv, verifierHash);
        byte[] encryptedKey = Encrypt(cipher, chaining, DeriveKey(hash, [0x14, 0x6E, 0x0B, 0xE7, 0xAB, 0xAC, 0xD0, 0xD6], keyBits / 8), iv, ZeroPadded(packageKey, block));

        var encryptor = new AgilePasswordKeyEncryptor(Spin, parameters, [.. encryptedInput], [.. encryptedValue], [.. encryptedKey]);
        return new AgileEncryptionInfo(parameters, null, encryptor, 0, ignored);
    }

    // The EncryptedPackage stream: StreamSize, then segments of 4096 bytes padded with zeros to the block, each with the vector H(salt + segment number).
    private static byte[] BuildStream(byte[] plain, byte[] key, EncryptionCipherAlgorithm cipher, EncryptionCipherChaining chaining, EncryptionHashAlgorithm hash)
    {
        int block = BlockOf(cipher);
        using var stream = new MemoryStream();
        byte[] size = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(size, (ulong)plain.Length);
        stream.Write(size);
        for (int offset = 0, index = 0; offset < plain.Length; offset += 4096, index++)
        {
            byte[] segment = ZeroPadded(plain[offset..Math.Min(plain.Length, offset + 4096)], block);
            byte[] number = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(number, (uint)index);
            byte[] iv = HashOf(hash, [.. s_salt, .. number])[..block];
            stream.Write(Encrypt(cipher, chaining, key, iv, segment));
        }

        return stream.ToArray();
    }

    private static string CipherName(EncryptionCipherAlgorithm cipher)
    {
        return cipher switch
        {
            EncryptionCipherAlgorithm.Aes => "AES",
            EncryptionCipherAlgorithm.TripleDes => "3DES",
            _ => "3DES_112",
        };
    }

    // The EncryptionInfo stream of the descriptor with two key encryptors of other vendors in front of the password one.
    private static byte[] DescriptorWithUnknownEncryptors(AgileEncryptionInfo info)
    {
        AgileCipherParameters p = info.KeyData;
        AgilePasswordKeyEncryptor e = info.PasswordKeyEncryptor!;
        string chaining = p.Chaining == EncryptionCipherChaining.Cbc ? "ChainingModeCBC" : "ChainingModeCFB";
        string common = $"saltSize=\"16\" blockSize=\"{p.BlockSize}\" keyBits=\"{p.KeyBits}\" hashSize=\"{p.HashSize}\" cipherAlgorithm=\"{CipherName(p.Cipher)}\" cipherChaining=\"{chaining}\" hashAlgorithm=\"{p.Hash.ToString().ToUpperInvariant()}\" saltValue=\"{Convert.ToBase64String(s_salt)}\"";
        string xml = $"<encryption xmlns=\"{Ns}\" xmlns:p=\"{PasswordNs}\" xmlns:v=\"urn:example:vendor\">"
            + $"<keyData {common}/>"
            + "<keyEncryptors>"
            + "<keyEncryptor uri=\"urn:example:vendor:smartcard\"><v:encryptedKey token=\"1\"/></keyEncryptor>"
            + "<keyEncryptor uri=\"urn:example:vendor:escrow\"><v:encryptedKey token=\"2\"/></keyEncryptor>"
            + $"<keyEncryptor uri=\"{PasswordNs}\"><p:encryptedKey spinCount=\"{e.SpinCount}\" {common}"
            + $" encryptedVerifierHashInput=\"{Convert.ToBase64String(e.EncryptedVerifierHashInput.AsSpan())}\""
            + $" encryptedVerifierHashValue=\"{Convert.ToBase64String(e.EncryptedVerifierHashValue.AsSpan())}\""
            + $" encryptedKeyValue=\"{Convert.ToBase64String(e.EncryptedKeyValue.AsSpan())}\"/></keyEncryptor>"
            + "</keyEncryptors></encryption>";
        byte[] body = Encoding.UTF8.GetBytes(xml);
        byte[] bytes = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 0x40);
        body.CopyTo(bytes, 8);
        return bytes;
    }
}
