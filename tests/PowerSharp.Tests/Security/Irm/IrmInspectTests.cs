// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Security.Irm;

/// <summary>
/// Tests of what an inspection reports for a rights-managed document (T32.11.02, FR-SEC-201): <c>Inspect</c> says that the document is IRM protected
/// and which format family its protected content is, without throwing, without a password and without reading the protected content, while loading
/// or reading the properties of the same document raises PS3206. The compound files are built byte by byte; the family of the content follows from
/// the layout that [MS-OFFCRYPTO] gives to rights-managed documents (an OOXML package is the <c>EncryptedPackage</c> stream, a binary document is
/// the <c>DRMContent</c> stream alone), and the expected formats and codes are literals of the spec, not values computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-201")]
public sealed class IrmInspectTests
{
    private const string DrmContent = "\u0009DRMContent";
    private const string DataSpaces = "\u0006DataSpaces";
    private const string EncryptedPackage = "EncryptedPackage";

    private static readonly string[] s_ps3206 = ["PS3206"];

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

        public SecurityInspection Inspect(byte[] bytes, string? fileName = null)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return SecurityInspector.Inspect(stream, Scope, fileName, new EncryptionServices());
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private sealed class CountingStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }
    }

    // ---- the family of the protected content ----

    [TestMethod]
    public void Inspect_AnOoxmlPackageUnderRightsManagement_ReportsIrmAndThePptxFamily()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(OoxmlUnderDrmContent());

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.AreEqual(DocumentFormat.Pptx, inspection.InnerFormat);
        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsFalse(inspection.IsPasswordProtected, "No password opens a rights-managed document.");
        Assert.IsFalse(inspection.PropertiesReadable);
        Assert.IsNull(inspection.Encryption);
        Assert.IsNull(inspection.Container.Rejection);
        Assert.AreEqual(0, run.Codes.Length, "Inspect reports the protection as a result; it raises and reports nothing.");
    }

    [TestMethod]
    [DataRow(null, DocumentFormat.Ppt)]
    [DataRow("deck.ppt", DocumentFormat.Ppt)]
    [DataRow("show.pps", DocumentFormat.Pps)]
    [DataRow("TEMPLATE.POT", DocumentFormat.Pot)]
    [DataRow("deck.bin", DocumentFormat.Ppt)]
    public void Inspect_ABinaryDocumentUnderRightsManagement_ReportsThePptFamilyThatTheFileNameSelects(string? fileName, DocumentFormat expected)
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[300]);

        SecurityInspection inspection = run.Inspect(builder.Build(), fileName);

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.AreEqual(expected, inspection.InnerFormat);
        Assert.IsFalse(run.Sink.Diagnostics.Any(static d => d.Severity >= DiagnosticSeverity.Error), "A name that does not fit the content is at most a warning of the format detection.");
        Assert.IsFalse(run.Codes.Contains("PS3206"), "Inspect does not raise the refusal of a load.");
    }

    [TestMethod]
    public void Inspect_AnOoxmlPackageWhoseDataSpaceHoldsTheDrmTransform_ReportsIrmAndThePptxFamily()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStorage(DataSpaces).AddStorage("TransformInfo").AddStorage("DRMEncryptedTransform").AddStream("\u0006Primary", new byte[20]);
        builder.Root.AddStream(EncryptedPackage, new byte[5000]);

        SecurityInspection inspection = run.Inspect(builder.Build(), "deck.pps");

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.AreEqual(DocumentFormat.Pptx, inspection.InnerFormat, "The EncryptedPackage stream decides, not the file name.");
    }

    [TestMethod]
    public void Inspect_ABinaryDocumentWhoseDataSpaceHoldsTheDrmTransform_ReportsThePptFamily()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStorage(DataSpaces).AddStorage("TransformInfo").AddStorage("DRMEncryptedTransform").AddStream("\u0006Primary", new byte[20]);

        SecurityInspection inspection = run.Inspect(builder.Build(), "show.pps");

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.AreEqual(DocumentFormat.Pps, inspection.InnerFormat);
    }

    [TestMethod]
    public void Inspect_RightsManagementWithDamagedDataSpaces_StillReportsIrmWithoutThrowing()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[300]);
        CfbEntrySpec dataSpaces = builder.Root.AddStorage(DataSpaces);
        dataSpaces.AddStream("DataSpaceMap", [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x01]);
        dataSpaces.AddStorage("TransformInfo").AddStorage("Broken").AddStream("\u0006Primary", [1, 2, 3]);
        builder.Root.AddStream(EncryptedPackage, new byte[600]);

        SecurityInspection inspection = run.Inspect(builder.Build());

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.AreEqual(DocumentFormat.Pptx, inspection.InnerFormat);
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Inspect_RightsManagementWinsOverAPasswordDescriptor_AndTheDescriptorIsNotRead()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[40]);
        builder.Root.AddStream(EncryptedPackage, new byte[600]);
        builder.Root.AddStream("EncryptionInfo", [0x03, 0x00, 0x03, 0x00, 0x10, 0x00, 0x00, 0x00]); // 3.3: extensible, which a password check would reject

        SecurityInspection inspection = run.Inspect(builder.Build());

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.IsNull(inspection.Container.Rejection);
        Assert.AreEqual(EncryptedContainerScheme.None, inspection.Container.Scheme);
        Assert.AreEqual(0, run.Codes.Length);
    }

    // ---- documents that are not rights managed have no inner format ----

    [TestMethod]
    public void Inspect_APlainPackage_IsNotRightsManagedAndHasNoInnerFormat()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(MinimalPptx.Transitional(), "deck.pptx");

        Assert.IsFalse(inspection.IsIrmProtected);
        Assert.IsNull(inspection.InnerFormat);
        Assert.IsFalse(inspection.IsEncrypted);
    }

    [TestMethod]
    public void Inspect_ACompoundFileWithAnOrdinaryDataSpace_IsNotRightsManagedAndHasNoInnerFormat()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStorage(DataSpaces).AddStorage("TransformInfo").AddStorage("StrongEncryptionTransform").AddStream("\u0006Primary", new byte[20]);
        builder.Root.AddStream(EncryptedPackage, new byte[5000]);

        SecurityInspection inspection = run.Inspect(builder.Build());

        Assert.IsFalse(inspection.IsIrmProtected);
        Assert.IsNull(inspection.InnerFormat);
    }

    // ---- no password, no content, no side effects ----

    [TestMethod]
    public void Inspect_RightsManagedDocument_ReadsNoneOfTheProtectedContent()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[400_000]);
        builder.Root.AddStream(EncryptedPackage, new byte[2_000_000]);
        using var stream = new CountingStream(builder.Build());
        long length = stream.Length;

        SecurityInspection inspection = SecurityInspector.Inspect(stream, run.Scope, null, new EncryptionServices());

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.IsTrue(stream.BytesRead < length / 10, $"{stream.BytesRead} of {length} bytes were read; the protected content must stay unread.");
        Assert.AreEqual(0, stream.Position, "The position is restored.");
    }

    [TestMethod]
    public void CheckPassword_ARightsManagedDocument_IsFalseWithoutRaisingAnything()
    {
        using var run = new Run();
        using var stream = new MemoryStream(OoxmlUnderDrmContent(), writable: false);

        bool accepted = SecurityInspector.CheckPassword(stream, run.Scope, null, "any password", new EncryptionServices());

        Assert.IsFalse(accepted);
        Assert.AreEqual(0, run.Codes.Length);
    }

    // ---- the contract between the security half and the entry point ----

    [TestMethod]
    public void SecurityFacts_FromAnIrmInspection_CarryTheInnerFormat()
    {
        using var run = new Run();
        SecurityInspection inspection = run.Inspect(OoxmlUnderDrmContent());

        var facts = InspectionSecurityFacts.From(inspection);

        Assert.IsTrue(facts.IsIrmProtected);
        Assert.IsTrue(facts.IsEncrypted);
        Assert.IsFalse(facts.IsPasswordProtected);
        Assert.AreEqual(DocumentFormat.Pptx, facts.InnerFormat);
        Assert.IsNull(InspectionSecurityFacts.From(inspection with { IsIrmProtected = false, InnerFormat = null }).InnerFormat);
    }

    [TestMethod]
    public void Inspect_PresentationOfAnOoxmlPackageUnderRightsManagement_ReportsIrmAndThePptxFamilyAndItsPropertiesFailWithPS3206()
    {
        var sink = new CollectingDiagnosticsSink();
        using var stream = new MemoryStream(OoxmlUnderDrmContent(), writable: false);
        var table = new InspectorTable([], InspectorTable.BuiltIn.Security);

        PresentationInfo info = Presentation.Inspect(stream, new InspectOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } }, table);

        Assert.IsTrue(info.IsIrmProtected);
        Assert.IsTrue(info.IsEncrypted);
        Assert.IsFalse(info.IsPasswordProtected);
        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.AreEqual(0, sink.Diagnostics.Count, "Inspect did not report anything.");
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => info.ReadProperties());
        CollectionAssert.AreEqual(s_ps3206, new[] { exception.Code.Value });
    }

    [TestMethod]
    [DataRow("show.pps", DocumentFormat.Pps)]
    [DataRow("template.pot", DocumentFormat.Pot)]
    [DataRow("deck.ppt", DocumentFormat.Ppt)]
    public void Inspect_PresentationOfABinaryDocumentUnderRightsManagement_ReportsIrmAndThePptFamilyOfTheFileName(string fileName, DocumentFormat expected)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[300]);
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes(fileName, builder.Build());
        var table = new InspectorTable([], InspectorTable.BuiltIn.Security);

        PresentationInfo info = Presentation.Inspect(path, null, table);

        Assert.IsTrue(info.IsIrmProtected);
        Assert.AreEqual(expected, info.Format);
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => info.ReadProperties());
        Assert.AreEqual("PS3206", exception.Code.Value);
    }

    [TestMethod]
    public void Inspect_PresentationOfABinaryDocumentUnderRightsManagementFromAStream_ReportsThePptFamily()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[300]);
        using var stream = new MemoryStream(builder.Build(), writable: false);
        var table = new InspectorTable([], InspectorTable.BuiltIn.Security);

        PresentationInfo info = Presentation.Inspect(stream, null, table);

        Assert.IsTrue(info.IsIrmProtected);
        Assert.AreEqual(DocumentFormat.Ppt, info.Format);
    }

    private static byte[] OoxmlUnderDrmContent()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[300]);
        builder.Root.AddStream(EncryptedPackage, new byte[5000]);
        return builder.Build();
    }
}
