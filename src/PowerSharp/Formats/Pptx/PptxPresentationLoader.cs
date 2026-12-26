// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Fonts;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Repairs;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Shapes;
using PowerSharp.Themes;
using PowerSharp.Vba;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Builds a <see cref="Presentation"/> from a PPTX-family package (spec 21 sections 3.2 and 6.10, FR-PPTX-001, FR-PPTX-006, FR-PPTX-007, FR-PPTX-020, FR-PPTX-021,
/// FR-PPTX-025, IR-PPTX-002): it runs the stages of the reader in the order that the repairs need and hands every part to the mapper that owns it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The package is opened and its main part found; the variant is checked first (PS2118). Then: the package-level repairs, the part graph and the dispatch; the
/// custom XML items, which customer data refers to; the main part; the settings parts that are there; the slide masters, the notes master, the handout master and their themes;
/// the layouts; the comment authors; the slides with their comments; the layouts that only a slide names and blank layouts for masters without any; the binding of
/// each slide to its layout and its notes; the settings, property and label parts; and last the other XML parts, whose root element and well-formedness are checked. A part
/// that a repair drops or keeps as it was read is remembered for the save.
/// </para>
/// <para>
/// <b>Nothing is lost silently.</b> Elements without a mapper become preserved payloads of the node they belong to. Parts that no relationship of the model leads to, damaged
/// parts that a repair keeps, a table-styles part without a reader, further notes or handout masters and a slide that the slide list does not name (PS2119) are preserved parts
/// (<see cref="PreservedPartCopier"/>). Every other part of the package, for example a chart, stays a part of the open source package, which the save copies it from. Only a
/// page that cannot be read is dropped, with its diagnostic (PS2103).
/// </para>
/// <para>
/// <b>Lifetime.</b> The package stays open (D-155): the presentation owns the <see cref="PptxSourcePackage"/>. Binary parts are registered and not read.
/// </para>
/// <para>
/// <b>Lazy parts.</b> Chart and SmartArt parts are not opened at load (FR-PPTX-029), so damage inside one is reported when it is parsed, not by the pass over the other parts.
/// </para>
/// <para>
/// <b>Cancellation and limits.</b> The token is looked at between parts and every few thousand XML nodes inside one. The limits apply to the load as a whole; a load that
/// fails or is cancelled releases everything it opened. The caller's stream is never disposed.
/// </para>
/// </remarks>
internal sealed partial class PptxPresentationLoader
{
    private const int RootPeekBytes = 1024;

    private readonly LoadOptions _options;
    private readonly DocumentFormat _requested;
    private readonly int _workers;
    private readonly OperationScope _scope;
    private readonly PptxSourcePackage _source;
    private readonly Presentation _presentation;
    private readonly PackageRepairObserver _observer;
    private readonly LoadReportBuilder _report;
    private readonly PptxReadContext _context;
    private readonly UnreadablePartRepairs _unreadable;
    private readonly PageReadOptions _pageOptions;
    private readonly HyperlinkPartBindings _hyperlinks;
    private readonly Dictionary<PartGraphNode, PageShapeReaders> _shapeReaders = new(ReferenceEqualityComparer.Instance);
    private readonly PackageContent _content;
    private readonly LoadContext _load;
    private readonly Dictionary<PartGraphNode, SlideLayout> _layoutsByPart = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PartName, Slide> _slidesByPart = [];
    private readonly HashSet<PartGraphNode> _counted = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PartGraphNode> _checkedParts = new(ReferenceEqualityComparer.Instance);
    private readonly CancellationCheckpoint _checkpoint;
    private readonly SmartArt.LatePartReads _lateDiagramReads;
    private readonly SmartArt.DiagramPartClaims _diagramClaims;
    private ImagePartReader? _images;
    private ProgressScope? _progress;

    private PptxPresentationLoader(
        LoadOptions options,
        DocumentFormat requested,
        OperationScope scope,
        PptxSourcePackage source,
        Presentation presentation,
        PackageRepairObserver observer,
        LoadReportBuilder report,
        LazyPartRegistry lazy)
    {
        _options = options;
        _requested = requested;
        _workers = ParallelSlideParser.CountWorkers(options);
        _scope = scope;
        _source = source;
        _presentation = presentation;
        _observer = observer;
        _report = report;
        _content = source.Content;
        _content.Lazy = lazy;
        _context = new PptxReadContext(scope, _workers > 0 ? new PptxNameTable(isConcurrent: true) : null, conformance: source.Package.Conformance)
        {
            UnlistedLinkKept = () => presentation.NoteExternalResourceGap(ExternalResourceGaps.UnrecordedExternalRelationships),
        };
        _lateDiagramReads = new SmartArt.LatePartReads(source.Scope, source.Package.Conformance);
        _diagramClaims = new SmartArt.DiagramPartClaims(page => _content.Tracker!.MarkDirty(page));
        _unreadable = new UnreadablePartRepairs(_context, report, requested);
        _load = new LoadContext(options, scope.Diagnostics);

        // The readers of the children of a page are the rows of PptxElementHandlers and of the extension table, those of its shapes the rows of PageShapeReaders.
        _pageOptions = new PageReadOptions { Report = report };
        _hyperlinks = new HyperlinkPartBindings
        {
            SlideOfPart = part => _slidesByPart.GetValueOrDefault(part),
            CustomShowById = id => presentation.CustomShows.FindById(id),
            ReadAudio = ReadAudio,
        };
        _checkpoint = scope.CreateCheckpoint();
    }

    /// <summary>Loads a presentation.</summary>
    /// <param name="stream">The readable stream, at the start of the document. It is not disposed; see <see cref="PptxSourcePackage"/> for how long it must stay open.</param>
    /// <param name="format">The format that was asked for, a member of the PPTX family. The content decides what the source format is.</param>
    /// <param name="options">The validated options.</param>
    /// <param name="progress">Receives the progress: one phase that counts the parts of the package.</param>
    /// <param name="cancellationToken">A token that cancels the load.</param>
    /// <returns>The presentation, which owns the open package.</returns>
    /// <exception cref="CorruptDocumentException">The package or its main part is damaged, or a repair was refused by <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The package is another kind of document.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of <see cref="LoadOptions.Limits"/> was exceeded.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static Presentation Load(
        Stream stream,
        DocumentFormat format,
        LoadOptions options,
        IProgress<ProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        DiagnosticsOptions observed = PackageRepairObserver.Observe(options.Diagnostics, out PackageRepairObserver observer);
        var guard = RepairingDiagnosticsSink.Create(options with { Diagnostics = observed });
        return guard.Run(() =>
        {
            using var scope = new OperationScope(
                options.Limits,
                guard.Reporter,
                progress,
                options.TimeProvider,
                options.Blobs.TemporaryDirectory,
                cancellation: cancellationToken);
            Presentation presentation = scope.Run(load => Load(stream, format, options, observer, load));
            presentation.SetLoadDiagnostics(guard.Reporter.Complete());
            return presentation;
        });
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The presentation owns the blob store and the source package; a failure disposes them.")]
    private static Presentation Load(Stream stream, DocumentFormat format, LoadOptions options, PackageRepairObserver observer, OperationScope scope)
    {
        BlobStore? blobs = null;
        PptxSourcePackage? source = null;
        Presentation? presentation = null;
        try
        {
            blobs = new BlobStore(options.Blobs, scope.Diagnostics);
            long started = options.TimeProvider.GetTimestamp();
            source = PptxSourcePackage.Open(stream, options, format, blobs, scope);
            TimeSpan opening = options.TimeProvider.GetElapsedTime(started);
            using (source.LinkTo(scope))
            {
                var lazy = new LazyPartRegistry(source.Scope, blobs);
                var report = new LoadReportBuilder(new RepairLog(scope.Diagnostics), lazy, options.TimeProvider);
                report.AddElapsed(LoadStages.Container, opening < TimeSpan.Zero ? TimeSpan.Zero : opening);

                // The variant check comes before every other repair (spec 21, open question 38).
                OpcPart main = PptxReader.FindMainPart(source.Package, scope.Diagnostics, format);
                source.Variant = PptxReader.CheckMainContentType(main, scope.Diagnostics, format);
                if (source.IsDecrypted && options.Format is null && format == DocumentFormat.Pptx && source.Variant is { } variant)
                {
                    // The container hides the variant, so that the format is only the name of the family here, and the content does not contradict it.
                    format = variant.Format;
                }

                DocumentFormat sourceFormat = PptxReader.ResolveSourceFormat(source.Package.Format, source.Variant, main.Name.Value, format, report.Repairs);

                presentation = new Presentation(new DeterministicIds(options.IdSeed ?? SeedOf(main)));
                presentation.AdoptBlobStore(blobs);
                presentation.AttachSourcePackage(source);
                using (DecryptedPackage? encryption = source.TakeEncryption())
                {
                    if (encryption is not null)
                    {
                        presentation.Security.RecordLoaded(encryption.Encryption, encryption.Password);
                    }
                }

                presentation.SourceFormat = sourceFormat;
                presentation.SourceConformance = ConformanceDetector.Detect(source.Package);
                new PptxPresentationLoader(options, format, scope, source, presentation, observer, report, lazy).Run(main);
            }

            source.ReleaseCharges();
            return presentation;
        }
        catch (Exception exception)
        {
            presentation?.Dispose();
            source?.Dispose();
            blobs?.Dispose();
            switch (exception)
            {
                case OperationCanceledException:
                    // The reads of the package run in an operation of their own that the load cancels; the load knows whether the caller or the time limit was the cause.
                    scope.CreateCheckpoint().Check();
                    break;
                case PowerSharpException:
                    _ = PptxReader.Tag(exception, format);
                    break;
                case XmlException malformed:
                    // Every mapper turns malformed XML into the repair of its part; this is the net under them, so that no load ends with an exception of the XML reader.
                    PptxReader.ThrowCorrupt(
                        scope.Diagnostics,
                        format,
                        DiagnosticDescriptors.PartUnreadable.Code,
                        "A part of the package is not well-formed XML.",
                        new DiagnosticLocation(Line: malformed.LineNumber > 0 ? malformed.LineNumber : null),
                        malformed);
                    break;
            }

            throw;
        }
    }

    private static Guid SeedOf(OpcPart main)
    {
        using Stream content = main.OpenRead();
        return DeterministicIds.SeedFromMainPart(content);
    }

    // ---- the stages ---------------------------------------------------------------------------------------------------------------------------------------------------

    private void Run(OpcPart mainPart)
    {
        PackageRepairResult parts = PackageRepairs.Run(_source.Package, _scope, _report, _observer);
        _content.Parts = parts;
        if (!parts.TryGetPart(mainPart.Name, out DispatchedPart? main))
        {
            // The graph starts at the same relationship as the search for the main part, so it has the part unless the two disagree about a damaged name.
            PptxReader.ThrowCorrupt(
                _scope.Diagnostics,
                _requested,
                PptxReader.NoMainPartCode,
                "The main part " + MessageText.Sanitize(mainPart.Name.Value) + " cannot be reached through the relationships of the package.",
                new DiagnosticLocation(PartName: mainPart.Name.Value));
        }

        _content.Main = main.Node;
        _content.Tracker = SourcePartTracker.RegisterGraph(parts.Graph, _presentation.SourceConformance ?? OoxmlConformance.Transitional);
        _progress = _scope.Progress.BeginPhase(ProgressPhase.Reading, 1.0, parts.Parts.Count, ProgressUnit.Parts);
        if (_options.Scope == LoadScope.PropertiesOnly)
        {
            RunPropertiesOnly(parts, main.Node);
            return;
        }

        using (_report.Time(LoadStages.Parse))
        {
            RegisterContentParts(parts);
            PresentationPartReadResult presentation = ReadMainPart(main.Node);
            StructureFindings findings = StructureRepairs.FindParts(_context, main.Node, presentation, _report);
            _content.Settings = findings.Settings;
            ReadPages(main.Node, presentation);
            ReadSettings(main.Node, findings.Settings);
            ReadProperties(parts);
            ReadLabels(parts);
            AttachVbaProject(main.Node);
            CheckOtherParts(parts);
            Preserve(parts, presentation, findings);
        }

        Finish();
    }

    // The binary parts are registered without reading them, the lazy parts get their handles, and the custom XML items become members of the model, because the customer data
    // of the presentation and of the pages refers to them.
    private void RegisterContentParts(PackageRepairResult parts)
    {
        _content.Binaries = new BinaryPartRegistrar(_presentation.Blobs, _source.Scope, RangesOf());
        foreach (RegisteredBinaryPart part in _content.Binaries.Register(parts.Parts))
        {
            Count(part.Dispatched.Node);
        }

        _ = _content.Lazy!.AttachAll(parts.Parts);
        _images = new ImagePartReader(_presentation, _content.Binaries, _scope.Diagnostics);
        _content.Images = _images;
        _content.CustomXml = CustomXmlMapper.Read(_context, parts.Parts, _presentation, _content.Tracker);
    }

    // Where the stored binary parts lie in the file, so that their blobs are ranges of it; a flat package has no such ranges.
    private PackagePartRanges? RangesOf()
    {
        if (_source.Package.Format != PackageFormat.Zip)
        {
            return null;
        }

        using Stream scan = _source.Document.OpenRead();
        using var zip = ZipPackageReader.Open(scan, _source.Scope, ZipRecoveryMode.OnFailure);
        return PackagePartRanges.FromZip(zip, _source.Document.OpenRead);
    }

    private PresentationPartReadResult ReadMainPart(PartGraphNode main)
    {
        // The root is checked with a reader of its own; the reader of the part then starts before the root, so that it sees the attributes that markup compatibility hands out there.
        PptxReader.OpenMainPart(_context, main.Part, _requested).Dispose();
        var mapper = new PresentationPartReader(_context, _presentation, main, _report, customerData: ReadPresentationCustomerData);
        try
        {
            using PptxPartReader reader = _context.OpenPart(main.Part);
            PresentationPartReadResult result = mapper.Read(reader);
            while (reader.Read())
            {
                // The rest of the part is read so that malformed XML anywhere in it fails the load.
            }

            _content.MainResult = result;
            _content.MainMce = reader.Mce.PartContext;
            EmbeddedFontListMapper.Read(
                _context,
                _presentation,
                main.Part,
                part => _content.Binaries!.TryGet(part.Name, out RegisteredBinaryPart? font) ? new BinaryPartSource(font!, _content.Binaries, _presentation.Blobs) : null,
                _source.Package.GetPart);
            Count(main);
            return result;
        }
        catch (XmlException exception)
        {
            PptxReader.ThrowMalformedMainPart(_scope.Diagnostics, _requested, main.Name.Value, exception);
            throw; // Not reached.
        }
    }

    private void ReadPresentationCustomerData(PptxReadContext context, PptxPartReader reader, object owner)
    {
        CustomerDataMapper.Read(context, reader, new CustomerDataReadScope(_content.Main!, _content.CustomXml!, _content.Tags), _presentation.CustomData);
    }

    // ---- pages --------------------------------------------------------------------------------------------------------------------------------------------------------

    private void ReadPages(PartGraphNode main, PresentationPartReadResult presentation)
    {
        PartGraphNode[] slideParts = [.. presentation.Slides.Select(static slide => slide.Part)];
        foreach (PresentationPagePart<Slide> slide in presentation.Slides)
        {
            // A link to a slide further on finds it; one to a slide that is dropped later loses its target with it.
            _ = _slidesByPart.TryAdd(slide.Part.Name, slide.Page);
        }

        using IDisposable? ahead = ParallelSlideParser.Start(_context, slideParts, _workers, _source.Scope);
        List<SlideMasterPartReadResult> masters = ReadMasters(presentation, slideParts);
        foreach (SlideMasterPartReadResult master in masters)
        {
            foreach (MasterLayoutPart entry in master.Layouts)
            {
                ReadLayout(entry);
            }
        }

        ReadAuthors(main);
        PartGraphNode? fallback = masters.SelectMany(static master => master.Layouts).Select(static layout => layout.Part).FirstOrDefault(_layoutsByPart.ContainsKey);
        var slides = new List<(Slide Slide, SlidePartReadResult Read)>(presentation.Slides.Count);
        foreach (PresentationPagePart<Slide> page in presentation.Slides)
        {
            if (TryReadPage(
                page.Part,
                PartKind.Slide,
                (reader, options) => SlidePartMapper.Read(_context, reader, page.Page, page.Part, fallback, options),
                out SlidePartReadResult? slide,
                out UnreadablePart? failure))
            {
                slides.Add((page.Page, slide));
                AddPage(page.Page, page.Part, slide.Layout);
                ReadThemeOverride(page.Page, page.Part);
                ReadComments(page.Page, page.Part);
            }
            else
            {
                _unreadable.DropSlide(page.Page, failure);
            }
        }

        using (_report.Time(LoadStages.Repair))
        {
            foreach (MasterLayoutPart entry in StructureRepairs.AttachUnlistedLayouts(_context, slides.Select(static slide => slide.Read), masters, _report, _unreadable))
            {
                ReadLayout(entry);
            }

            _ = StructureRepairs.AddBlankLayouts(_context, _presentation, masters, _report);
        }

        Bind(slides);
    }

    private List<SlideMasterPartReadResult> ReadMasters(PresentationPartReadResult presentation, PartGraphNode[] slideParts)
    {
        var masters = new List<SlideMasterPartReadResult>(presentation.Masters.Count);
        var themes = new List<MasterThemeBinding>();
        var claimed = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        foreach (PresentationPagePart<SlideMaster> page in presentation.Masters)
        {
            if (TryReadPage(
                page.Part,
                PartKind.SlideMaster,
                (reader, options) => SlideMasterPartMapper.Read(_context, reader, page.Page, page.Part, options, claimed),
                out SlideMasterPartReadResult? master,
                out UnreadablePart? failure))
            {
                masters.Add(master);
                AddPage(page.Page, page.Part, master.Layout);
                themes.Add(new MasterThemeBinding(page.Page, page.Part.Name, master.ThemePart));
            }
            else
            {
                _unreadable.DropMaster(page.Page, failure, slideParts);
            }
        }

        SlideMasterPartMapper.AttachLayouts(_context, masters);
        if (presentation.NotesMaster is { } notes)
        {
            if (TryReadPage(
                notes.Part,
                PartKind.NotesMaster,
                (reader, options) => NotesMasterPartMapper.Read(_context, reader, notes.Page, notes.Part, options),
                out NotesMasterPartReadResult? read,
                out UnreadablePart? failure))
            {
                AddPage(notes.Page, notes.Part, read.Layout);
                themes.Add(new MasterThemeBinding(notes.Page, notes.Part.Name, read.ThemePart));
            }
            else
            {
                _unreadable.DropMaster(notes.Page, failure, slideParts);
            }
        }

        if (presentation.HandoutMaster is { } handout)
        {
            if (TryReadPage(
                handout.Part,
                PartKind.HandoutMaster,
                (reader, options) => HandoutMasterPartMapper.Read(_context, reader, handout.Page, handout.Part, options),
                out HandoutMasterPartReadResult? read,
                out UnreadablePart? failure))
            {
                AddPage(handout.Page, handout.Part, read.Layout);
                themes.Add(new MasterThemeBinding(handout.Page, handout.Part.Name, read.ThemePart));
            }
            else
            {
                _unreadable.DropMaster(handout.Page, failure, slideParts);
            }
        }

        ThemePartWiring.Read(_context, themes, _content.Themes, _content.Tracker, _report, new ThemeImages(_images!, _presentation));
        foreach (MasterThemeBinding theme in themes)
        {
            Count(theme.ThemePart);
            switch (theme.Master)
            {
                case SlideMaster slideMaster:
                    RegisterHolders(ThemeNodes.Of(slideMaster.Theme));
                    break;
                case NotesMaster notesMaster:
                    RegisterHolders(ThemeNodes.Of(notesMaster.Theme));
                    break;
                case HandoutMaster handoutMaster:
                    RegisterHolders(ThemeNodes.Of(handoutMaster.Theme));
                    break;
                default:
                    break;
            }
        }

        return masters;
    }

    private void ReadLayout(MasterLayoutPart entry)
    {
        if (TryReadPage(
            entry.Part,
            PartKind.SlideLayout,
            (reader, options) => SlideLayoutPartMapper.Read(_context, reader, entry.Layout, entry.Part, options),
            out SlideLayoutPartReadResult? layout,
            out UnreadablePart? failure))
        {
            _layoutsByPart[entry.Part] = entry.Layout;
            AddPage(entry.Layout, entry.Part, layout.Layout);
            ReadThemeOverride(entry.Layout, entry.Part);
        }
        else
        {
            _unreadable.DropLayout(entry.Layout, failure);
        }
    }

    // Links each slide to its layout, or to the first layout of the master when the layout could not be read, and to its notes slide, and gives the notes slides a master.
    private void Bind(List<(Slide Slide, SlidePartReadResult Read)> slides)
    {
        string? firstNotes = null;
        foreach ((Slide slide, SlidePartReadResult read) in slides)
        {
            if (read.LayoutPart is { } layoutPart)
            {
                slide.Layout = _unreadable.TryRebind(layoutPart, out SlideLayout? rebound) ? rebound : _layoutsByPart.GetValueOrDefault(layoutPart);
            }

            if (slide.Layout is null && _presentation.Masters.SelectMany(static master => master.Layouts).FirstOrDefault() is { } first)
            {
                // The relationship leads to a part that is no layout of a master that was read.
                string name = _source.Pages[slide].Part.Name.Value;
                _scope.Diagnostics.Report(DiagnosticDescriptors.SlideLayoutMissing, new DiagnosticLocation(PartName: name), default, name);
                slide.Layout = first;
            }

            if (read.NotesPart is not { } notesPart || _unreadable.IsDropped(notesPart))
            {
                continue;
            }

            var notes = new NotesSlide(_presentation);
            if (TryReadPage(
                notesPart,
                PartKind.NotesSlide,
                (reader, options) => NotesSlidePartMapper.Read(_context, reader, notes, notesPart, options),
                out NotesSlidePartReadResult? notesRead,
                out UnreadablePart? failure))
            {
                slide.Notes = notes;
                firstNotes ??= notesPart.Name.Value;
                AddPage(notes, notesPart, notesRead.Layout);
                ReadThemeOverride(notes, notesPart);
            }
            else
            {
                _unreadable.DropNotesSlide(failure);
            }
        }

        _ = NotesMasterPartMapper.EnsureForNotesSlides(_context, _presentation, firstNotes is not null, firstNotes);
    }

    private bool TryReadPage<T>(
        PartGraphNode part,
        PartKind kind,
        Func<PptxPartReader, PageReadOptions, T> read,
        [NotNullWhen(true)] out T? result,
        [NotNullWhen(false)] out UnreadablePart? failure)
        where T : class
    {
        _checkpoint.Check();
        if (!HasExpectedRoot(part, kind, out bool isOtherKind))
        {
            // PS2108: the page that the part should have been leaves the model. The part itself is an unknown part, kept as read, unless it is a sound part of the kind that
            // another relationship gives it: then it stays what it is there.
            if (!isOtherKind)
            {
                _ = _content.KeptRaw.Add(part.Name);
            }

            result = null;
            failure = new UnreadablePart(part, new DiagnosticLocation(PartName: part.Name.Value), new XmlException("The root element of the part is not the one of its kind."))
            {
                HasUnexpectedRoot = true,
                IsOtherKind = isOtherKind,
            };
            Count(part);
            return false;
        }

        var hyperlinks = new RelationshipHyperlinkHost(part.Part.Relationships, _hyperlinks);
        var shapes = new PageShapeReaders(
            _images!.CreateHost(part.Part.Relationships),
            hyperlinks,
            id => FindContentPart(part, id),
            target => _source.Package.GetPart(PartName.Parse(target.PartName))?.OpenRead(),
            new Objects.ObjectReadBindings(
                _presentation,
                name => _content.Binaries!.TryGet(name, out RegisteredBinaryPart? binary) ? () => _content.Binaries!.GetBlobId(binary!) : null,
                _source.Package.GetPart),
            new SmartArt.DiagramPartResolver(
                part.Part.Relationships,
                _source.Package.GetPart,
                new SmartArt.DataPartRelationships(_images.CreateHost, relationships => new RelationshipHyperlinkHost(relationships, _hyperlinks)),
                _lateDiagramReads,
                _diagramClaims,
                part.Name)
            {
                IdSeed = _presentation.Ids.Seed,
            },
            new Charts.ChartPartResolver(
                part.Part.Relationships,
                _source.Package.GetPart,
                _images.CreateHost,
                relationships => new RelationshipHyperlinkHost(relationships, _hyperlinks),
                _lateDiagramReads)
            {
                IsOffice2007 = () => _presentation.Properties.Extended.AppVersion?.StartsWith("12.", StringComparison.Ordinal) == true,
            });
        _shapeReaders[part] = shapes;
        var customerData = new CustomerDataReadScope(part, _content.CustomXml!, _content.Tags);
        shapes.NonVisual.CustomDataReader = (services, reader, shape) =>
        {
            CustomerDataMapper.Read(services.Context, reader, customerData, shape.CreateCustomData(_presentation));
            return true;
        };
        using var canonical = CanonicalNodeWriter.ForRead(shapes, _scope);
        PageReadOptions options = _pageOptions with
        {
            ShapeSeams = shapes.Seams,
            BlipHost = shapes.Blips,
            HyperlinkHost = hyperlinks,
            Canonical = canonical.Write,
            FindSound = id => FindSound(part, id),
            CustomerData = customerData,
        };
        bool succeeded = _unreadable.TryRead(part, reader => read(reader, options), out result, out failure);
        Count(part);
        return succeeded;
    }

    // Looks at the root element with a reader of its own, because the mapper must start before the root: what markup compatibility hands out there is preserved. A part that is
    // not well-formed before its root is left to the read. The root must be the one of the kind that the part was dispatched to and of the kind of the page that is read from it:
    // a damaged relationship can lead to a sound part of another kind.
    private bool HasExpectedRoot(PartGraphNode part, PartKind kind, out bool isOtherKind)
    {
        isOtherKind = false;
        if (!_content.Parts!.TryGetPart(part.Name, out DispatchedPart? dispatched))
        {
            return true;
        }

        try
        {
            using Stream content = part.Part.OpenRead();
            // The root stands in the first bytes, so the reader gets small buffers whatever the length of the part.
            using XmlReader reader = _context.OpenUninterpreted(content, part.Name.Value, length: Math.Min(part.Part.Length ?? RootPeekBytes, RootPeekBytes));
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return true;
            }

            DiagnosticLocation location = reader is IXmlLineInfo info && info.HasLineInfo()
                ? new DiagnosticLocation(PartName: part.Name.Value, Line: info.LineNumber, Column: info.LinePosition)
                : new DiagnosticLocation(PartName: part.Name.Value);
            if (PackageRepairs.CheckRoot(dispatched, reader.NamespaceURI, reader.LocalName, _scope, _report, location, _requested).Kind != dispatched.Kind)
            {
                return false;
            }

            DispatchedPart expected = dispatched with { Row = PptxPartTable.Get(kind) };
            isOtherKind = PackageRepairs.CheckRoot(expected, reader.NamespaceURI, reader.LocalName, _scope, _report, location, _requested).Kind != kind;
            return !isOtherKind;
        }
        catch (XmlException)
        {
            return true;
        }
    }
    private void AddPage(SlideBase page, PartGraphNode part, PagePartLayout layout)
    {
        PageShapeReaders shapes = _shapeReaders[part];
        shapes.Complete(page);
        shapes.Controls.Read(_context, page, part.Name.Value);
        _source.AddPage(page, new SourcePage(part, layout, shapes));
        _content.Tracker!.Register(page, part.Name);
    }

    // The part that a p:contentPart shows, or null when its relationship does not lead to a part of the package.
    private PartReference? FindContentPart(PartGraphNode part, string relationshipId)
    {
        return part.Part.Relationships.GetById(relationshipId) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } name } relationship
            && _source.Package.GetPart(name) is { ContentType.Length: > 0 } target
            ? new PartReference(relationshipId, relationship.Type, name.Value, target.ContentType)
            : null;
    }

    // The audio of a transition or an animation. The bytes stay in the package; only their identity is read. A damaged part counts as missing, because the package layer has reported it.
    private BlobId? FindSound(PartGraphNode part, string relationshipId)
    {
        if (part.Part.Relationships.GetById(relationshipId) is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } name }
            || !_content.Binaries!.TryGet(name, out RegisteredBinaryPart? binary))
        {
            return null;
        }

        try
        {
            return _content.Binaries.GetBlobId(binary!);
        }
        catch (CorruptDocumentException)
        {
            return null;
        }
    }

    // The sound of a hyperlink, which the model holds in memory: each link has a copy of its own, so every read counts against the memory budget of the load.
    private ReadOnlyMemory<byte>? ReadAudio(PartName name)
    {
        if (_source.Package.GetPart(name) is not { } part)
        {
            return null;
        }

        using Stream content = part.OpenRead();
        using var copy = new MemoryStream();
        byte[] buffer = new byte[81920];
        for (int read = content.Read(buffer); read > 0; read = content.Read(buffer))
        {
            _checkpoint.Check();
            if (copy.Length + read > Array.MaxLength)
            {
                return null;
            }

            _scope.Budget.Charge(LimitIds.MemoryBudgetBytes, read);
            copy.Write(buffer, 0, read);
        }

        return copy.ToArray();
    }

    // The inventory of preserved content lists the nodes of a theme too (FR-PPTX-110).
    private void RegisterHolders(IEnumerable<ModelNode> nodes)
    {
        foreach (ModelNode node in nodes)
        {
            if (node.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(node);
            }
        }
    }

    private void ReadThemeOverride(SlideBase page, PartGraphNode part)
    {
        if (ThemeOverridePartMapper.ReadForPage(_context, page, part, _content.Themes, _content.Tracker, _report, new ThemeImages(_images!, _presentation)) is { } themeOverride)
        {
            RegisterHolders(ThemeNodes.Of(themeOverride));
        }

        Count(CommonSlideDataMapper.FindRelated(part, PartKind.ThemeOverride));
    }

    // ---- comments -----------------------------------------------------------------------------------------------------------------------------------------------------

    private void ReadAuthors(PartGraphNode main)
    {
        ReadPartsOf(main, PartKind.CommentAuthors, (reader, part, recorder) =>
        {
            int before = _presentation.CommentAuthors.Count;
            _ = LegacyCommentAuthorsMapper.Read(_context, reader, _presentation, recorder);
            RegisterAdded(_presentation.CommentAuthors, before, part);
        });
        ReadPartsOf(main, PartKind.ModernAuthors, (reader, part, recorder) =>
        {
            int before = _presentation.CommentAuthors.Count;
            _ = ModernAuthorsMapper.Read(_context, reader, _presentation, recorder);
            RegisterAdded(_presentation.CommentAuthors, before, part);
        });
    }

    // The comments of a slide are read after its shapes, because a modern comment can be anchored to one.
    private void ReadComments(Slide slide, PartGraphNode slidePart)
    {
        ReadPartsOf(slidePart, PartKind.LegacyComments, (reader, part, recorder) =>
        {
            int before = slide.CommentsOrNull?.Count ?? 0;
            _ = LegacyCommentsMapper.Read(_context, reader, slide, recorder);
            RegisterAdded(slide.CommentsOrNull, before, part);
        });
        ReadPartsOf(slidePart, PartKind.ModernComments, (reader, part, recorder) =>
        {
            int before = slide.CommentsOrNull?.Count ?? 0;
            _ = ModernCommentsMapper.Read(_context, reader, slide, recorder);
            RegisterAdded(slide.CommentsOrNull, before, part);
        });
    }

    private void RegisterAdded<T>(IReadOnlyList<T>? items, int before, PartGraphNode part)
        where T : ModelNode
    {
        if (items is null)
        {
            return;
        }

        for (int i = before; i < items.Count; i++)
        {
            _content.Tracker!.Register(items[i], part.Name);
        }
    }

    private void ReadPartsOf(PartGraphNode owner, PartKind kind, Action<PptxPartReader, PartGraphNode, PreservedXmlRecorder> read)
    {
        foreach (PartGraphEdge edge in owner.Outgoing)
        {
            // A part that two relationships name is read once.
            if (PresentationPartReader.IsKind(edge, kind) && !_checkedParts.Contains(edge.Target))
            {
                _ = ReadWithRecorder(edge.Target, kind, read);
            }
        }
    }

    // ---- settings, properties, macros ---------------------------------------------------------------------------------------------------------------------------------

    private void ReadSettings(PartGraphNode main, SettingsPartsFound settings)
    {
        if (settings.PresentationProperties is { } properties
            && ReadWithRecorder(properties, PartKind.PresentationProperties, (reader, _, recorder) => PresPropsPartMapper.Read(_context, reader, _presentation, recorder)))
        {
            _content.ImageSettings = _presentation.ImageSettings;
            _content.ChartPropertiesFollowDataPoint = _presentation.ChartPropertiesFollowDataPoint;
        }

        if (settings.PresentationProperties is { } show && IsOfKind(show, PartKind.PresentationProperties))
        {
            // Also when the part could not be read: an edit of the model then replaces it, and nothing else does.
            _content.Tracker!.Register(_presentation.SlideShow, show.Name);
            _content.Tracker.Register(_presentation.Print, show.Name);
        }

        if (settings.ViewProperties is { } view && IsOfKind(view, PartKind.ViewProperties))
        {
            _ = ReadWithRecorder(view, PartKind.ViewProperties, (reader, part, recorder) => ViewPropsPartMapper.Read(_context, reader, _presentation, recorder, id => SlideOf(part, id)));
            _content.Tracker!.Register(_presentation.ViewProperties, view.Name);
        }

        _content.TableStyles = TableStylesPartMapper.Read(_context, _presentation, settings.TableStyles, report: _report);

        // The identifier belongs to the relationships of the part that holds it (ISO/IEC 29500-2); the ones of the main part are the fallback for writers that mix them up.
        Slide? SlideOf(PartGraphNode part, string relationshipId)
        {
            return (part.FindOutgoing(relationshipId) ?? main.FindOutgoing(relationshipId)) is { } edge && _slidesByPart.GetValueOrDefault(edge.Target.Name) is { IsAttached: true } slide
                ? slide
                : null;
        }
    }

    private void ReadProperties(PackageRepairResult parts)
    {
        DocumentProperties properties = _presentation.Properties;
        if (FindReadable(parts, PartKind.CoreProperties) is { } core)
        {
            using Stream content = core.Part.OpenRead();
            CorePropertiesMapper.Read(content, _scope, core.Name, properties.Core);
            _content.Tracker!.Register(properties.Core, core.Name);
        }

        if (FindReadable(parts, PartKind.ExtendedProperties) is { } extended)
        {
            using PptxPartReader reader = _context.OpenPart(extended.Part);
            ExtendedPropertiesMapper.Read(_context, reader, properties.Extended, _report);
            _content.Tracker!.Register(properties.Extended, extended.Name);
        }

        if (FindReadable(parts, PartKind.CustomProperties) is { } custom)
        {
            using PptxPartReader reader = _context.OpenPart(custom.Part);
            CustomPropertiesMapper.Read(_context, reader, properties, _report);
            _content.Tracker!.Register(properties, custom.Name);
        }

        RegisterHolders([properties, properties.Core, properties.Extended]);
    }

    // The label metadata part, and then the custom properties that older versions keep the labels in (FR-SEC-182).
    private void ReadLabels(PackageRepairResult parts)
    {
        _content.Labels = LabelInfoWiring.Read(_context, parts.Parts, _presentation.Security, _content.Tracker, _report);
        _ = MsipPropertyMapper.Read(_presentation.Security, _presentation.Properties.Custom, labelInfoPartExists: _content.Labels is not null, _scope.Diagnostics);
    }

    // The first part of a kind that a package relationship leads to, when its XML is sound.
    private PartGraphNode? FindReadable(PackageRepairResult parts, PartKind kind)
    {
        foreach (PartGraphEdge edge in parts.Graph.PackageEdges)
        {
            if (PresentationPartReader.IsKind(edge, kind))
            {
                return CheckPart(edge.Target, kind) ? edge.Target : null;
            }
        }

        return null;
    }

    private void AttachVbaProject(PartGraphNode main)
    {
        if (VbaProjectLocator.FindInPackage(new VbaPackageView(main, this)) is { } project && !_load.TryDrop(EmbeddedBinaryKind.VbaProject))
        {
            OpcPart? part = main.Part.Relationships
                .Where(VbaPartWriter.IsProjectRelationship)
                .Select(relationship => relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } ? _source.Package.GetPart(target) : null)
                .FirstOrDefault(static candidate => candidate is not null && VbaProjectLocator.IsProjectContentType(candidate.ContentType));
            _presentation.AttachVbaProjectReader(new VbaProjectReader(
                project, _source.Scope, _options.Vba, part is null ? null : () => VbaSignatureLocator.FindParts(_source.Package, part, _source.Scope)));
        }
    }

    // ---- the other parts ----------------------------------------------------------------------------------------------------------------------------------------------

    // The last pass: the XML parts that no mapper has checked. A part with another root than its kind is an unknown part (PS2108); one that is not well-formed is kept as it is
    // (PS2103). Parts that are parsed on first access are left for that moment.
    private void CheckOtherParts(PackageRepairResult parts)
    {
        foreach (DispatchedPart part in parts.Parts)
        {
            bool hasRepairOfItsOwn = part.Kind is PartKind.Presentation or PartKind.Slide or PartKind.SlideLayout or PartKind.SlideMaster or PartKind.NotesSlide
                or PartKind.NotesMaster or PartKind.HandoutMaster or PartKind.Theme;
            if (part.Row.Payload == PartPayload.Xml
                && !hasRepairOfItsOwn
                && !LazyPartRegistry.SpecifiedKinds.Contains(part.Kind)
                && !_unreadable.IsDropped(part.Node)
                && !(part.Kind == PartKind.ThemeOverride && _content.Themes.IsUnusable(part.Node.Name)))
            {
                _ = CheckPart(part.Node, part.Kind);
            }

            Count(part.Node);
        }
    }

    // Reads a part to its end before a mapper sees it, so that a damaged part never leaves half of its content in the model, and checks its root element. Once per part.
    private bool CheckPart(PartGraphNode part, PartKind kind)
    {
        if (!IsOfKind(part, kind))
        {
            return false;
        }


        if (!_checkedParts.Add(part))
        {
            return !_content.KeptRaw.Contains(part.Name);
        }

        _checkpoint.Check();
        Count(part);
        if (!_content.Parts!.TryGetPart(part.Name, out DispatchedPart? dispatched))
        {
            return false;
        }

        if (_unreadable.TryScan(
            part,
            ignoreDtd: dispatched.Kind == PartKind.CoreProperties,
            out (string Namespace, string LocalName, DiagnosticLocation Location) root,
            out UnreadablePart? failure))
        {
            DispatchedPart result = PackageRepairs.CheckRoot(dispatched, root.Namespace, root.LocalName, _scope, _report, root.Location, _requested);
            if (result.Kind == dispatched.Kind)
            {
                return true;
            }
        }
        else
        {
            _ = _unreadable.KeepRaw(dispatched, failure);
        }

        _ = _content.KeptRaw.Add(part.Name);
        return false;
    }

    // A part of another kind than the one that a damaged relationship gives it is not that part (PS2108); it is checked, repaired and kept as what it is.
    private bool IsOfKind(PartGraphNode part, PartKind kind)
    {
        if (!_content.Parts!.TryGetPart(part.Name, out DispatchedPart? dispatched) || dispatched.Kind == kind)
        {
            return true;
        }

        _ = _report.Repairs.Report(DiagnosticDescriptors.UnexpectedRootElement, part.Name.Value);
        _scope.Diagnostics.ThrowIfAborted();
        return false;
    }
    private bool ReadWithRecorder(PartGraphNode part, PartKind kind, Action<PptxPartReader, PartGraphNode, PreservedXmlRecorder> read)
    {
        if (!CheckPart(part, kind))
        {
            return false;
        }

        SourcePartNode node = _source.GetPartNode(_presentation, part.Name);
        using PptxPartReader reader = _context.OpenPart(part.Part);
        var recorder = new PreservedXmlRecorder(reader, node, _scope, _report);
        read(reader, part, recorder);
        while (reader.Read())
        {
            // The recorder receives what follows the content that the mapper read.
        }

        recorder.Complete();
        _content.Tracker!.Register(node, part.Name);
        if (node.HasPreserved)
        {
            _presentation.RegisterPreservedHolder(node);
        }

        return true;
    }

    private void Preserve(PackageRepairResult parts, PresentationPartReadResult presentation, StructureFindings findings)
    {
        var unread = new HashSet<PartName>(_content.KeptRaw);
        unread.UnionWith(presentation.ExtraMasterParts.Select(static part => part.Name));
        unread.UnionWith(findings.UnlistedSlides.Select(static part => part.Name));
        _content.Preserved = PreservedPartCopier.Collect(parts.Graph, parts.Parts, _scope, IsModelled);
        _presentation.SetPreservedParts(_content.Preserved);
        if (_content.Preserved.Parts.Length > 0)
        {
            _report.AddPreserved(PreservedContentKind.Part, _content.Preserved.Parts.Length);
        }

        bool IsModelled(PartName? owner, Relationship relationship)
        {
            if (relationship.TargetMode == TargetMode.External)
            {
                return true;
            }

            if (!PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row) || _content.TableStyles!.KeepsAsRead(owner, relationship))
            {
                return false;
            }

            return relationship.ResolvedTarget is not { } target
                || (!unread.Contains(target) && !(row.Kind == PartKind.ThemeOverride && _content.Themes.IsUnusable(target)));
        }
    }

    private void Finish()
    {
        _content.Dropped = [.. _unreadable.DroppedParts.Where(part => !_content.KeptRaw.Contains(part.Name))];
        _load.ReportDroppedBinaries();
        ReportOptions();
        _progress!.Complete();
        _scope.Diagnostics.ThrowIfAborted();
        _presentation.SetLoadReport(_report.Build());
        _presentation.EditDiagnostics = _options.Diagnostics.CreateReporter();
        _presentation.ChartOptions = _options.Charts;
        _presentation.ChartResources = _options.Resources;
        _presentation.Slides.Limits = _options.Limits;
        _presentation.RegisterShapeCloneListener(new ShapeReadStateCloner(_source));
        _content.FirstShown = PptxPresentationSaver.FirstShown(_presentation.Slides);
        _content.Tracker!.Attach(_presentation);
        _presentation.MarkLoaded();
    }

    // Options that ask for something the load does not do are reported, so that nobody relies on them. Those that only make a load faster say so in their documentation.
    private void ReportOptions()
    {
        if (!_load.DropEmbeddedBinaries)
        {
            return;
        }

        var objects = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        var controls = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        foreach (DispatchedPart part in _content.Parts!.Parts)
        {
            foreach (PartGraphEdge edge in part.Node.Outgoing)
            {
                // The workbook of a chart is a package too, but the data of the chart and no embedded object.
                if (PresentationPartReader.IsKind(edge, PartKind.OleObject) || (PresentationPartReader.IsKind(edge, PartKind.EmbeddedPackage) && part.Kind is not (PartKind.Chart or PartKind.ChartEx)))
                {
                    _ = objects.Add(edge.Target);
                }
                else if (PresentationPartReader.IsKind(edge, PartKind.ActiveXControl))
                {
                    _ = controls.Add(edge.Target);
                }
            }
        }

        _load.ReportKeptBinaries(objects.Count, controls.Count);
    }

    // Progress counts each part of the graph once, when the load is done with it.
    private void Count(PartGraphNode? part)
    {
        if (part is not null && _counted.Add(part))
        {
            _progress?.Advance(1, part.Name.Value);
        }
    }

    // ---- the VBA project ----------------------------------------------------------------------------------------------------------------------------------------------

    private sealed class VbaPackageView : IVbaPackageView
    {
        private readonly PptxPresentationLoader _loader;

        public VbaPackageView(PartGraphNode main, PptxPresentationLoader loader)
        {
            _loader = loader;
            MainPartRelationships =
            [
                .. main.Part.Relationships.Select(static relationship => new VbaPackageRelationship(
                    relationship.Type,
                    relationship.ResolvedTarget?.Value ?? string.Empty,
                    relationship.TargetMode == TargetMode.External)),
            ];
        }

        public IReadOnlyList<VbaPackageRelationship> MainPartRelationships { get; }

        public string? GetContentType(string partName)
        {
            return Find(partName)?.ContentType;
        }

        public IBlobSource? GetPart(string partName)
        {
            return Find(partName) is { } part && _loader._content.Binaries!.TryGet(part.Name, out RegisteredBinaryPart? registered)
                ? new BinaryPartSource(registered!, _loader._content.Binaries, _loader._presentation.Blobs)
                : null;
        }

        private OpcPart? Find(string partName)
        {
            return PartName.TryParse(partName, out PartName name, out _) ? _loader._source.Package.GetPart(name) : null;
        }
    }

    // The bytes of a registered binary part as a blob source that reads nothing until it is opened.
    private sealed class BinaryPartSource : IBlobSource
    {
        private readonly RegisteredBinaryPart _part;
        private readonly BinaryPartRegistrar _registrar;
        private readonly BlobStore _blobs;

        public BinaryPartSource(RegisteredBinaryPart part, BinaryPartRegistrar registrar, BlobStore blobs)
        {
            _part = part;
            _registrar = registrar;
            _blobs = blobs;
        }

        public long Length => !_part.IsResolved && _part.Length is { } declared ? declared : Resolve().Length;

        public Stream OpenRead()
        {
            return Resolve().OpenRead();
        }

        private IBlobSource Resolve()
        {
            return _blobs.Get(_registrar.GetBlobId(_part));
        }
    }
}
