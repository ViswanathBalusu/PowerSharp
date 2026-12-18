using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// Tests of the property-update contract (T07.15.05, spec 07 FR-DOM-307, FR-DOM-308, section 8.3): <c>Presentation.UpdateProperties</c> detects the
/// format from the content, reads the properties with the inspector of the format, applies the edit exactly once, asks the updater of the format to
/// write the copy, requires the password of an encrypted document and reports PS0722 for a signed one. The inspectors, the security half and the
/// updaters are fakes; the documents are built byte by byte, and the expected values are literals of the spec, not values computed by the code
/// under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-307")]
[Requirement("FR-DOM-308")]
public sealed class UpdatePropertiesContractTests
{
    private const string OdpType = "application/vnd.oasis.opendocument.presentation";
    private const uint EncryptedPptToken = 0xF3D1C4DF;
    private const string RightPassword = "open sesame";
    private const string OriginalTitle = "Original title";
    private const string EditedTitle = "Edited title";

    private static readonly DocumentFormat[] s_pptxFamily =
    [
        DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm,
        DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
    ];

    private static readonly DocumentFormat[] s_pptFamily = [DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot];

    private static readonly DocumentFormat[] s_odfFamily = [DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp];

    private static readonly string[] s_readEditUpdate = ["read", "edit", "update"];

    // ---- fakes ----

    private sealed class FakeInspector(DocumentFormat[] formats, List<string> log, bool signed = false, string title = OriginalTitle) : IPresentationInspector
    {
        public IReadOnlyList<DocumentFormat> Formats => formats;

        public int InspectCalls { get; private set; }

        public int ReadPropertiesCalls { get; private set; }

        public List<InspectionContext> Contexts { get; } = [];

        public PresentationFacts Inspect(InspectionContext context)
        {
            InspectCalls++;
            return new PresentationFacts { HasDigitalSignatures = signed };
        }

        public DocumentProperties ReadProperties(InspectionContext context)
        {
            ReadPropertiesCalls++;
            Contexts.Add(context);
            log.Add("read");
            var properties = new DocumentProperties();
            properties.Core.Title = title;
            return properties;
        }
    }

    private sealed record UpdateCall(DocumentFormat Format, long SourcePosition, long SourceLength, string? Password, string? Title, string? Subject, string? FileName);

    private sealed class FakeUpdater(DocumentFormat[] formats, List<string> log, bool reportsSignatureItself = false, Exception? failure = null) : IPropertyUpdater
    {
        public IReadOnlyList<DocumentFormat> Formats => formats;

        public List<UpdateCall> Calls { get; } = [];

        public void Update(InspectionContext context, DocumentProperties properties, Stream output)
        {
            log.Add("update");
            Calls.Add(new UpdateCall(
                context.Format,
                context.Source.Position,
                context.Source.Length,
                context.Password?.AsSpan().ToString(),
                properties.Core.Title,
                properties.Core.Subject,
                context.FileName));
            if (reportsSignatureItself)
            {
                PropertyUpdater.ReportSignatureInvalidated(context.Scope.Diagnostics);
            }

            if (failure is not null)
            {
                throw failure;
            }

            byte[] copy = Encoding.ASCII.GetBytes("COPY:" + properties.Core.Title);
            output.Write(copy);
        }
    }

    private sealed class FakeSecurity : IInspectionSecurity
    {
        public Func<InspectionContext, InspectionSecurityFacts>? Facts { get; init; }

        public byte[]? DecryptedPackage { get; init; }

        public int CheckPasswordCalls { get; private set; }

        public int DecryptCalls { get; private set; }

        public InspectionSecurityFacts Inspect(InspectionContext context)
        {
            return Facts?.Invoke(context) ?? InspectionSecurityFacts.FromContainer(context.Encryption);
        }

        public bool CheckPassword(InspectionContext context, SecretValue password)
        {
            CheckPasswordCalls++;
            return password.AsSpan().SequenceEqual(RightPassword);
        }

        public bool CheckWriteProtection(InspectionContext context, SecretValue password)
        {
            throw new NotSupportedException();
        }

        public Stream OpenDecryptedPackage(InspectionContext context)
        {
            DecryptCalls++;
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

    private sealed class Fixture
    {
        public Fixture(bool signed = false, FakeSecurity? security = null, bool updaterReportsSignature = false, Exception? updaterFailure = null)
        {
            Log = [];
            Security = security ?? new FakeSecurity();
            Pptx = new FakeInspector(s_pptxFamily, Log, signed);
            Ppt = new FakeInspector(s_pptFamily, Log, title: "Binary title");
            Odf = new FakeInspector(s_odfFamily, Log, title: "Odf title");
            PptxUpdater = new FakeUpdater(s_pptxFamily, Log, updaterReportsSignature, updaterFailure);
            PptUpdater = new FakeUpdater(s_pptFamily, Log);
            OdfUpdater = new FakeUpdater(s_odfFamily, Log);
            Inspectors = new InspectorTable([Pptx, Ppt, Odf], Security);
            Updaters = new PropertyUpdaterTable([PptxUpdater, PptUpdater, OdfUpdater]);
        }

        public List<string> Log { get; }

        public FakeSecurity Security { get; }

        public FakeInspector Pptx { get; }

        public FakeInspector Ppt { get; }

        public FakeInspector Odf { get; }

        public FakeUpdater PptxUpdater { get; }

        public FakeUpdater PptUpdater { get; }

        public FakeUpdater OdfUpdater { get; }

        public InspectorTable Inspectors { get; }

        public PropertyUpdaterTable Updaters { get; }
    }

    private static (MemoryStream Output, int Edits) Run(Fixture fixture, byte[] content, UpdatePropertiesOptions? options = null, Action<DocumentProperties>? extraEdit = null)
    {
        var output = new MemoryStream();
        int edits = 0;
        using var input = new MemoryStream(content, writable: false);
        Presentation.UpdateProperties(
            input,
            output,
            properties =>
            {
                edits++;
                fixture.Log.Add("edit");
                properties.Core.Title = EditedTitle;
                extraEdit?.Invoke(properties);
            },
            options,
            fixture.Inspectors,
            fixture.Updaters);
        return (output, edits);
    }

    private static string Text(MemoryStream stream)
    {
        return Encoding.ASCII.GetString(stream.ToArray());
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

    // A rights-managed compound file (FR-SEC-200): the DRMContent stream, whose name starts with U+0009.
    private static byte[] RightsManaged()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("\u0009DRMContent", new byte[300]);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);
        return builder.Build();
    }

    // An encrypted PPT: the Current User stream holds a CurrentUserAtom (record type 0x0FF6, size 0x14) whose header token says encrypted.
    private static byte[] EncryptedPpt()
    {
        byte[] currentUser = new byte[40];
        BinaryPrimitives.WriteUInt16LittleEndian(currentUser.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(4), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(12), EncryptedPptToken);
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", new byte[6000]);
        builder.Root.AddStream("Current User", currentUser);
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

    // ---- the contract (FR-DOM-307) ----

    [TestMethod]
    public void UpdateProperties_ReadsTheProperties_AppliesTheEditOnce_AndAsksTheUpdaterToWriteTheCopy()
    {
        var fixture = new Fixture();
        byte[] content = MinimalPptx.Transitional();

        (MemoryStream output, int edits) = Run(fixture, content);

        Assert.AreEqual(1, edits, "The edit is applied exactly once.");
        Assert.AreEqual(1, fixture.Pptx.ReadPropertiesCalls);
        Assert.AreEqual(1, fixture.PptxUpdater.Calls.Count);
        CollectionAssert.AreEqual(s_readEditUpdate, fixture.Log, "The properties are read, then edited, then written.");
        UpdateCall call = fixture.PptxUpdater.Calls[0];
        Assert.AreEqual(DocumentFormat.Pptx, call.Format);
        Assert.AreEqual(EditedTitle, call.Title, "The updater writes the properties after the edit.");
        Assert.AreEqual(0, call.SourcePosition, "The updater gets the original at its start.");
        Assert.AreEqual(content.Length, call.SourceLength);
        Assert.IsNull(call.Password);
        Assert.AreEqual("COPY:" + EditedTitle, Text(output), "What the updater writes is the output.");
    }

    [TestMethod]
    public void UpdateProperties_DetectsTheFormatFromTheContent_AndAsksOnlyThatFormatsUpdater()
    {
        var fixture = new Fixture();

        (MemoryStream output, _) = Run(fixture, Odp());

        Assert.AreEqual(1, fixture.OdfUpdater.Calls.Count);
        Assert.AreEqual(DocumentFormat.Odp, fixture.OdfUpdater.Calls[0].Format);
        Assert.AreEqual(0, fixture.PptxUpdater.Calls.Count + fixture.PptUpdater.Calls.Count);
        Assert.AreEqual(1, fixture.Odf.ReadPropertiesCalls);
        Assert.AreEqual(0, fixture.Pptx.ReadPropertiesCalls);
        Assert.AreEqual("COPY:" + EditedTitle, Text(output));
    }

    [TestMethod]
    public void UpdateProperties_TheEditSeesThePropertiesOfTheInspectorAndItsChangesReachTheUpdater()
    {
        var fixture = new Fixture();
        string? seen = null;
        var output = new MemoryStream();
        using var input = new MemoryStream(MinimalPptx.Transitional(), writable: false);

        Presentation.UpdateProperties(
            input,
            output,
            properties =>
            {
                seen = properties.Core.Title;
                properties.Core.Title = EditedTitle;
                properties.Core.Subject = "Edited subject";
            },
            null,
            fixture.Inspectors,
            fixture.Updaters);

        Assert.AreEqual(OriginalTitle, seen, "The edit runs on the set that the inspector of the format returned.");
        Assert.AreEqual(EditedTitle, fixture.PptxUpdater.Calls.Single().Title, "The changes of the edit reach the updater.");
        Assert.AreEqual("Edited subject", fixture.PptxUpdater.Calls.Single().Subject);
    }

    [TestMethod]
    public void UpdateProperties_NonSeekableInput_IsCopiedSoTheUpdaterCanReadItAgain()
    {
        var fixture = new Fixture();
        byte[] content = MinimalPptx.Transitional();
        var output = new MemoryStream();

        using (var input = new NonSeekableStream(content))
        {
            Presentation.UpdateProperties(input, output, static properties => properties.Core.Title = EditedTitle, null, fixture.Inspectors, fixture.Updaters);
        }

        UpdateCall call = fixture.PptxUpdater.Calls.Single();
        Assert.AreEqual(0, call.SourcePosition);
        Assert.AreEqual(content.Length, call.SourceLength, "The updater sees a seekable copy of the whole document.");
        Assert.AreEqual("COPY:" + EditedTitle, Text(output));
    }

    [TestMethod]
    public void UpdateProperties_WritesAtTheCurrentPositionOfTheOutput()
    {
        var fixture = new Fixture();
        var output = new MemoryStream();
        output.Write("HEAD|"u8);
        using var input = new MemoryStream(MinimalPptx.Transitional(), writable: false);

        Presentation.UpdateProperties(input, output, static properties => properties.Core.Title = EditedTitle, null, fixture.Inspectors, fixture.Updaters);

        Assert.AreEqual("HEAD|COPY:" + EditedTitle, Text(output));
    }

    [TestMethod]
    public void UpdateProperties_ThrowingEdit_PropagatesAndNothingIsWritten()
    {
        var fixture = new Fixture();
        var output = new MemoryStream();
        using var input = new MemoryStream(MinimalPptx.Transitional(), writable: false);

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(
            () => Presentation.UpdateProperties(input, output, static _ => throw new InvalidOperationException("edit failed"), null, fixture.Inspectors, fixture.Updaters));

        Assert.AreEqual("edit failed", exception.Message);
        Assert.AreEqual(0, fixture.PptxUpdater.Calls.Count, "The updater is not asked after a failed edit.");
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void UpdateProperties_ContentThatIsNoPresentation_ThrowsUnsupportedFormat_WithoutCallingTheEdit()
    {
        var fixture = new Fixture();
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => Run(fixture, Encoding.ASCII.GetBytes("plain text"), options));

        Assert.AreEqual("PSA3102", exception.Code.Value);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PSA3102"), "The failure is reported before it is thrown.");
        CollectionAssert.AreEqual(Array.Empty<string>(), fixture.Log);
    }

    [TestMethod]
    public void UpdateProperties_FormatWithoutAnUpdater_ThrowsUnsupportedFormat_BeforeReadingOrEditing()
    {
        var log = new List<string>();
        var pptx = new FakeInspector(s_pptxFamily, log);
        var odf = new FakeInspector(s_odfFamily, log);
        var inspectors = new InspectorTable([pptx, odf], new FakeSecurity());
        var updaters = new PropertyUpdaterTable([new FakeUpdater(s_pptxFamily, log)]);
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };
        var output = new MemoryStream();
        using var input = new MemoryStream(Odp(), writable: false);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => Presentation.UpdateProperties(input, output, static _ => Assert.Fail("The edit must not run."), options, inspectors, updaters));

        Assert.AreEqual("PSA2102", exception.Code.Value);
        Assert.Contains("Odp", exception.Message);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PSA2102"));
        Assert.AreEqual(0, odf.ReadPropertiesCalls);
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void UpdateProperties_BuiltInTables_ThrowFeatureNotSupportedUntilTheEpicsLand()
    {
        using var input = new MemoryStream(MinimalPptx.Transitional(), writable: false);
        var output = new MemoryStream();

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => Presentation.UpdateProperties(input, output, static properties => properties.Core.Title = EditedTitle));

        Assert.Contains("E21", exception.Message);
        Assert.AreEqual(0, output.Length);

        var table = new InspectorTable([new FakeInspector(s_pptxFamily, [])], InspectorTable.BuiltIn.Security);
        input.Position = 0;
        FeatureNotSupportedException pending = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => Presentation.UpdateProperties(input, output, static properties => properties.Core.Title = EditedTitle, null, table, PropertyUpdaterTable.BuiltIn));
        Assert.Contains("E21", pending.Message);
        Assert.Contains("T21.12.02", pending.Message);
        Assert.AreEqual(0, output.Length);
    }

    // ---- signatures (spec 07 section 8.3, PS0722) ----

    [TestMethod]
    public void UpdateProperties_SignedDocument_ReportsPS0722OnceAsAWarning()
    {
        var fixture = new Fixture(signed: true);
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        (MemoryStream output, _) = Run(fixture, MinimalPptx.Transitional(), options);

        Diagnostic diagnostic = sink.Diagnostics.Single(static d => d.Code.Value == "PS0722");
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(DiagnosticCategory.Signature, diagnostic.Category);
        Assert.Contains("invalidated a digital signature", diagnostic.Message);
        Assert.AreEqual("COPY:" + EditedTitle, Text(output), "The signed document is still updated.");
    }

    [TestMethod]
    public void UpdateProperties_SecurityHalfSaysSigned_ReportsPS0722EvenWhenTheInspectorDoesNot()
    {
        var security = new FakeSecurity { Facts = static context => new InspectionSecurityFacts(false, false, PropertiesReadable: true, HasSignatures: true) };
        var fixture = new Fixture(signed: false, security: security);
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        _ = Run(fixture, MinimalPptx.Transitional(), options);

        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS0722"));
    }

    [TestMethod]
    public void UpdateProperties_UnsignedDocument_ReportsNoSignatureDiagnostic()
    {
        var fixture = new Fixture();
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        _ = Run(fixture, MinimalPptx.Transitional(), options);

        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.Value == "PS0722"));
    }

    [TestMethod]
    public void UpdateProperties_SignedDocumentThatTheUpdaterAlsoReports_StillReportsPS0722Once()
    {
        var fixture = new Fixture(signed: true, updaterReportsSignature: true);
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        _ = Run(fixture, MinimalPptx.Transitional(), options);

        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS0722"));
    }

    [TestMethod]
    public void UpdateProperties_UpdaterThatDiscoversTheSignatureItself_ReportsPS0722()
    {
        var fixture = new Fixture(signed: false, updaterReportsSignature: true);
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        _ = Run(fixture, MinimalPptx.Transitional(), options);

        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS0722"));
    }

    [TestMethod]
    public void UpdateProperties_FailingUpdater_PropagatesAndReportsNoSignatureInvalidation()
    {
        var fixture = new Fixture(signed: true, updaterFailure: new IOException("disk full"));
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };

        IOException exception = Assert.ThrowsExactly<IOException>(() => Run(fixture, MinimalPptx.Transitional(), options));

        Assert.AreEqual("disk full", exception.Message);
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.Value == "PS0722"), "No copy was made, so no signature was invalidated.");
    }

    // ---- encryption (FR-DOM-308) ----

    [TestMethod]
    public void UpdateProperties_EncryptedWithoutAPassword_ThrowsEncryptedDocument_AndNothingIsReadEditedOrWritten()
    {
        var fixture = new Fixture(security: new FakeSecurity { DecryptedPackage = MinimalPptx.Transitional() });
        var output = new MemoryStream();
        using var input = new MemoryStream(EncryptedOoxml(), writable: false);

        Assert.ThrowsExactly<EncryptedDocumentException>(
            () => Presentation.UpdateProperties(input, output, static _ => Assert.Fail("The edit must not run."), null, fixture.Inspectors, fixture.Updaters));

        Assert.AreEqual(0, fixture.Security.CheckPasswordCalls);
        Assert.AreEqual(0, fixture.Security.DecryptCalls);
        Assert.AreEqual(0, fixture.Pptx.ReadPropertiesCalls);
        Assert.AreEqual(0, fixture.PptxUpdater.Calls.Count);
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void UpdateProperties_EncryptedPackageWithTheRightPassword_ReadsTheInnerPackage_AndHandsTheOriginalAndThePasswordToTheUpdater()
    {
        var security = new FakeSecurity { DecryptedPackage = MinimalPptx.Transitional() };
        var fixture = new Fixture(security: security);
        byte[] encrypted = EncryptedOoxml();
        using var password = SecretValue.FromChars(RightPassword);

        (MemoryStream output, int edits) = Run(fixture, encrypted, new UpdatePropertiesOptions { Password = password });

        Assert.AreEqual(1, edits);
        Assert.AreEqual(1, security.CheckPasswordCalls, "The password is verified once, before anything is decrypted.");
        Assert.AreEqual(1, security.DecryptCalls);
        Assert.AreEqual(0, fixture.Pptx.InspectCalls, "The parts of an encrypted package are not inspected.");
        Assert.IsFalse(fixture.Pptx.Contexts.Single().Encryption.IsEncrypted, "The inspector reads the decrypted package as a plain one.");
        UpdateCall call = fixture.PptxUpdater.Calls.Single();
        Assert.AreEqual(DocumentFormat.Pptx, call.Format, "An encrypted package reports the family.");
        Assert.AreEqual(RightPassword, call.Password, "The updater gets the verified password to encrypt the copy again.");
        Assert.AreEqual(0, call.SourcePosition);
        Assert.AreEqual(encrypted.Length, call.SourceLength, "The updater gets the encrypted original, not the inner package.");
        Assert.AreEqual(EditedTitle, call.Title);
        Assert.AreEqual("COPY:" + EditedTitle, Text(output));
        CollectionAssert.AreEqual(s_readEditUpdate, fixture.Log);
    }

    [TestMethod]
    public void UpdateProperties_EncryptedWithWrongPasswords_ThrowsInvalidPasswordAfterTheAttempts_WithoutEditing()
    {
        var security = new FakeSecurity { DecryptedPackage = MinimalPptx.Transitional() };
        var fixture = new Fixture(security: security);
        int asked = 0;
        var options = new UpdatePropertiesOptions
        {
            MaxPasswordAttempts = 2,
            PasswordProvider = request =>
            {
                asked++;
                Assert.AreEqual(DocumentFormat.Pptx, request.Format);
                return SecretValue.FromChars("wrong");
            },
        };

        Assert.ThrowsExactly<InvalidPasswordException>(() => Run(fixture, EncryptedOoxml(), options));

        Assert.AreEqual(2, asked);
        Assert.AreEqual(2, security.CheckPasswordCalls);
        Assert.AreEqual(0, security.DecryptCalls);
        CollectionAssert.AreEqual(Array.Empty<string>(), fixture.Log);
    }

    [TestMethod]
    public void UpdateProperties_PasswordProvider_IsAskedOnceForTheWholeUpdate()
    {
        var security = new FakeSecurity { DecryptedPackage = MinimalPptx.Transitional() };
        var fixture = new Fixture(security: security);
        int asked = 0;
        var options = new UpdatePropertiesOptions
        {
            PasswordProvider = _ =>
            {
                asked++;
                return SecretValue.FromChars(RightPassword);
            },
        };

        _ = Run(fixture, EncryptedOoxml(), options);

        Assert.AreEqual(1, asked, "Reading the properties and writing the copy share one password.");
        Assert.AreEqual(1, security.CheckPasswordCalls);
    }

    [TestMethod]
    public void UpdateProperties_EncryptedPptWithReadableProperties_StillNeedsThePassword()
    {
        // FR-DOM-308: updating an encrypted file requires the password, even where the property sets are readable without it (FR-SEC-007),
        // because the copy is encrypted again.
        var security = new FakeSecurity { Facts = static context => new InspectionSecurityFacts(true, true, PropertiesReadable: true) };
        var fixture = new Fixture(security: security);

        Assert.ThrowsExactly<EncryptedDocumentException>(() => Run(fixture, EncryptedPpt()));
        Assert.AreEqual(0, fixture.Ppt.ReadPropertiesCalls);

        using var password = SecretValue.FromChars(RightPassword);
        (MemoryStream output, int edits) = Run(fixture, EncryptedPpt(), new UpdatePropertiesOptions { Password = password });

        Assert.AreEqual(1, edits);
        UpdateCall call = fixture.PptUpdater.Calls.Single();
        Assert.AreEqual(DocumentFormat.Ppt, call.Format);
        Assert.AreEqual(RightPassword, call.Password);
        Assert.AreEqual(EditedTitle, call.Title);
        Assert.AreEqual("COPY:" + EditedTitle, Text(output));
        Assert.AreEqual(0, security.DecryptCalls, "Only an encrypted OOXML package is decrypted as a whole.");
    }

    [TestMethod]
    public void UpdateProperties_UnsupportedScheme_ThrowsItsRejection_WithoutEditing()
    {
        var fixture = new Fixture();
        using var password = SecretValue.FromChars(RightPassword);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => Run(fixture, EncryptedOoxml(minor: 3, flags: 0x24), new UpdatePropertiesOptions { Password = password }));

        Assert.AreEqual("PS3207", exception.Code.Value);
        Assert.AreEqual(0, fixture.Security.CheckPasswordCalls);
        CollectionAssert.AreEqual(Array.Empty<string>(), fixture.Log);
    }

    [TestMethod]
    public void UpdateProperties_RightsManagedFile_FailsWithPS3206_WithoutEditing()
    {
        var fixture = new Fixture();
        var inspectors = new InspectorTable([fixture.Pptx, fixture.Ppt, fixture.Odf], InspectorTable.BuiltIn.Security);
        var sink = new CollectingDiagnosticsSink();
        var options = new UpdatePropertiesOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };
        var output = new MemoryStream();
        using var input = new MemoryStream(RightsManaged(), writable: false);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => Presentation.UpdateProperties(input, output, static _ => Assert.Fail("The edit must not run."), options, inspectors, fixture.Updaters));

        Assert.AreEqual("PS3206", exception.Code.Value);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS3206"));
        Assert.AreEqual(0, fixture.PptxUpdater.Calls.Count);
        Assert.AreEqual(0, output.Length);
    }

    // ---- arguments and options ----

    [TestMethod]
    public void UpdateProperties_InvalidArguments_AreRefusedBeforeAnythingIsRead()
    {
        var fixture = new Fixture();
        using var input = new MemoryStream(MinimalPptx.Transitional(), writable: false);
        using var output = new MemoryStream();
        using var readOnlyOutput = new MemoryStream([], writable: false);
        using var writeOnlyInput = new WriteOnlyStream();
        static void Edit(DocumentProperties properties)
        {
            properties.Core.Title = EditedTitle;
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => Presentation.UpdateProperties(null!, output, Edit, null, fixture.Inspectors, fixture.Updaters));
        Assert.ThrowsExactly<ArgumentNullException>(() => Presentation.UpdateProperties(input, null!, Edit, null, fixture.Inspectors, fixture.Updaters));
        Assert.ThrowsExactly<ArgumentNullException>(() => Presentation.UpdateProperties(input, output, null!, null, fixture.Inspectors, fixture.Updaters));
        Assert.ThrowsExactly<ArgumentException>(() => Presentation.UpdateProperties(writeOnlyInput, output, Edit, null, fixture.Inspectors, fixture.Updaters));
        Assert.ThrowsExactly<ArgumentException>(() => Presentation.UpdateProperties(input, readOnlyOutput, Edit, null, fixture.Inspectors, fixture.Updaters));
        ArgumentException same = Assert.ThrowsExactly<ArgumentException>(() => Presentation.UpdateProperties(output, output, Edit, null, fixture.Inspectors, fixture.Updaters));
        Assert.AreEqual("output", same.ParamName);
        ArgumentException invalid = Assert.ThrowsExactly<ArgumentException>(
            () => Presentation.UpdateProperties(input, output, Edit, new UpdatePropertiesOptions { MaxPasswordAttempts = 0 }, fixture.Inspectors, fixture.Updaters));
        Assert.AreEqual("MaxPasswordAttempts", invalid.ParamName);

        Assert.AreEqual(0, fixture.Pptx.ReadPropertiesCalls);
        Assert.AreEqual(0, fixture.Log.Count);
        Assert.AreEqual(0, output.Length);
    }

    private sealed class WriteOnlyStream : MemoryStream
    {
        public override bool CanRead => false;
    }

    [TestMethod]
    public void UpdatePropertiesOptions_HaveDocumentedDefaults()
    {
        var options = new UpdatePropertiesOptions();

        Assert.AreSame(TimeProvider.System, options.TimeProvider);
        Assert.AreSame(DiagnosticsOptions.Default, options.Diagnostics);
        Assert.AreSame(ResourceLimits.Server, options.Limits);
        Assert.IsNull(options.Password);
        Assert.IsNull(options.PasswordProvider);
        Assert.AreEqual(3, options.MaxPasswordAttempts);
        options.Validate();
    }

    [TestMethod]
    public void UpdatePropertiesOptions_Validate_NamesTheInvalidMember()
    {
        Assert.AreEqual("MaxPasswordAttempts", Assert.ThrowsExactly<ArgumentException>(() => (new UpdatePropertiesOptions { MaxPasswordAttempts = 11 }).Validate()).ParamName);
        Assert.AreEqual("TimeProvider", Assert.ThrowsExactly<ArgumentException>(() => (new UpdatePropertiesOptions { TimeProvider = null! }).Validate()).ParamName);
        Assert.AreEqual("Diagnostics", Assert.ThrowsExactly<ArgumentException>(() => (new UpdatePropertiesOptions { Diagnostics = null! }).Validate()).ParamName);
        Assert.AreEqual("Limits", Assert.ThrowsExactly<ArgumentException>(() => (new UpdatePropertiesOptions { Limits = null! }).Validate()).ParamName);
    }

    [TestMethod]
    public void UpdateProperties_LimitsOfTheOptionsBoundTheCopyOfAStream()
    {
        var fixture = new Fixture();
        byte[] content = MinimalPptx.Transitional();
        var options = new UpdatePropertiesOptions { Limits = ResourceLimits.Server with { MaxInputBytes = content.Length - 1 } };
        using var input = new NonSeekableStream(content);
        var output = new MemoryStream();

        Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Presentation.UpdateProperties(input, output, static properties => properties.Core.Title = EditedTitle, options, fixture.Inspectors, fixture.Updaters));

        Assert.AreEqual(0, fixture.Pptx.ReadPropertiesCalls);
        Assert.AreEqual(0, output.Length);
    }
}
