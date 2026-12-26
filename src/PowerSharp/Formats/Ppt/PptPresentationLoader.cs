// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Actions;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Media;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Review;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security.Rc4;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Builds a <see cref="Presentation"/> from a PowerPoint 97-2003 file (spec 22 section 6.1): it opens the file, reads the document container, makes all
/// pages, and then reads the masters, the title masters, the notes and handout masters, the slides and their notes.
/// </summary>
/// <remarks>
/// All pages exist before the first one is read, so that a link can lead to any slide. The file is read as a whole and closed when the load ends; the
/// caller's stream is never disposed.
/// </remarks>
internal sealed class PptPresentationLoader
{
    private const uint FirstMasterId = 0x80000000;

    // The programmable tag with the records of PowerPoint 2007.
    private const string DocumentTagName = "___PPT12";

    private readonly LoadOptions _options;
    private readonly OperationScope _scope;
    private readonly DiagnosticsReporter _reporter;
    private readonly Presentation _presentation;
    private readonly ShapePackageStates _packages = new();
    private readonly DocumentFormat _format;

    private PptPresentationLoader(LoadOptions options, DocumentFormat format, OperationScope scope, Presentation presentation)
    {
        _options = options;
        _format = format;
        _scope = scope;
        _reporter = scope.Diagnostics;
        _presentation = presentation;
        _presentation.PptShapePackages = _packages;
    }

    /// <summary>Loads a presentation.</summary>
    /// <param name="stream">The readable stream, at the start of the document. It is not disposed.</param>
    /// <param name="format">The format, a member of the PPT family.</param>
    /// <param name="options">The options.</param>
    /// <param name="progress">Receives the progress: one phase that counts the pages.</param>
    /// <param name="cancellationToken">A token that cancels the load.</param>
    /// <returns>The presentation.</returns>
    /// <exception cref="CorruptDocumentException">The file is damaged beyond repair, or <see cref="RepairPolicy.Strict"/> refused a repair.</exception>
    /// <exception cref="UnsupportedFormatException">The file is a PowerPoint 95 or older presentation.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of <see cref="LoadOptions.Limits"/> was exceeded.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static Presentation Load(
        Stream stream,
        DocumentFormat format,
        LoadOptions options,
        IProgress<ProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var guard = RepairingDiagnosticsSink.Create(options);
        return guard.Run(() =>
        {
            using var scope = new OperationScope(
                options.Limits,
                guard.Reporter,
                progress,
                options.TimeProvider,
                options.Blobs.TemporaryDirectory,
                cancellation: cancellationToken);
            Presentation presentation = scope.Run(load => Load(stream, format, options, load));
            presentation.SetLoadDiagnostics(guard.Reporter.Complete());
            return presentation;
        });
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The presentation owns the blob store; a failure disposes both.")]
    private static Presentation Load(Stream stream, DocumentFormat format, LoadOptions options, OperationScope scope)
    {
        BlobStore? blobs = null;
        Presentation? presentation = null;
        try
        {
            blobs = new BlobStore(options.Blobs, scope.Diagnostics);
            using DocumentSource source = SourceOpener.Open(stream, options, blobs, scope);
            using Stream file = source.OpenRead();
            using var decryptor = new PptPersistDecryptor(options, scope);
            var reader = PptReader.Open(file, source.FileName, options.Ppt, scope, decryptor);
            EncryptedSummaryContent? properties = reader.Store.IsEncrypted ? OperationTelemetry.Decrypt(format, () => Decrypt(reader, decryptor)) : null;
            presentation = new Presentation(new DeterministicIds(options.IdSeed ?? SeedOf(reader.Document)));
            presentation.AdoptBlobStore(blobs);
            presentation.SourceFormat = format;
            decryptor.RecordIn(presentation.Security, encryptsDocumentProperties: properties is not null);
            new PptPresentationLoader(options, format, scope, presentation).Run(reader, properties, file);
            return presentation;
        }
        catch
        {
            presentation?.Dispose();
            blobs?.Dispose();
            throw;
        }
    }

    private static Guid SeedOf(ReadOnlyMemory<byte> document)
    {
        return DeterministicIds.SeedFromMainPart(document.Span);
    }

    // The streams next to the document that are encrypted with it: the pictures (FR-SEC-075) and, if the file has them there, the properties (FR-SEC-076). The size of both is limited when
    // they are opened.
    private static EncryptedSummaryContent? Decrypt(PptReader ppt, PptPersistDecryptor decryptor)
    {
        ppt.Store.OpenEncryptionSession();
        if (!ppt.Store.IsSessionOpen)
        {
            return null;
        }

        if (ppt.Streams.Pictures is { } pictures)
        {
            ppt.Streams.DecryptedPictures = decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(ReadAll(pictures)));
        }

        return ppt.Streams.File.Root.GetStream(EncryptedSummaryStream.StreamName) is { } summary ? decryptor.DecryptEncryptedSummary(ReadAll(summary)) : null;
    }

    private static byte[] ReadAll(CfbStreamEntry entry)
    {
        using Stream stream = entry.OpenRead();
        byte[] content = new byte[stream.Length];
        stream.ReadExactly(content);
        return content;
    }

    private void Run(PptReader ppt, EncryptedSummaryContent? properties, Stream file)
    {
        var classifier = new RecordClassifier(_reporter);
        if (ppt.Store.TryGet(ppt.Directory.DocumentPersistId, PersistObjectRecordKind.Document, out PersistObject document) != PersistLookupStatus.Found)
        {
            // PptReader.Open failed already when there is no document container; this is the net under it.
            PptErrors.ThrowCorrupt(
                _reporter,
                DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist,
                "The file has no document container.",
                PptStreamSet.PowerPointDocumentName);
        }

        DocumentContainerInfo info = DocumentContainerReader.Read(document, _reporter, classifier);
        info.ApplyTo(_presentation);
        SlideLists lists = SlideListReader.Read(ppt.Store, document, _reporter);
        var report = PptLoadReportBuilder.For(_format, _options.Ppt);
        List<Slide> slides = AddSlides(lists);
        SlideShowSettingsMapper.AddShows(document.Reader, document.Record, IndexSlides(lists, slides), _presentation, _reporter);
        using RoundTripPayloads? payloads = _options.Ppt.UseRoundTripRecords ? new RoundTripPayloads(_presentation, _scope, _options.Blobs.TemporaryDirectory) : null;
        PptLoadContext context = CreateContext(ppt, document, info, slides, lists, report, classifier, payloads);
        ProgressScope progress = _scope.Progress.BeginPhase(ProgressPhase.Reading, 1.0, lists.Masters.Count + slides.Count, ProgressUnit.Slides);

        ReadDocumentRecords(payloads, document, info);
        if (payloads is not null)
        {
            // Zooms look for their sections, so the sections are there before the slides are read.
            DowngradedDocumentTag.Apply(payloads, document.Reader, info.DocInfo, [.. lists.Slides.Select(static slide => slide.SlideId)], IndexSlides(lists, slides), _presentation, _reporter);
        }

        ReadMasters(context, lists, progress);
        ReadNotesAndHandoutMasters(context, info.Atom);
        ReadSlides(context, lists, slides, progress);
        foreach (SlideMaster master in _presentation.Masters)
        {
            context.Layouts.EnsureLayout(master);
        }

        // The flags of the media count only where the timing that was read says nothing.
        context.Media.ApplyPlayback();
        context.Sounds.RegisterAll();
        bool isComplete = AttachBinaries(ppt, info);
        var source = PptSourceDocument.Read(ppt.Streams, _presentation.Blobs);
        if (source is { HasSignatures: true })
        {
            // The list of the signatures says what the file had, also when the load left out content; only a complete one can be written again.
            BlobId signed = Keep(file);
            _presentation.Security.Signatures.FileSignatures = BinarySignatures.CreateVerifier(_presentation.Blobs, signed, _options);
            source = isComplete ? source with { SignedFile = signed } : source;
        }

        _presentation.PptSource = source;
        SlideShowSettingsMapper.Apply(document.Reader, document.Record, _presentation);
        ViewSettingsMapper.Apply(document.Reader, info.DocInfo, ppt.Store.LastViewType, _presentation);
        ProgTagMapper.ApplyDocument(document.Reader, info.DocInfo, _presentation, _reporter);
        PreservedHolders.Register(_presentation);

        _ = properties is null
            ? PropertySetMapper.MapStreams(ppt.Streams, _presentation.Properties, _reporter, ppt.Limits)
            : EncryptedSummaryStream.MapProperties(properties, _presentation.Properties, _reporter, ppt.Limits);

        // The places of the fonts are in what the container was read from, which is the decrypted object and not the stream when the file is encrypted.
        IReadOnlyList<RegisteredEmbeddedFont> fonts = info.Fonts.RegisterEmbeddedFonts(
            _presentation.Blobs, () => new MemoryStream(ToArray(document.Reader.Tail(0)), writable: false));
        LoadEmbeddedFonts(info.Fonts, fonts);
        Finish(report, progress);
        _presentation.PptLoad = new PptLoadFacts(ppt.Directory.UserEditCount, payloads?.Use ?? new PptRoundTripUse(), report.Approximated);
        _packages.Watch(_presentation);
    }

    // The styles of one entry follow each other.
    private void LoadEmbeddedFonts(FontTable table, IReadOnlyList<RegisteredEmbeddedFont> fonts)
    {
        for (int i = 0; i < fonts.Count;)
        {
            int index = fonts[i].FontIndex;
            var styles = new IBlobSource?[4];
            for (; i < fonts.Count && fonts[i].FontIndex == index; i++)
            {
                styles[(int)fonts[i].Style] = _presentation.Blobs.Get(fonts[i].Blob);
            }

            FontEntry entry = table[index];
            _presentation.Fonts.LoadEmbeddedFont(new EmbeddedFont(entry.ToTextFont(), styles[0], styles[1], styles[2], styles[3]));
        }
    }

    private void ReadDocumentRecords(RoundTripPayloads? payloads, PersistObject document, DocumentContainerInfo info)
    {
        if (payloads is null)
        {
            return;
        }

        var records = RoundTripRecordSet.Read(document.Reader, document.Record);
        if (RoundTripStylesReader.ReadTableStyles(payloads, records, _presentation) && records.Find(RecordType.RoundTripCustomTableStyles12Atom) is { } styles)
        {
            PreservedRecords.Add(_presentation.Settings, document.Reader, styles);
        }

        if (info.DocInfo.FindTag(DocumentTagName)?.Data is { } data)
        {
            RoundTripStylesReader.ApplyDocumentFlags(document.Reader, RoundTripRecordSet.Read(document.Reader, data), _presentation.Settings);
        }
    }

    private static Dictionary<uint, Slide> IndexSlides(SlideLists lists, List<Slide> slides)
    {
        // The identifiers of the file, of which a repeated one stands for its first slide.
        var index = new Dictionary<uint, Slide>(slides.Count);
        for (int i = 0; i < slides.Count; i++)
        {
            _ = index.TryAdd(lists.Slides[i].SlideId, slides[i]);
        }

        return index;
    }

    // The streams were read by their places in the file, so its position is free.
    private BlobId Keep(Stream file)
    {
        file.Position = 0;
        return _presentation.Blobs.Add(file);
    }

    // As for PPTX, DropEmbeddedBinaries drops the macros; objects and controls are kept and reported. Returns whether nothing was dropped.
    private bool AttachBinaries(PptReader ppt, DocumentContainerInfo info)
    {
        var load = new LoadContext(_options, _reporter);
        if (VbaStorageLocator.Find(info.DocInfo, ppt.Store, ppt.Limits, _reporter) is { } project && !load.TryDrop(EmbeddedBinaryKind.VbaProject))
        {
            VbaStorageLocator.Attach(project, _presentation, _options, _reporter);
        }

        load.ReportDroppedBinaries();
        load.ReportKeptBinaries(Count(ExternalObjectKind.OleEmbed), Count(ExternalObjectKind.Control));
        return load.DroppedCount == 0;

        int Count(ExternalObjectKind kind)
        {
            int count = 0;
            foreach (ExternalObjectEntry _ in info.ExternalObjects.OfKind(kind))
            {
                count++;
            }

            return count;
        }
    }

    private static byte[] ToArray(ReadOnlySequence<byte> document)
    {
        return document.IsSingleSegment && MemoryMarshal.TryGetArray(document.First, out ArraySegment<byte> segment) && segment.Offset == 0 && segment.Count == segment.Array!.Length
            ? segment.Array
            : document.ToArray();
    }

    private void Finish(PptLoadReportBuilder report, ProgressScope progress)
    {
        progress.Complete();
        _reporter.ThrowIfAborted();
        _presentation.SetConversionReport(report.Build());
        _presentation.EditDiagnostics = _options.Diagnostics.CreateReporter();
        _presentation.ChartOptions = _options.Charts;
        _presentation.ChartResources = _options.Resources;
        _presentation.Slides.Limits = _options.Limits;
        _presentation.MarkLoaded();
    }

    private PptLoadContext CreateContext(
        PptReader ppt,
        PersistObject document,
        DocumentContainerInfo info,
        List<Slide> slides,
        SlideLists lists,
        PptLoadReportBuilder report,
        RecordClassifier classifier,
        RoundTripPayloads? payloads)
    {
        RecordReader reader = document.Reader;
        RecordEntry? environment = null;
        RecordEntry? drawingGroup = null;
        RecordEntry? kinsoku = null;
        foreach (RecordEntry child in reader.Children(document.Record))
        {
            if (child.Header.Type == (ushort)RecordType.Environment)
            {
                environment ??= child;
            }
            else if (child.Header.Type == (ushort)RecordType.DrawingGroup)
            {
                drawingGroup ??= child;
            }
        }

        if (environment is { } defaults)
        {
            kinsoku = FindRecord(reader.Children(defaults), RecordType.Kinsoku);
        }

        RecordEntry? kinsoku9 = null;
        RecordEntry? bullets = null;
        if (info.DocInfo.FindTag(TextExtensionMapper.TagNames[0])?.Data is { } extension)
        {
            kinsoku9 = FindRecord(reader.Walk(extension.BodyOffset, extension.EndOffset), RecordType.Kinsoku);
            bullets = FindRecord(reader.Walk(extension.BodyOffset, extension.EndOffset), RecordType.BlipCollection9);
        }

        var sounds = new PptSounds(info.Sounds, reader, _presentation);
        KinsokuMapper.Apply(reader, kinsoku, kinsoku9, _presentation);
        var group = DrawingGroup.Read(ppt, reader, drawingGroup, _presentation, _reporter, report);
        group.OleObjects = new OleObjectMapper(reader, info.ExternalObjects, ppt.Store, _presentation, ppt.Limits, _reporter);
        group.Controls = new ControlMapper(reader, info.ExternalObjects, ppt.Store, _presentation, ppt.Limits, _reporter);
        group.Media = new MediaFrameMapper(reader, info.ExternalObjects, sounds);
        var pictures = new BulletPictures(reader, bullets, group.Blips);
        var text = new TextMappingContext(info.Fonts, _reporter, report);
        var byId = new Dictionary<uint, Slide>(slides.Count);
        for (int i = 0; i < slides.Count; i++)
        {
            _ = byId.TryAdd(lists.Slides[i].SlideId, slides[i]);
        }

        var specialActions = new SpecialActionMapper(_presentation.CustomShows);
        var actions = new InteractiveInfoMapper(
            new ExHyperlinkMapper(
                reader, info.ExternalObjects, info.DocInfo.FindTag(TextExtensionMapper.TagNames[0])?.Data, byId.GetValueOrDefault, slides, specialActions),
            specialActions,
            sounds.GetHyperlinkSound,
            _reporter);
        DocumentTextDefaults textDefaults = TextDefaultsMapper.Apply(reader, environment, info.DocInfo, _presentation.DefaultTextStyle, text, pictures.Get);

        // A size that is not positive is not that of the presentation either; the placeholders of a title slide are shares of it.
        (long slideWidth, long slideHeight) = info.Atom is { HasSlideSize: true } atom ? (atom.SlideWidthUnits, atom.SlideHeightUnits) : (DefaultWidth, DefaultHeight);
        var layouts = new LayoutSynthesis(slideWidth, slideHeight, _scope.Limits.MaxLayoutsPerMaster, _reporter);
        var context = new PptLoadContext
        {
            Presentation = _presentation,
            Reporter = _reporter,
            DocumentReader = reader,
            DocumentRecord = document.Record,
            Store = ppt.Store,
            Sounds = sounds,
            Comments = new CommentMapper(reader, info.DocInfo, _presentation, _reporter),
            Media = group.Media,
            Drawings = new DrawingReader(group) { RoundTrip = payloads is null ? null : new ShapeRoundTripMapper(payloads, _presentation, _reporter, _packages) },
            RoundTrip = payloads,
            MaxLayoutsPerMaster = _scope.Limits.MaxLayoutsPerMaster,
            LegacyAnimation = _options.Ppt.LegacyAnimation,
            TimingLimits = TimingLimits.From(_scope.Limits),
            Text = text,
            Filler = new TextBodyFiller(text, ppt.Limits, new TextInteractiveMapper(actions), pictures.Get),
            Actions = actions,
            Defaults = textDefaults,
            OutlineExtensions = TextExtensionMapper.ReadOutline(reader, info.DocInfo),
            Layouts = layouts,
            FreeStyles = new FreeTextStyles(_presentation.DefaultTextStyle),
            DerivedMasters = new DerivedMasterFactory(layouts, _scope.Limits.MaxMasters, _reporter),
            Classifier = classifier,
            SlideHeadersFooters = HeadersFooters.Find(reader, document.Record, HeadersFooters.SlidesInstance) ?? HeadersFooters.None,
            NotesHeadersFooters = HeadersFooters.Find(reader, document.Record, HeadersFooters.NotesInstance) ?? HeadersFooters.None,
            OmitOnTitleSlides = info.Atom?.OmitTitlePlace ?? false,
            Now = _options.TimeProvider.GetLocalNow().DateTime,
        };
        layouts.PlaceholderCreated = (master, shape) =>
        {
            if (context.StylesOf(master) is { } styles && shape.Placeholder is { } marker)
            {
                PageShapeSink.ApplyLayoutStyle(context, styles, shape, marker);
            }
        };
        return context;
    }

    // The slide of a file without a DocumentAtom: 10 by 7.5 inches.
    private const int DefaultWidth = 5760;
    private const int DefaultHeight = 4320;

    private static RecordEntry? FindRecord(RecordReader.RecordWalk walk, RecordType type)
    {
        foreach (RecordEntry record in walk)
        {
            if (record.Header.Type == (ushort)type)
            {
                return record;
            }
        }

        return null;
    }

    private List<Slide> AddSlides(SlideLists lists)
    {
        PptLimits.Require(_reporter, LimitIds.MaxSlides, _scope.Limits.MaxSlides, lists.Slides.Count);
        var slides = new List<Slide>(lists.Slides.Count);
        foreach (SlideListEntry entry in lists.Slides)
        {
            slides.Add(new Slide(_presentation) { PageId = entry.SlideId });
        }

        foreach (PageIdRepair repair in _presentation.PageIds.ReserveFileIds(slides))
        {
            int index = slides.IndexOf((Slide)repair.Page);
            DocumentReports.Report(
                _reporter, DiagnosticDescriptors.BrokenSlideMasterOrNotesReference, lists.Slides[index].Offset, "slide identifier renumbered");
        }

        _presentation.Slides.AttachRangeAt(0, slides);
        return slides;
    }

    private void ReadMasters(PptLoadContext context, SlideLists lists, ProgressScope progress)
    {
        var found = new List<(uint MasterId, PersistObject Item)>();
        foreach (MasterListEntry entry in lists.Masters)
        {
            if (!entry.IsTitleMaster && context.TryGetObject(entry.PersistIdRef, PersistObjectRecordKind.MainMaster, out PersistObject item))
            {
                found.Add((entry.MasterId, item));
            }
        }

        Dictionary<uint, ContentMaster> contents = ContentMasterReader.Find(context, found);
        var entries = new List<(MasterListEntry Entry, SlideMaster Master)>();
        var withIds = new List<SlideMaster>();
        foreach (MasterListEntry entry in lists.Masters)
        {
            if (!entry.IsTitleMaster && !contents.ContainsKey(entry.MasterId))
            {
                PptLimits.Require(_reporter, LimitIds.MaxMasters, _scope.Limits.MaxMasters, entries.Count + 1L);
                var master = new SlideMaster(_presentation);
                if (entry.MasterId >= FirstMasterId)
                {
                    master.PageId = entry.MasterId;
                    withIds.Add(master);
                }

                entries.Add((entry, master));
            }
        }

        _ = _presentation.PageIds.ReserveFileIds(withIds);
        if (entries.Count == 0)
        {
            var master = new SlideMaster(_presentation);
            _ = _presentation.PageIds.AssignNewId(master);
            _presentation.Masters.AttachLast(master);
            MainMasterReader.ApplyTheme(context, master.Theme, null, null, null);
            context.AddMaster(0, new PptMasterTarget(new PptMaster(master, context.Defaults.Styles), null, null));
        }

        foreach ((MasterListEntry entry, SlideMaster master) in entries)
        {
            if (entry.MasterId < FirstMasterId)
            {
                _ = _presentation.PageIds.AssignNewId(master);
            }

            _presentation.Masters.AttachLast(master);
        }

        foreach ((MasterListEntry entry, SlideMaster master) in entries)
        {
            bool exists = context.TryGetObject(entry.PersistIdRef, PersistObjectRecordKind.MainMaster, out PersistObject item);
            PptMaster read = exists ? MainMasterReader.Read(context, item.Reader, item.Record, master) : new PptMaster(master, context.Defaults.Styles);
            context.AddMaster(entry.MasterId, new PptMasterTarget(read, null, read.Scheme));
            if (exists)
            {
                ContentMasterReader.AddLayouts(context, read, item, contents);
            }

            progress.Advance();
        }

        progress.Advance(contents.Count);

        foreach (MasterListEntry entry in lists.Masters)
        {
            if (entry.IsTitleMaster)
            {
                if (context.TryGetObject(entry.PersistIdRef, PersistObjectRecordKind.Slide, out PersistObject item))
                {
                    context.AddMaster(entry.MasterId, TitleMasterReader.Read(context, item.Reader, item.Record));
                }

                progress.Advance();
            }
        }
    }

    private void ReadNotesAndHandoutMasters(PptLoadContext context, DocumentAtomInfo? atom)
    {
        if (atom is { NotesMasterPersistIdRef: not 0 } && context.TryGetObject(atom.NotesMasterPersistIdRef, PersistObjectRecordKind.Notes, out PersistObject notes))
        {
            var master = new NotesMaster(_presentation);
            _ = _presentation.SetNotesMaster(master);
            NotesReader.ReadMaster(context, notes.Reader, notes.Record, master);
        }

        if (atom is { HandoutMasterPersistIdRef: not 0 }
            && context.TryGetObject(atom.HandoutMasterPersistIdRef, PersistObjectRecordKind.Handout, out PersistObject handout))
        {
            var master = new HandoutMaster(_presentation);
            _ = _presentation.SetHandoutMaster(master);
            HandoutReader.Read(context, handout.Reader, handout.Record, master);
        }
    }

    private void ReadSlides(PptLoadContext context, SlideLists lists, List<Slide> slides, ProgressScope progress)
    {
        for (int i = 0; i < slides.Count; i++)
        {
            SlideListEntry entry = lists.Slides[i];
            if (context.TryGetObject(entry.PersistIdRef, PersistObjectRecordKind.Slide, out PersistObject item))
            {
                SlideReader.Read(context, item.Reader, item.Record, entry, slides[i]);
            }
            else
            {
                DocumentReports.Report(_reporter, DiagnosticDescriptors.BrokenSlideMasterOrNotesReference, entry.Offset, "slide without a container");
                slides[i].Layout = context.Layouts.GetOrCreate(context.FirstMaster!.Master, (uint)Tables.PptSlideGeometry.Blank, []);
            }

            if (entry.Notes is { } notes && context.TryGetObject(notes.PersistIdRef, PersistObjectRecordKind.Notes, out PersistObject notesItem))
            {
                _ = _presentation.EnsureNotesMaster();
                NotesReader.Read(context, notesItem.Reader, notesItem.Record, slides[i]);
            }

            progress.Advance();
        }
    }
}
