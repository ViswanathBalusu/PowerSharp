// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Diagnostics;
using CfbBuilder = PowerSharp.Testing.Builders.CfbBuilder;
using CfbEntrySpec = PowerSharp.Testing.Builders.CfbEntrySpec;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>
/// Rewrite fidelity of compound files (T06.04.08, FR-PKG-367, TR-PKG-011): a file that is opened and saved without changes keeps every
/// storage, stream, class identifier, state bit and time, in the same version, and the output is a file that
/// <see cref="ReferenceCfbReader"/> reads and that is itself stable (opening and saving it again gives the same bytes). The reference
/// reader is written from [MS-CFB] and shares no code with the library, so what the writer wrote is checked by something else than the
/// library's own reader.
/// </summary>
/// <remarks>
/// The files are every compound file of the corpus (<c>container:cfb</c>, PPT, OLE objects, <c>vbaProject.bin</c> and encrypted
/// packages as far as the corpus holds them) and, always, files with the structure of each of those kinds built by
/// <see cref="CfbBuilder"/>, which writes bytes independently of the library.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-367")]
[Requirement("TR-PKG-011")]
public sealed class CfbRewriteTests
{
    private static readonly byte[] s_powerPointClsid = new Guid("64818d10-4f9b-11cf-86ea-00aa00b929e8").ToByteArray();

    private static byte[] Pattern(int length, int seed)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(((i * 131) + (i >> 8) + (seed * 17)) & 0xFF);
        }

        return bytes;
    }

    private static OperationScope NewScope(RecordingDiagnosticsSink sink)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static byte[] Save(CompoundFile file)
    {
        using OperationScope scope = NewScope(new RecordingDiagnosticsSink());
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static byte[] ReadAll(CfbStreamEntry stream)
    {
        using Stream content = stream.OpenRead();
        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        return buffer.ToArray();
    }

    // What the library says about a tree, in the form of the reference reader's snapshot, read with the internal exact times.
    private static void CollectExpected(CfbEntry entry, string path, List<ReferenceCfbReader.Node> nodes)
    {
        if (entry is CfbStorage storage)
        {
            nodes.Add(new ReferenceCfbReader.Node(path, path.Length == 0 ? 5 : 1, storage.ClassId, storage.StateBits, storage.CreationFileTime, storage.ModifiedFileTime, 0, Hash([])));
            foreach (CfbEntry child in storage.Entries)
            {
                CollectExpected(child, path.Length == 0 ? child.Name : path + '\0' + child.Name, nodes);
            }

            return;
        }

        byte[] content = ReadAll((CfbStreamEntry)entry);
        nodes.Add(new ReferenceCfbReader.Node(path, 2, entry.ClassId, entry.StateBits, entry.CreationFileTime, entry.ModifiedFileTime, content.Length, Hash(content)));
    }

    private static string Hash(byte[] content)
    {
        return Convert.ToHexString(SHA256.HashData(content));
    }

    private static void AssertSameNodes(string what, List<ReferenceCfbReader.Node> expected, List<ReferenceCfbReader.Node> actual)
    {
        Assert.HasCount(expected.Count, actual, what + ": the number of entries");
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.AreEqual(expected[i], actual[i], what + ": entry " + i);
        }
    }

    private static void AssertRewriteKeepsEverything(string name, byte[] original)
    {
        var originalSink = new RecordingDiagnosticsSink();
        using OperationScope originalScope = NewScope(originalSink);
        using var opened = CompoundFile.Open(new MemoryStream(original), originalScope);
        var before = new List<ReferenceCfbReader.Node>();
        CollectExpected(opened.Root, string.Empty, before);

        byte[] rewritten = Save(opened);

        // The library reads the output back: the same tree, the exact times and metadata, no damage to report.
        var againSink = new RecordingDiagnosticsSink();
        using OperationScope againScope = NewScope(againSink);
        using var again = CompoundFile.Open(new MemoryStream(rewritten), againScope);
        var after = new List<ReferenceCfbReader.Node>();
        CollectExpected(again.Root, string.Empty, after);
        Assert.AreEqual(opened.Version, again.Version, name + ": the version");
        Assert.AreEqual(opened.Root.Name, again.Root.Name, name + ": the name of the root");
        againSink.AssertNone();
        AssertSameNodes(name + " (PowerSharp reader, before and after)", Ordered(before), Ordered(after));

        // The reference reader, strict about the layout of the writer, sees the same.
        var reference = new ReferenceCfbReader(rewritten);
        Assert.AreEqual(opened.Version == CfbVersion.V4 ? 4 : 3, reference.MajorVersion, name + ": the version in the header");
        Assert.AreEqual(opened.Root.Name, reference.Entries[0].Name, name + ": the name of the root, independently");
        List<ReferenceCfbReader.Node> referenceAfter = reference.Snapshot();
        AssertSameNodes(name + " (reference reader and PowerSharp reader of the output)", Ordered(after), referenceAfter);

        // A file that had nothing to report is read by the reference reader too, and the rewrite changed nothing it can see.
        if (originalSink.Count == 0)
        {
            var referenceBefore = new ReferenceCfbReader(original, strict: false);
            Assert.AreEqual(referenceBefore.Entries[0].Name, reference.Entries[0].Name, name + ": the name of the root, before and after");
            AssertSameNodes(name + " (reference reader, before and after)", referenceBefore.Snapshot(), referenceAfter);
        }

        // The sector layout is canonical, so a second round gives the same bytes.
        CollectionAssert.AreEqual(rewritten, Save(again), name + ": saving the output again");
    }

    private static List<ReferenceCfbReader.Node> Ordered(List<ReferenceCfbReader.Node> nodes)
    {
        return [.. nodes.OrderBy(static node => node.Path, StringComparer.Ordinal)];
    }

    // ------------------------------------------------------------------ files built to the structure of the kinds the corpus holds

    // A PowerPoint 97-2003 presentation: the document, user and picture streams, and the two property sets.
    private static byte[] BuildPpt()
    {
        var builder = new CfbBuilder();
        builder.Root.Clsid = s_powerPointClsid;
        builder.Root.ModifiedTime = 0x01D9_8765_4321_0000;
        builder.Root.AddStream("PowerPoint Document", Pattern(70_000, 1));
        builder.Root.AddStream("Current User", Pattern(40, 2));
        builder.Root.AddStream("Pictures", Pattern(20_000, 3));
        builder.Root.AddStream("\u0005SummaryInformation", Pattern(300, 4));
        builder.Root.AddStream("\u0005DocumentSummaryInformation", Pattern(436, 5));
        return builder.Build();
    }

    // An OLE object pool: nested storages with class identifiers, state bits and times, and the stream names that start with control characters.
    private static byte[] BuildOleObjects()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec pool = builder.Root.AddStorage("ObjectPool");
        pool.ModifiedTime = 0x01D7_1111_2222_3333;
        for (int i = 0; i < 3; i++)
        {
            CfbEntrySpec ole = pool.AddStorage("_" + (1_300_000_000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture));
            ole.Clsid = new Guid("00020820-0000-0000-c000-000000000046").ToByteArray();
            ole.StateBits = 0x10 + (uint)i;
            ole.CreationTime = 0x01D6_0000_0000_0001UL + (ulong)i;
            ole.AddStream("\u0001Ole", Pattern(20, 6));
            ole.AddStream("\u0001CompObj", Pattern(100 + i, 7));
            ole.AddStream("\u0003ObjInfo", Pattern(6, 8));
            ole.AddStream("Contents", Pattern(5000 + (i * 4000), 9 + i));
            CfbEntrySpec nested = ole.AddStorage("Nested");
            nested.Clsid = Guid.Parse("11111111-2222-3333-4444-555555555555").ToByteArray();
            nested.AddStream("\u0001Ole10Native", Pattern(4095 + i, 12));
        }

        return builder.Build();
    }

    // vbaProject.bin: PROJECT streams, the VBA storage with the compressed module streams, and a user form storage.
    private static byte[] BuildVbaProject()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PROJECT", Pattern(512, 13));
        builder.Root.AddStream("PROJECTwm", Pattern(30, 14));
        builder.Root.AddStream("PROJECTlk", Pattern(4, 15));
        CfbEntrySpec vba = builder.Root.AddStorage("VBA");
        vba.AddStream("dir", Pattern(700, 16));
        vba.AddStream("_VBA_PROJECT", Pattern(7, 17));
        vba.AddStream("Module1", Pattern(3000, 18));
        vba.AddStream("ThisDocument", Pattern(9000, 19));
        vba.AddStream("__SRP_0", Pattern(250, 20));
        CfbEntrySpec form = builder.Root.AddStorage("UserForm1");
        form.AddStream("\u0001CompObj", Pattern(97, 21));
        form.AddStream("\u0003VBFrame", Pattern(120, 22));
        form.AddStream("f", Pattern(2000, 23));
        form.AddStream("o", Pattern(1500, 24));
        return builder.Build();
    }

    // An encrypted OOXML package: EncryptionInfo, EncryptedPackage and the data space storages.
    private static byte[] BuildEncryptedPackage()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", Pattern(224, 25));
        builder.Root.AddStream("EncryptedPackage", Pattern(150_000, 26));
        CfbEntrySpec spaces = builder.Root.AddStorage("\u0006DataSpaces");
        spaces.AddStream("Version", Pattern(76, 27));
        spaces.AddStream("DataSpaceMap", Pattern(112, 28));
        spaces.AddStorage("DataSpaceInfo").AddStream("StrongEncryptionDataSpace", Pattern(64, 29));
        CfbEntrySpec transforms = spaces.AddStorage("TransformInfo");
        transforms.AddStorage("StrongEncryptionTransform").AddStream("\u0006Primary", Pattern(200, 30));
        return builder.Build();
    }

    // Version 4: 4,096-byte sectors, with streams on both sides of the mini stream cutoff.
    private static byte[] BuildVersion4()
    {
        var builder = new CfbBuilder(PowerSharp.Testing.Builders.CfbVersion.V4);
        builder.Root.Clsid = s_powerPointClsid;
        builder.Root.AddStream("Big", Pattern(100_000, 31));
        builder.Root.AddStream("Small", Pattern(90, 32));
        builder.Root.AddStorage("Folder").AddStream("Edge", Pattern(4096, 33));
        return builder.Build();
    }

    // A FAT of more than 109 sectors, so that the DIFAT chain is used: 8 MiB in 512-byte sectors.
    private static byte[] BuildWithDifat()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Big", Pattern(8 << 20, 34));
        builder.Root.AddStream("Small", Pattern(10, 35));
        return builder.Build();
    }

    // Everything the metadata can hold that is unusual: times that DateTime cannot represent, all state bits, an empty storage and
    // stream, the longest name, and sizes on both sides of the mini stream cutoff.
    private static byte[] BuildUnusualMetadata()
    {
        var builder = new CfbBuilder();
        builder.Root.Clsid = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff").ToByteArray();
        builder.Root.CreationTime = ulong.MaxValue;
        builder.Root.ModifiedTime = 1;
        CfbEntrySpec far = builder.Root.AddStream(new string('x', 31), Pattern(4095, 36));
        far.CreationTime = 0x0000_0000_0000_0001;
        far.ModifiedTime = 0x7FFF_FFFF_FFFF_FFFF;
        far.StateBits = uint.MaxValue;
        builder.Root.AddStream("Exactly4096", Pattern(4096, 37)).StateBits = 1;
        builder.Root.AddStream("Empty", []);
        builder.Root.AddStorage("EmptyStorage").StateBits = 0x8000_0000;
        builder.Root.AddStream("a", Pattern(1, 38));
        builder.Root.AddStream("B", Pattern(64, 39));
        builder.Root.AddStream("ab", Pattern(65, 40));
        return builder.Build();
    }

    private static byte[] BuildSample(string name)
    {
        return name switch
        {
            "ppt" => BuildPpt(),
            "ole" => BuildOleObjects(),
            "vba" => BuildVbaProject(),
            "encrypted" => BuildEncryptedPackage(),
            "version4" => BuildVersion4(),
            "difat" => BuildWithDifat(),
            "unusual" => BuildUnusualMetadata(),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "No such sample."),
        };
    }

    // ------------------------------------------------------------------ the tests

    [TestMethod]
    [DataRow("ppt")]
    [DataRow("ole")]
    [DataRow("vba")]
    [DataRow("encrypted")]
    [DataRow("version4")]
    [DataRow("difat")]
    [DataRow("unusual")]
    public void Rewrite_BuiltFile_KeepsEveryEntryAndItsMetadata(string name)
    {
        byte[] original = BuildSample(name);

        AssertRewriteKeepsEverything(name, original);
    }

    [TestMethod]
    public void Rewrite_BuiltFiles_AreReadByTheReferenceReaderBeforeTheRewriteToo()
    {
        // The reference reader is not only a check of the writer: it reads the independent builder's files, which have the layout of
        // [MS-CFB] but not that of the PowerSharp writer, and finds the content that the builder put in.
        var builder = new CfbBuilder();
        builder.Root.AddStream("Mini", Pattern(333, 41));
        builder.Root.AddStream("Regular", Pattern(9000, 42));
        builder.Root.AddStorage("Dir").AddStream("Inner", Pattern(4097, 43));

        var reference = new ReferenceCfbReader(builder.Build(), strict: false);

        Assert.AreEqual(512, reference.SectorSize);
        List<ReferenceCfbReader.Node> nodes = reference.Snapshot();
        CollectionAssert.AreEqual(
            new[] { string.Empty, "Dir", "Dir\0Inner", "Mini", "Regular" },
            nodes.Select(static node => node.Path).ToArray());
        Assert.AreEqual(Hash(Pattern(333, 41)), nodes.Single(static node => node.Path == "Mini").Sha256);
        Assert.AreEqual(Hash(Pattern(9000, 42)), nodes.Single(static node => node.Path == "Regular").Sha256);
        Assert.AreEqual(Hash(Pattern(4097, 43)), nodes.Single(static node => node.Path == "Dir\0Inner").Sha256);
    }

    [TestMethod]
    public void Rewrite_AfterReadingTheStreamsBeforeSaving_GivesTheSameBytes()
    {
        // Streams are read lazily from the source. A stream that was read before the save must not change what is written.
        byte[] original = BuildPpt();
        using OperationScope scope = NewScope(new RecordingDiagnosticsSink());
        using var untouched = CompoundFile.Open(new MemoryStream(original), scope);
        using var touched = CompoundFile.Open(new MemoryStream(original), scope);
        _ = ReadAll(touched.Root.GetStream("PowerPoint Document")!);
        _ = touched.Root.GetStream("Pictures")!.Length;

        CollectionAssert.AreEqual(Save(untouched), Save(touched));
    }

    [TestMethod]
    [Requirement("FR-PKG-367")]
    public void Rewrite_EveryCompoundFileOfTheCorpus_KeepsEveryEntryAndItsMetadata()
    {
        IReadOnlyList<CorpusFile> files = CorpusApi.Query("container:cfb and not malformed and not hostile");
        if (files.Count == 0)
        {
            Assert.Inconclusive("The corpus has no compound file (container:cfb) yet that is neither malformed nor hostile; the files built by BuildSample stand in for the PPT, OLE object, vbaProject.bin and encrypted package files until it has.");
        }

        foreach (CorpusFile file in files)
        {
            AssertRewriteKeepsEverything(file.Id, file.ReadAllBytes());
        }
    }
}
