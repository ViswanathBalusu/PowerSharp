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

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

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

    private readonly bool _fixtureStages;
    private readonly DocumentFormat _requested;

    private RepairLoad(RepairDeck deck, RepairPolicy policy, bool withReport)
        : this(deck.Build().Build(), policy, withReport, deck.ReadThemes, fixtureStages: false, DocumentFormat.Unknown)
    {
    }

    private RepairLoad(byte[] package, RepairPolicy policy, bool withReport, bool readThemes, bool fixtureStages, DocumentFormat requested)
    {
        Sink = new RecordingDiagnosticsSink();
        DiagnosticsOptions options = PackageRepairObserver.Observe(DiagnosticsOptions.Default with { Sink = Sink }, out _observer);
        Guard = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = policy, Diagnostics = options });
        Scope = new OperationScope(ResourceLimits.Server, Guard.Reporter);
        _source = new MemoryStream(package);
        Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
        Report = withReport ? new LoadReportBuilder(new RepairLog(Scope.Diagnostics)) : null;
        Context = new PptxReadContext(Scope);
        Unreadable = new UnreadablePartRepairs(Context, Report);
        _readThemes = readThemes;
        _fixtureStages = fixtureStages;
        _requested = requested;
    }

    /// <summary>
    /// Gets the format that the load settled on for the package (<see cref="PptxReader.ResolveSourceFormat"/>, the variant check of step 2 of the reader pipeline);
    /// set only by <see cref="RunFixture"/>.
    /// </summary>
    public DocumentFormat SourceFormat { get; private set; }

    /// <summary>Gets the names of the parts whose root element is not the one of their kind and that are kept as unknown parts (PS2108); set only by <see cref="RunFixture"/>.</summary>
    public List<string> UnknownRootParts { get; } = [];

    /// <summary>Gets the names of the other parts that are not well-formed and are kept as raw bytes (PS2103); set only by <see cref="RunFixture"/>.</summary>
    public List<string> RawParts { get; } = [];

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

    /// <summary>
    /// Runs the load of a package (a fixture of corpus/fixtures/repairs, T21.11.04) through the stages of the reader in the documented order (spec 21 section 3.2 and
    /// open question 36): the variant of the main part (step 2, PS2118), then the stages of <see cref="Run(RepairDeck, RepairPolicy, bool)"/>, and last the other XML
    /// parts, whose root element is checked (PS2108, <see cref="PackageRepairs.CheckRoot(DispatchedPart, PptxPartReader, OperationScope, LoadReportBuilder?, DocumentFormat)"/>)
    /// and which are kept as raw bytes when they are not well-formed (PS2103, <see cref="UnreadablePartRepairs.KeepRaw"/>). The themes of the masters are read when asked to.
    /// </summary>
    /// <param name="package">The package bytes.</param>
    /// <param name="policy">The repair policy.</param>
    /// <param name="requested">The format that the caller asked for (<see cref="LoadOptions.Format"/>), which PS2118 compares with the main content type.</param>
    /// <param name="readThemes">Whether the themes of the masters are read; the minimal themes of the deck are repaired by the theme reader (PS0802), which fails a strict load, so only the theme fixture reads them.</param>
    /// <returns>The load.</returns>
    public static RepairLoad RunFixture(byte[] package, RepairPolicy policy = RepairPolicy.Repair, DocumentFormat requested = DocumentFormat.Pptx, bool readThemes = false)
    {
        var load = new RepairLoad(package, policy, withReport: true, readThemes, fixtureStages: true, requested);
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
        if (_fixtureStages)
        {
            // Step 2 of the reader pipeline: find the main part and check its content type against the variant table (PS2118 when the format that was asked for disagrees).
            OpcPart main = PptxReader.FindMainPart(Package, Scope.Diagnostics);
            PptxVariant? variant = PptxReader.CheckMainContentType(main, Scope.Diagnostics);
            SourceFormat = PptxReader.ResolveSourceFormat(Package.Format, variant, main.Name.Value, _requested, Report!.Repairs);
        }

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

        if (_fixtureStages)
        {
            OtherXmlParts();
        }

        Scope.Diagnostics.ThrowIfAborted();
    }

    // The XML parts that no mapper above reads: the root element is checked against the kind of the part (PS2108), and a part that is not well-formed is kept as raw bytes (PS2103).
    private void OtherXmlParts()
    {
        foreach (DispatchedPart part in Parts!.Parts)
        {
            if (part.Row.Payload != PartPayload.Xml || part.Kind is PartKind.Presentation or PartKind.Slide or PartKind.SlideLayout or PartKind.SlideMaster
                or PartKind.NotesSlide or PartKind.NotesMaster or PartKind.HandoutMaster or PartKind.Theme || Unreadable.IsDropped(part.Node))
            {
                continue;
            }

            if (Unreadable.TryRead(part.Node, r => PackageRepairs.CheckRoot(part, r, Scope, Report), out DispatchedPart? checkedPart, out UnreadablePart? failure))
            {
                if (checkedPart!.Kind != part.Kind)
                {
                    UnknownRootParts.Add(part.Node.Name.Value);
                }
            }
            else
            {
                _ = Unreadable.KeepRaw(part, failure);
                RawParts.Add(part.Node.Name.Value);
            }
        }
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
