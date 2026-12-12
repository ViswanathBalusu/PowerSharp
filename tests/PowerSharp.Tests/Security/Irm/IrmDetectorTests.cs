// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Irm;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Security.Irm;

/// <summary>
/// Tests of <see cref="IrmDetector"/> (T32.11.01, FR-SEC-200, FR-SEC-201, FR-SEC-202): compound files with the <c>DRMContent</c> stream or with a
/// data-space map that routes to the rights-management transform are detected, ordinary strong-encryption maps and damaged data spaces are not, a
/// load is refused with PS3206, and the publishing license that follows the transform header is never read. The data spaces are built byte by byte
/// from the layouts of [MS-OFFCRYPTO] 2.1.5 to 2.1.7 (length-prefixed UTF-16 strings padded to 4 bytes); the transform identifiers and names are
/// literals of the specification, not read from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-200")]
[Requirement("FR-SEC-201")]
[Requirement("FR-SEC-202")]
public sealed class IrmDetectorTests
{
    private const string DrmContent = "\u0009DRMContent";
    private const string DataSpaces = "\u0006DataSpaces";
    private const string Primary = "\u0006Primary";
    private const string DrmId = "{C73DFACD-061F-43B0-8B64-0C620D2A8B50}";
    private const string DrmName = "Microsoft.Metadata.DRMTransform";
    private const string StrongId = "{FF9A3F03-56EF-4613-BDD5-5A41C1D07246}";
    private const string StrongName = "Microsoft.Container.EncryptionTransform";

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

        public IrmEvidence Detect(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return IrmDetector.Detect(stream, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private sealed class CountingStream : MemoryStream
    {
        public CountingStream(byte[] bytes)
            : base(bytes, writable: false)
        {
        }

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

    // ---- the DRMContent stream ----

    [TestMethod]
    public void Detect_TheDrmContentStream_IsRightsManaged()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[300]);

        Assert.AreEqual(IrmEvidence.DrmContentStream, run.Detect(builder.Build()));
        Assert.AreEqual(0, run.Codes.Length, "Detection reports nothing.");
    }

    [TestMethod]
    public void Detect_ADrmContentStorageInsteadOfAStream_IsNotRightsManaged()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStorage(DrmContent).AddStream("x", new byte[4]);

        Assert.AreEqual(IrmEvidence.None, run.Detect(builder.Build()));
    }

    // ---- data-space maps ----

    [TestMethod]
    public void Detect_AMapRoutingToADataSpaceWhoseTransformHasTheDrmIdentifier_IsRightsManaged()
    {
        using var run = new Run();
        // Neither the data space nor the transform storage is named like the DRM ones: only the identifier in the header says what it is.
        byte[] file = DataSpaceFile(
            [Entry(["EncryptedPackage"], "SpaceA"), Entry(["Slides", "Notes"], "SpaceB")],
            [("SpaceA", ["XfA"]), ("SpaceB", ["XfB"])],
            [("XfA", TransformHeader(StrongId, StrongName)), ("XfB", TransformHeader(DrmId, "Anything"))]);

        Assert.AreEqual(IrmEvidence.DrmDataSpace, run.Detect(file));
    }

    [TestMethod]
    public void Detect_AMapRoutingToATransformWithTheDrmNameInItsHeader_IsRightsManaged()
    {
        using var run = new Run();
        byte[] file = DataSpaceFile(
            [Entry(["X"], "SpaceA")],
            [("SpaceA", ["XfA"])],
            [("XfA", TransformHeader("{00000000-0000-0000-0000-000000000000}", DrmName))]);

        Assert.AreEqual(IrmEvidence.DrmDataSpace, run.Detect(file));
    }

    [TestMethod]
    public void Detect_AMapRoutingToADataSpaceNamedDrmDataSpace_IsRightsManaged()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        CfbEntrySpec spaces = builder.Root.AddStorage(DataSpaces);
        spaces.AddStream("DataSpaceMap", Map([Entry([DrmContent], "\u0009DRMDataSpace")]));
        builder.Root.AddStream(DrmContent, [1]);

        Assert.AreEqual(IrmEvidence.DrmContentStream, run.Detect(builder.Build()), "The stream is the first evidence.");

        // Without the stream, the map alone proves it.
        var mapOnly = new CfbBuilder();
        mapOnly.Root.AddStorage(DataSpaces).AddStream("DataSpaceMap", Map([Entry(["EncryptedPackage"], "\u0009DRMDataSpace")]));
        Assert.AreEqual(IrmEvidence.DrmDataSpace, run.Detect(mapOnly.Build()));
    }

    [TestMethod]
    public void Detect_AMapRoutingToATransformStorageNamedDrmEncryptedTransform_IsRightsManaged()
    {
        using var run = new Run();
        byte[] file = DataSpaceFile(
            [Entry(["EncryptedPackage"], "RMDataSpace")],
            [("RMDataSpace", ["DRMEncryptedTransform"])],
            [("DRMEncryptedTransform", new byte[20])]);

        Assert.AreEqual(IrmEvidence.DrmDataSpace, run.Detect(file));
    }

    [TestMethod]
    public void Detect_TheStrongEncryptionMapOfAnOrdinaryPackage_IsNotRightsManaged()
    {
        using var run = new Run();
        byte[] file = DataSpaceFile(
            [Entry(["EncryptedPackage"], "StrongEncryptionDataSpace")],
            [("StrongEncryptionDataSpace", ["StrongEncryptionTransform"])],
            [("StrongEncryptionTransform", TransformHeader(StrongId, StrongName))]);

        Assert.AreEqual(IrmEvidence.None, run.Detect(file));
    }

    [TestMethod]
    public void Detect_ADrmTransformThatNoMapRoutesTo_IsReportedAsATransform()
    {
        using var run = new Run();
        // A readable map that routes to the strong transform only, next to an unreferenced DRM transform: the file still carries the transform.
        byte[] file = DataSpaceFile(
            [Entry(["EncryptedPackage"], "StrongEncryptionDataSpace")],
            [("StrongEncryptionDataSpace", ["StrongEncryptionTransform"])],
            [("StrongEncryptionTransform", TransformHeader(StrongId, StrongName)), ("Leftover", TransformHeader(DrmId, DrmName))]);

        Assert.AreEqual(IrmEvidence.DrmTransform, run.Detect(file));
    }

    [TestMethod]
    public void Detect_ADrmTransformWithoutAMap_IsReportedAsATransform()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStorage(DataSpaces).AddStorage("TransformInfo").AddStorage("DRMEncryptedTransform").AddStream(Primary, new byte[20]);

        Assert.AreEqual(IrmEvidence.DrmTransform, run.Detect(builder.Build()));
    }

    [TestMethod]
    public void Detect_TheTransformNameOfOfficeWithItsLeadingControlCharacter_IsRightsManaged()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStorage(DataSpaces).AddStorage("TransformInfo").AddStorage("\u0009DRMTransform").AddStream(Primary, new byte[20]);

        Assert.AreEqual(IrmEvidence.DrmTransform, run.Detect(builder.Build()));
    }

    [TestMethod]
    public void Detect_StringsWithPaddingAndSeveralEntries_AreWalkedToTheRightOne()
    {
        using var run = new Run();
        // Names of 1, 2, 3 and 5 characters (2, 4, 6 and 10 bytes: padded by 2, 0, 2 and 2 bytes) in front of the entry that routes to the DRM transform.
        byte[] file = DataSpaceFile(
            [Entry(["a", "bc", "def"], "ghijk"), Entry(["EncryptedPackage"], "SpaceB"), Entry(["Z"], "SpaceC")],
            [("ghijk", ["XfA"]), ("SpaceB", ["XfA", "XfB"]), ("SpaceC", ["XfC"])],
            [("XfA", TransformHeader(StrongId, StrongName)), ("XfB", TransformHeader(DrmId, DrmName)), ("XfC", TransformHeader(StrongId, StrongName))]);

        Assert.AreEqual(IrmEvidence.DrmDataSpace, run.Detect(file));
    }

    // ---- damaged and hostile data spaces ----

    [TestMethod]
    public void Detect_DamagedMaps_AreNotRightsManagedAndRaiseNothing()
    {
        using var run = new Run();
        byte[][] maps =
        [
            [],
            [8, 0, 0, 0],
            [8, 0, 0, 0, 1, 0, 0, 0], // one entry announced, none present
            [0xFF, 0xFF, 0xFF, 0x7F, 1, 0, 0, 0, 0, 0, 0, 0], // header length beyond the stream
            [8, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0], // entry count beyond the cap
            [8, 0, 0, 0, 1, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0x7F, 0, 0, 0, 0], // entry length beyond the stream
            [8, 0, 0, 0, 1, 0, 0, 0, 12, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0x7F, 0, 0, 0, 0], // component count beyond the cap
            [8, 0, 0, 0, 1, 0, 0, 0, 20, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0x7F, 0, 0, 0, 0], // string length beyond the stream
            [8, 0, 0, 0, 1, 0, 0, 0, 16, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0x41, 0, 0, 0], // odd string length
        ];

        foreach (byte[] map in maps)
        {
            var builder = new CfbBuilder();
            CfbEntrySpec spaces = builder.Root.AddStorage(DataSpaces);
            spaces.AddStream("DataSpaceMap", map);
            spaces.AddStorage("TransformInfo").AddStorage("StrongEncryptionTransform").AddStream(Primary, TransformHeader(StrongId, StrongName));

            Assert.AreEqual(IrmEvidence.None, run.Detect(builder.Build()), BitConverter.ToString(map));
        }

        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Detect_ADamagedDataSpaceDefinition_IsNotRightsManaged()
    {
        using var run = new Run();
        byte[][] definitions =
        [
            [],
            [8, 0, 0, 0],
            [8, 0, 0, 0, 0xFF, 0xFF, 0, 0], // more references than the cap
            [8, 0, 0, 0, 1, 0, 0, 0], // a reference announced, none present
            [8, 0, 0, 0, 1, 0, 0, 0, 0xFE, 0xFF, 0xFF, 0xFF], // reference length beyond the stream
        ];

        foreach (byte[] definition in definitions)
        {
            var builder = new CfbBuilder();
            CfbEntrySpec spaces = builder.Root.AddStorage(DataSpaces);
            spaces.AddStream("DataSpaceMap", Map([Entry(["EncryptedPackage"], "SpaceA")]));
            spaces.AddStorage("DataSpaceInfo").AddStream("SpaceA", definition);
            spaces.AddStorage("TransformInfo").AddStorage("StrongEncryptionTransform").AddStream(Primary, TransformHeader(StrongId, StrongName));

            Assert.AreEqual(IrmEvidence.None, run.Detect(builder.Build()), BitConverter.ToString(definition));
        }
    }

    [TestMethod]
    public void Detect_ADataSpaceMapOverTheStreamCap_IsIgnored()
    {
        using var run = new Run();
        byte[] map = Map([Entry(["EncryptedPackage"], "\u0009DRMDataSpace")]);
        byte[] oversized = new byte[IrmDetector.MaxDataSpaceStreamBytes + 1];
        map.CopyTo(oversized, 0);
        var builder = new CfbBuilder();
        builder.Root.AddStorage(DataSpaces).AddStream("DataSpaceMap", oversized);

        // Read in full, the map would route to the DRM data space.
        Assert.AreEqual(IrmEvidence.None, run.Detect(builder.Build()));
    }

    [TestMethod]
    public void Detect_ATransformHeaderThatIsTooShort_IsNotRightsManaged()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        CfbEntrySpec transforms = builder.Root.AddStorage(DataSpaces).AddStorage("TransformInfo");
        transforms.AddStorage("A").AddStream(Primary, new byte[3]);
        transforms.AddStorage("B").AddStream(Primary, [12, 0, 0, 0, 1, 0, 0, 0, 0xFF, 0, 0, 0]);
        transforms.AddStorage("C").AddStorage("Inner");

        Assert.AreEqual(IrmEvidence.None, run.Detect(builder.Build()));
    }

    [TestMethod]
    public void Detect_ACompoundFileWithoutDataSpaces_IsNotRightsManaged()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", new byte[100]);

        Assert.AreEqual(IrmEvidence.None, run.Detect(builder.Build()));
    }

    [TestMethod]
    public void Detect_ADocumentThatIsNotACompoundFile_IsNotRightsManaged()
    {
        using var run = new Run();

        Assert.AreEqual(IrmEvidence.None, run.Detect([0x50, 0x4B, 0x05, 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
    }

    [TestMethod]
    public void Detect_RestoresThePositionOfTheStream()
    {
        using var run = new Run();
        var builder = new CfbBuilder();
        builder.Root.AddStream(DrmContent, new byte[10]);
        using var stream = new MemoryStream(builder.Build());
        stream.Position = 7;

        _ = IrmDetector.Detect(stream, run.Scope);

        Assert.AreEqual(7, stream.Position);
    }

    // ---- the publishing license (FR-SEC-202) ----

    [TestMethod]
    public void Detect_TheLicenseAfterTheTransformHeader_IsNeverRead()
    {
        // The transform has an ordinary name, so its header is read to know what it is: a few small streams and one sector of the transform, not the 300 KB license.
        byte[] file = DrmTransformFile(licenseBytes: 300_000);

        long extra = BytesReadBeyondOpening(file, IrmEvidence.DrmDataSpace);

        Assert.IsTrue(extra <= 8192, $"The detection read {extra} bytes more than opening the compound file does.");
    }

    [TestMethod]
    public void Detect_ATransformWithTheDrmStorageName_IsDecidedWithoutOpeningItsLicense()
    {
        byte[] file = NamedTransformFile(licenseBytes: 500_000);

        long extra = BytesReadBeyondOpening(file, IrmEvidence.DrmTransform);

        Assert.AreEqual(0, extra, "A transform that is known by the name of its storage is not opened.");
    }

    // The bytes that the detection reads from the underlying stream beyond what detecting the format and opening the compound file read.
    private static long BytesReadBeyondOpening(byte[] file, IrmEvidence expected)
    {
        using var run = new Run();
        long opening;
        using (var baseline = new CountingStream(file))
        {
            _ = FormatDetector.Detect(baseline, null, run.Scope);
            baseline.Position = 0;
            using var opened = CompoundFile.Open(baseline, run.Scope);
            opening = baseline.BytesRead;
        }

        using var stream = new CountingStream(file);
        IrmEvidence evidence = IrmDetector.Detect(stream, run.Scope);

        Assert.AreEqual(expected, evidence);
        return stream.BytesRead - opening;
    }

    private static byte[] DrmTransformFile(int licenseBytes)
    {
        byte[] header = TransformHeader(DrmId, DrmName);
        byte[] primary = new byte[header.Length + licenseBytes];
        header.CopyTo(primary, 0);
        Array.Fill(primary, (byte)0xAB, header.Length, licenseBytes);
        return DataSpaceFile(
            [Entry(["EncryptedPackage"], "SpaceA")],
            [("SpaceA", ["Xf"])],
            [("Xf", primary)],
            extra: static root => root.AddStream("Other", new byte[300_000]));
    }

    private static byte[] NamedTransformFile(int licenseBytes)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStorage(DataSpaces).AddStorage("TransformInfo").AddStorage("DRMEncryptedTransform").AddStream(Primary, new byte[licenseBytes]);
        return builder.Build();
    }

    // ---- loading raises PS3206 (FR-SEC-201) ----

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void ThrowIfRightsManaged_ARightsManagedFile_RaisesPS3206(int variant)
    {
        using var run = new Run();
        byte[] file;
        if (variant == 0)
        {
            var builder = new CfbBuilder();
            builder.Root.AddStream(DrmContent, new byte[40]);
            builder.Root.AddStream("EncryptedPackage", new byte[5000]);
            file = builder.Build();
        }
        else
        {
            file = DataSpaceFile(
                [Entry(["EncryptedPackage"], "SpaceA")],
                [("SpaceA", ["Xf"])],
                [("Xf", TransformHeader(DrmId, DrmName))]);
        }

        using var stream = new MemoryStream(file, writable: false);
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => IrmDetector.ThrowIfRightsManaged(stream, run.Scope));

        Assert.AreEqual("PS3206", exception.Code.Value);
        Assert.IsTrue(exception.Message.Contains("rights", StringComparison.OrdinalIgnoreCase), exception.Message);
        CollectionAssert.AreEqual(s_ps3206, run.Codes);
        Assert.AreEqual(0, stream.Position);
    }

    [TestMethod]
    public void ThrowIfRightsManaged_AFileThatIsNotRightsManaged_DoesNothing()
    {
        using var run = new Run();
        byte[] file = DataSpaceFile(
            [Entry(["EncryptedPackage"], "StrongEncryptionDataSpace")],
            [("StrongEncryptionDataSpace", ["StrongEncryptionTransform"])],
            [("StrongEncryptionTransform", TransformHeader(StrongId, StrongName))]);
        using var stream = new MemoryStream(file, writable: false);

        IrmDetector.ThrowIfRightsManaged(stream, run.Scope);

        Assert.AreEqual(0, run.Codes.Length);
    }

    // ---- Inspect uses the detector (FR-SEC-200, FR-SEC-201) ----

    [TestMethod]
    public void Inspect_AMapThatRoutesToTheDrmTransform_ReportsIrmWithoutThrowing()
    {
        using var run = new Run();
        byte[] file = DataSpaceFile(
            [Entry(["EncryptedPackage"], "SpaceA")],
            [("SpaceA", ["Xf"])],
            [("Xf", TransformHeader(DrmId, DrmName))]);
        using var stream = new MemoryStream(file, writable: false);

        SecurityInspection inspection = SecurityInspector.Inspect(stream, run.Scope, services: new EncryptionServices());

        Assert.IsTrue(inspection.IsIrmProtected);
        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsFalse(inspection.IsPasswordProtected);
        Assert.AreEqual(0, run.Codes.Length);
    }

    // ---- builders: the layouts of [MS-OFFCRYPTO] 2.1.5 to 2.1.7 ----

    private static byte[] DataSpaceFile(
        (string[] Components, string Space)[] map,
        (string Space, string[] Transforms)[] spaces,
        (string Name, byte[] Primary)[] transforms,
        Action<CfbEntrySpec>? extra = null)
    {
        var builder = new CfbBuilder();
        CfbEntrySpec dataSpaces = builder.Root.AddStorage(DataSpaces);
        dataSpaces.AddStream("Version", new byte[8]);
        dataSpaces.AddStream("DataSpaceMap", Map(map));
        CfbEntrySpec info = dataSpaces.AddStorage("DataSpaceInfo");
        foreach ((string space, string[] refs) in spaces)
        {
            info.AddStream(space, DataSpaceDefinition(refs));
        }

        CfbEntrySpec transformInfo = dataSpaces.AddStorage("TransformInfo");
        foreach ((string name, byte[] primary) in transforms)
        {
            transformInfo.AddStorage(name).AddStream(Primary, primary);
        }

        builder.Root.AddStream("EncryptedPackage", new byte[600]);
        extra?.Invoke(builder.Root);
        return builder.Build();
    }

    private static (string[] Components, string Space) Entry(string[] components, string space)
    {
        return (components, space);
    }

    private static byte[] Map((string[] Components, string Space)[] entries)
    {
        var bytes = new List<byte>();
        AddUInt32(bytes, 8);
        AddUInt32(bytes, (uint)entries.Length);
        foreach ((string[] components, string space) in entries)
        {
            var entry = new List<byte>();
            AddUInt32(entry, (uint)components.Length);
            foreach (string component in components)
            {
                AddUInt32(entry, 0); // a stream
                AddString(entry, component);
            }

            AddString(entry, space);
            AddUInt32(bytes, (uint)(entry.Count + sizeof(uint)));
            bytes.AddRange(entry);
        }

        return [.. bytes];
    }

    private static byte[] DataSpaceDefinition(string[] transforms)
    {
        var bytes = new List<byte>();
        AddUInt32(bytes, 8);
        AddUInt32(bytes, (uint)transforms.Length);
        foreach (string transform in transforms)
        {
            AddString(bytes, transform);
        }

        return [.. bytes];
    }

    private static byte[] TransformHeader(string id, string name)
    {
        var body = new List<byte>();
        AddUInt32(body, 1); // TransformType
        AddString(body, id);
        AddString(body, name);
        var bytes = new List<byte>();
        AddUInt32(bytes, (uint)(body.Count + sizeof(uint)));
        bytes.AddRange(body);
        return [.. bytes];
    }

    // UNICODE-LP-P4: the length in bytes, the UTF-16LE characters, zero padding to a multiple of four bytes.
    private static void AddString(List<byte> bytes, string value)
    {
        byte[] encoded = Encoding.Unicode.GetBytes(value);
        AddUInt32(bytes, (uint)encoded.Length);
        bytes.AddRange(encoded);
        for (int i = encoded.Length; i % 4 != 0; i++)
        {
            bytes.Add(0);
        }
    }

    private static void AddUInt32(List<byte> bytes, uint value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        bytes.AddRange(buffer.ToArray());
    }
}
