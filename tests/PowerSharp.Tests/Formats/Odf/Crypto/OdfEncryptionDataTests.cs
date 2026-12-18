// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Crypto;

/// <summary>
/// Tests of <see cref="OdfEncryptionData"/> and <see cref="OdfEncryption"/> (T23.14.01, FR-ODP-340, FR-ODP-341, FR-ODP-342, FR-ODP-347,
/// FR-ODP-349): the encryption data of every manifest entry parsed with the typed views of the algorithm names, the checks that tell a supported
/// entry from an unsupported or damaged one (PS2336, PS3208), the gate that turns an encrypted package without a password into
/// <see cref="EncryptedDocumentException"/>, and what <c>Inspect</c> reports without a password. The packages are built byte by byte; the names,
/// sizes, Base64 values and counts are literals written from the manifest syntax of ODF 1.2 to 1.4, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-340")]
public sealed class OdfEncryptionDataTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private const string LoextNs = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    // 0x00..0x0F, 0x00..0x07 and 0x00..0x0B; 0x10..0x1F and 0x10..0x17; 0x20..0x3F; 0x40..0x53 (20 bytes).
    private const string Iv16 = "AAECAwQFBgcICQoLDA0ODw==";
    private const string Iv8 = "AAECAwQFBgc=";
    private const string Iv12 = "AAECAwQFBgcICQoL";
    private const string Salt16 = "EBESExQVFhcYGRobHB0eHw==";
    private const string Salt8 = "EBESExQVFhc=";
    private const string Sum32 = "ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8=";
    private const string Sum20 = "QEFCQ0RFRkdISUpLTE1OT1BRUlM=";

    private const string Aes256CbcName = "http://www.w3.org/2001/04/xmlenc#aes256-cbc";
    private const string Sha256Urn = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k";
    private const string Sha1Urn = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha1-1k";

    // LibreOffice 7 with the password-based AES-256 encryption of ODF 1.2 and later.
    private const string AesEncryption =
        "<manifest:encryption-data manifest:checksum-type=\"" + Sha256Urn + "\" manifest:checksum=\"" + Sum32 + "\">"
        + "<manifest:algorithm manifest:algorithm-name=\"" + Aes256CbcName + "\" manifest:initialisation-vector=\"" + Iv16 + "\"/>"
        + "<manifest:start-key-generation manifest:start-key-generation-name=\"http://www.w3.org/2000/09/xmldsig#sha256\" manifest:key-size=\"32\"/>"
        + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"100000\" manifest:salt=\"" + Salt16 + "\"/>"
        + "</manifest:encryption-data>";

    // OpenOffice.org 3 and LibreOffice 3: Blowfish in CFB mode, SHA-1 start key (implied), 1024 PBKDF2 iterations.
    private const string BlowfishEncryption =
        "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"" + Sum20 + "\">"
        + "<manifest:algorithm manifest:algorithm-name=\"Blowfish CFB\" manifest:initialisation-vector=\"" + Iv8 + "\"/>"
        + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"16\" manifest:iteration-count=\"1024\" manifest:salt=\"" + Salt8 + "\"/>"
        + "</manifest:encryption-data>";

    // ODF 1.4: AES-256-GCM (XML Encryption 1.1) with Argon2id; LibreOffice writes the Argon2 parameters in the loext namespace.
    private const string GcmEncryption =
        "<manifest:encryption-data>"
        + "<manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2009/xmlenc11#aes256-gcm\" manifest:initialisation-vector=\"" + Iv12 + "\"/>"
        + "<manifest:start-key-generation manifest:start-key-generation-name=\"http://www.w3.org/2001/04/xmlenc#sha256\" manifest:key-size=\"32\"/>"
        + "<manifest:key-derivation manifest:key-derivation-name=\"urn:org:documentfoundation:names:experimental:office:manifest:argon2id\" manifest:key-size=\"32\""
        + " manifest:salt=\"" + Salt16 + "\" loext:argon2-iterations=\"3\" loext:argon2-memory=\"65536\" loext:argon2-lanes=\"4\"/>"
        + "</manifest:encryption-data>";

    // An algorithm that the library does not implement: AES-128 in CBC mode.
    private static readonly string s_unsupportedEncryption = AesEncryption.Replace("aes256-cbc", "aes128-cbc", StringComparison.Ordinal);

    private static readonly string[] s_failureCodes = ["PSA3103"];
    private static readonly string[] s_cbcNames = [Aes256CbcName, "HTTP://WWW.W3.ORG/2001/04/XMLENC#AES256-CBC", " " + Aes256CbcName + " "];

    private static OdfEncryptionData Aes()
    {
        return new OdfEncryptionData(
            Sha256Urn,
            Bytes(0x20, 32),
            Aes256CbcName,
            Bytes(0, 16),
            "http://www.w3.org/2001/04/xmlenc#sha256",
            32,
            "PBKDF2",
            32,
            100_000,
            Bytes(0x10, 16),
            HasKeyInfo: false);
    }

    private static OdfEncryptionData Blowfish()
    {
        return new OdfEncryptionData(
            "SHA1/1K",
            Bytes(0x40, 20),
            "Blowfish CFB",
            Bytes(0, 8),
            null,
            null,
            "PBKDF2",
            16,
            1024,
            Bytes(0x10, 8),
            HasKeyInfo: false);
    }

    private static ImmutableArray<byte> Bytes(int first, int count)
    {
        return [.. Enumerable.Range(first, count).Select(static i => (byte)i)];
    }

    private static string Entry(string path, string mediaType, string? encryption = null)
    {
        string open = "<manifest:file-entry manifest:full-path=\"" + path + "\" manifest:media-type=\"" + mediaType + "\"";
        return encryption is null ? open + "/>\n" : open + " manifest:size=\"2048\">" + encryption + "</manifest:file-entry>\n";
    }

    // A package as LibreOffice writes it; the entries that the manifest lists as encrypted hold arbitrary bytes, since nothing here decrypts them.
    private static byte[] Odf(string? contentEncryption, string? picturesEncryption = null)
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" xmlns:loext=\"" + LoextNs + "\" manifest:version=\"1.3\">\n"
            + Entry("/", Presentation)
            + Entry("content.xml", "text/xml", contentEncryption)
            + Entry("Pictures/a.png", "image/png", picturesEncryption)
            + "</manifest:manifest>";
        const string Xml = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>";
        byte[] opaque = [.. Enumerable.Range(0, 64).Select(static i => (byte)((i * 7) + 1))];
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(Presentation));
        builder.Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest));
        builder.Add("content.xml", contentEncryption is null ? Encoding.ASCII.GetBytes(Xml) : opaque);
        builder.Add("Pictures/a.png", picturesEncryption is null ? [1, 2, 3] : opaque);
        return builder.Build();
    }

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

        public OdfManifest Manifest(byte[] package)
        {
            using var stream = new MemoryStream(package, writable: false);
            using var opened = OdfPackage.Open(stream, Scope);
            return opened.GetManifest();
        }

        public SecurityInspection Inspect(byte[] package)
        {
            using var stream = new MemoryStream(package, writable: false);
            return SecurityInspector.Inspect(stream, Scope, null, new EncryptionServices());
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // ---- parsing (FR-ODP-340, FR-ODP-341) ----

    [TestMethod]
    public void Manifest_AesEncryption_ParsesEveryValueAndTheTypedViews()
    {
        using var run = new Run();

        OdfManifest manifest = run.Manifest(Odf(AesEncryption));

        Assert.IsTrue(manifest.IsEncrypted);
        Assert.IsTrue(manifest.TryGetEntry("content.xml", out ManifestEntry? entry));
        OdfEncryptionData data = entry.Encryption!;
        Assert.AreEqual(Sha256Urn, data.ChecksumType);
        CollectionAssert.AreEqual(Bytes(0x20, 32).ToArray(), data.Checksum.ToArray());
        Assert.AreEqual(Aes256CbcName, data.AlgorithmName);
        CollectionAssert.AreEqual(Bytes(0, 16).ToArray(), data.InitialisationVector.ToArray());
        Assert.AreEqual(32, data.StartKeySize);
        Assert.AreEqual("PBKDF2", data.KeyDerivationName);
        Assert.AreEqual(32, data.KeySize);
        Assert.AreEqual(100_000, data.IterationCount);
        CollectionAssert.AreEqual(Bytes(0x10, 16).ToArray(), data.Salt.ToArray());
        Assert.IsNull(data.Argon2Iterations);
        Assert.AreEqual(OdfEntryCipher.Aes256Cbc, data.Cipher);
        Assert.AreEqual(OdfStartKeyHash.Sha256, data.StartKeyHash, "The xmldsig spelling of the hash is the one LibreOffice wrote for ODF 1.2.");
        Assert.AreEqual(OdfKeyDerivation.Pbkdf2HmacSha1, data.KeyDerivation);
        Assert.AreEqual(OdfChecksumKind.Sha256First1K, data.ChecksumKind);
        Assert.AreEqual(16, data.ExpectedInitialisationVectorLength);
        Assert.AreEqual(32, data.ExpectedKeyLength);
        Assert.AreEqual(32, data.ExpectedChecksumLength);
        Assert.IsTrue(data.IsSupportedForReading);
        Assert.IsNull(data.Check("content.xml"));
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Manifest_BlowfishEncryption_ImpliesSha1ForTheStartKey()
    {
        using var run = new Run();

        OdfManifest manifest = run.Manifest(Odf(BlowfishEncryption));

        Assert.IsTrue(manifest.TryGetEntry("content.xml", out ManifestEntry? entry));
        OdfEncryptionData data = entry.Encryption!;
        Assert.AreEqual(OdfEntryCipher.BlowfishCfb, data.Cipher);
        Assert.IsNull(data.StartKeyGenerationName);
        Assert.AreEqual(OdfStartKeyHash.Sha1, data.StartKeyHash);
        Assert.AreEqual(OdfChecksumKind.Sha1First1K, data.ChecksumKind);
        Assert.AreEqual(1024, data.IterationCount);
        CollectionAssert.AreEqual(Bytes(0, 8).ToArray(), data.InitialisationVector.ToArray());
        Assert.AreEqual(8, data.ExpectedInitialisationVectorLength);
        Assert.AreEqual(16, data.ExpectedKeyLength);
        Assert.AreEqual(20, data.ExpectedChecksumLength);
        Assert.IsNull(data.Check("content.xml"));
    }

    [TestMethod]
    [Requirement("FR-ODP-347")]
    public void Manifest_GcmWithArgon2id_ParsesTheLibreOfficeFormsAndIsSupported()
    {
        using var run = new Run();

        OdfManifest manifest = run.Manifest(Odf(GcmEncryption));

        Assert.IsTrue(manifest.TryGetEntry("content.xml", out ManifestEntry? entry));
        OdfEncryptionData data = entry.Encryption!;
        Assert.AreEqual(OdfEntryCipher.Aes256Gcm, data.Cipher);
        Assert.AreEqual(OdfKeyDerivation.Argon2id, data.KeyDerivation);
        Assert.AreEqual(OdfChecksumKind.None, data.ChecksumKind);
        Assert.AreEqual(3, data.Argon2Iterations);
        Assert.AreEqual(65536, data.Argon2MemoryKiB);
        Assert.AreEqual(4, data.Argon2Lanes);
        Assert.IsNull(data.IterationCount);
        Assert.AreEqual(12, data.ExpectedInitialisationVectorLength);
        Assert.IsTrue(data.IsSupportedForReading);
        Assert.IsNull(data.Check("content.xml"));
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Manifest_Argon2ParametersInTheManifestNamespace_AreRead()
    {
        string encryption = GcmEncryption.Replace("loext:argon2", "manifest:argon2", StringComparison.Ordinal);
        using var run = new Run();

        OdfManifest manifest = run.Manifest(Odf(encryption));

        Assert.IsTrue(manifest.TryGetEntry("content.xml", out ManifestEntry? entry));
        Assert.AreEqual(3, entry.Encryption!.Argon2Iterations);
        Assert.AreEqual(65536, entry.Encryption.Argon2MemoryKiB);
        Assert.AreEqual(4, entry.Encryption.Argon2Lanes);
    }

    [TestMethod]
    public void Manifest_EveryEncryptedEntryHasItsOwnData()
    {
        string second = AesEncryption.Replace(Salt16, "EBESExQVFhcYGRobHB0eIA==", StringComparison.Ordinal).Replace("100000", "120000", StringComparison.Ordinal);
        using var run = new Run();

        OdfManifest manifest = run.Manifest(Odf(AesEncryption, second));

        Assert.IsTrue(manifest.TryGetEntry("content.xml", out ManifestEntry? content));
        Assert.IsTrue(manifest.TryGetEntry("Pictures/a.png", out ManifestEntry? picture));
        Assert.AreEqual(100_000, content.Encryption!.IterationCount);
        Assert.AreEqual(120_000, picture.Encryption!.IterationCount);
        Assert.AreEqual((byte)0x20, picture.Encryption.Salt[15]);
        Assert.AreEqual((byte)0x1F, content.Encryption.Salt[15]);
    }

    // ---- typed views ----

    [TestMethod]
    public void Classify_AlgorithmNames_IgnoreCaseAndSpacing()
    {
        foreach (string name in s_cbcNames)
        {
            Assert.AreEqual(OdfEntryCipher.Aes256Cbc, OdfEncryptionData.Classify(name), name);
        }

        Assert.AreEqual(OdfEntryCipher.BlowfishCfb, OdfEncryptionData.Classify("blowfish cfb"));
        Assert.AreEqual(OdfEntryCipher.BlowfishCfb, OdfEncryptionData.Classify("urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#blowfish"));
        Assert.AreEqual(OdfEntryCipher.Aes256Gcm, OdfEncryptionData.Classify("http://www.w3.org/2009/xmlenc11#aes256-gcm"));
        Assert.AreEqual(OdfEntryCipher.Unknown, OdfEncryptionData.Classify("http://www.w3.org/2001/04/xmlenc#aes128-cbc"));
        Assert.AreEqual(OdfEntryCipher.Unknown, OdfEncryptionData.Classify(null));
        Assert.AreEqual(OdfEntryCipher.Unknown, OdfEncryptionData.Classify(string.Empty));
    }

    [TestMethod]
    [DataRow(null, "Sha1")]
    [DataRow("", "Sha1")]
    [DataRow("SHA1", "Sha1")]
    [DataRow("http://www.w3.org/2000/09/xmldsig#sha1", "Sha1")]
    [DataRow("http://www.w3.org/2000/09/xmldsig#sha256", "Sha256")]
    [DataRow("http://www.w3.org/2001/04/xmlenc#sha256", "Sha256")]
    [DataRow("http://www.w3.org/2001/04/xmlenc#sha512", "Sha512")]
    [DataRow("http://www.w3.org/2001/04/xmldsig-more#md5", "Unknown")]
    [DataRow("SHA256", "Unknown")]
    public void StartKeyHash_ByTheNameOfTheStartKeyGeneration(string? name, string expected)
    {
        Assert.AreEqual(expected, (Aes() with { StartKeyGenerationName = name }).StartKeyHash.ToString());
    }

    [TestMethod]
    [DataRow(null, "None")]
    [DataRow("", "None")]
    [DataRow("SHA1/1K", "Sha1First1K")]
    [DataRow(Sha1Urn, "Sha1First1K")]
    [DataRow(Sha256Urn, "Sha256First1K")]
    [DataRow("urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha512-1k", "Unknown")]
    public void ChecksumKind_ByTheChecksumType(string? type, string expected)
    {
        Assert.AreEqual(expected, (Aes() with { ChecksumType = type }).ChecksumKind.ToString());
    }

    [TestMethod]
    [DataRow("PBKDF2", "Pbkdf2HmacSha1")]
    [DataRow("pbkdf2", "Pbkdf2HmacSha1")]
    [DataRow("urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#pbkdf2", "Pbkdf2HmacSha1")]
    [DataRow("urn:org:documentfoundation:names:experimental:office:manifest:argon2id", "Argon2id")]
    [DataRow("urn:oasis:names:tc:opendocument:xmlns:manifest:1.5#argon2id", "Argon2id")]
    [DataRow("Argon2id", "Argon2id")]
    [DataRow("scrypt", "Unknown")]
    [DataRow(null, "Unknown")]
    public void KeyDerivation_ByTheDerivationName(string? name, string expected)
    {
        Assert.AreEqual(expected, (Aes() with { KeyDerivationName = name }).KeyDerivation.ToString());
    }

    // ---- Check: unsupported (PS2336) ----

    [TestMethod]
    public void Check_SupportedCombinations_AreAccepted()
    {
        Assert.IsNull(Aes().Check("content.xml"));
        Assert.IsNull((Aes() with { StartKeyGenerationName = "SHA1", StartKeySize = 20, ChecksumType = Sha1Urn, Checksum = Bytes(0x40, 20) }).Check("content.xml"));
        Assert.IsNull((Aes() with { ChecksumType = null, Checksum = [] }).Check("content.xml"), "An entry without a checksum cannot verify the password, but it can be decrypted.");
        Assert.IsNull((Aes() with { KeySize = null }).Check("content.xml"), "The key size follows from the cipher.");
        Assert.IsNull(Blowfish().Check("content.xml"));
        Assert.IsNull((Blowfish() with { StartKeyGenerationName = "SHA1", StartKeySize = 20 }).Check("content.xml"));
    }

    [TestMethod]
    public void Check_OpenPgpKeyTransport_IsUnsupported()
    {
        EncryptionRejection rejection = (Aes() with { HasKeyInfo = true }).Check("content.xml")!;

        AssertRejected(rejection, "PS2336", structural: false, "content.xml");
    }

    [TestMethod]
    public void Check_AnAlgorithmThatIsNotImplemented_IsUnsupported()
    {
        AssertRejected((Aes() with { AlgorithmName = "http://www.w3.org/2001/04/xmlenc#aes128-cbc" }).Check("Pictures/a.png")!, "PS2336", structural: false, "Pictures/a.png");
        AssertRejected((Aes() with { AlgorithmName = null }).Check("a")!, "PS2336", structural: false, "a");
        AssertRejected((Aes() with { KeyDerivationName = "scrypt" }).Check("a")!, "PS2336", structural: false, "a");
        AssertRejected((Aes() with { KeyDerivationName = null }).Check("a")!, "PS2336", structural: false, "a");
        AssertRejected((Aes() with { StartKeyGenerationName = "http://www.w3.org/2001/04/xmlenc#sha512" }).Check("a")!, "PS2336", structural: false, "a");
        AssertRejected((Aes() with { StartKeyGenerationName = "md5" }).Check("a")!, "PS2336", structural: false, "a");
        AssertRejected((Aes() with { ChecksumType = "urn:x#crc32" }).Check("a")!, "PS2336", structural: false, "a");
    }

    [TestMethod]
    public void Check_BlowfishWithAnythingButASha1StartKey_IsUnsupported()
    {
        OdfEncryptionData sha256 = Blowfish() with { StartKeyGenerationName = "http://www.w3.org/2001/04/xmlenc#sha256", StartKeySize = 32 };

        AssertRejected(sha256.Check("content.xml")!, "PS2336", structural: false, "content.xml");
    }

    [TestMethod]
    [Requirement("FR-ODP-347")]
    public void Check_Argon2idWithAes256Cbc_IsSupportedAndWithBlowfishIsNot()
    {
        OdfEncryptionData data = Aes() with { KeyDerivationName = "Argon2id", Argon2Iterations = 2, Argon2MemoryKiB = 19456, Argon2Lanes = 1 };
        OdfEncryptionData blowfish = Blowfish() with { KeyDerivationName = "Argon2id", Argon2Iterations = 2, Argon2MemoryKiB = 19456, Argon2Lanes = 1 };

        Assert.IsNull(data.Check("content.xml"));
        AssertRejected(blowfish.Check("content.xml")!, "PS2336", structural: false, "content.xml");
    }

    // ---- Check: damaged (PS3208) ----

    [TestMethod]
    [DataRow(0, DisplayName = "empty")]
    [DataRow(12, DisplayName = "the length of a GCM nonce")]
    [DataRow(17, DisplayName = "one byte too long")]
    public void Check_AesWithAWrongInitialisationVectorLength_IsDamaged(int length)
    {
        OdfEncryptionData data = Aes() with { InitialisationVector = Bytes(0, length) };

        AssertRejected(data.Check("content.xml")!, "PS3208", structural: true, "content.xml");
    }

    [TestMethod]
    public void Check_BlowfishWithASixteenByteInitialisationVector_IsDamaged()
    {
        AssertRejected((Blowfish() with { InitialisationVector = Bytes(0, 16) }).Check("content.xml")!, "PS3208", structural: true, "content.xml");
    }

    [TestMethod]
    public void Check_MissingOrInvalidParameters_AreDamaged()
    {
        AssertRejected((Aes() with { Salt = [] }).Check("a")!, "PS3208", structural: true, "a");
        AssertRejected((Aes() with { Salt = default }).Check("a")!, "PS3208", structural: true, "a");
        AssertRejected((Aes() with { IterationCount = null }).Check("a")!, "PS3208", structural: true, "a");
        AssertRejected((Aes() with { IterationCount = 10_000_001 }).Check("a")!, "PS3208", structural: true, "a");
        AssertRejected((Aes() with { KeySize = 16 }).Check("a")!, "PS3208", structural: true, "a");
        AssertRejected((Blowfish() with { KeySize = 32 }).Check("a")!, "PS3208", structural: true, "a");
        AssertRejected((Aes() with { Checksum = Bytes(0x20, 20) }).Check("a")!, "PS3208", structural: true, "a");
        AssertRejected((Blowfish() with { Checksum = [] }).Check("a")!, "PS3208", structural: true, "a");
    }

    [TestMethod]
    public void Check_TheLargestAcceptedIterationCount_IsAccepted()
    {
        Assert.IsNull((Aes() with { IterationCount = 10_000_000 }).Check("a"));
        Assert.IsNull((Aes() with { IterationCount = 1 }).Check("a"));
    }

    [TestMethod]
    public void Check_TheRejectionMessage_NamesNoValueOfTheDocument()
    {
        EncryptionRejection rejection = (Aes() with { AlgorithmName = "PSMARK-secret-algorithm" }).Check("content.xml")!;

        Assert.IsFalse(rejection.Message.Contains("PSMARK", StringComparison.Ordinal));
    }

    // ---- Classify and Unlock (FR-ODP-340) ----

    [TestMethod]
    public void Classify_PlainPackage_IsNotEncrypted()
    {
        using var run = new Run();

        EncryptedContainerInfo info = OdfEncryption.Classify(run.Manifest(Odf(null)), DocumentFormat.Odp);

        Assert.AreEqual(EncryptedContainerScheme.None, info.Scheme);
        Assert.IsNull(info.Rejection);
    }

    [TestMethod]
    public void Classify_AesAndBlowfishEntries_AreAcceptedAsOdf()
    {
        using var run = new Run();

        EncryptedContainerInfo info = OdfEncryption.Classify(run.Manifest(Odf(AesEncryption, BlowfishEncryption)), DocumentFormat.Odp);

        Assert.AreEqual(EncryptedContainerScheme.Odf, info.Scheme);
        Assert.AreEqual(DocumentFormat.Odp, info.Format);
        Assert.IsNull(info.Rejection);
        Assert.IsTrue(info.IsSupported);
    }

    [TestMethod]
    public void Classify_ASecondEntryThatCannotBeDecrypted_RejectsThePackageAndNamesTheEntry()
    {
        using var run = new Run();

        EncryptedContainerInfo info = OdfEncryption.Classify(run.Manifest(Odf(AesEncryption, s_unsupportedEncryption)), DocumentFormat.Odp);

        Assert.AreEqual(EncryptedContainerScheme.Odf, info.Scheme);
        AssertRejected(info.Rejection!, "PS2336", structural: false, "Pictures/a.png");
        Assert.IsFalse(info.IsSupported);
    }

    [TestMethod]
    public void Classify_OpenPgpKeyTransport_KeepsTheRejectionOfTheDetector()
    {
        string openPgp = AesEncryption.Replace("</manifest:encryption-data>", "<manifest:keyinfo/></manifest:encryption-data>", StringComparison.Ordinal);
        using var run = new Run();

        EncryptedContainerInfo info = OdfEncryption.Classify(run.Manifest(Odf(openPgp)), DocumentFormat.Odp);

        Assert.AreEqual("PS2336", info.Rejection!.Descriptor.Code.Value);
        Assert.AreEqual("META-INF/manifest.xml", info.Rejection.PartName);
    }

    [TestMethod]
    public void Classify_NullManifest_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfEncryption.Classify(null!, DocumentFormat.Odp));
    }

    [TestMethod]
    public void Unlock_EncryptedPackageWithoutAPassword_ThrowsEncryptedDocumentExceptionAndVerifiesNothing()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(AesEncryption));
        int verified = 0;

        EncryptedDocumentException exception = Assert.ThrowsExactly<EncryptedDocumentException>(
            () => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, new LoadOptions(), run.Scope, _ => ++verified > 0));

        Assert.AreEqual(0, verified);
        Assert.AreEqual(PasswordResolution.FailureCode, exception.Code);
        CollectionAssert.AreEqual(s_failureCodes, run.Codes);
    }

    [TestMethod]
    public void Unlock_BlowfishPackageWithoutAPassword_ThrowsEncryptedDocumentException()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(BlowfishEncryption));

        Assert.ThrowsExactly<EncryptedDocumentException>(
            () => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, new LoadOptions(), run.Scope, _ => true));
    }

    [TestMethod]
    public void Unlock_ProviderThatCancels_ThrowsEncryptedDocumentException()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(AesEncryption));
        var requests = new List<PasswordRequest>();
        var options = new LoadOptions
        {
            PasswordProvider = request =>
            {
                requests.Add(request);
                return null;
            },
        };

        Assert.ThrowsExactly<EncryptedDocumentException>(() => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, options, run.Scope, _ => true));

        Assert.AreEqual(1, requests.Count);
        Assert.AreEqual(DocumentFormat.Odp, requests[0].Format);
    }

    [TestMethod]
    public void Unlock_WrongPassword_ThrowsInvalidPasswordException()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(AesEncryption));
        using var wrong = SecretValue.FromChars("PSMARK-wrong");
        var options = new LoadOptions { Password = wrong, MaxPasswordAttempts = 1 };

        Assert.ThrowsExactly<InvalidPasswordException>(() => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, options, run.Scope, _ => false));
    }

    [TestMethod]
    public void Unlock_RightPassword_ReturnsACopyOfTheSecret()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(AesEncryption));
        using var given = SecretValue.FromChars("PSMARK-right");
        var options = new LoadOptions { Password = given };

        using SecretValue? unlocked = OdfEncryption.Unlock(manifest, DocumentFormat.Odp, options, run.Scope, static p => new string(p.AsSpan()) == "PSMARK-right");

        Assert.IsNotNull(unlocked);
        Assert.AreEqual("PSMARK-right", new string(unlocked.AsSpan()));
    }

    [TestMethod]
    public void Unlock_PlainPackage_NeedsNoPasswordAndReturnsNull()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(null));

        SecretValue? unlocked = OdfEncryption.Unlock(manifest, DocumentFormat.Odp, new LoadOptions(), run.Scope, _ => throw new InvalidOperationException("not called"));

        Assert.IsNull(unlocked);
    }

    [TestMethod]
    public void Unlock_UnsupportedAlgorithm_FailsBeforeThePasswordIsAskedFor()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(s_unsupportedEncryption));
        bool asked = false;
        var options = new LoadOptions
        {
            PasswordProvider = _ =>
            {
                asked = true;
                return null;
            },
        };

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, options, run.Scope, _ => true));

        Assert.IsFalse(asked, "A password cannot help with an algorithm that is not read.");
        Assert.AreEqual("PS2336", exception.Code.Value);
    }

    [TestMethod]
    public void Unlock_DamagedEncryptionData_ThrowsCorruptDocumentException()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(AesEncryption.Replace(Iv16, Iv8, StringComparison.Ordinal)));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, new LoadOptions(), run.Scope, _ => true));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void Unlock_NullArguments_Throw()
    {
        using var run = new Run();
        OdfManifest manifest = run.Manifest(Odf(null));

        Assert.ThrowsExactly<ArgumentNullException>(() => OdfEncryption.Unlock(null!, DocumentFormat.Odp, new LoadOptions(), run.Scope, _ => true));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, null!, run.Scope, _ => true));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, new LoadOptions(), null!, _ => true));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, new LoadOptions(), run.Scope, null!));
    }

    // ---- Inspect (FR-ODP-340) ----

    [TestMethod]
    public void Inspect_AesPackage_ReportsTheAlgorithmsWithoutAPassword()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(AesEncryption));

        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsTrue(inspection.IsPasswordProtected);
        Assert.AreEqual(EncryptedContainerScheme.Odf, inspection.Container.Scheme);
        Assert.IsNull(inspection.Container.Rejection);
        Assert.AreEqual(new EncryptionDescription(null, "AES-CBC", 256, "SHA256", 100_000, HasIntegrity: false), inspection.Encryption);
    }

    [TestMethod]
    public void Inspect_BlowfishPackage_ReportsTheLegacyCipher()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(BlowfishEncryption));

        Assert.AreEqual(new EncryptionDescription(null, "Blowfish-CFB", 128, "SHA1", 1024, HasIntegrity: false), inspection.Encryption);
    }

    [TestMethod]
    public void Inspect_GcmPackage_ReportsAuthenticationAndTheArgon2Passes()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(GcmEncryption));

        Assert.AreEqual(new EncryptionDescription(null, "AES-GCM", 256, "SHA256", 3, HasIntegrity: true), inspection.Encryption);
    }

    [TestMethod]
    public void Inspect_UnknownAlgorithm_IsReportedAsUnknownWithoutQuotingIt()
    {
        string unknown = AesEncryption.Replace(Aes256CbcName, "PSMARK-cipher", StringComparison.Ordinal).Replace("manifest:key-size=\"32\" manifest:iteration", "manifest:key-size=\"24\" manifest:iteration", StringComparison.Ordinal);
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(unknown));

        Assert.AreEqual(new EncryptionDescription(null, "Unknown", 192, "SHA256", 100_000, HasIntegrity: false), inspection.Encryption);
    }

    [TestMethod]
    public void Inspect_ContentEntryIsDescribedBeforeOtherEntries()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(BlowfishEncryption, AesEncryption));

        Assert.AreEqual("Blowfish-CFB", inspection.Encryption!.Cipher);
    }

    private static void AssertRejected(EncryptionRejection rejection, string code, bool structural, string partName)
    {
        Assert.AreEqual(code, rejection.Descriptor.Code.Value);
        Assert.AreEqual(structural, rejection.IsStructural);
        Assert.AreEqual(partName, rejection.PartName);
        Assert.IsFalse(string.IsNullOrWhiteSpace(rejection.Message));
    }
}
