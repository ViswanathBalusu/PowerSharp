// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Security;

/// <summary>
/// The catalogue of encryption schemes that PowerSharp refuses (T32.11.03, FR-SEC-002, FR-SEC-011): extensible encryption of an OOXML package, binary
/// RC4 without CryptoAPI and XOR obfuscation of a binary presentation each raise <see cref="UnsupportedFormatException"/> with PS3207 and a message
/// that names the scheme, before any password is asked for and without a single byte of the content being decrypted. The OOXML fixture is a compound
/// file with <c>EncryptionInfo</c> and <c>EncryptedPackage</c> streams; the binary ones are <c>PowerPoint Document</c> streams, written record by
/// record, whose newest user edit names an encryption session with the version fields of the scheme. The record types and version numbers are the
/// literals of [MS-PPT] and [MS-OFFCRYPTO], and the expected code and wording are literals of the spec, not values computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-002")]
[Requirement("FR-SEC-011")]
public sealed class UnsupportedSchemeTests
{
    private const ushort UserEditType = 0x0FF5;
    private const ushort PersistDirectoryType = 0x1772;
    private const ushort CryptSessionType = 0x2F14;
    private const string PowerPointDocument = "PowerPoint Document";

    private static readonly string[] s_ps3207 = ["PS3207"];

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

    // Fails the test when the store goes on to the password or the persist objects of a scheme that is refused.
    private sealed class UnreachableDecryptor : IPptPersistDecryptor
    {
        public int Calls { get; private set; }

        public void OpenSession(in PptEncryptionSession session)
        {
            Calls++;
        }

        public ReadOnlyMemory<byte> DecryptPersistObject(uint persistId, ReadOnlySequence<byte> encrypted)
        {
            Calls++;
            return ReadOnlyMemory<byte>.Empty;
        }
    }

    // ---- extensible encryption of an OOXML package (FR-SEC-002) ----

    [TestMethod]
    [DataRow((ushort)3)]
    [DataRow((ushort)4)]
    public void Detect_ExtensibleEncryptionOfAnOoxmlPackage_RaisesPS3207NamingTheScheme(ushort major)
    {
        using var run = new Run();
        using var stream = new MemoryStream(ExtensibleOoxml(major), writable: false);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => EncryptedContainerDetector.Detect(stream, run.Scope));

        Assert.AreEqual("PS3207", exception.Code.Value);
        StringAssert.Contains(exception.Message, "extensible encryption", StringComparison.OrdinalIgnoreCase);
        Assert.AreEqual("EncryptionInfo", exception.Location?.PartName);
        CollectionAssert.AreEqual(s_ps3207, run.Codes);
    }

    [TestMethod]
    public void Inspect_ExtensibleEncryption_DescribesTheRefusalWithoutThrowingAndIsNotPasswordProtected()
    {
        using var run = new Run();
        using var stream = new MemoryStream(ExtensibleOoxml(4), writable: false);

        SecurityInspection inspection = SecurityInspector.Inspect(stream, run.Scope, null, new EncryptionServices());

        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsFalse(inspection.IsPasswordProtected, "A password does not open extensible encryption: its key encryptors are the extension.");
        Assert.AreEqual(EncryptedContainerScheme.Extensible, inspection.Container.Scheme);
        Assert.AreEqual("PS3207", inspection.Container.Rejection?.Descriptor.Code.Value);
        StringAssert.Contains(inspection.Container.Rejection?.Message ?? string.Empty, "extensible", StringComparison.OrdinalIgnoreCase);
        Assert.AreEqual(0, run.Codes.Length, "Inspect describes the refusal; only a load raises it.");
    }

    [TestMethod]
    public void CheckPassword_ExtensibleEncryption_RaisesPS3207BeforeAnyVerifierIsOpened()
    {
        var sink = new CollectingDiagnosticsSink();
        using var stream = new MemoryStream(ExtensibleOoxml(3), writable: false);
        var table = new InspectorTable([], InspectorTable.BuiltIn.Security);
        PresentationInfo info = Presentation.Inspect(stream, new InspectOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } }, table);
        using var password = SecretValue.FromChars("open sesame");

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => info.CheckPassword(password));

        Assert.IsTrue(info.IsEncrypted);
        Assert.AreEqual("PS3207", exception.Code.Value);
        StringAssert.Contains(exception.Message, "extensible", StringComparison.OrdinalIgnoreCase);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS3207"));
    }

    // ---- binary RC4 without CryptoAPI (FR-SEC-011) ----

    [TestMethod]
    public void OpenEncryptionSession_BinaryRc4WithoutCryptoApi_RaisesPS3207NamingTheScheme()
    {
        using var run = new Run();
        var decryptor = new UnreachableDecryptor();
        PersistObjectStore store = EncryptedStore(run, SessionBody(major: 1, minor: 1, flags: 0), decryptor);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(store.OpenEncryptionSession);

        Assert.AreEqual("PS3207", exception.Code.Value);
        StringAssert.Contains(exception.Message, "binary RC4", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(exception.Message, "without CryptoAPI", StringComparison.OrdinalIgnoreCase);
        Assert.AreEqual(PowerPointDocument, exception.Location?.PartName);
        CollectionAssert.AreEqual(s_ps3207, run.Codes);
        Assert.AreEqual(0, decryptor.Calls, "No password is asked for and nothing is decrypted.");
        Assert.IsFalse(store.IsSessionOpen);
    }

    // ---- XOR obfuscation (FR-SEC-011) ----

    [TestMethod]
    [DataRow((ushort)0)]
    [DataRow((ushort)0x1234)] // XOR obfuscation stores its key where the CryptoAPI header has its minor version
    [DataRow((ushort)2)]
    public void OpenEncryptionSession_XorObfuscation_RaisesPS3207NamingTheScheme(ushort key)
    {
        using var run = new Run();
        var decryptor = new UnreachableDecryptor();
        PersistObjectStore store = EncryptedStore(run, SessionBody(major: 0, minor: key, flags: 0x00ABCDEF), decryptor);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(store.OpenEncryptionSession);

        Assert.AreEqual("PS3207", exception.Code.Value);
        StringAssert.Contains(exception.Message, "XOR obfuscation", StringComparison.OrdinalIgnoreCase);
        Assert.AreEqual(PowerPointDocument, exception.Location?.PartName);
        CollectionAssert.AreEqual(s_ps3207, run.Codes);
        Assert.AreEqual(0, decryptor.Calls, "No password is asked for and nothing is decrypted.");
        Assert.IsFalse(store.IsSessionOpen);
    }

    // ---- the catalogue itself ----

    [TestMethod]
    public void TheSchemesThatPowerPointDoesNotUseForPresentations_AreEachRefusedWithTheirOwnName()
    {
        EncryptedContainerInfo binaryRc4 = EncryptedContainerDetector.ClassifyCryptSession(1, 1, 0);
        EncryptedContainerInfo xor = EncryptedContainerDetector.ClassifyCryptSession(0, 0, 0);
        EncryptedContainerInfo extensible = EncryptedContainerDetector.ClassifyEncryptionInfo([4, 0, 3, 0, 0x10, 0, 0, 0]);

        Assert.AreEqual(EncryptedContainerScheme.BinaryRc4, binaryRc4.Scheme);
        Assert.AreEqual(EncryptedContainerScheme.XorObfuscation, xor.Scheme);
        Assert.AreEqual(EncryptedContainerScheme.Extensible, extensible.Scheme);
        foreach (EncryptedContainerInfo info in new[] { binaryRc4, xor, extensible })
        {
            Assert.IsTrue(info.IsEncrypted);
            Assert.IsFalse(info.IsSupported);
            Assert.AreEqual("PS3207", info.Rejection?.Descriptor.Code.Value);
            Assert.IsFalse(info.Rejection?.IsStructural ?? true, "A scheme that is not supported is not a damaged file (PS3208).");
        }

        Assert.AreEqual(3, new[] { binaryRc4.Rejection!.Message, xor.Rejection!.Message, extensible.Rejection!.Message }.Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    [DataRow((ushort)2, (ushort)2, (uint)0x04)]
    [DataRow((ushort)3, (ushort)2, (uint)0x04)]
    [DataRow((ushort)4, (ushort)2, (uint)0x04)]
    public void TheSchemeThatPowerPointDoesUse_IsNotRefused(ushort major, ushort minor, uint flags)
    {
        EncryptedContainerInfo info = EncryptedContainerDetector.ClassifyCryptSession(major, minor, flags);

        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, info.Scheme);
        Assert.IsTrue(info.IsSupported);
    }

    // ---- fixtures ----

    // An encrypted OOXML package of version major.3: the two streams that make a compound file an encrypted package, the version, a flags value and
    // the opaque rest of an extensible descriptor.
    private static byte[] ExtensibleOoxml(ushort major)
    {
        byte[] info = new byte[64];
        BinaryPrimitives.WriteUInt16LittleEndian(info, major);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(2), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(4), 0x10);
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", info);
        builder.Root.AddStream("EncryptedPackage", new byte[600]);
        return builder.Build();
    }

    // The first 8 bytes of a CryptSession10Container body: the two 16-bit versions and the 32-bit flags, then bytes standing for the rest of a header.
    private static byte[] SessionBody(ushort major, ushort minor, uint flags)
    {
        byte[] body = new byte[48];
        BinaryPrimitives.WriteUInt16LittleEndian(body, major);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2), minor);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), flags);
        return body;
    }

    // A PowerPoint Document stream of one persist object, the encryption session (persist id 1), named by the newest user edit.
    private static PersistObjectStore EncryptedStore(Run run, byte[] sessionBody, IPptPersistDecryptor decryptor)
    {
        var stream = new List<byte>();
        int session = stream.Count;
        stream.AddRange(Record(CryptSessionType, sessionBody));

        byte[] directoryBody = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(directoryBody, 1 | (1u << 20)); // persist id 1, one offset
        BinaryPrimitives.WriteUInt32LittleEndian(directoryBody.AsSpan(4), (uint)session);
        int directory = stream.Count;
        stream.AddRange(Record(PersistDirectoryType, directoryBody));

        byte[] editBody = new byte[0x20];
        editBody[7] = 3; // majorVersion
        BinaryPrimitives.WriteUInt16LittleEndian(editBody.AsSpan(24), 0x0008); // lastView
        BinaryPrimitives.WriteUInt32LittleEndian(editBody.AsSpan(12), (uint)directory); // offsetPersistDirectory
        BinaryPrimitives.WriteUInt32LittleEndian(editBody.AsSpan(16), 1); // docPersistIdRef
        BinaryPrimitives.WriteUInt32LittleEndian(editBody.AsSpan(20), 2); // persistIdSeed
        BinaryPrimitives.WriteUInt32LittleEndian(editBody.AsSpan(28), 1); // encryptSessionPersistIdRef
        int edit = stream.Count;
        stream.AddRange(Record(UserEditType, editBody));

        DiagnosticsReporter reporter = run.Scope.Diagnostics;
        var reader = new RecordReader(new ReadOnlySequence<byte>([.. stream]), reporter, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(
            PersistDirectory.TryBuild(reader, edit, true, reporter, null, CancellationToken.None, out PersistDirectory? built, out PersistDirectoryError error),
            error.ToString());
        Assert.IsTrue(built!.IsEncrypted);
        return new PersistObjectStore(reader, built, reporter, decryptor);
    }

    private static byte[] Record(ushort type, byte[] body)
    {
        byte[] record = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(record, 0); // recVer 0, recInstance 0
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), (uint)body.Length);
        body.CopyTo(record.AsSpan(8));
        return record;
    }
}
