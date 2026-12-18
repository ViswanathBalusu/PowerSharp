// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the PPTX writer (T21.02.08; spec 21 FR-PPTX-005, FR-PPTX-007, FR-PPTX-072, FR-PPTX-073, FR-PPTX-224): a failure injected in the middle of a
/// save to a path leaves the target as it was and no temporary file behind, progress is reported once per entry, and two saves of one plan give the
/// same bytes. The saved archives are read back with <see cref="ZipArchive"/> of the framework, and the expected entry order and content types are
/// worked out by hand from the deck of the tests (spec 21 sections 6.7 and FR-PPTX-065).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-005")]
[Requirement("FR-PPTX-007")]
[Requirement("FR-PPTX-072")]
[Requirement("FR-PPTX-073")]
[Requirement("FR-PPTX-224")]
public sealed class PptxWriterTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";
    private const string Image1 = "/ppt/media/image1.png";
    private const string Image2 = "/ppt/media/image2.png";
    private const string Original = "the file as it was before the save";
    private const string Rewritten = "<rewritten/>";

    // Section 6.7 for the deck: content types, package relationships, the main part, then breadth first from it in relationship order (master, slide 1,
    // slide 2; then the layout from the master and the images from the slides), each part after its relationships part.
    private static readonly string[] s_order =
    [
        "[Content_Types].xml",
        "_rels/.rels",
        "ppt/_rels/presentation.xml.rels",
        "ppt/presentation.xml",
        "ppt/slideMasters/_rels/slideMaster1.xml.rels",
        "ppt/slideMasters/slideMaster1.xml",
        "ppt/slides/_rels/slide1.xml.rels",
        "ppt/slides/slide1.xml",
        "ppt/slides/_rels/slide2.xml.rels",
        "ppt/slides/slide2.xml",
        "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
        "ppt/slideLayouts/slideLayout1.xml",
        "ppt/media/image1.png",
        "ppt/media/image2.png",
    ];

    // FR-PPTX-065: rels and xml always, png because both images are PNG; sorted by extension.
    private static readonly string[] s_defaults = ["png", "rels", "xml"];

    // FR-PPTX-071: relative to the folder of the slide.
    private static readonly string[] s_slide1Targets = ["../slideLayouts/slideLayout1.xml", "../media/image1.png"];

    private static readonly string[] s_targetOnly = ["deck.pptx"];

    // A PNG signature, then bytes that a deflater would shrink: the hint (image/png) must store them anyway.
    private static readonly byte[] s_image1 = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[2000]];
    private static readonly byte[] s_image2 = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Enumerable.Repeat((byte)7, 1500)];

    // ---- the archive ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_ModelDeck_WritesTheEntriesInPlanOrderWithTheirContent()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        var content = new TestContent();
        using OperationScope scope = NewScope();

        using var output = new MemoryStream();
        PptxWriteResult result = PptxWriter.Write(output, plan, content, null, Options(), scope);

        Assert.AreEqual(s_order.Length, result.Entries);
        Assert.AreEqual(0, result.CopiedEntries);
        Assert.AreEqual(s_order.Length, result.WrittenEntries);
        Assert.AreEqual(output.Length, result.BytesWritten);
        using var archive = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        CollectionAssert.AreEqual(s_order, archive.Entries.Select(static e => e.FullName).ToArray());
        Assert.AreEqual(PartXml(Slide1), ReadText(archive, "ppt/slides/slide1.xml"));
        CollectionAssert.AreEqual(s_image1, ReadBytes(archive, "ppt/media/image1.png"));
        ZipArchiveEntry image = archive.GetEntry("ppt/media/image1.png")!;
        Assert.AreEqual(image.Length, image.CompressedLength, "A PNG part is stored, as its content type says it is compressed already.");
        Assert.AreEqual(new DateTime(1980, 1, 1), archive.Entries[0].LastWriteTime.DateTime, "Every entry carries ZipTimestamp.");
        CollectionAssert.AreEqual(new[] { Main, Master, Slide1, Slide2, Layout }, content.Written.ToArray(), "XML parts are asked for once each, in archive order.");
        CollectionAssert.AreEqual(new[] { Image1, Image2 }, content.BlobsOpened.ToArray());
    }

    [TestMethod]
    public void Write_ModelDeck_WritesContentTypesAndRelationshipsFromThePlan()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        using OperationScope scope = NewScope();

        using var output = new MemoryStream();
        PptxWriter.Write(output, plan, new TestContent(), null, Options(), scope);

        using var archive = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        var contentTypes = XDocument.Parse(ReadText(archive, "[Content_Types].xml"));
        CollectionAssert.AreEqual(
            s_defaults,
            contentTypes.Root!.Elements(types + "Default").Select(static e => (string)e.Attribute("Extension")!).ToArray());
        CollectionAssert.AreEqual(
            new[] { Main, Layout, Master, Slide1, Slide2 },
            contentTypes.Root.Elements(types + "Override").Select(static e => (string)e.Attribute("PartName")!).ToArray(),
            "Overrides are sorted ordinally ignoring case: presentation, slideLayouts, slideMasters, slides.");

        XNamespace rels = "http://schemas.openxmlformats.org/package/2006/relationships";
        var slide1 = XDocument.Parse(ReadText(archive, "ppt/slides/_rels/slide1.xml.rels"));
        CollectionAssert.AreEqual(
            s_slide1Targets,
            slide1.Root!.Elements(rels + "Relationship").Select(static e => (string)e.Attribute("Target")!).ToArray());
        var package = XDocument.Parse(ReadText(archive, "_rels/.rels"));
        Assert.AreEqual("ppt/presentation.xml", (string)package.Root!.Element(rels + "Relationship")!.Attribute("Target")!);
    }

    [TestMethod]
    public void Write_LargeBlob_IsStreamedInBoundedReads()
    {
        // 600,000 bytes that are not a PNG: deflated, and read from the blob in steps no larger than the 64 KiB copy buffer.
        byte[] large = [.. Enumerable.Range(0, 600_000).Select(static i => (byte)(i * 31 % 251))];
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        var content = new TestContent();
        content.Blobs[Image2] = new TestBlob(large);
        using OperationScope scope = NewScope();

        using var output = new MemoryStream();
        PptxWriter.Write(output, plan, content, null, Options(), scope);

        TestBlob blob = content.Blobs[Image2];
        Assert.IsGreaterThan(1, blob.Reads, "The blob is read in several steps, not at once.");
        Assert.IsLessThanOrEqualTo(64 * 1024, blob.LargestRead);
        using var archive = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        CollectionAssert.AreEqual(large, ReadBytes(archive, "ppt/media/image2.png"));
    }

    // ---- verbatim copy ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_LoadedDeckWithOneChangedSlide_CopiesTheRestAndRewritesTheSlideAndItsRelationships()
    {
        using var loaded = new Loaded();
        PartPlan plan = loaded.PlanWithChangedSlide2();
        using var directory = new TestTempDirectory();
        string target = directory.GetPath("deck.pptx");
        using OperationScope scope = NewScope();

        PptxWriteResult result = PptxWriter.Save(target, plan, new TestContent(), loaded.RawSource, Options(), scope);

        // Fourteen entries: content types, package relationships, five XML parts with a relationships part each, two images. Slide 2 and its
        // relationships part are written; the other twelve are copied.
        Assert.AreEqual(14, result.Entries);
        Assert.AreEqual(12, result.CopiedEntries);
        Assert.AreEqual(new FileInfo(target).Length, result.BytesWritten);
        using ZipArchive archive = ZipFile.OpenRead(target);
        Assert.AreEqual(Rewritten, ReadText(archive, "ppt/slides/slide2.xml"));
        Assert.AreEqual("<x name=\"" + Slide1 + "\"/>", ReadText(archive, "ppt/slides/slide1.xml"), "Slide 1 is the source's.");
        CollectionAssert.AreEqual(s_image1, ReadBytes(archive, "ppt/media/image1.png"));
    }

    [TestMethod]
    public void Write_PlanThatCopiesWithoutASource_ThrowsBeforeWritingAnything()
    {
        using var loaded = new Loaded();
        PartPlan plan = loaded.PlanWithChangedSlide2();
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.Write(output, plan, new TestContent(), null, Options(), scope));

        Assert.AreEqual("source", exception.ParamName);
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_PlanThatWritesPartsWithoutContent_ThrowsBeforeWritingAnything()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.Write(output, plan, null, null, Options(), scope));

        Assert.AreEqual("content", exception.ParamName);
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_InvalidArguments_Throw()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();
        using var readOnly = new MemoryStream([], writable: false);

        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.Write(null!, plan, new TestContent(), null, Options(), scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.Write(output, null!, new TestContent(), null, Options(), scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.Write(output, plan, new TestContent(), null, null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.Write(output, plan, new TestContent(), null, Options(), null!));
        Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.Write(readOnly, plan, new TestContent(), null, Options(), scope));
        Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.Save(" ", plan, new TestContent(), null, Options(), scope));
    }

    // ---- atomic saves -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_FailureInjectedMidSave_LeavesTheTargetUnchangedAndNoTemporaryFile()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        var content = new TestContent
        {
            // Slide 2 is the tenth entry: nine entries and part of the tenth are in the temporary file when its writer fails.
            OnWrite = static (entry, output) =>
            {
                if (entry.Name == PartName.Parse(Slide2))
                {
                    output.Write(Encoding.UTF8.GetBytes("<p:sld>half a part"));
                    throw new InvalidOperationException("injected");
                }
            },
        };
        using var directory = new TestTempDirectory();
        string target = directory.WriteAllText("deck.pptx", Original);
        using OperationScope scope = NewScope();

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => PptxWriter.Save(target, plan, content, null, Options(), scope));

        Assert.AreEqual("injected", exception.Message);
        Assert.AreEqual(Original, File.ReadAllText(target));
        CollectionAssert.AreEqual(s_targetOnly, Directory.GetFiles(directory.Path).Select(static f => Path.GetFileName(f)).ToArray());
        CollectionAssert.Contains(content.Written, Slide2, "The failure was in the middle of the save.");
    }

    [TestMethod]
    public void Save_FailureWithoutAnExistingTarget_CreatesNoFile()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        var content = new TestContent();
        content.Blobs[Image1] = new TestBlob(s_image1, declaredLength: s_image1.Length + 10);
        using var directory = new TestTempDirectory();
        string target = directory.GetPath("new.pptx");
        using OperationScope scope = NewScope();

        Assert.ThrowsExactly<IOException>(() => PptxWriter.Save(target, plan, content, null, Options(), scope));

        Assert.IsEmpty(Directory.GetFiles(directory.Path), "Neither the target nor a temporary file exists.");
    }

    [TestMethod]
    public void Save_CancelledMidSave_LeavesTheTargetUnchanged()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        using var cancellation = new CancellationTokenSource();
        var content = new TestContent
        {
            OnWrite = (entry, _) =>
            {
                if (entry.Name == PartName.Parse(Slide1))
                {
                    cancellation.Cancel();
                }
            },
        };
        using var directory = new TestTempDirectory();
        string target = directory.WriteAllText("deck.pptx", Original);
        using OperationScope scope = NewScope(cancellation: cancellation.Token);

        Assert.ThrowsExactly<OperationCanceledException>(() => PptxWriter.Save(target, plan, content, null, Options(), scope));

        Assert.AreEqual(Original, File.ReadAllText(target));
        Assert.HasCount(1, Directory.GetFiles(directory.Path));
        CollectionAssert.DoesNotContain(content.Written, Slide2, "The save stopped at the next entry after the cancellation.");
    }

    [TestMethod]
    public void Save_BlobShorterThanDeclared_FailsAndLeavesTheTargetUnchanged()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        var content = new TestContent();
        content.Blobs[Image2] = new TestBlob(s_image2, declaredLength: s_image2.Length + 1);
        using var directory = new TestTempDirectory();
        string target = directory.WriteAllText("deck.pptx", Original);
        using OperationScope scope = NewScope();

        IOException exception = Assert.ThrowsExactly<IOException>(() => PptxWriter.Save(target, plan, content, null, Options(), scope));

        StringAssert.Contains(exception.Message, "ppt/media/image2.png");
        Assert.AreEqual(Original, File.ReadAllText(target));
        Assert.HasCount(1, Directory.GetFiles(directory.Path));
    }

    [TestMethod]
    public void Save_Success_ReplacesTheTargetAndLeavesNoTemporaryFile()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        using var directory = new TestTempDirectory();
        string target = directory.WriteAllText("deck.pptx", Original);
        using OperationScope scope = NewScope();

        PptxWriteResult result = PptxWriter.Save(target, plan, new TestContent(), null, Options(), scope);
        scope.Complete();

        CollectionAssert.AreEqual(s_targetOnly, Directory.GetFiles(directory.Path).Select(static f => Path.GetFileName(f)).ToArray());
        Assert.AreEqual(result.BytesWritten, new FileInfo(target).Length);
        using ZipArchive archive = ZipFile.OpenRead(target);
        CollectionAssert.AreEqual(s_order, archive.Entries.Select(static e => e.FullName).ToArray());
    }

    // ---- progress -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_ReportsOneWritingReportPerEntryCountingParts()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        var reports = new List<ProgressInfo>();
        using OperationScope scope = NewScope(new SynchronousProgress(reports.Add), new SteppingTimeProvider());

        using var output = new MemoryStream();
        PptxWriter.Write(output, plan, new TestContent(), null, Options(), scope);
        scope.Complete();

        // The beginning of the phase, then one report per entry: the clock moves a second per reading and every entry is more than 1% of the save.
        Assert.HasCount(s_order.Length + 1, reports);
        Assert.IsTrue(reports.All(static r => r.Phase == ProgressPhase.Writing && r.Unit == ProgressUnit.Parts && r.Total == 14));
        Assert.AreEqual(0L, reports[0].Completed);
        Assert.AreEqual(0.0, reports[0].Fraction);
        for (int i = 1; i < reports.Count; i++)
        {
            Assert.AreEqual((long)i, reports[i].Completed);
            Assert.AreEqual(s_order[i - 1], reports[i].CurrentItem);
            Assert.AreEqual((double)i / s_order.Length, reports[i].Fraction, 1e-9);
        }

        Assert.AreEqual(1.0, reports[^1].Fraction);
    }

    [TestMethod]
    public void Write_FailureMidSave_ReportsOnlyTheEntriesThatWereFinished()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        var reports = new List<ProgressInfo>();
        var content = new TestContent
        {
            OnWrite = static (entry, _) =>
            {
                if (entry.Name == PartName.Parse(Slide1))
                {
                    throw new InvalidOperationException("injected");
                }
            },
        };
        using OperationScope scope = NewScope(new SynchronousProgress(reports.Add), new SteppingTimeProvider());
        using var output = new MemoryStream();

        Assert.ThrowsExactly<InvalidOperationException>(() => PptxWriter.Write(output, plan, content, null, Options(), scope));

        // Slide 1 is the eighth entry: seven were finished.
        Assert.AreEqual(7L, reports[^1].Completed);
        Assert.IsLessThan(1.0, reports[^1].Fraction);
    }

    // ---- determinism --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_TwiceWithDifferentClocks_GivesIdenticalBytes()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        using OperationScope first = NewScope(time: new SteppingTimeProvider(new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.Zero)));
        using OperationScope second = NewScope(time: new SteppingTimeProvider(new DateTimeOffset(2031, 7, 8, 9, 10, 11, TimeSpan.FromHours(5))));

        using var one = new MemoryStream();
        using var two = new MemoryStream();
        PptxWriter.Write(one, plan, new TestContent(), null, Options(), first);
        PptxWriter.Write(two, PartPlan.Build(null, Deck(), PackageRelationships()), new TestContent(), null, Options(), second);

        CollectionAssert.AreEqual(one.ToArray(), two.ToArray());
    }

    [TestMethod]
    public void Save_TwiceToTwoPaths_GivesIdenticalFiles()
    {
        using var loaded = new Loaded();
        PartPlan plan = loaded.PlanWithChangedSlide2();
        using var directory = new TestTempDirectory();
        string first = directory.GetPath("first.pptx");
        string second = directory.GetPath("second.pptx");
        using OperationScope scope1 = NewScope();
        using OperationScope scope2 = NewScope();

        PptxWriter.Save(first, plan, new TestContent(), loaded.RawSource, Options(), scope1);
        PptxWriter.Save(second, loaded.PlanWithChangedSlide2(), new TestContent(), loaded.RawSource, Options(), scope2);

        CollectionAssert.AreEqual(File.ReadAllBytes(first), File.ReadAllBytes(second));
    }

    [TestMethod]
    public void Write_ZipTimestampOfTheOptions_IsTheOnlyTimeInTheArchive()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());
        using OperationScope scope = NewScope();
        var timestamp = new DateTime(2024, 5, 6, 7, 8, 10);

        using var output = new MemoryStream();
        PptxWriter.Write(output, plan, new TestContent(), null, ZipEntryOrderer.CreateWriteOptions(timestamp), scope);

        using var archive = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        Assert.IsTrue(archive.Entries.All(e => e.LastWriteTime.DateTime == timestamp));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------

    private static ZipWriteOptions Options()
    {
        return ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1));
    }

    private static OperationScope NewScope(IProgress<ProgressInfo>? progress = null, TimeProvider? time = null, CancellationToken cancellation = default)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()), progress, time, cancellation: cancellation);
    }

    private static string PartXml(string name)
    {
        return "<p:part name=\"" + name + "\"/>";
    }

    private static byte[] ReadBytes(ZipArchive archive, string name)
    {
        using Stream stream = archive.GetEntry(name)!.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string ReadText(ZipArchive archive, string name)
    {
        return Encoding.UTF8.GetString(ReadBytes(archive, name));
    }

    private static ImmutableArray<Relationship> PackageRelationships()
    {
        return [R("rId1", "officeDocument", Main)];
    }

    private static Relationship R(string id, string type, string target)
    {
        return new Relationship(id, Odr + type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(target) };
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind);
    }

    // A master with one layout and two slides with an image each, none of them loaded.
    private static List<PartPlanEntry> Deck()
    {
        return
        [
            Entry(Main, Pml + "presentation.main+xml", PartKind.Presentation, R("rId1", "slideMaster", Master), R("rId2", "slide", Slide1), R("rId3", "slide", Slide2)),
            Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, R("rId1", "slideLayout", Layout)),
            Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, R("rId1", "slideMaster", Master)),
            Entry(Slide1, Pml + "slide+xml", PartKind.Slide, R("rId1", "slideLayout", Layout), R("rId2", "image", Image1)),
            Entry(Slide2, Pml + "slide+xml", PartKind.Slide, R("rId1", "slideLayout", Layout), R("rId2", "image", Image2)),
            Entry(Image1, "image/png", PartKind.Image),
            Entry(Image2, "image/png", PartKind.Image),
        ];
    }

    /// <summary>The content of the model: a marker per XML part, the images as blobs, and a hook that runs before a part is written.</summary>
    private sealed class TestContent : IPptxPartContent
    {
        public Dictionary<string, TestBlob> Blobs { get; } = new(StringComparer.Ordinal)
        {
            [Image1] = new TestBlob(s_image1),
            [Image2] = new TestBlob(s_image2),
        };

        public Action<PartPlanEntry, Stream>? OnWrite { get; init; }

        public List<string> Written { get; } = [];

        public List<string> BlobsOpened { get; } = [];

        public void WritePart(PartPlanEntry entry, Stream output)
        {
            Written.Add(entry.Name.Value);
            OnWrite?.Invoke(entry, output);
            output.Write(Encoding.UTF8.GetBytes(entry.Part.Source is null ? PartXml(entry.Name.Value) : Rewritten));
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            BlobsOpened.Add(entry.Name.Value);
            return Blobs[entry.Name.Value];
        }
    }

    /// <summary>A blob over an array that records the reads of its streams and can declare a wrong length.</summary>
    private sealed class TestBlob(byte[] data, long? declaredLength = null) : IBlobSource
    {
        public long Length => declaredLength ?? data.Length;

        public int Reads { get; private set; }

        public int LargestRead { get; private set; }

        public Stream OpenRead()
        {
            return new RecordingStream(this, data);
        }

        // A MemoryStream subclass reads spans through this overload (Stream.Read(Span<byte>) passes a buffer of the span's length).
        private sealed class RecordingStream(TestBlob owner, byte[] data) : MemoryStream(data, writable: false)
        {
            public override int Read(byte[] buffer, int offset, int count)
            {
                owner.Reads++;
                owner.LargestRead = Math.Max(owner.LargestRead, count);
                return base.Read(buffer, offset, count);
            }
        }
    }

    /// <summary>A clock that moves one second every time it is read, so that the progress throttle lets every report through.</summary>
    private sealed class SteppingTimeProvider(DateTimeOffset? start = null) : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow()
        {
            return (start ?? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)).AddTicks(GetTimestamp());
        }

        public override long GetTimestamp()
        {
            return Interlocked.Add(ref _ticks, TimeSpan.TicksPerSecond);
        }
    }

    /// <summary>A progress handler that runs on the reporting thread, unlike <see cref="Progress{T}"/>.</summary>
    private sealed class SynchronousProgress(Action<ProgressInfo> handler) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            handler(value);
        }
    }

    /// <summary>A source package read through the part graph (for the plan) and through the ZIP reader (for the raw entries), over one archive.</summary>
    private sealed class Loaded : IDisposable
    {
        private readonly MemoryStream _packageStream;
        private readonly MemoryStream _rawStream;
        private readonly OperationScope _scope;
        private readonly OpcPackage _package;
        private readonly ZipPackageReader _reader;
        private readonly SourcePartTracker _tracker;

        public Loaded()
        {
            byte[] bytes = SourceDeck().Build();
            _packageStream = new MemoryStream(bytes);
            _rawStream = new MemoryStream(bytes);
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
            _package = OpcPackage.Open(_packageStream, PackageReadOptions.Default, _scope);
            _reader = ZipPackageReader.Open(_rawStream, _scope);
            _tracker = SourcePartTracker.RegisterGraph(PartGraph.Build(_package, _scope));
            RawSource = new ZipRawEntrySource(_reader);
        }

        public IRawEntrySource RawSource { get; }

        // Every loaded part back under its own name, with slide 2 marked as changed by its writer.
        public PartPlan PlanWithChangedSlide2()
        {
            var parts = new List<PartPlanEntry>();
            foreach (SourcePart part in _tracker.Parts.Where(static p => p.IsReachable))
            {
                PartKind kind = PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row) ? row.Kind : PartKind.Unknown;
                var planned = new PlannedPart(part.Name, part.ContentType, part.Relationships) { Source = part.Name, ContentChanged = part.Name == PartName.Parse(Slide2) };
                parts.Add(new PartPlanEntry(planned, kind));
            }

            return PartPlan.Build(_tracker, parts, _tracker.PackageRelationships);
        }

        public void Dispose()
        {
            _tracker.Dispose();
            _reader.Dispose();
            _package.Dispose();
            _scope.Dispose();
            _rawStream.Dispose();
            _packageStream.Dispose();
        }

        private static OpcBuilder SourceDeck()
        {
            var builder = new OpcBuilder
            {
                ConfigureEntry = static spec =>
                {
                    if (!Encoding.UTF8.GetString(spec.NameBytes).EndsWith(".png", StringComparison.Ordinal))
                    {
                        spec.Method = ZipEntrySpec.MethodDeflate;
                    }
                },
            };
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            builder.AddPart(new BuilderPart(Main, Pml + "presentation.main+xml", "<x name=\"" + Main + "\"/>")
                .AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml")
                .AddRelationship(Odr + "slide", "slides/slide1.xml")
                .AddRelationship(Odr + "slide", "slides/slide2.xml"));
            builder.AddPart(new BuilderPart(Master, Pml + "slideMaster+xml", "<x name=\"" + Master + "\"/>").AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"));
            builder.AddPart(new BuilderPart(Layout, Pml + "slideLayout+xml", "<x name=\"" + Layout + "\"/>").AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml"));
            builder.AddPart(new BuilderPart(Slide1, Pml + "slide+xml", "<x name=\"" + Slide1 + "\"/>")
                .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
                .AddRelationship(Odr + "image", "../media/image1.png"));
            builder.AddPart(new BuilderPart(Slide2, Pml + "slide+xml", "<x name=\"" + Slide2 + "\"/>")
                .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
                .AddRelationship(Odr + "image", "../media/image2.png"));
            builder.AddPart(new BuilderPart(Image1, "image/png", s_image1) { Registration = OpcContentTypeRegistration.Default });
            builder.AddPart(new BuilderPart(Image2, "image/png", s_image2) { Registration = OpcContentTypeRegistration.Default });
            return builder;
        }
    }
}
