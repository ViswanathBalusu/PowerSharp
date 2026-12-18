// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Repairs;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>
/// A hand-written deck for the repair tests of T21.11.02 and T21.11.03, with fixed parts and relationships that a test changes one at a time.
/// </summary>
/// <remarks>
/// The presentation lists master 1 (id 2147483648, rId1) and master 2 (id 2147483652, rId2), the notes master (rId3), the handout master (rId4) and slides 1 and 2
/// (ids 256 and 257, rId5 and rId6), and relates to the presentation-properties, view-properties and table-styles parts (rId7 to rId9). Master 1 lists layouts 1
/// and 2 (ids 2147483649 and 2147483650, rId1 and rId2) and relates to theme 1 (rId3); master 2 lists layout 3 (id 2147483653, rId1) and relates to theme 2
/// (rId2). Layouts 1, 2 and 4 relate to master 1, layout 3 to master 2; no master lists layout 4. Slide 1 relates to layout 1, notes slide 1 and legacy comments
/// 1; slide 2 to layout 2 and a tags part. Notes slide 1 relates to slide 1 and the notes master; the notes master to theme 3, the handout master to theme 4.
/// </remarks>
internal sealed class RepairDeck
{
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string Main = "/ppt/presentation.xml";
    public const string Master1 = "/ppt/slideMasters/slideMaster1.xml";
    public const string Master2 = "/ppt/slideMasters/slideMaster2.xml";
    public const string Layout1 = "/ppt/slideLayouts/slideLayout1.xml";
    public const string Layout2 = "/ppt/slideLayouts/slideLayout2.xml";
    public const string Layout3 = "/ppt/slideLayouts/slideLayout3.xml";
    public const string Layout4 = "/ppt/slideLayouts/slideLayout4.xml";
    public const string Slide1 = "/ppt/slides/slide1.xml";
    public const string Slide2 = "/ppt/slides/slide2.xml";
    public const string Slide3 = "/ppt/slides/slide3.xml";
    public const string Notes1 = "/ppt/notesSlides/notesSlide1.xml";
    public const string NotesMaster1 = "/ppt/notesMasters/notesMaster1.xml";
    public const string HandoutMaster1 = "/ppt/handoutMasters/handoutMaster1.xml";
    public const string Comments1 = "/ppt/comments/comment1.xml";
    public const string Tags1 = "/ppt/tags/tag1.xml";
    public const string Theme1 = "/ppt/theme/theme1.xml";
    public const string Theme2 = "/ppt/theme/theme2.xml";
    public const string Theme3 = "/ppt/theme/theme3.xml";
    public const string Theme4 = "/ppt/theme/theme4.xml";
    public const string PresProps = "/ppt/presProps.xml";
    public const string ViewProps = "/ppt/viewProps.xml";
    public const string TableStyles = "/ppt/tableStyles.xml";

    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";
    private const string ClrMap = "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";

    private readonly Dictionary<string, string> _xml = new(StringComparer.Ordinal);

    /// <summary>Gets or sets a value indicating whether the presentation relates to the three settings parts.</summary>
    public bool Settings { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the presentation also relates to slide 3 (rId10), which it does not list.</summary>
    public bool UnlistedSlide { get; set; }

    /// <summary>Gets or sets the layout that slide 2 relates to: <see cref="Layout2"/> by default.</summary>
    public string Slide2Layout { get; set; } = Layout2;

    /// <summary>Gets or sets a value indicating whether master 2 lists layout 3; otherwise its list is empty, although it still relates to layout 3.</summary>
    public bool Master2ListsLayout3 { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether slide 1 relates to notes slide 1, which the deck then has.</summary>
    public bool Slide1HasNotes { get; set; } = true;

    /// <summary>XML that is not well-formed: an element of the root's name whose first child is never closed (line 1).</summary>
    /// <param name="root">The local name of the root, in the PresentationML namespace.</param>
    /// <returns>The text.</returns>
    public static string Broken(string root)
    {
        return "<p:" + root + " xmlns:p=\"" + P + "\"><p:cSld></p:" + root + ">";
    }

    /// <summary>
    /// Gets or sets a value indicating whether the load reads the themes of the masters. The themes of the deck are minimal, so the theme reader repairs them (PS0802),
    /// which fails a strict load; only the theme test reads them.
    /// </summary>
    public bool ReadThemes { get; set; }

    /// <summary>Gives a part other content, for example XML that is not well-formed.</summary>
    /// <param name="part">The name of the part.</param>
    /// <param name="xml">The content.</param>
    /// <returns>This deck.</returns>
    public RepairDeck With(string part, string xml)
    {
        _xml[part] = xml;
        return this;
    }

    public OpcBuilder Build()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");

        BuilderPart main = Part(Main, Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/>"
            + "<p:sldMasterId id=\"2147483652\" r:id=\"rId2\"/></p:sldMasterIdLst><p:notesMasterIdLst><p:notesMasterId r:id=\"rId3\"/></p:notesMasterIdLst>"
            + "<p:handoutMasterIdLst><p:handoutMasterId r:id=\"rId4\"/></p:handoutMasterIdLst><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/>"
            + "<p:sldId id=\"257\" r:id=\"rId6\"/></p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
        main.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
        main.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster2.xml", id: "rId2");
        main.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster1.xml", id: "rId3");
        main.AddRelationship(Odr + "handoutMaster", "handoutMasters/handoutMaster1.xml", id: "rId4");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId5");
        main.AddRelationship(Odr + "slide", "slides/slide2.xml", id: "rId6");
        if (Settings)
        {
            main.AddRelationship(Odr + "presProps", "presProps.xml", id: "rId7");
            main.AddRelationship(Odr + "viewProps", "viewProps.xml", id: "rId8");
            main.AddRelationship(Odr + "tableStyles", "tableStyles.xml", id: "rId9");
            builder.AddPart(Part(PresProps, Pml + "presProps+xml", "<p:presentationPr xmlns:p=\"" + P + "\"/>"));
            builder.AddPart(Part(ViewProps, Pml + "viewProps+xml", "<p:viewPr xmlns:p=\"" + P + "\"/>"));
            builder.AddPart(Part(TableStyles, Pml + "tableStyles+xml", "<a:tblStyleLst xmlns:a=\"" + A + "\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"/>"));
        }

        if (UnlistedSlide)
        {
            main.AddRelationship(Odr + "slide", "slides/slide3.xml", id: "rId10");
            builder.AddPart(Page(Slide3, "slide+xml", "sld", string.Empty, ("slideLayout", "../slideLayouts/slideLayout1.xml")));
        }

        builder.AddPart(main);

        builder.AddPart(Page(
            Master1,
            "slideMaster+xml",
            "sldMaster",
            ClrMap + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/></p:sldLayoutIdLst>",
            ("slideLayout", "../slideLayouts/slideLayout1.xml"),
            ("slideLayout", "../slideLayouts/slideLayout2.xml"),
            ("theme", "../theme/theme1.xml")));
        builder.AddPart(Page(
            Master2,
            "slideMaster+xml",
            "sldMaster",
            ClrMap + (Master2ListsLayout3 ? "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483653\" r:id=\"rId1\"/></p:sldLayoutIdLst>" : string.Empty),
            ("slideLayout", "../slideLayouts/slideLayout3.xml"),
            ("theme", "../theme/theme2.xml")));
        builder.AddPart(Page(Layout1, "slideLayout+xml", "sldLayout", string.Empty, ("slideMaster", "../slideMasters/slideMaster1.xml")));
        builder.AddPart(Page(Layout2, "slideLayout+xml", "sldLayout", string.Empty, ("slideMaster", "../slideMasters/slideMaster1.xml")));
        builder.AddPart(Page(Layout3, "slideLayout+xml", "sldLayout", string.Empty, ("slideMaster", "../slideMasters/slideMaster2.xml")));
        if (Slide2Layout == Layout4)
        {
            // Only slide 2 reaches layout 4; in a deck where it does not, the part would be unreachable (PS2113).
            builder.AddPart(Page(Layout4, "slideLayout+xml", "sldLayout", string.Empty, ("slideMaster", "../slideMasters/slideMaster1.xml")));
        }

        var slide1Relationships = new List<(string, string)> { ("slideLayout", "../slideLayouts/slideLayout1.xml") };
        if (Slide1HasNotes)
        {
            slide1Relationships.Add(("notesSlide", "../notesSlides/notesSlide1.xml"));
        }

        slide1Relationships.Add(("comments", "../comments/comment1.xml"));
        builder.AddPart(Page(Slide1, "slide+xml", "sld", string.Empty, [.. slide1Relationships]));
        builder.AddPart(Page(Slide2, "slide+xml", "sld", string.Empty, ("slideLayout", "../slideLayouts/" + Slide2Layout[(Slide2Layout.LastIndexOf('/') + 1)..]), ("tags", "../tags/tag1.xml")));
        if (Slide1HasNotes)
        {
            builder.AddPart(Page(Notes1, "notesSlide+xml", "notes", string.Empty, ("slide", "../slides/slide1.xml"), ("notesMaster", "../notesMasters/notesMaster1.xml")));
        }

        builder.AddPart(Page(NotesMaster1, "notesMaster+xml", "notesMaster", ClrMap, ("theme", "../theme/theme3.xml")));
        builder.AddPart(Page(HandoutMaster1, "handoutMaster+xml", "handoutMaster", ClrMap, ("theme", "../theme/theme4.xml")));
        builder.AddPart(Part(Comments1, Pml + "comments+xml", "<p:cmLst xmlns:p=\"" + P + "\"/>"));
        builder.AddPart(Part(Tags1, Pml + "tags+xml", "<p:tagLst xmlns:p=\"" + P + "\"/>"));
        foreach ((string name, string themeName) in new[] { (Theme1, "One"), (Theme2, "Two"), (Theme3, "Three"), (Theme4, "Four") })
        {
            builder.AddPart(Part(name, ThemeType, "<a:theme xmlns:a=\"" + A + "\" name=\"" + themeName + "\"/>"));
        }

        return builder;
    }

    private BuilderPart Part(string name, string contentType, string xml)
    {
        return new BuilderPart(name, contentType, _xml.GetValueOrDefault(name, xml));
    }

    private BuilderPart Page(string name, string contentType, string root, string afterCommonData, params (string Type, string Target)[] relationships)
    {
        string xml = "<p:" + root + " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"><p:cSld>" + Tree + "</p:cSld>" + afterCommonData + "</p:" + root + ">";
        BuilderPart part = Part(name, Pml + contentType, xml);
        int id = 1;
        foreach ((string type, string target) in relationships)
        {
            part.AddRelationship(Odr + type, target, id: "rId" + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            id++;
        }

        return part;
    }
}

/// <summary>
/// One load of a <see cref="RepairDeck"/> through the stages of the reader in the order that a loader calls them (the loader of S21.04 does not exist yet), with the
/// repairs of T21.11.01 to T21.11.03 in place: package repairs, the presentation part, the structure findings (PS2114, PS2119), the masters (PS2103 for masters), their
/// themes, the listed layouts (PS2103 for layouts), the slides (PS2103 for slides), the layouts that no master lists (PS2120), the blank layouts (PS2121), the binding
/// of the slides to their layouts and the notes slides (PS2103 for notes slides).
/// </summary>
internal sealed class RepairLoad : IDisposable
{
    private readonly MemoryStream _source;
    private readonly PackageRepairObserver _observer;
    private readonly bool _readThemes;
    private readonly Dictionary<PartGraphNode, SlideLayout> _layoutsByPart = new(ReferenceEqualityComparer.Instance);

    private RepairLoad(RepairDeck deck, RepairPolicy policy, bool withReport)
    {
        Sink = new RecordingDiagnosticsSink();
        DiagnosticsOptions options = PackageRepairObserver.Observe(DiagnosticsOptions.Default with { Sink = Sink }, out _observer);
        Guard = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = policy, Diagnostics = options });
        Scope = new OperationScope(ResourceLimits.Server, Guard.Reporter);
        _source = new MemoryStream(deck.Build().Build());
        Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
        Report = withReport ? new LoadReportBuilder(new RepairLog(Scope.Diagnostics)) : null;
        Context = new PptxReadContext(Scope);
        Unreadable = new UnreadablePartRepairs(Context, Report);
        _readThemes = deck.ReadThemes;
    }

    public RecordingDiagnosticsSink Sink { get; }

    public RepairingDiagnosticsSink Guard { get; }

    public OperationScope Scope { get; }

    public OpcPackage Package { get; }

    public LoadReportBuilder? Report { get; }

    public PptxReadContext Context { get; }

    public UnreadablePartRepairs Unreadable { get; }

    public Presentation Presentation { get; } = new();

    public PackageRepairResult? Parts { get; private set; }

    public PresentationPartReadResult? Main { get; private set; }

    public StructureFindings? Findings { get; private set; }

    public List<SlideMasterPartReadResult> Masters { get; } = [];

    public Dictionary<Slide, SlidePartReadResult> Slides { get; } = new(ReferenceEqualityComparer.Instance);

    public IReadOnlyList<MasterLayoutPart> Unlisted { get; private set; } = [];

    public IReadOnlyList<SlideLayout> BlankLayouts { get; private set; } = [];

    public Dictionary<Slide, SlideLayout?> Layouts { get; } = new(ReferenceEqualityComparer.Instance);

    public Dictionary<Slide, NotesSlide> Notes { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Opens a deck and runs the load; the load throws when it fails.</summary>
    /// <param name="deck">The deck.</param>
    /// <param name="policy">The repair policy.</param>
    /// <param name="withReport">Whether the load has a report, whose repair log takes the repairs.</param>
    /// <returns>The load.</returns>
    public static RepairLoad Run(RepairDeck deck, RepairPolicy policy = RepairPolicy.Repair, bool withReport = true)
    {
        var load = new RepairLoad(deck, policy, withReport);
        try
        {
            _ = load.Guard.Run(() =>
            {
                load.Stages();
                return 0;
            });
            return load;
        }
        catch
        {
            load.Dispose();
            throw;
        }
    }

    public PartGraphNode Node(string name)
    {
        return Parts!.Graph.GetNode(PartName.Parse(name))!;
    }

    // The repairs of the report, in order: code, part and occurrences.
    public (string Code, string Part, int Occurrences)[] Repairs()
    {
        return [.. Report!.Build().Repairs.Select(static r => (r.Code.Value, r.PartName, r.Occurrences))];
    }

    public SlideLayout LayoutOf(string layoutPart)
    {
        return _layoutsByPart[Node(layoutPart)];
    }

    public void Dispose()
    {
        Package.Dispose();
        Scope.Dispose();
        _source.Dispose();
    }

    private void Stages()
    {
        Parts = PackageRepairs.Run(Package, Scope, Report, _observer);
        Assert.IsTrue(Parts.TryGetPart(PartName.Parse(RepairDeck.Main), out DispatchedPart? mainPart));
        PptxReader.ReadMainPart(Context, mainPart.Node.Part, reader => Main = new PresentationPartReader(Context, Presentation, mainPart.Node, Report).Read(reader));
        Findings = StructureRepairs.FindParts(Context, mainPart.Node, Main!, Report);

        var options = new PageReadOptions { Report = Report };
        PartGraphNode[] slideParts = [.. Main!.Slides.Select(static s => s.Part)];
        var themes = new List<MasterThemeBinding>();
        var claimed = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        foreach (PresentationPagePart<SlideMaster> page in Main.Masters)
        {
            if (Unreadable.TryRead(page.Part, r => SlideMasterPartMapper.Read(Context, r, page.Page, page.Part, options, claimed), out SlideMasterPartReadResult? master, out UnreadablePart? failure))
            {
                Masters.Add(master!);
                themes.Add(new MasterThemeBinding(page.Page, page.Part.Name, master!.ThemePart));
            }
            else
            {
                Unreadable.DropMaster(page.Page, failure, slideParts);
            }
        }

        SlideMasterPartMapper.AttachLayouts(Context, Masters);
        if (Main.NotesMaster is { } notesMaster)
        {
            if (Unreadable.TryRead(notesMaster.Part, r => NotesMasterPartMapper.Read(Context, r, notesMaster.Page, notesMaster.Part, options), out NotesMasterPartReadResult? read, out UnreadablePart? failure))
            {
                themes.Add(new MasterThemeBinding(notesMaster.Page, notesMaster.Part.Name, read!.ThemePart));
            }
            else
            {
                Unreadable.DropMaster(notesMaster.Page, failure, slideParts);
            }
        }

        if (Main.HandoutMaster is { } handoutMaster)
        {
            if (Unreadable.TryRead(handoutMaster.Part, r => HandoutMasterPartMapper.Read(Context, r, handoutMaster.Page, handoutMaster.Part, options), out HandoutMasterPartReadResult? read, out UnreadablePart? failure))
            {
                themes.Add(new MasterThemeBinding(handoutMaster.Page, handoutMaster.Part.Name, read!.ThemePart));
            }
            else
            {
                Unreadable.DropMaster(handoutMaster.Page, failure, slideParts);
            }
        }

        if (_readThemes)
        {
            ThemePartWiring.Read(Context, themes, new ThemePartSources(), null, Report);
        }

        foreach (SlideMasterPartReadResult master in Masters)
        {
            foreach (MasterLayoutPart entry in master.Layouts)
            {
                ReadLayout(entry, options);
            }
        }

        PartGraphNode? fallback = null;
        foreach (SlideMasterPartReadResult master in Masters)
        {
            fallback ??= master.Layouts.Select(static l => l.Part).FirstOrDefault(p => !Unreadable.IsDropped(p));
        }

        foreach (PresentationPagePart<Slide> page in Main.Slides)
        {
            if (Unreadable.TryRead(page.Part, r => SlidePartMapper.Read(Context, r, page.Page, page.Part, fallback, options), out SlidePartReadResult? slide, out UnreadablePart? failure))
            {
                Slides.Add(page.Page, slide!);
            }
            else
            {
                Unreadable.DropSlide(page.Page, failure);
            }
        }

        Unlisted = StructureRepairs.AttachUnlistedLayouts(Context, Slides.Values, Masters, Report, Unreadable);
        foreach (MasterLayoutPart entry in Unlisted)
        {
            ReadLayout(entry, options);
        }

        BlankLayouts = StructureRepairs.AddBlankLayouts(Context, Presentation, Masters, Report);
        foreach ((Slide slide, SlidePartReadResult read) in Slides)
        {
            SlideLayout? layout = null;
            if (read.LayoutPart is { } part && !Unreadable.TryRebind(part, out layout))
            {
                layout = _layoutsByPart.GetValueOrDefault(part);
            }

            Layouts.Add(slide, layout);
            if (read.NotesPart is { } notesPart && !Unreadable.IsDropped(notesPart))
            {
                var notes = new NotesSlide(Presentation);
                if (Unreadable.TryRead(notesPart, r => NotesSlidePartMapper.Read(Context, r, notes, notesPart, options), out _, out UnreadablePart? failure))
                {
                    Notes.Add(slide, notes);
                }
                else
                {
                    Unreadable.DropNotesSlide(failure);
                }
            }
        }

        Scope.Diagnostics.ThrowIfAborted();
    }

    private void ReadLayout(MasterLayoutPart entry, PageReadOptions options)
    {
        if (Unreadable.TryRead(entry.Part, r => SlideLayoutPartMapper.Read(Context, r, entry.Layout, entry.Part, options), out _, out UnreadablePart? failure))
        {
            _layoutsByPart[entry.Part] = entry.Layout;
        }
        else
        {
            Unreadable.DropLayout(entry.Layout, failure);
        }
    }
}
