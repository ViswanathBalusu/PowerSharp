// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of saving to a variant (T21.05.02; spec 21 FR-PPTX-002, FR-PPTX-003, FR-PPTX-160): one deck is saved in all six variants and the archives
/// differ in the content type of the presentation part and in nothing else; the extension of a path chooses the variant case-insensitively and any
/// other extension fails with <see cref="UnsupportedFormatException"/>. The expected content types are the literals of the table of spec 21 section
/// 5.1, not read from <c>PptxVariants</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-002")]
[Requirement("FR-PPTX-003")]
[Requirement("FR-PPTX-160")]
public sealed class VariantSaveTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";

    private const string PptxType = Pml + "presentation.main+xml";
    private const string PptmType = "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml";
    private const string PpsxType = Pml + "slideshow.main+xml";
    private const string PpsmType = "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml";
    private const string PotxType = Pml + "template.main+xml";
    private const string PotmType = "application/vnd.ms-powerpoint.template.macroEnabled.main+xml";

    private static readonly string[] s_entries =
    [
        "[Content_Types].xml",
        "_rels/.rels",
        "ppt/_rels/presentation.xml.rels",
        "ppt/presentation.xml",
        "ppt/slideMasters/_rels/slideMaster1.xml.rels",
        "ppt/slideMasters/slideMaster1.xml",
        "ppt/slides/_rels/slide1.xml.rels",
        "ppt/slides/slide1.xml",
        "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
        "ppt/slideLayouts/slideLayout1.xml",
    ];

    private static readonly string[] s_rewrittenForVariant = ["[Content_Types].xml", "ppt/presentation.xml", "ppt/_rels/presentation.xml.rels"];

    // ---- one deck, six variants -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(DocumentFormat.Pptx, PptxType)]
    [DataRow(DocumentFormat.Pptm, PptmType)]
    [DataRow(DocumentFormat.Ppsx, PpsxType)]
    [DataRow(DocumentFormat.Ppsm, PpsmType)]
    [DataRow(DocumentFormat.Potx, PotxType)]
    [DataRow(DocumentFormat.Potm, PotmType)]
    public void Write_EachVariant_SetsTheMainContentTypeOfTheTarget(DocumentFormat target, string expected)
    {
        using ZipArchive archive = Save(target, DocumentFormat.Unknown);

        Assert.AreEqual(expected, OverrideOf(archive, Main));
        CollectionAssert.AreEqual(s_entries, archive.Entries.Select(static e => e.FullName).ToArray());
    }

    [TestMethod]
    public void Write_AllSixVariants_DifferOnlyInTheContentTypeOfThePresentationPart()
    {
        DocumentFormat[] targets = [DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm, DocumentFormat.Potx, DocumentFormat.Potm];
        string[] mainTypes = [PptxType, PptmType, PpsxType, PpsmType, PotxType, PotmType];
        using ZipArchive baseline = Save(DocumentFormat.Pptx, DocumentFormat.Unknown);

        for (int i = 0; i < targets.Length; i++)
        {
            using ZipArchive archive = Save(targets[i], DocumentFormat.Unknown);

            foreach (string name in s_entries.Where(static n => n != "[Content_Types].xml"))
            {
                CollectionAssert.AreEqual(Bytes(baseline, name), Bytes(archive, name), targets[i] + ": " + name);
            }

            Dictionary<string, string> overrides = Overrides(archive);
            Assert.AreEqual(mainTypes[i], overrides[Main]);
            Dictionary<string, string> expected = Overrides(baseline);
            expected[Main] = mainTypes[i];
            CollectionAssert.AreEquivalent(expected.ToList(), overrides.ToList(), targets[i] + ": the other content types.");
            Assert.AreEqual(PartXml(Master), Encoding.UTF8.GetString(Bytes(archive, "ppt/slideMasters/slideMaster1.xml")));
        }
    }

    [TestMethod]
    public void Write_SourceVariantSavedToAnother_RewritesOnlyWhatTheContentTypeChanges()
    {
        using var source = new Loaded();

        // Same variant: the whole archive is copied from the source.
        PartPlan same = source.Plan(ApplyTo(DocumentFormat.Pptx));
        Assert.AreEqual(0, source.Save(same).WrittenEntries);

        // Another variant: only what names the main content type is written.
        PartPlan template = source.Plan(ApplyTo(DocumentFormat.Potx));
        PptxWriteResult result = source.Save(template, out ZipArchive saved);
        using (saved)
        {
            Assert.AreEqual(s_entries.Length, result.Entries);
            // Section 6.6: the content types, the presentation part whose type changed, and its relationships part; the other seven entries are copied.
            string[] rewritten = [.. template.Order.Where(e => !template.Dirty.GetDecision(e).IsVerbatim).Select(static e => e.ItemName)];
            CollectionAssert.AreEquivalent(s_rewrittenForVariant, rewritten);
            Assert.AreEqual(3, result.WrittenEntries);
            Assert.AreEqual(s_entries.Length - 3, result.CopiedEntries);
            Assert.AreEqual(PotxType, OverrideOf(saved, Main));
            Assert.AreEqual("<x name=\"" + Slide1 + "\"/>", Encoding.UTF8.GetString(Bytes(saved, "ppt/slides/slide1.xml")));
        }

        List<PartPlanEntry> ApplyTo(DocumentFormat target)
        {
            return PptxWriter.ApplyVariant(source.Candidates(), PptxWriter.ResolveVariant(target, DocumentFormat.Pptx));
        }
    }

    [TestMethod]
    public void ApplyVariant_ChangesOnlyThePresentationPart()
    {
        List<PartPlanEntry> deck = Deck();

        List<PartPlanEntry> applied = PptxWriter.ApplyVariant(deck, PptxWriter.ResolveVariant(DocumentFormat.Ppsm, DocumentFormat.Unknown));

        Assert.HasCount(deck.Count, applied);
        for (int i = 0; i < deck.Count; i++)
        {
            if (deck[i].Kind == PartKind.Presentation)
            {
                Assert.AreEqual(PpsmType, applied[i].Part.ContentType);
                Assert.AreEqual(deck[i].Part with { ContentType = PpsmType }, applied[i].Part);
            }
            else
            {
                Assert.AreSame(deck[i], applied[i]);
            }
        }
    }

    // ---- flat OPC ---------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(DocumentFormat.Pptm, PptmType)]
    [DataRow(DocumentFormat.Potx, PotxType)]
    [DataRow(DocumentFormat.Ppsx, PpsxType)]
    public void ResolveVariant_FlatXml_KeepsTheVariantOfTheSource(DocumentFormat source, string expected)
    {
        Assert.AreEqual(expected, PptxWriter.ResolveVariant(DocumentFormat.PptxFlatXml, source).MainContentType);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Unknown)]
    [DataRow(DocumentFormat.PptxFlatXml)]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    public void ResolveVariant_FlatXmlWithoutAVariantOfTheSource_IsThePresentationVariant(DocumentFormat source)
    {
        PptxVariant variant = PptxWriter.ResolveVariant(DocumentFormat.PptxFlatXml, source);

        Assert.AreEqual(PptxType, variant.MainContentType);
        Assert.AreEqual(DocumentFormat.Pptx, variant.Format);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptm, DocumentFormat.Potx, PptmType)]
    [DataRow(DocumentFormat.Potx, DocumentFormat.Pptm, PotxType)]
    public void ResolveVariant_AVariant_IgnoresTheSource(DocumentFormat target, DocumentFormat source, string expected)
    {
        Assert.AreEqual(expected, PptxWriter.ResolveVariant(target, source).MainContentType);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Unknown)]
    public void ResolveVariant_NotInTheFamily_Throws(DocumentFormat target)
    {
        Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.ResolveVariant(target, DocumentFormat.Pptx));
    }

    // ---- the extension of a path ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("deck.pptx", DocumentFormat.Pptx)]
    [DataRow("deck.pptm", DocumentFormat.Pptm)]
    [DataRow("deck.ppsx", DocumentFormat.Ppsx)]
    [DataRow("deck.ppsm", DocumentFormat.Ppsm)]
    [DataRow("deck.potx", DocumentFormat.Potx)]
    [DataRow("deck.potm", DocumentFormat.Potm)]
    [DataRow("deck.xml", DocumentFormat.PptxFlatXml)]
    [DataRow("DECK.PPTX", DocumentFormat.Pptx)]
    [DataRow("Deck.PptM", DocumentFormat.Pptm)]
    [DataRow("dir.with.dots/deck.PoTx", DocumentFormat.Potx)]
    [DataRow("deck.v2.XML", DocumentFormat.PptxFlatXml)]
    public void ResolveTargetFormat_ExtensionOfThePath_ChoosesTheFormat(string path, DocumentFormat expected)
    {
        var sink = new RecordingDiagnosticsSink();

        Assert.AreEqual(expected, PptxWriter.ResolveTargetFormat(path, new DiagnosticsReporter(sink)));
        sink.AssertNone();
    }

    [TestMethod]
    [DataRow("deck.ppt")]
    [DataRow("deck.odp")]
    [DataRow("deck.pdf")]
    [DataRow("deck.txt")]
    [DataRow("deck.pptx.bak")]
    [DataRow("deck.pptxx")]
    [DataRow("deck")]
    [DataRow("deck.")]
    [DataRow("dir.pptx/deck")]
    public void ResolveTargetFormat_OtherExtension_ThrowsUnsupportedFormatAndReports(string path)
    {
        var sink = new RecordingDiagnosticsSink();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => PptxWriter.ResolveTargetFormat(path, new DiagnosticsReporter(sink)));

        Assert.AreEqual("PSA2102", exception.Code.Value);
        Assert.AreEqual("PSA2102", sink.Only("PSA2102").Code.Value);
        Assert.Contains(Path.GetFileName(path), exception.Message);
    }

    [TestMethod]
    public void ResolveTargetFormat_ExtensionWithControlCharacters_IsEscapedInTheMessage()
    {
        var sink = new RecordingDiagnosticsSink();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => PptxWriter.ResolveTargetFormat("deck.p\u0007\nx", new DiagnosticsReporter(sink)));

        Assert.IsFalse(exception.Message.Any(static c => char.IsControl(c)));
    }

    [TestMethod]
    public void ResolveTargetFormat_InvalidArguments_Throw()
    {
        var reporter = new DiagnosticsReporter(new RecordingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.ResolveTargetFormat(null!, reporter));
        Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.ResolveTargetFormat(" ", reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.ResolveTargetFormat("deck.pptx", null!));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------

    private static ZipArchive Save(DocumentFormat target, DocumentFormat source)
    {
        PptxVariant variant = PptxWriter.ResolveVariant(target, source);
        var plan = PartPlan.Build(null, PptxWriter.ApplyVariant(Deck(), variant), [R("rId1", "officeDocument", Main)]);
        using OperationScope scope = NewScope();
        var output = new MemoryStream();
        PptxWriter.Write(output, plan, new TestContent(), null, Options(), scope);
        return new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
    }

    private static ZipWriteOptions Options()
    {
        return ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1));
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
    }

    private static byte[] Bytes(ZipArchive archive, string name)
    {
        using Stream stream = archive.GetEntry(name)!.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static Dictionary<string, string> Overrides(ZipArchive archive)
    {
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        var document = XDocument.Parse(Encoding.UTF8.GetString(Bytes(archive, "[Content_Types].xml")));
        return document.Root!.Elements(types + "Override").ToDictionary(static e => (string)e.Attribute("PartName")!, static e => (string)e.Attribute("ContentType")!);
    }

    private static string OverrideOf(ZipArchive archive, string partName)
    {
        return Overrides(archive)[partName];
    }

    private static string PartXml(string name)
    {
        return "<p:part name=\"" + name + "\"/>";
    }

    private static Relationship R(string id, string type, string target)
    {
        return new Relationship(id, Odr + type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(target) };
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind);
    }

    // A master with one layout and one slide, with the presentation part as a plain presentation, whatever the variant of the save.
    private static List<PartPlanEntry> Deck()
    {
        return
        [
            Entry(Main, PptxType, PartKind.Presentation, R("rId1", "slideMaster", Master), R("rId2", "slide", Slide1)),
            Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, R("rId1", "slideLayout", Layout)),
            Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, R("rId1", "slideMaster", Master)),
            Entry(Slide1, Pml + "slide+xml", PartKind.Slide, R("rId1", "slideLayout", Layout)),
        ];
    }

    private sealed class TestContent : IPptxPartContent
    {
        public void WritePart(PartPlanEntry entry, Stream output)
        {
            output.Write(Encoding.UTF8.GetBytes(PartXml(entry.Name.Value)));
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            throw new InvalidOperationException("The deck has no blob part.");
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
        private readonly IRawEntrySource _raw;

        public Loaded()
        {
            byte[] bytes = SourceDeck().Build();
            _packageStream = new MemoryStream(bytes);
            _rawStream = new MemoryStream(bytes);
            _scope = NewScope();
            _package = OpcPackage.Open(_packageStream, PackageReadOptions.Default, _scope);
            _reader = ZipPackageReader.Open(_rawStream, _scope);
            _tracker = SourcePartTracker.RegisterGraph(PartGraph.Build(_package, _scope));
            _raw = new ZipRawEntrySource(_reader);
        }

        // Every loaded part back under its own name, as the model would hand it to the writer, unchanged.
        public List<PartPlanEntry> Candidates()
        {
            var parts = new List<PartPlanEntry>();
            foreach (SourcePart part in _tracker.Parts.Where(static p => p.IsReachable))
            {
                PartKind kind = PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row) ? row.Kind : PartKind.Unknown;
                parts.Add(new PartPlanEntry(new PlannedPart(part.Name, part.ContentType, part.Relationships) { Source = part.Name }, kind));
            }

            return parts;
        }

        public PartPlan Plan(List<PartPlanEntry> candidates)
        {
            return PartPlan.Build(_tracker, candidates, _tracker.PackageRelationships);
        }

        public PptxWriteResult Save(PartPlan plan)
        {
            PptxWriteResult result = Save(plan, out ZipArchive archive);
            archive.Dispose();
            return result;
        }

        public PptxWriteResult Save(PartPlan plan, out ZipArchive archive)
        {
            using OperationScope scope = NewScope();
            var output = new MemoryStream();
            PptxWriteResult result = PptxWriter.Write(output, plan, new TestContent(), _raw, Options(), scope);
            archive = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
            return result;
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
            var builder = new OpcBuilder { ConfigureEntry = static spec => spec.Method = ZipEntrySpec.MethodDeflate };
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            builder.AddPart(new BuilderPart(Main, PptxType, "<x name=\"" + Main + "\"/>")
                .AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml")
                .AddRelationship(Odr + "slide", "slides/slide1.xml"));
            builder.AddPart(new BuilderPart(Master, Pml + "slideMaster+xml", "<x name=\"" + Master + "\"/>").AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"));
            builder.AddPart(new BuilderPart(Layout, Pml + "slideLayout+xml", "<x name=\"" + Layout + "\"/>").AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml"));
            builder.AddPart(new BuilderPart(Slide1, Pml + "slide+xml", "<x name=\"" + Slide1 + "\"/>").AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"));
            return builder;
        }
    }
}
