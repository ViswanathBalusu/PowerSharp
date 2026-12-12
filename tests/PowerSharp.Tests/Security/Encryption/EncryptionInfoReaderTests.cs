// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests of <see cref="EncryptionInfoReader"/> (T32.01.01, FR-SEC-002, FR-SEC-020, FR-SEC-022, FR-SEC-040, SR-SEC-003, SR-SEC-004): the scheme that
/// each version and flag value selects, every attribute of the agile descriptor and every field of the standard header and verifier, a descriptor with a
/// document type declaration, and inconsistent parameters. The descriptors are written byte by byte; the binary values are runs of consecutive byte
/// values whose base64 text was computed with a separate tool, and the expected values are literals of [MS-OFFCRYPTO] 2.3.4, not computed by the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-002")]
[Requirement("FR-SEC-020")]
[Requirement("FR-SEC-022")]
[Requirement("FR-SEC-040")]
[Requirement("SR-SEC-003")]
[Requirement("SR-SEC-004")]
public sealed class EncryptionInfoReaderTests
{
    private const string Ns = "http://schemas.microsoft.com/office/2006/encryption";
    private const string PasswordNs = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";
    private const string CertificateNs = "http://schemas.microsoft.com/office/2006/keyEncryptor/certificate";

    // Bytes 0x00..0x0F, 0x10..0x1F, 0x20..0x2F, 0x30..0x6F, 0x70..0x8F, 0x90..0xCF and 0xD0..0xFF, 0x00..0x0F in base64.
    private const string KeySalt = "AAECAwQFBgcICQoLDA0ODw==";
    private const string EncryptorSalt = "EBESExQVFhcYGRobHB0eHw==";
    private const string VerifierInput = "ICEiIyQlJicoKSorLC0uLw==";
    private const string VerifierValue = "MDEyMzQ1Njc4OTo7PD0+P0BBQkNERUZHSElKS0xNTk9QUVJTVFVWV1hZWltcXV5fYGFiY2RlZmdoaWprbG1ubw==";
    private const string KeyValue = "cHFyc3R1dnd4eXp7fH1+f4CBgoOEhYaHiImKi4yNjo8=";
    private const string HmacKey = "kJGSk5SVlpeYmZqbnJ2en6ChoqOkpaanqKmqq6ytrq+wsbKztLW2t7i5uru8vb6/wMHCw8TFxsfIycrLzM3Ozw==";
    private const string HmacValue = "0NHS09TV1tfY2drb3N3e3+Dh4uPk5ebn6Onq6+zt7u/w8fLz9PX29/j5+vv8/f7/AAECAwQFBgcICQoLDA0ODw==";

    private static readonly string[] s_ps3207 = ["PS3207"];
    private static readonly string[] s_ps3208 = ["PS3208"];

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

        public EncryptionInfoReadResult TryRead(byte[] info)
        {
            return EncryptionInfoReader.TryRead(info, Scope);
        }

        public EncryptionInfoReadResult Read(byte[] info)
        {
            return EncryptionInfoReader.Read(info, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // ---- fixtures ----

    private static byte[] Bytes(int start, int count)
    {
        return [.. Enumerable.Range(start, count).Select(static v => (byte)(v & 0xFF))];
    }

    private static byte[] Head(ushort major, ushort minor, uint flags, byte[]? body = null)
    {
        byte[] bytes = new byte[8 + (body?.Length ?? 0)];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), major);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), minor);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), flags);
        body?.CopyTo(bytes, 8);
        return bytes;
    }

    private static byte[] Agile(string xml)
    {
        return Head(4, 4, 0x40, Encoding.UTF8.GetBytes(xml));
    }

    private static string KeyData(
        string saltSize = "16",
        string blockSize = "16",
        string keyBits = "256",
        string hashSize = "64",
        string cipher = "AES",
        string chaining = "ChainingModeCBC",
        string hash = "SHA512",
        string salt = KeySalt)
    {
        return $"<keyData saltSize=\"{saltSize}\" blockSize=\"{blockSize}\" keyBits=\"{keyBits}\" hashSize=\"{hashSize}\" cipherAlgorithm=\"{cipher}\" cipherChaining=\"{chaining}\" hashAlgorithm=\"{hash}\" saltValue=\"{salt}\"/>";
    }

    private static string EncryptedKey(
        string spinCount = "100000",
        string saltSize = "16",
        string blockSize = "16",
        string keyBits = "256",
        string hashSize = "64",
        string cipher = "AES",
        string chaining = "ChainingModeCBC",
        string hash = "SHA512",
        string salt = EncryptorSalt,
        string input = VerifierInput,
        string value = VerifierValue,
        string key = KeyValue)
    {
        return $"<p:encryptedKey spinCount=\"{spinCount}\" saltSize=\"{saltSize}\" blockSize=\"{blockSize}\" keyBits=\"{keyBits}\" hashSize=\"{hashSize}\" cipherAlgorithm=\"{cipher}\" cipherChaining=\"{chaining}\" hashAlgorithm=\"{hash}\" saltValue=\"{salt}\" encryptedVerifierHashInput=\"{input}\" encryptedVerifierHashValue=\"{value}\" encryptedKeyValue=\"{key}\"/>";
    }

    private static string Descriptor(
        string? keyData = null,
        string? integrity = null,
        string? encryptors = null,
        string root = "encryption")
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + $"<{root} xmlns=\"{Ns}\" xmlns:p=\"{PasswordNs}\" xmlns:c=\"{CertificateNs}\">"
            + (keyData ?? KeyData())
            + (integrity ?? $"<dataIntegrity encryptedHmacKey=\"{HmacKey}\" encryptedHmacValue=\"{HmacValue}\"/>")
            + (encryptors ?? $"<keyEncryptors><keyEncryptor uri=\"{PasswordNs}\">{EncryptedKey()}</keyEncryptor></keyEncryptors>")
            + $"</{root}>";
    }

    private static string Encryptor(string uri, string content)
    {
        return $"<keyEncryptor uri=\"{uri}\">{content}</keyEncryptor>";
    }

    // The standard EncryptionInfo of [MS-OFFCRYPTO] 2.3.4.5: version, flags, header size, the header (flags, size extra, AlgID, AlgIDHash, key size,
    // provider type, two reserved fields, CSP name) and the verifier (salt size, salt, encrypted verifier, hash size, encrypted hash).
    private sealed record StandardParts
    {
        public ushort Major { get; init; } = 4;

        public uint StreamFlags { get; init; } = 0x24;

        public uint HeaderFlags { get; init; } = 0x24;

        public uint SizeExtra { get; init; }

        public uint AlgId { get; init; } = 0x660E;

        public uint HashId { get; init; } = 0x8004;

        public uint KeySize { get; init; } = 128;

        public uint ProviderType { get; init; } = 0x18;

        public string CspName { get; init; } = "Microsoft Enhanced RSA and AES Cryptographic Provider\0";

        public uint? HeaderSize { get; init; }

        public uint SaltSize { get; init; } = 16;

        public uint VerifierHashSize { get; init; } = 20;

        public int VerifierBytes { get; init; } = 72;

        public int OddExtraCspByte { get; init; }

        public int TrailingBytes { get; init; }
    }

    private static byte[] Standard(StandardParts parts)
    {
        byte[] csp = Encoding.Unicode.GetBytes(parts.CspName);
        int headerSize = 32 + csp.Length + parts.OddExtraCspByte;
        byte[] bytes = new byte[12 + headerSize + 72 + parts.TrailingBytes];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), parts.Major);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), parts.StreamFlags);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), parts.HeaderSize ?? (uint)headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), parts.HeaderFlags);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), parts.SizeExtra);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), parts.AlgId);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), parts.HashId);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), parts.KeySize);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(32), parts.ProviderType);
        csp.CopyTo(bytes, 12 + 32);

        // The verifier: salt 0xA0..0xAF, encrypted verifier 0xB0..0xBF, encrypted hash 0xC0..0xDF.
        int at = 12 + headerSize;
        if (parts.VerifierBytes >= 4)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at), parts.SaltSize);
            Bytes(0xA0, 16).CopyTo(bytes, at + 4);
            Bytes(0xB0, 16).CopyTo(bytes, at + 20);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at + 36), parts.VerifierHashSize);
            Bytes(0xC0, 32).CopyTo(bytes, at + 40);
        }

        return parts.VerifierBytes < 72 ? bytes[..(at + parts.VerifierBytes)] : bytes[..(at + 72 + parts.TrailingBytes)];
    }

    // ---- scheme selection (FR-SEC-002) ----

    [TestMethod]
    public void Read_Version44WithReservedValue0x40_IsAgile()
    {
        using var run = new Run();

        EncryptionInfoReadResult result = run.Read(Agile(Descriptor()));

        Assert.AreEqual(EncryptedContainerScheme.Agile, result.Container.Scheme);
        Assert.IsNotNull(result.Agile);
        Assert.IsNull(result.Standard);
        Assert.IsNull(result.Rejection);
        Assert.AreEqual(new EncryptionVersion(4, 4, 0x40), result.Container.Version);
        Assert.AreEqual(0, run.Codes.Length, "A successful read reports nothing.");
    }

    [TestMethod]
    [DataRow((ushort)2)]
    [DataRow((ushort)3)]
    [DataRow((ushort)4)]
    public void Read_StandardVersionsWithCryptoApiAndAes_AreStandard(ushort major)
    {
        using var run = new Run();

        EncryptionInfoReadResult result = run.Read(Standard(new StandardParts { Major = major }));

        Assert.AreEqual(EncryptedContainerScheme.Standard, result.Container.Scheme);
        Assert.IsNotNull(result.Standard);
        Assert.IsNull(result.Agile);
        Assert.AreEqual(new EncryptionVersion(major, 2, 0x24), result.Standard.Version);
    }

    [TestMethod]
    [DataRow((ushort)3, (ushort)3)]
    [DataRow((ushort)4, (ushort)3)]
    public void Read_ExtensibleEncryption_RaisesPS3207(ushort major, ushort minor)
    {
        using var run = new Run();
        byte[] info = Head(major, minor, 0x10, new byte[40]);

        EncryptionInfoReadResult tried = run.TryRead(info);
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Read(info));

        Assert.AreEqual(EncryptedContainerScheme.Extensible, tried.Container.Scheme);
        Assert.AreEqual("PS3207", tried.Rejection!.Descriptor.Code.Value);
        Assert.IsNull(tried.Agile);
        Assert.IsNull(tried.Standard);
        Assert.AreEqual("PS3207", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3207, run.Codes, "Only the throwing call reports.");
    }

    [TestMethod]
    [DataRow((ushort)5, (ushort)4, (uint)0x40)]
    [DataRow((ushort)1, (ushort)1, (uint)0)]
    [DataRow((ushort)4, (ushort)2, (uint)0x04)] // RC4 standard encryption: CryptoAPI without AES.
    public void Read_UnsupportedVersion_RaisesPS3207(ushort major, ushort minor, uint flags)
    {
        using var run = new Run();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Read(Head(major, minor, flags, new byte[200])));

        Assert.AreEqual("PS3207", exception.Code.Value);
    }

    [TestMethod]
    [DataRow((ushort)4, (ushort)4, (uint)0x41)] // agile with a wrong reserved value
    [DataRow((ushort)4, (ushort)2, (uint)0x20)] // standard without fCryptoAPI
    public void Read_DamagedVersionHeader_RaisesPS3208(ushort major, ushort minor, uint flags)
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read(Head(major, minor, flags, new byte[200])));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void Read_StreamShorterThanTheVersionHeader_RaisesPS3208()
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read(new byte[7]));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void TryRead_StreamLargerThanOneMebibyte_IsRejectedWithPS3208BeforeItIsRead()
    {
        using var run = new Run();
        byte[] info = Head(4, 4, 0x40, new byte[(1024 * 1024) - 7]);

        EncryptionInfoReadResult result = run.TryRead(info);

        Assert.AreEqual(1024 * 1024 + 1, info.Length);
        Assert.AreEqual("PS3208", result.Rejection!.Descriptor.Code.Value);
        Assert.IsTrue(result.Rejection.IsStructural);
        Assert.IsNull(result.Agile);
    }

    // ---- agile: every attribute (FR-SEC-020) ----

    [TestMethod]
    public void Read_AgileDescriptor_MapsEveryAttributeOfKeyDataDataIntegrityAndThePasswordKeyEncryptor()
    {
        using var run = new Run();
        string xml = Descriptor(
            keyData: KeyData(saltSize: "16", blockSize: "16", keyBits: "256", hashSize: "64", cipher: "AES", chaining: "ChainingModeCBC", hash: "SHA512", salt: KeySalt),
            encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, EncryptedKey(spinCount: "100000", saltSize: "16", blockSize: "16", keyBits: "128", hashSize: "20", cipher: "AES", chaining: "ChainingModeCFB", hash: "SHA1"))}</keyEncryptors>");

        AgileEncryptionInfo agile = run.Read(Agile(xml)).Agile!;

        Assert.AreEqual(16, agile.KeyData.SaltSize);
        Assert.AreEqual(16, agile.KeyData.BlockSize);
        Assert.AreEqual(256, agile.KeyData.KeyBits);
        Assert.AreEqual(64, agile.KeyData.HashSize);
        Assert.AreEqual(EncryptionCipherAlgorithm.Aes, agile.KeyData.Cipher);
        Assert.AreEqual(EncryptionCipherChaining.Cbc, agile.KeyData.Chaining);
        Assert.AreEqual(EncryptionHashAlgorithm.Sha512, agile.KeyData.Hash);
        CollectionAssert.AreEqual(Bytes(0x00, 16), agile.KeyData.Salt.ToArray());

        Assert.IsNotNull(agile.DataIntegrity);
        CollectionAssert.AreEqual(Bytes(0x90, 64), agile.DataIntegrity.EncryptedHmacKey.ToArray());
        CollectionAssert.AreEqual(Bytes(0xD0, 64), agile.DataIntegrity.EncryptedHmacValue.ToArray());

        AgilePasswordKeyEncryptor password = agile.PasswordKeyEncryptor!;
        Assert.AreEqual(100_000u, password.SpinCount);
        Assert.AreEqual(16, password.Parameters.SaltSize);
        Assert.AreEqual(16, password.Parameters.BlockSize);
        Assert.AreEqual(128, password.Parameters.KeyBits);
        Assert.AreEqual(20, password.Parameters.HashSize);
        Assert.AreEqual(EncryptionCipherAlgorithm.Aes, password.Parameters.Cipher);
        Assert.AreEqual(EncryptionCipherChaining.Cfb, password.Parameters.Chaining);
        Assert.AreEqual(EncryptionHashAlgorithm.Sha1, password.Parameters.Hash);
        CollectionAssert.AreEqual(Bytes(0x10, 16), password.Parameters.Salt.ToArray());
        CollectionAssert.AreEqual(Bytes(0x20, 16), password.EncryptedVerifierHashInput.ToArray());
        CollectionAssert.AreEqual(Bytes(0x30, 64), password.EncryptedVerifierHashValue.ToArray());
        CollectionAssert.AreEqual(Bytes(0x70, 32), password.EncryptedKeyValue.ToArray());
        Assert.AreEqual(0, agile.CertificateKeyEncryptorCount);
        Assert.AreEqual(0, agile.IgnoredKeyEncryptorCount);
    }

    [TestMethod]
    [DataRow("SHA1", "20", "128", "ChainingModeCBC", "Sha1", 128, "Cbc")]
    [DataRow("SHA256", "32", "256", "ChainingModeCFB", "Sha256", 256, "Cfb")]
    [DataRow("SHA384", "48", "192", "ChainingModeCBC", "Sha384", 192, "Cbc")]
    [DataRow("SHA512", "64", "256", "ChainingModeCBC", "Sha512", 256, "Cbc")]
    [DataRow("MD5", "16", "128", "ChainingModeCBC", "Md5", 128, "Cbc")]
    [DataRow("RIPEMD-160", "20", "128", "ChainingModeCBC", "Ripemd160", 128, "Cbc")]
    public void Read_AgileHashesCipherKeySizesAndChainingModes_AreTyped(string hash, string hashSize, string keyBits, string chaining, string expectedHash, int expectedBits, string expectedChaining)
    {
        using var run = new Run();
        string xml = Descriptor(keyData: KeyData(keyBits: keyBits, hashSize: hashSize, hash: hash, chaining: chaining));

        AgileCipherParameters keyData = run.Read(Agile(xml)).Agile!.KeyData;

        Assert.AreEqual(expectedHash, keyData.Hash.ToString());
        Assert.AreEqual(expectedBits, keyData.KeyBits);
        Assert.AreEqual(expectedChaining, keyData.Chaining.ToString());
        Assert.AreEqual(int.Parse(hashSize, System.Globalization.CultureInfo.InvariantCulture), keyData.HashSize);
    }

    [TestMethod]
    [DataRow("3DES", "8", "192", "TripleDes")]
    [DataRow("3DES_112", "8", "128", "TripleDes112")]
    [DataRow("DES", "8", "64", "Des")]
    [DataRow("RC2", "8", "40", "Rc2")]
    public void Read_AgileLegacyCiphers_AreTypedWithTheirBlockSizeAndKeyBits(string cipher, string blockSize, string keyBits, string expected)
    {
        using var run = new Run();
        string xml = Descriptor(keyData: KeyData(cipher: cipher, blockSize: blockSize, keyBits: keyBits));

        Assert.AreEqual(expected, run.Read(Agile(xml)).Agile!.KeyData.Cipher.ToString());
    }

    [TestMethod]
    public void Read_AgileAlgorithmsItDoesNotKnowOrSpellsDifferently_AreUnknownAndAreNotRejected()
    {
        using var run = new Run();

        // Spellings are case-sensitive (SR-SEC-003): "aes" and "sha512" are not the names. The decryptors reject them with PS3207; the reader does not.
        string xml = Descriptor(keyData: KeyData(cipher: "aes", chaining: "ChainingModeECB", hash: "sha512"));
        AgileCipherParameters keyData = run.Read(Agile(xml)).Agile!.KeyData;

        Assert.AreEqual(EncryptionCipherAlgorithm.Unknown, keyData.Cipher);
        Assert.AreEqual(EncryptionCipherChaining.Unknown, keyData.Chaining);
        Assert.AreEqual(EncryptionHashAlgorithm.Unknown, keyData.Hash);
    }

    [TestMethod]
    public void Read_AgileWithoutDataIntegrity_HasNone()
    {
        using var run = new Run();
        string xml = Descriptor().Replace($"<dataIntegrity encryptedHmacKey=\"{HmacKey}\" encryptedHmacValue=\"{HmacValue}\"/>", string.Empty, StringComparison.Ordinal);

        AgileEncryptionInfo agile = run.Read(Agile(xml)).Agile!;

        Assert.IsNull(agile.DataIntegrity);
        Assert.IsNotNull(agile.PasswordKeyEncryptor);
    }

    [TestMethod]
    public void Read_AgileKeyEncryptors_TakeTheFirstPasswordOneAndCountTheOthers()
    {
        using var run = new Run();
        string encryptors = "<keyEncryptors>"
            + Encryptor(CertificateNs, "<c:encryptedKey xmlns:c=\"" + CertificateNs + "\" x=\"1\"/>")
            + Encryptor("urn:example:other", "<x/>")
            + Encryptor(PasswordNs, EncryptedKey(spinCount: "4000"))
            + Encryptor(PasswordNs, EncryptedKey(spinCount: "5000"))
            + "</keyEncryptors>";

        AgileEncryptionInfo agile = run.Read(Agile(Descriptor(encryptors: encryptors))).Agile!;

        Assert.AreEqual(4000u, agile.PasswordKeyEncryptor!.SpinCount);
        Assert.AreEqual(1, agile.CertificateKeyEncryptorCount);
        Assert.AreEqual(2, agile.IgnoredKeyEncryptorCount);
    }

    [TestMethod]
    public void Read_AgileWithOnlyACertificateEncryptor_HasNoPasswordEncryptor()
    {
        using var run = new Run();
        string encryptors = "<keyEncryptors>" + Encryptor(CertificateNs, "<c:encryptedKey xmlns:c=\"" + CertificateNs + "\"/>") + "</keyEncryptors>";

        AgileEncryptionInfo agile = run.Read(Agile(Descriptor(encryptors: encryptors))).Agile!;

        Assert.IsNull(agile.PasswordKeyEncryptor);
        Assert.AreEqual(1, agile.CertificateKeyEncryptorCount);
    }

    [TestMethod]
    public void Read_AgileSpinCountAboveTheLimit_IsReadNotRejected()
    {
        using var run = new Run();
        string xml = Descriptor(encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, EncryptedKey(spinCount: "4000000000"))}</keyEncryptors>");

        Assert.AreEqual(4_000_000_000u, run.Read(Agile(xml)).Agile!.PasswordKeyEncryptor!.SpinCount, "The limit of FR-SEC-230 is enforced before a key is derived.");
    }

    [TestMethod]
    public void Read_AgileWithUnknownElementsAndAttributes_IgnoresThem()
    {
        using var run = new Run();
        string xml = Descriptor().Replace("</encryption>", "<future x=\"1\"><deeper/></future></encryption>", StringComparison.Ordinal)
            .Replace("<keyData ", "<keyData extra=\"1\" ", StringComparison.Ordinal);

        Assert.IsNotNull(run.Read(Agile(xml)).Agile);
    }

    // ---- agile: damage and inconsistency (FR-SEC-020, FR-SEC-022) ----

    [TestMethod]
    public void Read_AgileWithADocumentTypeDeclaration_IsRejectedWithPS3208()
    {
        using var run = new Run();
        string xml = "<?xml version=\"1.0\"?><!DOCTYPE encryption [<!ENTITY x \"y\">]>"
            + Descriptor().Replace("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n", string.Empty, StringComparison.Ordinal);
        byte[] info = Agile(xml);

        EncryptionInfoReadResult tried = run.TryRead(info);
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read(info));

        Assert.AreEqual("PS3208", tried.Rejection!.Descriptor.Code.Value);
        Assert.IsNull(tried.Agile);
        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual("EncryptionInfo", exception.PartName);
    }

    [TestMethod]
    public void Read_AgileWithAnExternalEntityDeclaration_IsRejectedAndNothingIsResolved()
    {
        using var run = new Run();
        string xml = "<!DOCTYPE encryption [<!ENTITY x SYSTEM \"file:///does/not/exist\">]>"
            + Descriptor().Replace("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n", string.Empty, StringComparison.Ordinal).Replace("<keyData ", "<keyData note=\"&x;\" ", StringComparison.Ordinal);

        EncryptionInfoReadResult result = run.TryRead(Agile(xml));

        Assert.AreEqual("PS3208", result.Rejection!.Descriptor.Code.Value);
    }

    [TestMethod]
    public void Read_SixInconsistentParameterCases_RaisePS3208()
    {
        string unusedSalt = Convert.ToBase64String(Bytes(0, 15));
        (string Name, string Xml)[] cases =
        [
            ("hash size is not the output of SHA-512", Descriptor(keyData: KeyData(hashSize: "32"))),
            ("hash size is not the output of the key encryptor's SHA-1", Descriptor(encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, EncryptedKey(hash: "SHA1"))}</keyEncryptors>")),
            ("salt is shorter than saltSize", Descriptor(keyData: KeyData(salt: unusedSalt))),
            ("salt size is 0", Descriptor(keyData: KeyData(saltSize: "0"))),
            ("salt size is above 65,536", Descriptor(keyData: KeyData(saltSize: "65537"))),
            ("block size does not match AES", Descriptor(keyData: KeyData(blockSize: "8"))),
            ("key bits are beyond AES", Descriptor(keyData: KeyData(keyBits: "512"))),
            ("key bits are not an AES size", Descriptor(keyData: KeyData(keyBits: "100"))),
            ("verifier input is not whole blocks", Descriptor(encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, EncryptedKey(input: "AAAA"))}</keyEncryptors>")),
            ("encrypted key is shorter than the key", Descriptor(encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, EncryptedKey(key: Convert.ToBase64String(Bytes(0, 16))))}</keyEncryptors>")),
            ("HMAC key is shorter than the hash", Descriptor(integrity: $"<dataIntegrity encryptedHmacKey=\"{Convert.ToBase64String(Bytes(0, 32))}\" encryptedHmacValue=\"{HmacValue}\"/>")),
        ];

        foreach ((string name, string xml) in cases)
        {
            using var run = new Run();
            byte[] info = Agile(xml);

            EncryptionInfoReadResult tried = run.TryRead(info);
            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read(info), name);

            Assert.IsNotNull(tried.Rejection, name);
            Assert.AreEqual("PS3208", tried.Rejection.Descriptor.Code.Value, name);
            Assert.IsTrue(tried.Rejection.IsStructural, name);
            Assert.IsNull(tried.Agile, name);
            Assert.AreEqual("PS3208", exception.Code.Value, name);
            CollectionAssert.AreEqual(s_ps3208, run.Codes, name);
        }
    }

    [TestMethod]
    public void Read_AgileDescriptorsThatAreDamagedOrIncomplete_RaisePS3208()
    {
        string keyData = KeyData();
        (string Name, string Xml)[] cases =
        [
            ("not XML", "this is not XML at all"),
            ("empty", string.Empty),
            ("wrong root", Descriptor(root: "other")),
            ("wrong namespace", Descriptor().Replace(Ns, "urn:other", StringComparison.Ordinal)),
            ("no keyData", Descriptor().Replace(keyData, string.Empty, StringComparison.Ordinal)),
            ("two keyData", Descriptor().Replace(keyData, keyData + keyData, StringComparison.Ordinal)),
            ("keyBits is not a number", Descriptor(keyData: KeyData(keyBits: "abc"))),
            ("keyBits is negative", Descriptor(keyData: KeyData(keyBits: "-256"))),
            ("keyBits is huge", Descriptor(keyData: KeyData(keyBits: "99999999999"))),
            ("no saltValue", Descriptor().Replace($" saltValue=\"{KeySalt}\"", string.Empty, StringComparison.Ordinal)),
            ("saltValue is not base64", Descriptor(keyData: KeyData(salt: "!!!!"))),
            ("no cipherChaining", Descriptor().Replace(" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" saltValue=\"" + KeySalt + "\"/><data", " hashAlgorithm=\"SHA512\" saltValue=\"" + KeySalt + "\"/><data", StringComparison.Ordinal)),
            ("password encryptor without encryptedKey", Descriptor(encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, string.Empty)}</keyEncryptors>")),
            ("spinCount is missing", Descriptor(encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, EncryptedKey().Replace("spinCount=\"100000\" ", string.Empty, StringComparison.Ordinal))}</keyEncryptors>")),
            ("spinCount is negative", Descriptor(encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, EncryptedKey(spinCount: "-1"))}</keyEncryptors>")),
            ("an encrypted value is missing", Descriptor(encryptors: $"<keyEncryptors>{Encryptor(PasswordNs, EncryptedKey().Replace($" encryptedKeyValue=\"{KeyValue}\"", string.Empty, StringComparison.Ordinal))}</keyEncryptors>")),
            ("two keyEncryptors elements", Descriptor().Replace("</encryption>", "<keyEncryptors/></encryption>", StringComparison.Ordinal)),
            ("trailing junk after the root", Descriptor() + "<second/>"),
        ];

        foreach ((string name, string xml) in cases)
        {
            using var run = new Run();

            EncryptionInfoReadResult tried = run.TryRead(Agile(xml));

            Assert.AreEqual("PS3208", tried.Rejection?.Descriptor.Code.Value, name);
            Assert.IsNull(tried.Agile, name);
        }
    }

    [TestMethod]
    public void Read_AgileWithOnlyTheVersionHeader_RaisesPS3208()
    {
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read(Head(4, 4, 0x40)));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void Read_MessagesOfARejectedDescriptor_CarryNoValueOfTheDocument()
    {
        using var run = new Run();
        string xml = Descriptor(keyData: KeyData(cipher: "SECRET-CIPHER-NAME", salt: "SECRET-SALT-VALUE!"));

        EncryptionInfoReadResult result = run.TryRead(Agile(xml));

        Assert.IsNotNull(result.Rejection);
        Assert.IsFalse(result.Rejection.Message.Contains("SECRET", StringComparison.Ordinal), result.Rejection.Message);
    }

    // ---- standard (FR-SEC-040, SR-SEC-004) ----

    [TestMethod]
    public void Read_StandardHeaderAndVerifier_MapsEveryField()
    {
        using var run = new Run();

        StandardEncryptionInfo standard = run.Read(Standard(new StandardParts { AlgId = 0x6610, KeySize = 256 })).Standard!;

        Assert.AreEqual(0x24u, standard.HeaderFlags);
        Assert.AreEqual(0x6610u, standard.AlgorithmId);
        Assert.AreEqual(0x8004u, standard.HashAlgorithmId);
        Assert.AreEqual(256, standard.KeySize);
        Assert.AreEqual(0x18u, standard.ProviderType);
        Assert.AreEqual("Microsoft Enhanced RSA and AES Cryptographic Provider", standard.CspName);
        Assert.AreEqual(EncryptionCipherAlgorithm.Aes, standard.Cipher);
        Assert.AreEqual(EncryptionHashAlgorithm.Sha1, standard.Hash);
        CollectionAssert.AreEqual(Bytes(0xA0, 16), standard.Salt.ToArray());
        CollectionAssert.AreEqual(Bytes(0xB0, 16), standard.EncryptedVerifier.ToArray());
        Assert.AreEqual(20, standard.VerifierHashSize);
        CollectionAssert.AreEqual(Bytes(0xC0, 32), standard.EncryptedVerifierHash.ToArray());
    }

    [TestMethod]
    [DataRow((uint)0x660E, (uint)128)]
    [DataRow((uint)0x660F, (uint)192)]
    [DataRow((uint)0x6610, (uint)256)]
    [DataRow((uint)0, (uint)128)] // AlgID 0 with fAES is AES-128.
    public void Read_StandardAlgorithmIdentifiers_FixTheKeySize(uint algId, uint keySize)
    {
        using var run = new Run();

        StandardEncryptionInfo standard = run.Read(Standard(new StandardParts { AlgId = algId, KeySize = keySize })).Standard!;

        Assert.AreEqual((int)keySize, standard.KeySize);
        Assert.AreEqual(EncryptionCipherAlgorithm.Aes, standard.Cipher);
    }

    [TestMethod]
    public void Read_StandardHashIdentifiers_Sha1AndZeroAreSha1AndOthersAreUnknown()
    {
        using var run = new Run();

        Assert.AreEqual(EncryptionHashAlgorithm.Sha1, run.Read(Standard(new StandardParts { HashId = 0 })).Standard!.Hash);
        Assert.AreEqual(EncryptionHashAlgorithm.Unknown, run.Read(Standard(new StandardParts { HashId = 0x8003 })).Standard!.Hash);
    }

    [TestMethod]
    public void Read_StandardWithAnAlgorithmItDoesNotKnow_IsReadWithAnUnknownCipher()
    {
        using var run = new Run();

        StandardEncryptionInfo standard = run.Read(Standard(new StandardParts { AlgId = 0x6801, KeySize = 128 })).Standard!;

        Assert.AreEqual(EncryptionCipherAlgorithm.Unknown, standard.Cipher);
        Assert.AreEqual(0x6801u, standard.AlgorithmId);
    }

    [TestMethod]
    public void Read_StandardWithoutACspNameTerminatorOrWithTrailingBytes_IsReadLeniently()
    {
        using var run = new Run();

        StandardEncryptionInfo unterminated = run.Read(Standard(new StandardParts { CspName = "CSP" })).Standard!;
        StandardEncryptionInfo trailing = run.Read(Standard(new StandardParts { TrailingBytes = 9 })).Standard!;
        StandardEncryptionInfo empty = run.Read(Standard(new StandardParts { CspName = string.Empty })).Standard!;

        Assert.AreEqual("CSP", unterminated.CspName);
        Assert.AreEqual("Microsoft Enhanced RSA and AES Cryptographic Provider", trailing.CspName);
        Assert.AreEqual(string.Empty, empty.CspName);
    }

    [TestMethod]
    public void Read_StandardInconsistentOrTruncatedParameters_RaisePS3208()
    {
        (string Name, byte[] Info)[] cases =
        [
            ("key size does not match AES-128", Standard(new StandardParts { KeySize = 256 })),
            ("key size does not match AES-256", Standard(new StandardParts { AlgId = 0x6610, KeySize = 128 })),
            ("AlgID 0 with a 256-bit key", Standard(new StandardParts { AlgId = 0, KeySize = 256 })),
            ("zero key size of an unknown algorithm", Standard(new StandardParts { AlgId = 0x6801, KeySize = 0 })),
            ("huge key size of an unknown algorithm", Standard(new StandardParts { AlgId = 0x6801, KeySize = 100_000 })),
            ("header flags differ from the stream flags", Standard(new StandardParts { HeaderFlags = 0x04 })),
            ("size extra is not 0", Standard(new StandardParts { SizeExtra = 1 })),
            ("header size below the fixed fields", Standard(new StandardParts { HeaderSize = 31 })),
            ("header size above the limit", Standard(new StandardParts { HeaderSize = 4097 })),
            ("header size beyond the stream", Standard(new StandardParts { HeaderSize = 3000 })),
            ("verifier salt size is not 16", Standard(new StandardParts { SaltSize = 15 })),
            ("verifier hash size is not 20", Standard(new StandardParts { VerifierHashSize = 32 })),
            ("verifier is truncated", Standard(new StandardParts { VerifierBytes = 71 })),
            ("verifier is missing", Standard(new StandardParts { VerifierBytes = 0 })),
            ("CSP name is not whole UTF-16 units", Standard(new StandardParts { OddExtraCspByte = 1 })),
            ("stream ends in the header size", Standard(new StandardParts())[..10]),
        ];

        foreach ((string name, byte[] info) in cases)
        {
            using var run = new Run();

            EncryptionInfoReadResult tried = run.TryRead(info);
            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Read(info), name);

            Assert.AreEqual("PS3208", tried.Rejection?.Descriptor.Code.Value, name);
            Assert.IsNull(tried.Standard, name);
            Assert.AreEqual("PS3208", exception.Code.Value, name);
        }
    }

    [TestMethod]
    public void TryReadStandard_ReadsWithoutAScopeAndRejectsAnotherScheme()
    {
        EncryptionInfoReadResult standard = EncryptionInfoReader.TryReadStandard(Standard(new StandardParts()));
        EncryptionInfoReadResult agile = EncryptionInfoReader.TryReadStandard(Agile(Descriptor()));

        Assert.IsNotNull(standard.Standard);
        Assert.AreEqual("PS3208", agile.Rejection!.Descriptor.Code.Value);
        Assert.AreEqual(EncryptedContainerScheme.Agile, agile.Container.Scheme);
    }

    [TestMethod]
    public void TryRead_CancelledScope_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancellation.Token);
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => EncryptionInfoReader.TryRead(Agile(Descriptor()), scope));
    }
}
