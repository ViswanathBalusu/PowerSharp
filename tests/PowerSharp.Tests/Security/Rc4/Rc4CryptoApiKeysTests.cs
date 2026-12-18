// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Security.Rc4;
using PowerSharp.Testing;
using Rc4Cipher = PowerSharp.Security.Ciphers.Rc4;

namespace PowerSharp.Tests.Security.Rc4;

/// <summary>
/// Tests of <see cref="Rc4CryptoApiKeys"/> and <see cref="Rc4PasswordVerifier"/> (T32.02.02, FR-SEC-071, FR-SEC-072, FR-SEC-073, FR-SEC-232): the
/// password hash <c>H0</c>, the key of a block for 40-, 56-, 64-, 96- and 128-bit sessions with the 40-bit zero extension, and the verifier with its single
/// RC4 stream. The expected values are literals computed by an independent Python program (hashlib and a separate RC4, which reproduces RFC 6229) that
/// follows [MS-OFFCRYPTO] 2.3.5.2 and 2.3.5.5 (<c>H0 = SHA-1(salt + password)</c>, <c>Hfinal = SHA-1(H0 + block)</c>, no iteration), with ASCII, non-ASCII
/// and non-BMP passwords. No PowerPoint 2003 file is in the repository, so there is no file from Office to check against; see the report of the task.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-071")]
[Requirement("FR-SEC-072")]
[Requirement("FR-SEC-073")]
[Requirement("FR-SEC-232")]
public sealed class Rc4CryptoApiKeysTests
{
    private const string Salt = "101112131415161718191a1b1c1d1e1f";

    private static readonly string[] s_ps3201 = ["PS3201"];

    private sealed record Vector(
        string Name,
        string Password,
        string Wrong,
        int KeyBits,
        string BaseHash,
        string[] Keys,
        string EncryptedVerifier,
        string EncryptedVerifierHash,
        string Block7Ciphertext);

    // The blocks of Keys: 0, 1, 2, 0x12345678 and 0xFFFFFFFF.
    private static readonly uint[] s_blocks = [0, 1, 2, 0x12345678, 0xFFFFFFFF];

    private static readonly Vector[] s_vectors =
    [
        new(
            "40bit", "password", "Password", 40,
            "ab93f059b3e6919d6f6e5edc93df93b4d9005e2e",
            [
                "ec5162a1bb0000000000000000000000",
                "39eb6fe0ad0000000000000000000000",
                "b795784ec50000000000000000000000",
                "7a38a909920000000000000000000000",
                "999a73358b0000000000000000000000",
            ],
            "de0af6f60f0eb37e2d59df2476831d16",
            "4d71d47a322a3b4d896bd092e9e11da84e87acce",
            "51e4ccd9570e04a1cfa6b38615f9c9b8d0a9ecd0e488a4a6085e6b154aa8e3590f614679ade62a20"),
        new(
            "128bit", "password", "passwor", 128,
            "ab93f059b3e6919d6f6e5edc93df93b4d9005e2e",
            [
                "ec5162a1bb0a2da441eedf5ffda1342a",
                "39eb6fe0ad1136962ef20977b3f98b91",
                "b795784ec5b9123df2c4b9ae4d32821e",
                "7a38a90992ac5bf6a446d7bc75f0e225",
                "999a73358b30603393b8099fffd959f1",
            ],
            "db06680086b35bb9c4c2096b95f1cc4a",
            "83385eb7386a00484d363a454a75004c6ff78b06",
            "85f953cbccca8d9bc504bd11b95cdabad696c984153aa4cc42a4a7494be3dacf697e7d7083698655"),
        new(
            "56bit-nonbmp", "p\u00e4ssw\u00f6rd\u20ac\U0001d11e", "p\u00e4ssw\u00f6rd\u20ac", 56,
            "7e10292e113a04e066ea58039f5a795dc86b66d4",
            [
                "d040c4bf46b476",
                "de2b1a3f2a5d6c",
                "07f28acc76c278",
                "d9924f0419e4be",
                "ff4b03b7d9b9c0",
            ],
            "0c116526dd7c95a50c7af13f8b3ba0f4",
            "89b4ac4ce4780524abd1d7ee7bb0a84e2b7b3303",
            "297e1e177929e19f7cfb6f4af566d8d73fbde2955d2a51e5217e540bcbfac9316bed3fc52e73f03c"),
        new(
            "64bit", "a", "b", 64,
            "23294d2e2e748965f1ba5d946db50a5c04cade04",
            [
                "3d795629d95d05f8",
                "db2c81595aa01540",
                "70c02522fb4fc4a1",
                "4866ef4829ab874d",
                "cea0cb8c301ef2d7",
            ],
            "c97efe88f5c74987ec4abccd0a05bbb0",
            "65b29e028cbc8069c712591d776f4647bb3383bf",
            "d5e3d17a16396048aceb4173e381ca000281fb00ca18b424aaa51d53f996d7cb7d987ff6f342b8d4"),
        new(
            "96bit", "Secret1", "secret1", 96,
            "edd7cc501e9206732d4d4b04aa57bef767971e87",
            [
                "72d3cf0e0129991313fb529e",
                "b0f431cb76a1c204b17c0dfb",
                "6819b2038fa445421e8a317b",
                "c607797cda571f9ef1daf9e2",
                "d963e7043bb473a336daf4df",
            ],
            "ea01dcc171819a81d83edc223e35264b",
            "b67943a43efd176075e1ca0cc0f02204e6c7108a",
            "3b2ac3de194ef21485dc8e1b034e283b68dae81a474661feee83b9302efc7ee48d93b03a7306eeb5"),
    ];

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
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

    // The session of a vector as the reader would have made it; a vector of 40 bits is written with KeySize 0 half of the time, in the tests that care.
    private static CryptSessionInfo SessionOf(Vector vector, int? keySizeInFile = null, byte[]? encryptedHash = null)
    {
        return new CryptSessionInfo(
            new EncryptionVersion(3, 2, 0x04),
            0x04,
            0x6801,
            0x8004,
            keySizeInFile ?? vector.KeyBits,
            1,
            "Microsoft Enhanced Cryptographic Provider v1.0",
            [.. Hex(Salt)],
            [.. Hex(vector.EncryptedVerifier)],
            20,
            [.. encryptedHash ?? Hex(vector.EncryptedVerifierHash)]);
    }

    // ---- derivation against the reference ----

    [TestMethod]
    public void DeriveBaseHash_MatchesTheReferenceForEveryCase()
    {
        foreach (Vector vector in s_vectors)
        {
            byte[] hash = Rc4CryptoApiKeys.DeriveBaseHash(Hex(Salt), vector.Password);

            CollectionAssert.AreEqual(Hex(vector.BaseHash), hash, vector.Name);
        }
    }

    [TestMethod]
    public void DeriveKey_MatchesTheReferenceForEveryBlockAndKeySize()
    {
        foreach (Vector vector in s_vectors)
        {
            for (int i = 0; i < s_blocks.Length; i++)
            {
                byte[] key = Rc4CryptoApiKeys.DeriveKey(Hex(vector.BaseHash), s_blocks[i], vector.KeyBits);

                CollectionAssert.AreEqual(Hex(vector.Keys[i]), key, $"{vector.Name} block {s_blocks[i]}");
            }
        }
    }

    [TestMethod]
    public void DeriveKey_ExtendsA40BitKeyWithElevenZeroBytes_AndTakesWholeBytesOtherwise()
    {
        byte[] baseHash = Hex(s_vectors[0].BaseHash);

        byte[] extended = Rc4CryptoApiKeys.DeriveKey(baseHash, 0, 40);
        byte[] full = Rc4CryptoApiKeys.DeriveKey(baseHash, 0, 128);
        byte[] fortyOne = Rc4CryptoApiKeys.DeriveKey(baseHash, 0, 48);

        Assert.AreEqual(16, extended.Length);
        CollectionAssert.AreEqual(full[..5], extended[..5]);
        CollectionAssert.AreEqual(new byte[11], extended[5..]);
        Assert.AreEqual(16, full.Length);
        Assert.AreEqual(6, fortyOne.Length);
        CollectionAssert.AreEqual(full[..6], fortyOne);
        Assert.AreEqual(16, Rc4CryptoApiKeys.KeyLength(40));
        Assert.AreEqual(7, Rc4CryptoApiKeys.KeyLength(56));
        Assert.AreEqual(16, Rc4CryptoApiKeys.KeyLength(128));
    }

    [TestMethod]
    public void DeriveKey_IntoABuffer_ClearsWhatWasThere()
    {
        byte[] baseHash = Hex(s_vectors[0].BaseHash);
        byte[] buffer = new byte[16];
        Array.Fill(buffer, (byte)0xEE);

        Rc4CryptoApiKeys.DeriveKey(baseHash, 0, 40, buffer);

        CollectionAssert.AreEqual(Hex(s_vectors[0].Keys[0]), buffer);
    }

    [TestMethod]
    public void DeriveKey_RejectsBadArguments()
    {
        byte[] baseHash = Hex(s_vectors[0].BaseHash);

        Assert.ThrowsExactly<ArgumentException>(() => Rc4CryptoApiKeys.DeriveKey(baseHash.AsSpan(0, 19), 0, 128));
        Assert.ThrowsExactly<ArgumentException>(() => Rc4CryptoApiKeys.DeriveKey(baseHash, 0, 128, new byte[15]));
        foreach (int bits in new[] { 0, 32, 39, 44, 136, 256 })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Rc4CryptoApiKeys.KeyLength(bits), bits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void DeriveKey_DecryptsTheDataOfAPersistObject()
    {
        byte[] plain = Enumerable.Range(0, 40).Select(static i => (byte)((i * 7) + 3)).ToArray();
        foreach (Vector vector in s_vectors)
        {
            byte[] key = Rc4CryptoApiKeys.DeriveKey(Hex(vector.BaseHash), 7, vector.KeyBits);
            byte[] data = Hex(vector.Block7Ciphertext);

            Rc4Cipher.Transform(key, data, data);

            CollectionAssert.AreEqual(plain, data, vector.Name);
        }
    }

    // ---- verifier ----

    [TestMethod]
    public void VerifyKey_AcceptsTheKeyOfBlockZeroOnly()
    {
        foreach (Vector vector in s_vectors)
        {
            CryptSessionInfo session = SessionOf(vector);

            Assert.IsTrue(Rc4CryptoApiKeys.VerifyKey(session, Hex(vector.Keys[0])), vector.Name);
            Assert.IsFalse(Rc4CryptoApiKeys.VerifyKey(session, Hex(vector.Keys[1])), vector.Name);
        }
    }

    [TestMethod]
    public void VerifyKey_RejectsAnyChangeOfTheEncryptedHash()
    {
        Vector vector = s_vectors[1];
        for (int index = 0; index < 20; index++)
        {
            byte[] hash = Hex(vector.EncryptedVerifierHash);
            hash[index] ^= 0x01;

            Assert.IsFalse(Rc4CryptoApiKeys.VerifyKey(SessionOf(vector, encryptedHash: hash), Hex(vector.Keys[0])), $"byte {index}");
        }
    }

    [TestMethod]
    public void VerifyKey_DecryptsTheVerifierAndItsHashWithOneStream()
    {
        // The verifier of the vectors is 0xA0..0xAF, whose SHA-1 is the literal below (from the reference program). A hash that was encrypted with a restarted stream (the mistake that 2.3.5.6 warns about) must be
        // rejected, so the verifier must not restart its stream between the verifier and the hash.
        Vector vector = s_vectors[1];
        byte[] key = Hex(vector.Keys[0]);
        byte[] verifierHash = Hex("1ce1c58c3e813e9250abc20b5445245a54b425db");
        byte[] restartedHash = new byte[20];
        Rc4Cipher.Transform(key, verifierHash, restartedHash);

        Assert.IsTrue(Rc4CryptoApiKeys.VerifyKey(SessionOf(vector), key));
        Assert.IsFalse(Rc4CryptoApiKeys.VerifyKey(SessionOf(vector, encryptedHash: restartedHash), key));
    }

    [TestMethod]
    public void TryUnlock_ReturnsTheBaseHashForTheRightPasswordAndNullForOthers()
    {
        foreach (Vector vector in s_vectors)
        {
            CryptSessionInfo session = SessionOf(vector);

            byte[]? accepted = Rc4CryptoApiKeys.TryUnlock(session, vector.Password);
            byte[]? rejected = Rc4CryptoApiKeys.TryUnlock(session, vector.Wrong);

            Assert.IsNotNull(accepted, vector.Name);
            CollectionAssert.AreEqual(Hex(vector.BaseHash), accepted, vector.Name);
            Assert.IsNull(rejected, vector.Name);
        }
    }

    [TestMethod]
    public void TryUnlock_ReadsAKeySizeOfZeroAs40Bits()
    {
        Vector vector = s_vectors[0];
        CryptSessionInfo session = SessionOf(vector, keySizeInFile: 0);

        Assert.AreEqual(40, session.KeyBits);
        Assert.IsNotNull(Rc4CryptoApiKeys.TryUnlock(session, vector.Password));
        Assert.IsNull(Rc4CryptoApiKeys.TryUnlock(session, vector.Wrong));
    }

    [TestMethod]
    public void TryUnlock_DoesNotAcceptTheWrongKeySize()
    {
        // The 40-bit vector read as a 128-bit session derives another key, so the verifier rejects the right password.
        Vector vector = s_vectors[0];

        Assert.IsNull(Rc4CryptoApiKeys.TryUnlock(SessionOf(vector, keySizeInFile: 128), vector.Password));
    }

    [TestMethod]
    public void Verifier_AcceptsTheRightPassword_AndDerivesTheKeysOfBlocks()
    {
        foreach (Vector vector in s_vectors)
        {
            using var run = new Run();
            using var verifier = new Rc4PasswordVerifier(SessionOf(vector), run.Scope);
            using var wrong = SecretValue.FromChars(vector.Wrong);
            using var right = SecretValue.FromChars(vector.Password);

            Assert.IsFalse(verifier.Verify(wrong), vector.Name);
            Assert.IsFalse(verifier.IsUnlocked);
            Assert.IsTrue(verifier.Verify(right), vector.Name);
            Assert.IsTrue(verifier.IsUnlocked);
            Assert.AreEqual(vector.KeyBits, verifier.KeyBits);

            for (int i = 0; i < s_blocks.Length; i++)
            {
                byte[] key = new byte[Rc4CryptoApiKeys.KeyLength(vector.KeyBits)];
                verifier.DeriveKey(s_blocks[i], key);
                CollectionAssert.AreEqual(Hex(vector.Keys[i]), key, $"{vector.Name} block {s_blocks[i]}");
            }
        }
    }

    [TestMethod]
    public void Verifier_ReportsWeakEncryptionWhenOpened()
    {
        using var run = new Run();
        using var verifier = new Rc4PasswordVerifier(SessionOf(s_vectors[1]), run.Scope);

        CollectionAssert.AreEqual(s_ps3201, run.Codes);
    }

    [TestMethod]
    public void Verifier_ForgetsTheKeyAfterAWrongPassword_AndAfterDispose()
    {
        using var run = new Run();
        Vector vector = s_vectors[1];
        var verifier = new Rc4PasswordVerifier(SessionOf(vector), run.Scope);
        using var right = SecretValue.FromChars(vector.Password);
        using var wrong = SecretValue.FromChars(vector.Wrong);
        byte[] key = new byte[16];
        Assert.IsTrue(verifier.Verify(right));

        Assert.IsFalse(verifier.Verify(wrong));
        Assert.ThrowsExactly<InvalidOperationException>(() => verifier.DeriveKey(0, key));
        Assert.IsTrue(verifier.Verify(right));
        verifier.Dispose();

        Assert.IsFalse(verifier.IsUnlocked);
        Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.DeriveKey(0, new byte[16]));
        Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.Verify(right));
    }

    [TestMethod]
    public void Verifier_RejectsADisposedPasswordAndNullArguments()
    {
        using var run = new Run();
        using var verifier = new Rc4PasswordVerifier(SessionOf(s_vectors[0]), run.Scope);
        var disposed = SecretValue.FromChars("password");
        disposed.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.Verify(disposed));
        Assert.ThrowsExactly<ArgumentNullException>(() => verifier.Verify(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new Rc4PasswordVerifier(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new Rc4PasswordVerifier(SessionOf(s_vectors[0]), null!));
    }

    [TestMethod]
    public void SessionOfTheReader_UnlocksWithTheVector()
    {
        // The reader and the key derivation agree on the session: a body that the reader parsed unlocks with the password of the vector.
        Vector vector = s_vectors[0];
        byte[] csp = System.Text.Encoding.Unicode.GetBytes("Microsoft Enhanced Cryptographic Provider v1.0\0");
        byte[] body = new byte[12 + 32 + csp.Length + 60];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(body, 2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2), 2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), 0x04);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8), (uint)(32 + csp.Length));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(12), 0x04);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(20), 0x6801);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(24), 0x8004);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(28), 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(32), 1);
        csp.CopyTo(body, 12 + 32);
        int offset = 12 + 32 + csp.Length;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(offset), 16);
        Hex(Salt).CopyTo(body, offset + 4);
        Hex(vector.EncryptedVerifier).CopyTo(body, offset + 20);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(offset + 36), 20);
        Hex(vector.EncryptedVerifierHash).CopyTo(body, offset + 40);

        CryptSessionReadResult result = CryptSessionReader.TryRead(body);

        Assert.IsNotNull(result.Session);
        Assert.AreEqual(40, result.Session.KeyBits);
        Assert.IsNotNull(Rc4CryptoApiKeys.TryUnlock(result.Session, vector.Password));
        Assert.IsNull(Rc4CryptoApiKeys.TryUnlock(result.Session, vector.Wrong));
    }
}
