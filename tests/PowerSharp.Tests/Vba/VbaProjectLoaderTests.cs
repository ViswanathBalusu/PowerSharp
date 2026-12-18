// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Vba.Writer;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;

namespace PowerSharp.Tests.Vba;

/// <summary>
/// Tests of the lazy read of a project: a project that <see cref="VbaProjectReader"/> opened has its compound file mapped only, and the
/// first access to its modules, references or properties reads the <c>dir</c> stream and the modules through
/// <see cref="VbaProjectLoader"/> and reports damage then (T33.04.05; FR-VBA-001, FR-VBA-003, FR-VBA-004, NFR-VBA-003).
/// </summary>
[TestClass]
public sealed class VbaProjectLoaderTests
{
    private static readonly string[] s_ps3303 = ["PS3303"];
    private static readonly VbaModuleKind[] s_storedKinds = [VbaModuleKind.Document, VbaModuleKind.Standard, VbaModuleKind.Class, VbaModuleKind.Designer];

    public static IEnumerable<object[]> FirstAccesses =>
    [
        Access("Name", static p => p.Name),
        Access("Modules", static p => p.Modules),
        Access("References", static p => p.References),
        Access("CodePage", static p => p.CodePage),
        Access("Version", static p => p.Version),
        Access("Description", static p => p.Description),
        Access("HelpFile1", static p => p.HelpFile1),
        Access("HelpFile2", static p => p.HelpFile2),
        Access("HelpContextId", static p => p.HelpContextId),
        Access("Constants", static p => p.Constants),
        Access("IsLocked", static p => p.IsLocked),
        Access("IsVisible", static p => p.IsVisible),
    ];

    public static IEnumerable<object[]> FirstAccessesThatSet =>
    [
        Access("Name", static p => p.Name = "Renamed"),
        Access("Description", static p => p.Description = "Edited"),
        Access("HelpFile1", static p => p.HelpFile1 = "C:\\one.chm"),
        Access("HelpFile2", static p => p.HelpFile2 = "C:\\two.chm"),
        Access("HelpContextId", static p => p.HelpContextId = 9),
        Access("AddStandardModule", static p => p.Modules.AddStandardModule("Added")),
    ];

    // ---- Opening maps only (FR-VBA-004, NFR-VBA-003) ----

    [TestMethod]
    [Requirement("FR-VBA-004")]
    [Requirement("NFR-VBA-003")]
    public void OpeningAProject_MapsTheCompoundFileAndReadsNeitherTheDirStreamNorTheModules()
    {
        var sink = new RecordingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var reader = new VbaProjectReader(new MemorySource(VbaProjectWriterTests.StoredProject.Build()), scope);

        VbaProject? project = reader.GetProject();

        Assert.IsNotNull(project);
        Assert.IsNotNull(project.Storage);
        Assert.IsNull(project.Loaded, "Nothing of the dir stream or the modules was read.");
        Assert.IsFalse(project.IsEdited);
        Assert.IsEmpty(sink.Codes);
    }

    [TestMethod]
    [DynamicData(nameof(FirstAccesses))]
    [Requirement("FR-VBA-004")]
    public void TheFirstAccessToAnyPartOfTheModel_ReadsTheStoredProject(string name, Action<VbaProject> access)
    {
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new MemorySource(VbaProjectWriterTests.StoredProject.Build()), scope);
        VbaProject project = reader.GetProject()!;
        Assert.IsNull(project.Loaded, name);

        access(project);

        Assert.IsNotNull(project.Loaded, name);
        Assert.IsFalse(project.IsEdited, name + ": reading is no edit.");
        Assert.AreEqual("Stored", project.Name, name);
        Assert.HasCount(4, project.Modules, name);
        Assert.HasCount(2, project.References, name);
        Assert.AreEqual(1252, project.CodePage, name);
        Assert.AreEqual("A project", project.Description, name);
        Assert.IsTrue(project.IsLocked, name);
        Assert.AreEqual(VbaProjectWriterTests.StoredProject.Module1Text, project.Modules.Single(static m => m.Name == "Module1").SourceCode, name);
        CollectionAssert.AreEqual(
            s_storedKinds,
            project.Modules.Select(static m => m.Kind).ToArray(),
            name);
    }

    [TestMethod]
    [DynamicData(nameof(FirstAccessesThatSet))]
    [Requirement("FR-VBA-004")]
    public void AnEditThatIsTheFirstAccess_ReadsTheStoredProjectFirstSoThatItIsNotOverwritten(string name, Action<VbaProject> edit)
    {
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new MemorySource(VbaProjectWriterTests.StoredProject.Build()), scope);
        VbaProject project = reader.GetProject()!;

        edit(project);

        Assert.IsNotNull(project.Loaded, name);
        Assert.IsTrue(project.IsEdited, name);
        Assert.HasCount(name == "AddStandardModule" ? 5 : 4, project.Modules, name);
        Assert.HasCount(2, project.References, name);
        Assert.AreEqual(name == "Name" ? "Renamed" : "Stored", project.Name, name);
        Assert.AreEqual(name == "Description" ? "Edited" : "A project", project.Description, name);
    }

    [TestMethod]
    [Requirement("FR-VBA-004")]
    public void ASetterThatRejectsItsValue_ReadsNothing()
    {
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new MemorySource(VbaProjectWriterTests.StoredProject.Build()), scope);
        VbaProject project = reader.GetProject()!;

        Assert.ThrowsExactly<ArgumentException>(() => project.Name = "not a valid name");

        Assert.IsNull(project.Loaded);
    }

    [TestMethod]
    [Requirement("FR-VBA-004")]
    public void TheStoredProjectIsReadOnce_AndLaterAccessesReturnTheSameModel()
    {
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new MemorySource(VbaProjectWriterTests.StoredProject.Build()), scope);
        VbaProject project = reader.GetProject()!;

        VbaModuleCollection first = project.Modules;
        VbaModule module = first[1];
        VbaLoadedProject? loaded = project.Loaded;

        Assert.AreSame(first, project.Modules);
        Assert.AreSame(module, project.Modules[1]);
        Assert.AreSame(loaded, project.Loaded);
        Assert.HasCount(4, project.Modules, "A second access does not add the modules again.");
        Assert.HasCount(2, project.References);
    }

    [TestMethod]
    [Requirement("FR-VBA-004")]
    public void TheFirstAccessFromSeveralThreads_ReadsTheProjectOnce()
    {
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new MemorySource(VbaProjectWriterTests.StoredProject.Build()), scope);
        VbaProject project = reader.GetProject()!;

        var counts = new (int Modules, int References)[8];
        Parallel.For(0, counts.Length, i => counts[i] = (project.Modules.Count, project.References.Count));

        Assert.IsTrue(counts.All(static c => c == (4, 2)), string.Join(", ", counts));
    }

    // ---- A project that cannot be read ----

    [TestMethod]
    [Requirement("FR-VBA-003")]
    public void APresentationWithoutAProject_HasNoProjectToRead()
    {
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(null, scope);

        Assert.IsNull(reader.GetProject());
        Assert.AreEqual(0, reader.ParseCount);
    }

    [TestMethod]
    [Requirement("FR-VBA-001")]
    [Requirement("FR-VBA-004")]
    public void ADamagedDirStream_IsFoundOnAccess_ReportedAsADiagnostic_AndLeavesTheProjectUnread()
    {
        var sink = new RecordingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var reader = new VbaProjectReader(new MemorySource(BuildWithOverrunningDirRecord()), scope);

        VbaProject? project = reader.GetProject();

        Assert.IsNotNull(project, "Opening finds the dir stream by name and does not read it.");
        Assert.IsEmpty(sink.Codes, "No damage is reported before the project is accessed.");

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => { _ = project.Modules; });

        Assert.AreEqual("PS3303", exception.Code.ToString());
        CollectionAssert.AreEqual(s_ps3303, sink.Codes.ToArray());
        Assert.IsNull(project.Loaded, "A failed read leaves the project as it was.");
        Assert.IsFalse(project.IsEdited);

        // The failure is not remembered: the next access reads again and fails the same way.
        Assert.ThrowsExactly<CorruptDocumentException>(() => { _ = project.Name; });
        Assert.ThrowsExactly<CorruptDocumentException>(() => project.Description = "x");
        Assert.IsFalse(project.IsEdited, "An edit that could not read the project is not made.");
    }

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void ADamagedModuleStream_IsFoundOnAccess_AndLeavesTheModelUntouched()
    {
        var sink = new RecordingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var reader = new VbaProjectReader(new MemorySource(BuildWithCorruptModuleStream()), scope);
        VbaProject project = reader.GetProject()!;

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => { _ = project.Modules; });

        Assert.AreEqual("PS3301", exception.Code.ToString());
        Assert.Contains("PS3301", sink.Codes.ToArray());
        Assert.IsNull(project.Loaded);

        // Nothing was added before the module failed: a second failure sees an empty model, not a doubled one.
        Assert.ThrowsExactly<CorruptDocumentException>(() => { _ = project.References; });
    }

    [TestMethod]
    [Requirement("FR-VBA-001")]
    public void ACancelledScope_StopsTheFirstAccess_AndTheProjectCanBeReadWithAnotherToken()
    {
        using var cancelled = new CancellationTokenSource();
        using var scope = new OperationScope(
            ResourceLimits.Server,
            new DiagnosticsReporter(DiagnosticsSinks.Null),
            cancellation: cancelled.Token);
        using var reader = new VbaProjectReader(new MemorySource(VbaProjectWriterTests.StoredProject.Build()), scope);
        VbaProject project = reader.GetProject()!;
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => { _ = project.Modules; });
        Assert.IsNull(project.Loaded);
    }

    // ---- Eager reading is unchanged (FR-VBA-088) ----

    [TestMethod]
    [Requirement("FR-VBA-088")]
    public void FromBinary_ReadsTheWholeProjectAtOnce()
    {
        var project = VbaProject.FromBinary(VbaProjectWriterTests.StoredProject.Build());

        Assert.IsNotNull(project.Loaded);
        Assert.HasCount(4, project.Modules);
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    [Requirement("FR-VBA-088")]
    public void FromBinary_OfABadProject_StillFailsAtOnce()
    {
        Assert.ThrowsExactly<CorruptDocumentException>(() => VbaProject.FromBinary(BuildWithOverrunningDirRecord()));
    }

    // ---- Helpers ----

    private static object[] Access(string name, Func<VbaProject, object?> access)
    {
        return [name, (Action<VbaProject>)(project => access(project))];
    }

    private static OperationScope NewScope(RecordingDiagnosticsSink? sink = null)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
    }

    // A dir stream whose first record claims 100 bytes and has 2: [MS-OVBA] 2.3.4.2 records are id, size, data.
    private static byte[] BuildWithOverrunningDirRecord()
    {
        byte[] record = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(record, 0x0001);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(2), 100);
        return Save(VbaCompressor.Compress(record), [1, 2, 3]);
    }

    // A valid dir stream with one module whose stream is not a compressed container (it does not start with 0x01).
    private static byte[] BuildWithCorruptModuleStream()
    {
        byte[] name = "Module1"u8.ToArray();
        using var dir = new MemoryStream();
        WriteRecord(dir, 0x0001, [3, 0, 0, 0]);
        WriteRecord(dir, 0x0003, [0xE4, 0x04]);
        WriteRecord(dir, 0x0004, "VBAProject"u8.ToArray());
        WriteRecord(dir, 0x000F, [1, 0]);
        WriteRecord(dir, 0x0013, [0xFF, 0xFF]);
        WriteRecord(dir, 0x0019, name);
        WriteRecord(dir, 0x001A, name);
        WriteRecord(dir, 0x0031, [0, 0, 0, 0]);
        WriteRecord(dir, 0x0021, []);
        WriteRecord(dir, 0x002B, []);
        WriteRecord(dir, 0x0010, []);
        return Save(VbaCompressor.Compress(dir.ToArray()), [0x07, 0x07, 0x07, 0x07]);
    }

    private static void WriteRecord(Stream output, ushort id, byte[] data)
    {
        byte[] header = new byte[6];
        BinaryPrimitives.WriteUInt16LittleEndian(header, id);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(2), (uint)data.Length);
        output.Write(header);
        output.Write(data);
    }

    private static byte[] Save(byte[] dir, byte[] module)
    {
        using var file = CompoundFile.Create();
        CfbStorage vba = file.Root.AddStorage("VBA");
        vba.AddStream("dir").SetContent(dir);
        vba.AddStream("Module1").SetContent(module);
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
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
}
