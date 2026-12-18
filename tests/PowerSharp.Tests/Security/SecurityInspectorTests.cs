// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Odf.Crypto;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Security;

/// <summary>
/// Tests of <see cref="SecurityInspector"/> (T32.03.04, FR-SEC-006, FR-SEC-007, FR-SEC-004, IR-SEC-003, FR-SEC-188, FR-SEC-200): what an inspection
/// reports without a password for agile, standard, RC4 CryptoAPI and ODF encryption, rights management, write protection, signatures and labels, and
/// that a password check goes through the verifier of the container only. The containers are built byte by byte; the algorithm identifiers, key sizes,
/// spin counts and names are literals from [MS-OFFCRYPTO] 2.3.4 and the ODF manifest, not computed by the code under test. The "blob counters" of the
/// task are a counting stream under the compound file, whose encrypted package is two megabytes: a check that touched the package would read more
/// than the descriptor and the directory.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-004")]
[Requirement("FR-SEC-006")]
[Requirement("FR-SEC-007")]
[Requirement("FR-SEC-188")]
[Requirement("FR-SEC-200")]
[Requirement("IR-SEC-003")]
public sealed class SecurityInspectorTests
{
    private const uint PlainToken = 0xE391C05F;
    private const uint EncryptedToken = 0xF3D1C4DF;
    private const string RightPassword = "PSMARK-right-pässwörd-4Hq7";
    private const string WrongPassword = "PSMARK-wrong-Xw3n";

    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string OriginType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string SignatureType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";
    private const string LabelsType = "http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels";

    private const string Ns = "http://schemas.microsoft.com/office/2006/encryption";
    private const string PasswordNs = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";
    private const string CertificateNs = "http://schemas.microsoft.com/office/2006/keyEncryptor/certificate";

    private const string OdfPresentation = "application/vnd.oasis.opendocument.presentation";

    private static readonly string[] s_bothPasswords = [RightPassword, WrongPassword];
    private static readonly string[] s_ps3207 = ["PS3207"];
    private static readonly string[] s_psa3102 = ["PSA3102"];

    private const string AesOdf =
        "<manifest:encryption-data manifest:checksum-type=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k\" manifest:checksum=\"AQIDBA==\">"
        + "<manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"CgsMDQ4PEBESExQV\"/>"
        + "<manifest:start-key-generation manifest:start-key-generation-name=\"http://www.w3.org/2001/04/xmlenc#sha256\" manifest:key-size=\"32\"/>"
        + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"100000\" manifest:salt=\"AP+Afw==\"/>"
        + "</manifest:encryption-data>";

    private const string BlowfishOdf =
        "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"AQ==\">"
        + "<manifest:algorithm manifest:algorithm-name=\"Blowfish CFB\" manifest:initialisation-vector=\"AAECAwQFBgc=\"/>"
        + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"16\" manifest:iteration-count=\"1024\" manifest:salt=\"AAAA\"/>"
        + "</manifest:encryption-data>";

    private const string OpenPgpOdf =
        "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"AQ==\">"
        + "<manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"AAECAw==\"/>"
        + "<manifest:keyinfo><manifest:encrypted-key><manifest:encryption-method manifest:algorithm=\"x\"/></manifest:encrypted-key></manifest:keyinfo>"
        + "</manifest:encryption-data>";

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

        public SecurityInspection Inspect(byte[] bytes, string? fileName = null, IEncryptionServices? services = null)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return SecurityInspector.Inspect(stream, Scope, fileName, services ?? new EncryptionServices());
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // A decryptor stand-in: it describes and verifies the one scheme it is made for, accepts one literal password, and counts what was asked of it.
    private sealed class FakeServices : IEncryptionServices
    {
        private readonly EncryptedContainerScheme _scheme;

        public FakeServices(EncryptedContainerScheme scheme, EncryptionDescription? description = null)
        {
            _scheme = scheme;
            Description = description;
        }

        public EncryptionDescription? Description { get; }

        public List<EncryptedContainerInfo> Opened { get; } = [];

        public List<string> Tried { get; } = [];

        public int Disposed { get; private set; }

        public EncryptionDescription? Describe(EncryptedContainerInfo container, Stream source, OperationScope scope)
        {
            return container.Scheme == _scheme ? Description : null;
        }

        public IPasswordVerifier? OpenVerifier(EncryptedContainerInfo container, Stream source, OperationScope scope)
        {
            if (container.Scheme != _scheme)
            {
                return null;
            }

            Opened.Add(container);
            Assert.AreEqual(0, source.Position, "The verifier gets the document from its start.");
            return new Verifier(this);
        }

        private sealed class Verifier : IPasswordVerifier
        {
            private readonly FakeServices _owner;

            public Verifier(FakeServices owner)
            {
                _owner = owner;
            }

            public bool Verify(SecretValue password)
            {
                string text = password.AsSpan().ToString();
                _owner.Tried.Add(text);
                return string.Equals(text, RightPassword, StringComparison.Ordinal);
            }

            public void Dispose()
            {
                _owner.Disposed++;
            }
        }
    }

    // A stream that counts the bytes read from it, the "blob counter" of a password check.
    private sealed class CountingStream : Stream
    {
        private readonly MemoryStream _inner;

        public CountingStream(byte[] bytes)
        {
            _inner = new MemoryStream(bytes, writable: false);
        }

        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = _inner.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = _inner.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    // ---- fixtures: OOXML encryption descriptors ----

    private static byte[] AgileDescriptor(string xml)
    {
        byte[] body = Encoding.UTF8.GetBytes(xml);
        byte[] bytes = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 0x40);
        body.CopyTo(bytes, 8);
        return bytes;
    }

    private static string AgileXml(
        int keyBits = 256,
        string hash = "SHA512",
        string chaining = "ChainingModeCBC",
        bool integrity = true,
        string? passwordKey = null,
        string cipher = "AES")
    {
        int hashSize = hash switch { "SHA1" => 20, "SHA256" => 32, "SHA384" => 48, _ => 64 };
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + $"<encryption xmlns=\"{Ns}\" xmlns:p=\"{PasswordNs}\" xmlns:c=\"{CertificateNs}\">"
            + $"<keyData saltSize=\"16\" blockSize=\"16\" keyBits=\"{keyBits}\" hashSize=\"{hashSize}\" cipherAlgorithm=\"{cipher}\" cipherChaining=\"{chaining}\" hashAlgorithm=\"{hash}\" saltValue=\"AAECAwQFBgcICQoLDA0ODw==\"/>"
            + (integrity ? $"<dataIntegrity encryptedHmacKey=\"{Zeros64}\" encryptedHmacValue=\"{Zeros64}\"/>" : string.Empty)
            + $"<keyEncryptors><keyEncryptor uri=\"{PasswordNs}\">{passwordKey ?? PasswordKey()}</keyEncryptor></keyEncryptors>"
            + "</encryption>";
    }

    // Base64 of 16, 32 and 64 zero bytes: the sizes of the encrypted values of an AES-256 and SHA-512 password key encryptor.
    private const string Zeros16 = "AAAAAAAAAAAAAAAAAAAAAA==";
    private const string Zeros32 = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
    private const string Zeros64 = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==";

    private static string PasswordKey(int spinCount = 100_000)
    {
        return $"<p:encryptedKey spinCount=\"{spinCount}\" saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" saltValue=\"AAECAwQFBgcICQoLDA0ODw==\" encryptedVerifierHashInput=\"{Zeros16}\" encryptedVerifierHashValue=\"{Zeros64}\" encryptedKeyValue=\"{Zeros32}\"/>";
    }

    // The standard EncryptionInfo: version, flags, the size of the header, the eight fixed fields of the header, a CSP name and the verifier
    // (salt size 16, salt, encrypted verifier, hash size 20, 32 bytes of encrypted hash).
    private static byte[] StandardDescriptor(uint algId, uint hashId, uint keySize, uint headerSizeOverride = 0, int truncateTo = 0)
    {
        byte[] csp = Encoding.Unicode.GetBytes("Microsoft Enhanced RSA and AES Cryptographic Provider\0");
        int headerSize = 32 + csp.Length;
        byte[] bytes = new byte[12 + headerSize + 72];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12 + headerSize), 16);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12 + headerSize + 4 + 32), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 0x24);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), headerSizeOverride != 0 ? headerSizeOverride : (uint)headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 0x24);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), algId);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), hashId);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), keySize);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(32), 0x18);
        csp.CopyTo(bytes, 12 + 32);
        return truncateTo > 0 ? bytes[..truncateTo] : bytes;
    }

    private static byte[] Container(byte[] encryptionInfo, int packageBytes = 5000)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", encryptionInfo);
        builder.Root.AddStream("EncryptedPackage", new byte[packageBytes]);
        return builder.Build();
    }

    // ---- fixtures: PPT ----

    private static byte[] CurrentUser(uint token)
    {
        byte[] bytes = new byte[40];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), token);
        return bytes;
    }

    private static byte[] Ppt(uint token, bool encryptedSummary = false, string? signatureStorage = null)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", new byte[6000]);
        builder.Root.AddStream("Current User", CurrentUser(token));
        if (encryptedSummary)
        {
            builder.Root.AddStream("EncryptedSummary", new byte[600]);
        }

        if (signatureStorage is not null)
        {
            builder.Root.AddStorage(signatureStorage).AddStream("Sig", new byte[10]);
        }

        return builder.Build();
    }

    // ---- fixtures: ODF ----

    private static string Entry(string path, string mediaType, string? encryption = null)
    {
        string open = "<manifest:file-entry manifest:full-path=\"" + path + "\" manifest:media-type=\"" + mediaType + "\"";
        return encryption is null ? open + "/>\n" : open + " manifest:size=\"2048\">" + encryption + "</manifest:file-entry>\n";
    }

    private static byte[] Odf(string? contentEncryption, string? metaEncryption = null, bool signed = false)
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + Entry("/", OdfPresentation)
            + Entry("content.xml", "text/xml", contentEncryption)
            + Entry("meta.xml", "text/xml", metaEncryption)
            + "</manifest:manifest>";
        const string Xml = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>";
        byte[] cipherBytes = [.. Enumerable.Range(0, 64).Select(static i => (byte)((i * 11) + 3))];
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(OdfPresentation));
        builder.Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest));
        builder.Add("content.xml", contentEncryption is null ? Encoding.ASCII.GetBytes(Xml) : cipherBytes);
        builder.Add("meta.xml", metaEncryption is null ? Encoding.ASCII.GetBytes(Xml.Replace("document-content", "document-meta", StringComparison.Ordinal)) : cipherBytes);
        if (signed)
        {
            builder.Add("META-INF/documentsignatures.xml", Encoding.ASCII.GetBytes("<ds:document-signatures xmlns:ds=\"urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0\"/>"));
        }

        return builder.Build();
    }

    // ---- fixtures: PPTX ----

    private static OpcBuilder Deck(string presentationXml)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocument, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationType, presentationXml);
        return builder;
    }

    private const string PresentationOpen = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">";

    private static string PlainPresentation => PresentationOpen + "<p:sldSz cx=\"9144000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>";

    // ---- OOXML: agile (FR-SEC-006) ----

    [TestMethod]
    public void Inspect_AgilePackage_ReportsKindCipherKeySizeHashSpinCountAndIntegrity()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Container(AgileDescriptor(AgileXml())));

        Assert.IsNull(inspection.Container.Rejection);
        Assert.AreEqual(EncryptedContainerScheme.Agile, inspection.Container.Scheme);
        Assert.AreEqual(DocumentFormat.Pptx, inspection.Container.Format);
        Assert.AreEqual(new EncryptionDescription(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, HasIntegrity: true), inspection.Encryption);
        Assert.IsTrue(inspection.IsDescriptorRead);
        Assert.AreEqual(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true), inspection.Encryption!.ToInfo());
        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsTrue(inspection.IsPasswordProtected);
        Assert.IsFalse(inspection.IsIrmProtected);
        Assert.AreEqual(0, run.Codes.Length, "An inspection reports nothing.");
    }

    [TestMethod]
    public void Inspect_AgilePackage_ReportsTheValuesOfTheKeyDataAndOfThePasswordEncryptor()
    {
        using var run = new Run();
        string passwordKey = PasswordKey(spinCount: 50_000);

        // The package key is AES-128 with CFB and SHA-256; the password key encryptor is stronger and must not leak into the key size or the hash.
        SecurityInspection inspection = run.Inspect(Container(AgileDescriptor(AgileXml(keyBits: 128, hash: "SHA256", chaining: "ChainingModeCFB", integrity: false, passwordKey: passwordKey))));

        Assert.AreEqual(new EncryptionDescription(EncryptionKind.Agile, "AES-CFB", 128, "SHA256", 50_000, HasIntegrity: false), inspection.Encryption);
    }

    [TestMethod]
    public void Inspect_AgilePackageWithoutPasswordEncryptor_HasNoSpinCount()
    {
        using var run = new Run();
        string xml = AgileXml(passwordKey: string.Empty)
            .Replace($"<keyEncryptor uri=\"{PasswordNs}\"></keyEncryptor>", $"<keyEncryptor uri=\"{CertificateNs}\"><c:encryptedKey spinCount=\"77\" keyBits=\"256\"/></keyEncryptor>", StringComparison.Ordinal);

        SecurityInspection inspection = run.Inspect(Container(AgileDescriptor(xml)));

        Assert.IsNotNull(inspection.Encryption);
        Assert.IsNull(inspection.Encryption.SpinCount, "Only a password key encryptor has a spin count that this report knows.");
        Assert.AreEqual(256, inspection.Encryption.KeyBits);
    }

    [TestMethod]
    public void Inspect_AgilePackage_NamesOnlyShortTokensOfTheDocument()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Container(AgileDescriptor(AgileXml(cipher: "AES&lt;script&gt;", hash: "Sha 256 with spaces and a very long name beyond the limit"))));

        Assert.AreEqual("Unknown-CBC", inspection.Encryption!.Cipher);
        Assert.AreEqual("Unknown", inspection.Encryption.Hash);
    }

    [TestMethod]
    public void Inspect_AgilePackage_DoesNotThrowForADamagedDescriptorAndReportsPS3208()
    {
        string noKeyData = AgileXml().Replace("keyData", "keyDatum", StringComparison.Ordinal);
        string[] damaged =
        [
            "this is not XML at all",
            AgileXml().Replace("<keyData saltSize=\"16\" blockSize=\"16\" keyBits=\"256\"", "<keyData saltSize=\"16\" blockSize=\"16\" keyBits=\"abc\"", StringComparison.Ordinal),
            AgileXml(keyBits: 0),
            AgileXml(keyBits: 99999),
            noKeyData,
            AgileXml().Replace("<encryption ", "<other ", StringComparison.Ordinal).Replace("</encryption>", "</other>", StringComparison.Ordinal),
            "<?xml version=\"1.0\"?><!DOCTYPE encryption [<!ENTITY x \"y\">]>" + AgileXml().Replace("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n", string.Empty, StringComparison.Ordinal),
            string.Empty,
        ];

        foreach (string xml in damaged)
        {
            using var run = new Run();
            SecurityInspection inspection = run.Inspect(Container(AgileDescriptor(xml)));

            Assert.IsNotNull(inspection.Container.Rejection, xml);
            Assert.AreEqual("PS3208", inspection.Container.Rejection.Descriptor.Code.Value, xml);
            Assert.IsTrue(inspection.Container.Rejection.IsStructural, xml);
            Assert.IsNull(inspection.Encryption, xml);
            Assert.IsTrue(inspection.IsEncrypted, xml);
            Assert.AreEqual(0, run.Codes.Length, "Inspect reports nothing; a load reports the rejection.");
        }
    }

    // ---- OOXML: standard (FR-SEC-006) ----

    [TestMethod]
    [DataRow((uint)0x660E, (uint)0x8004, (uint)128)]
    [DataRow((uint)0x660F, (uint)0x8004, (uint)192)]
    [DataRow((uint)0x6610, (uint)0x8004, (uint)256)]
    [DataRow((uint)0x0000, (uint)0x0000, (uint)128)] // algorithm and hash zero: the flags say AES, SHA-1 is the only hash.
    public void Inspect_StandardPackage_ReportsAesEcbSha1AndTheFixedSpinCount(uint algorithm, uint hash, uint keyBits)
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Container(StandardDescriptor(algorithm, hash, keyBits)));

        Assert.AreEqual(EncryptedContainerScheme.Standard, inspection.Container.Scheme);
        Assert.AreEqual(new EncryptionDescription(EncryptionKind.Standard, "AES-ECB", (int)keyBits, "SHA1", 50_000, HasIntegrity: false), inspection.Encryption);
        Assert.IsTrue(inspection.IsPasswordProtected);
    }

    [TestMethod]
    public void Inspect_StandardPackage_WithAnUnknownHashNamesItUnknown()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Container(StandardDescriptor(0x660E, 0x8003, 128)));

        Assert.AreEqual("Unknown", inspection.Encryption!.Hash);
    }

    [TestMethod]
    public void Inspect_StandardPackage_ReportsPS3208ForAHeaderThatIsShortOrContradictsItself()
    {
        (string Name, byte[] Info)[] damaged =
        [
            ("keysize does not match AES-128", StandardDescriptor(0x660E, 0x8004, 256)),
            ("zero key size", StandardDescriptor(0, 0x8004, 0)),
            ("huge key size", StandardDescriptor(0, 0x8004, 100_000)),
            ("header size below the fixed fields", StandardDescriptor(0x660E, 0x8004, 128, headerSizeOverride: 16)),
            ("header size beyond the limit", StandardDescriptor(0x660E, 0x8004, 128, headerSizeOverride: 70_000)),
            ("truncated header", StandardDescriptor(0x660E, 0x8004, 128, truncateTo: 30)),
            ("truncated before the header size", StandardDescriptor(0x660E, 0x8004, 128, truncateTo: 10)),
        ];

        foreach ((string name, byte[] info) in damaged)
        {
            using var run = new Run();
            SecurityInspection inspection = run.Inspect(Container(info));

            Assert.IsNotNull(inspection.Container.Rejection, name);
            Assert.AreEqual("PS3208", inspection.Container.Rejection.Descriptor.Code.Value, name);
            Assert.IsNull(inspection.Encryption, name);
        }
    }

    [TestMethod]
    public void Inspect_ExtensibleEncryption_IsEncryptedButNotPasswordProtectedAndReportsPS3207WithoutThrowing()
    {
        using var run = new Run();
        byte[] info = new byte[64];
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(2), 3);

        SecurityInspection inspection = run.Inspect(Container(info));

        Assert.AreEqual(EncryptedContainerScheme.Extensible, inspection.Container.Scheme);
        Assert.AreEqual("PS3207", inspection.Container.Rejection!.Descriptor.Code.Value);
        Assert.IsNull(inspection.Encryption);
        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsFalse(inspection.IsPasswordProtected);
        Assert.IsFalse(inspection.PropertiesReadable);
    }

    [TestMethod]
    public void Inspect_EncryptedPackage_HasNoReadableProperties()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Container(AgileDescriptor(AgileXml())));

        Assert.IsFalse(inspection.PropertiesReadable, "FR-SEC-007: the properties of an encrypted OOXML package are unavailable.");
        Assert.IsNull(inspection.IsWriteProtected);
        Assert.IsNull(inspection.HasSignatures);
        Assert.IsNull(inspection.HasSensitivityLabels);
        Assert.IsNull(inspection.Labels, "FR-SEC-188: the labels of an encrypted OOXML package are inside the encrypted package.");
    }

    [TestMethod]
    public void Inspect_AnEncryptionInfoTooShortForItsVersionHeader_ReportsPS3208()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Container([4, 0, 4, 0, 0x40]));

        Assert.AreEqual("PS3208", inspection.Container.Rejection!.Descriptor.Code.Value);
        Assert.IsTrue(inspection.Container.Rejection.IsStructural);
        Assert.IsNull(inspection.Encryption);
        Assert.IsTrue(inspection.IsEncrypted);
    }

    [TestMethod]
    public void Inspect_ADescribingDecryptor_ReplacesTheSummary()
    {
        using var run = new Run();
        var described = new EncryptionDescription(EncryptionKind.Agile, "AES-CBC", 192, "SHA384", 123_456, HasIntegrity: true);
        var services = new FakeServices(EncryptedContainerScheme.Agile, described);

        SecurityInspection inspection = run.Inspect(Container(AgileDescriptor(AgileXml())), services: new EncryptionServices(services));

        Assert.AreSame(described, inspection.Encryption);
        Assert.IsTrue(inspection.IsDescriptorRead);
    }

    // ---- PPT (FR-SEC-006, FR-SEC-007) ----

    [TestMethod]
    public void Inspect_EncryptedPpt_ReportsRc4WithTheDefaultKeySizeUntilADecryptorReadsTheSession()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Ppt(EncryptedToken), "deck.ppt");

        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, inspection.Container.Scheme);
        Assert.AreEqual(DocumentFormat.Ppt, inspection.Container.Format);
        Assert.AreEqual(new EncryptionDescription(EncryptionKind.Rc4CryptoApi, "RC4", 128, "SHA1", 50_000, HasIntegrity: false), inspection.Encryption);
        Assert.IsFalse(inspection.IsDescriptorRead, "The key size is PowerPoint's default, not a value of the file.");
        Assert.IsTrue(inspection.IsPasswordProtected);
        Assert.IsTrue(inspection.PropertiesReadable, "Without an EncryptedSummary stream the property sets are plaintext.");
    }

    [TestMethod]
    public void Inspect_EncryptedPpt_WithAnEncryptedSummaryStream_HasNoReadableProperties()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Ppt(EncryptedToken, encryptedSummary: true), "deck.pps");

        Assert.IsFalse(inspection.PropertiesReadable);
        Assert.AreEqual(DocumentFormat.Pps, inspection.Container.Format, "The extension selects the member of the PPT family.");
    }

    [TestMethod]
    public void Inspect_EncryptedPpt_UsesTheSessionDescriptionOfADecryptor()
    {
        using var run = new Run();
        var described = new EncryptionDescription(EncryptionKind.Rc4CryptoApi, "RC4", 56, "SHA1", 50_000, HasIntegrity: false);

        SecurityInspection inspection = run.Inspect(Ppt(EncryptedToken), services: new EncryptionServices(new FakeServices(EncryptedContainerScheme.Rc4CryptoApi, described)));

        Assert.AreSame(described, inspection.Encryption);
        Assert.IsTrue(inspection.IsDescriptorRead);
    }

    [TestMethod]
    public void Inspect_PlainPpt_IsNotEncryptedAndFindsBinarySignatureStorages()
    {
        using var run = new Run();

        SecurityInspection unsigned = run.Inspect(Ppt(PlainToken), "deck.ppt");
        SecurityInspection xmlSigned = run.Inspect(Ppt(PlainToken, signatureStorage: "_xmlsignatures"), "deck.ppt");
        SecurityInspection cryptoSigned = run.Inspect(Ppt(PlainToken, signatureStorage: "_signatures"), "deck.ppt");

        Assert.IsFalse(unsigned.IsEncrypted);
        Assert.IsNull(unsigned.Encryption);
        Assert.IsTrue(unsigned.PropertiesReadable);
        Assert.AreEqual(false, unsigned.HasSignatures);
        Assert.AreEqual(true, xmlSigned.HasSignatures);
        Assert.AreEqual(true, cryptoSigned.HasSignatures);
        Assert.IsNull(unsigned.IsWriteProtected, "PPT write protection is read by the task T32.04.05.");
    }

    // ---- ODF (FR-SEC-006, FR-ODP-340) ----

    [TestMethod]
    public void Inspect_EncryptedOdf_WithAes_ReportsTheAlgorithmsOfTheManifest()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(AesOdf));

        Assert.AreEqual(EncryptedContainerScheme.Odf, inspection.Container.Scheme);
        Assert.AreEqual(DocumentFormat.Odp, inspection.Container.Format);
        Assert.IsNull(inspection.Container.Rejection);
        Assert.AreEqual(new EncryptionDescription(null, "AES-CBC", 256, "SHA256", 100_000, HasIntegrity: false), inspection.Encryption);
        Assert.IsNull(inspection.Encryption!.ToInfo(), "EncryptionKind has no member for ODF.");
        Assert.IsTrue(inspection.IsDescriptorRead);
        Assert.IsTrue(inspection.IsPasswordProtected);
        Assert.IsTrue(inspection.PropertiesReadable, "meta.xml is not encrypted.");
        Assert.AreEqual(false, inspection.HasSignatures);
    }

    [TestMethod]
    public void Inspect_EncryptedOdf_WithBlowfish_ReportsTheLegacyCipherAndTheImpliedSha1()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(BlowfishOdf));

        Assert.AreEqual(new EncryptionDescription(null, "Blowfish-CFB", 128, "SHA1", 1024, HasIntegrity: false), inspection.Encryption);
    }

    [TestMethod]
    public void Inspect_EncryptedOdf_WithAnEncryptedMetaEntry_HasNoReadableProperties()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(AesOdf, metaEncryption: AesOdf, signed: true));

        Assert.IsFalse(inspection.PropertiesReadable);
        Assert.AreEqual(true, inspection.HasSignatures);
    }

    [TestMethod]
    public void Inspect_EncryptedOdf_WithOpenPgpKeys_IsDescribedAndRejectedWithPS2336()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(OpenPgpOdf));

        Assert.AreEqual("PS2336", inspection.Container.Rejection!.Descriptor.Code.Value);
        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsNotNull(inspection.Encryption);
        Assert.AreEqual("AES-CBC", inspection.Encryption.Cipher);
    }

    [TestMethod]
    public void Inspect_PlainOdf_IsNotEncrypted()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Odf(null, signed: true));

        Assert.IsFalse(inspection.IsEncrypted);
        Assert.IsNull(inspection.Encryption);
        Assert.IsTrue(inspection.PropertiesReadable);
        Assert.AreEqual(true, inspection.HasSignatures);
    }

    // ---- whole-package encryption (T23.20.03, FR-ODP-348) ----

    // The manifest of the archive lists only encrypted-package; its bytes are not a ciphertext of anything, so an inspection that passes has not decrypted it.
    private static byte[] WholePackage(string? encryption)
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + Entry("/", OdfPresentation)
            + Entry("encrypted-package", "application/octet-stream", encryption)
            + "</manifest:manifest>";
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(OdfPresentation));
        builder.Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest));
        builder.Add("encrypted-package", [.. Enumerable.Range(0, 96).Select(static i => (byte)((i * 13) + 5))]);
        return builder.Build();
    }

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void Inspect_WholePackageWithAesCbc_ReportsTheAlgorithmsOfTheEncryptedPackageEntry()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage));

        Assert.AreEqual(EncryptedContainerScheme.Odf, inspection.Container.Scheme);
        Assert.AreEqual(DocumentFormat.Odp, inspection.Container.Format);
        Assert.IsNull(inspection.Container.Rejection);
        Assert.AreEqual(new EncryptionDescription(null, "AES-CBC", 256, "SHA256", 1000, HasIntegrity: false), inspection.Encryption);
        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsTrue(inspection.IsPasswordProtected);
        Assert.IsTrue(inspection.IsDescriptorRead);
        Assert.IsFalse(inspection.PropertiesReadable, "meta.xml is inside the encrypted package.");
        Assert.IsNull(inspection.HasSignatures, "The signatures are inside the encrypted package.");
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void Inspect_WholePackageWithAesGcmAndArgon2_ReportsTheIntegrityAndTheArgon2Passes()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Convert.FromBase64String(EncryptedPackageFixtures.GcmPackage));

        Assert.AreEqual(EncryptedContainerScheme.Odf, inspection.Container.Scheme);
        Assert.AreEqual(new EncryptionDescription(null, "AES-GCM", 256, "SHA256", 2, HasIntegrity: true), inspection.Encryption);
        Assert.IsTrue(inspection.IsPasswordProtected);
    }

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void Inspect_WholePackageThatCannotBeDecrypted_IsReportedWithoutAPasswordAndWithoutDecrypting()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(WholePackage(AesOdf));

        Assert.AreEqual(EncryptedContainerScheme.Odf, inspection.Container.Scheme);
        Assert.AreEqual(new EncryptionDescription(null, "AES-CBC", 256, "SHA256", 100_000, HasIntegrity: false), inspection.Encryption);
        Assert.IsFalse(inspection.PropertiesReadable);
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void Inspect_WholePackageWithOpenPgpKeys_IsDescribedAndRejectedWithPS2336()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(WholePackage(OpenPgpOdf));

        Assert.AreEqual("PS2336", inspection.Container.Rejection!.Descriptor.Code.Value);
        Assert.IsTrue(inspection.IsEncrypted);
        Assert.AreEqual("AES-CBC", inspection.Encryption!.Cipher);
    }

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void CheckPassword_WholePackage_AsksTheVerifierOfTheOdfSchemeWithTheOuterArchive()
    {
        using var run = new Run();
        var odf = new FakeServices(EncryptedContainerScheme.Odf);
        using var stream = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);

        bool accepted = SecurityInspector.CheckPassword(stream, run.Scope, null, RightPassword, new EncryptionServices(odf));

        Assert.IsTrue(accepted);
        Assert.AreEqual(DocumentFormat.Odp, odf.Opened.Single().Format);
    }

    // ---- rights management (FR-SEC-200, FR-SEC-201) ----

    [TestMethod]
    public void Inspect_ADrmContentStream_ReportsIrmWithoutThrowing()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStream("\u0009DRMContent", new byte[300]);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);

        SecurityInspection inspection = run.Inspect(builder.Build());

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsFalse(inspection.IsPasswordProtected, "No password opens a rights-managed document.");
        Assert.IsNull(inspection.Container.Rejection);
        Assert.IsFalse(inspection.PropertiesReadable);
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Inspect_TheDrmTransformOfTheDataSpaces_ReportsIrm()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        CfbEntrySpec transforms = builder.Root.AddStorage("\u0006DataSpaces").AddStorage("TransformInfo");
        transforms.AddStorage("DRMEncryptedTransform").AddStream("\u0006Primary", new byte[20]);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        builder.Root.AddStream("EncryptionInfo", AgileDescriptor(AgileXml()));

        SecurityInspection inspection = run.Inspect(builder.Build());

        Assert.IsTrue(inspection.IsIrmProtected, "IRM wins over a descriptor that happens to be present.");
        Assert.IsNull(inspection.Encryption);
    }

    [TestMethod]
    public void Inspect_AnOrdinaryDataSpaceMap_IsNotIrm()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStorage("\u0006DataSpaces").AddStorage("TransformInfo").AddStorage("StrongEncryptionTransform").AddStream("\u0006Primary", new byte[20]);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        builder.Root.AddStream("EncryptionInfo", AgileDescriptor(AgileXml()));

        SecurityInspection inspection = run.Inspect(builder.Build());

        Assert.IsFalse(inspection.IsIrmProtected);
        Assert.AreEqual(EncryptedContainerScheme.Agile, inspection.Container.Scheme);
    }

    // ---- unencrypted PPTX: write protection, signatures, labels (IR-SEC-003, FR-SEC-188, FR-SEC-094) ----

    [TestMethod]
    public void Inspect_PlainPptx_WithoutProtection_ReportsNothingToReport()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Deck(PlainPresentation).Build());

        Assert.IsFalse(inspection.IsEncrypted);
        Assert.IsNull(inspection.Encryption);
        Assert.IsTrue(inspection.PropertiesReadable);
        Assert.AreEqual(false, inspection.IsWriteProtected);
        Assert.AreEqual(false, inspection.HasSignatures);
        Assert.AreEqual(false, inspection.HasSensitivityLabels);
        Assert.AreEqual(0, inspection.Labels!.Count);
    }

    [TestMethod]
    public void Inspect_PlainPptx_FindsTheModifyVerifierAmongTheChildrenOfThePresentation()
    {
        using var run = new Run();
        string verifier = "<p:modifyVerifier algorithmName=\"SHA-512\" hashValue=\"AAAA\" saltValue=\"AAAA\" spinValue=\"100000\"/>";
        string xml = PresentationOpen + "<p:sldSz cx=\"9144000\" cy=\"6858000\"/><p:defaultTextStyle><a:lvl1pPr xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"/></p:defaultTextStyle>" + verifier + "</p:presentation>";

        SecurityInspection inspection = run.Inspect(Deck(xml).Build());

        Assert.AreEqual(true, inspection.IsWriteProtected);
    }

    [TestMethod]
    public void Inspect_PlainPptx_IgnoresAModifyVerifierNestedInOtherContent()
    {
        using var run = new Run();
        string xml = PresentationOpen + "<p:extLst><p:ext uri=\"x\"><p:modifyVerifier/></p:ext></p:extLst></p:presentation>";

        SecurityInspection inspection = run.Inspect(Deck(xml).Build());

        Assert.AreEqual(false, inspection.IsWriteProtected, "Only a child of the presentation element is write protection (FR-SEC-090).");
    }

    [TestMethod]
    public void Inspect_PlainPptx_FindsSignaturesAndTheLabelPart()
    {
        using var run = new Run();
        OpcBuilder builder = Deck(PlainPresentation);
        builder.AddPackageRelationship(OriginType, "_xmlsignatures/origin.sigs", id: "rId3");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", "application/vnd.openxmlformats-package.digital-signature-origin", []);
        origin.AddRelationship(SignatureType, "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart(
            "/_xmlsignatures/sig1.xml",
            "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml",
            "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><Object><Manifest><Reference URI=\"/ppt/presentation.xml?ContentType=" + PresentationType + "\"/></Manifest></Object></Signature>");
        builder.AddPackageRelationship(LabelsType, "docMetadata/LabelInfo.xml", id: "rId4");
        builder.AddPart("/docMetadata/LabelInfo.xml", "application/vnd.ms-office.classificationlabels+xml", "<clbl:labelList xmlns:clbl=\"http://schemas.microsoft.com/office/2020/mipLabelMetadata\"/>");

        SecurityInspection inspection = run.Inspect(builder.Build());

        Assert.AreEqual(true, inspection.HasSignatures);
        Assert.AreEqual(true, inspection.HasSensitivityLabels);
        Assert.AreEqual(false, inspection.IsWriteProtected);
    }

    // ---- inspection reads no package (FR-SEC-004) ----

    [TestMethod]
    public void Inspect_ReadsTheDescriptorAndTheDirectoryOnly_NotTheEncryptedPackage()
    {
        using var run = new Run();
        using var counting = new CountingStream(Container(AgileDescriptor(AgileXml()), packageBytes: 2_000_000));

        SecurityInspection inspection = SecurityInspector.Inspect(counting, run.Scope, "deck.pptx", new EncryptionServices());

        Assert.AreEqual(EncryptedContainerScheme.Agile, inspection.Container.Scheme);
        Assert.IsTrue(counting.Length > 2_000_000);
        Assert.IsTrue(counting.BytesRead < 100_000, $"Inspect read {counting.BytesRead} bytes of a {counting.Length}-byte container.");
    }

    [TestMethod]
    public void Inspect_RestoresThePositionAndValidatesItsArguments()
    {
        using var run = new Run();
        using var stream = new MemoryStream(Container(AgileDescriptor(AgileXml())), writable: false);
        stream.Position = 17;

        _ = SecurityInspector.Inspect(stream, run.Scope, null, new EncryptionServices());

        Assert.AreEqual(17, stream.Position);
        Assert.ThrowsExactly<ArgumentNullException>(() => SecurityInspector.Inspect(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => SecurityInspector.Inspect(stream, null!));
        using var closed = new MemoryStream();
        closed.Dispose();
        Assert.ThrowsExactly<ArgumentException>(() => SecurityInspector.Inspect(closed, run.Scope));
    }

    // ---- CheckPassword (FR-SEC-006, FR-SEC-004) ----

    [TestMethod]
    public void CheckPassword_AcceptsTheRightPasswordAndRejectsAWrongOne_ThroughTheVerifierOnly()
    {
        using var run = new Run();
        var services = new FakeServices(EncryptedContainerScheme.Agile);
        byte[] container = Container(AgileDescriptor(AgileXml()));
        using var stream = new MemoryStream(container, writable: false);
        using var right = SecretValue.FromChars(RightPassword);
        using var wrong = SecretValue.FromChars(WrongPassword);

        bool accepted = SecurityInspector.CheckPassword(stream, run.Scope, null, right, services);
        bool rejected = SecurityInspector.CheckPassword(stream, run.Scope, null, wrong, services);

        Assert.IsTrue(accepted);
        Assert.IsFalse(rejected);
        CollectionAssert.AreEqual(s_bothPasswords, services.Tried, "The password reaches the verifier unchanged, as UTF-16 code units.");
        Assert.AreEqual(2, services.Opened.Count);
        Assert.AreEqual(EncryptedContainerScheme.Agile, services.Opened[0].Scheme);
        Assert.AreEqual(2, services.Disposed, "Every verifier is disposed after its check.");
        Assert.AreEqual(0, stream.Position, "The position is restored.");
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void CheckPassword_DecryptsNoPackageBytes()
    {
        using var run = new Run();
        var services = new FakeServices(EncryptedContainerScheme.Agile);
        using var counting = new CountingStream(Container(AgileDescriptor(AgileXml()), packageBytes: 2_000_000));
        using var right = SecretValue.FromChars(RightPassword);

        bool accepted = SecurityInspector.CheckPassword(counting, run.Scope, null, right, services);

        Assert.IsTrue(accepted);
        Assert.IsTrue(counting.BytesRead < 100_000, $"CheckPassword read {counting.BytesRead} bytes of a {counting.Length}-byte container; the verifier must not touch the package.");
    }

    [TestMethod]
    public void CheckPassword_OfAStringPassword_UsesTheSameVerifier()
    {
        using var run = new Run();
        var services = new FakeServices(EncryptedContainerScheme.Agile);
        using var stream = new MemoryStream(Container(AgileDescriptor(AgileXml())), writable: false);

        Assert.IsTrue(SecurityInspector.CheckPassword(stream, run.Scope, null, RightPassword, services));
        Assert.IsFalse(SecurityInspector.CheckPassword(stream, run.Scope, null, WrongPassword, services));
        Assert.IsFalse(SecurityInspector.CheckPassword(stream, run.Scope, null, string.Empty, services), "An empty password is passed on and is not the right one.");
        Assert.ThrowsExactly<ArgumentNullException>(() => SecurityInspector.CheckPassword(stream, run.Scope, null, (string)null!, services));
    }

    [TestMethod]
    public void CheckPassword_RoutesEachSchemeToItsVerifier()
    {
        using var run = new Run();
        var ppt = new FakeServices(EncryptedContainerScheme.Rc4CryptoApi);
        var odf = new FakeServices(EncryptedContainerScheme.Odf);
        var standard = new FakeServices(EncryptedContainerScheme.Standard);
        var services = new EncryptionServices(ppt, odf, standard);
        using var secret = SecretValue.FromChars(RightPassword);

        using (var stream = new MemoryStream(Ppt(EncryptedToken), writable: false))
        {
            Assert.IsTrue(SecurityInspector.CheckPassword(stream, run.Scope, "deck.pot", secret, services));
        }

        using (var stream = new MemoryStream(Odf(AesOdf), writable: false))
        {
            Assert.IsTrue(SecurityInspector.CheckPassword(stream, run.Scope, null, secret, services));
        }

        using (var stream = new MemoryStream(Container(StandardDescriptor(0x660E, 0x8004, 128)), writable: false))
        {
            Assert.IsTrue(SecurityInspector.CheckPassword(stream, run.Scope, null, secret, services));
        }

        Assert.AreEqual(DocumentFormat.Pot, ppt.Opened.Single().Format);
        Assert.AreEqual(DocumentFormat.Odp, odf.Opened.Single().Format);
        Assert.AreEqual(1, standard.Opened.Count);
    }

    [TestMethod]
    public void CheckPassword_OfADocumentThatIsNotPasswordEncrypted_IsFalseWithoutOpeningAVerifier()
    {
        using var run = new Run();
        var services = new FakeServices(EncryptedContainerScheme.Agile);
        using var secret = SecretValue.FromChars(RightPassword);
        var drm = new CfbBuilder();
        drm.Root.AddStream("\u0009DRMContent", new byte[100]);
        drm.Root.AddStream("EncryptedPackage", new byte[100]);

        (byte[] Bytes, string? Name)[] documents =
        [
            (Deck(PlainPresentation).Build(), null),
            (Odf(null), null),
            (Ppt(PlainToken), "deck.ppt"),
            (drm.Build(), null),
        ];
        foreach ((byte[] bytes, string? name) in documents)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            Assert.IsFalse(SecurityInspector.CheckPassword(stream, run.Scope, name, secret, services));
        }

        Assert.AreEqual(0, services.Opened.Count);
    }

    [TestMethod]
    public void CheckPassword_OfAnUnsupportedScheme_RaisesPS3207BeforeAnyVerifier()
    {
        using var run = new Run();
        var services = new FakeServices(EncryptedContainerScheme.Extensible);
        using var secret = SecretValue.FromChars(RightPassword);
        byte[] info = new byte[64];
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(0), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(2), 3);
        using var stream = new MemoryStream(Container(info), writable: false);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => SecurityInspector.CheckPassword(stream, run.Scope, null, secret, services));

        Assert.AreEqual("PS3207", exception.Code.Value);
        Assert.AreEqual(0, services.Opened.Count);
        CollectionAssert.AreEqual(s_ps3207, run.Codes);
    }

    [TestMethod]
    public void CheckPassword_WithoutADecryptorForTheScheme_RaisesFeatureNotSupportedAndReportsIt()
    {
        using var run = new Run();
        using var secret = SecretValue.FromChars(RightPassword);
        using var stream = new MemoryStream(Container(AgileDescriptor(AgileXml())), writable: false);

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => SecurityInspector.CheckPassword(stream, run.Scope, null, secret, new EncryptionServices(new FakeServices(EncryptedContainerScheme.Odf))));

        Assert.AreEqual("PSA3102", exception.Code.Value);
        CollectionAssert.AreEqual(s_psa3102, run.Codes);
        Assert.IsFalse(exception.Message.Contains(RightPassword, StringComparison.Ordinal), "No message carries a password.");
        Assert.AreEqual(0, stream.Position);
    }

    [TestMethod]
    public void CheckPassword_ValidatesItsArguments()
    {
        using var run = new Run();
        var services = new FakeServices(EncryptedContainerScheme.Agile);
        using var stream = new MemoryStream(Container(AgileDescriptor(AgileXml())), writable: false);
        var disposed = SecretValue.FromChars(RightPassword);
        disposed.Dispose();
        using var secret = SecretValue.FromChars(RightPassword);

        Assert.ThrowsExactly<ArgumentNullException>(() => SecurityInspector.CheckPassword(null!, run.Scope, null, secret, services));
        Assert.ThrowsExactly<ArgumentNullException>(() => SecurityInspector.CheckPassword(stream, null!, null, secret, services));
        Assert.ThrowsExactly<ArgumentNullException>(() => SecurityInspector.CheckPassword(stream, run.Scope, null, (SecretValue)null!, services));
        Assert.ThrowsExactly<ObjectDisposedException>(() => SecurityInspector.CheckPassword(stream, run.Scope, null, disposed, services));
        Assert.AreEqual(0, services.Opened.Count);
    }

    [TestMethod]
    public void CheckPassword_HonoursCancellationBeforeTheVerifier()
    {
        using var cancellation = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: cancellation.Token);
        var services = new FakeServices(EncryptedContainerScheme.Agile);
        using var secret = SecretValue.FromChars(RightPassword);
        using var stream = new MemoryStream(Container(AgileDescriptor(AgileXml())), writable: false);
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => SecurityInspector.CheckPassword(stream, scope, null, secret, services));
        Assert.AreEqual(0, services.Tried.Count);
    }

    [TestMethod]
    public void CheckPassword_VerifierFitsPasswordResolution_SoALoadChecksTheVerifierOnce()
    {
        using var run = new Run();
        var services = new FakeServices(EncryptedContainerScheme.Agile);
        using var stream = new MemoryStream(Container(AgileDescriptor(AgileXml())), writable: false);
        EncryptedContainerInfo container = EncryptedContainerDetector.Detect(stream, run.Scope);
        using var supplied = SecretValue.FromChars(RightPassword);
        var options = new LoadOptions { Password = supplied };

        using IPasswordVerifier verifier = services.OpenVerifier(container, stream, run.Scope)!;
        using SecretValue unlocked = PasswordResolution.Unlock(options, container.Format!.Value, run.Scope, verifier.Verify);

        Assert.AreEqual(1, services.Tried.Count, "The accepted password is verified once.");
    }
}
