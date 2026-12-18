// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the source side of a verbatim copy (T21.02.09; spec 06 FR-PKG-067, spec 21 FR-PPTX-067, TR-PPTX-006): <see cref="ZipPackageReader.OpenRawEntry"/> is
/// the public raw-entry opener, <see cref="ZipRawEntrySource"/> is the <see cref="IRawEntrySource"/> of the loader over it, and a save that copies the
/// entries that the planner keeps leaves their compressed bytes, method, CRC-32 and sizes as the source has them. The source archives are built with the
/// independent <see cref="OpcBuilder"/> and <see cref="ZipBuilder"/>; the expected methods are what the builder is told to write, and the CRC-32 is computed
/// here with a plain bitwise implementation of the polynomial of ISO 3309.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-067")]
[Requirement("FR-PPTX-067")]
[Requirement("TR-PPTX-006")]
public sealed class VerbatimCopyTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";
    private const string Image = "/ppt/media/image1.png";
    private const string Rewritten = "<rewritten/>";

    private static readonly string[] s_rewrittenEntries = ["ppt/slides/_rels/slide2.xml.rels", "ppt/slides/slide2.xml"];

    private static readonly byte[] s_image = [.. Enumerable.Range(0, 3000).Select(static i => (byte)(i % 7 * 31))];

    // ---- the public opener ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void OpenRawEntry_DeflatedAndStoredEntries_DescribeTheCentralDirectoryAndGiveTheCompressedBytes()
    {
        byte[] text = Text("alpha", 4000);
        using var source = new SourceArchive(new ZipBuilder().Add(new ZipEntrySpec("ppt/a.xml", text) { Method = ZipEntrySpec.MethodDeflate }).Add("ppt/b.bin", s_image).Build());

        using RawZipEntry deflated = source.Reader.OpenRawEntry(source.Entry("ppt/a.xml"));
        using RawZipEntry stored = source.Reader.OpenRawEntry(source.Entry("ppt/b.bin"));

        Assert.AreEqual("ppt/a.xml", deflated.Name);
        Assert.AreEqual((ushort)8, deflated.Method);
        Assert.AreEqual(Crc32(text), deflated.Crc32);
        Assert.AreEqual(text.Length, deflated.UncompressedSize);
        byte[] compressed = ReadAll(deflated.Data);
        Assert.AreEqual(compressed.Length, deflated.CompressedSize);
        Assert.IsLessThan(text.Length, compressed.Length, "A repetitive text is compressed.");
        CollectionAssert.AreEqual(text, Inflate(compressed));

        Assert.AreEqual((ushort)0, stored.Method);
        Assert.AreEqual(Crc32(s_image), stored.Crc32);
        CollectionAssert.AreEqual(s_image, ReadAll(stored.Data));
    }

    [TestMethod]
    public void OpenRawEntry_InvalidEntries_Throw()
    {
        using var source = new SourceArchive(new ZipBuilder().Add("ppt/a.xml", Text("a", 10)).Add("ppt/", []).Build());

        Assert.ThrowsExactly<ArgumentNullException>(() => source.Reader.OpenRawEntry(null!));
        Assert.ThrowsExactly<ArgumentException>(() => source.Reader.OpenRawEntry(source.Entry("ppt/")), "A folder item has no bytes to copy.");
    }

    [TestMethod]
    public void OpenRawEntry_ReaderDisposed_Throws()
    {
        var source = new SourceArchive(new ZipBuilder().Add("ppt/a.xml", Text("a", 10)).Build());
        ZipPackageEntry entry = source.Entry("ppt/a.xml");
        source.Reader.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => source.Reader.OpenRawEntry(entry));
        source.Dispose();
    }

    // ---- the loader's source ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ZipRawEntrySource_FindsAnEntryIgnoringTheCaseOfAsciiLetters()
    {
        byte[] text = Text("case", 500);
        using var source = new SourceArchive(new ZipBuilder().Add(new ZipEntrySpec("PPT/Slides/Slide1.XML", text) { Method = ZipEntrySpec.MethodDeflate }).Build());
        var entries = new ZipRawEntrySource(source.Reader);

        using RawZipEntry raw = entries.OpenRawEntry("ppt/slides/slide1.xml");

        Assert.AreEqual("PPT/Slides/Slide1.XML", raw.Name, "The raw entry carries the name the source spells.");
        Assert.AreEqual((ushort)8, raw.Method);
        CollectionAssert.AreEqual(text, Inflate(ReadAll(raw.Data)));
    }

    [TestMethod]
    public void ZipRawEntrySource_DoesNotFoldNonAsciiLetters()
    {
        using var source = new SourceArchive(new ZipBuilder().Add("ppt/\u00E9.xml", Text("e", 10)).Build());
        var entries = new ZipRawEntrySource(source.Reader);

        using (RawZipEntry exact = entries.OpenRawEntry("ppt/\u00E9.xml"))
        {
            Assert.AreEqual("ppt/\u00E9.xml", exact.Name);
        }

        Assert.ThrowsExactly<ArgumentException>(() => entries.OpenRawEntry("ppt/\u00C9.xml"));
    }

    [TestMethod]
    public void ZipRawEntrySource_MissingFolderOrDuplicateEntries_AreNotOffered()
    {
        byte[] first = Text("first", 100);
        byte[] second = Text("second", 100);
        using var source = new SourceArchive(new ZipBuilder().Add("ppt/", []).Add("ppt/a.xml", first).Add("PPT/A.xml", second).Build());
        var entries = new ZipRawEntrySource(source.Reader);

        Assert.ThrowsExactly<ArgumentException>(() => entries.OpenRawEntry("ppt/missing.xml"));
        Assert.ThrowsExactly<ArgumentException>(() => entries.OpenRawEntry("ppt/"));
        Assert.ThrowsExactly<ArgumentNullException>(() => entries.OpenRawEntry(null!));
        using RawZipEntry raw = entries.OpenRawEntry("ppt/a.xml");
        CollectionAssert.AreEqual(first, ReadAll(raw.Data), "The first of two entries that differ in case only is the entry of the part (the second is not readable).");
    }

    [TestMethod]
    public void ZipRawEntrySource_NullReader_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ZipRawEntrySource(null!));
    }

    // ---- a save of an edited package ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_EditedPackage_KeepsTheRawBytesMethodAndCrcOfEveryUnchangedEntry()
    {
        using Session session = new(Deck());
        (_, _, TestNode slide2) = session.AttachModel();
        slide2.Value = 5;
        DirtyPartPlan plan = session.PlanUnchanged();
        ImmutableArray<ZipEntryPlan> order = session.Order(plan);

        byte[] saved = session.Save(plan, order);

        // Dirty: slide 2 and its relationships part. Everything else of the 2 + 6 + 5 entries (content types, package relationships, six parts and
        // the five relationships parts) is copied.
        Assert.AreEqual(13, order.Length);
        var rewritten = new List<string>();
        using var output = new SourceArchive(saved);
        foreach (ZipEntryPlan entry in order)
        {
            ZipPackageEntry after = output.Entry(entry.ItemName);
            using RawZipEntry copy = output.Reader.OpenRawEntry(after);
            if (plan.GetDecision(entry).IsVerbatim)
            {
                using RawZipEntry original = session.Source.Reader.OpenRawEntry(session.Source.Entry(entry.ItemName));
                AssertSameRawEntry(original, copy, entry.ItemName);
            }
            else
            {
                rewritten.Add(entry.ItemName);
                Assert.AreEqual(Rewritten, Encoding.UTF8.GetString(Inflate(ReadAll(copy.Data), copy.Method)), entry.ItemName);
            }
        }

        CollectionAssert.AreEqual(s_rewrittenEntries, rewritten.Order(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void Save_EditedPackage_UnchangedEntriesKeepTheMethodsThatTheSourceWroteAndAVerifiableCrc()
    {
        using Session session = new(Deck());
        (_, _, TestNode slide2) = session.AttachModel();
        slide2.Value = 5;
        DirtyPartPlan plan = session.PlanUnchanged();

        byte[] saved = session.Save(plan, session.Order(plan));

        using var output = new SourceArchive(saved);
        using RawZipEntry slide = output.Reader.OpenRawEntry(output.Entry("ppt/slides/slide1.xml"));
        using RawZipEntry image = output.Reader.OpenRawEntry(output.Entry("ppt/media/image1.png"));
        Assert.AreEqual((ushort)8, slide.Method, "The source deflated its XML parts.");
        Assert.AreEqual((ushort)0, image.Method, "The source stored its image.");
        Assert.AreEqual(Crc32(Encoding.UTF8.GetBytes(SlideXml("/ppt/slides/slide1.xml"))), slide.Crc32);
        Assert.AreEqual(Crc32(s_image), image.Crc32);
        Assert.AreEqual(s_image.Length, image.CompressedSize);
        Assert.AreEqual(s_image.Length, image.UncompressedSize);
        CollectionAssert.AreEqual(s_image, ReadAll(image.Data));
    }

    [TestMethod]
    public void Save_UnchangedPackage_CopiesEveryEntryAndTheArchiveKeepsTheRawBytes()
    {
        using Session session = new(Deck());
        DirtyPartPlan plan = session.PlanUnchanged();
        ImmutableArray<ZipEntryPlan> order = session.Order(plan);

        byte[] saved = session.Save(plan, order);

        Assert.IsTrue(order.All(entry => plan.GetDecision(entry).IsVerbatim));
        using var output = new SourceArchive(saved);
        Assert.AreEqual(order.Length, output.Reader.Entries.Count);
        foreach (ZipEntryPlan entry in order)
        {
            using RawZipEntry original = session.Source.Reader.OpenRawEntry(session.Source.Entry(entry.ItemName));
            using RawZipEntry copy = output.Reader.OpenRawEntry(output.Entry(entry.ItemName));
            AssertSameRawEntry(original, copy, entry.ItemName);
        }
    }

    [TestMethod]
    public void Save_ForceRewrite_CopiesNothing()
    {
        using Session session = new(Deck());
        DirtyPartPlan plan = session.Plan(session.UnchangedParts(), new DirtyPartPlanOptions(ForceRewrite: true));

        byte[] saved = session.Save(plan, session.Order(plan));

        using var output = new SourceArchive(saved);
        foreach (ZipPackageEntry entry in output.Reader.Entries)
        {
            using RawZipEntry raw = output.Reader.OpenRawEntry(entry);
            Assert.AreEqual(Rewritten, Encoding.UTF8.GetString(Inflate(ReadAll(raw.Data), raw.Method)), entry.Name);
        }
    }

    [TestMethod]
    public void Save_RenamedUnchangedPart_IsCopiedUnderItsNewName()
    {
        using Session session = new(Deck());
        List<PlannedPart> parts = session.UnchangedParts();
        int index = parts.FindIndex(static p => p.Name == PartName.Parse(Slide1));
        var renamed = PartName.Parse("/ppt/slides/slide7.xml");
        parts[index] = parts[index] with { Name = renamed };
        // The presentation part names the slide in its relationships, so it is rewritten with the new target; the slide itself is copied.
        int main = parts.FindIndex(static p => p.Name == PartName.Parse(Main));
        parts[main] = parts[main] with { Relationships = [.. parts[main].Relationships.Select(r => r.ResolvedTarget == PartName.Parse(Slide1) ? r with { Target = "slides/slide7.xml", ResolvedTarget = renamed } : r)] };
        DirtyPartPlan plan = session.Plan(parts);
        Assert.IsTrue(plan.TryGetPart(renamed, out PartDecision? decision));
        Assert.AreEqual("ppt/slides/slide1.xml", decision!.Content.SourceItemName);

        var entry = new ZipEntryPlan("ppt/slides/slide7.xml", ZipEntryKind.Part, renamed);
        using var output = new MemoryStream();
        using (var zip = new DeterministicZipWriter(output, ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1)), session.Scope))
        {
            Assert.IsTrue(VerbatimCopier.TryCopy(zip, session.RawSource, plan, entry));
            zip.Finish();
        }

        using var saved = new SourceArchive(output.ToArray());
        using RawZipEntry original = session.Source.Reader.OpenRawEntry(session.Source.Entry("ppt/slides/slide1.xml"));
        using RawZipEntry copy = saved.Reader.OpenRawEntry(saved.Entry("ppt/slides/slide7.xml"));
        AssertSameRawEntry(original, copy, "ppt/slides/slide7.xml");
    }

    [TestMethod]
    public void Copy_SourceEntryWithAWrongCrc_FailsWithPs0606AndWritesNothing()
    {
        byte[] text = Text("bad", 1000);
        using var source = new SourceArchive(new ZipBuilder().Add(new ZipEntrySpec("ppt/bad.xml", text) { Method = ZipEntrySpec.MethodDeflate, Crc32 = 0x0BADC0DE }).Build());
        var entries = new ZipRawEntrySource(source.Reader);
        using var output = new MemoryStream();
        using var zip = new DeterministicZipWriter(output, ZipWriteOptions.Default, source.Scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => VerbatimCopier.Copy(zip, entries, "ppt/bad.xml", "ppt/bad.xml"));

        Assert.AreEqual("PS0606", exception.Code.Value);
        Assert.AreEqual(0, zip.EntryCount);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------

    private static void AssertSameRawEntry(RawZipEntry original, RawZipEntry copy, string message)
    {
        Assert.AreEqual(original.Method, copy.Method, message);
        Assert.AreEqual(original.Crc32, copy.Crc32, message);
        Assert.AreEqual(original.CompressedSize, copy.CompressedSize, message);
        Assert.AreEqual(original.UncompressedSize, copy.UncompressedSize, message);
        CollectionAssert.AreEqual(ReadAll(original.Data), ReadAll(copy.Data), message);
    }

    private static byte[] Text(string word, int length)
    {
        var builder = new StringBuilder();
        while (builder.Length < length)
        {
            builder.Append(word).Append(' ');
        }

        return Encoding.UTF8.GetBytes(builder.ToString(0, length));
    }

    private static string SlideXml(string name)
    {
        return "<p:sld name=\"" + name + "\">" + string.Concat(Enumerable.Repeat("<p:txBody>text of " + name + "</p:txBody>", 40)) + "</p:sld>";
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static byte[] Inflate(byte[] compressed, ushort method = 8)
    {
        if (method == 0)
        {
            return compressed;
        }

        using var input = new MemoryStream(compressed);
        using var inflate = new DeflateStream(input, CompressionMode.Decompress);
        return ReadAll(inflate);
    }

    // CRC-32 of ISO 3309 (reflected polynomial 0xEDB88320), bit by bit.
    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    private static OpcBuilder Deck()
    {
        var builder = new OpcBuilder
        {
            // XML items are deflated, the image is stored; the builder compresses when it is told the method.
            ConfigureEntry = static spec =>
            {
                if (!Encoding.UTF8.GetString(spec.NameBytes).EndsWith(".png", StringComparison.Ordinal))
                {
                    spec.Method = ZipEntrySpec.MethodDeflate;
                }
            },
        };
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(Main, Pml + "presentation.main+xml", SlideXml(Main))
            .AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml")
            .AddRelationship(Odr + "slide", "slides/slide1.xml")
            .AddRelationship(Odr + "slide", "slides/slide2.xml"));
        builder.AddPart(new BuilderPart(Master, Pml + "slideMaster+xml", SlideXml(Master))
            .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"));
        builder.AddPart(new BuilderPart(Layout, Pml + "slideLayout+xml", SlideXml(Layout)).AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml"));
        builder.AddPart(new BuilderPart(Slide1, Pml + "slide+xml", SlideXml(Slide1))
            .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
            .AddRelationship(Odr + "image", "../media/image1.png"));
        builder.AddPart(new BuilderPart(Slide2, Pml + "slide+xml", SlideXml(Slide2)).AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"));
        builder.AddPart(new BuilderPart(Image, "image/png", s_image) { Registration = OpcContentTypeRegistration.Default });
        return builder;
    }

    /// <summary>An archive opened with the public reader of the packaging layer, over its own copy of the bytes.</summary>
    private sealed class SourceArchive : IDisposable
    {
        private readonly MemoryStream _stream;

        public SourceArchive(byte[] bytes)
        {
            _stream = new MemoryStream(bytes);
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
            Reader = ZipPackageReader.Open(_stream, Scope);
        }

        public OperationScope Scope { get; }

        public ZipPackageReader Reader { get; }

        public ZipPackageEntry Entry(string name)
        {
            // Not TryGetEntry, which lists only readable entries: a test asks for a folder item too.
            return Reader.Entries.First(e => e.Name == name);
        }

        public void Dispose()
        {
            Reader.Dispose();
            Scope.Dispose();
            _stream.Dispose();
        }
    }

    /// <summary>A package that is read through the part graph (for the plan) and through the zip reader (for the raw bytes), over two views of one archive.</summary>
    private sealed class Session : IDisposable
    {
        private readonly MemoryStream _package;

        public Session(OpcBuilder builder)
        {
            byte[] bytes = builder.Build();
            _package = new MemoryStream(bytes);
            Source = new SourceArchive(bytes);
            Scope = Source.Scope;
            Package = OpcPackage.Open(_package, PackageReadOptions.Default, Scope);
            Tracker = SourcePartTracker.RegisterGraph(PartGraph.Build(Package, Scope));
            RawSource = new ZipRawEntrySource(Source.Reader);
        }

        public SourceArchive Source { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public SourcePartTracker Tracker { get; }

        public IRawEntrySource RawSource { get; }

        // A model as a reader builds it: two slide nodes in a presentation-level list, registered with their parts, with the tracker attached last.
        public (Presentation Presentation, TestNode Slide1, TestNode Slide2) AttachModel()
        {
            var presentation = new Presentation();
            var slides = new TestNodeCollection(presentation);
            TestNode slide1 = slides.Add(new TestNode("slide1"));
            TestNode slide2 = slides.Add(new TestNode("slide2"));
            Tracker.Register(slide1, PartName.Parse(VerbatimCopyTests.Slide1));
            Tracker.Register(slide2, PartName.Parse(VerbatimCopyTests.Slide2));
            Tracker.Attach(presentation);
            return (presentation, slide1, slide2);
        }

        public List<PlannedPart> UnchangedParts()
        {
            return [.. Tracker.Parts.Where(static p => p.IsReachable).Select(static p => new PlannedPart(p.Name, p.ContentType, p.Relationships) { Source = p.Name })];
        }

        public DirtyPartPlan PlanUnchanged()
        {
            return Plan(UnchangedParts());
        }

        public DirtyPartPlan Plan(List<PlannedPart> parts, DirtyPartPlanOptions options = default)
        {
            return DirtyPartPlanner.Plan(Tracker, parts, Tracker.PackageRelationships, options);
        }

        public ImmutableArray<ZipEntryPlan> Order(DirtyPartPlan plan)
        {
            var parts = new List<ZipOrderPart>();
            foreach (PartDecision decision in plan.Parts)
            {
                ImmutableArray<PartName> targets = [.. RelationshipPartWriter.Sort(decision.Part.Relationships)
                    .Where(static r => r.TargetMode == TargetMode.Internal && r.ResolvedTarget.HasValue)
                    .Select(static r => r.ResolvedTarget!.Value)];
                parts.Add(new ZipOrderPart(decision.Part.Name, targets, !decision.Part.Relationships.IsEmpty));
            }

            PartName[] packageTargets = [.. Tracker.PackageRelationships.Select(static r => r.ResolvedTarget!.Value)];
            return ZipEntryOrderer.Order(Tracker.MainPart, packageTargets, hasPackageRelationships: true, parts);
        }

        // The writer of a save in miniature: copy what the plan keeps, write a marker for the rest.
        public byte[] Save(DirtyPartPlan plan, ImmutableArray<ZipEntryPlan> order)
        {
            using var output = new MemoryStream();
            using (var zip = new DeterministicZipWriter(output, ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1)), Scope))
            {
                foreach (ZipEntryPlan entry in order)
                {
                    if (!VerbatimCopier.TryCopy(zip, RawSource, plan, entry))
                    {
                        using Stream stream = zip.CreateEntry(entry.ItemName);
                        stream.Write(Encoding.UTF8.GetBytes(Rewritten));
                    }
                }

                zip.Finish();
            }

            return output.ToArray();
        }

        public void Dispose()
        {
            Tracker.Dispose();
            Package.Dispose();
            Source.Dispose();
            _package.Dispose();
        }
    }
}
