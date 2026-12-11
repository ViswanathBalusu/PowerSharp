// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using ZipLayout = PowerSharp.Testing.Builders.ZipLayout;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// Packages nested in parts are opened only on request (T06.09.08, FR-PKG-037, FR-PKG-526): opening a deck that holds embedded packages reads
/// none of their bytes, which a recording source proves; a caller opens a nested package through the opener, which counts the nesting against
/// <c>MaxEmbeddedPackageDepth</c>, so explicit opens succeed up to the limit and the next one fails with the limit ID and the part name before
/// it reads anything. The packages are built byte by byte with the independent <see cref="OpcBuilder"/>; the limits of the presets (1, 2 and 4
/// levels) are written out in the tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-037")]
[Requirement("FR-PKG-526")]
public sealed class NestedPackageTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string PackageRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/package";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string EmbeddedContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation";
    private const string EmbeddedName = "/ppt/embeddings/inner.pptx";

    // ---- opening a package opens no nested package --------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_DeckWithEmbeddedPackages_ReadsNoNestedBytes()
    {
        byte[] embeddedPresentation = Chain(levels: 1, marker: "embedded");
        byte[] oleObject = OleObject(Chain(levels: 1, marker: "ole"));
        OpcBuilder builder = Outer(embeddedPresentation, oleObject);
        ZipLayout layout = builder.BuildLayout();
        using var recording = new RecordingStream(layout.ToArray());
        using var run = new Run(recording);

        using OpcPackage package = run.Open();

        // Entries: 0 [Content_Types].xml, 1 /_rels/.rels, 2 presentation, 3 its relationships, 4 the embedded presentation, 5 the OLE object.
        Assert.AreEqual(
            "/ppt/presentation.xml|" + EmbeddedName + "|/ppt/embeddings/oleObject1.bin",
            string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(0, package.NestingDepth);
        Assert.AreEqual(2, package.Parts[0].Relationships.Count, "The relationships to the embedded parts are read, the parts are not.");
        Assert.IsTrue(recording.Reads.Count > 0);
        Assert.IsFalse(recording.Overlaps(layout.Entries[4]), "The embedded presentation was read.");
        Assert.IsFalse(recording.Overlaps(layout.Entries[5]), "The OLE object was read.");
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
        Assert.AreEqual(0, run.Store.Count + run.Store.TemporaryFileCount + (int)run.Store.MemoryBytes, "Nothing was copied.");
    }

    // ---- explicit opens -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_PartThatHoldsAPackage_OpensItOneLevelDeeper()
    {
        byte[] embedded = Chain(levels: 1, marker: "embedded");
        ZipLayout layout = Outer(embedded, OleObject(embedded)).BuildLayout();
        using var recording = new RecordingStream(layout.ToArray());
        using var run = new Run(recording);
        using OpcPackage outer = run.Open();
        OpcPart part = outer.GetPart(PartName.Parse(EmbeddedName))!;

        using OpcPackage inner = outer.NestedPackages.Open(part, run.Store, PackageReadOptions.Default);

        Assert.AreEqual(0, outer.NestedPackages.Depth);
        Assert.AreEqual(1, inner.NestingDepth);
        Assert.AreEqual(1, inner.NestedPackages.Depth);
        Assert.AreEqual(2, inner.NestedPackages.MaxDepth, "ResourceLimits.Server allows two levels.");
        Assert.AreEqual("/ppt/presentation.xml", string.Join("|", inner.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual("embedded", Encoding.UTF8.GetString(ReadAll(inner.Parts[0])));
        Assert.IsTrue(recording.Overlaps(layout.Entries[4]), "The part was read to make the copy.");
        Assert.IsFalse(recording.Overlaps(layout.Entries[5]), "Another embedded part was not.");
    }

    [TestMethod]
    public void Open_PartThatHoldsAPackage_CopyIsReleasedWhenTheOperationEnds()
    {
        byte[] embedded = Chain(levels: 1, marker: "embedded");
        using var run = new Run(new RecordingStream(Outer(embedded, OleObject(embedded)).Build()), storeOptions: new BlobStoreOptions { AllowTemporaryFiles = false });
        using OpcPackage outer = run.Open();

        using OpcPackage inner = outer.NestedPackages.Open(outer.GetPart(PartName.Parse(EmbeddedName))!, run.Store, PackageReadOptions.Default);

        Assert.AreEqual(embedded.Length, run.Store.MemoryBytes, "The copy is held in the store's memory budget.");
        run.Scope.Complete();
        Assert.AreEqual(0, run.Store.MemoryBytes);
    }

    [TestMethod]
    public void Open_PartThatHoldsAPackage_CopyCanGoToATemporaryFile()
    {
        byte[] embedded = Chain(levels: 1, marker: "embedded");
        DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-nested-");
        try
        {
            using var run = new Run(
                new RecordingStream(Outer(embedded, OleObject(embedded)).Build()),
                storeOptions: new BlobStoreOptions { TemporaryDirectory = directory.FullName });
            using OpcPackage outer = run.Open();
            Assert.AreEqual(0, directory.GetFiles().Length);

            using OpcPackage inner = outer.NestedPackages.Open(outer.GetPart(PartName.Parse(EmbeddedName))!, run.Store, PackageReadOptions.Default);

            Assert.AreEqual(1, directory.GetFiles().Length, "The copy of the part is a temporary file of the store.");
            Assert.AreEqual("embedded", Encoding.UTF8.GetString(ReadAll(inner.Parts[0])));
            run.Scope.Complete();
            Assert.AreEqual(0, directory.GetFiles().Length, "The copy ends with the operation.");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Open_PartThatIsNotAPackage_FailsAndReleasesTheCopy()
    {
        byte[] embedded = Chain(levels: 1, marker: "embedded");
        using var run = new Run(new RecordingStream(Outer(embedded, OleObject(embedded)).Build()), storeOptions: new BlobStoreOptions { AllowTemporaryFiles = false });
        using OpcPackage outer = run.Open();
        OpcPart notAPackage = outer.GetPart(PartName.Parse("/ppt/presentation.xml"))!;

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => outer.NestedPackages.Open(notAPackage, run.Store, PackageReadOptions.Default));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual(0, run.Store.MemoryBytes, "The copy of the failed open was released at once.");
    }

    [TestMethod]
    public void Open_FromStreamAndSource_OpenOneLevelDeeperAndLeaveTheCallersObjectsOpen()
    {
        byte[] embedded = Chain(levels: 1, marker: "embedded");
        using var run = new Run(new RecordingStream(Outer(embedded, OleObject(embedded)).Build()));
        using OpcPackage outer = run.Open();
        using var stream = new MemoryStream(embedded);
        using var source = PackageSource.Open(new MemoryStream(embedded), SourceAccess.LoadIntoMemory, run.Store);

        OpcPackage fromStream = outer.NestedPackages.Open(stream, PackageReadOptions.Default);
        OpcPackage fromSource = outer.NestedPackages.Open(source, PackageReadOptions.Default);

        Assert.AreEqual(1, fromStream.NestingDepth);
        Assert.AreEqual(1, fromSource.NestingDepth);
        Assert.AreEqual("embedded", Encoding.UTF8.GetString(ReadAll(fromStream.Parts[0])));
        Assert.AreEqual("embedded", Encoding.UTF8.GetString(ReadAll(fromSource.Parts[0])));
        fromStream.Dispose();
        fromSource.Dispose();
        Assert.IsTrue(stream.CanRead, "The opener does not dispose the stream of the caller.");
        Assert.IsFalse(source.IsDisposed, "The opener does not dispose the source of the caller.");
    }

    [TestMethod]
    public void Open_StreamOfACompoundFile_OpensTheOleObjectsPackage()
    {
        byte[] embedded = Chain(levels: 1, marker: "ole");
        byte[] compound = CompoundFileBytes(embedded);
        using var run = new Run(new RecordingStream([]));
        using var stream = new MemoryStream(compound);
        using var file = CompoundFile.Open(stream, run.Scope);
        var opener = NestedPackageOpener.Create(run.Scope);

        using OpcPackage package = opener.Open(file.Root.GetStream("Package")!, PackageReadOptions.Default);

        Assert.AreEqual(0, opener.Depth);
        Assert.AreEqual(1, package.NestingDepth);
        Assert.AreEqual("ole", Encoding.UTF8.GetString(ReadAll(package.Parts[0])));
    }

    // ---- the depth limit ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_ChainOfEmbeddedPackages_SucceedsUpToTheLimitAndFailsWithTheLimitIdAndThePartName()
    {
        // The deck holds a package that holds a package that holds a package that holds a presentation: three explicit opens below the top.
        byte[] deck = Chain(levels: 4, marker: "leaf");
        ResourceLimits limits = ResourceLimits.Server with { MaxEmbeddedPackageDepth = 2 };
        using var run = new Run(new RecordingStream(deck), limits, new BlobStoreOptions { AllowTemporaryFiles = false });
        using OpcPackage top = run.Open();

        using OpcPackage first = top.NestedPackages.Open(top.GetPart(PartName.Parse(EmbeddedName))!, run.Store, PackageReadOptions.Default);
        using OpcPackage second = first.NestedPackages.Open(first.GetPart(PartName.Parse(EmbeddedName))!, run.Store, PackageReadOptions.Default);
        long copied = run.Store.MemoryBytes;
        OpcPart third = second.GetPart(PartName.Parse(EmbeddedName))!;

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => second.NestedPackages.Open(third, run.Store, PackageReadOptions.Default));

        Assert.AreEqual(1, first.NestingDepth);
        Assert.AreEqual(2, second.NestingDepth);
        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual("MaxEmbeddedPackageDepth", exception.LimitId.Name);
        Assert.AreEqual(2, exception.ConfiguredValue);
        Assert.AreEqual(3, exception.ObservedValue);
        Assert.AreEqual(EmbeddedName, exception.Location!.PartName);
        Assert.AreEqual(copied, run.Store.MemoryBytes, "The part that was refused was not copied.");
        Assert.AreEqual(1, run.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0511"));
        Assert.AreEqual(2, second.NestedPackages.Depth, "A refused open leaves the depth as it was.");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    public void Open_PackageThatEmbedsItself_FailsAtTheLimitOfThePreset(int expectedLevels)
    {
        ResourceLimits limits = expectedLevels switch
        {
            1 => ResourceLimits.Untrusted,
            2 => ResourceLimits.Server,
            _ => ResourceLimits.TrustedDesktop,
        };
        byte[] archive = Chain(levels: 1, marker: "self");

        // The same archive is the package, and the package inside it, and so on: every open nests one level deeper.
        using var run = new Run(new RecordingStream(archive), limits);
        OpcPackage package = run.Open();
        var opened = new List<OpcPackage> { package };
        try
        {
            int levels = 0;
            ResourceLimitExceededException? failure = null;
            while (failure is null)
            {
                try
                {
                    var next = new RecordingStream(archive);
                    opened.Add(package.NestedPackages.Open(next, PackageReadOptions.Default));
                    package = opened[^1];
                    levels++;
                    Assert.AreEqual(levels, package.NestingDepth);
                    Assert.IsTrue(levels <= expectedLevels, "The open went past the limit.");
                }
                catch (ResourceLimitExceededException exception)
                {
                    failure = exception;
                }
            }

            Assert.AreEqual(expectedLevels, levels);
            Assert.AreEqual("MaxEmbeddedPackageDepth", failure.LimitId.Name);
            Assert.AreEqual(expectedLevels, failure.ConfiguredValue);
            Assert.AreEqual(expectedLevels + 1, failure.ObservedValue);
        }
        finally
        {
            foreach (OpcPackage each in opened)
            {
                each.Dispose();
            }
        }
    }

    [TestMethod]
    public void Open_BeyondTheLimit_ReadsNothingOfTheNestedPackage()
    {
        byte[] archive = Chain(levels: 1, marker: "self");
        using var run = new Run(new RecordingStream(archive), ResourceLimits.Untrusted);
        var opener = NestedPackageOpener.Create(run.Scope, depth: 1);
        using var counting = new RecordingStream(archive);

        _ = Assert.Throws<ResourceLimitExceededException>(() => opener.Open(counting, PackageReadOptions.Default));

        Assert.AreEqual(0, counting.Reads.Count, "The limit is checked before the first byte is read.");
        Assert.AreEqual(0L, counting.Position);
    }

    [TestMethod]
    public void Open_FromACompoundFileBeyondTheLimit_FailsWithTheNameOfTheStream()
    {
        byte[] compound = CompoundFileBytes(Chain(levels: 1, marker: "ole"));
        using var run = new Run(new RecordingStream([]));
        using var stream = new MemoryStream(compound);
        using var file = CompoundFile.Open(stream, run.Scope);

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => NestedPackageOpener.Create(run.Scope, depth: 2).Open(file.Root.GetStream("Package")!, PackageReadOptions.Default));

        Assert.AreEqual("MaxEmbeddedPackageDepth", exception.LimitId.Name);
        Assert.AreEqual("Package", exception.Location!.PartName);
        Assert.AreEqual(3, exception.ObservedValue);
    }

    // ---- arguments ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Create_AndOpen_RejectInvalidArguments()
    {
        byte[] embedded = Chain(levels: 1, marker: "embedded");
        using var run = new Run(new RecordingStream(Outer(embedded, OleObject(embedded)).Build()));
        using OpcPackage outer = run.Open();
        NestedPackageOpener opener = outer.NestedPackages;
        OpcPart part = outer.Parts[1];

        _ = Assert.Throws<ArgumentNullException>(() => NestedPackageOpener.Create(null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => NestedPackageOpener.Create(run.Scope, depth: -1));
        _ = Assert.Throws<ArgumentNullException>(() => opener.Open((OpcPart)null!, run.Store, PackageReadOptions.Default));
        _ = Assert.Throws<ArgumentNullException>(() => opener.Open(part, null!, PackageReadOptions.Default));
        _ = Assert.Throws<ArgumentNullException>(() => opener.Open(part, run.Store, null!));
        _ = Assert.Throws<ArgumentNullException>(() => opener.Open((Stream)null!, PackageReadOptions.Default));
        _ = Assert.Throws<ArgumentNullException>(() => opener.Open((PackageSource)null!, PackageReadOptions.Default));
        _ = Assert.Throws<ArgumentNullException>(() => opener.Open((CfbStreamEntry)null!, PackageReadOptions.Default));
        using Stream nonSeekable = TestStreams.NonSeekable(new MemoryStream(embedded));
        _ = Assert.Throws<ArgumentException>(() => opener.Open(nonSeekable, PackageReadOptions.Default));
        Assert.AreEqual(0, opener.Depth, "Failed opens leave the depth as it was.");
    }

    [TestMethod]
    public void Open_AfterTheOperationEnded_ThrowsObjectDisposedException()
    {
        byte[] embedded = Chain(levels: 1, marker: "embedded");
        using var run = new Run(new RecordingStream(Outer(embedded, OleObject(embedded)).Build()));
        using OpcPackage outer = run.Open();
        NestedPackageOpener opener = outer.NestedPackages;
        OpcPart part = outer.Parts[1];

        run.Scope.Complete();

        _ = Assert.Throws<ObjectDisposedException>(() => opener.Open(part, run.Store, PackageReadOptions.Default));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------

    // A package of the given number of levels: the innermost has a presentation part that holds the marker, and each level above it holds the next
    // one as /ppt/embeddings/inner.pptx. Chain(1) is a plain presentation.
    private static byte[] Chain(int levels, string marker)
    {
        byte[] current = Presentation(marker, embedded: null);
        for (int level = 1; level < levels; level++)
        {
            current = Presentation(marker + level, current);
        }

        return current;
    }

    private static byte[] Presentation(string marker, byte[]? embedded)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, marker);
        if (embedded is not null)
        {
            presentation.AddRelationship(PackageRelationshipType, "embeddings/inner.pptx");
        }

        builder.AddPart(presentation);
        if (embedded is not null)
        {
            builder.AddPart(new BuilderPart(EmbeddedName, EmbeddedContentType, embedded));
        }

        return builder.Build();
    }

    // The deck: a presentation with two relationships to an embedded presentation and an OLE object, then the two embedded parts.
    // The archive comment has the greatest length a comment can have, so that the backward search for the end record reads only the end
    // record and the comment and no entry: a read of entry data is then a read of part content and nothing else.
    private static OpcBuilder Outer(byte[] embeddedPresentation, byte[] oleObject)
    {
        var builder = new OpcBuilder { ConfigureZip = static zip => zip.Comment = new byte[ushort.MaxValue] };
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, "outer");
        presentation.AddRelationship(PackageRelationshipType, "embeddings/inner.pptx");
        presentation.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject", "embeddings/oleObject1.bin");
        builder.AddPart(presentation);
        builder.AddPart(new BuilderPart(EmbeddedName, EmbeddedContentType, embeddedPresentation));
        builder.AddPart(new BuilderPart("/ppt/embeddings/oleObject1.bin", "application/vnd.openxmlformats-officedocument.oleObject", oleObject));
        return builder;
    }

    private static byte[] OleObject(byte[] package)
    {
        return CompoundFileBytes(package);
    }

    private static byte[] CompoundFileBytes(byte[] package)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var file = CompoundFile.Create();
        file.Root.AddStream("Package").SetContent(package);
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static byte[] ReadAll(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class Run : IDisposable
    {
        public Run(RecordingStream package, ResourceLimits? limits = null, BlobStoreOptions? storeOptions = null)
        {
            Source = package;
            Sink = new CollectingDiagnosticsSink();
            var reporter = new DiagnosticsReporter(Sink);
            Scope = new OperationScope(limits ?? ResourceLimits.Server, reporter);
            Store = new BlobStore(storeOptions, reporter);
        }

        public RecordingStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Store { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public OpcPackage Open()
        {
            return OpcPackage.Open(Source, PackageReadOptions.Default, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            Store.Dispose();
            Source.Dispose();
        }
    }

    /// <summary>A read-only memory stream that records the byte range of every read, so a test can prove which parts of a package were read.</summary>
    private sealed class RecordingStream : MemoryStream
    {
        private readonly Lock _gate = new();
        private readonly List<(long Start, long End)> _reads = [];

        public RecordingStream(byte[] data)
            : base(data, writable: false)
        {
        }

        public IReadOnlyList<(long Start, long End)> Reads
        {
            get
            {
                lock (_gate)
                {
                    return [.. _reads];
                }
            }
        }

        public bool Overlaps(PowerSharp.Testing.Builders.ZipEntryLayout entry)
        {
            long start = entry.DataOffset;
            long end = start + entry.DataLength;
            return Reads.Any(read => read.Start < end && start < read.End);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long start = Position;
            int read = base.Read(buffer, offset, count);
            Record(start, read);
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            long start = Position;
            int read = base.Read(buffer);
            Record(start, read);
            return read;
        }

        public override int ReadByte()
        {
            long start = Position;
            int value = base.ReadByte();
            Record(start, value < 0 ? 0 : 1);
            return value;
        }

        private void Record(long start, int count)
        {
            if (count <= 0)
            {
                return;
            }

            lock (_gate)
            {
                _reads.Add((start, start + count));
            }
        }
    }
}
