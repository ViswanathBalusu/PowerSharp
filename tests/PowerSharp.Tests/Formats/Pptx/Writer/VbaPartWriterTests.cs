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
using PowerSharp.Testing;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Formats.Pptx.Writer;

/// <summary>
/// Tests of <see cref="VbaPartWriter"/> (T33.04.04; FR-VBA-090, SR-VBA-007, SR-VBA-008, FR-PPTX-160 to FR-PPTX-162): a project is placed in a
/// macro-enabled package as <c>/ppt/vbaProject.bin</c> with its content type and the relationship from the presentation part, the main part gets
/// the macro-enabled content type of the variant, and a project is refused or dropped for a macro-free variant. The saved archives are opened with
/// <see cref="ZipArchive"/> of the framework and checked against content types, relationship types and file names that are literals of this class,
/// the conformance check of the content types (ECMA-376-2 clause 10.1.2.2.2 and the table of spec 21 section 5.1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-090")]
[Requirement("SR-VBA-007")]
[Requirement("SR-VBA-008")]
public sealed class VbaPartWriterTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string VbaRelationship = "http://schemas.microsoft.com/office/2006/relationships/vbaProject";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string VbaName = "/ppt/vbaProject.bin";
    private const string Source = "Attribute VB_Name = \"Module1\"\r\nSub Hello()\r\nEnd Sub\r\n";

    private static readonly string[] s_ids157 = ["rId1", "rId5", "rId7"];
    private static readonly string[] s_ids1 = ["rId1"];
    private static readonly string[] s_ps3306 = ["PS3306"];
    private static readonly XNamespace s_types = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace s_rels = "http://schemas.openxmlformats.org/package/2006/relationships";

    // ---- emitting the project (FR-VBA-090) ----

    [TestMethod]
    public void Plan_MacroEnabledVariantWithAProject_EmitsThePartItsRelationshipAndTheMainContentType()
    {
        VbaProject project = NewProject();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        VbaPartPlan plan = VbaPartWriter.Plan(DocumentFormat.Pptm, project, PartName.Parse(Main), VbaRemovalPolicy.RemoveWithWarning, scope);

        Assert.AreEqual(VbaPartOutcome.Emitted, plan.Outcome);
        Assert.AreEqual("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", plan.MainContentType);
        PartPlanEntry entry = plan.Entry!;
        Assert.AreEqual(VbaName, entry.Name.Value);
        Assert.AreEqual(PartKind.VbaProject, entry.Kind);
        Assert.AreEqual("application/vnd.ms-office.vbaProject", entry.Part.ContentType);
        Assert.IsTrue(entry.IsBlob);
        Assert.AreEqual(VbaRelationship, plan.Relationship!.Type);
        Assert.AreEqual("vbaProject.bin", plan.Relationship.Target);
        Assert.AreEqual(PartName.Parse(VbaName), plan.Relationship.ResolvedTarget);
        Assert.AreEqual(TargetMode.Internal, plan.Relationship.TargetMode);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Save_EmittedProject_WritesTheContentTypesTheRelationshipAndTheBytesOfTheProject()
    {
        VbaProject project = NewProject();
        using OperationScope scope = NewScope(out _);
        VbaPartPlan plan = VbaPartWriter.Plan(DocumentFormat.Pptm, project, PartName.Parse(Main), VbaRemovalPolicy.RemoveWithWarning, scope);
        PartPlan partPlan = BuildPlan(plan);
        using var output = new MemoryStream();

        _ = PptxWriter.Write(output, partPlan, new Content(plan), null, ZipEntryOrderer.CreateWriteOptions(new DateTime(1980, 1, 1)), scope);

        using var archive = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        var types = XDocument.Parse(ReadText(archive, "[Content_Types].xml"));
        Assert.AreEqual("application/vnd.ms-office.vbaProject", ContentTypeOf(types, VbaName));
        Assert.AreEqual("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", ContentTypeOf(types, Main));
        Assert.IsFalse(
            types.Root!.Descendants().Any(static e => ((string?)e.Attribute("ContentType"))?.EndsWith("presentation.main+xml", StringComparison.Ordinal) == true),
            "The macro-free main content type must not remain.");

        var rels = XDocument.Parse(ReadText(archive, "ppt/_rels/presentation.xml.rels"));
        XElement vba = rels.Root!.Elements(s_rels + "Relationship").Single(static e => (string)e.Attribute("Type")! == VbaRelationship);
        Assert.AreEqual("vbaProject.bin", (string)vba.Attribute("Target")!);
        Assert.AreEqual("rId2", (string)vba.Attribute("Id")!, "The master has rId1, so the next free identifier is rId2.");

        byte[] written = ReadBytes(archive, "ppt/vbaProject.bin");
        CollectionAssert.AreEqual(project.ToBinary(), written);
        var read = VbaProject.FromBinary(written);
        Assert.AreEqual("Module1", read.Modules.Single().Name);
        Assert.AreEqual(Source, read.Modules.Single().SourceCode);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptm, "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml")]
    [DataRow(DocumentFormat.Ppsm, "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml")]
    [DataRow(DocumentFormat.Potm, "application/vnd.ms-powerpoint.template.macroEnabled.main+xml")]
    public void Plan_EveryMacroEnabledVariant_GetsItsOwnMainContentType(DocumentFormat format, string expected)
    {
        using OperationScope scope = NewScope(out _);

        VbaPartPlan plan = VbaPartWriter.Plan(format, NewProject(), PartName.Parse(Main), VbaRemovalPolicy.Fail, scope);

        Assert.AreEqual(VbaPartOutcome.Emitted, plan.Outcome);
        PartPlanEntry presentation = plan.ApplyTo(Presentation());
        Assert.AreEqual(expected, presentation.Part.ContentType);
    }

    [TestMethod]
    public void ApplyTo_ExistingRelationship_KeepsItsIdentifierAndPosition()
    {
        using OperationScope scope = NewScope(out _);
        VbaPartPlan plan = VbaPartWriter.Plan(DocumentFormat.Pptm, NewProject(), PartName.Parse(Main), VbaRemovalPolicy.Fail, scope);
        PartPlanEntry presentation = Presentation(R("rId5", "vbaProject", "vbaProject.bin", VbaRelationship), R("rId7", "theme", "theme/theme1.xml"));

        PartPlanEntry applied = plan.ApplyTo(presentation);

        string[] ids = [.. applied.Part.Relationships.Select(static r => r.Id)];
        CollectionAssert.AreEqual(s_ids157, ids);
        Assert.AreEqual(1, applied.Part.Relationships.Count(static r => r.Type == VbaRelationship));
    }

    [TestMethod]
    public void ApplyTo_NewRelationship_TakesTheNextFreeIdentifier()
    {
        using OperationScope scope = NewScope(out _);
        VbaPartPlan plan = VbaPartWriter.Plan(DocumentFormat.Pptm, NewProject(), PartName.Parse(Main), VbaRemovalPolicy.Fail, scope);

        PartPlanEntry applied = plan.ApplyTo(Presentation(R("rId9", "theme", "theme/theme1.xml")));

        Assert.AreEqual("rId10", applied.Part.Relationships.Single(static r => r.Type == VbaRelationship).Id);
    }

    [TestMethod]
    public void Plan_SignatureRelationships_AreWrittenWithThePart()
    {
        var signature = new Relationship("rId1", VbaPartWriter.LegacySignatureRelationshipType, "vbaProjectSignature.bin", TargetMode.Internal)
        {
            ResolvedTarget = PartName.Parse("/ppt/vbaProjectSignature.bin"),
        };
        using OperationScope scope = NewScope(out _);

        VbaPartPlan plan = VbaPartWriter.Plan(DocumentFormat.Pptm, NewProject(), PartName.Parse(Main), VbaRemovalPolicy.Fail, scope, signatureRelationships: [signature]);

        Assert.AreEqual(signature, plan.Entry!.Part.Relationships.Single());
        Assert.AreEqual("application/vnd.ms-office.vbaProjectSignature", VbaPartWriter.LegacySignatureContentType);
        Assert.AreEqual("http://schemas.microsoft.com/office/2006/relationships/vbaProjectSignature", signature.Type);
    }

    [TestMethod]
    public void Plan_LoadedUnchangedProject_CarriesItsSourcePartAndIsNotMarkedChanged()
    {
        byte[] stored = NewProject().ToBinary();
        var loaded = VbaProject.FromBinary(stored);
        using OperationScope scope = NewScope(out _);

        VbaPartPlan unchanged = VbaPartWriter.Plan(DocumentFormat.Pptm, loaded, PartName.Parse(Main), VbaRemovalPolicy.Fail, scope, PartName.Parse("/ppt/vbaProject.bin"));
        loaded.Modules.AddStandardModule("Module2");
        VbaPartPlan edited = VbaPartWriter.Plan(DocumentFormat.Pptm, loaded, PartName.Parse(Main), VbaRemovalPolicy.Fail, scope, PartName.Parse("/ppt/vbaProject.bin"));

        Assert.AreEqual(PartName.Parse(VbaName), unchanged.Entry!.Part.Source);
        Assert.IsFalse(unchanged.Entry.Part.ContentChanged);
        Assert.IsTrue(edited.Entry!.Part.ContentChanged);
        Assert.AreEqual(2, VbaProject.FromBinary(ReadAll(edited.Content!)).Modules.Count);
    }

    // ---- no project (FR-PPTX-162) ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptx, "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml")]
    [DataRow(DocumentFormat.Pptm, "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml")]
    public void Plan_NoProject_WritesNoPartAndNoRelationshipButTheVariantsMainContentType(DocumentFormat format, string expected)
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        VbaPartPlan plan = VbaPartWriter.Plan(format, null, PartName.Parse(Main), VbaRemovalPolicy.Fail, scope);

        Assert.AreEqual(VbaPartOutcome.NoProject, plan.Outcome);
        Assert.IsNull(plan.Entry);
        Assert.IsNull(plan.Relationship);
        Assert.IsNull(plan.Content);
        PartPlanEntry applied = plan.ApplyTo(Presentation(R("rId5", "vbaProject", "vbaProject.bin", VbaRelationship)));
        Assert.AreEqual(expected, applied.Part.ContentType);
        Assert.IsFalse(applied.Part.Relationships.Any(static r => r.Type == VbaRelationship), "A relationship to a removed project is removed.");
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ---- macro-free variants (FR-VBA-090 refusal) ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Potx)]
    public void Plan_MacroFreeVariantWithFail_RefusesWithPs3306BeforeAnyOutput(DocumentFormat format)
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => VbaPartWriter.Plan(format, NewProject(), PartName.Parse(Main), VbaRemovalPolicy.Fail, scope));

        Assert.AreEqual("PS3306", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3306, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    [TestMethod]
    public void Plan_MacroFreeVariantWithDrop_DropsTheProjectReportsOnceAndRemovesTheRelationship()
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        VbaPartPlan plan = VbaPartWriter.Plan(DocumentFormat.Pptx, NewProject(), PartName.Parse(Main), VbaRemovalPolicy.RemoveWithWarning, scope);

        Assert.AreEqual(VbaPartOutcome.Dropped, plan.Outcome);
        Assert.IsNull(plan.Entry);
        Assert.IsNull(plan.Content);
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", plan.MainContentType);
        PartPlanEntry applied = plan.ApplyTo(Presentation(R("rId5", "vbaProject", "vbaProject.bin", VbaRelationship)));
        CollectionAssert.AreEqual(s_ids1, applied.Part.Relationships.Select(static r => r.Id).ToArray());
        CollectionAssert.AreEqual(s_ps3306, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
        Assert.AreEqual("/ppt/vbaProject.bin", sink.Diagnostics.Single().Location!.PartName);
    }

    // ---- arguments ----

    [TestMethod]
    public void Plan_BadArguments_Throw()
    {
        using OperationScope scope = NewScope(out _);

        Assert.ThrowsExactly<ArgumentNullException>(() => VbaPartWriter.Plan(DocumentFormat.Pptm, null, PartName.Parse(Main), VbaRemovalPolicy.Fail, null!));
        Assert.ThrowsExactly<ArgumentException>(() => VbaPartWriter.Plan(DocumentFormat.Pptm, null, default, VbaRemovalPolicy.Fail, scope));
        Assert.ThrowsExactly<ArgumentException>(() => VbaPartWriter.Plan(DocumentFormat.PptxFlatXml, null, PartName.Parse(Main), VbaRemovalPolicy.Fail, scope));
        Assert.ThrowsExactly<ArgumentException>(() => VbaPartWriter.Plan(DocumentFormat.Ppt, null, PartName.Parse(Main), VbaRemovalPolicy.Fail, scope));
    }

    [TestMethod]
    public void ApplyTo_NotThePresentationPart_Throws()
    {
        using OperationScope scope = NewScope(out _);
        VbaPartPlan plan = VbaPartWriter.Plan(DocumentFormat.Pptm, null, PartName.Parse(Main), VbaRemovalPolicy.Fail, scope);
        PartPlanEntry master = Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster);

        Assert.ThrowsExactly<ArgumentNullException>(() => plan.ApplyTo(null!));
        Assert.ThrowsExactly<ArgumentException>(() => plan.ApplyTo(master));
    }

    // ---- helpers ----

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
        string resolved = "/ppt/" + target;
        return new Relationship(id, fullType ?? Odr + type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(resolved) };
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind);
    }

    // The presentation part as the model would write it: the macro-free content type and a relationship to the one master.
    private static PartPlanEntry Presentation(params Relationship[] more)
    {
        Relationship master = R("rId1", "slideMaster", "slideMasters/slideMaster1.xml");
        return Entry(Main, Pml + "presentation.main+xml", PartKind.Presentation, [master, .. more]);
    }

    private static PartPlan BuildPlan(VbaPartPlan vba)
    {
        List<PartPlanEntry> candidates =
        [
            vba.ApplyTo(Presentation()),
            Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, R("rId1", "slideLayout", "slideLayouts/slideLayout1.xml")),
            Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, R("rId1", "slideMaster", "slideMasters/slideMaster1.xml")),
            vba.Entry!,
        ];
        return PartPlan.Build(null, candidates, [new Relationship("rId1", Odr + "officeDocument", "ppt/presentation.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse(Main) }]);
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

    private static byte[] ReadAll(IBlobSource source)
    {
        using Stream stream = source.OpenRead();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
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

    // XML parts are a marker; the one blob part is the project, as the save asks the plan for it.
    private sealed class Content(VbaPartPlan vba) : IPptxPartContent
    {
        public void WritePart(PartPlanEntry entry, Stream output)
        {
            output.Write(System.Text.Encoding.UTF8.GetBytes("<p:part name=\"" + entry.Name.Value + "\"/>"));
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            Assert.AreEqual(VbaName, entry.Name.Value);
            return vba.Content!;
        }
    }
}
