// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests of <see cref="StandardKeyDerivation"/>, <see cref="StandardPasswordVerifier"/> and the standard path of <see cref="OoxmlEncryptionServices"/>
/// (T32.01.03, FR-SEC-041, FR-SEC-042, FR-SEC-044, FR-SEC-232). The expected values are literals computed by an independent implementation of
/// [MS-OFFCRYPTO] 2.3.4.7 and 2.3.4.9 in Python (hashlib and the <c>cryptography</c> package, a separate program that shares no code with the library) for
/// AES-128, AES-192 and AES-256, with ASCII, non-ASCII and non-BMP passwords. No PowerPoint 2007 file is in the repository; see the report of the task.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-041")]
[Requirement("FR-SEC-042")]
[Requirement("FR-SEC-044")]
[Requirement("FR-SEC-232")]
public sealed class StandardKeyDerivationTests
{
    private const uint AlgAes128 = 0x660E;
    private const uint AlgSha1 = 0x8004;

    private static readonly string[] s_ps3201 = ["PS3201"];

    private sealed record StandardVector(
        string Name,
        string Password,
        string Wrong,
        int KeyBits,
        string Salt,
        string FinalHash,
        string Key,
        string EncryptedVerifier,
        string EncryptedVerifierHash);
    private static readonly StandardVector[] s_standard =
    [
        new(
            "aes128", "Password1234_", "Password1234-", 128,
            "00050a0f14191e23282d32373c41464b",
            "2dfa690b6d383d9cee5c4cf3dcbdf7e795bad60d",
            "2a7c612737b84dd7041d2b23acf2430e",
            "2dafb482c5116cd7bed6ff8c4f244a93",
            "33781cb25f6308af11599b3a02cdb7ada48616d8124fc8f4ef2681e9f4858573"),
        new(
            "aes192", "Pa55w0rd-\u00dcn\u00efcode", "Pa55w0rd", 192,
            "30353a3f44494e53585d62676c71767b",
            "86082850d11b6cf7f94695960d1b58dc07721219",
            "27bbecda131269a704eb62d49724a02aaf70b5472c1db48e",
            "7a4c366e57a68e1f03cb437b4c789a3b",
            "d018ca9db547dd9fb2b4569b7445a16dd32f35587c8a8d7d90febfccb47f8d29"),
        new(
            "aes256", "k\U0001d11e", "k", 256,
            "70757a7f84898e93989da2a7acb1b6bb",
            "cd10bdb7f53fb699c683e98de13c821c432a6149",
            "8e3da69e52e53b5a5738248eee03c70b892234fde1f19211e791861f4ff132f6",
            "0acc4b7a9a8afed545e969962cd5804a",
            "c5d4114caaf97c578b0404b6bb30c58f74d2e7119ca908eb96a849ae60d7b1fc"),
    ];

    private sealed class Run : IDisposable
    {
        public Run(CancellationToken cancellation = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text);
    }

    private static uint AlgIdOf(int keyBits)
    {
        return keyBits switch { 128 => 0x660E, 192 => 0x660F, _ => 0x6610 };
    }

    // The standard EncryptionInfo stream: version 4.2, flags fCryptoAPI | fAES, the header with a CSP name, and the verifier.
    private static byte[] DescriptorOf(StandardVector vector, uint? algId = null, uint hashId = AlgSha1, uint? keySize = null)
    {
        byte[] csp = Encoding.Unicode.GetBytes("Microsoft Enhanced RSA and AES Cryptographic Provider\0");
        int headerSize = 32 + csp.Length;
        byte[] bytes = new byte[12 + headerSize + 4 + 16 + 16 + 4 + 32];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 0x24);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), (uint)headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 0x24);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), algId ?? AlgIdOf(vector.KeyBits));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), hashId);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), keySize ?? (uint)vector.KeyBits);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(32), 0x18);
        csp.CopyTo(bytes, 12 + 32);
        int offset = 12 + headerSize;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), 16);
        Hex(vector.Salt).CopyTo(bytes, offset + 4);
        Hex(vector.EncryptedVerifier).CopyTo(bytes, offset + 20);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 36), 20);
        Hex(vector.EncryptedVerifierHash).CopyTo(bytes, offset + 40);
        return bytes;
    }

    private static StandardEncryptionInfo InfoOf(StandardVector vector, Run run, uint? algId = null, uint hashId = AlgSha1, uint? keySize = null)
    {
        EncryptionInfoReadResult result = EncryptionInfoReader.Read(DescriptorOf(vector, algId, hashId, keySize), run.Scope);
        return result.Standard!;
    }

    private static byte[] ContainerOf(byte[] descriptor)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", descriptor);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        return builder.Build();
    }

    // ---- derivation against the reference ----

    [TestMethod]
    public void DeriveFinalHash_MatchesTheReferenceForEveryCase()
    {
        foreach (StandardVector vector in s_standard)
        {
            using var run = new Run();

            byte[] hash = StandardKeyDerivation.DeriveFinalHash(Hex(vector.Salt), vector.Password, 0, run.Scope);

            CollectionAssert.AreEqual(Hex(vector.FinalHash), hash, vector.Name);
        }
    }

    [TestMethod]
    public void DeriveFinalHash_BlockNumberIsPartOfTheHash()
    {
        StandardVector vector = s_standard[0];
        using var run = new Run();

        byte[] block0 = StandardKeyDerivation.DeriveFinalHash(Hex(vector.Salt), vector.Password, 0, run.Scope);
        byte[] block1 = StandardKeyDerivation.DeriveFinalHash(Hex(vector.Salt), vector.Password, 1, run.Scope);

        CollectionAssert.AreNotEqual(block0, block1);
    }

    [TestMethod]
    public void DeriveKey_MatchesTheReferenceForEveryKeySize()
    {
        foreach (StandardVector vector in s_standard)
        {
            byte[] key = StandardKeyDerivation.DeriveKey(Hex(vector.FinalHash), vector.KeyBits);

            Assert.HasCount(vector.KeyBits / 8, key);
            CollectionAssert.AreEqual(Hex(vector.Key), key, vector.Name);
        }
    }

    [TestMethod]
    public void DeriveKey_RejectsAWrongHashLengthAndKeySize()
    {
        Assert.ThrowsExactly<ArgumentException>(() => StandardKeyDerivation.DeriveKey(new byte[19], 128));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardKeyDerivation.DeriveKey(new byte[20], 64));
    }

    [TestMethod]
    public void VerifyKey_AcceptsTheRightKeyOnly()
    {
        foreach (StandardVector vector in s_standard)
        {
            using var run = new Run();
            StandardEncryptionInfo info = InfoOf(vector, run);
            byte[] wrong = Hex(vector.Key);
            wrong[0] ^= 0x80;

            Assert.IsTrue(StandardKeyDerivation.VerifyKey(info, Hex(vector.Key)), vector.Name);
            Assert.IsFalse(StandardKeyDerivation.VerifyKey(info, wrong), vector.Name + " wrong");
        }
    }

    [TestMethod]
    public void TryUnlock_RightPassword_ReturnsTheKeyOfTheReference_AndWrongPasswordNull()
    {
        foreach (StandardVector vector in s_standard)
        {
            using var run = new Run();
            StandardEncryptionInfo info = InfoOf(vector, run);

            byte[]? key = StandardKeyDerivation.TryUnlock(info, vector.Password, run.Scope);

            Assert.IsNotNull(key, vector.Name);
            CollectionAssert.AreEqual(Hex(vector.Key), key, vector.Name);
            Assert.IsNull(StandardKeyDerivation.TryUnlock(info, vector.Wrong, run.Scope), vector.Name + " wrong");
        }
    }

    [TestMethod]
    public void TryUnlock_AlgIdZeroMeansAes128()
    {
        StandardVector vector = s_standard.Single(static v => v.KeyBits == 128);
        using var run = new Run();
        StandardEncryptionInfo info = InfoOf(vector, run, algId: 0, hashId: 0);

        byte[]? key = StandardKeyDerivation.TryUnlock(info, vector.Password, run.Scope);

        Assert.IsNotNull(key);
        CollectionAssert.AreEqual(Hex(vector.Key), key);
    }

    [TestMethod]
    public void TryUnlock_UnsupportedCipherOrHash_RaisesPs3207()
    {
        StandardVector vector = s_standard[0];
        (string Name, uint AlgId, uint HashId)[] cases =
        [
            ("RC4", 0x6801, AlgSha1),
            ("3DES", 0x6603, AlgSha1),
            ("MD5", AlgAes128, 0x8003),
        ];

        foreach ((string name, uint algId, uint hashId) in cases)
        {
            using var run = new Run();
            StandardEncryptionInfo info = InfoOf(vector, run, algId, hashId, keySize: 128);

            UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
                () => StandardKeyDerivation.TryUnlock(info, vector.Password, run.Scope), name);

            Assert.AreEqual("PS3207", exception.Code.Value, name);
            Assert.Contains("PS3207", run.Codes, name);
        }
    }

    [TestMethod]
    public void DeriveFinalHash_Cancelled_StopsWithOperationCanceled()
    {
        StandardVector vector = s_standard[0];
        using var cancellation = new CancellationTokenSource();
        using var run = new Run(cancellation.Token);
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => StandardKeyDerivation.DeriveFinalHash(Hex(vector.Salt), vector.Password, 0, run.Scope));
    }

    // ---- verifier, PS3201 and the services ----

    [TestMethod]
    public void Verifier_ReportsPs3201OnOpen_AcceptsTheRightPasswordAndZeroesItsKey()
    {
        StandardVector vector = s_standard[1];
        using var run = new Run();
        using var right = SecretValue.FromChars(vector.Password);
        using var wrong = SecretValue.FromChars(vector.Wrong);
        StandardEncryptionInfo info = InfoOf(vector, run);

        var verifier = new StandardPasswordVerifier(info, run.Scope);

        CollectionAssert.AreEqual(s_ps3201, run.Codes);
        Assert.AreEqual(DiagnosticSeverity.Info, run.Sink.Diagnostics[0].Severity);
        Assert.IsTrue(verifier.PackageKey.IsEmpty);
        Assert.IsTrue(verifier.Verify(right));
        CollectionAssert.AreEqual(Hex(vector.Key), verifier.PackageKey.ToArray());
        ReadOnlySpan<byte> held = verifier.PackageKey;
        Assert.IsFalse(verifier.Verify(wrong));
        Assert.IsTrue(verifier.PackageKey.IsEmpty);
        CollectionAssert.AreEqual(new byte[24], held.ToArray(), "The key of the earlier password was cleared.");
        Assert.IsTrue(verifier.Verify(right));
        held = verifier.PackageKey;
        verifier.Dispose();
        CollectionAssert.AreEqual(new byte[24], held.ToArray(), "Dispose clears the key.");
        Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.Verify(right));
    }

    [TestMethod]
    public void Verifier_UnsupportedScheme_RaisesPs3207WithoutPs3201()
    {
        StandardVector vector = s_standard[0];
        using var run = new Run();
        StandardEncryptionInfo info = InfoOf(vector, run, algId: 0x6801, keySize: 128);

        Assert.ThrowsExactly<UnsupportedFormatException>(() => new StandardPasswordVerifier(info, run.Scope));

        Assert.DoesNotContain("PS3201", run.Codes);
    }

    [TestMethod]
    public void Verifier_ValidatesItsArguments()
    {
        StandardVector vector = s_standard[0];
        using var run = new Run();
        StandardEncryptionInfo info = InfoOf(vector, run);
        var disposed = SecretValue.FromChars(vector.Password);
        disposed.Dispose();
        using var verifier = new StandardPasswordVerifier(info, run.Scope);

        Assert.ThrowsExactly<ArgumentNullException>(() => new StandardPasswordVerifier(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new StandardPasswordVerifier(info, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => verifier.Verify(null!));
        Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.Verify(disposed));
    }

    [TestMethod]
    public void CheckPassword_BuiltInServices_VerifyStandardContainersOfEveryKeySize()
    {
        foreach (StandardVector vector in s_standard)
        {
            using var run = new Run();
            using var stream = new MemoryStream(ContainerOf(DescriptorOf(vector)), writable: false);

            Assert.IsTrue(SecurityInspector.CheckPassword(stream, run.Scope, null, vector.Password), vector.Name);
            Assert.IsFalse(SecurityInspector.CheckPassword(stream, run.Scope, null, vector.Wrong), vector.Name + " wrong");
            Assert.AreEqual(0, stream.Position);
            Assert.Contains("PS3201", run.Codes, vector.Name + ": loading standard encryption reports PS3201 (FR-SEC-044).");
        }
    }

    [TestMethod]
    public void CheckPassword_StandardWithUnsupportedCipher_RaisesPs3207()
    {
        StandardVector vector = s_standard[0];
        using var run = new Run();
        using var stream = new MemoryStream(ContainerOf(DescriptorOf(vector, algId: 0x6801, keySize: 128)), writable: false);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => SecurityInspector.CheckPassword(stream, run.Scope, null, vector.Password));

        Assert.AreEqual("PS3207", exception.Code.Value);
    }

    [TestMethod]
    public void OpenVerifier_ContainerWithoutEncryptionInfo_IsCorrupt()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        using var run = new Run();
        using var stream = new MemoryStream(builder.Build(), writable: false);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => new OoxmlEncryptionServices().OpenVerifier(new EncryptedContainerInfo(EncryptedContainerScheme.Standard), stream, run.Scope));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }
}
