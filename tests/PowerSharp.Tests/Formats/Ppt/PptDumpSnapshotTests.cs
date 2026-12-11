// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tools;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of the PptDump diagnostic tool (T22.01.05, TR-PPT-002; tools/PptDump/PptDumper.cs is compiled into this project). Three presentations are
/// built here from literal bytes, the way [MS-PPT] lays them out, and their dumps are compared with the committed snapshots in
/// <c>Formats/Ppt/Snapshots</c>: one user edit, an incremental save with two user edits and a preserved storage, and a damaged file without a
/// <c>Current User</c> stream whose records are clamped, unknown, misplaced and of the wrong version. The offsets in the snapshots follow from the
/// layout of each stream (see the comments of the builders), not from the output of the tool. A mismatch writes the dump it got next to the test
/// assembly as <c>Snapshots/&lt;name&gt;.actual.txt</c>, to be reviewed and copied over the snapshot.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PPT-002")]
public sealed class PptDumpSnapshotTests
{
    private const ushort Container = 0xF;

    // ---- Snapshots ----

    [TestMethod]
    public void Dump_OfOneUserEdit_MatchesTheSnapshot()
    {
        AssertSnapshot("minimal.ppt", BuildMinimal());
    }

    [TestMethod]
    public void Dump_OfAnIncrementalSave_MatchesTheSnapshot()
    {
        AssertSnapshot("incremental.pps", BuildIncremental());
    }

    [TestMethod]
    public void Dump_OfADamagedFile_MatchesTheSnapshot()
    {
        AssertSnapshot("damaged.pot", BuildDamaged());
    }

    // ---- Properties of the format ----

    [TestMethod]
    public void Dump_IsTheSameEveryTimeAndUsesLfLineEndingsForAnyWriter()
    {
        byte[] file = BuildIncremental();

        string first = DumpOf("a.ppt", file);
        string second = DumpOf("a.ppt", file);
        using var crlf = new StringWriter { NewLine = "\r\n" };
        using var stream = new MemoryStream(file);
        PptDumper.Dump(stream, "a.ppt", crlf);

        Assert.AreEqual(first, second);
        Assert.AreEqual(first, crlf.ToString());
        Assert.IsFalse(first.Contains('\r', StringComparison.Ordinal));
        Assert.IsTrue(first.EndsWith('\n'));
        Assert.IsTrue(first.All(static c => c == '\n' || (c >= ' ' && c <= '~')), "The dump is ASCII.");
    }

    [TestMethod]
    public void Dump_NamesTheFormatOfTheExtension()
    {
        byte[] file = BuildMinimal();

        StringAssert.Contains(DumpOf("deck.ppt", file), "\nformat: Ppt\n", StringComparison.Ordinal);
        StringAssert.Contains(DumpOf("show.PPS", file), "\nformat: Pps\n", StringComparison.Ordinal);
        StringAssert.Contains(DumpOf("base.pot", file), "\nformat: Pot\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Dump_StopsAUserEditChainThatLoopsBack()
    {
        // An 8-byte record at 0, then two user edits at 8 and 44 that name each other as the previous edit; Current User points at the first.
        byte[] edits =
        [
            .. Record(0, 0, 0x7777, []),
            .. UserEdit(offsetLastEdit: 44, offsetPersistDirectory: 0),
            .. UserEdit(offsetLastEdit: 8, offsetPersistDirectory: 0),
        ];
        byte[] file = BuildFile(edits, CurrentUser(offsetToCurrentEdit: 8));

        string dump = DumpOf("loop.ppt", file);

        StringAssert.Contains(dump, "\ncount: 2\nchain end: cycle at 0x00000008\n", StringComparison.Ordinal);
        StringAssert.Contains(dump, "\n  persist directory: no PersistDirectoryAtom at 0x00000000 (type 0x7777)\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Dump_PrintsTheOffsetThatIsNoUserEditAndRecoversThroughTheScan()
    {
        // A user edit at 0 with an empty directory at 36; Current User points beyond the stream.
        byte[] stream = [.. UserEdit(offsetLastEdit: 0, offsetPersistDirectory: 36), .. Record(0, 0, 0x1772, [])];
        byte[] file = BuildFile(stream, CurrentUser(offsetToCurrentEdit: 5000));

        string dump = DumpOf("lost.ppt", file);

        StringAssert.Contains(dump, "\nstart: none (offsetToCurrentEdit 0x00001388 is not a UserEditAtom)\n", StringComparison.Ordinal);
        StringAssert.Contains(dump, "\nrecovery scan: 1 candidates\n  candidate 0x00000000 directory=valid\n", StringComparison.Ordinal);
        StringAssert.Contains(dump, "\nstart: 0x00000000 (recovery scan)\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Dump_OfAFileThatIsNoCompoundFile_EndsWithAnErrorSection()
    {
        using var input = new MemoryStream("this is not a compound file"u8.ToArray());
        using var writer = new StringWriter();

        bool complete = PptDumper.Dump(input, "text.ppt", writer);
        string dump = writer.ToString();

        Assert.IsFalse(complete);
        StringAssert.StartsWith(dump, "PptDump 1\nfile: text.ppt\n[error]\nPS", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Dump_OfACompoundFileWithoutAPowerPointDocument_EndsWithAnErrorSection()
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("WordDocument").SetContent(new byte[] { 1 });
        using var input = new MemoryStream(Save(file));
        using var writer = new StringWriter();

        bool complete = PptDumper.Dump(input, "word.doc", writer);

        Assert.IsFalse(complete);
        StringAssert.Contains(writer.ToString(), "\n[error]\nPS0610: ", StringComparison.Ordinal);
    }

    // ---- The command line ----

    [TestMethod]
    public void Run_WithoutAFileOrWithAnUnknownOption_ReturnsTheUsageExitCode()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.AreEqual(2, PptDumper.Run([], output, error));
        Assert.AreEqual(2, PptDumper.Run(["--bogus", "a.ppt"], output, error));
        Assert.AreEqual(2, PptDumper.Run(["a.ppt", "b.ppt"], output, error));
        Assert.AreEqual(2, PptDumper.Run(["a.ppt", "--output"], output, error));
        Assert.AreEqual(0, PptDumper.Run(["--help"], output, error));
        StringAssert.Contains(output.ToString(), "Usage: dotnet run tools/PptDump/PptDump.cs", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_WithAMissingFile_ReturnsTheUsageExitCode()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        string missing = Path.Combine(Path.GetTempPath(), "powersharp-pptdump-" + Guid.NewGuid().ToString("N") + ".ppt");

        Assert.AreEqual(2, PptDumper.Run([missing], output, error));
        Assert.AreEqual(0, output.ToString().Length);
        StringAssert.Contains(error.ToString(), "Cannot read or write a file", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_WritesTheDumpToTheOutputFileAsUtf8WithoutByteOrderMarkAndTheDirectoryIsNotPrinted()
    {
        string directory = Path.Combine(Path.GetTempPath(), "powersharp-pptdump-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string input = Path.Combine(directory, "deck.ppt");
            string output = Path.Combine(directory, "dump.txt");
            File.WriteAllBytes(input, BuildMinimal());
            using var console = new StringWriter();
            using var error = new StringWriter();

            int exit = PptDumper.Run([input, "--output", output], console, error);

            Assert.AreEqual(0, exit);
            Assert.AreEqual(0, console.ToString().Length);
            byte[] bytes = File.ReadAllBytes(output);
            Assert.AreNotEqual((byte)0xEF, bytes[0], "No byte order mark.");
            string text = Encoding.UTF8.GetString(bytes);
            Assert.AreEqual(DumpOf("deck.ppt", BuildMinimal()), text);
            Assert.IsFalse(text.Contains(directory, StringComparison.Ordinal));

            using var viaConsole = new StringWriter();
            Assert.AreEqual(0, PptDumper.Run([input], viaConsole, error));
            Assert.AreEqual(text, viaConsole.ToString());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // ---- The three presentations ----

    // Stream layout (offsets in hex):
    //   0000  RT_Document container, length 20: RT_DocumentAtom (v1, 4 bytes), RT_EndDocumentAtom
    //   001C  RT_Slide container, length 10: RT_SlideAtom (v2, 2 bytes)
    //   002E  RT_PersistDirectoryAtom, length 12: persistId 1, count 2, offsets 0000 and 001C
    //   0042  RT_UserEditAtom, length 28: offsetLastEdit 0, offsetPersistDirectory 002E
    // Current User: 44 bytes (8 header + 36), name "Test", offsetToCurrentEdit 0042.
    // Pictures: one JPEG blip with a 3-byte body.
    private static byte[] BuildMinimal()
    {
        byte[] document =
        [
            .. Record(Container, 0, 0x03E8, [.. Record(1, 0, 0x03E9, [0, 0, 0, 0]), .. Record(0, 0, 0x03EA, [])]),
            .. Record(Container, 0, 0x03EE, Record(2, 0, 0x03EF, [0, 0])),
            .. PersistDirectory((1, [0x00, 0x1C])),
            .. UserEdit(offsetLastEdit: 0, offsetPersistDirectory: 0x2E, lastSlideIdRef: 256, persistIdSeed: 3),
        ];
        var file = CompoundFile.Create();
        file.Root.ClassId = new Guid("64818D10-4F9B-11CF-86EA-00AA00B929E8");
        file.Root.AddStream("PowerPoint Document").SetContent(document);
        file.Root.AddStream("Current User").SetContent(CurrentUser(offsetToCurrentEdit: 0x42));
        file.Root.AddStream("Pictures").SetContent(Record(0, 0x46A, 0xF01D, [1, 2, 3]));
        file.Root.AddStream("\u0005SummaryInformation").SetContent(new byte[] { 0xFE, 0xFF });
        return Save(file);
    }

    // Stream layout: the stream of BuildMinimal, then
    //   0066  RT_Slide container, length 10: RT_SlideAtom (v2, 2 bytes)
    //   0078  RT_PersistDirectoryAtom, length 16: persistId 2 -> 0066, persistId 4 -> 001C
    //   0090  RT_UserEditAtom, length 28: offsetLastEdit 0042, offsetPersistDirectory 0078
    // Current User points at 0090. Merged: 1 -> 0000 (edit 1), 2 -> 0066 (edit 0), 4 -> 001C (edit 0).
    // The root also holds a storage MsoDataStore with one stream, which is preserved.
    private static byte[] BuildIncremental()
    {
        byte[] document =
        [
            .. Record(Container, 0, 0x03E8, [.. Record(1, 0, 0x03E9, [0, 0, 0, 0]), .. Record(0, 0, 0x03EA, [])]),
            .. Record(Container, 0, 0x03EE, Record(2, 0, 0x03EF, [0, 0])),
            .. PersistDirectory((1, [0x00, 0x1C])),
            .. UserEdit(offsetLastEdit: 0, offsetPersistDirectory: 0x2E, lastSlideIdRef: 256, persistIdSeed: 3),
            .. Record(Container, 0, 0x03EE, Record(2, 0, 0x03EF, [0, 0])),
            .. PersistDirectory((2, [0x66]), (4, [0x1C])),
            .. UserEdit(offsetLastEdit: 0x42, offsetPersistDirectory: 0x78, lastSlideIdRef: 257, persistIdSeed: 5),
        ];
        var file = CompoundFile.Create();
        file.Root.ClassId = new Guid("64818D10-4F9B-11CF-86EA-00AA00B929E8");
        file.Root.AddStream("PowerPoint Document").SetContent(document);
        file.Root.AddStream("Current User").SetContent(CurrentUser(offsetToCurrentEdit: 0x90));
        CfbStorage store = file.Root.AddStorage("MsoDataStore");
        store.ClassId = new Guid("A1A2A3A4-B1B2-C1C2-D1D2-D3D4D5D6D7D8");
        store.AddStream("Item1").SetContent(new byte[] { 0x42 });
        return Save(file);
    }

    // Stream layout, no Current User and no Pictures stream:
    //   0000  RT_Slide container, length 28: RT_SlideAtom with recVer 1 (2 required), a record of the unknown type 7777,
    //         RT_EndDocumentAtom (which belongs in a document container)
    //   0024  RT_PersistDirectoryAtom, length 8: persistId 1, count 1, offset 0000
    //   0034  RT_UserEditAtom, length 28: offsetPersistDirectory 0024
    //   0058  RT_Slide container that states length 256 and has 4 bytes
    private static byte[] BuildDamaged()
    {
        byte[] document =
        [
            .. Record(Container, 0, 0x03EE, [.. Record(1, 0, 0x03EF, [0, 0]), .. Record(0, 0, 0x7777, [9, 9]), .. Record(0, 0, 0x03EA, [])]),
            .. PersistDirectory((1, [0x00])),
            .. UserEdit(offsetLastEdit: 0, offsetPersistDirectory: 0x24, lastSlideIdRef: 256, persistIdSeed: 2),
            .. RecordWithStatedLength(Container, 0, 0x03EE, 256, [1, 2, 3, 4]),
        ];
        var file = CompoundFile.Create();
        file.Root.AddStream("PowerPoint Document").SetContent(document);
        return Save(file);
    }

    // The file made of a PowerPoint Document and a Current User stream.
    private static byte[] BuildFile(byte[] document, byte[] currentUser)
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("PowerPoint Document").SetContent(document);
        file.Root.AddStream("Current User").SetContent(currentUser);
        return Save(file);
    }

    // ---- Record builders (little-endian, as [MS-PPT] 2.3.1) ----

    private static byte[] Record(ushort version, ushort instance, ushort type, byte[] body)
    {
        return RecordWithStatedLength(version, instance, type, (uint)body.Length, body);
    }

    private static byte[] RecordWithStatedLength(ushort version, ushort instance, ushort type, uint length, byte[] body)
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes((ushort)((instance << 4) | version)));
        bytes.AddRange(BitConverter.GetBytes(type));
        bytes.AddRange(BitConverter.GetBytes(length));
        bytes.AddRange(body);
        return [.. bytes];
    }

    // The PersistDirectoryAtom: groups of (persistId | count << 20) followed by count 32-bit offsets. The offsets are given as bytes of one
    // 8-bit value each, which is enough for these small streams.
    private static byte[] PersistDirectory(params (int Id, byte[] Offsets)[] groups)
    {
        var body = new List<byte>();
        foreach ((int id, byte[] offsets) in groups)
        {
            body.AddRange(BitConverter.GetBytes((uint)(id | (offsets.Length << 20))));
            foreach (byte offset in offsets)
            {
                body.AddRange(BitConverter.GetBytes((uint)offset));
            }
        }

        return Record(0, 0, 0x1772, [.. body]);
    }

    private static byte[] UserEdit(uint offsetLastEdit, uint offsetPersistDirectory, uint lastSlideIdRef = 256, uint persistIdSeed = 2)
    {
        var body = new List<byte>();
        body.AddRange(BitConverter.GetBytes(lastSlideIdRef));
        body.AddRange(BitConverter.GetBytes((ushort)0));
        body.Add(0);
        body.Add(3);
        body.AddRange(BitConverter.GetBytes(offsetLastEdit));
        body.AddRange(BitConverter.GetBytes(offsetPersistDirectory));
        body.AddRange(BitConverter.GetBytes(1u));
        body.AddRange(BitConverter.GetBytes(persistIdSeed));
        body.AddRange(BitConverter.GetBytes((ushort)1));
        body.AddRange(BitConverter.GetBytes((ushort)0));
        return Record(0, 0, 0x0FF5, [.. body]);
    }

    // The Current User stream for the user "Test".
    private static byte[] CurrentUser(uint offsetToCurrentEdit)
    {
        byte[] name = "Test"u8.ToArray();
        var body = new List<byte>();
        body.AddRange(BitConverter.GetBytes(0x14u));
        body.AddRange(BitConverter.GetBytes(0xE391C05Fu));
        body.AddRange(BitConverter.GetBytes(offsetToCurrentEdit));
        body.AddRange(BitConverter.GetBytes((ushort)name.Length));
        body.AddRange(BitConverter.GetBytes((ushort)0x03F4));
        body.Add(3);
        body.Add(0);
        body.AddRange(BitConverter.GetBytes((ushort)0));
        body.AddRange(name);
        body.AddRange(BitConverter.GetBytes(8u));
        body.AddRange(Encoding.Unicode.GetBytes("Test"));
        return Record(0, 0, 0x0FF6, [.. body]);
    }

    // ---- Helpers ----

    private static byte[] Save(CompoundFile file)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static string DumpOf(string name, byte[] file)
    {
        using var stream = new MemoryStream(file);
        using var writer = new StringWriter();
        PptDumper.Dump(stream, name, writer);
        return writer.ToString();
    }

    private static void AssertSnapshot(string name, byte[] file)
    {
        string actual = DumpOf(name, file);
        string directory = Path.Combine(AppContext.BaseDirectory, "Snapshots");
        string expectedPath = Path.Combine(directory, name + ".dump.txt");
        string expected = File.Exists(expectedPath) ? File.ReadAllText(expectedPath).Replace("\r\n", "\n", StringComparison.Ordinal) : "<missing snapshot>";
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            string actualPath = Path.Combine(directory, name + ".actual.txt");
            Directory.CreateDirectory(directory);
            File.WriteAllText(actualPath, actual, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Assert.Fail("The dump of " + name + " differs from " + expectedPath + ". The dump it got is in " + actualPath + ".");
        }
    }
}
