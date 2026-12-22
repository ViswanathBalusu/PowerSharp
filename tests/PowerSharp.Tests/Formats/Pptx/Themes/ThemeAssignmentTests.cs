// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Themes;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Themes;

/// <summary>
/// Tests of the pictures of a theme that another owner gets (T08.01.09, FR-THM-002, FR-THM-100, FR-THM-101, SR-THM-020, spec 08 open question 8): a clone of a theme or of a
/// format scheme carries the targets of the relationships of its payloads, the save gives them identifiers in the part of the new owner (also for a master of another
/// presentation, whose blob store then holds the bytes), the image counts as used by every owner, and a theme that stays in its part is written back unchanged. The packages are
/// hand-written; the expected relationship targets are the names of the media parts in the package text of each test, and the expected bytes are the ones the test wrote.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-002")]
[Requirement("FR-THM-100")]
[Requirement("FR-THM-101")]
[Requirement("SR-THM-020")]
public sealed class ThemeAssignmentTests
{
    private const string A = ThemePartReaderTests.A;
    private const string R = ThemePartReaderTests.R;
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string MasterPart = "/ppt/slideMasters/slideMaster1.xml";
    private const string NotesMasterPart = "/ppt/notesMasters/notesMaster1.xml";
    private const string Theme1 = "/ppt/theme/theme1.xml";
    private const string Theme2 = "/ppt/theme/theme2.xml";
    private const string Image1 = "/ppt/media/image1.png";
    private const string Image2 = "/ppt/media/image2.png";
    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";

    private static readonly XNamespace s_a = A;
    private static readonly XName s_embed = XName.Get("embed", R);

    // ---- a master gets the theme of another master -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Assign_ThemeWithPicture_ToAnotherSlideMaster_GivesItsPartTheRelationshipToThePicture()
    {
        using Load load = Deck();
        var second = new SlideMaster(load.Presentation);
        second.Theme = load.SlideMaster.Theme;

        ImagePartWriter images = load.NewWriter();
        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster, second], load.Names, load.Sources, images);

        AssertPictureOf(plan.Parts[1], Image1);
        Assert.IsNull(plan.Parts[1].Entry.Part.Source, "The part has other relationships than any part of the source package.");
    }

    [TestMethod]
    public void Assign_ThemeWithPicture_ToTheNotesMasterThatHasAnotherPicture_PointsAtThePictureOfTheTheme()
    {
        // Both themes call their picture rId1: the notes master's own part leads rId1 to image2, so keeping the identifier would show the wrong picture.
        using Load load = Deck();
        load.NotesMaster.Theme = load.SlideMaster.Theme;

        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster, load.NotesMaster], load.Names, load.Sources, load.NewWriter());

        AssertPictureOf(plan.Parts[1], Image1);
        Assert.AreEqual(Theme2, plan.Parts[1].Entry.Name.Value, "The master keeps its part name.");
    }

    [TestMethod]
    public void Assign_ThemeWithoutPicture_ToAMasterWithAPicture_DropsTheRelationship()
    {
        using Load load = Deck();
        load.SlideMaster.Theme = new Theme { Name = "Plain" };

        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster], load.Names, load.Sources, load.NewWriter());

        Assert.IsTrue(plan.Parts[0].Entry.Part.Relationships.IsEmpty);
        Assert.IsEmpty(Write(plan.Parts[0]).Descendants(s_a + "blip"));
    }

    [TestMethod]
    public void Plan_UneditedThemes_AreWrittenBackUnchanged()
    {
        using Load load = Deck();

        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster, load.NotesMaster], load.Names, load.Sources, load.NewWriter());

        Assert.AreEqual(Theme1, plan.Parts[0].Entry.Part.Source?.Value);
        Assert.AreEqual(Theme2, plan.Parts[1].Entry.Part.Source?.Value);
        Relationship first = plan.Parts[0].Entry.Part.Relationships.Single();
        Assert.AreEqual("rId1", first.Id);
        Assert.AreEqual(Image1, first.ResolvedTarget?.Value);
        Assert.AreEqual("rId1", (string?)Write(plan.Parts[0]).Descendants(s_a + "blip").Single().Attribute(s_embed));
        Assert.AreEqual(Image2, plan.Parts[1].Entry.Part.Relationships.Single().ResolvedTarget?.Value);
    }

    [TestMethod]
    public void Plan_ThemeThatKeepsItsPartAfterAnEdit_KeepsItsIdentifiers()
    {
        using Load load = Deck();
        load.SlideMaster.Theme.Name = "Edited";

        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster], load.Names, load.Sources, load.NewWriter());

        Assert.AreEqual("rId1", plan.Parts[0].Entry.Part.Relationships.Single().Id);
        Assert.AreEqual("rId1", (string?)Write(plan.Parts[0]).Descendants(s_a + "blip").Single().Attribute(s_embed));
    }

    [TestMethod]
    public void Clone_OfTheTheme_AssignedLater_StillCarriesThePicture()
    {
        using Load load = Deck();
        Theme detached = load.SlideMaster.Theme.Clone();
        load.NotesMaster.Theme = detached;

        MasterThemePlan plan = ThemePartWiring.Plan([load.NotesMaster], load.Names, load.Sources, load.NewWriter());

        AssertPictureOf(plan.Parts[0], Image1);
    }

    // ---- a master of another presentation --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Assign_ThemeWithPicture_ToAMasterOfAnotherPresentation_PutsTheBytesInItsBlobStore()
    {
        using Load load = Deck();
        using var other = new Presentation();
        var master = new SlideMaster(other);
        Assert.IsEmpty(other.Images);

        master.Theme = load.SlideMaster.Theme;

        PresentationImage image = other.Images.Single();
        CollectionAssert.AreEqual(load.Png1, image.ReadAllBytes().ToArray());
        Assert.IsTrue(other.Blobs.Contains(image.Id));

        var names = new PartNameAllocator();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var writer = new ImagePartWriter(other, names, ImageDeduplication.PreserveParts, scope.Diagnostics);
        MasterThemePlan plan = ThemePartWiring.Plan([master], names, null, writer);

        Relationship relationship = plan.Parts[0].Entry.Part.Relationships.Single();
        Assert.AreEqual(Odr + "image", relationship.Type);
        PartName target = relationship.ResolvedTarget!.Value;
        Assert.IsTrue(writer.TryGetContent(target, out PowerSharp.Primitives.Blobs.IBlobSource? content));
        using Stream stream = content!.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        CollectionAssert.AreEqual(load.Png1, copy.ToArray());
        Assert.AreEqual(relationship.Id, (string?)Write(plan.Parts[0]).Descendants(s_a + "blip").Single().Attribute(s_embed));
    }

    // ---- overrides --------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Override_WithTheFormatsOfAMaster_GetsARelationshipToThePicture()
    {
        using Load load = Deck();
        var notes = new NotesSlide(load.Presentation);
        var themeOverride = new ThemeOverride { Formats = load.SlideMaster.Theme.Formats.Clone() };
        notes.ThemeOverride = themeOverride;

        CustomDataPartContent? content = ThemeOverridePartMapper.Plan(themeOverride, load.Names, null, load.NewWriter());

        Assert.IsNotNull(content);
        Relationship relationship = content.Entry.Part.Relationships.Single();
        Assert.AreEqual(Image1, relationship.ResolvedTarget?.Value);
        Assert.AreEqual(relationship.Id, (string?)Write(content).Descendants(s_a + "blip").Single().Attribute(s_embed));
    }

    [TestMethod]
    public void Override_WithTheFormatsOfAMasterOfAnotherPresentation_TakesThePictureIn()
    {
        using Load load = Deck();
        using var other = new Presentation();
        var notes = new NotesSlide(other);
        var themeOverride = new ThemeOverride { Formats = load.SlideMaster.Theme.Formats.Clone() };

        notes.ThemeOverride = themeOverride;

        CollectionAssert.AreEqual(load.Png1, other.Images.Single().ReadAllBytes().ToArray());
        var names = new PartNameAllocator();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var writer = new ImagePartWriter(other, names, ImageDeduplication.PreserveParts, scope.Diagnostics);
        CustomDataPartContent? content = ThemeOverridePartMapper.Plan(themeOverride, names, null, writer);
        Assert.IsNotNull(content);
        Assert.HasCount(1, writer.Entries);
        Assert.AreEqual(writer.Entries[0].Name, content.Entry.Part.Relationships.Single().ResolvedTarget);
    }

    // ---- the picture counts as used by every owner -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Picture_OfTheTheme_IsUsedByEveryOwner_AndIsNotRemovedWhileOneOfThemKeepsIt()
    {
        using Load load = Deck();
        PresentationImage image1 = load.Presentation.Images.First(i => i.Id.Equals(load.Id1));
        load.AttachMasters();
        var second = new SlideMaster(load.Presentation);
        load.Presentation.PageIds.AssignNewId(second);
        load.Presentation.Masters.AttachLast(second);
        second.Theme = load.SlideMaster.Theme;

        // The notes master's theme uses image2; image1 is used by the slide master's theme and by its clone.
        load.SlideMaster.Theme = new Theme();
        Assert.AreEqual(0, load.Presentation.Images.RemoveUnused());
        Assert.IsNotNull(load.Presentation.Images.Find(image1.Id));

        second.Theme = new Theme();
        Assert.AreEqual(1, load.Presentation.Images.RemoveUnused());
        Assert.IsNull(load.Presentation.Images.Find(image1.Id));
        Assert.IsNotNull(load.Presentation.Images.Find(load.Id2), "The notes master still uses image2.");
    }

    // ---- fixtures ---------------------------------------------------------------------------------------------------------------------------------------------------

    private static void AssertPictureOf(CustomDataPartContent part, string image)
    {
        Relationship relationship = part.Entry.Part.Relationships.Single();
        Assert.AreEqual(Odr + "image", relationship.Type);
        Assert.AreEqual(TargetMode.Internal, relationship.TargetMode);
        Assert.AreEqual(image, relationship.ResolvedTarget?.Value);
        Assert.AreEqual(relationship.Id, (string?)Write(part).Descendants(s_a + "blip").Single().Attribute(s_embed));
    }

    private static XElement Write(CustomDataPartContent content)
    {
        using var stream = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        content.Write(stream, scope, OoxmlConformance.Transitional);
        return XElement.Parse(new UTF8Encoding(false).GetString(stream.ToArray()).TrimStart('\uFEFF'));
    }

    private static byte[] Png(int width, int height)
    {
        byte[] bytes = new byte[45];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static string ThemeXml(string name)
    {
        return ThemePartReaderTests.MinimalTheme().Replace("name=\"T\"", "name=\"" + name + "\"", StringComparison.Ordinal);
    }

    private static string PageXml(string root)
    {
        return "<p:" + root + " xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld>" + Tree + "</p:cSld></p:" + root + ">";
    }

    // A package with a slide master and a notes master. Their theme parts both call the picture of the background fill rId1, the master's leads it to image1 and the notes
    // master's to image2. The themes are read with the images of the load, as a loader does.
    private static Load Deck()
    {
        return new Load();
    }

    private sealed class Load : IDisposable
    {
        private readonly OpcPackage _package;
        private readonly ZipPackageReader _zip;
        private readonly MemoryStream _stream;

        public Load()
        {
            Png1 = Png(10, 20);
            Png2 = Png(30, 40);
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            var presentation = new BuilderPart(
                "/ppt/presentation.xml",
                Pml + "presentation.main+xml",
                "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"" + R + "\"/>");
            presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
            presentation.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster1.xml", id: "rId2");
            builder.AddPart(presentation);
            var master = new BuilderPart(MasterPart, Pml + "slideMaster+xml", PageXml("sldMaster"));
            master.AddRelationship(Odr + "theme", "../theme/theme1.xml", id: "rId1");
            builder.AddPart(master);
            var notesMaster = new BuilderPart(NotesMasterPart, Pml + "notesMaster+xml", PageXml("notesMaster"));
            notesMaster.AddRelationship(Odr + "theme", "../theme/theme2.xml", id: "rId1");
            builder.AddPart(notesMaster);
            var theme1 = new BuilderPart(Theme1, ThemeType, ThemeXml("Theme One"));
            theme1.AddRelationship(Odr + "image", "../media/image1.png", id: "rId1");
            builder.AddPart(theme1);
            var theme2 = new BuilderPart(Theme2, ThemeType, ThemeXml("Theme Two"));
            theme2.AddRelationship(Odr + "image", "../media/image2.png", id: "rId1");
            builder.AddPart(theme2);
            builder.AddPart(Image1, "image/png", Png1);
            builder.AddPart(Image2, "image/png", Png2);

            var zip = builder.ToZipBuilder();
            _stream = new MemoryStream(zip.BuildLayout().ToArray());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _package = OpcPackage.Open(_stream, PackageReadOptions.Default, Scope);
            _zip = ZipPackageReader.Open(_stream, Scope);
            var graph = PartGraph.Build(_package, Scope);
            Context = new PptxReadContext(Scope);
            Sources = new ThemePartSources();
            Presentation = new Presentation();
            SlideMaster = new SlideMaster(Presentation);
            NotesMaster = new NotesMaster(Presentation);
            var registrar = new BinaryPartRegistrar(Presentation.Blobs, Scope, PackagePartRanges.FromZip(_zip, () => new MemoryStream(_stream.ToArray())));
            _ = registrar.Register(PartDispatcher.DispatchAll(graph, Scope));
            var images = new ThemeImages(new ImagePartReader(Presentation, registrar, Scope.Diagnostics), Presentation);
            ThemePartWiring.Read(
                Context,
                [
                    new MasterThemeBinding(SlideMaster, PartName.Parse(MasterPart), Theme(graph, MasterPart)),
                    new MasterThemeBinding(NotesMaster, PartName.Parse(NotesMasterPart), Theme(graph, NotesMasterPart)),
                ],
                Sources,
                images: images);
            Names = new PartNameAllocator();
            _ = Names.Reserve(PartName.Parse(Theme1));
            _ = Names.Reserve(PartName.Parse(Theme2));
            Id1 = new PowerSharp.Primitives.Blobs.BlobId(System.Security.Cryptography.SHA256.HashData(Png1));
            Id2 = new PowerSharp.Primitives.Blobs.BlobId(System.Security.Cryptography.SHA256.HashData(Png2));
        }

        public byte[] Png1 { get; }

        public byte[] Png2 { get; }

        public PowerSharp.Primitives.Blobs.BlobId Id1 { get; }

        public PowerSharp.Primitives.Blobs.BlobId Id2 { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public PptxReadContext Context { get; }

        public ThemePartSources Sources { get; }

        public Presentation Presentation { get; }

        public SlideMaster SlideMaster { get; }

        public NotesMaster NotesMaster { get; }

        public PartNameAllocator Names { get; }

        // The masters belong to the presentation, as a loader leaves them: the uses of preserved content count while their node does.
        public void AttachMasters()
        {
            Presentation.PageIds.AssignNewId(SlideMaster);
            Presentation.Masters.AttachLast(SlideMaster);
            _ = Presentation.SetNotesMaster(NotesMaster);
        }

        // A writer as a save has it: the names of the loaded media parts are reserved.
        public ImagePartWriter NewWriter()
        {
            _ = Names.Reserve(PartName.Parse(Image1));
            _ = Names.Reserve(PartName.Parse(Image2));
            return new ImagePartWriter(Presentation, Names, ImageDeduplication.PreserveParts, Scope.Diagnostics);
        }

        public void Dispose()
        {
            Presentation.Dispose();
            _package.Dispose();
            Scope.Dispose();
            _stream.Dispose();
        }

        private static PartGraphNode? Theme(PartGraph graph, string part)
        {
            return PowerSharp.Formats.Pptx.Parts.CommonSlideDataMapper.FindRelated(graph.GetNode(PartName.Parse(part))!, PartKind.Theme);
        }
    }
}
