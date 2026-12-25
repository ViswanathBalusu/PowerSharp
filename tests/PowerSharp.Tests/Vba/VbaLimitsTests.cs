// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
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
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Tests.Vba;

/// <summary>
/// One breach for each bound of <see cref="VbaLimits"/> at the place that enforces it, the check of a stated size before memory is taken for it, and
/// cancellation inside a project (T33.10.01; FR-VBA-180, FR-VBA-181, FR-VBA-185).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-180")]
public sealed class VbaLimitsTests
{
    private const long MiB = 1024 * 1024;

    // The densest chunk of the format: a header, one flag byte, one literal and one copy token for the other 4,095 bytes.
    private static readonly byte[] s_densestChunk = [0x03, 0xB0, 0x02, (byte)'A', 0xFC, 0x0F];

    [TestMethod]
    public void TheBounds_AreThoseOfTheSpecification()
    {
        (string Name, long Expected, long Actual)[] bounds =
        [
            (nameof(VbaLimits.MaxProjectBytes), 256 * MiB, VbaLimits.MaxProjectBytes),
            (nameof(VbaLimits.MaxDecompressedStreamBytes), 128 * MiB, VbaLimits.MaxDecompressedStreamBytes),
            (nameof(VbaLimits.MaxExpansionRatio), 2000, VbaLimits.MaxExpansionRatio),
            (nameof(VbaLimits.MaxModules), 10_000, VbaLimits.MaxModules),
            (nameof(VbaLimits.MaxReferences), 10_000, VbaLimits.MaxReferences),
            (nameof(VbaLimits.MaxModuleSourceBytes), 32 * MiB, VbaLimits.MaxModuleSourceBytes),
            (nameof(VbaLimits.MaxDesignerStorageBytes), 64 * MiB, VbaLimits.MaxDesignerStorageBytes),
            (nameof(VbaLimits.MaxDirRecords), 1_000_000, VbaLimits.MaxDirRecords),
            (nameof(VbaLimits.DirRecordsPerCancellationCheck), 100_000, VbaLimits.DirRecordsPerCancellationCheck),
        ];
        foreach ((string name, long expected, long actual) in bounds)
        {
            Assert.AreEqual(expected, actual, name);
        }
    }

    // ---- Project bytes ----

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void AProjectAboveItsSize_IsRefusedBeforeItIsOpened()
    {
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new VbaProjectReader(new StatedLength(VbaLimits.MaxProjectBytes + 1), scope);

            AssertLimit(() => reader.GetProject(), VbaLimits.ProjectBytesName, VbaLimits.MaxProjectBytes, VbaLimits.MaxProjectBytes + 1);

            Assert.AreEqual(0, reader.ParseCount);
            sink.Only("PS0511");
        }
    }

    [TestMethod]
    public void FromBinary_AProjectAboveItsSize_IsRefused()
    {
        // The array is never touched, so the system gives no memory for it.
        byte[] data = GC.AllocateUninitializedArray<byte>((int)VbaLimits.MaxProjectBytes + 1);

        AssertLimit(() => VbaProject.FromBinary(data), VbaLimits.ProjectBytesName, VbaLimits.MaxProjectBytes, VbaLimits.MaxProjectBytes + 1);
    }

    // ---- Decompression ----

    [TestMethod]
    public void ABombOfTheDensestChunks_StopsAtTheSizeOfAStream()
    {
        // 196 KB that would become 128 MiB and one chunk.
        byte[] bomb = Bomb((int)(VbaLimits.MaxDecompressedStreamBytes / 4096) + 1);

        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        using (var file = CompoundFile.Create())
        {
            CfbStreamEntry dir = file.Root.AddStream("dir");
            dir.SetContent(bomb);

            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => DirStreamReader.Open(dir, scope));

            Assert.Contains("exceeds the limit of 134217728 bytes", exception.Message, StringComparison.Ordinal);
            sink.Only("PS3301");
        }
    }

    [TestMethod]
    public void TheExpansionRatio_IsEnforcedChunkByChunk()
    {
        // The format cannot reach 2000:1: its densest chunk gives 4,096 bytes for 6. A bomb of them is therefore refused by a bound below that and stops
        // at the first chunk that shows it, and the default accepts every container that the format can express.
        byte[] bomb = Bomb(1000);

        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => VbaDecompressor.Decompress(bomb, maxExpansionRatio: 580));
        using VbaDecompressedBuffer accepted = VbaDecompressor.Decompress(bomb);

        Assert.Contains("ratio exceeds the limit of 580:1 (input offset 1)", exception.Message.Replace("expansion ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.AreEqual(4096 * 1000, accepted.Length);
        Assert.IsLessThan(VbaLimits.MaxExpansionRatio, accepted.Length / bomb.Length);
    }

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void ADirStreamThatIsTooLongToBeOne_IsRefusedBeforeItIsRead()
    {
        long most = VbaDecompressor.MaxCompressedBytes(VbaLimits.MaxDecompressedStreamBytes);
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        using (var file = CompoundFile.Create())
        {
            CfbStreamEntry dir = file.Root.AddStream("dir");
            dir.SetContent(new StatedLength(most + 1));

            AssertLimit(() => DirStreamReader.Open(dir, scope), VbaLimits.DecompressedStreamBytesName, most, most + 1);

            sink.Only("PS0511");
        }
    }

    // ---- Records, modules and references ----

    [TestMethod]
    public void MoreModulesThanTheBound_AreRefused()
    {
        byte[] module = [.. Rec(0x0019, "M"u8), .. Rec(0x002B, [])];
        byte[] project = Project(Dir([], [.. Enumerable.Repeat(module, VbaLimits.MaxModules + 1)]));

        AssertLimit(() => VbaProject.FromBinary(project), VbaLimits.ModulesName, VbaLimits.MaxModules, VbaLimits.MaxModules + 1);
    }

    [TestMethod]
    public void MoreReferencesThanTheBound_AreRefused()
    {
        byte[] reference = Rec(0x000D, [.. U32(0), .. new byte[6]]);
        byte[] project = Project(Dir([.. Enumerable.Repeat(reference, VbaLimits.MaxReferences + 1).SelectMany(static r => r)]));

        AssertLimit(() => VbaProject.FromBinary(project), VbaLimits.ReferencesName, VbaLimits.MaxReferences, VbaLimits.MaxReferences + 1);
    }

    [TestMethod]
    public void MoreDirRecordsThanTheBound_AreRefused()
    {
        byte[] unknown = Rec(0x7777, []);
        byte[] records = new byte[unknown.Length * (VbaLimits.MaxDirRecords + 1)];
        for (int i = 0; i < records.Length; i += unknown.Length)
        {
            unknown.CopyTo(records, i);
        }

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => VbaProject.FromBinary(Project(records)));

        Assert.AreEqual("PS3303", exception.Code.ToString());
        Assert.Contains("more than 1000000 records", exception.Message, StringComparison.Ordinal);
    }

    // ---- Sources, designers and other streams ----

    [TestMethod]
    public void ASourceAboveItsSize_IsRefused()
    {
        byte[] bomb = Bomb((int)(VbaLimits.MaxModuleSourceBytes / 4096) + 1);
        byte[] project = Project(Dir([], Module("M", "M")), vba => vba.AddStream("M").SetContent(bomb));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => VbaProject.FromBinary(project));

        Assert.AreEqual("PS3301", exception.Code.ToString());
        Assert.Contains("exceeds the limit of 33554432 bytes", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void StreamsAboveTheirSize_AreRefusedBeforeTheyAreRead()
    {
        long source = VbaDecompressor.MaxCompressedBytes(VbaLimits.MaxModuleSourceBytes);
        (OperationScope scope, _) = NewScope();
        using (scope)
        using (var file = CompoundFile.Create())
        {
            AssertLimit(
                () => ModuleReader.ReadSource(Stated(file, "Module", source + 1), 0, Encoding.ASCII, scope, "VBA/Module"),
                VbaLimits.ModuleSourceBytesName,
                source,
                source + 1);
            AssertLimit(
                () => ProjectStreamReader.Read(Stated(file, "PROJECT", VbaLimits.MaxProjectTextStreamBytes + 1), Encoding.ASCII, scope),
                VbaLimits.ProjectStreamBytesName,
                VbaLimits.MaxProjectTextStreamBytes,
                VbaLimits.MaxProjectTextStreamBytes + 1);
            AssertLimit(
                () => ProjectWmReader.Read(Stated(file, "PROJECTwm", VbaLimits.MaxProjectTextStreamBytes + 1), Encoding.ASCII, scope),
                VbaLimits.ProjectWmStreamBytesName,
                VbaLimits.MaxProjectTextStreamBytes,
                VbaLimits.MaxProjectTextStreamBytes + 1);

            CfbStorage form = file.Root.AddStorage("UserForm1");
            form.AddStream("o").SetContent(new StatedLength(VbaLimits.MaxDesignerStorageBytes + 1));
            AssertLimit(
                () => DesignerStoragePreserver.Preserve(form, scope, "UserForm1"),
                VbaLimits.DesignerStorageBytesName,
                VbaLimits.MaxDesignerStorageBytes,
                VbaLimits.MaxDesignerStorageBytes + 1);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void APreservedStreamAboveItsSize_IsRefused()
    {
        byte[] project = Project(Dir([]), fillRoot: static root => root.AddStream("HostData").SetContent(new byte[VbaLimits.MaxDesignerStorageBytes + 1]));

        AssertLimit(
            () => VbaProject.FromBinary(project), VbaLimits.PreservedStreamBytesName, VbaLimits.MaxDesignerStorageBytes, VbaLimits.MaxDesignerStorageBytes + 1);
    }

    // ---- The sum of a project ----

    [TestMethod]
    public void ModulesThatNameOneStream_CountEachTime()
    {
        byte[] project = Project(
            Dir([], Module("A", "Shared"), Module("B", "Shared"), Module("C", "Shared")),
            static vba => vba.AddStream("Shared").SetContent(VbaCompressor.Compress(new byte[400])));

        Assert.HasCount(3, Read(project, maxBytes: 1200));
        AssertLimit(() => Read(project, maxBytes: 1199), VbaLimits.ProjectContentBytesName, 1199, 1200);
    }

    [TestMethod]
    public void ModulesThatNameOneDesigner_CountEachTime()
    {
        byte[] project = Project(
            Dir([], Module("A", "Form"), Module("B", "Form")),
            static vba => vba.AddStream("Form").SetContent(VbaCompressor.Compress([])),
            static root => root.AddStorage("Form").AddStream("f").SetContent(new byte[300]));

        // Only a base class of the PROJECT stream is a form.
        const string Forms = "BaseClass=A\r\nBaseClass=B\r\n";
        Assert.HasCount(2, Read(project, maxBytes: 600, Forms));
        AssertLimit(() => Read(project, maxBytes: 599, Forms), VbaLimits.ProjectContentBytesName, 599, 600);
    }

    [TestMethod]
    public void TheHashOfASignature_StopsAtTheSumOfAProject()
    {
        const int Uses = 9;
        byte[] bomb = Bomb((int)(VbaLimits.MaxModuleSourceBytes / 4096));
        byte[] project = Project(
            Dir([], [.. Enumerable.Range(0, Uses).Select(static i => Module("M" + i, "Shared"))]), vba => vba.AddStream("Shared").SetContent(bomb));
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new VbaProjectReader(new Bytes(project), scope);
            VbaProjectStorage storage = reader.GetProject()!.Storage!;

            AssertLimit(
                () => VbaContentHasher.Compute(storage, VbaSignatureScheme.Legacy, HashAlgorithmName.SHA256, scope),
                VbaLimits.ProjectContentBytesName,
                VbaLimits.MaxProjectContentBytes,
                Uses * VbaLimits.MaxModuleSourceBytes);
        }
    }

    // ---- Stated sizes and cancellation ----

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void AStatedSizeThatTheStreamDoesNotHold_TakesNoMemory()
    {
        byte[] records = [.. Rec(0x0003, [0xE4, 0x04]), 0x04, 0x00, 0xFF, 0xFF, 0xFF, 0x7F];
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var dir = new DirStreamReader(records, scope);
            long before = GC.GetAllocatedBytesForCurrentThread();

            Assert.ThrowsExactly<CorruptDocumentException>(() => dir.ReadProjectInformation());

            Assert.IsLessThan(MiB, GC.GetAllocatedBytesForCurrentThread() - before);
            sink.Only("PS3303");
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-185")]
    public void Cancellation_IsSeenAtTheNextModule()
    {
        using var source = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: source.Token);
        byte[] text = VbaCompressor.Compress("Sub A()\r\nEnd Sub\r\n"u8);
        var opened = new List<string>();
        using var file = CompoundFile.Create();
        CfbStorage vba = file.Root.AddStorage("VBA");
        byte[] dirBytes = Dir([], Module("A", "A"), Module("B", "B"), Module("C", "C"));
        vba.AddStream("dir").SetContent(VbaCompressor.Compress(dirBytes));
        foreach (string name in new[] { "A", "B", "C" })
        {
            vba.AddStream(name).SetContent(new Watched(text, () =>
            {
                opened.Add(name);
                if (name == "B")
                {
                    source.Cancel();
                }
            }));
        }

        using var empty = new MemoryStream();
        VbaProjectStorage storage = VbaProjectReader.Map(file, empty)!;
        using var dir = DirStreamReader.Open(storage.DirStream, scope);
        dir.ReadProjectInformation();

        Assert.ThrowsExactly<OperationCanceledException>(() => ModuleReader.Read(dir, storage, ProjectModuleDeclarations.Empty, scope));

        Assert.AreEqual("A,B", string.Join(',', opened));
    }

    [TestMethod]
    [Requirement("FR-VBA-185")]
    public void Cancellation_IsSeenWithinOneHundredThousandRecords()
    {
        using var source = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: source.Token);
        byte[] record = Rec(0x7777, []);
        using var dir = new DirStreamReader(Enumerable.Repeat(record, 100_002).SelectMany(static r => r).ToArray(), scope);
        dir.ReadRecord();
        source.Cancel();

        int read = 0;
        Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            for (; read < 100_001; read++)
            {
                dir.ReadRecord();
            }
        });

        Assert.IsLessThanOrEqualTo(100_000, read);
    }

    // ---- Support ----

    private static void AssertLimit(Action read, string name, long configured, long observed)
    {
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(read);
        Assert.AreEqual(name, exception.LimitId.Name);
        Assert.AreEqual(configured, exception.ConfiguredValue);
        Assert.AreEqual(observed, exception.ObservedValue);
    }

    private static (OperationScope Scope, RecordingDiagnosticsSink Sink) NewScope()
    {
        var sink = new RecordingDiagnosticsSink();
        return (new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)), sink);
    }

    private static CfbStreamEntry Stated(CompoundFile file, string name, long length)
    {
        CfbStreamEntry stream = file.Root.AddStream(name);
        stream.SetContent(new StatedLength(length));
        return stream;
    }

    private static IReadOnlyList<ModuleReadResult> Read(byte[] project, long maxBytes, string declarations = "")
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new VbaProjectReader(new Bytes(project), scope);
            VbaProjectStorage storage = reader.GetProject()!.Storage!;
            using var dir = DirStreamReader.Open(storage.DirStream, scope);
            dir.ReadProjectInformation();
            return ModuleReader.ReadWithSection(dir, storage, ProjectModuleDeclarations.Parse(Encoding.ASCII.GetBytes(declarations), Encoding.ASCII), scope, out _, new VbaContentBudget(scope, maxBytes));
        }
    }

    private static byte[] Bomb(int chunks)
    {
        byte[] bomb = new byte[1 + (chunks * s_densestChunk.Length)];
        bomb[0] = 0x01;
        for (int i = 1; i < bomb.Length; i += s_densestChunk.Length)
        {
            s_densestChunk.CopyTo(bomb, i);
        }

        return bomb;
    }

    private static byte[] Project(byte[] dir, Action<CfbStorage>? fillVba = null, Action<CfbStorage>? fillRoot = null)
    {
        using var file = CompoundFile.Create();
        CfbStorage vba = file.Root.AddStorage("VBA");
        vba.AddStream("dir").SetContent(VbaCompressor.Compress(dir));
        fillVba?.Invoke(vba);
        fillRoot?.Invoke(file.Root);
        using var output = new MemoryStream();
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            file.Save(output, new CfbWriteOptions(), scope);
        }

        return output.ToArray();
    }

    private static byte[] Dir(byte[] references, params byte[][] modules)
    {
        return
        [
            .. Rec(0x0001, U32(3)), .. Rec(0x0003, [0xE4, 0x04]), .. Rec(0x0004, "P"u8), .. references,
            .. Rec(0x000F, [0, 0]), .. Rec(0x0013, [0xFF, 0xFF]), .. modules.SelectMany(static m => m), .. Rec(0x0010, []),
        ];
    }

    private static byte[] Module(string name, string stream)
    {
        return
        [
            .. Rec(0x0019, Encoding.ASCII.GetBytes(name)), .. Rec(0x001A, Encoding.ASCII.GetBytes(stream)), .. Rec(0x0031, U32(0)),
            .. Rec(0x0022, []), .. Rec(0x002B, []),
        ];
    }

    private static byte[] Rec(ushort id, ReadOnlySpan<byte> data)
    {
        byte[] record = new byte[6 + data.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(record, id);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(2), data.Length);
        data.CopyTo(record.AsSpan(6));
        return record;
    }

    private static byte[] U32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    // A source that only says how long it is: whoever reads it did not check the length first.
    private sealed class StatedLength(long length) : IBlobSource
    {
        public long Length => length;

        public Stream OpenRead()
        {
            throw new AssertFailedException("The content was opened although its length is above the bound.");
        }
    }

    private sealed class Bytes(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }

    private sealed class Watched(byte[] bytes, Action onOpen) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            onOpen();
            return new MemoryStream(bytes, writable: false);
        }
    }
}
