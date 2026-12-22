// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests of <see cref="DataIntegrityVerifier"/> (T32.01.05, FR-SEC-027, FR-SEC-028, FR-SEC-029). The plaintext of every case is
/// <c>byte i = (i * 37 + 11) mod 251</c>. The expected values are literals computed by an independent implementation of [MS-OFFCRYPTO] 2.3.4.14 and
/// 2.3.4.15 in Python (hashlib, hmac and the <c>cryptography</c> package, a program that shares no code with the library): the SHA-256 of the whole
/// <c>EncryptedPackage</c> stream of each case, and the <c>encryptedHmacKey</c> and <c>encryptedHmacValue</c> that the reference wrote for it, with the HMAC key
/// <c>byte i = (i * 7 + 3) mod 256</c> and the HMAC over the stream, the 8-byte size at its start included. The tests build the streams with their own
/// encryptor (the primitives of the platform, no library code) and first check its output against the Python hash, so the stream that the verifier sees is
/// one that the reference produced. The last three cases (T32.01.06) use 3DES and 3DES_112 key data with 8-byte blocks, from a second Python program
/// (<c>ref2.py</c>, same method), and run through every test that loops over the cases. No file written by PowerPoint is in the repository.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-027")]
[Requirement("FR-SEC-028")]
[Requirement("FR-SEC-029")]
public sealed class DataIntegrityVerifierTests
{
    private const int Segment = 4096;
    private static readonly byte[] s_salt = Convert.FromHexString("a0a1a2a3a4a5a6a7a8a9aaabacadaeaf");
    private static readonly byte[] s_key128 = Convert.FromHexString("505152535455565758595a5b5c5d5e5f");
    private static readonly byte[] s_key192 = Convert.FromHexString("707172737475767778797a7b7c7d7e7f8081828384858687");
    private static readonly byte[] s_key256 = Convert.FromHexString("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f");
    private static readonly byte[] s_key3Des192 = Convert.FromHexString("303132333435363738393a3b3c3d3e3f4041424344454647");
    private static readonly byte[] s_key3Des112 = Convert.FromHexString("303132333435363738393a3b3c3d3e3f");
    private static readonly byte[] s_block = BuildBlock();
    private static readonly byte[] s_trailing = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];

    private sealed record Case(
        string Name,
        int Size,
        byte[] Key,
        EncryptionHashAlgorithm Hash,
        bool Cfb,
        bool Trailing,
        string StreamHash,
        string EncryptedHmacKey,
        string EncryptedHmacValue,
        EncryptionCipherAlgorithm Cipher = EncryptionCipherAlgorithm.Aes);

    private static readonly Case[] s_cases =
    [
        new("sha512 aes256 cbc 10000", 10000, s_key256, EncryptionHashAlgorithm.Sha512, false, false, "aed9de579d15bc39d0a642cf4d0107db0e284420486e27d9faa89ca4466d210d", "1bc4aa8b007ac21960cd99e5cf0ac55de1221acbfa8465d470f7bba692b4ddcfc94dd997a1f1a7e12d696c91f61967c6582523087b49790eb4d4be0665e47bdb", "cd5885277988bac144f77c7694f8e0e81b07eb52dc77f8d52b1856bb68333426ff4df8d20c26ecd76d6fc0f918597eee905ff235b383b26d1a56b0c8d6054c52"),
        new("sha256 aes128 cbc 4096", 4096, s_key128, EncryptionHashAlgorithm.Sha256, false, false, "8cea85b7b7f7a08696e45e68c5ed4e61b822eb92be4476149e5644b5663aeb9a", "ccf801164b967f343ce7f500f482bdbae6ff6f28d4132472489896ee3e71da8f", "574c736f8370324df69c2afc84d4f9a644364f2ad277f52f9c34a95c22d82ed8"),
        new("sha1 aes192 cbc 4097", 4097, s_key192, EncryptionHashAlgorithm.Sha1, false, false, "947e1a60c54875b30abb1a23fe5555ced71e7e38ef71a3ef3faa0500cc0510dc", "3b995f5eaf732b24ca396d773251a5bf0131e1a422d18f17bbbcc2dc274b5368", "56c5ef77921ad0a827144993a1c24467555d0e00a3a45bb1745013a2648e88bd"),
        new("sha384 aes256 cfb 5000", 5000, s_key256, EncryptionHashAlgorithm.Sha384, true, false, "692e68a1898a97dd638ab90743b0441e1a64f8c7acd933a2320beeaf772a464b", "5aaf9d0c933dcb4957f640e09d35959afa31e739a60729d15b3f47b59c1b2cef27cdbb9fc7e30be57b0ee87e3630eacf", "52967a7877f1c22d0527b9ad0ce013c7b0c2815d942c5eaff50d8696a2582f1fce731af66bca5e35d32a3e7dae6eaef8"),
        new("sha256 aes256 cfb 20", 20, s_key256, EncryptionHashAlgorithm.Sha256, true, false, "2fad1a1c6fea368dfd8cd771f09fc7dd0083e33a6be71c20df793cb49449644d", "3cfe88e6c6220883848c471e901a1021a7f062985dfa121bd349689502570f19", "fe9b3d7687f3d4c1029e1ac8b3de524b07cc32a396fbaedf100d9457dc79a06c"),
        new("sha1 aes192 cbc 4097 with 16 bytes after the segments", 4097, s_key192, EncryptionHashAlgorithm.Sha1, false, true, "01b74edce4c0a06d359669da5332bf1ca34276bbdec6cbb387b204ed0e3a8125", "3b995f5eaf732b24ca396d773251a5bf0131e1a422d18f17bbbcc2dc274b5368", "06e90318f7bfb32d4e419fc62f0c3e2aac78a6c465319534294e43a954242507"),
        new("sha512 aes256 cbc 0", 0, s_key256, EncryptionHashAlgorithm.Sha512, false, false, "af5570f5a1810b7af78caf4bc70a660f0df51e42baf91d4de5b2328de0e83dfc", "1bc4aa8b007ac21960cd99e5cf0ac55de1221acbfa8465d470f7bba692b4ddcfc94dd997a1f1a7e12d696c91f61967c6582523087b49790eb4d4be0665e47bdb", "37a58a2fe56eef341cea8efae395ba944c67dd1f68cb923443b1e7c707bc9222d23083053815770fbd8152f6a07010157d7effecfcb738e7e42ff5221a71d343"),

        // 3DES and 3DES_112 (8-byte blocks, 8-byte vectors, segments padded to 8 bytes), key byte i = 0x30 + i, from ref2.py of T32.01.06.
        new("sha1 3des cbc 5000", 5000, s_key3Des192, EncryptionHashAlgorithm.Sha1, false, false, "73f8a29f112ba1eb7ac2978d4785ef161c9722ed71a32af8ec21dd06b527cd9d", "7b8829c58310cd6cfeb33c73c9c89f211e009287354ac8be", "226136e3f4bc9adf66b9f5e6eb3259da7bf6ccb1a0339067", EncryptionCipherAlgorithm.TripleDes),
        new("sha512 3des_112 cfb 21", 21, s_key3Des112, EncryptionHashAlgorithm.Sha512, true, false, "5900c414b253f15663ce1618d5b36d7a549e59383d18406c46e88c4ec2e1f3c1", "152a511c44f1e688bdf8a824da09b2a5cff57cc056c93d8424d706ba0daf037c94861ee8ccd035658c3a10e666365bd3e93e4a44f588ad958ef70440fd19d345", "18a4ac42329be25c338f2e5542bc999e0dbf3decc183e806712c092c2c87efbbab425281ef17e4f660f5183c83329026353cceff470e1c477a5532c4e99a4b88", EncryptionCipherAlgorithm.TripleDes112),
        new("sha256 3des cbc 4097", 4097, s_key3Des192, EncryptionHashAlgorithm.Sha256, false, false, "3b9285bea4b5fe7f637b8667d7562902021d93c1a494a83a5f2ea21c093a0e84", "8eb630127f19abac8c430aaa91533ccf9a962ca277e2d4940455c562133e6880", "da000994ddf443cf4fa19f21d7772de280571cd45883e00bc9485bceca41d888", EncryptionCipherAlgorithm.TripleDes),
    ];

    // The stream of the 20-byte case as the Python reference wrote it (hex of StreamSize and the ciphertext).
    private const string TwentyBytesCfbStream = "1400000000000000dbaafe6dc1affa4b9faee8a1849d65552443c050aaf0200e96681a18f69ab457";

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

    private static byte[] Encrypt(Case c)
    {
        byte[] plain = Plain(c.Size);
        int block = c.Cipher == EncryptionCipherAlgorithm.Aes ? 16 : 8;
#pragma warning disable CA5350 // The reference vectors cover 3DES key data, which [MS-OFFCRYPTO] allows.
        using SymmetricAlgorithm aes = c.Cipher == EncryptionCipherAlgorithm.Aes ? Aes.Create() : TripleDES.Create();
#pragma warning restore CA5350

        // The Windows provider takes no 16-byte 3DES key; the two-key form is K1, K2, K1 (RFC 1851), written out here.
        aes.SetKey(c.Cipher == EncryptionCipherAlgorithm.TripleDes112 ? [.. c.Key, .. c.Key[..8]] : c.Key);
        List<byte> stream = [];
        stream.AddRange(BitConverter.GetBytes((ulong)c.Size));
        int segments = (c.Size + Segment - 1) / Segment;
        for (int i = 0; i < segments; i++)
        {
            int take = Math.Min(Segment, c.Size - (i * Segment));
            byte[] padded = new byte[(take + block - 1) / block * block];
            Array.Copy(plain, i * Segment, padded, 0, take);
            byte[] iv = HashOf(c.Hash, [.. s_salt, .. BitConverter.GetBytes((uint)i)])[..block];
            stream.AddRange(c.Cfb ? aes.EncryptCfb(padded, iv, PaddingMode.None, 8) : aes.EncryptCbc(padded, iv, PaddingMode.None));
        }

        if (c.Trailing)
        {
            stream.AddRange(s_trailing);
        }

        return [.. stream];
    }

    private static string Sha256Hex(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    private static int HashSize(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => 20,
            EncryptionHashAlgorithm.Sha256 => 32,
            EncryptionHashAlgorithm.Sha384 => 48,
            _ => 64,
        };
    }

    private static AgileEncryptionInfo Info(
        Case c,
        string? hmacKey = null,
        string? hmacValue = null,
        bool withIntegrity = true,
        EncryptionCipherAlgorithm? cipher = null,
        int? blockSize = null)
    {
        EncryptionCipherAlgorithm used = cipher ?? c.Cipher;
        var keyData = new AgileCipherParameters(
            16,
            blockSize ?? (used == EncryptionCipherAlgorithm.Aes ? 16 : 8),
            c.Key.Length * 8,
            HashSize(c.Hash),
            used,
            c.Cfb ? EncryptionCipherChaining.Cfb : EncryptionCipherChaining.Cbc,
            c.Hash,
            [.. s_salt]);
        AgileDataIntegrity? integrity = withIntegrity
            ? new AgileDataIntegrity(
                [.. Convert.FromHexString(hmacKey ?? c.EncryptedHmacKey)],
                [.. Convert.FromHexString(hmacValue ?? c.EncryptedHmacValue)])
            : null;
        return new AgileEncryptionInfo(keyData, integrity, null, 0, 0);
    }

    private static string FlipBit(string hex, int byteIndex, int bit)
    {
        byte[] bytes = Convert.FromHexString(hex);
        bytes[byteIndex] ^= (byte)(1 << bit);
        return Convert.ToHexStringLower(bytes);
    }

    private static DataIntegrityVerifier Open(Case c, Run run, AgileEncryptionInfo? info = null, bool allow = false)
    {
        return DataIntegrityVerifier.Create(info ?? Info(c), c.Key, run.Scope, allow) ?? throw new AssertFailedException("The verifier is missing.");
    }

    private static T Throws<T>(Action action)
        where T : Exception
    {
        return Assert.Throws<T>(action);
    }

    // ------------------------------------------------------------------ the reference vectors

    [TestMethod]
    public void Complete_EveryCaseWithTheReferenceHmac_AcceptsTheStream()
    {
        foreach (Case c in s_cases)
        {
            byte[] stream = Encrypt(c);
            Assert.AreEqual(c.StreamHash, Sha256Hex(stream), "The test encryptor disagrees with the reference: " + c.Name);

            using var run = new Run();
            using DataIntegrityVerifier verifier = Open(c, run);
            verifier.Append(stream);
            verifier.Complete();

            CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes, c.Name);
        }
    }

    [TestMethod]
    public void Complete_TheStreamOfTheReferenceAsItIs_IsAccepted()
    {
        Case twenty = s_cases.Single(static c => c.Size == 20);
        byte[] stream = Convert.FromHexString(TwentyBytesCfbStream);

        using var run = new Run();
        using DataIntegrityVerifier verifier = Open(twenty, run);
        verifier.Append(stream);
        verifier.Complete();

        CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes);
    }

    [TestMethod]
    public void Append_InPiecesOfAnySize_GivesTheSameDecisionAsOneCall()
    {
        Case c = s_cases[0];
        byte[] stream = Encrypt(c);
        int[] sizes = [1, 7, 4093, 3, 4096, 64];

        using var run = new Run();
        using DataIntegrityVerifier verifier = Open(c, run);
        int position = 0;
        int next = 0;
        while (position < stream.Length)
        {
            int take = Math.Min(sizes[next++ % sizes.Length], stream.Length - position);
            verifier.Append(stream.AsSpan(position, take));
            position += take;
        }

        verifier.Complete();

        CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes);
    }

    [TestMethod]
    public void Complete_AnyBytesAfterTheLastSegment_AreCovered()
    {
        Case c = s_cases.Single(static x => x.Trailing);
        byte[] stream = Encrypt(c);
        byte[] withoutTrailing = stream[..^s_trailing.Length];

        using var run = new Run();
        using DataIntegrityVerifier verifier = Open(c, run);
        verifier.Append(withoutTrailing);

        CorruptDocumentException exception = Throws<CorruptDocumentException>(verifier.Complete);

        Assert.AreEqual("PS3202", exception.Code.Value);
    }

    // ------------------------------------------------------------------ the decision

    [TestMethod]
    public void DecryptAgile_OneFlippedCiphertextBit_FailsWithPs3202AndPublishesNoBlob()
    {
        foreach (Case c in s_cases.Where(static x => x.Size > 0))
        {
            byte[] stream = Encrypt(c);
            stream[8 + (c.Size / 2)] ^= 0x10;

            using var run = new Run();
            using DataIntegrityVerifier verifier = Open(c, run);
            CorruptDocumentException exception = Throws<CorruptDocumentException>(() =>
                EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), Info(c), c.Key, run.Blobs, run.Scope, null, verifier));

            Assert.AreEqual("PS3202", exception.Code.Value, c.Name);
            Assert.AreEqual(0, run.Blobs.Count, c.Name);
            Diagnostic failure = run.Sink.Diagnostics.Single(static d => d.Code.Value == "PS3202");
            Assert.AreEqual(DiagnosticSeverity.Error, failure.Severity, c.Name);
        }
    }

    [TestMethod]
    public void Complete_OneFlippedBitInTheSizeHeaderOrTheTrailingBytes_Fails()
    {
        Case plain = s_cases[0];
        Case trailing = s_cases.Single(static x => x.Trailing);
        byte[] header = Encrypt(plain);
        header[0] ^= 0x01;
        byte[] after = Encrypt(trailing);
        after[^1] ^= 0x80;

        foreach ((Case c, byte[] stream) in new[] { (plain, header), (trailing, after) })
        {
            using var run = new Run();
            using DataIntegrityVerifier verifier = Open(c, run);
            verifier.Append(stream);

            CorruptDocumentException exception = Throws<CorruptDocumentException>(verifier.Complete);

            Assert.AreEqual("PS3202", exception.Code.Value, c.Name);
        }
    }

    [TestMethod]
    public void Complete_OneFlippedBitOfTheEncryptedHmacValue_FailsWithPs3202()
    {
        foreach (Case c in s_cases)
        {
            byte[] stream = Encrypt(c);
            using var run = new Run();
            using DataIntegrityVerifier verifier = Open(c, run, Info(c, hmacValue: FlipBit(c.EncryptedHmacValue, 0, 0)));
            verifier.Append(stream);

            CorruptDocumentException exception = Throws<CorruptDocumentException>(verifier.Complete);

            Assert.AreEqual("PS3202", exception.Code.Value, c.Name);
        }
    }

    [TestMethod]
    public void Complete_OneFlippedBitOfTheEncryptedHmacKey_FailsWithPs3202()
    {
        foreach (Case c in s_cases)
        {
            byte[] stream = Encrypt(c);
            using var run = new Run();
            using DataIntegrityVerifier verifier = Open(c, run, Info(c, hmacKey: FlipBit(c.EncryptedHmacKey, 0, 3)));
            verifier.Append(stream);

            CorruptDocumentException exception = Throws<CorruptDocumentException>(verifier.Complete);

            Assert.AreEqual("PS3202", exception.Code.Value, c.Name);
        }
    }

    [TestMethod]
    public void Complete_AHmacValueOfAnotherPackage_FailsWithPs3202()
    {
        Case c = s_cases[0];
        Case other = s_cases[6];
        using var run = new Run();
        using DataIntegrityVerifier verifier = Open(c, run, Info(c, hmacValue: other.EncryptedHmacValue));
        verifier.Append(Encrypt(c));

        CorruptDocumentException exception = Throws<CorruptDocumentException>(verifier.Complete);

        Assert.AreEqual("PS3202", exception.Code.Value);
    }

    [TestMethod]
    public void Complete_AKeyThatIsNotTheKeyOfThePackage_FailsWithPs3202()
    {
        Case c = s_cases[0];
        byte[] wrongKey = [.. c.Key];
        wrongKey[31] ^= 1;
        using var run = new Run();
        using DataIntegrityVerifier verifier = DataIntegrityVerifier.Create(Info(c), wrongKey, run.Scope) ?? throw new AssertFailedException("The verifier is missing.");
        verifier.Append(Encrypt(c));

        CorruptDocumentException exception = Throws<CorruptDocumentException>(verifier.Complete);

        Assert.AreEqual("PS3202", exception.Code.Value);
    }

    [TestMethod]
    public void Complete_AllowIntegrityFailure_ReportsPs3202AsAWarningAndAccepts()
    {
        Case c = s_cases[0];
        byte[] stream = Encrypt(c);
        stream[100] ^= 0x01;

        using var run = new Run();
        using DataIntegrityVerifier verifier = Open(c, run, allow: true);
        BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), Info(c), c.Key, run.Blobs, run.Scope, null, verifier);

        Diagnostic warning = run.Sink.Diagnostics.Single(static d => d.Code.Value == "PS3202");
        Assert.AreEqual(DiagnosticSeverity.Warning, warning.Severity);
        Assert.AreEqual("EncryptedPackage", warning.Location?.PartName);
        Assert.AreEqual(1, run.Blobs.Count);
        Assert.AreEqual(c.Size, run.Blobs.Get(id).Length);
    }

    [TestMethod]
    public void Complete_AllowIntegrityFailureWithAGoodPackage_ReportsNothing()
    {
        Case c = s_cases[2];
        using var run = new Run();
        using DataIntegrityVerifier verifier = Open(c, run, allow: true);
        _ = EncryptedPackageReader.DecryptAgile(new MemoryStream(Encrypt(c)), Info(c), c.Key, run.Blobs, run.Scope, null, verifier);

        CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes);
    }

    [TestMethod]
    public void DecryptAgile_AGoodPackage_IsAcceptedAndItsBlobIsPublished()
    {
        foreach (Case c in s_cases)
        {
            using var run = new Run();
            using DataIntegrityVerifier verifier = Open(c, run);

            BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(Encrypt(c)), Info(c), c.Key, run.Blobs, run.Scope, null, verifier);

            Assert.AreEqual(c.Size, run.Blobs.Get(id).Length, c.Name);
            Assert.AreEqual(1, run.Blobs.Count, c.Name);
        }
    }

    // ------------------------------------------------------------------ no data integrity

    [TestMethod]
    public void Create_NoDataIntegrity_ReportsPs3209AsAWarningAndReturnsNoVerifier()
    {
        Case c = s_cases[1];
        using var run = new Run();

        var verifier = DataIntegrityVerifier.Create(Info(c, withIntegrity: false), c.Key, run.Scope);

        Assert.IsNull(verifier);
        Diagnostic warning = run.Sink.Diagnostics.Single();
        Assert.AreEqual("PS3209", warning.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, warning.Severity);
    }

    [TestMethod]
    public void DecryptAgile_NoDataIntegrity_LoadsThePackageWithPs3209()
    {
        Case c = s_cases[1];
        byte[] stream = Encrypt(c);
        stream[100] ^= 0x01;

        using var run = new Run();
        AgileEncryptionInfo info = Info(c, withIntegrity: false);
        using var verifier = DataIntegrityVerifier.Create(info, c.Key, run.Scope);
        BlobId id = EncryptedPackageReader.DecryptAgile(new MemoryStream(stream), info, c.Key, run.Blobs, run.Scope, null, verifier);

        Assert.AreEqual(1, run.Codes.Length);
        Assert.AreEqual("PS3209", run.Codes[0]);
        Assert.AreEqual(c.Size, run.Blobs.Get(id).Length);
    }

    // ------------------------------------------------------------------ misuse and damaged descriptors

    [TestMethod]
    public void Complete_AfterTheDecision_NothingMoreIsAccepted()
    {
        Case c = s_cases[1];
        using var run = new Run();
        using DataIntegrityVerifier verifier = Open(c, run);
        verifier.Append(Encrypt(c));
        verifier.Complete();

        _ = Throws<ObjectDisposedException>(() => verifier.Append(new byte[1]));
        _ = Throws<ObjectDisposedException>(verifier.Complete);
    }

    [TestMethod]
    public void Complete_AfterAFailedDecision_NothingMoreIsAccepted()
    {
        Case c = s_cases[1];
        using var run = new Run();
        using DataIntegrityVerifier verifier = Open(c, run);
        verifier.Append(Encrypt(c).AsSpan(0, 100));
        _ = Throws<CorruptDocumentException>(verifier.Complete);

        _ = Throws<ObjectDisposedException>(() => verifier.Append(new byte[1]));
    }

    [TestMethod]
    public void Create_ArgumentsOutOfOrder_AreRejected()
    {
        Case c = s_cases[1];
        using var run = new Run();

        _ = Throws<ArgumentNullException>(() => DataIntegrityVerifier.Create(null!, c.Key, run.Scope));
        _ = Throws<ArgumentNullException>(() => DataIntegrityVerifier.Create(Info(c), c.Key, null!));
        _ = Throws<ArgumentException>(() => DataIntegrityVerifier.Create(Info(c), s_key256, run.Scope));
    }

    [TestMethod]
    public void Create_ACipherThatIsNotSupported_IsPs3207()
    {
        Case c = s_cases[1];
        using var run = new Run();

        UnsupportedFormatException exception = Throws<UnsupportedFormatException>(() => DataIntegrityVerifier.Create(Info(c, cipher: EncryptionCipherAlgorithm.Rc2), c.Key, run.Scope));

        Assert.AreEqual("PS3207", exception.Code.Value);
    }

    [TestMethod]
    public void Create_ThreeDesKeyData_IsAcceptedAndABlockSizeOfAnotherCipherIsDamaged()
    {
        foreach (Case c in s_cases.Where(static x => x.Cipher != EncryptionCipherAlgorithm.Aes))
        {
            using var run = new Run();
            using DataIntegrityVerifier verifier = Open(c, run);
            Assert.AreEqual(8, Info(c).KeyData.BlockSize, c.Name);

            CorruptDocumentException aesBlock = Throws<CorruptDocumentException>(() => DataIntegrityVerifier.Create(Info(c, blockSize: 16), c.Key, run.Scope));
            CorruptDocumentException wrongKey = Throws<CorruptDocumentException>(() => DataIntegrityVerifier.Create(Info(c, cipher: c.Cipher == EncryptionCipherAlgorithm.TripleDes ? EncryptionCipherAlgorithm.TripleDes112 : EncryptionCipherAlgorithm.TripleDes), c.Key, run.Scope));

            Assert.AreEqual("PS3208", aesBlock.Code.Value, c.Name);
            Assert.AreEqual("PS3208", wrongKey.Code.Value, c.Name);
        }
    }

    [TestMethod]
    public void Create_DamagedValues_ArePs3208()
    {
        Case c = s_cases[1];
        using var run = new Run();
        string shortKey = c.EncryptedHmacKey[..32];
        string ragged = c.EncryptedHmacValue + "00";

        CorruptDocumentException blockSize = Throws<CorruptDocumentException>(() => DataIntegrityVerifier.Create(Info(c, blockSize: 8), c.Key, run.Scope));
        CorruptDocumentException unaligned = Throws<CorruptDocumentException>(() => DataIntegrityVerifier.Create(Info(c, hmacValue: ragged), c.Key, run.Scope));
        CorruptDocumentException shorter = Throws<CorruptDocumentException>(() => DataIntegrityVerifier.Create(Info(c, hmacKey: shortKey), c.Key, run.Scope));
        CorruptDocumentException empty = Throws<CorruptDocumentException>(() => DataIntegrityVerifier.Create(Info(c, hmacValue: string.Empty), c.Key, run.Scope));

        Assert.AreEqual("PS3208", blockSize.Code.Value);
        Assert.AreEqual("PS3208", unaligned.Code.Value);
        Assert.AreEqual("PS3208", shorter.Code.Value);
        Assert.AreEqual("PS3208", empty.Code.Value);
    }

    [TestMethod]
    public void BlockKeys_AreThoseOfTheSpecification()
    {
        CollectionAssert.AreEqual(Convert.FromHexString("5FB2AD010CB9E1F6"), DataIntegrityVerifier.HmacKeyBlockKey.ToArray());
        CollectionAssert.AreEqual(Convert.FromHexString("A0677F02B22C8433"), DataIntegrityVerifier.HmacValueBlockKey.ToArray());
    }
}
