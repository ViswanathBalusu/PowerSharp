// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Dir;
using PowerSharp.Vba.Modules;
using static PowerSharp.Tests.Vba.Compression.VbaChunkBuilder;

namespace PowerSharp.Tests.Vba.Modules;

/// <summary>
/// Tests of <see cref="DesignerStoragePreserver"/> (T33.01.05, FR-VBA-044, FR-VBA-005, SR-VBA-009). The form storages are built here
/// from literal names and bytes: the entry order is the name order of [MS-CFB] 2.6.4 (shorter names first, then by uppercase code unit),
/// worked out by hand, not taken from the code under test.
/// </summary>
[TestClass]
public sealed class DesignerStoragePreserverTests
{
    private const string FormName = "UserForm1";
    private const string CompObjName = "\u0001CompObj";
    private const string VbFrameName = "\u0003VBFrame";

    // MODULETYPE of a document, class or designer module.
    private const ushort ClassLike = 0x0022;

    // The class identifier of Forms.Form.1, and a second one for the nested control storage.
    private static readonly Guid s_formClassId = new("C62A69F0-16DC-11CE-9E98-00AA00574A4F");
    private static readonly Guid s_controlClassId = new("8BD21D40-EC42-11CE-9E0D-00AA006002F3");
    private static readonly DateTime s_modified = new(2024, 3, 5, 6, 7, 8, DateTimeKind.Utc);
    private static readonly string[] s_formOrder = ["f", "o", "i05", CompObjName, VbFrameName];
    private static readonly string[] s_controlOrder = ["f", "i01"];
    private static readonly DateTime s_created = new(2023, 12, 31, 23, 59, 59, DateTimeKind.Utc);

    // ---- Preserve (FR-VBA-044) ----

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Preserve_CopiesTheWholeSubtreeWithNamesMetadataAndBytes()
    {
        using var form = FormFile.Create();

        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName);

        Assert.AreEqual(FormName, designer.Name);
        Assert.AreEqual(s_formClassId, designer.Root.ClassId);
        Assert.AreEqual(0x0000_0F01u, designer.Root.StateBits);
        Assert.IsTrue(designer.Root.IsStorage);
        Assert.IsNull(designer.Root.Content);
        Assert.AreEqual(9, designer.EntryCount, "The form, five entries below it, the nested storage's two streams and one more storage.");
        Assert.AreEqual(
            FormFile.CompObj.Length + FormFile.VbFrame.Length + FormFile.F.Length + FormFile.O.Length + FormFile.ControlF.Length + FormFile.ControlX.Length,
            designer.ContentBytes);

        // Name order: "f" and "o" (one unit), "i05" (three), then the two nine-unit names, whose first code units are U+0001 and U+0003.
        CollectionAssert.AreEqual(
            s_formOrder,
            designer.Root.Children.Select(static child => child.Name).ToArray());
        AssertStream(designer.Root.Children[0], FormFile.F);
        AssertStream(designer.Root.Children[1], FormFile.O);
        AssertStream(designer.Root.Children[3], FormFile.CompObj);
        AssertStream(designer.Root.Children[4], FormFile.VbFrame);

        VbaDesignerEntry control = designer.Root.Children[2];
        Assert.IsTrue(control.IsStorage);
        Assert.AreEqual(s_controlClassId, control.ClassId);
        Assert.AreEqual(s_modified, control.ModifiedTimeUtc);
        Assert.AreEqual(s_created, control.CreationTimeUtc);
        CollectionAssert.AreEqual(s_controlOrder, control.Children.Select(static child => child.Name).ToArray());
        AssertStream(control.Children[0], FormFile.ControlF);
        VbaDesignerEntry inner = control.Children[1];
        Assert.IsTrue(inner.IsStorage);
        Assert.IsNull(inner.ModifiedTimeUtc, "A time that is not set stays not set.");
        AssertStream(SingleOf(inner.Children), FormFile.ControlX);
        form.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Preserve_KeepsAnEmptyStreamAndAnEmptyStorage()
    {
        using OperationScope scope = NewScope(out _);
        using var file = CompoundFile.Create();
        CfbStorage form = file.Root.AddStorage(FormName);
        form.AddStream("o");
        form.AddStorage("i01");

        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(form, scope, FormName);

        Assert.AreEqual(3, designer.EntryCount);
        Assert.AreEqual(0L, designer.ContentBytes);
        VbaDesignerEntry stream = designer.Root.Children.Single(static child => !child.IsStorage);
        Assert.AreEqual("o", stream.Name);
        Assert.IsEmpty(stream.Content!);
        VbaDesignerEntry storage = designer.Root.Children.Single(static child => child.IsStorage);
        Assert.AreEqual("i01", storage.Name);
        Assert.IsEmpty(storage.Children);
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Preserve_SurvivesTheDisposalOfTheCompoundFileItWasReadFrom()
    {
        VbaDesignerStorage designer;
        using (var form = FormFile.Create())
        {
            designer = DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName);
        }

        using OperationScope scope = NewScope(out _);
        using var target = CompoundFile.Create();
        DesignerStoragePreserver.Emit(designer, target.Root);

        CfbStorage emitted = target.Root.GetStorage(FormName)!;
        AssertStream(emitted.GetStream("o")!, FormFile.O);
    }

    // ---- Emit: byte-identical round trip (FR-VBA-044, SR-VBA-009) ----

    [TestMethod]
    [Requirement("FR-VBA-044")]
    [Requirement("SR-VBA-009")]
    public void Emit_ReproducesAFormWithControlsByteIdentically()
    {
        using var form = FormFile.Create();
        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName);

        using var target = CompoundFile.Create();
        CfbStorage emitted = DesignerStoragePreserver.Emit(designer, target.Root);
        using var output = new MemoryStream();
        target.Save(output, new CfbWriteOptions(), form.Scope);

        Assert.AreSame(emitted, target.Root.GetStorage(FormName));
        CollectionAssert.AreEqual(form.Bytes, output.ToArray(), "The file with only the form is the file that was read, byte for byte.");
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    [Requirement("SR-VBA-009")]
    public void Emit_ReproducesTheFormNextToOtherEntriesWithTheSameTreeAndMetadata()
    {
        using var form = FormFile.Create(withNeighbours: true);
        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName);

        using var target = CompoundFile.Create();
        target.Root.AddStream("PROJECT").SetContent(Ascii("ID=\"{0}\"\r\n"));
        target.Root.AddStorage("VBA").AddStream("dir").SetContent(B(1, 2, 3));
        DesignerStoragePreserver.Emit(designer, target.Root);
        using var output = new MemoryStream();
        target.Save(output, new CfbWriteOptions(), form.Scope);
        using var reopened = CompoundFile.Open(new MemoryStream(output.ToArray()), form.Scope);

        CollectionAssert.AreEqual(
            Describe(form.FormStorage),
            Describe(reopened.Root.GetStorage(FormName)!),
            "Names, class identifiers, state bits, times and bytes of every entry of the form agree.");
        form.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Emit_CanBeRepeatedIntoSeveralFilesFromOnePreservedStorage()
    {
        using var form = FormFile.Create();
        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName);

        byte[] first = EmitAndSave(designer, form.Scope);
        byte[] second = EmitAndSave(designer, form.Scope);

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual(form.Bytes, first);
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Emit_RoundTripsAStreamThatLivesInTheMiniStreamAndOneInRegularSectors()
    {
        // 63 bytes and 4095 bytes are mini-stream streams, 4096 and 70000 bytes are regular ones; the boundary is 4096 ([MS-CFB] 2.1).
        using OperationScope scope = NewScope(out _);
        using var source = CompoundFile.Create();
        CfbStorage form = source.Root.AddStorage(FormName);
        int[] lengths = [63, 4095, 4096, 70_000];
        for (int i = 0; i < lengths.Length; i++)
        {
            form.AddStream("s" + i).SetContent(Noise(lengths[i], seed: (uint)(i + 1)));
        }

        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(form, scope, FormName);
        using var target = CompoundFile.Create();
        DesignerStoragePreserver.Emit(designer, target.Root);

        for (int i = 0; i < lengths.Length; i++)
        {
            AssertStream(target.Root.GetStorage(FormName)!.GetStream("s" + i)!, Noise(lengths[i], seed: (uint)(i + 1)));
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Emit_RefusesAParentThatAlreadyHasAnEntryOfThatName()
    {
        using var form = FormFile.Create();
        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName);
        using var target = CompoundFile.Create();
        target.Root.AddStream("USERFORM1");

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => DesignerStoragePreserver.Emit(designer, target.Root));

        StringAssert.Contains(exception.Message, FormName);
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Emit_RefusesAnEntryWhoseNameACompoundFileCannotHold()
    {
        // A damaged file can carry a name with a '/', which the reader exposes as stored and a new file cannot hold ([MS-CFB] and FR-PKG-364).
        byte[] bytes = SaveFile(
            file =>
            {
                CfbStorage form = file.Root.AddStorage(FormName);
                form.AddStream("AAAA").SetContent(B(1));
            });
        byte[] needle = Encoding.Unicode.GetBytes("AAAA");
        int at = bytes.AsSpan().IndexOf(needle);
        Assert.IsGreaterThan(0, at, "The name is in the directory.");
        bytes[at + 6] = (byte)'/';
        using OperationScope scope = NewScope(out _);
        using var damaged = CompoundFile.Open(new MemoryStream(bytes), scope);
        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(damaged.Root.GetStorage(FormName)!, scope, FormName);
        Assert.AreEqual("AAA/", SingleOf(designer.Root.Children).Name);
        using var target = CompoundFile.Create();

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => DesignerStoragePreserver.Emit(designer, target.Root));

        Assert.IsInstanceOfType<ArgumentException>(exception.InnerException);
        StringAssert.Contains(exception.Message, "AAA/");
    }

    // ---- Limits, cancellation and arguments (FR-VBA-180, FR-VBA-181, FR-VBA-185) ----

    [TestMethod]
    [Requirement("FR-VBA-180")]
    public void Preserve_AcceptsExactlyTheLimitAndRejectsOneByteMoreAsPS0511()
    {
        using OperationScope scope = NewScope(out RecordingDiagnosticsSink sink);
        using var file = CompoundFile.Create();
        CfbStorage form = file.Root.AddStorage(FormName);
        form.AddStream("f").SetContent(new byte[100]);
        form.AddStream("o").SetContent(new byte[100]);

        VbaDesignerStorage accepted = DesignerStoragePreserver.Preserve(form, scope, FormName, maxBytes: 200);
        Assert.AreEqual(200L, accepted.ContentBytes);
        sink.AssertNone();

        // "f" comes first and fits; "o" would bring the total to 200 against 199.
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => DesignerStoragePreserver.Preserve(form, scope, FormName, maxBytes: 199));

        Assert.AreEqual(DesignerStoragePreserver.DesignerStorageLimitName, exception.LimitId.Name);
        Assert.AreEqual(199L, exception.ConfiguredValue);
        Assert.AreEqual(200L, exception.ObservedValue);
        Assert.AreEqual(FormName, exception.Location!.PartName);
        sink.Only("PS0511");
    }

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void Preserve_ChecksTheLengthOfAStreamBeforeItAllocatesOrReadsIt()
    {
        // A stream that claims 3 GiB and cannot be opened: the length is checked first, so the read, which would throw, never happens.
        using OperationScope scope = NewScope(out RecordingDiagnosticsSink sink);
        using var file = CompoundFile.Create();
        CfbStorage form = file.Root.AddStorage(FormName);
        form.AddStream("o").SetContent(new HugeSource(3L * 1024 * 1024 * 1024));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => DesignerStoragePreserver.Preserve(form, scope, FormName));

        Assert.AreEqual(3L * 1024 * 1024 * 1024, exception.ObservedValue);
        Assert.AreEqual(DesignerStoragePreserver.MaxDesignerStorageBytes, exception.ConfiguredValue);
        sink.Only("PS0511");
    }

    [TestMethod]
    [Requirement("FR-VBA-185")]
    public void Preserve_HonoursCancellation()
    {
        using var cancelled = new CancellationTokenSource();
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancelled.Token);
        using var file = CompoundFile.Create();
        CfbStorage form = file.Root.AddStorage(FormName);
        form.AddStream("o").SetContent(B(1));
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => DesignerStoragePreserver.Preserve(form, scope, FormName));
    }

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void Preserve_DoesNotUseTheCallStackForADeeplyNestedForm()
    {
        // 20,000 nested storages would overflow a recursive walk; the file is built in memory and never written.
        using OperationScope scope = NewScope(out _);
        using var file = CompoundFile.Create();
        CfbStorage current = file.Root.AddStorage(FormName);
        CfbStorage top = current;
        for (int i = 0; i < 20_000; i++)
        {
            current = current.AddStorage("d");
        }

        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(top, scope, FormName);
        Assert.AreEqual(20_001, designer.EntryCount);
        using var target = CompoundFile.Create();
        DesignerStoragePreserver.Emit(designer, target.Root);

        int depth = 0;
        CfbStorage? walk = target.Root.GetStorage(FormName);
        while (walk is not null)
        {
            depth++;
            walk = walk.GetStorage("d");
        }

        Assert.AreEqual(20_001, depth);
    }

    [TestMethod]
    public void PreserveAndEmit_RejectMisuse()
    {
        using var form = FormFile.Create();
        VbaDesignerStorage designer = DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName);
        using var target = CompoundFile.Create();

        Assert.ThrowsExactly<ArgumentNullException>(() => DesignerStoragePreserver.Preserve(null!, form.Scope, FormName));
        Assert.ThrowsExactly<ArgumentNullException>(() => DesignerStoragePreserver.Preserve(form.FormStorage, null!, FormName));
        Assert.ThrowsExactly<ArgumentNullException>(() => DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => DesignerStoragePreserver.Preserve(form.FormStorage, form.Scope, FormName, DesignerStoragePreserver.MaxDesignerStorageBytes + 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => DesignerStoragePreserver.Emit(null!, target.Root));
        Assert.ThrowsExactly<ArgumentNullException>(() => DesignerStoragePreserver.Emit(designer, null!));
    }

    // ---- Attached to the designer module by the module reader (FR-VBA-044, FR-VBA-024) ----

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Read_AttachesTheFormStorageToTheDesignerModuleAndReEmitsItByteIdentically()
    {
        byte[] formBytes = SaveFile(file => FormFile.Populate(file.Root.AddStorage(FormName)));
        using var project = ProjectFile.Create(
            "BaseClass=UserForm1\r\n",
            [ModuleRecord("UserForm1", "UserForm1", ClassLike, textOffset: 3)],
            (file, vba) =>
            {
                vba.AddStream("UserForm1").SetContent(Cat(B(1, 2, 3), Container(StoredChunk(Ascii("Attribute VB_Name = \"UserForm1\"\r\n")))));
                FormFile.Populate(file.Root.AddStorage(FormName));
            });

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, project.Declarations, project.Scope);

        VbaDesignerModule module = Assert.IsInstanceOfType<VbaDesignerModule>(SingleOf(results).Module);
        VbaDesignerStorage designer = module.DesignerStorage!;
        Assert.AreEqual(FormName, designer.Name);
        Assert.AreEqual(9, designer.EntryCount);
        AssertStream(designer.Root.Children.Single(static child => child.Name == "o"), FormFile.O);
        project.Sink.AssertNone();

        // The storage in the project's file is the same subtree as the one the module holds: emitted alone, it is the file of the form.
        using var target = CompoundFile.Create();
        DesignerStoragePreserver.Emit(designer, target.Root);
        using var output = new MemoryStream();
        target.Save(output, new CfbWriteOptions(), project.Scope);
        CollectionAssert.AreEqual(formBytes, output.ToArray());

        // Loading marks nothing as edited (the modules are added the way the project reader adds them).
        var vbaProject = new VbaProject();
        vbaProject.Modules.AddLoaded(module);
        Assert.IsFalse(vbaProject.IsEdited);
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Read_FindsTheFormStorageByTheModulesStreamNameAndKeepsItInThePreservedEntries()
    {
        using var project = ProjectFile.Create(
            "BaseClass=Login\r\n",
            [ModuleRecord("Login", "LoginStream", ClassLike)],
            (file, vba) =>
            {
                vba.AddStream("LoginStream").SetContent(Container(StoredChunk(Ascii("Attribute VB_Name = \"Login\"\r\n"))));
                FormFile.Populate(file.Root.AddStorage("LOGINSTREAM"));
            });

        VbaDesignerModule module = Assert.IsInstanceOfType<VbaDesignerModule>(SingleOf(ModuleReader.Read(project.Dir, project.Storage, project.Declarations, project.Scope)).Module);

        Assert.AreEqual("LOGINSTREAM", module.DesignerStorage!.Name, "The storage keeps the name it has in the file.");
        VbaPreservedEntry preserved = SingleOf(project.Storage.PreservedEntries);
        Assert.AreEqual("LOGINSTREAM", preserved.Entry.Name, "FR-VBA-005: the project still lists the storage, and the writer emits it through the module only.");
    }

    [TestMethod]
    [Requirement("FR-VBA-044")]
    public void Read_PreservesNoStorageForModulesThatAreNotDesigners()
    {
        // The storage named like the class module is not a designer's: the PROJECT stream does not list the module under BaseClass.
        using var project = ProjectFile.Create(
            "Class=Plain\r\nBaseClass=NoForm\r\n",
            [ModuleRecord("Plain", "Plain", ClassLike), ModuleRecord("NoForm", "NoForm", ClassLike)],
            (file, vba) =>
            {
                vba.AddStream("Plain").SetContent(Container(StoredChunk(Ascii("'p"))));
                vba.AddStream("NoForm").SetContent(Container(StoredChunk(Ascii("'n"))));
                FormFile.Populate(file.Root.AddStorage("Plain"));
            });

        IReadOnlyList<ModuleReadResult> results = ModuleReader.Read(project.Dir, project.Storage, project.Declarations, project.Scope);

        Assert.HasCount(2, results);
        VbaClassModule plain = Assert.IsInstanceOfType<VbaClassModule>(results[0].Module);
        Assert.AreEqual("Plain", plain.Name);
        Assert.IsInstanceOfType<VbaClassModule>(results[1].Module, "A BaseClass line without a storage is a class.");
        Assert.AreEqual("Plain", SingleOf(project.Storage.PreservedEntries).Entry.Name, "The unclaimed storage stays a preserved entry of the project.");
    }

    [TestMethod]
    [Requirement("FR-VBA-180")]
    public void Preserve_RejectsAStreamOneByteOverTheDefaultBoundOf64MiB()
    {
        using OperationScope scope = NewScope(out _);
        using var file = CompoundFile.Create();
        CfbStorage over = file.Root.AddStorage("Over");
        over.AddStream("f").SetContent(new HugeSource((64L * 1024 * 1024) + 1));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => DesignerStoragePreserver.Preserve(over, scope, "Over"));

        Assert.AreEqual(67_108_864L, exception.ConfiguredValue);
        Assert.AreEqual(67_108_865L, exception.ObservedValue);
    }

    // ---- Helpers ----

    private static void AssertStream(VbaDesignerEntry entry, byte[] expected)
    {
        Assert.IsFalse(entry.IsStorage, entry.Name);
        Assert.IsEmpty(entry.Children, entry.Name);
        CollectionAssert.AreEqual(expected, entry.Content, entry.Name);
    }

    private static void AssertStream(CfbStreamEntry entry, byte[] expected)
    {
        Assert.AreEqual(expected.Length, entry.Length, entry.Name);
        using Stream stream = entry.OpenRead();
        byte[] actual = new byte[expected.Length];
        stream.ReadExactly(actual);
        CollectionAssert.AreEqual(expected, actual, entry.Name);
    }

    private static byte[] EmitAndSave(VbaDesignerStorage designer, OperationScope scope)
    {
        using var target = CompoundFile.Create();
        DesignerStoragePreserver.Emit(designer, target.Root);
        using var output = new MemoryStream();
        target.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static byte[] SaveFile(Action<CompoundFile> populate)
    {
        using OperationScope scope = NewScope(out _);
        using var file = CompoundFile.Create();
        populate(file);
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    // One line per entry, with the path, the kind, the metadata and the bytes (as hex), in tree order.
    private static string[] Describe(CfbStorage storage)
    {
        var lines = new List<string>();
        var pending = new Stack<(string Path, CfbStorage Storage)>();
        pending.Push((storage.Name, storage));
        lines.Add(DescribeEntry(storage.Name, storage));
        while (pending.Count > 0)
        {
            (string path, CfbStorage current) = pending.Pop();
            foreach (CfbEntry entry in current.Entries)
            {
                string childPath = path + "/" + entry.Name;
                lines.Add(DescribeEntry(childPath, entry));
                if (entry is CfbStorage child)
                {
                    pending.Push((childPath, child));
                }
            }
        }

        lines.Sort(StringComparer.Ordinal);
        return [.. lines];
    }

    private static string DescribeEntry(string path, CfbEntry entry)
    {
        string metadata = $"{entry.ClassId}|{entry.StateBits}|{entry.CreationTimeUtc:O}|{entry.ModifiedTimeUtc:O}";
        if (entry is CfbStreamEntry stream)
        {
            using Stream content = stream.OpenRead();
            byte[] bytes = new byte[stream.Length];
            content.ReadExactly(bytes);
            return $"{path}|stream|{metadata}|{Convert.ToHexString(bytes)}";
        }

        return $"{path}|storage|{metadata}";
    }

    private static OperationScope NewScope(out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static T SingleOf<T>(IReadOnlyList<T> items)
    {
        Assert.HasCount(1, items);
        return items[0];
    }

    private static byte[] B(params byte[] bytes)
    {
        return bytes;
    }

    private static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    private static byte[] Cat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    // A deterministic byte sequence from a 32-bit linear congruential generator (the constants of Numerical Recipes).
    private static byte[] Noise(int length, uint seed)
    {
        byte[] bytes = new byte[length];
        uint state = seed;
        for (int i = 0; i < bytes.Length; i++)
        {
            state = unchecked((state * 1664525u) + 1013904223u);
            bytes[i] = (byte)(state >> 24);
        }

        return bytes;
    }

    private static byte[] U16(ushort value)
    {
        byte[] bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] U32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Rec(ushort id, byte[] data)
    {
        return Cat(U16(id), U32((uint)data.Length), data);
    }

    // The records of one module in the order of [MS-OVBA] 2.3.4.2.3.1 (the ones the reader needs).
    private static byte[] ModuleRecord(string name, string streamName, ushort type, uint textOffset = 0)
    {
        return Cat(
            Rec(0x0019, Ascii(name)),
            Rec(0x001A, Ascii(streamName)),
            Rec(0x0032, Encoding.Unicode.GetBytes(streamName)),
            Rec(0x0031, U32(textOffset)),
            Rec(type, []),
            Rec(0x002B, []));
    }

    // The form of a UserForm as Office lays it out, with literal bytes: the stream names and the nested control storages are those of
    // a form with a frame control; the bytes are made up (nothing here is parsed).
    private sealed class FormFile : IDisposable
    {
        internal static readonly byte[] CompObj = Noise(106, seed: 11);
        internal static readonly byte[] VbFrame = Ascii("VERSION 5.00\r\nBegin {C62A69F0-16DC-11CE-9E98-00AA00574A4F} UserForm1 \r\n   Caption         =   \"UserForm1\"\r\nEnd\r\n");
        internal static readonly byte[] F = Noise(448, seed: 12);
        internal static readonly byte[] O = Noise(10_000, seed: 13);
        internal static readonly byte[] ControlF = Noise(5, seed: 14);
        internal static readonly byte[] ControlX = Noise(300, seed: 15);

        private readonly CompoundFile _file;
        private readonly MemoryStream _source;

        private FormFile(byte[] bytes, OperationScope scope, RecordingDiagnosticsSink sink)
        {
            Bytes = bytes;
            Scope = scope;
            Sink = sink;
            _source = new MemoryStream(bytes);
            _file = CompoundFile.Open(_source, scope);
            FormStorage = _file.Root.GetStorage(FormName)!;
        }

        internal byte[] Bytes { get; }

        internal OperationScope Scope { get; }

        internal RecordingDiagnosticsSink Sink { get; }

        internal CfbStorage FormStorage { get; }

        // The file holds the form at the root; with neighbours it also holds a PROJECT stream and a second storage.
        internal static FormFile Create(bool withNeighbours = false)
        {
            OperationScope scope = NewScope(out RecordingDiagnosticsSink sink);
            byte[] bytes = SaveFile(
                file =>
                {
                    Populate(file.Root.AddStorage(FormName));
                    if (withNeighbours)
                    {
                        file.Root.AddStream("PROJECT").SetContent(Ascii("Name=\"VBAProject\"\r\n"));
                        file.Root.AddStorage("Other").AddStream("x").SetContent(B(9));
                    }
                });
            return new FormFile(bytes, scope, sink);
        }

        internal static void Populate(CfbStorage form)
        {
            form.ClassId = s_formClassId;
            form.StateBits = 0x0000_0F01;
            form.AddStream(CompObjName).SetContent(CompObj);
            form.AddStream(VbFrameName).SetContent(VbFrame);
            form.AddStream("f").SetContent(F);
            form.AddStream("o").SetContent(O);
            CfbStorage control = form.AddStorage("i05");
            control.ClassId = s_controlClassId;
            control.CreationTimeUtc = s_created;
            control.ModifiedTimeUtc = s_modified;
            control.AddStream("f").SetContent(ControlF);
            control.AddStorage("i01").AddStream("x").SetContent(ControlX);
        }

        public void Dispose()
        {
            _file.Dispose();
            _source.Dispose();
            Scope.Dispose();
        }
    }

    // A project as the module reader sees it: VBA/dir (compressed) with the given module records, a PROJECT stream with the given lines,
    // and whatever the test adds.
    private sealed class ProjectFile : IDisposable
    {
        private readonly VbaProjectReader _reader;

        private ProjectFile(
            OperationScope scope,
            RecordingDiagnosticsSink sink,
            VbaProjectReader reader,
            VbaProjectStorage storage,
            DirStreamReader dir,
            ProjectModuleDeclarations declarations)
        {
            Scope = scope;
            Sink = sink;
            _reader = reader;
            Storage = storage;
            Dir = dir;
            Declarations = declarations;
        }

        internal OperationScope Scope { get; }

        internal RecordingDiagnosticsSink Sink { get; }

        internal VbaProjectStorage Storage { get; }

        internal DirStreamReader Dir { get; }

        internal ProjectModuleDeclarations Declarations { get; }

        internal static ProjectFile Create(string projectLines, byte[][] modules, Action<CompoundFile, CfbStorage> populate)
        {
            OperationScope scope = NewScope(out RecordingDiagnosticsSink sink);
            byte[] dirRecords = Cat(
                Rec(0x0001, U32(3)),
                Rec(0x0003, U16(1252)),
                Rec(0x0004, Ascii("VBAProject")),
                Rec(0x000F, U16((ushort)modules.Length)),
                Rec(0x0013, U16(0xFFFF)),
                Cat(modules),
                Rec(0x0010, []));
            using var file = CompoundFile.Create();
            CfbStorage vba = file.Root.AddStorage("VBA");
            vba.AddStream("dir").SetContent(VbaCompressor.Compress(dirRecords));
            file.Root.AddStream("PROJECT").SetContent(Ascii(projectLines));
            populate(file, vba);
            using var output = new MemoryStream();
            file.Save(output, new CfbWriteOptions(), scope);

            var reader = new VbaProjectReader(new MemorySource(output.ToArray()), scope);
            VbaProjectStorage storage = reader.GetProject()!.Storage!;
            var dir = DirStreamReader.Open(storage.DirStream, scope);
            dir.ReadProjectInformation();
            sink.Clear();
            return new ProjectFile(scope, sink, reader, storage, dir, ProjectModuleDeclarations.Parse(Ascii(projectLines), Encoding.ASCII));
        }

        public void Dispose()
        {
            Dir.Dispose();
            _reader.Dispose();
            Scope.Dispose();
        }
    }

    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }

    // A source that claims a length and has no bytes: opening it fails, which shows that the length was checked before any read.
    private sealed class HugeSource(long length) : IBlobSource
    {
        public long Length => length;

        public Stream OpenRead()
        {
            throw new IOException("The length must be checked before the bytes are read.");
        }
    }
}
