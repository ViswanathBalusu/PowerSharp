// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>
/// Tests of <see cref="VbaProjectLocator"/> and <see cref="VbaProjectReader"/> (T33.01.01, FR-VBA-001 to FR-VBA-005, NFR-VBA-003).
/// The compound files are built here byte by byte through the writer of the packaging assembly; the package is a fake of
/// <see cref="IVbaPackageView"/>.
/// </summary>
[TestClass]
public sealed class VbaProjectLocatorTests
{
    private static readonly string[] s_expectedPreservedPaths = ["PROJECTlk", "UserForm1", "\u0005DigitalSignatureEx", "VBA/HostStore"];

    private static readonly byte[] s_hostBytes = [0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x01, 0x02];

    // ---- Locating the part of an OOXML package (FR-VBA-001) ----

    [TestMethod]
    [Requirement("FR-VBA-001")]
    public void FindInPackage_FollowsTheRelationshipToAPartOfTheVbaProjectContentType()
    {
        var part = new CountingSource(new byte[] { 1, 2, 3 });
        FakePackage package = new FakePackage()
            .WithRelationship(VbaProjectLocator.RelationshipType, "/ppt/vbaProject.bin")
            .WithPart("/ppt/vbaProject.bin", VbaProjectLocator.ContentType, part);

        IBlobSource? found = VbaProjectLocator.FindInPackage(package);

        Assert.AreSame(part, found);
        Assert.AreEqual(0, part.OpenCount, "Locating the project reads none of its bytes.");
    }

    [TestMethod]
    [Requirement("FR-VBA-001")]
    public void FindInPackage_AcceptsContentTypeParametersAndAnyCase()
    {
        var part = new CountingSource(new byte[] { 1 });
        FakePackage package = new FakePackage()
            .WithRelationship(VbaProjectLocator.RelationshipType, "/ppt/vba.bin")
            .WithPart("/ppt/vba.bin", "Application/VND.MS-Office.VbaProject ; charset=binary", part);

        Assert.AreSame(part, VbaProjectLocator.FindInPackage(package));
    }

    [TestMethod]
    [Requirement("FR-VBA-003")]
    public void FindInPackage_ReturnsNullWithoutARelationship()
    {
        FakePackage package = new FakePackage()
            .WithRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide", "/ppt/slides/slide1.xml")
            .WithPart("/ppt/vbaProject.bin", VbaProjectLocator.ContentType, new CountingSource(new byte[] { 1 }));

        Assert.IsNull(VbaProjectLocator.FindInPackage(package));
    }

    [TestMethod]
    [Requirement("FR-VBA-001")]
    public void FindInPackage_IgnoresARelationshipThatDoesNotLeadToTheVbaContentType()
    {
        FakePackage package = new FakePackage()
            .WithRelationship(VbaProjectLocator.RelationshipType, "/ppt/other.bin")
            .WithPart("/ppt/other.bin", "application/octet-stream", new CountingSource(new byte[] { 1 }));

        Assert.IsNull(VbaProjectLocator.FindInPackage(package));
    }

    [TestMethod]
    [Requirement("FR-VBA-001")]
    public void FindInPackage_SkipsExternalAndDanglingRelationshipsAndTakesTheFirstUsableOne()
    {
        var usable = new CountingSource(new byte[] { 7 });
        FakePackage package = new FakePackage()
            .WithRelationship(VbaProjectLocator.RelationshipType, "http://example.test/vba.bin", external: true)
            .WithRelationship(VbaProjectLocator.RelationshipType, "/ppt/missing.bin")
            .WithRelationship(VbaProjectLocator.RelationshipType, "/ppt/first.bin")
            .WithRelationship(VbaProjectLocator.RelationshipType, "/ppt/second.bin")
            .WithContentType("/ppt/missing.bin", VbaProjectLocator.ContentType)
            .WithPart("/ppt/first.bin", VbaProjectLocator.ContentType, usable)
            .WithPart("/ppt/second.bin", VbaProjectLocator.ContentType, new CountingSource(new byte[] { 8 }));

        Assert.AreSame(usable, VbaProjectLocator.FindInPackage(package));
    }

    [TestMethod]
    [Requirement("FR-VBA-001")]
    public void FindInPackage_MatchesTheRelationshipTypeExactly()
    {
        FakePackage package = new FakePackage()
            .WithRelationship(VbaProjectLocator.RelationshipType.ToUpperInvariant(), "/ppt/vba.bin")
            .WithPart("/ppt/vba.bin", VbaProjectLocator.ContentType, new CountingSource(new byte[] { 1 }));

        Assert.IsNull(VbaProjectLocator.FindInPackage(package));
    }

    [TestMethod]
    [Requirement("FR-VBA-003")]
    public void FindInPackage_TreatsAnEmptyPartAsNoProject()
    {
        FakePackage package = new FakePackage()
            .WithRelationship(VbaProjectLocator.RelationshipType, "/ppt/vba.bin")
            .WithPart("/ppt/vba.bin", VbaProjectLocator.ContentType, new CountingSource(Array.Empty<byte>()));

        Assert.IsNull(VbaProjectLocator.FindInPackage(package));
    }

    [TestMethod]
    public void FindInPackage_RejectsANullPackage()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => VbaProjectLocator.FindInPackage(null!));
    }

    // ---- The PPT storage (FR-VBA-002) ----

    [TestMethod]
    [Requirement("FR-VBA-002")]
    public void FromPptStorage_PassesTheStorageThroughAndTreatsNothingAsNoProject()
    {
        var storage = new CountingSource(new byte[] { 1, 2 });

        Assert.AreSame(storage, VbaProjectLocator.FromPptStorage(storage));
        Assert.IsNull(VbaProjectLocator.FromPptStorage(null));
        Assert.IsNull(VbaProjectLocator.FromPptStorage(new CountingSource(Array.Empty<byte>())));
    }

    // ---- Lazy parsing (FR-VBA-004, NFR-VBA-003) ----

    [TestMethod]
    [Requirement("FR-VBA-004")]
    [Requirement("NFR-VBA-003")]
    public void Reader_OpensTheCompoundFileOnFirstAccessOnly()
    {
        var source = new CountingSource(BuildProject());
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(source, scope);

        Assert.IsTrue(reader.HasSource);
        Assert.AreEqual(0, reader.ParseCount, "Constructing the reader parses nothing.");
        Assert.AreEqual(0, source.OpenCount, "Constructing the reader reads nothing.");

        VbaProject? first = reader.GetProject();

        Assert.IsNotNull(first);
        Assert.AreEqual(1, reader.ParseCount);
        Assert.AreEqual(1, source.OpenCount);

        VbaProject? second = reader.GetProject();

        Assert.AreSame(first, second);
        Assert.AreEqual(1, reader.ParseCount, "The second access reuses the parsed project.");
        Assert.AreEqual(1, source.OpenCount);
        Assert.IsFalse(first.IsEdited, "A project that was just loaded is unedited.");
    }

    [TestMethod]
    [Requirement("FR-VBA-004")]
    public void Reader_ReadsNoStreamContentWhileOpening()
    {
        // The compound file is opened over a stream that counts the bytes read; the content of the large stream is never asked for.
        byte[] project = BuildProject(extra: file => file.Root.AddStream("Bulk").SetContent(new byte[400_000]));
        var source = new CountingSource(project);
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(source, scope);

        Assert.IsNotNull(reader.GetProject());

        Assert.IsTrue(source.BytesRead < project.Length / 2, $"Opening read {source.BytesRead} of {project.Length} bytes; stream content must stay unread.");
    }

    [TestMethod]
    [Requirement("FR-VBA-002")]
    public void Reader_OpensThePptStorageBytesLikeAPackagePart()
    {
        IBlobSource? storage = VbaProjectLocator.FromPptStorage(new CountingSource(BuildProject()));
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(storage, scope);

        VbaProject? project = reader.GetProject();

        Assert.IsNotNull(project);
        Assert.IsNotNull(project.Storage);
        Assert.AreEqual("dir", project.Storage.DirStream.Name);
    }

    // ---- Preservation of unmapped entries (FR-VBA-005) ----

    [TestMethod]
    [Requirement("FR-VBA-005")]
    public void Reader_PreservesAHostStreamWithItsNameAndBytes()
    {
        byte[] bytes = BuildProject(extra: file => file.Root.AddStream("CustomHost").SetContent(s_hostBytes));
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new CountingSource(bytes), scope);

        VbaProject project = reader.GetProject()!;

        VbaPreservedEntry host = project.Storage!.PreservedEntries.Single(entry => entry.Entry.Name == "CustomHost");
        Assert.AreEqual(string.Empty, host.ParentPath);
        Assert.AreEqual("CustomHost", host.Path);
        CfbStreamEntry stream = Assert.IsInstanceOfType<CfbStreamEntry>(host.Entry);
        CollectionAssert.AreEqual(s_hostBytes, ReadAll(stream));
    }

    [TestMethod]
    [Requirement("FR-VBA-005")]
    public void Reader_PreservesStoragesLockAndSignatureStreamsAndLeavesMappedEntriesOut()
    {
        Guid formClass = new("C62A69F0-16DC-11CE-9E98-00AA00574A4F");
        byte[] bytes = BuildProject(extra: file =>
        {
            CfbStorage form = file.Root.AddStorage("UserForm1");
            form.ClassId = formClass;
            form.StateBits = 0x1234;
            form.AddStream("\u0003VBFrame").SetContent(B(5, 6, 7));
            CfbStorage nested = form.AddStorage("o");
            nested.AddStream("f").SetContent(B(9, 9));
            file.Root.AddStream("PROJECTlk").SetContent(B(0, 0, 0, 0));
            file.Root.AddStream("\u0005DigitalSignatureEx").SetContent(B(0xAA, 0xBB));
            file.Root.GetStorage("VBA")!.AddStorage("HostStore").AddStream("x").SetContent(B(1));
        });
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new CountingSource(bytes), scope);

        VbaProjectStorage storage = reader.GetProject()!.Storage!;

        string[] paths = [.. storage.PreservedEntries.Select(e => e.Path)];
        CollectionAssert.AreEquivalent(s_expectedPreservedPaths, paths);
        VbaPreservedEntry formEntry = storage.PreservedEntries.Single(e => e.Path == "UserForm1");
        CfbStorage formStorage = Assert.IsInstanceOfType<CfbStorage>(formEntry.Entry);
        Assert.AreEqual(formClass, formStorage.ClassId);
        Assert.AreEqual(0x1234u, formStorage.StateBits);
        CollectionAssert.AreEqual(new byte[] { 5, 6, 7 }, ReadAll(formStorage.GetStream("\u0003VBFrame")!));
        CollectionAssert.AreEqual(new byte[] { 9, 9 }, ReadAll(formStorage.GetStorage("o")!.GetStream("f")!));
        VbaPreservedEntry signature = storage.PreservedEntries.Single(e => e.Path == "\u0005DigitalSignatureEx");
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB }, ReadAll((CfbStreamEntry)signature.Entry));
        Assert.AreEqual("VBA", storage.PreservedEntries.Single(e => e.Path == "VBA/HostStore").ParentPath);
    }

    [TestMethod]
    [Requirement("FR-VBA-005")]
    public void Reader_MapsTheDirProjectAndModuleStreams()
    {
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new CountingSource(BuildProject()), scope);

        VbaProjectStorage storage = reader.GetProject()!.Storage!;

        Assert.AreEqual("VBA", storage.VbaStorage.Name);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, ReadAll(storage.DirStream));
        Assert.IsNotNull(storage.VbaProjectStream);
        Assert.IsNotNull(storage.ProjectStream);
        Assert.IsNotNull(storage.ProjectWmStream);
        Assert.HasCount(1, storage.VbaStorageStreams);
        Assert.AreEqual("Module1", storage.VbaStorageStreams[0].Name);
        Assert.IsEmpty(storage.PreservedEntries);
    }

    [TestMethod]
    [Requirement("FR-VBA-005")]
    public void Reader_AcceptsAProjectWithoutTheOptionalStreams()
    {
        byte[] bytes = BuildProject(withOptional: false);
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new CountingSource(bytes), scope);

        VbaProjectStorage storage = reader.GetProject()!.Storage!;

        Assert.IsNull(storage.VbaProjectStream);
        Assert.IsNull(storage.ProjectStream);
        Assert.IsNull(storage.ProjectWmStream);
    }

    // ---- No project without macros (FR-VBA-003) ----

    [TestMethod]
    [Requirement("FR-VBA-003")]
    public void Reader_GivesNoProjectForACompoundFileWithoutAVbaStorage()
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("\u0001Ole").SetContent(B(1));
        var source = new CountingSource(Save(file));
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(source, scope);

        Assert.IsNull(reader.GetProject());
        Assert.AreEqual(1, reader.ParseCount);
        Assert.IsNull(reader.GetProject());
        Assert.AreEqual(1, reader.ParseCount, "The absence of a project is remembered.");
    }

    [TestMethod]
    [Requirement("FR-VBA-003")]
    public void Reader_GivesNoProjectForAVbaStorageWithoutADirStream()
    {
        var file = CompoundFile.Create();
        file.Root.AddStorage("VBA").AddStream("Module1").SetContent(B(1));
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new CountingSource(Save(file)), scope);

        Assert.IsNull(reader.GetProject());
    }

    [TestMethod]
    [Requirement("FR-VBA-003")]
    public void Reader_GivesNoProjectWithoutBytesAndReadsNothing()
    {
        using OperationScope scope = NewScope();
        var empty = new CountingSource(Array.Empty<byte>());
        using var noSource = new VbaProjectReader(null, scope);
        using var emptySource = new VbaProjectReader(empty, scope);

        Assert.IsFalse(noSource.HasSource);
        Assert.IsFalse(emptySource.HasSource);
        Assert.IsNull(noSource.GetProject());
        Assert.IsNull(emptySource.GetProject());
        Assert.AreEqual(0, noSource.ParseCount);
        Assert.AreEqual(0, emptySource.ParseCount);
        Assert.AreEqual(0, empty.OpenCount);
    }

    // ---- Damaged and disposed (FR-VBA-184) ----

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void Reader_FailsOnBytesThatAreNotACompoundFileAndTriesAgainOnTheNextAccess()
    {
        byte[] garbage = new byte[2048];
        Array.Fill(garbage, (byte)0x41);
        using OperationScope scope = NewScope();
        using var reader = new VbaProjectReader(new CountingSource(garbage), scope);

        Assert.ThrowsExactly<CorruptDocumentException>(() => reader.GetProject());
        Assert.ThrowsExactly<CorruptDocumentException>(() => reader.GetProject());
        Assert.AreEqual(2, reader.ParseCount);
    }

    [TestMethod]
    public void Reader_HonoursCancellationAndRejectsUseAfterDispose()
    {
        using var cancelled = new CancellationTokenSource();
        using var scope = new OperationScope(
            ResourceLimits.Server,
            new DiagnosticsReporter(new RecordingDiagnosticsSink()),
            cancellation: cancelled.Token);
        var source = new CountingSource(BuildProject());
        var reader = new VbaProjectReader(source, scope);
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => reader.GetProject());
        Assert.AreEqual(0, source.OpenCount);

        reader.Dispose();
        reader.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.GetProject());
        Assert.ThrowsExactly<ArgumentNullException>(() => new VbaProjectReader(source, null!));
    }

    // ---- Presentation.VbaProject (FR-VBA-003, FR-VBA-004) ----

    [TestMethod]
    [Requirement("FR-VBA-004")]
    public void Presentation_ParsesTheProjectOnFirstAccessOfVbaProject()
    {
        using OperationScope scope = NewScope();
        var reader = new VbaProjectReader(new CountingSource(BuildProject()), scope);
        using var presentation = new Presentation();

        presentation.AttachVbaProjectReader(reader);

        Assert.AreEqual(0, reader.ParseCount, "Attaching the reader to a presentation does not parse.");
        VbaProject? project = presentation.VbaProject;
        Assert.IsNotNull(project);
        Assert.AreEqual(1, reader.ParseCount);
        Assert.AreSame(project, presentation.VbaProject);
        Assert.AreSame(project, presentation.EnsureVbaProject());
        Assert.AreEqual(1, reader.ParseCount);
    }

    [TestMethod]
    [Requirement("FR-VBA-003")]
    public void Presentation_AssigningOrRemovingTheProjectEndsTheLazyLoad()
    {
        using OperationScope scope = NewScope();
        var reader = new VbaProjectReader(new CountingSource(BuildProject()), scope);
        using var presentation = new Presentation();
        presentation.AttachVbaProjectReader(reader);

        Assert.IsTrue(presentation.RemoveVbaProject());

        Assert.IsNull(presentation.VbaProject);
        Assert.IsFalse(presentation.RemoveVbaProject());
        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.GetProject(), "The presentation releases the reader it drops.");
        var created = new VbaProject("Replacement");
        presentation.VbaProject = created;
        Assert.AreSame(created, presentation.VbaProject);
    }

    [TestMethod]
    [Requirement("FR-VBA-003")]
    public void Presentation_WithABytelessReaderHasNoProjectAndEnsureCreatesOne()
    {
        using OperationScope scope = NewScope();
        using var presentation = new Presentation();
        presentation.AttachVbaProjectReader(new VbaProjectReader(null, scope));

        Assert.IsNull(presentation.VbaProject);
        VbaProject created = presentation.EnsureVbaProject();
        Assert.AreSame(created, presentation.VbaProject);
        Assert.AreEqual("VBAProject", created.Name);
    }

    [TestMethod]
    public void Presentation_DisposeReleasesTheReader()
    {
        using OperationScope scope = NewScope();
        var reader = new VbaProjectReader(new CountingSource(BuildProject()), scope);
        var presentation = new Presentation();
        presentation.AttachVbaProjectReader(reader);

        presentation.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.GetProject());
    }

    // ---- Helpers ----

    private static byte[] B(params byte[] bytes)
    {
        return bytes;
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
    }

    // A VBA project laid out as [MS-OVBA] 2.2 describes it; the stream contents are placeholders because T33.01.01 reads none of them.
    private static byte[] BuildProject(Action<CompoundFile>? extra = null, bool withOptional = true)
    {
        var file = CompoundFile.Create();
        CfbStorage vba = file.Root.AddStorage("VBA");
        vba.AddStream("dir").SetContent(B(1, 2, 3));
        vba.AddStream("Module1").SetContent(B(4, 5));
        if (withOptional)
        {
            vba.AddStream("_VBA_PROJECT").SetContent(B(0xCC, 0x61, 0xFF, 0xFF, 0x00, 0x00, 0x00));
            file.Root.AddStream("PROJECT").SetContent("ID=\"{00000000-0000-0000-0000-000000000000}\"\r\n"u8.ToArray());
            file.Root.AddStream("PROJECTwm").SetContent(B(0, 0));
        }

        extra?.Invoke(file);
        return Save(file);
    }

    private static byte[] Save(CompoundFile file)
    {
        using OperationScope scope = NewScope();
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

    /// <summary>A blob source over bytes that counts how often it is opened and how many bytes were read from its streams.</summary>
    private sealed class CountingSource(byte[] bytes) : IBlobSource
    {
        private int _openCount;
        private long _bytesRead;

        public int OpenCount => Volatile.Read(ref _openCount);

        public long BytesRead => Interlocked.Read(ref _bytesRead);

        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            Interlocked.Increment(ref _openCount);
            return new CountingStream(new MemoryStream(bytes, writable: false), this);
        }

        private sealed class CountingStream(MemoryStream inner, CountingSource owner) : Stream
        {
            public override bool CanRead => true;

            public override bool CanSeek => true;

            public override bool CanWrite => false;

            public override long Length => inner.Length;

            public override long Position
            {
                get => inner.Position;
                set => inner.Position = value;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int read = inner.Read(buffer, offset, count);
                Interlocked.Add(ref owner._bytesRead, read);
                return read;
            }

            public override int Read(Span<byte> buffer)
            {
                int read = inner.Read(buffer);
                Interlocked.Add(ref owner._bytesRead, read);
                return read;
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                return inner.Seek(offset, origin);
            }

            public override void Flush()
            {
            }

            public override void SetLength(long value)
            {
                throw new NotSupportedException();
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    inner.Dispose();
                }

                base.Dispose(disposing);
            }
        }
    }

    private sealed class FakePackage : IVbaPackageView
    {
        private readonly List<VbaPackageRelationship> _relationships = [];
        private readonly Dictionary<string, string> _contentTypes = [];
        private readonly Dictionary<string, IBlobSource> _parts = [];

        public IReadOnlyList<VbaPackageRelationship> MainPartRelationships => _relationships;

        public FakePackage WithRelationship(string type, string target, bool external = false)
        {
            _relationships.Add(new VbaPackageRelationship(type, target, external));
            return this;
        }

        public FakePackage WithContentType(string partName, string contentType)
        {
            _contentTypes[partName] = contentType;
            return this;
        }

        public FakePackage WithPart(string partName, string contentType, IBlobSource content)
        {
            _contentTypes[partName] = contentType;
            _parts[partName] = content;
            return this;
        }

        public string? GetContentType(string partName)
        {
            return _contentTypes.GetValueOrDefault(partName);
        }

        public IBlobSource? GetPart(string partName)
        {
            return _parts.GetValueOrDefault(partName);
        }
    }
}
