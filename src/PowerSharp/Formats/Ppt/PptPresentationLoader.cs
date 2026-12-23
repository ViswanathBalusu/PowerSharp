// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security.Rc4;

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

    private readonly LoadOptions _options;
    private readonly PptLoadOptions _pptOptions = new();
    private readonly OperationScope _scope;
    private readonly DiagnosticsReporter _reporter;
    private readonly Presentation _presentation;
    private readonly DocumentFormat _format;

    private PptPresentationLoader(LoadOptions options, DocumentFormat format, OperationScope scope, Presentation presentation)
    {
        _options = options;
        _format = format;
        _scope = scope;
        _reporter = scope.Diagnostics;
        _presentation = presentation;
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
        Stream stream, DocumentFormat format, LoadOptions options, IProgress<ProgressInfo>? progress = null, CancellationToken cancellationToken = default)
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
            var pptOptions = new PptLoadOptions();
            var reader = PptReader.Open(file, source.FileName, pptOptions, scope, decryptor);
            presentation = new Presentation(new DeterministicIds(options.IdSeed ?? SeedOf(reader.Document)));
            presentation.AdoptBlobStore(blobs);
            presentation.SourceFormat = format;
            new PptPresentationLoader(options, format, scope, presentation).Run(reader);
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

    private void Run(PptReader ppt)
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
        var report = PptLoadReportBuilder.For(_format, _pptOptions);
        List<Slide> slides = AddSlides(lists);
        PptLoadContext context = CreateContext(ppt, document, info, slides, lists, report, classifier);
        ProgressScope progress = _scope.Progress.BeginPhase(ProgressPhase.Reading, 1.0, lists.Masters.Count + slides.Count, ProgressUnit.Slides);

        ReadMasters(context, lists, progress);
        ReadNotesAndHandoutMasters(context, info.Atom);
        ReadSlides(context, lists, slides, progress);
        foreach (SlideMaster master in _presentation.Masters)
        {
            context.Layouts.EnsureLayout(master);
        }

        _ = PropertySetMapper.MapStreams(ppt.Streams, _presentation.Properties, _reporter, ppt.Limits);

        // The places of the fonts are in what the container was read from, which is the decrypted object and not the stream when the file is encrypted.
        _ = info.Fonts.RegisterEmbeddedFonts(_presentation.Blobs, () => new MemoryStream(ToArray(document.Reader.Tail(0)), writable: false));
        Finish(report, progress);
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
        RecordClassifier classifier)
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

        KinsokuMapper.Apply(reader, kinsoku, kinsoku9, _presentation);
        var group = DrawingGroup.Read(ppt, reader, drawingGroup, _presentation, _reporter);
        var pictures = new BulletPictures(reader, bullets, group.Blips);
        var text = new TextMappingContext(info.Fonts, _reporter, report);
        var byId = new Dictionary<uint, Slide>(slides.Count);
        for (int i = 0; i < slides.Count; i++)
        {
            _ = byId.TryAdd(lists.Slides[i].SlideId, slides[i]);
        }

        var links = new TextInteractiveMapper(reader, info.ExternalObjects, byId.GetValueOrDefault, slides, _reporter);
        DocumentTextDefaults textDefaults = TextDefaultsMapper.Apply(reader, environment, info.DocInfo, _presentation.DefaultTextStyle, text, pictures.Get);
        var layouts = new LayoutSynthesis(
            info.Atom?.SlideWidthUnits ?? DefaultWidth, info.Atom?.SlideHeightUnits ?? DefaultHeight, _scope.Limits.MaxLayoutsPerMaster, _reporter);
        var context = new PptLoadContext
        {
            Presentation = _presentation,
            Reporter = _reporter,
            DocumentReader = reader,
            DocumentRecord = document.Record,
            Store = ppt.Store,
            Drawings = new DrawingReader(group),
            Text = text,
            Filler = new TextBodyFiller(text, ppt.Limits, links, pictures.Get),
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
        var entries = new List<(MasterListEntry Entry, SlideMaster Master)>();
        var withIds = new List<SlideMaster>();
        foreach (MasterListEntry entry in lists.Masters)
        {
            if (!entry.IsTitleMaster)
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
            PptMaster read = context.TryGetObject(entry.PersistIdRef, PersistObjectRecordKind.MainMaster, out PersistObject item)
                ? MainMasterReader.Read(context, item.Reader, item.Record, master)
                : new PptMaster(master, context.Defaults.Styles);
            context.AddMaster(entry.MasterId, new PptMasterTarget(read, null, read.Scheme));
            progress.Advance();
        }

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
