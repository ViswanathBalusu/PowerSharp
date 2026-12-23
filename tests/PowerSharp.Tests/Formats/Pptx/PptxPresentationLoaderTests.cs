// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the loader of whole packages (T21.22.01; FR-PPTX-001, FR-PPTX-006, FR-PPTX-007, FR-PPTX-020, FR-PPTX-021, FR-PPTX-025, IR-PPTX-002, D-155): the model and its links,
/// the diagnostics and the load report, the preserved parts, the life of the source, cancellation, progress and limits. What the packages hold is known from the builders or read
/// again with <see cref="ZipArchive"/> and LINQ to XML, never with the reader under test.
/// </summary>
[TestClass]
[Requirement("FR-PPTX-001")]
[Requirement("FR-PPTX-035")]
public sealed class PptxPresentationLoaderTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace s_rels = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static IEnumerable<object[]> FixtureIds => RepairFixtureCatalog.Fixtures.Select(static fixture => new object[] { fixture.Id });

    // ---- the model and its links --------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(MinimalPptxVariant.Transitional, OoxmlConformance.Transitional)]
    [DataRow(MinimalPptxVariant.Strict, OoxmlConformance.Strict)]
    public void Load_MinimalDeck_BuildsTheModelWithoutRepairs(MinimalPptxVariant variant, OoxmlConformance conformance)
    {
        var sink = new RecordingDiagnosticsSink();
        using Presentation presentation = Load(MinimalPptx.Build(variant), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        sink.AssertNone(DiagnosticSeverity.Warning);
        sink.AssertNone(DiagnosticSeverity.Error);
        Assert.AreEqual(0, presentation.LoadReport.Repairs.Count);
        Assert.AreEqual(DocumentFormat.Pptx, presentation.SourceFormat);
        Assert.AreEqual(conformance, presentation.SourceConformance);
        Assert.AreEqual(1, presentation.Masters.Count);
        Assert.AreEqual(1, presentation.Masters[0].Layouts.Count);
        Assert.AreEqual(1, presentation.Slides.Count);
        Assert.AreSame(presentation.Masters[0].Layouts[0], presentation.Slides[0].Layout);
        Assert.IsNull(presentation.Slides[0].Notes);
        Assert.AreEqual("PowerSharp Test Theme", presentation.Masters[0].Theme.Name);
        Assert.IsNotNull(presentation.EditDiagnostics);
        Assert.AreEqual(string.Empty, string.Join(" ", presentation.PreservedContent.Parts.Select(static p => p.PartName)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_DeckWithNotes_LinksSlidesToLayoutsAndNotes()
    {
        using Presentation presentation = Load(new RepairDeck().Build().Build());

        Assert.AreEqual(0, presentation.LoadReport.Repairs.Count);
        Assert.AreEqual("2147483648 2147483652", string.Join(' ', presentation.Masters.Select(static m => m.Id)));
        Assert.AreEqual("2147483649 2147483650", string.Join(' ', presentation.Masters[0].Layouts.Select(static l => l.Id)));
        Assert.AreEqual("256 257", string.Join(' ', presentation.Slides.Select(static s => s.Id)));
        Assert.AreSame(presentation.Masters[0].Layouts[0], presentation.Slides[0].Layout);
        Assert.AreSame(presentation.Masters[0].Layouts[1], presentation.Slides[1].Layout);
        Assert.IsNotNull(presentation.Slides[0].Notes);
        Assert.AreSame(presentation.Slides[0], presentation.Slides[0].Notes!.Parent);
        Assert.IsNull(presentation.Slides[1].Notes);
        Assert.IsNotNull(presentation.NotesMaster);
        Assert.IsNotNull(presentation.HandoutMaster);
        Assert.AreEqual("One", presentation.Masters[0].Theme.Name);
        Assert.AreEqual("Two", presentation.Masters[1].Theme.Name);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_PlaceholderOfASlide_IsBoundToThePlaceholderOfItsLayoutAndMaster()
    {
        static string Page(string root, string extra)
        {
            return "<p:" + root + " xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/>"
                + "<p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/><p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title 1\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr>"
                + "<p:spPr/></p:sp></p:spTree></p:cSld>" + extra + "</p:" + root + ">";
        }

        RepairDeck deck = new RepairDeck().With(RepairDeck.Slide1, Page("sld", string.Empty)).With(RepairDeck.Layout1, Page("sldLayout", string.Empty));
        using Presentation presentation = Load(deck.Build().Build());

        Shape onSlide = presentation.Slides[0].Shapes.Shapes.Single();
        Shape onLayout = presentation.Masters[0].Layouts[0].Shapes.Shapes.Single();
        Assert.AreSame(onLayout, onSlide.GetPlaceholderParent());
    }

    // ---- repairs ------------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(FixtureIds))]
    [Requirement("IR-PPTX-002")]
    public void Load_RepairFixture_ReportsTheRepairsOfItsRow(string id)
    {
        RepairFixture fixture = RepairFixtureCatalog.Fixtures.Single(f => f.Id == id);
        byte[] package = fixture.Build();
        if (fixture.RepairFailure is { } failure)
        {
            Assert.AreEqual(failure, Assert.ThrowsExactly<CorruptDocumentException>(() => Load(package)).Code.Value);
            return;
        }

        var sink = new RecordingDiagnosticsSink();
        using Presentation presentation = Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        CollectionAssert.AreEqual(
            fixture.Repairs.Select(static r => r.Code + " " + r.Part + " " + r.Occurrences.ToString(CultureInfo.InvariantCulture)).ToArray(),
            presentation.LoadReport.Repairs.Select(static r => r.Code.Value + " " + r.PartName + " " + r.Occurrences.ToString(CultureInfo.InvariantCulture)).ToArray());
        foreach (Slide slide in presentation.Slides)
        {
            Assert.IsNotNull(slide.Layout, "Every slide has a layout after the repairs.");
            Assert.AreSame(presentation, slide.Layout.HomePresentation);
            Assert.IsNotNull(slide.Layout.Master);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(FixtureIds))]
    [Requirement("IR-PPTX-002")]
    public void Load_RepairFixtureWithTheStrictPolicy_FailsWhereItsRowSaysSo(string id)
    {
        RepairFixture fixture = RepairFixtureCatalog.Fixtures.Single(f => f.Id == id);
        byte[] package = fixture.Build();
        var options = new LoadOptions { Repair = RepairPolicy.Strict };
        if (fixture.StrictFailure is { } failure)
        {
            Assert.AreEqual(failure, Assert.ThrowsExactly<CorruptDocumentException>(() => Load(package, options)).Code.Value);
            return;
        }

        using Presentation presentation = Load(package, options);
        Assert.AreEqual(fixture.Repairs.Length, presentation.LoadReport.Repairs.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_SlideWhoseLayoutCannotBeRead_IsBoundToTheFirstLayoutOfTheMaster()
    {
        using Presentation presentation = Load(new RepairDeck().With(RepairDeck.Layout2, RepairDeck.Broken("sldLayout")).Build().Build());

        Assert.AreEqual(1, presentation.Masters[0].Layouts.Count);
        Assert.AreSame(presentation.Masters[0].Layouts[0], presentation.Slides[1].Layout);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Load_PackageCutShortAtAnyPoint_EndsWithAPresentationOrAPowerSharpException(int part)
    {
        // The four parts together cut at every 97th byte.
        List<string?> failures = [];
        byte[] package = new RepairDeck().Build().Build();
        for (int length = part * 97; length < package.Length; length += 4 * 97)
        {
            failures.Add(LoadFailure(package[..length], "cut at " + length.ToString(CultureInfo.InvariantCulture)));
        }

        Assert.AreEqual(string.Empty, string.Join('\n', failures.OfType<string>()));
    }

    public static IEnumerable<object[]> PartsToDamage => new RepairDeck().Build().Parts.Select(static part => new object[] { part.PartName });

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(PartsToDamage))]
    public void Load_EachPartDamagedInTurn_EndsWithAPresentationOrAPowerSharpException(string part)
    {
        List<string?> failures = [];
        foreach (string damage in new[] { string.Empty, "<", "<a/>", "<p:sld xmlns:p=\"" + RepairDeck.P + "\"><p:cSld>", "\u0001", "<!DOCTYPE a [<!ENTITY b \"c\">]><a>&b;</a>" })
        {
            failures.Add(LoadFailure(new RepairDeck().With(part, damage).Build().Build(), part + " as '" + damage + "'"));
        }

        Assert.AreEqual(string.Empty, string.Join('\n', failures.OfType<string>()));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(RepairDeck.Main, "rId6", RepairDeck.Layout1, 1, 2, 2, true, true)]
    [DataRow(RepairDeck.Main, "rId2", RepairDeck.Layout1, 2, 1, 2, true, true)]
    [DataRow(RepairDeck.Main, "rId4", RepairDeck.Slide1, 2, 2, 2, true, false)]
    [DataRow(RepairDeck.Master2, "rId1", RepairDeck.Slide1, 2, 2, 2, true, true)]
    [DataRow(RepairDeck.Slide1, "rId2", RepairDeck.Layout1, 2, 2, 2, false, true)]
    [Requirement("FR-PPTX-240")]
    public void Load_RelationshipOfAPageToAPartOfAnotherKind_DropsThePageAndKeepsThePart(
        string owner, string id, string target, int slides, int masters, int layouts, bool hasNotes, bool hasHandoutMaster)
    {
        using Presentation presentation = Load(Retarget(new RepairDeck(), owner, id, target));

        Assert.IsTrue(presentation.LoadReport.Repairs.Any(repair => repair.Code.Value == "PS2108" && repair.PartName == target), "The repair is reported.");
        Assert.HasCount(slides, presentation.Slides);
        Assert.HasCount(masters, presentation.Masters);
        Assert.HasCount(layouts, presentation.Masters[0].Layouts);
        Assert.AreEqual(hasNotes, presentation.Slides[0].Notes is not null);
        Assert.AreEqual(hasHandoutMaster, presentation.HandoutMaster is not null);
        Assert.IsTrue(presentation.Slides.All(slide => presentation.Masters.Any(master => master.Layouts.Any(layout => ReferenceEquals(layout, slide.Layout)))), "Every slide has a layout of a master.");
        Assert.IsFalse(presentation.PreservedContent.Parts.Any(part => part.PartName == target), "The part is in the model as what it is, not a second time as an unknown part.");
        Assert.IsFalse(presentation.SourcePackage!.Content.Dropped.Any(part => part.Name.Value == target), "The part is still written.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-240")]
    public void Load_LayoutRelationshipOfASlideToAPartOfAnotherKind_GivesTheSlideTheFirstLayout()
    {
        using Presentation presentation = Load(Retarget(new RepairDeck(), RepairDeck.Slide1, "rId1", RepairDeck.Slide2));

        Assert.HasCount(2, presentation.Slides);
        Assert.AreSame(presentation.Masters[0].Layouts[0], presentation.Slides[0].Layout);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-240")]
    public void Load_NotesMasterRelationshipToAPartOfAnotherKind_FailsWhenSlidesHaveNotes()
    {
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Load(Retarget(new RepairDeck(), RepairDeck.Main, "rId3", RepairDeck.Layout1)));

        Assert.AreEqual("PS2108", exception.Code.Value);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties")]
    [DataRow(RepairDeck.R + "/extended-properties")]
    [DataRow(RepairDeck.R + "/custom-properties")]
    [Requirement("FR-PPTX-240")]
    public void Load_PropertiesRelationshipToAMalformedPage_RepairsThePageAndReadsNoProperties(string type)
    {
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Slide2, RepairDeck.Broken("sld")).Build();
        _ = builder.AddPackageRelationship(type, RepairDeck.Slide2[1..]);

        using Presentation presentation = Load(builder.Build());

        Assert.HasCount(1, presentation.Slides);
        string[] codes = [.. presentation.LoadReport.Repairs.Where(static repair => repair.PartName == RepairDeck.Slide2).Select(static repair => repair.Code.Value).Order(StringComparer.Ordinal)];
        Assert.AreEqual("PS2103 PS2108", string.Join(' ', codes));
    }

    public static IEnumerable<object[]> PartsOfTheDeck => DeckWithProperties(new RepairDeck()).Parts.Select(static part => new object[] { part.PartName });

    // Every relationship of the deck leads to every other part in turn, sound and damaged, so that each reader meets each kind of part.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(PartsOfTheDeck))]
    public void Load_EachRelationshipToThePart_EndsWithAPresentationOrAPowerSharpException(string target)
    {
        List<string?> failures = [];
        OpcBuilder original = DeckWithProperties(new RepairDeck());
        (string Owner, string Id)[] relationships = [.. original.Parts.SelectMany(static part => part.Relationships.Select(relationship => (part.PartName, relationship.Id!)))];
        foreach (string? damage in new[] { null, "<p:sld xmlns:p=\"" + RepairDeck.P + "\"><p:cSld>" })
        {
            RepairDeck deck = damage is null ? new RepairDeck() : new RepairDeck().With(target, damage);
            string what = " to " + target + (damage is null ? string.Empty : " (damaged)");
            foreach ((string owner, string id) in relationships)
            {
                OpcBuilder builder = DeckWithProperties(deck);
                builder.Parts.Single(part => part.PartName == owner).Relationships.Single(relationship => relationship.Id == id).Target = target;
                failures.Add(LoadFailure(builder.Build(), owner + " " + id + what));
            }

            for (int i = 1; i < original.PackageRelationships.Count; i++)
            {
                OpcBuilder builder = DeckWithProperties(deck);
                builder.PackageRelationships[i].Target = target;
                failures.Add(LoadFailure(builder.Build(), builder.PackageRelationships[i].Type + what));
            }
        }

        Assert.AreEqual(string.Empty, string.Join('\n', failures.OfType<string>()));
    }
    // ---- what is not read is kept -------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-020")]
    public void Load_PartsOfUnknownKinds_ArePreservedWithTheirRelationships()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        Testing.Builders.OpcPart slide = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName);
        _ = slide.AddRelationship("http://example.com/unknown", "../custom/thing1.bin", id: "rId77");
        byte[] content = [1, 2, 3, 4, 5];
        _ = builder.AddPart("/ppt/custom/thing1.bin", "application/x-example", content);

        using Presentation presentation = Load(builder.Build());

        Assert.IsTrue(presentation.PreservedContent.Parts.Any(static p => p.PartName == "/ppt/custom/thing1.bin"));
        Assert.AreEqual(presentation.PreservedContent.Parts.Count, presentation.LoadReport.GetPreservedCount(PreservedContentKind.Part));
        PreservedPart part = PreservedPartOf(presentation, "/ppt/custom/thing1.bin");
        Assert.AreEqual("rId77", part.Via.Relationship.Id);
        CollectionAssert.AreEqual(content, ReadAll(part.OpenRead), "The part is read from the source after the load (D-155).");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("ps2103-other-part", "/ppt/tags/tag1.xml")]
    [DataRow("ps2108-unexpected-root-element", "/ppt/tags/tag1.xml")]
    [DataRow("ps2119-slide-not-listed", "/ppt/slides/slide3.xml")]
    [Requirement("FR-PPTX-021")]
    public void Load_PartThatARepairSetsAside_IsPreserved(string id, string part)
    {
        using Presentation presentation = Load(RepairFixturePackages.Build(id));

        Assert.IsTrue(presentation.PreservedContent.Parts.Any(p => p.PartName == part));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_LeavesNoPartDirty_AndAnEditMarksOnlyItsPart()
    {
        using Presentation presentation = Load(new RepairDeck().Build().Build());
        SourcePartTracker tracker = presentation.SourcePackage!.Content.Tracker!;

        Assert.IsFalse(tracker.IsEverythingDirty);
        Assert.AreEqual(0, tracker.DirtyParts.Length);

        presentation.Slides[1].Name = "changed";
        CollectionAssert.AreEqual(new[] { RepairDeck.Slide2 }, tracker.DirtyParts.Select(static p => p.Value).ToArray());

        presentation.Slides[0].Notes!.Name = "changed";
        CollectionAssert.AreEquivalent(new[] { RepairDeck.Slide2, RepairDeck.Notes1 }, tracker.DirtyParts.Select(static p => p.Value).ToArray());
    }

    // T21.22.04 connects these parts for the save. What the save needs of the load is tested here: the model has the content, no part counts as changed, and the bytes of the source
    // can be read after the load, so that an unedited part can be copied.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_CommentsAndCustomXml_AreReadAndTheirSourceBytesStayAvailable()
    {
        const string Authors = "<p:cmAuthorLst xmlns:p=\"" + RepairDeck.P + "\"><p:cmAuthor id=\"0\" name=\"Reviewer\" initials=\"R\" lastIdx=\"1\" clrIdx=\"0\"/></p:cmAuthorLst>";
        const string Comments = "<p:cmLst xmlns:p=\"" + RepairDeck.P + "\"><p:cm authorId=\"0\" dt=\"2024-01-02T03:04:05\" idx=\"1\"><p:pos x=\"10\" y=\"20\"/><p:text>Check this</p:text></p:cm></p:cmLst>";
        const string Item = "<data xmlns=\"http://example.com/data\"><value>1</value></data>";
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        _ = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName).AddRelationship(Odr + "comments", "../comments/comment1.xml", id: "rId71");
        Testing.Builders.OpcPart main = builder.Parts.Single(static part => part.PartName == "/ppt/presentation.xml");
        _ = main.AddRelationship(Odr + "commentAuthors", "commentAuthors.xml", id: "rId72");
        _ = main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId73");
        (string Name, byte[] Content)[] parts =
        [
            ("/ppt/commentAuthors.xml", Encoding.UTF8.GetBytes(Authors)),
            ("/ppt/comments/comment1.xml", Encoding.UTF8.GetBytes(Comments)),
            ("/customXml/item1.xml", Encoding.UTF8.GetBytes(Item)),
        ];
        _ = builder.AddPart(parts[0].Name, "application/vnd.openxmlformats-officedocument.presentationml.commentAuthors+xml", parts[0].Content);
        _ = builder.AddPart(parts[1].Name, "application/vnd.openxmlformats-officedocument.presentationml.comments+xml", parts[1].Content);
        _ = builder.AddPart(parts[2].Name, "application/xml", parts[2].Content);

        using Presentation presentation = Load(builder.Build());

        Assert.AreEqual(0, presentation.LoadReport.Repairs.Count);
        Assert.AreEqual("Check this", presentation.Slides[0].Comments.Single().Text);
        Assert.AreEqual("Reviewer", presentation.CommentAuthors.Single().Name);
        Assert.HasCount(1, presentation.CustomXmlParts);
        Assert.AreEqual(0, presentation.SourcePackage!.Content.Tracker!.DirtyParts.Length);
        foreach ((string name, byte[] content) in parts)
        {
            CollectionAssert.AreEqual(content, ReadAll(presentation.SourcePackage.Package.GetPart(PartName.Parse(name))!.OpenRead), name);
        }
    }

    // ---- the life of the source ---------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(SourceAccess.KeepOpen)]
    [DataRow(SourceAccess.CopyToTemp)]
    [DataRow(SourceAccess.LoadIntoMemory)]
    public void Load_Stream_IsNeverDisposedByThePresentation(SourceAccess access)
    {
        using var stream = new MemoryStream(MinimalPptx.Transitional());
        Presentation presentation = PptxPresentationLoader.Load(stream, DocumentFormat.Pptx, new LoadOptions { SourceAccess = access });
        presentation.Dispose();
        presentation.Dispose();

        Assert.IsTrue(stream.CanRead);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(SourceAccess.CopyToTemp, true)]
    [DataRow(SourceAccess.LoadIntoMemory, true)]
    [DataRow(SourceAccess.KeepOpen, false)]
    public void Load_SourceIndependentOfTheStream_IsReadAfterTheStreamWasClosed(SourceAccess access, bool seekable)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        _ = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName).AddRelationship("http://example.com/unknown", "../custom/thing1.bin", id: "rId77");
        byte[] content = [.. Enumerable.Range(0, 5000).Select(static i => (byte)(i * 7))];
        _ = builder.AddPart("/ppt/custom/thing1.bin", "application/x-example", content);
        Stream stream = new MemoryStream(builder.Build());
        stream = seekable ? stream : TestStreams.NonSeekable(stream);
        using Presentation presentation = PptxPresentationLoader.Load(stream, DocumentFormat.Pptx, new LoadOptions { SourceAccess = access });
        stream.Dispose();

        CollectionAssert.AreEqual(content, ReadAll(PreservedPartOf(presentation, "/ppt/custom/thing1.bin").OpenRead));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void Load_Path_HoldsTheFileUntilThePresentationIsDisposed()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("deck.pptx", MinimalPptx.Transitional());
        var presentation = Presentation.Load(path);
        Assert.AreEqual(1, presentation.Slides.Count);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            // Others may read the file meanwhile.
        }

        presentation.Dispose();
        File.Delete(path);
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [DataRow(SourceAccess.CopyToTemp)]
    [DataRow(SourceAccess.LoadIntoMemory)]
    public void Load_PathThatIsCopied_ReleasesTheFileAtOnce(SourceAccess access)
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("deck.pptx", MinimalPptx.Transitional());
        using var presentation = Presentation.Load(path, new LoadOptions { SourceAccess = access });

        File.Delete(path);
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void Load_PathOfADamagedFile_ReleasesTheFile()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("deck.pptx", RepairFixturePackages.Build("ps2108-main-part-not-a-presentation"));

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(path));

        File.Delete(path);
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void Save_OverTheLoadedFile_KeepsTheOldContentReadable()
    {
        using var directory = new TestTempDirectory();
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        _ = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName).AddRelationship("http://example.com/unknown", "../custom/thing1.bin", id: "rId77");
        byte[] content = [.. Enumerable.Range(0, 5000).Select(static i => (byte)(i * 11))];
        _ = builder.AddPart("/ppt/custom/thing1.bin", "application/x-example", content);
        string path = directory.WriteAllBytes("deck.pptx", builder.Build());
        using var presentation = Presentation.Load(path);
        PreservedPart part = PreservedPartOf(presentation, "/ppt/custom/thing1.bin");
        var formats = new FormatTable([], [new PartWriter(part)]);

        // Twice: the second save finds a file that is no longer read from.
        presentation.Save(path, null, formats);
        presentation.Save(path, null, formats);

        CollectionAssert.AreEqual(content, File.ReadAllBytes(path), "The writer read the part from the old file while it wrote the new one.");
        CollectionAssert.AreEqual(content, ReadAll(part.OpenRead), "The part is still there after the file was replaced.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public async Task LoadAsync_NonSeekableStream_LoadsTheDeck()
    {
        await using Stream stream = TestStreams.NonSeekable(new MemoryStream(new RepairDeck().Build().Build()));
        await using Presentation presentation = await Presentation.LoadAsync(stream, new LoadOptions { Format = DocumentFormat.Pptx });

        Assert.AreEqual(2, presentation.Slides.Count);
        Assert.IsNotNull(presentation.Slides[0].Notes);
    }

    // ---- cancellation, progress, limits -------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-007")]
    public void Load_TokenCancelledDuringTheLoad_ThrowsForThatTokenAndReleasesTheSource()
    {
        byte[] package = new RepairDeck().Build().Build();
        int parts = 0;
        using (PptxPresentationLoader.Load(new MemoryStream(package), DocumentFormat.Pptx, new LoadOptions(), new Reports(_ => parts++)))
        {
        }

        // The load is cancelled at each progress report in turn, so it stops in every one of its stages.
        for (int at = 1; at < parts; at++)
        {
            using var cancellation = new CancellationTokenSource();
            using var stream = new MemoryStream(package);
            int seen = 0;
            int stop = at;
            var progress = new Reports(_ =>
            {
                if (++seen == stop)
                {
                    cancellation.Cancel();
                }
            });
            try
            {
                using Presentation finished = PptxPresentationLoader.Load(stream, DocumentFormat.Pptx, new LoadOptions(), progress, cancellation.Token);
                Assert.IsGreaterThanOrEqualTo(parts - 8, at, "A load that is cancelled early does not finish.");
            }
            catch (OperationCanceledException exception)
            {
                Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            }

            Assert.IsTrue(stream.CanRead);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-007")]
    public async Task LoadAsync_CancelledToken_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        using var stream = new MemoryStream(MinimalPptx.Transitional());

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await Presentation.LoadAsync(stream, new LoadOptions { Format = DocumentFormat.Pptx }, cancellation.Token));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_TokenCancelledAfterTheLoad_DoesNotAffectLaterReads()
    {
        using var cancellation = new CancellationTokenSource();
        using Presentation presentation = PptxPresentationLoader.Load(
            new MemoryStream(RepairFixturePackages.Build("ps2119-slide-not-listed")), DocumentFormat.Pptx, new LoadOptions(), cancellationToken: cancellation.Token);
        cancellation.Cancel();

        Assert.IsGreaterThan(0, ReadAll(PreservedPartOf(presentation, RepairDeck.Slide3).OpenRead).Length);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-006")]
    public void Load_Progress_CountsEveryPartOnceAndEndsComplete()
    {
        var reports = new List<ProgressInfo>();
        OpcBuilder builder = new RepairDeck().Build();
        using Presentation presentation = PptxPresentationLoader.Load(new MemoryStream(builder.Build()), DocumentFormat.Pptx, new LoadOptions(), new Reports(reports.Add));

        Assert.IsGreaterThan(1, reports.Count);
        Assert.IsTrue(reports.All(static r => r.Phase == ProgressPhase.Reading && r.Unit == ProgressUnit.Parts));
        Assert.AreEqual(builder.Parts.Count, reports[^1].Total);
        Assert.AreEqual(builder.Parts.Count, reports[^1].Completed);
        Assert.AreEqual(1.0, reports[^1].Fraction, 1e-9);
        for (int i = 1; i < reports.Count; i++)
        {
            Assert.IsGreaterThanOrEqualTo(reports[i - 1].Fraction, reports[i].Fraction, "Progress never goes back.");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_LimitExceeded_FailsTheLoadAndReleasesTheFile()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("deck.pptx", new RepairDeck().Build().Build());

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Presentation.Load(path, new LoadOptions { Limits = ResourceLimits.Server with { MaxSlides = 1 } }));

        Assert.AreEqual(LimitIds.MaxSlides, thrown.LimitId);
        File.Delete(path);
        Assert.IsFalse(File.Exists(path));
    }

    // ---- real decks ---------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void Load_TeamAuthoredDecks_HaveTheSlidesLayoutsAndNotesOfTheirPackagesAndNeedNoRepair()
    {
        CorpusFile[] decks = [.. Corpus.Query("format:pptx and not malformed").Where(static file => file.Id.StartsWith("team-authored/", StringComparison.Ordinal) && file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("No team-authored PPTX deck is in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        foreach (CorpusFile deck in decks)
        {
            byte[] package = deck.ReadAllBytes();
            var sink = new RecordingDiagnosticsSink();
            using Presentation presentation = Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
            (string Layout, bool HasNotes)[] expected = ReadSlides(package);

            Assert.AreEqual(
                string.Empty,
                string.Join("; ", sink.Diagnostics.Where(static d => d.Severity >= DiagnosticSeverity.Warning).Select(static d => d.ToString())),
                deck.Id);

            Assert.AreEqual(expected.Length, presentation.Slides.Count, deck.Id);
            PptxSourcePackage source = presentation.SourcePackage!;
            for (int i = 0; i < expected.Length; i++)
            {
                Slide slide = presentation.Slides[i];
                Assert.IsNotNull(slide.Layout, deck.Id);
                Assert.AreEqual(expected[i].Layout, source.Pages[slide.Layout].Part.Name.Value, deck.Id);
                Assert.AreEqual(expected[i].HasNotes, slide.Notes is not null, deck.Id);
            }

            Assert.AreEqual(string.Empty, string.Join("; ", presentation.LoadReport.Repairs.Where(static r => r.Code.Value != "PS2114").Select(static r => r.Code.Value + " " + r.PartName)), deck.Id); // LibreOffice writes no view properties and table styles, which are optional.
            Assert.IsFalse(source.Content.Tracker!.IsEverythingDirty, deck.Id);
            Assert.AreEqual(0, source.Content.Tracker.DirtyParts.Length, deck.Id);
        }
    }

    // The title of a slide of a real deck, which has no a:xfrm, has the frame that the part of its layout holds, through the link to the layout.
    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void Load_TitleWithoutATransformInARealDeck_HasTheFrameOfItsLayout()
    {
        CorpusFile[] decks = [.. Corpus.Query("format:pptx and not malformed").Where(static file => file.Id.StartsWith("team-authored/", StringComparison.Ordinal) && file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("No team-authored PPTX deck is in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        int titles = 0;
        foreach (CorpusFile deck in decks)
        {
            byte[] package = deck.ReadAllBytes();
            using Presentation presentation = Load(package);
            using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
            foreach (Slide slide in presentation.Slides)
            {
                XElement? inSlide = TitleOf(zip, presentation.SourcePackage!.Pages[slide].Part.Name.Value);
                XElement? onLayout = TitleOf(zip, presentation.SourcePackage.Pages[slide.Layout!].Part.Name.Value);
                if (inSlide is null || FrameOf(inSlide) is not null || onLayout is null || FrameOf(onLayout) is not { } frame)
                {
                    continue;
                }

                ShapeFrame effective = TitleShape(slide).GetEffectiveFrame().Value;

                Assert.IsNull(TitleShape(slide).Transform, deck.Id);
                Assert.AreEqual(frame.Offset, effective.Offset, deck.Id);
                Assert.AreEqual(frame.Extent, effective.Extent, deck.Id);
                titles++;
            }
        }

        Assert.IsGreaterThan(0, titles);

        static Shape TitleShape(SlideBase page)
        {
            return page.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle);
        }

        static XElement? TitleOf(ZipArchive zip, string part)
        {
            using var reader = new StreamReader(zip.GetEntry(part.TrimStart('/'))!.Open(), Encoding.UTF8);
            XNamespace p = RepairDeck.P;
            XElement[] titles =
            [
                .. ParseTransitional(reader.ReadToEnd()).Descendants(p + "spTree").Elements(p + "sp")
                    .Where(sp => sp.Elements(p + "nvSpPr").Elements(p + "nvPr").Elements(p + "ph").Any(static ph => ph.Attribute("type")?.Value is "title" or "ctrTitle")),
            ];
            return titles.Length == 1 ? titles[0] : null;
        }

        static (Point2D Offset, Size2D Extent)? FrameOf(XElement shape)
        {
            XNamespace p = RepairDeck.P;
            XNamespace a = RepairDeck.A;
            if (shape.Elements(p + "spPr").Elements(a + "xfrm").SingleOrDefault() is not { } transform)
            {
                return null;
            }

            XElement offset = transform.Element(a + "off")!;
            XElement extent = transform.Element(a + "ext")!;
            return (new Point2D(Emu(offset, "x"), Emu(offset, "y")), new Size2D(Emu(extent, "cx"), Emu(extent, "cy")));
        }

        static Length Emu(XElement element, string name)
        {
            return new Length(long.Parse(element.Attribute(name)!.Value, CultureInfo.InvariantCulture));
        }
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-DOM-302")]
    public void Load_DropEmbeddedBinaries_WarnsAboutTheObjectsThatStay()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        Testing.Builders.OpcPart slide = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName);
        const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
        _ = slide.AddRelationship(Odr + "oleObject", "../embeddings/oleObject1.bin", id: "rId61");
        _ = slide.AddRelationship(Odr + "package", "../embeddings/sheet1.xlsx", id: "rId62");
        _ = slide.AddRelationship(Odr + "chart", "../charts/chart1.xml", id: "rId63");
        _ = builder.AddPart("/ppt/embeddings/oleObject1.bin", "application/vnd.openxmlformats-officedocument.oleObject", [1, 2, 3]);
        _ = builder.AddPart("/ppt/embeddings/sheet1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [4, 5]);
        _ = builder.AddPart("/ppt/embeddings/book1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [6]);
        var chart = new Testing.Builders.OpcPart(
            "/ppt/charts/chart1.xml",
            "application/vnd.openxmlformats-officedocument.drawingml.chart+xml",
            "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart><c:plotArea/></c:chart></c:chartSpace>");
        _ = chart.AddRelationship(Odr + "package", "../embeddings/book1.xlsx", id: "rId1");
        _ = builder.AddPart(chart);
        byte[] package = builder.Build();

        var sink = new RecordingDiagnosticsSink();
        using (Load(package, new LoadOptions { DropEmbeddedBinaries = true, Diagnostics = new DiagnosticsOptions { Sink = sink } }))
        {
            Diagnostic warning = sink.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS3401");
            Assert.AreEqual(DiagnosticSeverity.Warning, warning.Severity);
            Assert.AreEqual("DropEmbeddedBinaries removed only the VBA project; still in the presentation: 2 OLE objects.", warning.Message);
        }

        var quiet = new RecordingDiagnosticsSink();
        using (Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = quiet } }))
        {
            Assert.IsFalse(quiet.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS3401"));
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_OptionsThatNothingReads_AreReportedInOneWarning()
    {
        var sink = new RecordingDiagnosticsSink();

        using Presentation presentation = Load(
            MinimalPptx.Build(MinimalPptxVariant.Transitional),
            new LoadOptions { DefaultTextLanguage = "de-DE", Charts = new ChartWorkbookOptions { Calculation = CalculationMode.Manual }, Fonts = new Primitives.Fonts.FontOptions { UseBuiltInFallbacks = false }, DropEmbeddedBinaries = true, DeferSlideParsing = true, MaxDegreeOfParallelism = 4, Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Diagnostic warning = sink.Diagnostics.Single();
        Assert.AreEqual("PS3401", warning.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Warning, warning.Severity);
        Assert.AreEqual(CalculationMode.Manual, presentation.ChartOptions.Calculation);
        Assert.AreEqual("These load options have no effect yet: Fonts.", warning.Message);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-DOM-303")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Load_TheDefaultTextLanguage_IsTheEffectiveLanguageOfARunThatDeclaresNone(bool isAsync)
    {
        var sink = new RecordingDiagnosticsSink();
        var options = new LoadOptions { Format = DocumentFormat.Pptx, DefaultTextLanguage = "de-DE", Diagnostics = new DiagnosticsOptions { Sink = sink } };

        using Presentation presentation = await LoadTwoRunsAsync(options, isAsync);

        AssertLanguages(presentation, "de-DE");
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS3401"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-DOM-303")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Load_TheTextOptions_ReachTheLoadedDeck(bool isAsync)
    {
        var text = new TextOptions { DefaultLanguage = "it-IT" };

        using Presentation presentation = await LoadTwoRunsAsync(new LoadOptions { Format = DocumentFormat.Pptx, Text = text }, isAsync);

        Assert.AreEqual(text, presentation.TextOptions);
        AssertLanguages(presentation, "it-IT");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_TheLimitOfSlides_HoldsForSlidesAddedLater()
    {
        using Presentation presentation = Load(MinimalPptx.Build(MinimalPptxVariant.Transitional), new LoadOptions { Limits = new ResourceLimits { MaxSlides = 2 } });
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        Assert.AreEqual(1, presentation.Slides.Count);
        _ = presentation.Slides.Add(layout);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.Slides.Add(layout));

        Assert.AreEqual(LimitIds.MaxSlides, exception.LimitId);
        Assert.AreEqual(2, presentation.Slides.Count);
    }

    // A slide with a run that declares no language and one that declares fr-FR.
    private static async Task<Presentation> LoadTwoRunsAsync(LoadOptions options, bool isAsync)
    {
        const string Text = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:p><a:r><a:t>a</a:t></a:r><a:r><a:rPr lang=\"fr-FR\"/><a:t>b</a:t></a:r></a:p></p:txBody></p:sp>";
        var stream = new MemoryStream(AreaDecks.BuildSlide(Text), writable: false);
        return isAsync ? await Presentation.LoadAsync(stream, options) : Presentation.Load(stream, options);
    }

    private static void AssertLanguages(Presentation presentation, string undeclared)
    {
        Run[] runs = [.. ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Items.OfType<Run>()];
        Assert.AreEqual(undeclared, runs[0].GetEffective().Language);
        Assert.AreEqual("fr-FR", runs[1].GetEffective().Language);
    }

    private static Presentation Load(byte[] package, LoadOptions? options = null)
    {
        return PptxPresentationLoader.Load(new MemoryStream(package, writable: false), DocumentFormat.Pptx, options ?? new LoadOptions());
    }

    private static byte[] Retarget(RepairDeck deck, string owner, string id, string target)
    {
        OpcBuilder builder = deck.Build();
        builder.Parts.Single(part => part.PartName == owner).Relationships.Single(relationship => relationship.Id == id).Target = target;
        return builder.Build();
    }

    // The deck with the three parts of the document properties; the package relationships after the first lead to them.
    private static OpcBuilder DeckWithProperties(RepairDeck deck)
    {
        const string Types = "application/vnd.openxmlformats-officedocument.";
        return deck.Build()
            .AddPart("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml", "<c:coreProperties xmlns:c=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>")
            .AddPart("/docProps/app.xml", Types + "extended-properties+xml", "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"/>")
            .AddPart("/docProps/custom.xml", Types + "custom-properties+xml", "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\"/>")
            .AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml")
            .AddPackageRelationship(RepairDeck.R + "/extended-properties", "docProps/app.xml")
            .AddPackageRelationship(RepairDeck.R + "/custom-properties", "docProps/custom.xml");
    }
    // Null when the load ends in one of the two ways, otherwise the description of the exception.
    private static string? LoadFailure(byte[] package, string what)
    {
        try
        {
            using Presentation presentation = Load(package);
            _ = presentation.PreservedContent.TotalBytes;
            return null;
        }
        catch (PowerSharpException)
        {
            // What a damaged file may end with.
            return null;
        }
        catch (Exception exception)
        {
            return what + ": " + exception;
        }
    }

    private static PreservedPart PreservedPartOf(Presentation presentation, string part)
    {
        return presentation.SourcePackage!.Content.Preserved!.Parts.Single(p => p.Name.Value == part);
    }

    private static byte[] ReadAll(Func<Stream> open)
    {
        using Stream stream = open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // The layout part of each slide in the order of the slide list, and whether it has notes, read without the library.
    private static (string Layout, bool HasNotes)[] ReadSlides(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        XNamespace p = RepairDeck.P;
        XElement main = Xml("ppt/presentation.xml");
        XElement relationships = Xml("ppt/_rels/presentation.xml.rels");
        return
        [
            .. main.Elements(p + "sldIdLst").Elements(p + "sldId").Select(slide =>
            {
                string id = slide.Attribute(s_r + "id")!.Value;
                string target = relationships.Elements(s_rels + "Relationship").Single(r => r.Attribute("Id")!.Value == id).Attribute("Target")!.Value;
                XElement own = Xml("ppt/slides/_rels/" + target[(target.LastIndexOf('/') + 1)..] + ".rels");
                string layout = own.Elements(s_rels + "Relationship").Single(static r => r.Attribute("Type")!.Value == Odr + "slideLayout").Attribute("Target")!.Value;
                return (layout.Replace("..", "/ppt", StringComparison.Ordinal), own.Elements(s_rels + "Relationship").Any(static r => r.Attribute("Type")!.Value == Odr + "notesSlide"));
            }),
        ];

        XElement Xml(string name)
        {
            using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
            return ParseTransitional(reader.ReadToEnd()).Root!;
        }
    }

    // A Strict part with the namespaces of the Transitional class, so that one query reads both (ISO/IEC 29500-1 and -4, annex A).
    private static XDocument ParseTransitional(string xml)
    {
        return XDocument.Parse(xml
            .Replace("http://purl.oclc.org/ooxml/presentationml/main", RepairDeck.P, StringComparison.Ordinal)
            .Replace("http://purl.oclc.org/ooxml/drawingml/main", RepairDeck.A, StringComparison.Ordinal)
            .Replace("http://purl.oclc.org/ooxml/officeDocument/relationships", RepairDeck.R, StringComparison.Ordinal));
    }

    private sealed class Reports(Action<ProgressInfo> report) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            report(value);
        }
    }

    /// <summary>A writer that saves the bytes of one preserved part, which it reads from the source package while it writes.</summary>
    private sealed class PartWriter(PreservedPart part) : IPresentationWriter
    {
        public IReadOnlyList<DocumentFormat> Formats => [DocumentFormat.Pptx];

        public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
        {
            part.CopyTo(stream);
        }

        public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }
}
