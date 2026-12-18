// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of <see cref="MacroPolicyApplier"/> (T21.05.03; spec 21 FR-PPTX-161, FR-PPTX-162, with FR-VBA-100 to FR-VBA-102): a macro-enabled deck saved
/// to a macro-free variant loses its VBA project part, its relationship and the parts that only the project led to, and reports PS3306 once; the
/// policies <c>Fail</c> of both options refuse before any plan exists; a macro-free deck saved to a macro-enabled variant gets the project, or nothing
/// when it has none. The archives are written through <see cref="PartPlan"/> and <see cref="PptxWriter"/> and read back with <see cref="ZipArchive"/>
/// of the framework; the expected content types, relationship types and names are literals of this class.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-161")]
[Requirement("FR-PPTX-162")]
public sealed class MacroPolicyTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string VbaRelationship = "http://schemas.microsoft.com/office/2006/relationships/vbaProject";
    private const string SignatureRelationship = "http://schemas.microsoft.com/office/2006/relationships/vbaProjectSignature";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string VbaName = "/ppt/vbaProject.bin";
    private const string SignatureName = "/ppt/vbaProjectSignature.bin";
    private const string PptxType = Pml + "presentation.main+xml";
    private const string PptmType = "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml";
    private const string Source = "Attribute VB_Name = \"Module1\"\r\nSub Hello()\r\nEnd Sub\r\n";

    private static readonly string[] s_ps3306 = ["PS3306"];
    private static readonly string[] s_withoutProject =
    [
        "[Content_Types].xml",
        "_rels/.rels",
        "ppt/_rels/presentation.xml.rels",
        "ppt/presentation.xml",
        "ppt/slideMasters/_rels/slideMaster1.xml.rels",
        "ppt/slideMasters/slideMaster1.xml",
        "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
        "ppt/slideLayouts/slideLayout1.xml",
    ];

    private static readonly XNamespace s_types = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace s_rels = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly Guid s_seed = new("5d0e7b1c-93a4-4f68-b2c1-0a8e47d6f315");

    // ---- PPTM to PPTX (FR-PPTX-161) ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptx, PptxType)]
    [DataRow(DocumentFormat.Ppsx, Pml + "slideshow.main+xml")]
    [DataRow(DocumentFormat.Potx, Pml + "template.main+xml")]
    public void Apply_MacroEnabledDeckToMacroFreeVariant_DropsTheProjectItsRelationshipAndItsSignatureAndReportsOnce(DocumentFormat target, string mainType)
    {
        List<PartPlanEntry> deck = LoadedMacroDeck();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroPolicyResult result = MacroPolicyApplier.Apply(deck, Variant(target), NewProject(), new SaveOptions(), scope);
        PartPlan plan = BuildPlan(result);
        ZipArchive archive = Write(plan, result, scope);

        Assert.AreEqual(VbaPartOutcome.Dropped, result.Outcome);
        Assert.IsNull(result.Content);
        CollectionAssert.AreEqual(s_withoutProject, archive.Entries.Select(static e => e.FullName).ToArray());
        var types = XDocument.Parse(ReadText(archive, "[Content_Types].xml"));
        Assert.AreEqual(mainType, ContentTypeOf(types, Main));
        Assert.IsFalse(types.Root!.Descendants().Any(static e => ((string?)e.Attribute("PartName"))?.Contains("vba", StringComparison.OrdinalIgnoreCase) == true));
        Assert.IsFalse(types.Root.Descendants().Any(static e => ((string?)e.Attribute("ContentType"))?.Contains("vbaProject", StringComparison.Ordinal) == true));
        XElement[] relationships = [.. XDocument.Parse(ReadText(archive, "ppt/_rels/presentation.xml.rels")).Root!.Elements(s_rels + "Relationship")];
        Assert.AreEqual("rId1", (string)relationships.Single().Attribute("Id")!, "only the master relationship is left");
        Assert.AreEqual(Odr + "slideMaster", (string)relationships.Single().Attribute("Type")!);
        CollectionAssert.AreEqual(new[] { PartName.Parse(SignatureName) }, plan.DroppedParts.ToArray(), "the signature was reachable only through the project");
        CollectionAssert.AreEqual(s_ps3306, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
        Assert.AreEqual(VbaName, sink.Diagnostics.Single().Location!.PartName);
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.Value == "PS2115"));
        archive.Dispose();
    }

    [TestMethod]
    public void Apply_DroppedProject_LeavesTheListThatWasPassedAndTheModelAlone()
    {
        List<PartPlanEntry> deck = LoadedMacroDeck();
        PartPlanEntry[] before = [.. deck];
        VbaProject project = NewProject();
        using OperationScope scope = NewScope(out _);

        _ = MacroPolicyApplier.Apply(deck, Variant(DocumentFormat.Pptx), project, new SaveOptions(), scope);

        CollectionAssert.AreEqual(before, deck.ToArray());
        Assert.AreEqual(PptmType, deck[0].Part.ContentType);
        Assert.AreEqual(1, project.Modules.Count);
    }

    [TestMethod]
    public void Apply_DroppedProjectWithoutAnyVbaCandidate_StillRemovesTheRelationship()
    {
        // A relationship that names a project part the writer never planned: the plan would drop it later, but the file must not name the project either way.
        var deck = LoadedMacroDeck().Where(static e => e.Kind != PartKind.VbaProject).ToList();
        using OperationScope scope = NewScope(out _);

        MacroPolicyResult result = MacroPolicyApplier.Apply(deck, Variant(DocumentFormat.Pptx), NewProject(), new SaveOptions(), scope);

        PartPlanEntry main = result.Candidates.Single(static e => e.Kind == PartKind.Presentation);
        Assert.IsFalse(main.Part.Relationships.Any(static r => r.Type == VbaRelationship));
        Assert.AreEqual(PptxType, main.Part.ContentType);
    }

    // ---- Fail (FR-PPTX-161) ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Potx)]
    public void Apply_FailOfTheVbaOption_ThrowsFeatureNotSupportedWithPs3306AndNoOtherCode(DocumentFormat target)
    {
        var options = new SaveOptions { Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } };

        AssertRefused(target, options);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Potx)]
    public void Apply_FailOfThePptxMacrosOption_ThrowsFeatureNotSupportedWithPs3306AndNoOtherCode(DocumentFormat target)
    {
        var options = new SaveOptions { Pptx = new PptxSaveOptions { Macros = MacroPolicy.Fail } };

        AssertRefused(target, options);
    }

    [TestMethod]
    public void Apply_FailWithoutAProject_SavesNormally()
    {
        var options = new SaveOptions { Pptx = new PptxSaveOptions { Macros = MacroPolicy.Fail }, Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } };
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroPolicyResult result = MacroPolicyApplier.Apply(MacroFreeDeck(), Variant(DocumentFormat.Pptx), null, options, scope);

        Assert.AreEqual(VbaPartOutcome.NoProject, result.Outcome);
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ---- PPTX to PPTM (FR-PPTX-162, FR-VBA-102) ----

    [TestMethod]
    public void Apply_MacroFreeDeckWithAProjectToPptm_WritesTheProjectItsContentTypeAndItsRelationship()
    {
        VbaProject project = NewProject();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroPolicyResult result = MacroPolicyApplier.Apply(MacroFreeDeck(), Variant(DocumentFormat.Pptm), project, new SaveOptions(), scope);
        ZipArchive archive = Write(BuildPlan(result), result, scope);

        Assert.AreEqual(VbaPartOutcome.Emitted, result.Outcome);
        var types = XDocument.Parse(ReadText(archive, "[Content_Types].xml"));
        Assert.AreEqual(PptmType, ContentTypeOf(types, Main));
        Assert.AreEqual("application/vnd.ms-office.vbaProject", ContentTypeOf(types, VbaName));
        XElement vba = XDocument.Parse(ReadText(archive, "ppt/_rels/presentation.xml.rels")).Root!.Elements(s_rels + "Relationship")
            .Single(static e => (string)e.Attribute("Type")! == VbaRelationship);
        Assert.AreEqual("vbaProject.bin", (string)vba.Attribute("Target")!);
        Assert.AreEqual("rId2", (string)vba.Attribute("Id")!, "the master has rId1");
        byte[] written = ReadBytes(archive, "ppt/vbaProject.bin");
        Assert.AreEqual("Module1", VbaProject.FromBinary(written).Modules.Single().Name);
        Assert.AreEqual(Source, VbaProject.FromBinary(written).Modules.Single().SourceCode);
        Assert.IsEmpty(sink.Diagnostics);
        archive.Dispose();
    }

    [TestMethod]
    [DataRow(VbaRemovalPolicy.RemoveWithWarning, MacroPolicy.DropWithWarning)]
    [DataRow(VbaRemovalPolicy.Fail, MacroPolicy.Fail)]
    public void Apply_MacroEnabledTargetKeepsTheProjectWhateverThePolicy(VbaRemovalPolicy vba, MacroPolicy macros)
    {
        var options = new SaveOptions { Vba = new VbaWriteOptions { OnMacroFreeFormat = vba }, Pptx = new PptxSaveOptions { Macros = macros } };
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroPolicyResult result = MacroPolicyApplier.Apply(LoadedMacroDeck(), Variant(DocumentFormat.Pptm), NewProject(), options, scope);

        Assert.AreEqual(VbaPartOutcome.Emitted, result.Outcome);
        Assert.IsEmpty(sink.Diagnostics);
        Assert.IsNull(result.Hyperlinks);
    }

    [TestMethod]
    public void Apply_ProjectOfTheSource_TakesThePlaceOfTheSourcesCandidateAndKeepsTheRelationshipId()
    {
        List<PartPlanEntry> deck = LoadedMacroDeck();
        using OperationScope scope = NewScope(out _);

        MacroPolicyResult result = MacroPolicyApplier.Apply(deck, Variant(DocumentFormat.Potm), NewProject(), new SaveOptions(), scope, sourcePart: PartName.Parse(VbaName));

        Assert.AreEqual(deck.Count, result.Candidates.Count);
        int index = result.Candidates.FindIndex(static e => e.Kind == PartKind.VbaProject);
        Assert.AreEqual(deck.FindIndex(static e => e.Kind == PartKind.VbaProject), index, "same place in the list");
        Assert.AreSame(result.Vba.Entry, result.Candidates[index]);
        Assert.AreEqual(PartName.Parse(VbaName), result.Candidates[index].Part.Source);
        PartPlanEntry main = result.Candidates.Single(static e => e.Kind == PartKind.Presentation);
        Assert.AreEqual("application/vnd.ms-powerpoint.template.macroEnabled.main+xml", main.Part.ContentType);
        Assert.AreEqual("rId2", main.Part.Relationships.Single(static r => r.Type == VbaRelationship).Id);
    }

    [TestMethod]
    public void Apply_PptmWithoutAProjectToPptm_SavesNormallyWithNeitherPartNorRelationship()
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroPolicyResult result = MacroPolicyApplier.Apply(LoadedMacroDeck(), Variant(DocumentFormat.Pptm), null, new SaveOptions(), scope);
        ZipArchive archive = Write(BuildPlan(result), result, scope);

        Assert.AreEqual(VbaPartOutcome.NoProject, result.Outcome);
        CollectionAssert.AreEqual(s_withoutProject, archive.Entries.Select(static e => e.FullName).ToArray());
        Assert.AreEqual(PptmType, ContentTypeOf(XDocument.Parse(ReadText(archive, "[Content_Types].xml")), Main));
        Assert.IsFalse(XDocument.Parse(ReadText(archive, "ppt/_rels/presentation.xml.rels")).Root!.Elements(s_rels + "Relationship").Any(static e => (string)e.Attribute("Type")! == VbaRelationship));
        Assert.IsEmpty(sink.Diagnostics, "FR-PPTX-162: a macro-enabled variant without a project is allowed, and nothing is reported");
        archive.Dispose();
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Pptm)]
    public void Apply_MacroFreeDeckWithoutAProject_OnlyChangesTheMainContentType(DocumentFormat target)
    {
        List<PartPlanEntry> deck = MacroFreeDeck();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroPolicyResult result = MacroPolicyApplier.Apply(deck, Variant(target), null, new SaveOptions(), scope);

        Assert.HasCount(deck.Count, result.Candidates);
        for (int i = 0; i < deck.Count; i++)
        {
            if (deck[i].Kind == PartKind.Presentation)
            {
                Assert.AreEqual(target == DocumentFormat.Pptm ? PptmType : PptxType, result.Candidates[i].Part.ContentType);
                CollectionAssert.AreEqual(deck[i].Part.Relationships.ToArray(), result.Candidates[i].Part.Relationships.ToArray());
            }
            else
            {
                Assert.AreSame(deck[i], result.Candidates[i]);
            }
        }

        Assert.IsEmpty(sink.Diagnostics);
    }

    // ---- ActiveX and hyperlinks ----

    [TestMethod]
    public void Apply_DroppedProject_KeepsTheActiveXPartsAndTheirRelationshipsAsTheyAre()
    {
        var control = new Relationship("rId2", Odr + "control", "../activeX/activeX1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/activeX/activeX1.xml") };
        PartPlanEntry slide = Entry("/ppt/slides/slide1.xml", Pml + "slide+xml", PartKind.Slide, R("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml"), control);
        PartPlanEntry activeX = Entry("/ppt/activeX/activeX1.xml", "application/vnd.ms-office.activeX+xml", PartKind.ActiveXControl);
        List<PartPlanEntry> deck = [.. LoadedMacroDeck(), slide, activeX];
        deck[0] = deck[0] with { Part = deck[0].Part with { Relationships = deck[0].Part.Relationships.Add(R("rId9", "slide", "slides/slide1.xml")) } };
        using OperationScope scope = NewScope(out _);

        MacroPolicyResult result = MacroPolicyApplier.Apply(deck, Variant(DocumentFormat.Pptx), NewProject(), new SaveOptions(), scope);

        Assert.AreSame(slide, result.Candidates.Single(static e => e.Kind == PartKind.Slide));
        Assert.AreSame(activeX, result.Candidates.Single(static e => e.Kind == PartKind.ActiveXControl));
        PartPlan plan = BuildPlan(result);
        Assert.IsTrue(plan.TryGetEntry(activeX.Name, out _), "a control is not a macro; a macro-free file may hold it");
    }

    [TestMethod]
    public void Apply_DroppedProjectWithThePresentation_ListsTheMacroActionsAndCountsThemUnderTheOneCode()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.RunMacro("Start"), HoverAction = Hyperlink.ToUrl("https://example.org/") });
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroPolicyResult result = MacroPolicyApplier.Apply(LoadedMacroDeck(), Variant(DocumentFormat.Pptx), NewProject(), new SaveOptions(), scope, presentation);
        scope.Complete();

        Assert.AreEqual(1, result.Hyperlinks!.Count);
        Assert.AreEqual("PS3306", sink.Diagnostics.Single().Code.Value, "one PS3306 reaches the sink");
        Assert.AreEqual(2, scope.Summary!.Entries.Single(static e => e.Code.Value == "PS3306").Count, "the project and the one macro action");
        Assert.IsNotNull(presentation.Slides[0]);
    }

    [TestMethod]
    public void Apply_DroppedProjectWithoutThePresentation_LeavesTheHyperlinksToTheCaller()
    {
        using OperationScope scope = NewScope(out _);

        MacroPolicyResult result = MacroPolicyApplier.Apply(LoadedMacroDeck(), Variant(DocumentFormat.Pptx), NewProject(), new SaveOptions(), scope);

        Assert.IsNull(result.Hyperlinks);
    }

    // ---- arguments ----

    [TestMethod]
    public void Apply_BadArguments_Throw()
    {
        using OperationScope scope = NewScope(out _);
        PptxVariant pptx = Variant(DocumentFormat.Pptx);
        var options = new SaveOptions();

        Assert.ThrowsExactly<ArgumentNullException>(() => MacroPolicyApplier.Apply(null!, pptx, null, options, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroPolicyApplier.Apply(MacroFreeDeck(), null!, null, options, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroPolicyApplier.Apply(MacroFreeDeck(), pptx, null, null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroPolicyApplier.Apply(MacroFreeDeck(), pptx, null, options, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroPolicyApplier.Apply([null!], pptx, null, options, scope));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPolicyApplier.Apply([], pptx, null, options, scope));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPolicyApplier.Apply([.. MacroFreeDeck().Where(static e => e.Kind != PartKind.Presentation)], pptx, null, options, scope));

        PartPlanEntry second = Entry("/ppt/presentation2.xml", PptxType, PartKind.Presentation);
        Assert.ThrowsExactly<ArgumentException>(() => MacroPolicyApplier.Apply([.. MacroFreeDeck(), second], pptx, null, options, scope));
    }

    // ---- helpers ----

    private static void AssertRefused(DocumentFormat target, SaveOptions options)
    {
        List<PartPlanEntry> deck = LoadedMacroDeck();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => MacroPolicyApplier.Apply(deck, Variant(target), NewProject(), options, scope));

        Assert.AreEqual("PS3306", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3306, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    private static PptxVariant Variant(DocumentFormat format)
    {
        return PptxWriter.ResolveVariant(format, DocumentFormat.Unknown);
    }

    private static VbaProject NewProject()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1").SourceCode = Source;
        return project;
    }

    private static OperationScope NewScope(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static Relationship R(string id, string type, string target, string? fullType = null)
    {
        string resolved = target.StartsWith("../", StringComparison.Ordinal) ? "/ppt/" + target[3..] : "/ppt/" + target;
        return new Relationship(id, fullType ?? Odr + type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(resolved) };
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind);
    }

    // A master with one layout, with the presentation part as a PPTX presentation.
    private static List<PartPlanEntry> MacroFreeDeck()
    {
        return
        [
            Entry(Main, PptxType, PartKind.Presentation, R("rId1", "slideMaster", "slideMasters/slideMaster1.xml")),
            Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, R("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml")),
            Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, R("rId1", "slideMaster", "../slideMasters/slideMaster1.xml")),
        ];
    }

    // What a load of a PPTM gives: the macro-enabled main part with the vbaProject relationship, the project part, and the signature part behind it.
    private static List<PartPlanEntry> LoadedMacroDeck()
    {
        Relationship signature = R("rId1", "vbaProjectSignature", "vbaProjectSignature.bin", SignatureRelationship);
        return
        [
            Entry(Main, PptmType, PartKind.Presentation, R("rId1", "slideMaster", "slideMasters/slideMaster1.xml"), R("rId2", "vbaProject", "vbaProject.bin", VbaRelationship)),
            Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, R("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml")),
            Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, R("rId1", "slideMaster", "../slideMasters/slideMaster1.xml")),
            Entry(VbaName, "application/vnd.ms-office.vbaProject", PartKind.VbaProject, signature),
            Entry(SignatureName, "application/vnd.ms-office.vbaProjectSignature", PartKind.Unknown),
        ];
    }

    private static PartPlan BuildPlan(MacroPolicyResult result)
    {
        var package = new Relationship("rId1", Odr + "officeDocument", "ppt/presentation.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse(Main) };
        return PartPlan.Build(null, result.Candidates, ImmutableArray.Create(package));
    }

    private static ZipArchive Write(PartPlan plan, MacroPolicyResult result, OperationScope scope)
    {
        using var output = new MemoryStream();
        _ = PptxWriter.Write(output, plan, new Content(result), null, ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1)), scope);
        return new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
    }

    // The content type of a part as a reader resolves it (ECMA-376-2 clause 10.1.2.2.2): the Override of its name, else the Default of its extension.
    private static string ContentTypeOf(XDocument types, string partName)
    {
        XElement? over = types.Root!.Elements(s_types + "Override").SingleOrDefault(e => (string)e.Attribute("PartName")! == partName);
        if (over is not null)
        {
            return (string)over.Attribute("ContentType")!;
        }

        string extension = partName[(partName.LastIndexOf('.') + 1)..];
        return (string)types.Root.Elements(s_types + "Default").Single(e => (string)e.Attribute("Extension")! == extension).Attribute("ContentType")!;
    }

    private static string ReadText(ZipArchive archive, string name)
    {
        return System.Text.Encoding.UTF8.GetString(ReadBytes(archive, name));
    }

    private static byte[] ReadBytes(ZipArchive archive, string name)
    {
        using Stream stream = archive.GetEntry(name)!.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    // XML parts are a marker; the one blob part is the project, as the save asks the result for it.
    private sealed class Content(MacroPolicyResult result) : IPptxPartContent
    {
        public void WritePart(PartPlanEntry entry, Stream output)
        {
            output.Write(System.Text.Encoding.UTF8.GetBytes("<p:part name=\"" + entry.Name.Value + "\"/>"));
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            Assert.AreEqual(VbaName, entry.Name.Value);
            return result.Content!;
        }
    }
}
