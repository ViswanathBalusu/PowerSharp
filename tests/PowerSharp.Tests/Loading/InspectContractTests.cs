// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// Tests of the inspection contract (T07.15.04, spec 07 FR-DOM-305, FR-DOM-306, FR-DOM-308, FR-DOM-309): <c>Presentation.Inspect</c> detects the
/// format from the content and dispatches to the inspector of that format without building the model, the properties are read only when asked
/// for, the password and write-protection checks go to the security half, and an encrypted document reports its flags without a password but
/// needs one for its properties. The inspectors and the security half are fakes; the documents are built byte by byte, and the expected formats,
/// flags and codes are literals of the spec, not values computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-305")]
[Requirement("FR-DOM-306")]
[Requirement("FR-DOM-308")]
[Requirement("FR-DOM-309")]
public sealed class InspectContractTests
{
    private const string OdpType = "application/vnd.oasis.opendocument.presentation";
    private const uint PlainPptToken = 0xE391C05F;
    private const uint EncryptedPptToken = 0xF3D1C4DF;
    private const string RightPassword = "open sesame";

    private static readonly DocumentFormat[] s_pptxFamily =
    [
        DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm,
        DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
    ];

    private static readonly DocumentFormat[] s_pptFamily = [DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot];

    private static readonly DocumentFormat[] s_odfFamily = [DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp];

    // ---- fakes ----

    private sealed class FakeInspector(DocumentFormat[] formats, PresentationFacts? facts = null, string title = "Fake title") : IPresentationInspector
    {
        public IReadOnlyList<DocumentFormat> Formats => formats;

        public int InspectCalls { get; private set; }

        public int ReadPropertiesCalls { get; private set; }

        public List<InspectionContext> Contexts { get; } = [];

        public List<long> PositionsAtCall { get; } = [];

        public List<bool> PasswordGiven { get; } = [];

        public PresentationFacts Inspect(InspectionContext context)
        {
            InspectCalls++;
            Record(context);
            return facts ?? PresentationFacts.None;
        }

        public DocumentProperties ReadProperties(InspectionContext context)
        {
            ReadPropertiesCalls++;
            Record(context);
            var properties = new DocumentProperties();
            properties.Core.Title = title;
            return properties;
        }

        private void Record(InspectionContext context)
        {
            Contexts.Add(context);
            PositionsAtCall.Add(context.Source.Position);
            PasswordGiven.Add(context.Password is not null);
        }
    }

    private sealed class FakeSecurity : IInspectionSecurity
    {
        public Func<InspectionContext, InspectionSecurityFacts>? Facts { get; init; }

        public byte[]? DecryptedPackage { get; init; }

        public bool WriteProtectionAnswer { get; init; }

        public int CheckPasswordCalls { get; private set; }

        public int CheckWriteProtectionCalls { get; private set; }

        public int DecryptCalls { get; private set; }

        public bool DecryptSawPassword { get; private set; }

        public InspectionSecurityFacts Inspect(InspectionContext context)
        {
            return Facts?.Invoke(context) ?? InspectionSecurityFacts.FromContainer(context.Encryption);
        }

        public bool CheckPassword(InspectionContext context, SecretValue password)
        {
            CheckPasswordCalls++;
            Assert.AreEqual(0, context.Source.Position, "The verifier gets the document at its start.");
            return password.AsSpan().SequenceEqual(RightPassword);
        }

        public bool CheckWriteProtection(InspectionContext context, SecretValue password)
        {
            CheckWriteProtectionCalls++;
            return WriteProtectionAnswer;
        }

        public Stream OpenDecryptedPackage(InspectionContext context)
        {
            DecryptCalls++;
            DecryptSawPassword = context.Password is not null && context.Password.AsSpan().SequenceEqual(RightPassword);
            return new MemoryStream(DecryptedPackage ?? throw new InvalidOperationException("No package to decrypt."), writable: false);
        }
    }

    private sealed class NonSeekableStream(byte[] content) : Stream
    {
        private readonly MemoryStream _inner = new(content, writable: false);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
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

    private sealed record Fixture(FakeInspector Pptx, FakeInspector Ppt, FakeInspector Odf, FakeSecurity Security, InspectorTable Table);

    private static Fixture Fakes(PresentationFacts? pptxFacts = null, FakeSecurity? security = null)
    {
        var pptx = new FakeInspector(s_pptxFamily, pptxFacts, "Deck title");
        var ppt = new FakeInspector(s_pptFamily, title: "Binary title");
        var odf = new FakeInspector(s_odfFamily, title: "Odf title");
        FakeSecurity effective = security ?? new FakeSecurity();
        return new Fixture(pptx, ppt, odf, effective, new InspectorTable([pptx, ppt, odf], effective));
    }

    private static PresentationInfo InspectBytes(byte[] content, InspectorTable table, InspectOptions? options = null)
    {
        var stream = new MemoryStream(content, writable: false);
        return Presentation.Inspect(stream, options, table);
    }

    // ---- documents ----

    private static byte[] EncryptionInfo(ushort major, ushort minor, uint flags)
    {
        byte[] bytes = new byte[256];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0), major);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), minor);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), flags);
        return bytes;
    }

    // An encrypted OOXML package ([MS-OFFCRYPTO] 2.3.4.1): agile is version 4.4 with the reserved value 0x40, extensible is 4.3.
    private static byte[] EncryptedOoxml(ushort major = 4, ushort minor = 4, uint flags = 0x40)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", EncryptionInfo(major, minor, flags));
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        return builder.Build();
    }

    // An agile package whose descriptor ([MS-OFFCRYPTO] 2.3.4.10) the security inspector can read: AES-256 in CBC mode, SHA-512, 100,000 spins and a
    // data integrity element. The encrypted values are whole AES blocks of the sizes the descriptor states, as the EncryptionInfo reader checks.
    private static byte[] AgileOoxml()
    {
        const string Ns = "http://schemas.microsoft.com/office/2006/encryption";
        const string PasswordNs = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<encryption xmlns=\"" + Ns + "\" xmlns:p=\"" + PasswordNs + "\">"
            + "<keyData saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" saltValue=\"AAECAwQFBgcICQoLDA0ODw==\"/>"
            + "<dataIntegrity encryptedHmacKey=\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==\" encryptedHmacValue=\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==\"/>"
            + "<keyEncryptors><keyEncryptor uri=\"" + PasswordNs + "\">"
            + "<p:encryptedKey spinCount=\"100000\" saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" saltValue=\"AAECAwQFBgcICQoLDA0ODw==\" encryptedVerifierHashInput=\"AAAAAAAAAAAAAAAAAAAAAA==\" encryptedVerifierHashValue=\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==\" encryptedKeyValue=\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=\"/>"
            + "</keyEncryptor></keyEncryptors></encryption>";
        byte[] body = Encoding.UTF8.GetBytes(xml);
        byte[] descriptor = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(0), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(2), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(4), 0x40);
        body.CopyTo(descriptor, 8);
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", descriptor);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        return builder.Build();
    }

    // A rights-managed compound file (FR-SEC-200): the DRMContent stream, whose name starts with U+0009.
    private static byte[] RightsManaged()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("\u0009DRMContent", new byte[300]);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        return builder.Build();
    }

    // A PPT: the Current User stream holds a CurrentUserAtom (record type 0x0FF6, size 0x14) whose header token says plain or encrypted.
    private static byte[] Ppt(uint token)
    {
        byte[] currentUser = new byte[40];
        BinaryPrimitives.WriteUInt16LittleEndian(currentUser.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(4), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(12), token);
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", new byte[6000]);
        builder.Root.AddStream("Current User", currentUser);
        return builder.Build();
    }

    private static byte[] WordDocument()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("WordDocument", new byte[2000]);
        builder.Root.AddStream("1Table", new byte[1000]);
        return builder.Build();
    }

    private static byte[] Odp()
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">\n"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + OdpType + "\"/>\n"
            + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>\n"
            + "</manifest:manifest>";
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(OdpType));
        builder.Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest));
        builder.Add("content.xml", Encoding.ASCII.GetBytes("<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>"));
        return builder.Build();
    }

    private static PresentationFacts SampleFacts { get; } = new()
    {
        Conformance = OoxmlConformance.Strict,
        IsWriteProtected = true,
        HasMacros = true,
        HasDigitalSignatures = true,
        SlideCount = 12,
        SlideSize = new SlideSize(new Length(9_144_000), new Length(6_858_000)),
        Content = new PresentationContentSummary { SlideCount = 12, HiddenSlideCount = 2, CommentCount = 5, ExternalRelationshipCount = 1 },
    };

    // ---- dispatch (FR-DOM-305) ----

    [TestMethod]
    public void Inspect_PptxContent_DispatchesToThePptxInspectorOnceAndReportsItsFacts()
    {
        Fixture fakes = Fakes(SampleFacts);

        PresentationInfo info = InspectBytes(MinimalPptx.Transitional(), fakes.Table);

        Assert.AreEqual(1, fakes.Pptx.InspectCalls);
        Assert.AreEqual(0, fakes.Ppt.InspectCalls + fakes.Odf.InspectCalls, "Only the inspector of the detected format is asked.");
        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.AreEqual(DocumentFormat.Pptx, fakes.Pptx.Contexts[0].Format);
        Assert.AreEqual(0, fakes.Pptx.PositionsAtCall[0], "The inspector gets the document at its start.");
        Assert.IsTrue(fakes.Pptx.Contexts[0].Source.CanSeek);
        Assert.IsFalse(fakes.Pptx.Contexts[0].Encryption.IsEncrypted);
        Assert.IsNull(fakes.Pptx.Contexts[0].Password);
        Assert.AreEqual(OoxmlConformance.Strict, info.Conformance);
        Assert.IsTrue(info.IsWriteProtected);
        Assert.IsTrue(info.HasMacros);
        Assert.IsTrue(info.HasDigitalSignatures);
        Assert.AreEqual(12, info.SlideCount);
        Assert.AreEqual(new SlideSize(new Length(9_144_000), new Length(6_858_000)), info.SlideSize);
        Assert.IsFalse(info.IsEncrypted);
        Assert.IsFalse(info.IsPasswordProtected);
    }

    [TestMethod]
    public void Inspect_OdpAndPptContent_DispatchToTheirOwnInspectors()
    {
        Fixture fakes = Fakes();

        PresentationInfo odp = InspectBytes(Odp(), fakes.Table);
        PresentationInfo ppt = InspectBytes(Ppt(PlainPptToken), fakes.Table);

        Assert.AreEqual(DocumentFormat.Odp, odp.Format);
        Assert.AreEqual(DocumentFormat.Ppt, ppt.Format);
        Assert.AreEqual(1, fakes.Odf.InspectCalls);
        Assert.AreEqual(1, fakes.Ppt.InspectCalls);
        Assert.AreEqual(0, fakes.Pptx.InspectCalls);
        Assert.AreEqual(DocumentFormat.Odp, fakes.Odf.Contexts[0].Format);
        Assert.IsNull(odp.Conformance);
        Assert.IsNull(ppt.SlideCount);
    }

    [TestMethod]
    public void Inspect_PptPath_TheExtensionTellsTheBinaryFormatsApart()
    {
        Fixture fakes = Fakes();
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("show.pps", Ppt(PlainPptToken));

        PresentationInfo info = Presentation.Inspect(path, null, fakes.Table);

        Assert.AreEqual(DocumentFormat.Pps, info.Format);
        Assert.AreEqual("show.pps", fakes.Ppt.Contexts[0].FileName, "The inspector sees the file name, never the directory.");
    }

    [TestMethod]
    public void Inspect_ContentThatIsNoPresentation_ThrowsUnsupportedFormatAndReportsIt()
    {
        Fixture fakes = Fakes();
        var sink = new CollectingDiagnosticsSink();
        var options = new InspectOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        UnsupportedFormatException text = Assert.ThrowsExactly<UnsupportedFormatException>(() => InspectBytes(Encoding.ASCII.GetBytes("plain text"), fakes.Table, options));
        UnsupportedFormatException word = Assert.ThrowsExactly<UnsupportedFormatException>(() => InspectBytes(WordDocument(), fakes.Table, options));

        Assert.AreEqual("PSA3102", text.Code.Value);
        Assert.Contains("Doc", word.Message);
        Assert.AreEqual(2, sink.Diagnostics.Count(static d => d.Code.Value == "PSA3102"), "The failure is reported before it is thrown.");
        Assert.AreEqual(0, fakes.Pptx.InspectCalls + fakes.Ppt.InspectCalls + fakes.Odf.InspectCalls);
    }

    [TestMethod]
    public void Inspect_FormatWithoutAnInspector_ReportsTheFormatAndContainerAlone()
    {
        var pptx = new FakeInspector(s_pptxFamily);
        var table = new InspectorTable([pptx], new FakeSecurity());

        PresentationInfo info = InspectBytes(Odp(), table);

        Assert.AreEqual(DocumentFormat.Odp, info.Format);
        Assert.IsNull(info.SlideCount);
        Assert.IsNull(info.IsWriteProtected);
        Assert.IsFalse(info.HasMacros);
        Assert.IsFalse(info.IsEncrypted);
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => info.ReadProperties());
        Assert.AreEqual("PSA3102", exception.Code.Value);
    }

    [TestMethod]
    public void Inspect_BuiltInTable_ThrowsFeatureNotSupportedUntilThePptxInspectorLands()
    {
        using var stream = new MemoryStream(MinimalPptx.Transitional(), writable: false);

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Presentation.Inspect(stream));

        Assert.Contains("E21", exception.Message);
    }

    // ---- laziness (FR-DOM-305, FR-DOM-306) ----

    [TestMethod]
    public void Inspect_ReadsNoPropertiesUntilTheyAreAskedFor_AndEachCallReadsThemAgain()
    {
        Fixture fakes = Fakes();
        PresentationInfo info = InspectBytes(MinimalPptx.Transitional(), fakes.Table);

        Assert.AreEqual(0, fakes.Pptx.ReadPropertiesCalls, "Inspect must not read the properties.");

        DocumentProperties first = info.ReadProperties();
        DocumentProperties second = info.ReadProperties();

        Assert.AreEqual(2, fakes.Pptx.ReadPropertiesCalls);
        Assert.AreEqual(1, fakes.Pptx.InspectCalls, "Reading the properties does not inspect again.");
        Assert.AreEqual("Deck title", first.Core.Title);
        Assert.AreNotSame(first, second);
        Assert.AreEqual(0, fakes.Pptx.PositionsAtCall[^1], "The properties are read from the start of the document.");
        Assert.IsFalse(fakes.Pptx.PasswordGiven[^1], "Plain properties need no password.");
    }

    [TestMethod]
    public void Content_IsReportedOnlyWhenAskedFor()
    {
        Fixture fakes = Fakes(SampleFacts);

        PresentationInfo without = InspectBytes(MinimalPptx.Transitional(), fakes.Table);
        PresentationInfo with = InspectBytes(MinimalPptx.Transitional(), fakes.Table, new InspectOptions { IncludeContentSummary = true });

        Assert.IsNull(without.Content);
        Assert.AreEqual(new PresentationContentSummary { SlideCount = 12, HiddenSlideCount = 2, CommentCount = 5, ExternalRelationshipCount = 1 }, with.Content);
        Assert.IsTrue(fakes.Pptx.Contexts[1].Options.IncludeContentSummary, "The inspector sees the request.");
    }

    [TestMethod]
    public void InspectPath_ClosesTheFile_AndReadPropertiesOpensItAgain()
    {
        Fixture fakes = Fakes();
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("deck.pptx", MinimalPptx.Transitional());

        PresentationInfo info = Presentation.Inspect(path, null, fakes.Table);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            // Opening the file exclusively proves that Inspect left no handle behind.
        }

        Assert.AreEqual("Deck title", info.ReadProperties().Core.Title);
        File.Delete(path);
        Assert.IsFalse(File.Exists(path), "ReadProperties closes the file it opened.");
    }

    [TestMethod]
    public void ReadProperties_FileChangedSinceTheInspection_FailsWithSourceModified()
    {
        Fixture fakes = Fakes();
        var sink = new CollectingDiagnosticsSink();
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("deck.pptx", MinimalPptx.Transitional());
        PresentationInfo info = Presentation.Inspect(path, new InspectOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } }, fakes.Table);

        File.AppendAllText(path, "appended");

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => info.ReadProperties());
        Assert.AreEqual("PS0553", exception.Code.Value);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS0553"), "The later operation reports to the sink of the options.");
        Assert.AreEqual(0, fakes.Pptx.ReadPropertiesCalls);
    }

    [TestMethod]
    public void ReadProperties_SeekableStreamIsKept_AndAChangeOfItFails()
    {
        Fixture fakes = Fakes();
        byte[] content = MinimalPptx.Transitional();
        var stream = new MemoryStream();
        stream.Write(content);
        stream.Position = 0;

        PresentationInfo info = Presentation.Inspect(stream, null, fakes.Table);

        Assert.AreEqual(0, stream.Position, "Inspect leaves the kept stream at its start.");
        Assert.AreEqual("Deck title", info.ReadProperties().Core.Title);
        stream.Seek(0, SeekOrigin.End);
        stream.WriteByte(1);
        Assert.AreEqual("PS0553", Assert.ThrowsExactly<CorruptDocumentException>(() => info.ReadProperties()).Code.Value);
    }

    [TestMethod]
    public void ReadProperties_NonSeekableStream_IsCopiedAndOutlivesTheStream()
    {
        Fixture fakes = Fakes();
        PresentationInfo info;
        using (var stream = new NonSeekableStream(MinimalPptx.Transitional()))
        {
            info = Presentation.Inspect(stream, null, fakes.Table);
        }

        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.AreEqual("Deck title", info.ReadProperties().Core.Title);
        Assert.AreEqual(0, fakes.Pptx.PositionsAtCall[^1]);
    }

    [TestMethod]
    public void Inspect_StreamLargerThanMaxInputBytes_FailsBeforeTheCopyCompletes()
    {
        Fixture fakes = Fakes();
        var options = new InspectOptions { Limits = PowerSharp.Primitives.Limits.ResourceLimits.Server with { MaxInputBytes = 1024 } };
        using var stream = new NonSeekableStream(MinimalPptx.Transitional());

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Presentation.Inspect(stream, options, fakes.Table));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(0, fakes.Pptx.InspectCalls);
    }

    // ---- encrypted documents (FR-DOM-308) ----

    [TestMethod]
    public void Inspect_EncryptedOoxml_ReportsTheFlagsWithoutAPasswordAndWithoutAnInspector()
    {
        Fixture fakes = Fakes(SampleFacts);

        PresentationInfo info = InspectBytes(EncryptedOoxml(), fakes.Table);

        Assert.AreEqual(DocumentFormat.Pptx, info.Format, "An encrypted package reports the family (FR-SEC-001).");
        Assert.IsTrue(info.IsEncrypted);
        Assert.IsTrue(info.IsPasswordProtected);
        Assert.AreEqual(0, fakes.Pptx.InspectCalls, "The parts of an encrypted package are not readable without the password.");
        Assert.IsNull(info.SlideCount);
        Assert.IsNull(info.SlideSize);
        Assert.IsNull(info.Conformance);
        Assert.IsNull(info.IsWriteProtected);
        Assert.IsFalse(info.HasMacros);
    }

    [TestMethod]
    public void ReadProperties_EncryptedWithoutAPassword_ThrowsEncryptedDocument()
    {
        Fixture fakes = Fakes();
        PresentationInfo info = InspectBytes(EncryptedOoxml(), fakes.Table);

        Assert.ThrowsExactly<EncryptedDocumentException>(() => info.ReadProperties());

        Assert.AreEqual(0, fakes.Security.CheckPasswordCalls);
        Assert.AreEqual(0, fakes.Security.DecryptCalls);
        Assert.AreEqual(0, fakes.Pptx.ReadPropertiesCalls);
    }

    [TestMethod]
    public void ReadProperties_EncryptedWithTheRightPassword_VerifiesDecryptsAndReadsTheInnerPackage()
    {
        var security = new FakeSecurity { DecryptedPackage = MinimalPptx.Transitional() };
        Fixture fakes = Fakes(security: security);
        using var password = SecretValue.FromChars(RightPassword);
        PresentationInfo info = InspectBytes(EncryptedOoxml(), fakes.Table, new InspectOptions { Password = password });

        DocumentProperties properties = info.ReadProperties();

        Assert.AreEqual("Deck title", properties.Core.Title);
        Assert.AreEqual(1, security.CheckPasswordCalls, "The password is verified once, before anything is decrypted.");
        Assert.AreEqual(1, security.DecryptCalls);
        Assert.IsTrue(security.DecryptSawPassword, "The decryptor gets the verified password.");
        InspectionContext inner = fakes.Pptx.Contexts.Single();
        Assert.AreEqual(DocumentFormat.Pptx, inner.Format);
        Assert.IsFalse(inner.Encryption.IsEncrypted, "The inspector reads the decrypted package as a plain one.");
        Assert.AreEqual(0, fakes.Pptx.InspectCalls);
    }

    [TestMethod]
    public void ReadProperties_EncryptedWithWrongPasswords_ThrowsInvalidPasswordAfterTheAttempts()
    {
        var security = new FakeSecurity { DecryptedPackage = MinimalPptx.Transitional() };
        Fixture fakes = Fakes(security: security);
        int asked = 0;
        var options = new InspectOptions
        {
            MaxPasswordAttempts = 2,
            PasswordProvider = request =>
            {
                asked++;
                Assert.AreEqual(DocumentFormat.Pptx, request.Format);
                return SecretValue.FromChars("wrong");
            },
        };
        PresentationInfo info = InspectBytes(EncryptedOoxml(), fakes.Table, options);

        Assert.AreEqual(0, asked, "Inspect never asks for a password.");
        Assert.ThrowsExactly<InvalidPasswordException>(() => info.ReadProperties());

        Assert.AreEqual(2, asked);
        Assert.AreEqual(2, security.CheckPasswordCalls);
        Assert.AreEqual(0, security.DecryptCalls);
    }

    [TestMethod]
    public void Inspect_EncryptedPpt_GoesToThePptInspector_AndReadablePropertiesNeedNoPassword()
    {
        // FR-SEC-007: the property sets of an encrypted PPT can be plain; the security half says so.
        var security = new FakeSecurity { Facts = static context => new InspectionSecurityFacts(true, true, PropertiesReadable: true) };
        Fixture fakes = Fakes(security: security);

        PresentationInfo info = InspectBytes(Ppt(EncryptedPptToken), fakes.Table);
        DocumentProperties properties = info.ReadProperties();

        Assert.AreEqual(DocumentFormat.Ppt, info.Format);
        Assert.IsTrue(info.IsEncrypted);
        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, fakes.Ppt.Contexts[0].Encryption.Scheme);
        Assert.AreEqual("Binary title", properties.Core.Title);
        Assert.AreEqual(0, security.CheckPasswordCalls);
    }

    [TestMethod]
    public void ReadProperties_EncryptedPptWithEncryptedProperties_HandsTheVerifiedPasswordToTheInspector()
    {
        Fixture fakes = Fakes();
        using var password = SecretValue.FromChars(RightPassword);
        PresentationInfo info = InspectBytes(Ppt(EncryptedPptToken), fakes.Table, new InspectOptions { Password = password });

        DocumentProperties properties = info.ReadProperties();

        Assert.AreEqual("Binary title", properties.Core.Title);
        Assert.IsTrue(fakes.Ppt.PasswordGiven[^1]);
        Assert.AreEqual(1, fakes.Security.CheckPasswordCalls);
        Assert.AreEqual(0, fakes.Security.DecryptCalls, "Only an encrypted OOXML package is decrypted as a whole.");
    }

    [TestMethod]
    public void UnsupportedScheme_InspectReportsIt_AndTheOperationsThrowItsRejection()
    {
        Fixture fakes = Fakes();
        using var password = SecretValue.FromChars(RightPassword);
        PresentationInfo info = InspectBytes(EncryptedOoxml(minor: 3, flags: 0x24), fakes.Table, new InspectOptions { Password = password });

        Assert.IsTrue(info.IsEncrypted, "Extensible encryption is reported, not thrown, by Inspect.");
        Assert.AreEqual("PS3207", Assert.ThrowsExactly<UnsupportedFormatException>(() => info.ReadProperties()).Code.Value);
        Assert.AreEqual("PS3207", Assert.ThrowsExactly<UnsupportedFormatException>(() => info.CheckPassword(password)).Code.Value);
        Assert.AreEqual(0, fakes.Security.CheckPasswordCalls);
    }

    [TestMethod]
    public void Inspect_BuiltInTable_ReportsAnEncryptedPackageThroughTheSecurityInspector()
    {
        using var stream = new MemoryStream(AgileOoxml(), writable: false);

        PresentationInfo info = Presentation.Inspect(stream);

        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.IsTrue(info.IsEncrypted);
        Assert.IsTrue(info.IsPasswordProtected);
        Assert.IsFalse(info.IsIrmProtected);
        Assert.AreEqual(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true), info.Encryption);
        Assert.IsNull(info.IsWriteProtected, "Write protection is inside the encrypted package.");
        Assert.ThrowsExactly<EncryptedDocumentException>(() => info.ReadProperties());
        Assert.IsFalse(info.CheckPassword(RightPassword), "The agile verifier of T32.01.02 is registered; the fixture's encrypted values are zeros, so no password matches.");
    }

    [TestMethod]
    public void Inspect_BuiltInTable_PlainPackageHasNoEncryption()
    {
        using var stream = new MemoryStream(MinimalPptx.Transitional(), writable: false);
        var table = new InspectorTable([new FakeInspector(s_pptxFamily)], InspectorTable.BuiltIn.Security);

        PresentationInfo info = Presentation.Inspect(stream, null, table);

        Assert.IsFalse(info.IsEncrypted);
        Assert.IsNull(info.Encryption);
        Assert.IsFalse(info.IsWriteProtected, "The security inspector finds no modifyVerifier in the main part.");
        Assert.IsFalse(info.HasDigitalSignatures);
        Assert.IsFalse(info.CheckPassword(RightPassword));
    }

    // ---- rights management (spec 32 FR-SEC-201) ----

    [TestMethod]
    public void Inspect_RightsManagedFile_ReportsIrmWithoutThrowing_AndItsPropertiesFailWithPS3206()
    {
        Fixture fakes = Fakes();
        var sink = new CollectingDiagnosticsSink();
        using var stream = new MemoryStream(RightsManaged(), writable: false);
        var table = new InspectorTable([fakes.Pptx, fakes.Ppt, fakes.Odf], InspectorTable.BuiltIn.Security);

        PresentationInfo info = Presentation.Inspect(stream, new InspectOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } }, table);

        Assert.IsTrue(info.IsIrmProtected);
        Assert.IsTrue(info.IsEncrypted);
        Assert.IsFalse(info.IsPasswordProtected, "No password opens a rights-managed document.");
        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.AreEqual(0, fakes.Pptx.InspectCalls, "Nothing of a rights-managed document is readable.");
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => info.ReadProperties());
        Assert.AreEqual("PS3206", exception.Code.Value);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS3206"));
        Assert.IsFalse(info.CheckPassword(RightPassword));
    }

    // ---- password and write-protection checks (FR-DOM-306) ----

    [TestMethod]
    public void CheckPassword_DelegatesToTheVerifierOfTheSecurityHalf()
    {
        Fixture fakes = Fakes();
        PresentationInfo info = InspectBytes(EncryptedOoxml(), fakes.Table);
        using var right = SecretValue.FromChars(RightPassword);
        using var wrong = SecretValue.FromChars("wrong");

        Assert.IsTrue(info.CheckPassword(right));
        Assert.IsFalse(info.CheckPassword(wrong));
        Assert.AreEqual(2, fakes.Security.CheckPasswordCalls);
        Assert.AreEqual(0, fakes.Security.DecryptCalls, "A password check decrypts nothing.");
        Assert.ThrowsExactly<ArgumentNullException>(() => info.CheckPassword((SecretValue)null!));
    }

    [TestMethod]
    public void CheckPassword_DocumentWithoutAnOpenPassword_IsFalseWithoutReadingIt()
    {
        Fixture fakes = Fakes();
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("deck.pptx", MinimalPptx.Transitional());
        PresentationInfo info = Presentation.Inspect(path, null, fakes.Table);
        File.Delete(path);
        using var password = SecretValue.FromChars(RightPassword);

        Assert.IsFalse(info.CheckPassword(password));
        Assert.AreEqual(0, fakes.Security.CheckPasswordCalls);
    }

    [TestMethod]
    [DataRow(true, true, true, 1)]
    [DataRow(null, true, true, 1)]
    [DataRow(false, true, false, 0)]
    public void CheckWriteProtection_DelegatesUnlessKnownToBeAbsent(bool? declared, bool answer, bool expected, int expectedCalls)
    {
        var security = new FakeSecurity { WriteProtectionAnswer = answer };
        Fixture fakes = Fakes(new PresentationFacts { IsWriteProtected = declared }, security);
        PresentationInfo info = InspectBytes(MinimalPptx.Transitional(), fakes.Table);
        using var password = SecretValue.FromChars("modify");

        Assert.AreEqual(expected, info.CheckWriteProtection(password));
        Assert.AreEqual(expectedCalls, security.CheckWriteProtectionCalls);
    }

    [TestMethod]
    public void SecurityFacts_WinOverTheFormatFactsWhenTheyAreKnown()
    {
        var security = new FakeSecurity { Facts = static context => new InspectionSecurityFacts(false, false, true, IsWriteProtected: false, HasSignatures: false) };
        Fixture fakes = Fakes(SampleFacts, security);

        PresentationInfo info = InspectBytes(MinimalPptx.Transitional(), fakes.Table);

        Assert.IsFalse(info.IsWriteProtected);
        Assert.IsFalse(info.HasDigitalSignatures);
        Assert.IsTrue(info.HasMacros, "Macros are the format inspector's.");
    }

    [TestMethod]
    public void CheckPassword_String_GoesThroughTheSameVerifier()
    {
        Fixture fakes = Fakes();
        PresentationInfo info = InspectBytes(EncryptedOoxml(), fakes.Table);

        Assert.IsTrue(info.CheckPassword(RightPassword));
        Assert.IsFalse(info.CheckPassword("wrong"));
        Assert.AreEqual(2, fakes.Security.CheckPasswordCalls);
        Assert.ThrowsExactly<ArgumentNullException>(() => info.CheckPassword((string)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => info.CheckWriteProtection((string)null!));
    }

    [TestMethod]
    public void SecurityFacts_MapTheSecurityInspection()
    {
        var container = new EncryptedContainerInfo(EncryptedContainerScheme.Agile, DocumentFormat.Pptx);
        var description = new EncryptionDescription(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, HasIntegrity: true);
        var inspection = new SecurityInspection(container, description, true, PropertiesReadable: false, IsIrmProtected: false, IsWriteProtected: null, HasSignatures: true, HasSensitivityLabels: null);

        var facts = InspectionSecurityFacts.From(inspection);

        Assert.AreEqual(
            new InspectionSecurityFacts(true, true, false, false, null, true, new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true), container),
            facts);
        Assert.IsNull(InspectionSecurityFacts.From(inspection with { Encryption = description with { Kind = null } }).Encryption, "ODF encryption has no public kind.");
    }

    [TestMethod]
    public void SecurityFacts_FromTheContainerAlone()
    {
        Assert.AreEqual(new InspectionSecurityFacts(false, false, true), InspectionSecurityFacts.FromContainer(EncryptedContainerInfo.NotEncrypted));
        Assert.AreEqual(
            new InspectionSecurityFacts(true, true, false),
            InspectionSecurityFacts.FromContainer(new EncryptedContainerInfo(EncryptedContainerScheme.Agile, DocumentFormat.Pptx)));
    }

    // ---- options ----

    [TestMethod]
    public void InspectOptions_DefaultsAndValidation()
    {
        var options = new InspectOptions();

        Assert.AreEqual(3, options.MaxPasswordAttempts);
        Assert.IsNull(options.Password);
        Assert.IsNull(options.PasswordProvider);
        Assert.IsFalse(options.IncludeContentSummary);
        Assert.AreSame(DiagnosticsOptions.Default, options.Diagnostics);
        Assert.AreSame(PowerSharp.Primitives.Limits.ResourceLimits.Server, options.Limits);
        Assert.AreSame(TimeProvider.System, options.TimeProvider);
        options.Validate();

        Assert.AreEqual("MaxPasswordAttempts", Assert.ThrowsExactly<ArgumentException>(() => (options with { MaxPasswordAttempts = 0 }).Validate()).ParamName);
        Assert.AreEqual("MaxPasswordAttempts", Assert.ThrowsExactly<ArgumentException>(() => (options with { MaxPasswordAttempts = 11 }).Validate()).ParamName);
        Assert.AreEqual("Diagnostics", Assert.ThrowsExactly<ArgumentException>(() => (options with { Diagnostics = null! }).Validate()).ParamName);
        Assert.AreEqual("Limits", Assert.ThrowsExactly<ArgumentException>(() => (options with { Limits = null! }).Validate()).ParamName);
        Assert.AreEqual("TimeProvider", Assert.ThrowsExactly<ArgumentException>(() => (options with { TimeProvider = null! }).Validate()).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => Presentation.Inspect(new MemoryStream(Odp()), options with { MaxPasswordAttempts = 0 }));
    }
}
