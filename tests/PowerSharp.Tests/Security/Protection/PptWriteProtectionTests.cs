// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Security.Protection;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Protection;

/// <summary>
/// Tests of <see cref="PptWriteProtection"/> (T32.04.05, FR-SEC-095, spec 32 open question 2): the write-protection data of a PPT file is kept byte for byte as a
/// part-level PPT record of the security settings, reading a PPT file with such a record and writing its records back gives the same bytes, and verification and
/// setting stay disabled until the structure is confirmed. The structure that [MS-OFFCRYPTO] defines for PowerPoint is not confirmed and no PowerPoint file with a
/// password to modify is in the repository, so the bytes in these tests are an opaque record of an unknown type, not a fixture of PowerPoint. The streams are
/// written record by record; the record numbers are literals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-095")]
public sealed class PptWriteProtectionTests
{
    private const ushort DocumentType = 0x03E8;
    private const ushort DocumentAtomType = 0x03E9;
    private const ushort PersistDirectoryType = 0x1772;
    private const ushort UserEditType = 0x0FF5;

    // A record type that [MS-PPT] does not list, so the record is "unknown" to the reader and preserved by the generic mechanism (FR-PPT-012).
    private const ushort OpaqueType = 0x4F10;

    private static readonly string[] s_ps2205 = ["PS2205"];
    private static readonly string[] s_ps3211 = ["PS3211"];
    private static readonly byte[] s_opaqueBody = [0x01, 0x02, 0xFE, 0x7F, 0x00, 0xA5, 0x5A, 0xC3, 0x10, 0x20, 0x30, 0x40, 0x99];

    private static byte[] Record(ushort type, byte version, ushort instance, byte[] body)
    {
        byte[] bytes = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)(version | (instance << 4)));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)body.Length);
        body.CopyTo(bytes, 8);
        return bytes;
    }

    private static byte[] Join(params byte[][] parts)
    {
        return [.. parts.SelectMany(static p => p)];
    }

    private static byte[] DocumentAtom()
    {
        byte[] body = new byte[40];
        BinaryPrimitives.WriteInt32LittleEndian(body, 5760);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), 4320);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8), 4320);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(12), 5760);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(16), 1);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(20), 2);
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(32), 1);
        body[39] = 1;
        return Record(DocumentAtomType, 1, 0, body);
    }

    /// <summary>A <c>PowerPoint Document</c> stream with one document container, the persist directory and the user edit that point at it.</summary>
    private sealed class Fixture
    {
        public Fixture(params byte[][] documentChildren)
        {
            byte[] document = Record(DocumentType, 0xF, 0, Join(documentChildren));
            byte[] directory = Directory(0);
            byte[] edit = UserEdit(document.Length);
            byte[] stream = Join(document, directory, edit);
            Sink = new CollectingDiagnosticsSink();
            Reporter = new DiagnosticsReporter(Sink);
            Reader = new RecordReader(new ReadOnlySequence<byte>(stream), Reporter, PptStreamSet.PowerPointDocumentName);
            Assert.IsTrue(
                PersistDirectory.TryBuild(Reader, document.Length + directory.Length, false, Reporter, null, CancellationToken.None, out PersistDirectory? built, out PersistDirectoryError error),
                error.ToString());
            Store = new PersistObjectStore(Reader, built!, Reporter);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public DiagnosticsReporter Reporter { get; }

        public RecordReader Reader { get; }

        public PersistObjectStore Store { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public DocumentContainerInfo Read()
        {
            Assert.IsTrue(DocumentContainerReader.TryRead(Store, Reporter, out DocumentContainerInfo? info, new RecordClassifier(Reporter)));
            return info!;
        }

        private static byte[] Directory(int documentOffset)
        {
            byte[] body = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(body, 1u | (1u << 20));
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), (uint)documentOffset);
            return Record(PersistDirectoryType, 0, 0, body);
        }

        private static byte[] UserEdit(int offsetPersistDirectory)
        {
            byte[] body = new byte[0x1C];
            Span<byte> span = body;
            BinaryPrimitives.WriteUInt32LittleEndian(span, 0x100);
            span[7] = 3;
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)offsetPersistDirectory);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], 1);
            BinaryPrimitives.WriteUInt32LittleEndian(span[20..], 2);
            BinaryPrimitives.WriteUInt16LittleEndian(span[24..], 1);
            return Record(UserEditType, 0, 0, body);
        }
    }

    private static PreservedPayload OpaquePayload(Presentation presentation)
    {
        return presentation.Settings.Preserved.Single(static p => p.LocalName == "RT_Unknown_4F10");
    }

    // ---- preservation (FR-SEC-095) -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Preserve_KeepsTheBytesVerbatimAsAPartLevelPptRecord()
    {
        using var presentation = new Presentation();
        byte[] data = [0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x01];

        PptWriteProtection.Preserve(presentation.Security, data);
        data[0] = 0x00;

        Assert.IsTrue(PptWriteProtection.Has(presentation.Security));
        Assert.IsTrue(PptWriteProtection.TryGetPreserved(presentation.Security, out ReadOnlyMemory<byte> kept));
        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x01 }, kept.ToArray(), "The bytes are copied.");
        PreservedPayload payload = presentation.Security.Preserved.Single();
        Assert.AreEqual(PreservedFormat.Ppt, payload.Format);
        Assert.AreEqual(PreservedKind.Record, payload.Kind);
        Assert.AreEqual(PreservedAnchor.PartLevel, payload.Anchor);
        Assert.AreEqual("PptWriteProtection", payload.LocalName);
    }

    [TestMethod]
    public void Preserve_AgainReplacesWhatWasKept()
    {
        using var presentation = new Presentation();

        PptWriteProtection.Preserve(presentation.Security, [1, 2, 3]);
        PptWriteProtection.Preserve(presentation.Security, [4, 5]);

        Assert.HasCount(1, presentation.Security.Preserved);
        Assert.IsTrue(PptWriteProtection.TryGetPreserved(presentation.Security, out ReadOnlyMemory<byte> kept));
        CollectionAssert.AreEqual(new byte[] { 4, 5 }, kept.ToArray());
    }

    [TestMethod]
    public void TryGetPreserved_WithoutData_IsFalseAndLeavesOtherPreservedContentAlone()
    {
        using var presentation = new Presentation();
        presentation.Security.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, "RT_SomethingElse", [9, 9]));

        Assert.IsFalse(PptWriteProtection.Has(presentation.Security));
        Assert.IsFalse(PptWriteProtection.TryGetPreserved(presentation.Security, out ReadOnlyMemory<byte> kept));
        Assert.IsTrue(kept.IsEmpty);

        PptWriteProtection.Preserve(presentation.Security, [1]);

        Assert.HasCount(2, presentation.Security.Preserved);
        Assert.AreEqual("RT_SomethingElse", presentation.Security.Preserved[0].LocalName, "What was there before is not replaced.");
    }

    [TestMethod]
    public void Preserve_RejectsNothingToKeep()
    {
        using var presentation = new Presentation();

        _ = Assert.ThrowsExactly<ArgumentException>(() => PptWriteProtection.Preserve(presentation.Security, ReadOnlySpan<byte>.Empty));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptWriteProtection.Preserve(null!, [1]));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptWriteProtection.Has(null!));
        Assert.IsFalse(PptWriteProtection.Has(presentation.Security));
    }

    [TestMethod]
    public void PptToPpt_TheDataOfAnUnrecognizedDocumentRecordComesBackByteForByte()
    {
        // The PPT reader preserves a document-level record that it does not know, header and body (FR-PPT-012, FR-PPT-050); the write protection of PowerPoint is
        // held as such data until its structure is confirmed. Reading, keeping, writing the same records into a second stream and reading again gives the same bytes.
        byte[] opaque = Record(OpaqueType, 0, 3, s_opaqueBody);
        Assert.IsFalse(RecordTypeTable.TryGet(OpaqueType, out _), "The test needs a record type that the table does not know.");
        var first = new Fixture(DocumentAtom(), opaque);
        using var original = new Presentation();

        first.Read().ApplyTo(original);

        CollectionAssert.AreEqual(s_ps2205, first.Codes);
        PreservedPayload payload = OpaquePayload(original);
        CollectionAssert.AreEqual(opaque, payload.Data.ToArray(), "The reader keeps the 8-byte header and the body.");

        PptWriteProtection.Preserve(original.Security, payload.Data.Span);
        Assert.IsTrue(PptWriteProtection.TryGetPreserved(original.Security, out ReadOnlyMemory<byte> written));
        var second = new Fixture(DocumentAtom(), written.ToArray());
        using var reloaded = new Presentation();
        second.Read().ApplyTo(reloaded);

        CollectionAssert.AreEqual(opaque, OpaquePayload(reloaded).Data.ToArray());
        CollectionAssert.AreEqual(written.ToArray(), OpaquePayload(reloaded).Data.ToArray());
        Assert.AreEqual(original.SlideSize.Width.Emu, reloaded.SlideSize.Width.Emu, "The mapped content is unaffected.");
    }

    // ---- verification and setting stay off (FR-SEC-095, open question 2) ----------------------------------------------------------------

    [TestMethod]
    public void TheStructureIsNotConfirmed_SoVerificationAndSettingAreDisabled()
    {
        Assert.IsFalse(PptWriteProtection.IsStructureConfirmed);
        Assert.IsFalse(PptWriteProtection.IsVerificationEnabled);
        Assert.IsFalse(PptWriteProtection.IsSettingEnabled);
    }

    [TestMethod]
    public void Verify_ChecksNothing_ReportsPs3211OnceAndLeavesTheDataAlone()
    {
        using var presentation = new Presentation();
        PptWriteProtection.Preserve(presentation.Security, [1, 2, 3]);
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        using var password = SecretValue.FromChars("hunter2");

        WriteProtectionCheck first = PptWriteProtection.Verify(password, reporter);
        WriteProtectionCheck second = PptWriteProtection.Verify(password, reporter);

        Assert.AreEqual(WriteProtectionCheck.NotVerifiable, first);
        Assert.AreEqual(WriteProtectionCheck.NotVerifiable, second);
        CollectionAssert.AreEqual(s_ps3211, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
        Assert.IsFalse(sink.Diagnostics[0].Message.Contains("hunter2", StringComparison.Ordinal));
        Assert.IsTrue(PptWriteProtection.TryGetPreserved(presentation.Security, out ReadOnlyMemory<byte> kept));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, kept.ToArray());
    }

    [TestMethod]
    public void Set_IsRefusedAsNotSupportedAndNothingIsChanged()
    {
        using var presentation = new Presentation();
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        using var password = SecretValue.FromChars("hunter2");

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => PptWriteProtection.Set(password, reporter));

        Assert.AreEqual("PSA2102", exception.Code.Value);
        Assert.IsTrue(exception.Message.Contains("open question 2", StringComparison.Ordinal));
        Assert.IsFalse(exception.Message.Contains("hunter2", StringComparison.Ordinal));
        Assert.HasCount(1, sink.Diagnostics);
        Assert.IsFalse(PptWriteProtection.Has(presentation.Security));
        Assert.IsEmpty(presentation.Security.Preserved);
    }

    [TestMethod]
    public void VerifyAndSet_RejectNull()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        using var password = SecretValue.FromChars("x");

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptWriteProtection.Verify(null!, reporter));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptWriteProtection.Verify(password, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptWriteProtection.Set(null!, reporter));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptWriteProtection.Set(password, null!));
    }
}
