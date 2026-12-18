// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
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
/// Tests of <see cref="AgileKeyDerivation"/>, <see cref="AgilePasswordVerifier"/> and <see cref="OoxmlEncryptionServices"/> (T32.01.02, FR-SEC-023, FR-SEC-024,
/// FR-SEC-025, FR-SEC-232). The expected values are literals computed by an independent implementation of [MS-OFFCRYPTO] 2.3.4.11 and 2.3.4.13 in Python
/// (hashlib and the <c>cryptography</c> package, a separate program that shares no code with the library): seven cases that cover SHA-1, SHA-256, SHA-384
/// and SHA-512, AES-128, AES-192 and AES-256, CBC and CFB chaining, keys that are cut (SHA-512 to 128 bits) and padded with 0x36 (SHA-1 to 256 bits),
/// non-ASCII passwords and one beyond the basic multilingual plane. No file written by PowerPoint is in the repository; see the report of the task.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-023")]
[Requirement("FR-SEC-024")]
[Requirement("FR-SEC-025")]
[Requirement("FR-SEC-232")]
public sealed class AgileKeyDerivationTests
{
    private const string Ns = "http://schemas.microsoft.com/office/2006/encryption";
    private const string PasswordNs = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";
    private const string CertificateNs = "http://schemas.microsoft.com/office/2006/keyEncryptor/certificate";

    private sealed record AgileVector(
        string Name,
        string Password,
        string Wrong,
        EncryptionHashAlgorithm Hash,
        int HashSize,
        int KeyBits,
        int PackageKeyBits,
        EncryptionCipherChaining Chaining,
        uint Spin,
        string Salt,
        string IteratedHash,
        string KeyForInput,
        string KeyForValue,
        string KeyForKeyValue,
        string EncryptedInput,
        string EncryptedValue,
        string EncryptedKey,
        string PackageKey);
    private static readonly AgileVector[] s_agile =
    [
        new(
            "sha512_aes256_cbc", "Pa55w0rd-\u00dcn\u00efcode", "pa55w0rd-\u00dcn\u00efcode", EncryptionHashAlgorithm.Sha512, 64, 256, 256, EncryptionCipherChaining.Cbc, 100000u,
            "000102030405060708090a0b0c0d0e0f",
            "3f07d70635db1c36d38613ce87a153683872ac1300de407fff32c7cff4c423c36862616b56ad0cc94bacf8b338335fd3ec0a82e8358284e90cf68e923bf78249",
            "6df1bc084a99ba7b804f8dba7802c988289b93fb8a6276f6b936461cd679fea7",
            "359739387e464f930f8dd7e9e35d810722dc63e016637d9c420d4b88d5cd8d71",
            "122d735a6d8c1df21ebcfc2cd27bc32f5205735a6095359d2c808580986350f8",
            "b9450ac291511567158a46129e9d4b12",
            "38cd72486cae49c654b3946d05333a319ed5db2c4def9bbf093230e016b46e25db1f570ed76ef8f446e17f71aa91a2650ae121b3c5852e0121b09345d5507113",
            "c1d367c270f39fc82e3933a8e578ae5ea0af6488f3a0c5f9bb628028562fcd1e",
            "5556535c595a47404d4e4b7471727f786566636c696a17101d1e1b0401020f08"),
        new(
            "sha256_aes256_cbc", "Secret 123", "Secret 124", EncryptionHashAlgorithm.Sha256, 32, 256, 256, EncryptionCipherChaining.Cbc, 100000u,
            "404142434445464748494a4b4c4d4e4f",
            "50848be19fbfdf3c026312866367630fc6ad7c5132a45e40ad1ca144dd2f3b13",
            "4abfa1d6b08fe335789e1f5e03763cf2441f34954c96ee13e820ae51a641b9c8",
            "36431379f13a8cb81002902f43399a938b042e1e7793db07784a22c10420b182",
            "a36c84271a2191fe9ab832bda5461a850c52b68a579c2fb675386647e8c01900",
            "b805aaec5cf811703c1704a7de06d925",
            "823d133b4653010fb2074cb9ca57b30b6a02c49041e7fdc800960d2bdce9cb41",
            "46546f15a3c5c804d404e9ccaafe5cd0d19aeade6c279a584c4d062769cfc863",
            "5556535c595a47404d4e4b7471727f786566636c696a17101d1e1b0401020f08"),
        new(
            "sha1_aes128_cbc", "Password1234_", "Password1234-", EncryptionHashAlgorithm.Sha1, 20, 128, 128, EncryptionCipherChaining.Cbc, 100000u,
            "808182838485868788898a8b8c8d8e8f",
            "33493d49b56d312262f74f7ad2ac307f2caad84a",
            "85d6efa559f87dccd5ca91e3cd469375",
            "a2b383daf9e6260703b434e8987fc02b",
            "fb2e61f2e174b01f1e69bf01e80855bf",
            "94e6790f40bf3bb7ceb0e06cf55e218a",
            "2684d5491044eef2db6e26fa91e6d2b8faa63dca975e7a7555907950fc2770f6",
            "89c6598070a16852d5980761a371b280",
            "5556535c595a47404d4e4b7471727f78"),
        new(
            "sha1_aes256_cbc_pad", "k\U0001d11e", "k", EncryptionHashAlgorithm.Sha1, 20, 256, 256, EncryptionCipherChaining.Cbc, 5000u,
            "c0c1c2c3c4c5c6c7c8c9cacbcccdcecf",
            "d96d497db1bd0eb18923d08c01daf47c76a1ceee",
            "b6489a4ad3127ca7cba801413256ed977dcec1e0363636363636363636363636",
            "5543a708663efb421314abdd35357e1040d74e04363636363636363636363636",
            "243995bfb6ab1d3092fb2e1f7077c2c4058cf8b8363636363636363636363636",
            "7b1ef1db7511f618e1286e6178f48266",
            "5427056e0c6725e4e73a1c3b219a378aa9bdeeabff7a3f40cec93ce0e9647642",
            "32e83dd03886552431e8f9fdeaadfc8ba77b9c9bac6b103f6ba93eaf7ad7d6e4",
            "5556535c595a47404d4e4b7471727f786566636c696a17101d1e1b0401020f08"),
        new(
            "sha384_aes192_cbc", "abc", "abd", EncryptionHashAlgorithm.Sha384, 48, 192, 256, EncryptionCipherChaining.Cbc, 1000u,
            "2122232425262728292a2b2c2d2e2f30",
            "85cff01545025895dc948eabfab81da5de7c7e2f4b3f4767804999a2707ba02a9eac83326629f5fe87736ee647e017e4",
            "c1e0f0e3b8375a3e75010bcdd9c224a88cfb7d385fedea7d",
            "ac16c314cacc76a335ce56bc25f6ffbe22e59fe867db3c05",
            "d269dc18e6e964145bb4f882e2680ccc14859539bd97e8e1",
            "971201c0782c4e773662d1b8a839af3b",
            "158187bfd6d5b529460e75af58fbd24d9ce43eba00dfe93278bc035f861b1de3c03283a8dc0b14d6691148bab5856877",
            "8bca5059000d2eb152d2e130b10679e5d72c900c156f224133f2183f5298dbd1",
            "5556535c595a47404d4e4b7471727f786566636c696a17101d1e1b0401020f08"),
        new(
            "sha512_aes256_cfb", "Cfb-Pass", "Cfb-Pas5", EncryptionHashAlgorithm.Sha512, 64, 256, 256, EncryptionCipherChaining.Cfb, 1000u,
            "333435363738393a3b3c3d3e3f404142",
            "54141259bee0dc604bf52b9638604723195e095f1e0d8d1bbf238c29d3f200e55ab24694d347ccc81885acbdb83dd4e310b5fe5d036564cf8a6f91bce64ba84f",
            "bbb90b19f56df31c83a1b9c0b903a22612971a23be11f56c39d310d4febcb1fb",
            "ab430e750516dbe8928a4dc00e69a9701dd67c008031abb524af8928b7e54958",
            "bd4c2aeb606a3c3507eafd8d589e27604eb1bf3b2e452143e77f82e003c03f2a",
            "823ff385315da467815284af1a24eabb",
            "b77275ea381dcfede518b935e23eec37f709890fb7d0ca66047b7353dcd3c7865e349c00416b4d94b06300285f05f58c80b6be910889bf3e7cbc98cfe185836a",
            "6bc7340a883aaa1d7c022b46f09389015dce14c640cff66d353bc8872122c816",
            "5556535c595a47404d4e4b7471727f786566636c696a17101d1e1b0401020f08"),
        new(
            "sha512_aes128_cbc_pkg128", "tiny", "Tiny", EncryptionHashAlgorithm.Sha512, 64, 128, 128, EncryptionCipherChaining.Cbc, 10u,
            "4445464748494a4b4c4d4e4f50515253",
            "76543dd893f3bef9a271ee35176007486e7dd4f0f0c1c7ef4bc93f4f306f4c90367b450829c2e752df88627c461d20720c54985dab4b4895fe4d9ecf6cc70e20",
            "204dbc579e42a7bfb7d3beb105030b67",
            "61f893512d909b71e527fb6a27b630d7",
            "d9d4a614192ba42a79f1e91999b65151",
            "60096bdce5ee1226e01e03aacfcf6292",
            "f949d932f8da5590610f67dab533c2eb7047ad689440c17fba116bb74e5c8f5d86d28e495479491947aa787d77dd2ab406cbc1589530bd3c9954b1cccaae7dbe",
            "2be3f2099e27cbb5080e9ef45d08117a",
            "5556535c595a47404d4e4b7471727f78"),
    ];


    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null, CancellationToken cancellation = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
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

    private static ImmutableArray<byte> Immutable(string hex)
    {
        return [.. Hex(hex)];
    }

    private static AgileCipherParameters Parameters(
        AgileVector vector,
        int keyBits,
        EncryptionCipherAlgorithm cipher = EncryptionCipherAlgorithm.Aes,
        EncryptionCipherChaining? chaining = null,
        EncryptionHashAlgorithm? hash = null)
    {
        return new AgileCipherParameters(16, 16, keyBits, vector.HashSize, cipher, chaining ?? vector.Chaining, hash ?? vector.Hash, Immutable(vector.Salt));
    }

    private static AgilePasswordKeyEncryptor Encryptor(AgileVector vector, AgileCipherParameters? parameters = null, uint? spin = null)
    {
        return new AgilePasswordKeyEncryptor(
            spin ?? vector.Spin,
            parameters ?? Parameters(vector, vector.KeyBits),
            Immutable(vector.EncryptedInput),
            Immutable(vector.EncryptedValue),
            Immutable(vector.EncryptedKey));
    }

    private static AgileEncryptionInfo Info(AgileVector vector, AgilePasswordKeyEncryptor? encryptor = null, int? packageKeyBits = null)
    {
        return new AgileEncryptionInfo(Parameters(vector, packageKeyBits ?? vector.PackageKeyBits), null, encryptor ?? Encryptor(vector), 0, 0);
    }

    private static string ChainingName(EncryptionCipherChaining chaining)
    {
        return chaining == EncryptionCipherChaining.Cbc ? "ChainingModeCBC" : "ChainingModeCFB";
    }

    private static string HashName(EncryptionHashAlgorithm hash)
    {
        return hash.ToString().ToUpperInvariant();
    }

    // The agile EncryptionInfo stream of a case, as Office lays it out (without dataIntegrity, which is optional).
    private static byte[] DescriptorOf(AgileVector vector)
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + $"<encryption xmlns=\"{Ns}\" xmlns:p=\"{PasswordNs}\" xmlns:c=\"{CertificateNs}\">"
            + $"<keyData saltSize=\"16\" blockSize=\"16\" keyBits=\"{vector.PackageKeyBits}\" hashSize=\"{vector.HashSize}\" cipherAlgorithm=\"AES\" cipherChaining=\"{ChainingName(vector.Chaining)}\" hashAlgorithm=\"{HashName(vector.Hash)}\" saltValue=\"AAECAwQFBgcICQoLDA0ODw==\"/>"
            + $"<keyEncryptors><keyEncryptor uri=\"{PasswordNs}\"><p:encryptedKey spinCount=\"{vector.Spin}\" saltSize=\"16\" blockSize=\"16\" keyBits=\"{vector.KeyBits}\" hashSize=\"{vector.HashSize}\" cipherAlgorithm=\"AES\" cipherChaining=\"{ChainingName(vector.Chaining)}\" hashAlgorithm=\"{HashName(vector.Hash)}\" saltValue=\"{Convert.ToBase64String(Hex(vector.Salt))}\" encryptedVerifierHashInput=\"{Convert.ToBase64String(Hex(vector.EncryptedInput))}\" encryptedVerifierHashValue=\"{Convert.ToBase64String(Hex(vector.EncryptedValue))}\" encryptedKeyValue=\"{Convert.ToBase64String(Hex(vector.EncryptedKey))}\"/></keyEncryptor></keyEncryptors>"
            + "</encryption>";
        byte[] body = Encoding.UTF8.GetBytes(xml);
        byte[] bytes = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 0x40);
        body.CopyTo(bytes, 8);
        return bytes;
    }

    private static byte[] ContainerOf(AgileVector vector)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", DescriptorOf(vector));
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        return builder.Build();
    }

    // ---- derivation against the reference ----

    [TestMethod]
    public void DeriveIteratedHash_MatchesTheReferenceForEveryCase()
    {
        foreach (AgileVector vector in s_agile)
        {
            using var run = new Run();

            byte[] hash = AgileKeyDerivation.DeriveIteratedHash(Encryptor(vector), vector.Password, run.Scope);

            CollectionAssert.AreEqual(Hex(vector.IteratedHash), hash, vector.Name);
        }
    }

    [TestMethod]
    public void DeriveIteratedHash_UsesTheSpinCountAndTheSaltAndTheCharactersAsGiven()
    {
        AgileVector vector = s_agile[4];
        using var run = new Run();
        byte[] reference = AgileKeyDerivation.DeriveIteratedHash(Encryptor(vector), vector.Password, run.Scope);

        Assert.AreNotEqual(Convert.ToHexString(reference), Convert.ToHexString(AgileKeyDerivation.DeriveIteratedHash(Encryptor(vector, spin: vector.Spin + 1), vector.Password, run.Scope)), "The spin count is part of the key.");
        Assert.AreNotEqual(Convert.ToHexString(reference), Convert.ToHexString(AgileKeyDerivation.DeriveIteratedHash(Encryptor(vector), vector.Wrong, run.Scope)), "The password is used as given, with its case.");
    }

    [TestMethod]
    public void DeriveKey_MatchesTheReferenceForTheThreeBlockKeys()
    {
        foreach (AgileVector vector in s_agile)
        {
            byte[] iterated = Hex(vector.IteratedHash);
            int keyBytes = vector.KeyBits / 8;

            CollectionAssert.AreEqual(Hex(vector.KeyForInput), AgileKeyDerivation.DeriveKey(iterated, AgileKeyDerivation.VerifierHashInputBlockKey, vector.Hash, keyBytes), vector.Name + " input");
            CollectionAssert.AreEqual(Hex(vector.KeyForValue), AgileKeyDerivation.DeriveKey(iterated, AgileKeyDerivation.VerifierHashValueBlockKey, vector.Hash, keyBytes), vector.Name + " value");
            CollectionAssert.AreEqual(Hex(vector.KeyForKeyValue), AgileKeyDerivation.DeriveKey(iterated, AgileKeyDerivation.KeyValueBlockKey, vector.Hash, keyBytes), vector.Name + " key");
        }
    }

    [TestMethod]
    public void BlockKeys_AreTheConstantsOfTheSpecification()
    {
        CollectionAssert.AreEqual(Hex("FEA7D2763B4B9E79"), AgileKeyDerivation.VerifierHashInputBlockKey.ToArray());
        CollectionAssert.AreEqual(Hex("D7AA0F6D3061344E"), AgileKeyDerivation.VerifierHashValueBlockKey.ToArray());
        CollectionAssert.AreEqual(Hex("146E0BE7ABACD0D6"), AgileKeyDerivation.KeyValueBlockKey.ToArray());
    }

    [TestMethod]
    public void DeriveKey_TruncatesALongHashAndPadsAShortOneWith0x36()
    {
        AgileVector truncated = s_agile.Single(static v => v.Name == "sha512_aes128_cbc_pkg128");
        AgileVector padded = s_agile.Single(static v => v.Name == "sha1_aes256_cbc_pad");

        byte[] cut = AgileKeyDerivation.DeriveKey(Hex(truncated.IteratedHash), AgileKeyDerivation.VerifierHashInputBlockKey, truncated.Hash, 16);
        byte[] fitted = AgileKeyDerivation.DeriveKey(Hex(padded.IteratedHash), AgileKeyDerivation.VerifierHashInputBlockKey, padded.Hash, 32);

        Assert.HasCount(16, cut);
        Assert.HasCount(32, fitted);
        CollectionAssert.AreEqual(Enumerable.Repeat((byte)0x36, 12).ToArray(), fitted[20..], "A SHA-1 hash of 20 bytes is padded to 32 bytes with 0x36.");
        CollectionAssert.AreEqual(Hex(padded.KeyForInput), fitted);
    }

    [TestMethod]
    public void Fit_CutsOrPadsWith0x36()
    {
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 0x36, 0x36 }, AgileKeyDerivation.Fit([1, 2, 3], 5));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, AgileKeyDerivation.Fit([1, 2, 3, 4, 5, 6], 4));
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, AgileKeyDerivation.Fit([1, 2], 2));
    }

    // ---- verifier and package key ----

    [TestMethod]
    public void TryUnlock_RightPassword_ReturnsThePackageKeyOfTheReference()
    {
        foreach (AgileVector vector in s_agile)
        {
            using var run = new Run();

            byte[]? key = AgileKeyDerivation.TryUnlock(Info(vector), vector.Password, run.Scope);

            Assert.IsNotNull(key, vector.Name);
            CollectionAssert.AreEqual(Hex(vector.PackageKey), key, vector.Name);
        }
    }

    [TestMethod]
    public void TryUnlock_WrongPassword_ReturnsNull()
    {
        foreach (AgileVector vector in s_agile)
        {
            using var run = new Run();

            Assert.IsNull(AgileKeyDerivation.TryUnlock(Info(vector), vector.Wrong, run.Scope), vector.Name);
            Assert.IsNull(AgileKeyDerivation.TryUnlock(Info(vector), string.Empty, run.Scope), vector.Name + " empty");
        }
    }

    [TestMethod]
    public void TryUnlock_VerifierHashWithOneBitChanged_IsRejected()
    {
        AgileVector vector = s_agile[0];
        using var run = new Run();
        byte[] value = Hex(vector.EncryptedValue);
        value[5] ^= 0x01;
        AgilePasswordKeyEncryptor tampered = Encryptor(vector) with { EncryptedVerifierHashValue = [.. value] };

        Assert.IsNull(AgileKeyDerivation.TryUnlock(Info(vector, tampered), vector.Password, run.Scope));
    }

    [TestMethod]
    public void TryUnlock_PackageKeyLongerThanEncryptedKeyValue_IsCorrupt()
    {
        AgileVector vector = s_agile.Single(static v => v.Name == "sha512_aes128_cbc_pkg128");
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => AgileKeyDerivation.TryUnlock(Info(vector, packageKeyBits: 256), vector.Password, run.Scope));

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.Contains("PS3208", run.Codes);
    }

    [TestMethod]
    public void Verifier_AcceptsTheRightPasswordKeepsTheKeyAndZeroesItOnDispose()
    {
        AgileVector vector = s_agile[0];
        using var run = new Run();
        using var right = SecretValue.FromChars(vector.Password);
        using var wrong = SecretValue.FromChars(vector.Wrong);
        var verifier = new AgilePasswordVerifier(Info(vector), run.Scope);

        Assert.IsTrue(verifier.PackageKey.IsEmpty, "No key before a password was accepted.");
        Assert.IsTrue(verifier.Verify(right));
        CollectionAssert.AreEqual(Hex(vector.PackageKey), verifier.PackageKey.ToArray());
        ReadOnlySpan<byte> held = verifier.PackageKey;

        Assert.IsFalse(verifier.Verify(wrong));
        Assert.IsTrue(verifier.PackageKey.IsEmpty, "A rejected password leaves no key.");
        CollectionAssert.AreEqual(new byte[32], held.ToArray(), "The key of the earlier password was cleared.");

        Assert.IsTrue(verifier.Verify(right));
        held = verifier.PackageKey;
        verifier.Dispose();
        CollectionAssert.AreEqual(new byte[32], held.ToArray(), "Dispose clears the key.");
        Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.Verify(right));
        verifier.Dispose();
    }

    [TestMethod]
    public void Verifier_ValidatesItsArguments()
    {
        AgileVector vector = s_agile[0];
        using var run = new Run();
        var disposed = SecretValue.FromChars(vector.Password);
        disposed.Dispose();
        using var verifier = new AgilePasswordVerifier(Info(vector), run.Scope);

        Assert.ThrowsExactly<ArgumentNullException>(() => new AgilePasswordVerifier(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new AgilePasswordVerifier(Info(vector), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => verifier.Verify(null!));
        Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.Verify(disposed));
    }

    // ---- unsupported algorithms, limits, cancellation ----

    [TestMethod]
    public void TryUnlock_UnsupportedAlgorithms_RaisePs3207()
    {
        AgileVector vector = s_agile[0];
        (string Name, AgileCipherParameters Parameters)[] cases =
        [
            ("RC2", Parameters(vector, 128, cipher: EncryptionCipherAlgorithm.Rc2)),
            ("DES", Parameters(vector, 64, cipher: EncryptionCipherAlgorithm.Des)),
            ("3DES", Parameters(vector, 192, cipher: EncryptionCipherAlgorithm.TripleDes)),
            ("unknown cipher", Parameters(vector, 256, cipher: EncryptionCipherAlgorithm.Unknown)),
            ("unknown chaining", Parameters(vector, 256, chaining: EncryptionCipherChaining.Unknown)),
            ("MD5", Parameters(vector, 256, hash: EncryptionHashAlgorithm.Md5)),
            ("unknown hash", Parameters(vector, 256, hash: EncryptionHashAlgorithm.Unknown)),
            ("RIPEMD-160", Parameters(vector, 256, hash: EncryptionHashAlgorithm.Ripemd160)),
        ];

        foreach ((string name, AgileCipherParameters parameters) in cases)
        {
            using var run = new Run();

            UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
                () => AgileKeyDerivation.TryUnlock(Info(vector, Encryptor(vector, parameters)), vector.Password, run.Scope), name);

            Assert.AreEqual("PS3207", exception.Code.Value, name);
            Assert.Contains("PS3207", run.Codes, name);
            Assert.DoesNotContain(vector.Password, exception.Message, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void TryUnlock_NoPasswordKeyEncryptor_IsUnsupportedWhenOthersExistAndCorruptWhenNoneDoes()
    {
        AgileVector vector = s_agile[0];
        AgileCipherParameters keyData = Parameters(vector, 256);
        using var run = new Run();

        UnsupportedFormatException certificate = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => AgileKeyDerivation.TryUnlock(new AgileEncryptionInfo(keyData, null, null, 1, 0), vector.Password, run.Scope));
        UnsupportedFormatException unknown = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => AgileKeyDerivation.TryUnlock(new AgileEncryptionInfo(keyData, null, null, 0, 2), vector.Password, run.Scope));
        CorruptDocumentException none = Assert.ThrowsExactly<CorruptDocumentException>(
            () => AgileKeyDerivation.TryUnlock(new AgileEncryptionInfo(keyData, null, null, 0, 0), vector.Password, run.Scope));

        Assert.AreEqual("PS3207", certificate.Code.Value);
        Assert.AreEqual("PS3207", unknown.Code.Value);
        Assert.AreEqual("PS3208", none.Code.Value);
    }

    [TestMethod]
    public void DeriveIteratedHash_SpinCountAboveTheLimit_FailsBeforeHashing()
    {
        AgileVector vector = s_agile[0];
        using var run = new Run();
        var stopwatch = Stopwatch.StartNew();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => AgileKeyDerivation.DeriveIteratedHash(Encryptor(vector, spin: uint.MaxValue), vector.Password, run.Scope));

        Assert.AreEqual(LimitIds.MaxEncryptionSpinCount, exception.LimitId);
        Assert.IsLessThan(2000, stopwatch.ElapsedMilliseconds, "A spin-count bomb must not be iterated.");
        Assert.Contains("PS0511", run.Codes);
    }

    [TestMethod]
    public void DeriveIteratedHash_SpinCountAtTheLimit_IsDerived()
    {
        AgileVector vector = s_agile[0];
        using var run = new Run(ResourceLimits.Server with { MaxEncryptionSpinCount = 10 });

        byte[] atLimit = AgileKeyDerivation.DeriveIteratedHash(Encryptor(vector, spin: 10), vector.Password, run.Scope);
        Assert.HasCount(64, atLimit);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => AgileKeyDerivation.DeriveIteratedHash(Encryptor(vector, spin: 11), vector.Password, run.Scope));
    }

    [TestMethod]
    public void DeriveIteratedHash_Cancelled_StopsWithOperationCanceled()
    {
        AgileVector vector = s_agile[0];
        using var cancellation = new CancellationTokenSource();
        using var run = new Run(cancellation: cancellation.Token);
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => AgileKeyDerivation.DeriveIteratedHash(Encryptor(vector), vector.Password, run.Scope));
    }

    // ---- through the services and the inspector ----

    [TestMethod]
    public void CheckPassword_BuiltInServices_VerifyAgileContainersOfEveryCase()
    {
        foreach (AgileVector vector in s_agile)
        {
            using var run = new Run();
            using var stream = new MemoryStream(ContainerOf(vector), writable: false);

            Assert.IsTrue(SecurityInspector.CheckPassword(stream, run.Scope, null, vector.Password), vector.Name);
            Assert.IsFalse(SecurityInspector.CheckPassword(stream, run.Scope, null, vector.Wrong), vector.Name + " wrong");
            Assert.AreEqual(0, stream.Position);
            Assert.DoesNotContain("PS3201", run.Codes, "Agile encryption is not the weak legacy scheme.");
        }
    }

    [TestMethod]
    public void OpenVerifier_ReturnsNullForOtherSchemesAndReadsNoPackageBytes()
    {
        AgileVector vector = s_agile[0];
        using var run = new Run();
        using var stream = new MemoryStream(ContainerOf(vector), writable: false);
        var services = new OoxmlEncryptionServices();

        Assert.IsNull(services.OpenVerifier(new EncryptedContainerInfo(EncryptedContainerScheme.Rc4CryptoApi), stream, run.Scope));
        Assert.IsNull(services.OpenVerifier(new EncryptedContainerInfo(EncryptedContainerScheme.Odf), stream, run.Scope));
        Assert.IsNull(services.Describe(new EncryptedContainerInfo(EncryptedContainerScheme.Agile), stream, run.Scope), "The inspector describes the OOXML schemes itself.");
        using IPasswordVerifier? verifier = services.OpenVerifier(new EncryptedContainerInfo(EncryptedContainerScheme.Agile), stream, run.Scope);
        Assert.IsInstanceOfType<AgilePasswordVerifier>(verifier);
        Assert.AreEqual(0, stream.Position, "The position is restored.");
    }

    [TestMethod]
    public void CheckPassword_AgileWithOnlyACertificateEncryptor_IsUnsupported()
    {
        AgileVector vector = s_agile[0];
        string xml = "<encryption xmlns=\"" + Ns + "\" xmlns:c=\"" + CertificateNs + "\">"
            + "<keyData saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" saltValue=\"AAECAwQFBgcICQoLDA0ODw==\"/>"
            + "<keyEncryptors><keyEncryptor uri=\"" + CertificateNs + "\"><c:encryptedKey/></keyEncryptor></keyEncryptors></encryption>";
        byte[] body = Encoding.UTF8.GetBytes(xml);
        byte[] info = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(2), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(4), 0x40);
        body.CopyTo(info, 8);
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", info);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        using var run = new Run();
        using var stream = new MemoryStream(builder.Build(), writable: false);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => SecurityInspector.CheckPassword(stream, run.Scope, null, vector.Password));

        Assert.AreEqual("PS3207", exception.Code.Value);
    }

    [TestMethod]
    public void CheckPassword_DamagedAgileDescriptor_IsCorrupt()
    {
        AgileVector vector = s_agile[0];
        byte[] info = DescriptorOf(vector);
        byte[] damaged = info[..40];
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", damaged);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        using var run = new Run();
        using var stream = new MemoryStream(builder.Build(), writable: false);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => SecurityInspector.CheckPassword(stream, run.Scope, null, vector.Password));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }
}
