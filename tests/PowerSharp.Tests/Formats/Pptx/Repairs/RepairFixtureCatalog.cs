// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Formats.Pptx.Repairs.RepairDeck;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>One repair that a fixture is expected to produce: the code, the part that the load report names and how many times it occurred.</summary>
/// <param name="Code">The code of the repair (PS2101 to PS2121).</param>
/// <param name="Part">The part the repair is reported for.</param>
/// <param name="Occurrences">The number of occurrences in the load report.</param>
internal sealed record ExpectedRepair(string Code, string Part, int Occurrences);

/// <summary>One row of the repair catalog of spec 21 section 6.10, written out here from the table of the chapter.</summary>
/// <param name="Code">The code.</param>
/// <param name="Trigger">The "Trigger" column.</param>
/// <param name="StrictFails">The "Strict fails" column.</param>
internal sealed record CatalogRow(string Code, string Trigger, bool StrictFails);

/// <summary>A part of the catalog that a fixture suite does not exercise, with the reason (T21.11.04: never silently left out).</summary>
/// <param name="Scope">The rows or the aspect that is not exercised.</param>
/// <param name="Reason">Why it cannot be exercised yet.</param>
/// <param name="Tracked">Where the work to exercise it is tracked.</param>
/// <param name="Rows">The codes of the rows that the entry is about; empty when it is about every fixture.</param>
/// <param name="WithoutFixture">The codes of the rows that have no fixture at all; none while every row has one.</param>
internal sealed record NotExercised(string Scope, string Reason, string Tracked, string[] Rows, string[] WithoutFixture);

/// <summary>
/// One fixture of <c>corpus/fixtures/repairs</c> (T21.11.04, TR-PPTX-010): a package with one kind of damage, what the load must report under
/// <see cref="RepairPolicy.Repair"/> and what the strict policy does with it. The expected repairs are written by hand from the damage that <see cref="Build"/>
/// puts into the deck of <see cref="RepairDeck"/> and from the repair column of the catalog, not read from the reader.
/// </summary>
/// <param name="Id">The identifier, also the file name without its extension.</param>
/// <param name="Code">The row of the catalog the fixture belongs to.</param>
/// <param name="Variant">The kind of the damage inside the row.</param>
/// <param name="Description">What the package holds and what the reader must do.</param>
/// <param name="Repairs">The repairs of the load report under the repair policy, in the order they first occur; empty when the load fails.</param>
/// <param name="RepairFailure">The code of the exception when the load fails even under the repair policy, otherwise <see langword="null"/>.</param>
/// <param name="StrictFailure">The code of the exception under <see cref="RepairPolicy.Strict"/>, or <see langword="null"/> when the strict load completes like the repairing one.</param>
/// <param name="Build">Builds the package.</param>
/// <param name="Verify">Checks what the stages did to the model and the parts, beyond the repairs of the report.</param>
/// <param name="ReadThemes">Whether the load reads the themes of the masters.</param>
internal sealed record RepairFixture(
    string Id,
    string Code,
    string Variant,
    string Description,
    ExpectedRepair[] Repairs,
    string? RepairFailure,
    string? StrictFailure,
    Func<byte[]> Build,
    Action<RepairLoad> Verify,
    bool ReadThemes = false)
{
    /// <summary>Gets the file name that the package has when it is written out for inspection; the packages themselves are not committed.</summary>
    public string File => Id + ".pptx";
}

/// <summary>
/// The fixtures of the repair catalog (T21.11.04, FR-PPTX-241, TR-PPTX-010): one deck per row of spec 21 section 6.10, and one per kind of damage for the rows that
/// say "by kind" (PS2103) or fail in more than one way (PS2108). Each is the hand-written deck of <see cref="RepairDeck"/> (two masters, four layouts, two slides with
/// notes, comments and tags, the notes and handout masters, the settings parts) with one damage written into the package; the bytes come from the independent
/// <c>OpcBuilder</c> and are deterministic. The packages are built by <see cref="RepairFixturePackages"/> and not committed; their size and SHA-256 are in the manifest in <c>corpus/fixtures/repairs</c>, which
/// <see cref="RepairFixtureSuiteTests"/> checks.
/// </summary>
internal static class RepairFixtureCatalog
{
    /// <summary>The folder of the fixtures below the repository root.</summary>
    public const string Folder = "corpus/fixtures/repairs";

    private const string Orphan = "/ppt/orphan.xml";

    // The rows of the table of section 6.10, in its order: code, trigger, "Strict fails".
    private static readonly CatalogRow[] s_rows =
    [
        new("PS2101", "Part without content type", true),
        new("PS2102", "Content type does not match relationship type", true),
        new("PS2103", "Malformed XML in a non-main part", true),
        new("PS2104", "Internal relationship target missing", true),
        new("PS2105", "Part names equal ignoring case", true),
        new("PS2106", "Duplicate relationship ID", true),
        new("PS2107", "Relationship target malformed or outside the package", true),
        new("PS2108", "Unexpected root element", true),
        new("PS2109", "ID list entry repeats a target", true),
        new("PS2110", "Non-ignorable content in a non-understood namespace", true),
        new("PS2111", "Alternate content without an understood choice or fallback", false),
        new("PS2113", "Unreachable part", false),
        new("PS2114", "Presentation-properties, view-properties or table-styles part missing", false),
        new("PS2118", "Extension and main content type disagree", false),
        new("PS2119", "Slide related but not listed in p:sldIdLst", true),
        new("PS2120", "Layout related from a slide but not listed by its master", true),
        new("PS2121", "Master without layouts", true),
    ];

    private static readonly NotExercised[] s_notExercised =
    [
        new(
            "every fixture, end to end through Presentation.Load",
            "PptxFormat.Read throws FeatureNotSupportedException (PSA3102) until the whole-package loader of S21.04 exists, so the fixtures cannot be loaded through the public entry "
                + "point and checked against Presentation.LoadReport. Each fixture is therefore driven through the real stages of the reader in the documented order (RepairLoad.RunFixture); "
                + "the end-to-end check of the Conformance project ends as inconclusive for each of them until the loader is wired.",
            "S21.04, T21.19.04",
            [],
            []),
        new(
            "PS2104, second half of the repair column (owners repair referencing elements)",
            "The fixture checks that the relationship is dropped. The elements that refer to a relationship by identifier (pictures, charts, hyperlinks, media) are read by the chapters that own "
                + "them, and a fixture that checks their repair needs the loader to read a slide with such an element next to a missing target.",
            "chapters 09, 13, 14, 15, 23 with S21.04",
            ["PS2104"],
            []),
        new(
            "PS2121, 'from the default content'",
            "The default blank layout of FR-DOM-321 does not exist yet, so the layout that the repair adds is an empty layout of type Blank named Blank; the fixture checks that and not the "
                + "content of the default layout.",
            "T07.12.01",
            ["PS2121"],
            []),
        new(
            "PS2108 for page parts (slide, layout, master, notes slide)",
            "The part mappers of the pages refuse a root element that is not theirs, and the order in which the loader calls PackageRepairs.CheckRoot before them is not part of the documented call order "
                + "(open question 36 of chapter 21). The fixture of the row uses a part that no mapper reads (the tags part) and the fatal main-part variant.",
            "S21.04",
            ["PS2108"],
            []),
        new(
            "PS2103 for the notes master and the handout master",
            "The catalog row names slides, notes slides, layouts, masters, themes and other parts; the notes and handout masters are covered by the master text only by extension "
                + "(open question 35), so no fixture is written for them until the owner decides what an unreadable notes master does.",
            "open question 35 of chapter 21",
            ["PS2103"],
            []),
    ];

    private static readonly Lazy<IReadOnlyList<RepairFixture>> s_fixtures = new(CreateFixtures);

    /// <summary>Gets the rows of the repair catalog as spec 21 section 6.10 lists them.</summary>
    public static IReadOnlyList<CatalogRow> Rows => s_rows;

    /// <summary>Gets what the suite does not exercise, with the reason.</summary>
    public static IReadOnlyList<NotExercised> NotExercisedItems => s_notExercised;

    /// <summary>Gets the fixtures, in the order of the rows of the catalog.</summary>
    public static IReadOnlyList<RepairFixture> Fixtures => s_fixtures.Value;

    private static RepairFixture[] CreateFixtures()
    {
        RepairFixture[] fixtures =
        [
            Ps2101(),
            Ps2102(),
            Ps2103Slide(),
            Ps2103NotesSlide(),
            Ps2103Layout(),
            Ps2103MasterUnused(),
            Ps2103MasterWithSlides(),
            Ps2103Theme(),
            Ps2103OtherPart(),
            Ps2104(),
            Ps2105(),
            Ps2106(),
            Ps2107(),
            Ps2108Tags(),
            Ps2108Main(),
            Ps2109(),
            Ps2110(),
            Ps2111(),
            Ps2113(),
            Ps2114(),
            Ps2118(),
            Ps2119(),
            Ps2120(),
            Ps2121(),
        ];
        return fixtures;
    }

    // ---- the packages --------------------------------------------------------------------------------------------------------------------------------------------

    private static RepairFixture Ps2101()
    {
        return new RepairFixture(
            "ps2101-part-without-content-type",
            "PS2101",
            "slide without content type",
            "Slide 2 has no Override entry and the extension .xml no Default entry in [Content_Types].xml; the slide relationship of the presentation part names its kind.",
            [new("PS2101", Slide2, 1)],
            null,
            "PS2101",
            () => RepairFixturePackages.Build("ps2101-part-without-content-type"),
            static load =>
            {
                Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(Slide2), out DispatchedPart? slide));
                Assert.AreEqual(PartKind.Slide, slide.Kind, "The slide relationship decides the kind.");
                Assert.AreEqual(PartDispatchBasis.RelationshipType, slide.Basis);
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2102()
    {
        return new RepairFixture(
            "ps2102-content-type-mismatch",
            "PS2102",
            "slide with the theme content type",
            "Slide 2 is declared as a theme part, while the slide relationship of the presentation part leads to it; the relationship type decides.",
            [new("PS2102", Slide2, 1)],
            null,
            "PS2102",
            () => RepairFixturePackages.Build("ps2102-content-type-mismatch"),
            static load =>
            {
                Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(Slide2), out DispatchedPart? slide));
                Assert.AreEqual(PartKind.Slide, slide.Kind);
                Assert.AreEqual(PartDispatchBasis.RelationshipType, slide.Basis);
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2103Slide()
    {
        return new RepairFixture(
            "ps2103-slide",
            "PS2103",
            "slide",
            "Slide 1 is not well-formed XML (its first child is never closed). The slide is dropped with its notes slide and its comments; slide 2 stays.",
            [new("PS2103", Slide1, 1)],
            null,
            "PS2103",
            () => RepairFixturePackages.Build("ps2103-slide"),
            static load =>
            {
                AssertSlides(load, 257u);
                AssertDropped(load, Slide1, Notes1, Comments1);
                Assert.AreEqual(0, load.Notes.Count, "The notes slide is dropped with its slide.");
            });
    }

    private static RepairFixture Ps2103NotesSlide()
    {
        return new RepairFixture(
            "ps2103-notes-slide",
            "PS2103",
            "notes slide",
            "The notes slide of slide 1 is not well-formed XML. It is dropped and the slide stays without notes.",
            [new("PS2103", Notes1, 1)],
            null,
            "PS2103",
            () => RepairFixturePackages.Build("ps2103-notes-slide"),
            static load =>
            {
                AssertSlides(load, 256u, 257u);
                AssertDropped(load, Notes1);
                Assert.AreEqual(0, load.Notes.Count);
            });
    }

    private static RepairFixture Ps2103Layout()
    {
        return new RepairFixture(
            "ps2103-layout",
            "PS2103",
            "layout",
            "Layout 1 is not well-formed XML. It is dropped, and slide 1, which used it, is bound to the first layout that its master has left (layout 2).",
            [new("PS2103", Layout1, 1)],
            null,
            "PS2103",
            () => RepairFixturePackages.Build("ps2103-layout"),
            static load =>
            {
                SlideMaster master = load.Presentation.Masters[0];
                AssertSequence(master.Layouts.Select(static l => l.Id), 2147483650u);
                Slide[] slides = [.. load.Presentation.Slides];
                Assert.AreSame(master.Layouts[0], load.Layouts[slides[0]], "Slide 1 is rebound to the first layout of the master.");
                Assert.AreSame(master.Layouts[0], load.Layouts[slides[1]], "Slide 2 still uses layout 2, which is now the first.");
                AssertDropped(load, Layout1);
            });
    }

    private static RepairFixture Ps2103MasterUnused()
    {
        return new RepairFixture(
            "ps2103-master-unused",
            "PS2103",
            "master without dependent slides",
            "Slide master 2 is not well-formed XML and no slide uses its only layout. The master is dropped.",
            [new("PS2103", Master2, 1)],
            null,
            "PS2103",
            () => RepairFixturePackages.Build("ps2103-master-unused"),
            static load =>
            {
                AssertSequence(load.Presentation.Masters.Select(static m => m.Id), 2147483648u);
                AssertDropped(load, Master2);
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2103MasterWithSlides()
    {
        return new RepairFixture(
            "ps2103-master-with-slides",
            "PS2103",
            "master with dependent slides",
            "Slide master 1 is not well-formed XML and both slides use its layouts. The load fails with PS2103 under every policy.",
            [],
            "PS2103",
            "PS2103",
            () => RepairFixturePackages.Build("ps2103-master-with-slides"),
            static _ => { });
    }

    private static RepairFixture Ps2103Theme()
    {
        return new RepairFixture(
            "ps2103-theme",
            "PS2103",
            "theme",
            "The theme of slide master 1 is not well-formed XML. The master keeps the default theme (PS0801 goes to the diagnostics, not to the repair log).",
            [new("PS2103", Theme1, 1)],
            null,
            "PS2103",
            () => RepairFixturePackages.Build("ps2103-theme"),
            static load =>
            {
                Assert.AreEqual("Two", load.Presentation.Masters[1].Theme.Name, "Master 2 reads its theme.");
                Assert.AreNotEqual("One", load.Presentation.Masters[0].Theme.Name, "Master 1 keeps the default theme.");
                Assert.AreEqual(Master1, load.Sink.Only("PS0801").Location?.PartName);
            },
            ReadThemes: true);
    }

    private static RepairFixture Ps2103OtherPart()
    {
        return new RepairFixture(
            "ps2103-other-part",
            "PS2103",
            "other part",
            "The tags part of slide 2 is not well-formed XML. It is kept as raw bytes and gives no model content; nothing is dropped.",
            [new("PS2103", Tags1, 1)],
            null,
            "PS2103",
            () => RepairFixturePackages.Build("ps2103-other-part"),
            static load =>
            {
                AssertSequence(load.RawParts, Tags1);
                Assert.AreEqual(0, load.Unreadable.DroppedParts.Count);
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2104()
    {
        return new RepairFixture(
            "ps2104-relationship-target-missing",
            "PS2104",
            "target part absent",
            "Slide 2 has a tags relationship (rId2) whose target part is not in the package. The relationship is dropped.",
            [new("PS2104", Slide2, 1)],
            null,
            "PS2104",
            () => RepairFixturePackages.Build("ps2104-relationship-target-missing"),
            static load =>
            {
                PartGraphNode slide = load.Node(Slide2);
                AssertSequence(slide.Outgoing.Select(static e => e.Relationship.Id), "rId1");
                AssertSequence(load.Parts!.Graph.Links.Where(static l => l.Kind == RelationshipResolution.Missing).Select(static l => l.Relationship.Id), "rId2");
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2105()
    {
        return new RepairFixture(
            "ps2105-part-names-equal-ignoring-case",
            "PS2105",
            "second part with the name of the first in another case",
            "The package holds /ppt/slides/slide1.xml and, later, /ppt/slides/Slide1.xml with other content. The later part is ignored.",
            [new("PS2105", Slide1, 1)],
            null,
            "PS2105",
            () => RepairFixturePackages.Build("ps2105-part-names-equal-ignoring-case"),
            static load =>
            {
                Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(Slide1), out DispatchedPart? slide));
                Assert.AreEqual(Slide1, slide.Node.Name.Value, "The first part is kept under its own spelling.");
                using var reader = new StreamReader(slide.Node.Part.OpenRead());
                StringAssert.Contains(reader.ReadToEnd(), "<p:sld ", StringComparison.Ordinal, "The first item is the part.");
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2106()
    {
        return new RepairFixture(
            "ps2106-duplicate-relationship-id",
            "PS2106",
            "second relationship with the identifier of the first",
            "The relationships of slide 2 hold rId2 twice (the tags part both times). The first is kept.",
            [new("PS2106", Slide2, 1)],
            null,
            "PS2106",
            () => RepairFixturePackages.Build("ps2106-duplicate-relationship-id"),
            static load =>
            {
                AssertSequence(load.Node(Slide2).Outgoing.Select(static e => e.Relationship.Id), "rId1", "rId2");
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2107()
    {
        return new RepairFixture(
            "ps2107-relationship-target-invalid",
            "PS2107",
            "target outside the package",
            "Slide 2 has a relationship (rId3) whose target ../../../outside.xml leaves the package. The relationship is dropped.",
            [new("PS2107", Slide2, 1)],
            null,
            "PS2107",
            () => RepairFixturePackages.Build("ps2107-relationship-target-invalid"),
            static load =>
            {
                AssertSequence(load.Node(Slide2).Outgoing.Select(static e => e.Relationship.Id), "rId1", "rId2");
                AssertSequence(load.Parts!.Graph.Links.Where(static l => l.Kind == RelationshipResolution.Invalid).Select(static l => l.Relationship.Id), "rId3");
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2108Tags()
    {
        return new RepairFixture(
            "ps2108-unexpected-root-element",
            "PS2108",
            "part other than the main part",
            "The tags part of slide 2 has p:cmLst as its root element instead of p:tagLst. It is kept as an unknown part and preserved as read.",
            [new("PS2108", Tags1, 1)],
            null,
            "PS2108",
            () => RepairFixturePackages.Build("ps2108-unexpected-root-element"),
            static load =>
            {
                AssertSequence(load.UnknownRootParts, Tags1);
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2108Main()
    {
        return new RepairFixture(
            "ps2108-main-part-not-a-presentation",
            "PS2108",
            "main part (fatal)",
            "The root element of the main part is p:sld. A main part that is no presentation is fatal under every policy.",
            [],
            "PS2108",
            "PS2108",
            () => RepairFixturePackages.Build("ps2108-main-part-not-a-presentation"),
            static _ => { });
    }

    private static RepairFixture Ps2109()
    {
        return new RepairFixture(
            "ps2109-id-list-repeats-a-target",
            "PS2109",
            "slide id list",
            "p:sldIdLst lists slide 1 twice (the entries with ids 256 and 258 both name rId5). The first entry is kept.",
            [new("PS2109", Main, 1)],
            null,
            "PS2109",
            () => RepairFixturePackages.Build("ps2109-id-list-repeats-a-target"),
            static load =>
            {
                AssertSequence(load.Main!.Slides.Select(static s => s.Part.Name.Value), Slide1, Slide2);
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2110()
    {
        return new RepairFixture(
            "ps2110-non-ignorable-unknown-content",
            "PS2110",
            "element in a namespace that is neither understood nor ignorable",
            "Slide 2 holds a u:Thing element in a namespace that the reader does not understand and that mc:Ignorable does not list. The content is preserved.",
            [new("PS2110", Slide2, 1)],
            null,
            "PS2110",
            () => RepairFixturePackages.Build("ps2110-non-ignorable-unknown-content"),
            static load => AssertSlides(load, 256u, 257u));
    }

    private static RepairFixture Ps2111()
    {
        return new RepairFixture(
            "ps2111-alternate-content-unresolved",
            "PS2111",
            "choice that requires a namespace that is not understood, no fallback",
            "The shape tree of slide 2 holds mc:AlternateContent with one mc:Choice that requires a namespace the reader does not understand and no mc:Fallback. The block is preserved and gives no shapes.",
            [new("PS2111", Slide2, 1)],
            null,
            null,
            () => RepairFixturePackages.Build("ps2111-alternate-content-unresolved"),
            static load => AssertSlides(load, 256u, 257u));
    }

    private static RepairFixture Ps2113()
    {
        return new RepairFixture(
            "ps2113-unreachable-part",
            "PS2113",
            "part that no relationship reaches",
            "The package holds /ppt/orphan.xml, which no relationship leads to. It is not loaded and not written.",
            [new("PS2113", Orphan, 1)],
            null,
            null,
            () => RepairFixturePackages.Build("ps2113-unreachable-part"),
            static load =>
            {
                AssertSequence(load.Parts!.Graph.UnreachableParts.Select(static p => p.Name.Value), Orphan);
                Assert.IsFalse(load.Parts.TryGetPart(PartName.Parse(Orphan), out _), "The unreachable part is not dispatched.");
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2114()
    {
        return new RepairFixture(
            "ps2114-settings-parts-missing",
            "PS2114",
            "all three settings parts",
            "The presentation part has no relationship to the presentation-properties, view-properties or table-styles part (and the package has none of the three). Defaults are used, one PS2114 per part.",
            [new("PS2114", PresProps, 1), new("PS2114", ViewProps, 1), new("PS2114", TableStyles, 1)],
            null,
            null,
            () => RepairFixturePackages.Build("ps2114-settings-parts-missing"),
            static load =>
            {
                SettingsPartsFound settings = load.Findings!.Settings;
                Assert.IsNull(settings.PresentationProperties);
                Assert.IsNull(settings.ViewProperties);
                Assert.IsNull(settings.TableStyles);
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2118()
    {
        return new RepairFixture(
            "ps2118-variant-mismatch",
            "PS2118",
            "macro-enabled content type, loaded as a presentation",
            "The main part has the content type of a macro-enabled presentation (.pptm) and the load asks for the format Pptx, as a file named .pptx does. The content type wins: the source format is Pptm.",
            [new("PS2118", Main, 1)],
            null,
            null,
            () => RepairFixturePackages.Build("ps2118-variant-mismatch"),
            static load =>
            {
                Assert.AreEqual(DocumentFormat.Pptm, load.SourceFormat);
                AssertSlides(load, 256u, 257u);
            });
    }

    private static RepairFixture Ps2119()
    {
        return new RepairFixture(
            "ps2119-slide-not-listed",
            "PS2119",
            "slide relationship without a list entry",
            "The presentation part relates to a third slide that p:sldIdLst does not list. The slide is ignored: not read, not written.",
            [new("PS2119", Slide3, 1)],
            null,
            "PS2119",
            () => RepairFixturePackages.Build("ps2119-slide-not-listed"),
            static load =>
            {
                AssertSequence(load.Findings!.UnlistedSlides.Select(static p => p.Name.Value), Slide3);
                AssertSlides(load, 256u, 257u);
                Assert.AreEqual(2, load.Slides.Count, "The unlisted slide is not read.");
            });
    }

    private static RepairFixture Ps2120()
    {
        return new RepairFixture(
            "ps2120-layout-not-listed",
            "PS2120",
            "layout of a slide that its master does not list",
            "Slide 2 uses layout 4, which relates to slide master 1 but is not in the layout list of any master. The layout is attached to master 1 and slide 2 is bound to it.",
            [new("PS2120", Layout4, 1)],
            null,
            "PS2120",
            () => RepairFixturePackages.Build("ps2120-layout-not-listed"),
            static load =>
            {
                MasterLayoutPart attached = load.Unlisted.Single();
                Assert.AreEqual(Layout4, attached.Part.Name.Value);
                SlideMaster master = load.Presentation.Masters[0];
                Assert.AreSame(master, attached.Layout.Master);
                Assert.AreEqual(3, master.Layouts.Count);
                Assert.AreSame(attached.Layout, load.Layouts[load.Presentation.Slides[1]]);
            });
    }

    private static RepairFixture Ps2121()
    {
        return new RepairFixture(
            "ps2121-master-without-layouts",
            "PS2121",
            "master with an empty layout list",
            "Slide master 2 lists no layouts. A blank layout is added to it (an empty layout of type Blank until the default content of FR-DOM-321 exists).",
            [new("PS2121", Master2, 1)],
            null,
            "PS2121",
            () => RepairFixturePackages.Build("ps2121-master-without-layouts"),
            static load =>
            {
                SlideLayout blank = load.Presentation.Masters[1].Layouts.Single();
                Assert.AreSame(load.BlankLayouts.Single(), blank);
                Assert.AreEqual(SlideLayoutType.Blank, blank.LayoutType);
                Assert.AreEqual(2, load.Presentation.Masters[0].Layouts.Count, "Master 1 keeps its layouts.");
            });
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------------------------------------------

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    private static void AssertSlides(RepairLoad load, params uint[] ids)
    {
        CollectionAssert.AreEqual(ids, load.Presentation.Slides.Select(static s => s.Id).ToArray(), "The slides that are left: " + string.Join(", ", ids.Select(static i => i.ToString(CultureInfo.InvariantCulture))));
    }

    private static void AssertDropped(RepairLoad load, params string[] parts)
    {
        CollectionAssert.AreEqual(parts, load.Unreadable.DroppedParts.Select(static p => p.Name.Value).ToArray());
    }
}
