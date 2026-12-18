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

namespace PowerSharp.Tests.Security;

/// <summary>
/// Tests of <see cref="EncryptedContainerDetector"/> (T32.03.02, FR-SEC-001, FR-SEC-002, FR-SEC-011): one fixture per scheme (agile, standard,
/// extensible, RC4 standard and unknown OOXML versions, encrypted and plain PPT, AES and OpenPGP ODF), the routing and the codes of the
/// rejections. The compound files and ZIP archives are built byte by byte; the versions, flag values, codes and format families are literals
/// taken from [MS-OFFCRYPTO] 2.3.4 and spec 32 section 4.1, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-001")]
[Requirement("FR-SEC-002")]
[Requirement("FR-SEC-011")]
public sealed class EncryptedContainerDetectorTests
{
    private const uint PlainToken = 0xE391C05F;
    private const uint EncryptedToken = 0xF3D1C4DF;

    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string Template = "application/vnd.oasis.opendocument.presentation-template";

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

        public EncryptedContainerInfo Classify(byte[] bytes, string? fileName = null)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return EncryptedContainerDetector.Classify(stream, Scope, fileName);
        }

        public EncryptedContainerInfo Detect(byte[] bytes, string? fileName = null)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return EncryptedContainerDetector.Detect(stream, Scope, fileName);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // ---- fixtures ----

    // EncryptionInfo: version, then the flags (or the agile reserved value), then filler for the rest of the descriptor.
    private static byte[] EncryptionInfo(ushort major, ushort minor, uint flags, int length = 256)
    {
        byte[] bytes = new byte[Math.Max(length, 8)];
        for (int i = 8; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((i * 7) % 251);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), major);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), minor);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), flags);
        return bytes[..length];
    }

    private static byte[] OoxmlContainer(byte[] encryptionInfo)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", encryptionInfo);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        return builder.Build();
    }

    private static byte[] OoxmlContainer(ushort major, ushort minor, uint flags)
    {
        return OoxmlContainer(EncryptionInfo(major, minor, flags));
    }

    // A CurrentUserAtom: record header (type 0x0FF6), size 0x14, header token, then the rest of the atom.
    private static byte[] CurrentUser(uint token)
    {
        byte[] bytes = new byte[40];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), token);
        return bytes;
    }

    private static byte[] Ppt(uint token)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", new byte[6000]);
        builder.Root.AddStream("Current User", CurrentUser(token));
        return builder.Build();
    }

    private static byte[] WordDocument()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("WordDocument", new byte[2000]);
        builder.Root.AddStream("1Table", new byte[1000]);
        return builder.Build();
    }

    private static string Entry(string path, string mediaType, string? encryption = null)
    {
        string open = "<manifest:file-entry manifest:full-path=\"" + path + "\" manifest:media-type=\"" + mediaType + "\"";
        return encryption is null ? open + "/>\n" : open + " manifest:size=\"2048\">" + encryption + "</manifest:file-entry>\n";
    }

    private const string AesEncryption =
        "<manifest:encryption-data manifest:checksum-type=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k\" manifest:checksum=\"AQIDBA==\">"
        + "<manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"CgsMDQ4PEBESExQV\"/>"
        + "<manifest:start-key-generation manifest:start-key-generation-name=\"http://www.w3.org/2001/04/xmlenc#sha256\" manifest:key-size=\"32\"/>"
        + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"100000\" manifest:salt=\"AP+Afw==\"/>"
        + "</manifest:encryption-data>";

    private const string BlowfishEncryption =
        "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"AQ==\">"
        + "<manifest:algorithm manifest:algorithm-name=\"Blowfish CFB\" manifest:initialisation-vector=\"AAECAwQFBgc=\"/>"
        + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"16\" manifest:iteration-count=\"1024\" manifest:salt=\"AAAA\"/>"
        + "</manifest:encryption-data>";

    private const string OpenPgpEncryption =
        "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"AQ==\">"
        + "<manifest:algorithm manifest:algorithm-name=\"http://www.w3.org/2001/04/xmlenc#aes256-cbc\" manifest:initialisation-vector=\"AAECAw==\"/>"
        + "<manifest:keyinfo><manifest:encrypted-key><manifest:encryption-method manifest:algorithm=\"x\"/></manifest:encrypted-key></manifest:keyinfo>"
        + "</manifest:encryption-data>";

    // A package as LibreOffice writes it; the entries listed in the manifest as encrypted carry arbitrary bytes, since nothing here decrypts them.
    private static byte[] Odf(string mediaType, string? encryption)
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + Entry("/", mediaType)
            + Entry("content.xml", "text/xml", encryption)
            + Entry("styles.xml", "text/xml")
            + "</manifest:manifest>";
        const string Xml = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>";
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(mediaType));
        builder.Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest));
        builder.Add("content.xml", encryption is null ? Encoding.ASCII.GetBytes(Xml) : [.. Enumerable.Range(0, 64).Select(static i => (byte)((i * 11) + 3))]);
        builder.Add("styles.xml", Encoding.ASCII.GetBytes(Xml.Replace("document-content", "document-styles", StringComparison.Ordinal)));
        return builder.Build();
    }

    // A whole-package archive (FR-ODP-348): the manifest lists only the entry encrypted-package, whose bytes here are not a ciphertext of anything, so a
    // test that passes has not decrypted it.
    private static byte[] WholePackage(string mediaType, string? encryption)
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + Entry("/", mediaType)
            + Entry("encrypted-package", "application/octet-stream", encryption)
            + "</manifest:manifest>";
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(mediaType));
        builder.Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest));
        builder.Add("encrypted-package", [.. Enumerable.Range(0, 96).Select(static i => (byte)((i * 13) + 5))]);
        return builder.Build();
    }

    private static void AssertRejected(EncryptedContainerInfo info, string code, bool structural, string part)
    {
        Assert.IsNotNull(info.Rejection);
        Assert.AreEqual(code, info.Rejection.Descriptor.Code.Value);
        Assert.AreEqual(structural, info.Rejection.IsStructural);
        Assert.AreEqual(part, info.Rejection.PartName);
        Assert.IsTrue(info.IsEncrypted);
        Assert.IsFalse(info.IsSupported);
    }

    // ---- OOXML packages (FR-SEC-001, FR-SEC-002) ----

    [TestMethod]
    public void Detect_AgilePackage_IsRoutedToTheAgileDecryptorAsAPptxFamilyDocument()
    {
        using var run = new Run();

        EncryptedContainerInfo info = run.Detect(OoxmlContainer(4, 4, 0x40));

        Assert.AreEqual(EncryptedContainerScheme.Agile, info.Scheme);
        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.AreEqual(new EncryptionVersion(4, 4, 0x40), info.Version);
        Assert.IsNull(info.Rejection);
        Assert.IsTrue(info.IsEncrypted);
        Assert.IsTrue(info.IsSupported);
        Assert.AreEqual(0, run.Codes.Length, "A supported scheme reports nothing.");
    }

    [TestMethod]
    [DataRow((ushort)2, (uint)0x24)]
    [DataRow((ushort)3, (uint)0x24)]
    [DataRow((ushort)4, (uint)0x24)]
    [DataRow((ushort)4, (uint)0x2C)] // fDocProps does not change the scheme.
    public void Detect_StandardPackage_IsRoutedToTheStandardDecryptor(ushort major, uint flags)
    {
        using var run = new Run();

        EncryptedContainerInfo info = run.Detect(OoxmlContainer(major, 2, flags));

        Assert.AreEqual(EncryptedContainerScheme.Standard, info.Scheme);
        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.AreEqual(new EncryptionVersion(major, 2, flags), info.Version);
        Assert.IsTrue(info.IsSupported);
    }

    [TestMethod]
    [DataRow((ushort)3)]
    [DataRow((ushort)4)]
    public void Detect_ExtensibleEncryption_RaisesPS3207(ushort major)
    {
        using var run = new Run();
        byte[] container = OoxmlContainer(major, 3, 0x10);

        EncryptedContainerInfo described = run.Classify(container);
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Detect(container));

        Assert.AreEqual(EncryptedContainerScheme.Extensible, described.Scheme);
        AssertRejected(described, "PS3207", structural: false, "EncryptionInfo");
        Assert.AreEqual("PS3207", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3207, run.Codes, "Only the throwing call reports; Classify does not.");
        Assert.IsFalse(exception.Message.Contains("0x", StringComparison.Ordinal), "The message carries no raw bytes of the document.");
    }

    [TestMethod]
    [DataRow((ushort)4, (ushort)2, (uint)0x04, "fAES")] // RC4 standard encryption: CryptoAPI without AES.
    [DataRow((ushort)3, (ushort)2, (uint)0x0C, "fAES")]
    [DataRow((ushort)1, (ushort)0, (uint)0, "1.0")]
    [DataRow((ushort)1, (ushort)1, (uint)0, "1.1")] // binary RC4 is not an Office package scheme.
    [DataRow((ushort)4, (ushort)5, (uint)0x40, "4.5")]
    [DataRow((ushort)5, (ushort)4, (uint)0x40, "5.4")]
    [DataRow((ushort)2, (ushort)4, (uint)0x40, "2.4")]
    [DataRow((ushort)3, (ushort)4, (uint)0x40, "3.4")] // agile needs major 4.
    [DataRow((ushort)0, (ushort)0, (uint)0, "0.0")]
    public void Detect_UnsupportedOrUnknownVersion_RaisesPS3207(ushort major, ushort minor, uint flags, string mention)
    {
        using var run = new Run();
        byte[] container = OoxmlContainer(major, minor, flags);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Detect(container));

        Assert.AreEqual("PS3207", exception.Code.Value);
        StringAssert.Contains(exception.Message, mention);
        CollectionAssert.AreEqual(s_ps3207, run.Codes);
        Assert.AreEqual("EncryptionInfo", exception.Location?.PartName);
    }

    [TestMethod]
    [DataRow((ushort)4, (ushort)4, (uint)0x41)] // agile with a wrong reserved value
    [DataRow((ushort)4, (ushort)4, (uint)0)]
    [DataRow((ushort)4, (ushort)2, (uint)0x20)] // standard without fCryptoAPI
    [DataRow((ushort)3, (ushort)2, (uint)0)]
    public void Detect_DamagedHeader_RaisesPS3208(ushort major, ushort minor, uint flags)
    {
        using var run = new Run();
        byte[] container = OoxmlContainer(major, minor, flags);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Detect(container));

        Assert.AreEqual("PS3208", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3208, run.Codes);
        Assert.AreEqual("EncryptionInfo", exception.PartName);
        AssertRejected(run.Classify(container), "PS3208", structural: true, "EncryptionInfo");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(7)]
    public void Detect_EncryptionInfoShorterThanItsHeader_RaisesPS3208(int length)
    {
        using var run = new Run();
        byte[] container = OoxmlContainer(EncryptionInfo(4, 4, 0x40, length));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => run.Detect(container));

        Assert.AreEqual("PS3208", exception.Code.Value);
        StringAssert.Contains(exception.Message, length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes");
    }

    [TestMethod]
    public void Detect_EncryptionInfoOfExactlyTheHeaderLength_Classifies()
    {
        using var run = new Run();

        EncryptedContainerInfo info = run.Detect(OoxmlContainer(EncryptionInfo(4, 4, 0x40, 8)));

        Assert.AreEqual(EncryptedContainerScheme.Agile, info.Scheme);
    }

    [TestMethod]
    public void Detect_LargeEncryptionInfo_ReadsOnlyItsHeader()
    {
        // The descriptor is not parsed here: a megabyte of filler after a valid agile header is as good as the real XML.
        using var run = new Run();
        byte[] container = OoxmlContainer(EncryptionInfo(4, 4, 0x40, 1_048_576));

        Assert.AreEqual(EncryptedContainerScheme.Agile, run.Detect(container).Scheme);
    }

    [TestMethod]
    public void Detect_OoxmlWithOnlyOneOfTheTwoStreams_IsNotEncrypted()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", EncryptionInfo(4, 4, 0x40));
        using var run = new Run();

        Assert.AreEqual(EncryptedContainerScheme.None, run.Detect(builder.Build()).Scheme);
    }

    // ---- pure classifier of the EncryptionInfo head ----

    [TestMethod]
    public void ClassifyEncryptionInfo_IgnoresBytesAfterTheHeader()
    {
        EncryptedContainerInfo info = EncryptedContainerDetector.ClassifyEncryptionInfo(EncryptionInfo(4, 4, 0x40, 100));

        Assert.AreEqual(EncryptedContainerScheme.Agile, info.Scheme);
    }

    [TestMethod]
    public void ClassifyEncryptionInfo_ReadsTheFieldsLittleEndian()
    {
        // 0x0004 0x0004 as 04 00 04 00 and the reserved value 0x40 as 40 00 00 00, written out by hand.
        byte[] head = [0x04, 0x00, 0x04, 0x00, 0x40, 0x00, 0x00, 0x00];

        EncryptedContainerInfo info = EncryptedContainerDetector.ClassifyEncryptionInfo(head);

        Assert.AreEqual(EncryptedContainerScheme.Agile, info.Scheme);
        Assert.AreEqual(new EncryptionVersion(4, 4, 0x40), info.Version);
        Assert.AreEqual(EncryptedContainerScheme.Standard, EncryptedContainerDetector.ClassifyEncryptionInfo([0x03, 0x00, 0x02, 0x00, 0x24, 0x00, 0x00, 0x00]).Scheme);
        Assert.AreEqual(EncryptedContainerScheme.Standard, EncryptedContainerDetector.ClassifyEncryptionInfo([0x02, 0x00, 0x02, 0x00, 0x24, 0x00, 0x00, 0x00]).Scheme);
        Assert.AreEqual(EncryptedContainerScheme.Extensible, EncryptedContainerDetector.ClassifyEncryptionInfo([0x04, 0x00, 0x03, 0x00, 0x10, 0x00, 0x00, 0x00]).Scheme);
    }

    [TestMethod]
    public void ClassifyEncryptionInfo_FlagsAreAllFourBytes()
    {
        // The reserved value of agile encryption is a 32-bit field: 0x00000140 is not 0x40.
        EncryptedContainerInfo info = EncryptedContainerDetector.ClassifyEncryptionInfo([0x04, 0x00, 0x04, 0x00, 0x40, 0x01, 0x00, 0x00]);

        AssertRejected(info, "PS3208", structural: true, "EncryptionInfo");
    }

    // ---- PPT (FR-SEC-011) ----

    [TestMethod]
    public void Detect_PptWithTheEncryptedToken_IsRoutedToTheRc4CryptoApiDecryptor()
    {
        using var run = new Run();

        EncryptedContainerInfo info = run.Detect(Ppt(EncryptedToken), "deck.ppt");

        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, info.Scheme);
        Assert.AreEqual(DocumentFormat.Ppt, info.Format);
        Assert.IsNull(info.Version, "The session container is read later, through the user-edit chain.");
        Assert.IsTrue(info.IsSupported);
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    [DataRow("show.pps", DocumentFormat.Pps)]
    [DataRow("template.POT", DocumentFormat.Pot)]
    [DataRow("deck.ppt", DocumentFormat.Ppt)]
    [DataRow("deck.bin", DocumentFormat.Ppt)]
    [DataRow(null, DocumentFormat.Ppt)]
    public void Detect_EncryptedPpt_TakesTheMemberOfTheFamilyFromTheFileName(string? fileName, DocumentFormat expected)
    {
        using var run = new Run();

        Assert.AreEqual(expected, run.Detect(Ppt(EncryptedToken), fileName).Format);
    }

    [TestMethod]
    public void Detect_PptWithThePlainToken_IsNotEncrypted()
    {
        using var run = new Run();

        EncryptedContainerInfo info = run.Detect(Ppt(PlainToken), "deck.ppt");

        Assert.AreEqual(EncryptedContainerScheme.None, info.Scheme);
        Assert.IsNull(info.Format);
        Assert.IsFalse(info.IsEncrypted);
        Assert.IsFalse(info.IsSupported);
    }

    [TestMethod]
    [DataRow((ushort)2, (uint)0x04)]
    [DataRow((ushort)3, (uint)0x04)]
    [DataRow((ushort)4, (uint)0x04)]
    [DataRow((ushort)4, (uint)0x0C)] // fDocProps
    public void ClassifyCryptSession_Rc4CryptoApi_IsSupported(ushort major, uint flags)
    {
        EncryptedContainerInfo info = EncryptedContainerDetector.ClassifyCryptSession(major, 2, flags, DocumentFormat.Pps);

        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, info.Scheme);
        Assert.AreEqual(DocumentFormat.Pps, info.Format);
        Assert.AreEqual(new EncryptionVersion(major, 2, flags), info.Version);
        Assert.IsTrue(info.IsSupported);
    }

    [TestMethod]
    public void ClassifyCryptSession_BinaryRc4WithoutCryptoApi_RaisesPS3207()
    {
        EncryptedContainerInfo info = EncryptedContainerDetector.ClassifyCryptSession(1, 1, 0);
        using var run = new Run();

        Assert.AreEqual(EncryptedContainerScheme.BinaryRc4, info.Scheme);
        AssertRejected(info, "PS3207", structural: false, "PowerPoint Document");
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => EncryptedContainerDetector.ThrowIfRejected(info, run.Scope.Diagnostics));
        Assert.AreEqual("PS3207", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3207, run.Codes);
    }

    [TestMethod]
    [DataRow((ushort)4, (ushort)2, (uint)0x24)] // AES in a binary session
    [DataRow((ushort)4, (ushort)2, (uint)0)] // no CryptoAPI
    [DataRow((ushort)4, (ushort)2, (uint)0x20)]
    [DataRow((ushort)4, (ushort)4, (uint)0x40)] // agile is an OOXML scheme
    [DataRow((ushort)3, (ushort)3, (uint)0x04)] // extensible
    [DataRow((ushort)5, (ushort)2, (uint)0x04)]
    [DataRow((ushort)1, (ushort)2, (uint)0x04)] // no major version of 1 has minor 2
    public void ClassifyCryptSession_AnythingElse_RaisesPS3207(ushort major, ushort minor, uint flags)
    {
        EncryptedContainerInfo info = EncryptedContainerDetector.ClassifyCryptSession(major, minor, flags);

        Assert.AreEqual(EncryptedContainerScheme.Unrecognized, info.Scheme);
        AssertRejected(info, "PS3207", structural: false, "PowerPoint Document");
    }

    // ---- ODF (FR-ODP-340) ----

    [TestMethod]
    public void Detect_OdfWithEncryptedEntries_IsRoutedToTheOdfDecryptor()
    {
        using var run = new Run();

        EncryptedContainerInfo aes = run.Detect(Odf(Presentation, AesEncryption));
        EncryptedContainerInfo blowfish = run.Detect(Odf(Presentation, BlowfishEncryption));

        Assert.AreEqual(EncryptedContainerScheme.Odf, aes.Scheme);
        Assert.AreEqual(DocumentFormat.Odp, aes.Format);
        Assert.IsTrue(aes.IsSupported);
        Assert.AreEqual(EncryptedContainerScheme.Odf, blowfish.Scheme, "The algorithms are judged by the decryptor, not here.");
    }

    [TestMethod]
    public void Detect_EncryptedOdfTemplate_ReportsOtp()
    {
        using var run = new Run();

        EncryptedContainerInfo info = run.Detect(Odf(Template, AesEncryption));

        Assert.AreEqual(EncryptedContainerScheme.Odf, info.Scheme);
        Assert.AreEqual(DocumentFormat.Otp, info.Format);
    }

    [TestMethod]
    public void Detect_PlainOdf_IsNotEncrypted()
    {
        using var run = new Run();

        Assert.AreEqual(EncryptedContainerScheme.None, run.Detect(Odf(Presentation, null)).Scheme);
        Assert.AreEqual(EncryptedContainerScheme.None, run.Detect(Odf(Template, null)).Scheme);
    }

    [TestMethod]
    public void Detect_OdfWithOpenPgpKeyTransport_RaisesPS2336()
    {
        using var run = new Run();
        byte[] package = Odf(Presentation, OpenPgpEncryption);

        EncryptedContainerInfo described = run.Classify(package);
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Detect(package));

        Assert.AreEqual(EncryptedContainerScheme.Odf, described.Scheme);
        AssertRejected(described, "PS2336", structural: false, "META-INF/manifest.xml");
        Assert.AreEqual("PS2336", exception.Code.Value);
        CollectionAssert.Contains(run.Codes, "PS2336", "The diagnostic is reported before the exception is thrown.");
    }

    // ---- whole-package encryption (T23.20.03, FR-ODP-348) ----

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void Detect_WholePackageArchivesOfTheReferenceScript_AreEncryptedOdfAndNothingIsReported()
    {
        using var run = new Run();

        foreach (string base64 in new[] { EncryptedPackageFixtures.CbcPackage, EncryptedPackageFixtures.GcmPackage })
        {
            EncryptedContainerInfo info = run.Detect(Convert.FromBase64String(base64));

            Assert.AreEqual(EncryptedContainerScheme.Odf, info.Scheme);
            Assert.AreEqual(DocumentFormat.Odp, info.Format);
            Assert.IsNull(info.Rejection);
            Assert.IsTrue(info.IsEncrypted);
            Assert.IsTrue(info.IsSupported);
        }

        Assert.AreEqual(0, run.Codes.Length, "A whole-package archive is not a damaged package.");
    }

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void Detect_WholePackageWithBytesThatCannotBeDecrypted_IsStillReportedWithoutAPassword()
    {
        using var run = new Run();

        EncryptedContainerInfo presentation = run.Detect(WholePackage(Presentation, AesEncryption));
        EncryptedContainerInfo template = run.Detect(WholePackage(Template, BlowfishEncryption));

        Assert.AreEqual(EncryptedContainerScheme.Odf, presentation.Scheme);
        Assert.AreEqual(DocumentFormat.Odp, presentation.Format);
        Assert.AreEqual(EncryptedContainerScheme.Odf, template.Scheme);
        Assert.AreEqual(DocumentFormat.Otp, template.Format);
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void Detect_WholePackageWithOpenPgpKeyTransport_RaisesPS2336()
    {
        using var run = new Run();
        byte[] package = WholePackage(Presentation, OpenPgpEncryption);

        EncryptedContainerInfo described = run.Classify(package);
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Detect(package));

        Assert.AreEqual(EncryptedContainerScheme.Odf, described.Scheme);
        AssertRejected(described, "PS2336", structural: false, "META-INF/manifest.xml");
        Assert.AreEqual("PS2336", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-ODP-348")]
    public void Detect_ArchiveWithAnEncryptedPackageEntryThatHasNoEncryptionData_IsAnOrdinaryPackage()
    {
        using var run = new Run();
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + Entry("/", Presentation)
            + Entry("content.xml", "text/xml")
            + Entry("encrypted-package", "application/octet-stream")
            + "</manifest:manifest>";
        byte[] archive = new ZipBuilder()
            .Add("mimetype", Encoding.ASCII.GetBytes(Presentation))
            .Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest))
            .Add("content.xml", Encoding.ASCII.GetBytes("<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>"))
            .Add("encrypted-package", [1, 2, 3, 4])
            .Build();

        Assert.AreEqual(EncryptedContainerScheme.None, run.Detect(archive).Scheme);
    }

    // ---- not encrypted, input handling ----

    [TestMethod]
    public void Detect_ContainersThatAreNotEncrypted_AreNone()
    {
        using var run = new Run();
        var zip = new ZipBuilder();
        zip.Add("notes.txt", Encoding.ASCII.GetBytes("plain"));
        byte[][] inputs = [WordDocument(), zip.Build(), [], [.. Enumerable.Range(0, 300).Select(static i => (byte)((i * 31) + 7))]];

        foreach (byte[] input in inputs)
        {
            EncryptedContainerInfo info = run.Detect(input);

            Assert.AreEqual(EncryptedContainerInfo.NotEncrypted, info);
            Assert.IsFalse(info.IsEncrypted);
        }

        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Classify_RestoresThePositionOfTheStream()
    {
        using var run = new Run();
        byte[][] inputs =
        [
            OoxmlContainer(4, 4, 0x40),
            Ppt(EncryptedToken),
            Odf(Presentation, AesEncryption),
            Odf(Presentation, null),
            WholePackage(Presentation, AesEncryption),
            WordDocument(),
        ];

        foreach (byte[] input in inputs)
        {
            using var stream = new MemoryStream(input, writable: false) { Position = 3 };

            EncryptedContainerDetector.Classify(stream, run.Scope);

            Assert.AreEqual(3L, stream.Position);
        }
    }

    [TestMethod]
    public void Classify_ReadsTheDocumentFromItsStart_WhateverThePosition()
    {
        using var run = new Run();
        using var stream = new MemoryStream(OoxmlContainer(4, 4, 0x40), writable: false) { Position = 1000 };

        EncryptedContainerInfo info = EncryptedContainerDetector.Classify(stream, run.Scope);

        Assert.AreEqual(EncryptedContainerScheme.Agile, info.Scheme);
        Assert.AreEqual(1000L, stream.Position);
    }

    [TestMethod]
    public void Classify_RejectsAStreamThatCannotSeekOrRead()
    {
        using var run = new Run();
        using Stream nonSeekable = TestStreams.NonSeekable(new MemoryStream(Ppt(EncryptedToken)));

        Assert.ThrowsExactly<ArgumentException>(() => EncryptedContainerDetector.Classify(nonSeekable, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => EncryptedContainerDetector.Classify(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => EncryptedContainerDetector.Classify(new MemoryStream(), null!));
    }

    [TestMethod]
    public void Detect_WhenItThrows_StillRestoresThePosition()
    {
        using var run = new Run();
        using var stream = new MemoryStream(OoxmlContainer(3, 3, 0x10), writable: false) { Position = 9 };

        Assert.ThrowsExactly<UnsupportedFormatException>(() => EncryptedContainerDetector.Detect(stream, run.Scope));
        Assert.AreEqual(9L, stream.Position);
    }

    [TestMethod]
    public void Classify_CompoundFileCutInTheMiddle_ReadsOnlyWhatTheFileHoldsAndRestoresThePosition()
    {
        // The compound-file reader tolerates the cut (and reports it); the header of EncryptionInfo is still read from inside the file.
        using var run = new Run();
        byte[] container = OoxmlContainer(4, 4, 0x40);
        using var stream = new MemoryStream(container[..(container.Length / 2)], writable: false) { Position = 9 };

        EncryptedContainerInfo info = EncryptedContainerDetector.Classify(stream, run.Scope);

        Assert.AreEqual(EncryptedContainerScheme.Agile, info.Scheme);
        Assert.AreEqual(9L, stream.Position);
    }
    // ---- throwing ----

    [TestMethod]
    public void ThrowIfRejected_DoesNothingForASupportedOrPlainResult()
    {
        using var run = new Run();

        EncryptedContainerDetector.ThrowIfRejected(EncryptedContainerInfo.NotEncrypted, run.Scope.Diagnostics);
        EncryptedContainerDetector.ThrowIfRejected(new EncryptedContainerInfo(EncryptedContainerScheme.Agile, DocumentFormat.Pptx), run.Scope.Diagnostics);

        Assert.AreEqual(0, run.Codes.Length);
        Assert.ThrowsExactly<ArgumentNullException>(() => EncryptedContainerDetector.ThrowIfRejected(null!, run.Scope.Diagnostics));
        Assert.ThrowsExactly<ArgumentNullException>(() => EncryptedContainerDetector.ThrowIfRejected(EncryptedContainerInfo.NotEncrypted, null!));
    }

    [TestMethod]
    public void ClassifyOdf_NullManifest_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => EncryptedContainerDetector.ClassifyOdf(null!, DocumentFormat.Odp));
    }
}
