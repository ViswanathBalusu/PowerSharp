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
using PowerSharp.Vba.Writer;

namespace PowerSharp.Tests.Vba.Writer;

/// <summary>
/// Tests of <see cref="VbaWriteDecision"/> and of <see cref="VbaProject.ToBinary()"/> that uses it (T33.04.03; FR-VBA-086, IR-VBA-004).
/// The stored project is the one of the writer tests: built from literal records, with module <c>PerformanceCache</c> bytes, a host cache
/// stream, a version header that is not the source-only stub and a digital signature, so that a copy and a rebuild differ.
/// </summary>
[TestClass]
public sealed class VbaWriteDecisionTests
{
    private const string SignatureName = "\u0005DigitalSignature";

    private static readonly string[] s_ps3308 = ["PS3308"];
    private static readonly byte[] s_stub = [0xCC, 0x61, 0xFF, 0xFF, 0x00, 0x00, 0x00];
    private static readonly byte[] s_storedVersionHeader = [0xCC, 0x61, 0xB2, 0x00, 0x00, 0x03, 0x00, 0x77, 0x77];
    private static readonly byte[] s_signature = [0x30, 0x82];
    private static readonly byte[] s_cache = [0xAA, 0xBB, 0xCC];
    private static readonly byte[] s_hostCache = [0xEE, 0xEE];
    private static readonly string[] s_addedModules = ["ThisPresentation", "Module1", "Class1", "UserForm1", "Added"];

    private const string RegisteredLibId = "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\System32\\stdole2.tlb#OLE Automation";

    // ---- Verbatim copy of an unchanged project (FR-VBA-086, IR-VBA-004) ----

    [TestMethod]
    [Requirement("FR-VBA-086")]
    [Requirement("IR-VBA-004")]
    public void ToBinary_OfALoadedAndUnchangedProject_IsByteIdenticalToTheStoredBytes()
    {
        byte[] stored = VbaProjectWriterTests.StoredProject.Build();
        var project = VbaProject.FromBinary(stored);

        byte[] written = project.ToBinary();

        CollectionAssert.AreEqual(stored, written);
        using var file = OpenedFile.Open(written);
        CollectionAssert.AreEqual(s_storedVersionHeader, file.Read("VBA/_VBA_PROJECT"), "The version header of the host is kept, so the host does not recompile.");
        CollectionAssert.AreEqual(s_signature, file.Read(SignatureName), "The signature is kept.");
        CollectionAssert.AreEqual(s_hostCache, file.Read("VBA/__SRP_0"), "The host's compiled cache is kept.");
        CollectionAssert.AreEqual(Concat(s_cache, VbaCompressor.Compress(Encoding.ASCII.GetBytes(VbaProjectWriterTests.StoredProject.Module1Text))), file.Read("VBA/Module1"), "The PerformanceCache of a module is kept.");
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    public void ToBinary_ReturnsANewArrayEveryTime_AndKeepsTheStoredCopyIntactWhenTheCallerChangesIt()
    {
        byte[] stored = VbaProjectWriterTests.StoredProject.Build();
        byte[] expected = (byte[])stored.Clone();
        var project = VbaProject.FromBinary(stored);

        byte[] first = project.ToBinary();
        first[0] ^= 0xFF;
        Array.Clear(stored);
        byte[] second = project.ToBinary();

        Assert.AreNotSame(first, second);
        CollectionAssert.AreEqual(expected, second, "The project owns a private copy of the bytes it was read from.");
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    [Requirement("IR-VBA-004")]
    public void ToBinary_OfAProjectOpenedFromAPresentation_CopiesTheOriginalBytesWithoutParsingThem()
    {
        byte[] stored = VbaProjectWriterTests.StoredProject.Build();
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var reader = new VbaProjectReader(new MemorySource(stored), scope);
        VbaProject project = reader.GetProject()!;

        byte[] written = project.ToBinary(scope);

        CollectionAssert.AreEqual(stored, written);
        Assert.IsNull(project.Loaded, "An unchanged project is copied without reading its dir stream (FR-VBA-004).");
        Assert.IsEmpty(sink.Codes);
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    public void ToBinary_OfAnUntouchedProjectWhoseDirStreamIsDamaged_StillCopiesTheOriginalBytes()
    {
        byte[] damaged = BuildWithDamagedDir();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var reader = new VbaProjectReader(new MemorySource(damaged), scope);
        VbaProject project = reader.GetProject()!;

        CollectionAssert.AreEqual(damaged, project.ToBinary(scope));
        Assert.ThrowsExactly<CorruptDocumentException>(() => { _ = project.Modules; });
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    public void ReadingTheModelWithoutEditingIt_KeepsTheVerbatimCopy()
    {
        byte[] stored = VbaProjectWriterTests.StoredProject.Build();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var reader = new VbaProjectReader(new MemorySource(stored), scope);
        VbaProject project = reader.GetProject()!;

        Assert.HasCount(4, project.Modules);
        Assert.AreEqual("Stored", project.Name);
        Assert.AreEqual(VbaProjectWriterTests.StoredProject.Module1Text, project.Modules[1].SourceCode);
        project.Modules[1].SourceCode = project.Modules[1].SourceCode;
        project.Description = "A project";

        Assert.IsFalse(project.IsEdited, "Writing a value that is already there is no edit.");
        Assert.IsNotNull(project.Loaded, "The model was read.");
        CollectionAssert.AreEqual(stored, project.ToBinary(scope));
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    public void ToBinary_ToAStream_CopiesAnUnchangedProjectAndRebuildsAnEditedOne()
    {
        byte[] stored = VbaProjectWriterTests.StoredProject.Build();
        var project = VbaProject.FromBinary(stored);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));

        using var verbatim = new MemoryStream();
        VbaWriteDecision.Write(project, verbatim, scope);
        CollectionAssert.AreEqual(stored, verbatim.ToArray());

        project.Description = "Changed";
        using var rebuilt = new MemoryStream();
        VbaWriteDecision.Write(project, rebuilt, scope);
        using var file = OpenedFile.Open(rebuilt.ToArray());
        CollectionAssert.AreEqual(s_stub, file.Read("VBA/_VBA_PROJECT"));
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    public void ANewProject_IsNeverCopied()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1");
        var unedited = new VbaProject();

        Assert.IsFalse(VbaWriteDecision.CopiesVerbatim(project));
        Assert.IsFalse(VbaWriteDecision.CopiesVerbatim(unedited), "A project that was not loaded has no stored bytes to copy.");
        Assert.IsFalse(unedited.IsEdited);
        using var file = OpenedFile.Open(unedited.ToBinary());
        CollectionAssert.AreEqual(s_stub, file.Read("VBA/_VBA_PROJECT"));
        Assert.ThrowsExactly<ArgumentNullException>(() => VbaWriteDecision.CopiesVerbatim(null!));
    }

    // ---- Any edit switches to source-only (FR-VBA-086) ----

    public static IEnumerable<object[]> Edits =>
    [
        Case("SourceCode", static p => p.Modules.Single(static m => m.Name == "Module1").SourceCode += "' edited\r\n"),
        Case("AddStandardModule", static p => p.Modules.AddStandardModule("Added")),
        Case("AddClassModule", static p => p.Modules.AddClassModule("AddedClass")),
        Case("RemoveModule", static p => Assert.IsTrue(p.Modules.Remove("Class1"))),
        Case("AddReference", static p => p.References.AddRegistered("stdole2", RegisteredLibId)),
        Case("RemoveReference", static p => Assert.IsTrue(p.References.Remove(p.References[0]))),
        Case("ReferenceName", static p => p.References[0].Name = "Renamed"),
        Case("ProjectName", static p => p.Name = "Renamed"),
        Case("Description", static p => p.Description = "Another description"),
        Case("HelpFile1", static p => p.HelpFile1 = "C:\\Help\\one.chm"),
        Case("HelpFile2", static p => p.HelpFile2 = "C:\\Help\\two.chm"),
        Case("HelpContextId", static p => p.HelpContextId = 77),
    ];

    private static object[] Case(string name, Action<VbaProject> edit)
    {
        return [name, edit];
    }

    [TestMethod]
    [DynamicData(nameof(Edits))]
    [Requirement("FR-VBA-086")]
    [Requirement("IR-VBA-004")]
    public void AnyEdit_SwitchesTheProjectToASourceOnlyRebuild_ThatDropsTheCachesAndTheSignature(string name, Action<VbaProject> edit)
    {
        byte[] stored = VbaProjectWriterTests.StoredProject.Build();
        var project = VbaProject.FromBinary(stored);
        edit(project);
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        byte[] written = project.ToBinary(scope);

        Assert.IsTrue(project.IsEdited, name);
        Assert.IsFalse(VbaWriteDecision.CopiesVerbatim(project), name);
        CollectionAssert.AreNotEqual(stored, written, name);
        using var file = OpenedFile.Open(written);
        CollectionAssert.AreEqual(s_stub, file.Read("VBA/_VBA_PROJECT"), name);
        Assert.IsNull(file.Root.GetStream(SignatureName), name + ": the signature no longer matches.");
        Assert.IsNull(file.Vba.GetStream("__SRP_0"), name + ": the host's cache is not written.");
        Assert.IsFalse(
            file.Read("VBA/ThisPresentation").AsSpan().StartsWith(s_cache),
            name + ": a module stream starts at its source, without a PerformanceCache.");
        CollectionAssert.AreEqual(s_ps3308, sink.Codes.ToArray(), name);

        // The edit is in the written project.
        var reread = VbaProject.FromBinary(written);
        AssertEditWritten(name, reread);
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    public void AnEditToAProjectOpenedFromAPresentation_ReadsTheStoredProjectFirstAndRebuildsIt()
    {
        byte[] stored = VbaProjectWriterTests.StoredProject.Build();
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var reader = new VbaProjectReader(new MemorySource(stored), scope);
        VbaProject project = reader.GetProject()!;

        project.Modules.AddStandardModule("Added");
        byte[] written = project.ToBinary(scope);

        Assert.IsNotNull(project.Loaded);
        var reread = VbaProject.FromBinary(written);
        CollectionAssert.AreEqual(
            s_addedModules,
            reread.Modules.Select(static m => m.Name).ToArray());
        Assert.AreEqual("Stored", reread.Name, "What was stored and not edited is kept.");
        Assert.AreEqual("A project", reread.Description);
        using var file = OpenedFile.Open(written);
        CollectionAssert.AreEqual(VbaProjectWriterTests.StoredProject.Lock, file.Read("PROJECTlk"));
        CollectionAssert.AreEqual(s_ps3308, sink.Codes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    public void ARebuiltProject_IsStableWhenReadAndWrittenAgain()
    {
        var project = VbaProject.FromBinary(VbaProjectWriterTests.StoredProject.Build());
        project.Description = "Edited";
        byte[] rebuilt = project.ToBinary();

        var reread = VbaProject.FromBinary(rebuilt);

        CollectionAssert.AreEqual(rebuilt, reread.ToBinary(), "The rebuilt bytes are what a later load copies verbatim.");
        Assert.IsFalse(reread.IsEdited);
    }

    [TestMethod]
    [Requirement("FR-VBA-086")]
    public void AnEditThatIsUndone_StaysEdited()
    {
        byte[] stored = VbaProjectWriterTests.StoredProject.Build();
        var project = VbaProject.FromBinary(stored);
        string before = project.Description!;

        project.Description = "Temporary";
        project.Description = before;

        Assert.IsTrue(project.IsEdited, "The model is not compared with the stored project; any mutation switches to source-only.");
        CollectionAssert.AreNotEqual(stored, project.ToBinary());
    }

    // ---- Helpers ----

    private static void AssertEditWritten(string name, VbaProject reread)
    {
        switch (name)
        {
            case "SourceCode":
                Assert.EndsWith("' edited\r\n", reread.Modules.Single(static m => m.Name == "Module1").SourceCode, StringComparison.Ordinal);
                break;
            case "AddStandardModule":
                Assert.IsNotNull(reread.Modules.Find("Added"));
                break;
            case "AddClassModule":
                Assert.IsNotNull(reread.Modules.Find("AddedClass"));
                break;
            case "RemoveModule":
                Assert.IsNull(reread.Modules.Find("Class1"));
                break;
            case "AddReference":
                Assert.IsTrue(reread.References.Any(static r => r.Name == "stdole2"));
                break;
            case "RemoveReference":
                Assert.HasCount(1, reread.References);
                break;
            case "ReferenceName":
                Assert.AreEqual("Renamed", reread.References[0].Name);
                break;
            case "ProjectName":
                Assert.AreEqual("Renamed", reread.Name);
                break;
            case "Description":
                Assert.AreEqual("Another description", reread.Description);
                break;
            case "HelpFile1":
                Assert.AreEqual("C:\\Help\\one.chm", reread.HelpFile1);
                break;
            case "HelpFile2":
                Assert.AreEqual("C:\\Help\\two.chm", reread.HelpFile2);
                break;
            case "HelpContextId":
                Assert.AreEqual(77, reread.HelpContextId);
                break;
            default:
                Assert.Fail("Unknown edit " + name);
                break;
        }
    }

    private static byte[] Concat(byte[] first, byte[] second)
    {
        return [.. first, .. second];
    }

    // A project whose dir stream holds one record that claims more bytes than the stream has (PS3303 when it is read).
    private static byte[] BuildWithDamagedDir()
    {
        using var file = CompoundFile.Create();
        CfbStorage vba = file.Root.AddStorage("VBA");
        byte[] record = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(record, 0x0001);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(2), 100);
        vba.AddStream("dir").SetContent(VbaCompressor.Compress(record));
        vba.AddStream("Module1").SetContent(new byte[] { 1, 2, 3 });
        using var output = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }

    private sealed class OpenedFile : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly MemoryStream _stream;
        private readonly CompoundFile _file;

        private OpenedFile(byte[] bytes)
        {
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            _stream = new MemoryStream(bytes, writable: false);
            _file = CompoundFile.Open(_stream, _scope);
        }

        internal CfbStorage Root => _file.Root;

        internal CfbStorage Vba => _file.Root.GetStorage("VBA")!;

        internal static OpenedFile Open(byte[] bytes)
        {
            return new OpenedFile(bytes);
        }

        internal byte[] Read(string path)
        {
            string[] parts = path.Split('/');
            CfbStorage storage = Root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                storage = storage.GetStorage(parts[i]) ?? throw new AssertFailedException("No storage " + parts[i]);
            }

            CfbStreamEntry stream = storage.GetStream(parts[^1]) ?? throw new AssertFailedException("No stream " + path);
            using Stream content = stream.OpenRead();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            return copy.ToArray();
        }

        public void Dispose()
        {
            _file.Dispose();
            _stream.Dispose();
            _scope.Dispose();
        }
    }
}
