// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx.Repairs;

/// <summary>A part that is not well-formed XML, as <see cref="UnreadablePartRepairs.TryRead{T}"/> found it.</summary>
/// <param name="Part">The part, as a node of the part graph.</param>
/// <param name="Location">Where the XML reader stopped: the part, and the line and position when the reader knows them.</param>
/// <param name="Cause">The failure of the XML reader.</param>
internal sealed record UnreadablePart(PartGraphNode Part, DiagnosticLocation Location, XmlException Cause)
{
    /// <summary>
    /// Gets a value indicating whether the XML of the part is sound but its root element is another than its kind has. That was reported as PS2108 already, and the part is kept
    /// as an unknown part (spec 21 section 6.10); only the page that it should have been leaves the model, the way it does for a part that is not well-formed.
    /// </summary>
    public bool HasUnexpectedRoot { get; init; }

    /// <summary>
    /// Gets a value indicating whether the part is a sound part of another kind, which a damaged relationship names as a page. Only the page leaves the model then: the part does
    /// not join <see cref="UnreadablePartRepairs.DroppedParts"/>, because it is read and written as what it is.
    /// </summary>
    public bool IsOtherKind { get; init; }
}

/// <summary>
/// The repair PS2103 of the repair catalog of spec 21 section 6.10 (FR-PPTX-240): what a load does with a part that is not well-formed XML, by the kind of the part.
/// A slide or a notes slide is dropped, a slide with its notes slide and its comments; a layout is dropped and the slides that use it are bound to the first layout of
/// its master; a master that slides depend on fails the load, an unused master is dropped; a theme is replaced by the default theme (PS0801); any other part is kept as
/// its raw bytes, uninterpreted. Each repair is reported once per part, through the <see cref="RepairLog"/> of the load when there is one.
/// </summary>
/// <remarks>
/// <para>
/// <b>Finding the damage.</b> <see cref="TryRead{T}"/> runs the reader of a part (one of the part mappers) and then reads the part to its end, so that malformed XML anywhere
/// in it is found, as <see cref="PptxReader.ReadMainPart"/> does for the main part. A failure of the XML reader is returned rather than thrown, and nothing is reported:
/// the repair depends on the kind of the part, so the loader calls the method of the kind. The model node that the mapper was filling may hold half of the part; every
/// repair of a page discards that node, so nothing half-read stays in the presentation. The diagnostics that the mapper reported before the failure stay reported.
/// </para>
/// <para>
/// <b>Pages.</b> <see cref="DropSlide"/> detaches the slide from <see cref="Presentation.Slides"/> (custom shows, sections, the outline and hyperlinks follow, as for any
/// removed slide) and lists its part, its notes-slide part and its comment parts in <see cref="DroppedParts"/>: the loader does not read them and the save does not write
/// them. <see cref="DropNotesSlide"/> lists the notes-slide part; the slide keeps no notes. <see cref="DropLayout"/> detaches the layout from its master and remembers the
/// master, so that <see cref="TryRebind"/> gives the slides whose layout part it was the first layout the master has when they are bound, which is the blank layout of
/// PS2121 when the dropped layout was the master's only one. <see cref="DropMaster"/> fails the load when slides depend on the master (see the method) and otherwise
/// detaches it.
/// </para>
/// <para>
/// <b>Themes.</b> The theme reader does this repair itself: <see cref="Themes.ThemePartWiring.Read"/> scans each theme part before it reads it and, for one that is not
/// well-formed, reports PS2103 for the theme part and PS0801 for the master, which keeps the default theme.
/// </para>
/// <para>
/// <b>Other parts.</b> <see cref="KeepRaw"/> dispatches the part to <see cref="PartKind.Unknown"/>, as PS2108 does: the part is preserved as read, with its
/// relationships, and no model content comes from it.
/// </para>
/// <para>
/// <b>Strict.</b> Every repair is reported, and the operation checked for an abort, before the model changes: under <see cref="RepairPolicy.Strict"/> the
/// <see cref="RepairingDiagnosticsSink"/> makes PS2103 (marked "strict fails") abort the operation, so the load stops with the presentation untouched and
/// <see cref="RepairingDiagnosticsSink.Run{TResult}"/> turns the abort into <see cref="CorruptDocumentException"/>. A master with dependents fails the load under every policy.
/// </para>
/// <para>An instance belongs to one load and one thread.</para>
/// </remarks>
internal sealed class UnreadablePartRepairs
{
    private readonly PptxReadContext _context;
    private readonly LoadReportBuilder? _report;
    private readonly DocumentFormat _format;
    private readonly List<PartGraphNode> _dropped = [];
    private readonly HashSet<PartGraphNode> _droppedSet = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PartGraphNode, SlideMaster?> _droppedLayouts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the repairs of one load.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="report">The report of the load, whose repair log takes PS2103 once per part; <see langword="null"/> to report through the reporter of the operation.</param>
    /// <param name="format">The format that is being read, recorded on the exception of a load that fails.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public UnreadablePartRepairs(PptxReadContext context, LoadReportBuilder? report = null, DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _report = report;
        _format = format;
    }

    /// <summary>Gets the parts that the repairs dropped, in the order they were dropped: the loader does not read them and the save does not write them.</summary>
    public IReadOnlyList<PartGraphNode> DroppedParts => _dropped;

    /// <summary>Tells whether a repair dropped a part.</summary>
    /// <param name="part">The part.</param>
    /// <returns><see langword="true"/> when the part is one of <see cref="DroppedParts"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public bool IsDropped(PartGraphNode part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return _droppedSet.Contains(part);
    }

    /// <summary>
    /// Reads a part with the reader of its kind and then to its end; a part that is not well-formed XML is returned as a failure instead of an exception, and nothing is
    /// reported.
    /// </summary>
    /// <typeparam name="T">What the reader of the part gives.</typeparam>
    /// <param name="part">The part, which must hold XML.</param>
    /// <param name="read">The reader of the content of this part only; it gets a reader before the first node.</param>
    /// <param name="result">What <paramref name="read"/> gave, or <c>default</c> when the part is not well-formed.</param>
    /// <param name="failure">Where and why the part is not well-formed, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the part was read to its end.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> or <paramref name="read"/> is <see langword="null"/>.</exception>
    public bool TryRead<T>(PartGraphNode part, Func<PptxPartReader, T> read, out T? result, [NotNullWhen(false)] out UnreadablePart? failure)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            using PptxPartReader reader = _context.OpenPart(part.Part);
            result = read(reader);
            while (reader.Read())
            {
                // The rest of the part is read so that malformed XML after the content the reader wanted is found too.
            }

            failure = null;
            return true;
        }
        catch (XmlException exception)
        {
            result = default;
            failure = new UnreadablePart(part, Locate(part, exception), exception);
            return false;
        }
    }

    /// <summary>
    /// Reads a part to its end without interpreting it, not even its markup compatibility, and finds its root element; nothing is reported. A part is scanned before a mapper
    /// fills the model from it, and a part that no mapper reads is only scanned, whatever its vocabulary.
    /// </summary>
    /// <param name="part">The part, which must hold XML.</param>
    /// <param name="ignoreDtd">Whether a document type declaration is passed over, as the reader of the core properties does, instead of making the part malformed.</param>
    /// <param name="root">The namespace (Strict names translated) and the local name of the root element, and where it is.</param>
    /// <param name="failure">Where and why the part is not well-formed, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the part is well-formed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public bool TryScan(
        PartGraphNode part,
        bool ignoreDtd,
        out (string Namespace, string LocalName, DiagnosticLocation Location) root,
        [NotNullWhen(false)] out UnreadablePart? failure)
    {
        ArgumentNullException.ThrowIfNull(part);
        root = (string.Empty, string.Empty, new DiagnosticLocation(PartName: part.Name.Value));
        try
        {
            using NamespaceNormalizingReader reader = _context.OpenForCheck(part.Part, ignoreDtd, out Stream? opened);
            using Stream? content = opened;
            CancellationCheckpoint checkpoint = _context.Scope.CreateCheckpoint(PptxReadContext.CancellationInterval);
            while (reader.Read())
            {
                checkpoint.Tick();
                if (root.LocalName.Length == 0 && reader.NodeType == XmlNodeType.Element)
                {
                    DiagnosticLocation location = root.Location;
                    if (reader.HasLineInfo())
                    {
                        location = location with { Line = reader.LineNumber, Column = reader.LinePosition };
                    }

                    root = (reader.NamespaceURI, reader.LocalName, location);
                    if (reader.IsChecked)
                    {
                        break;
                    }
                }
            }

            failure = null;
            return true;
        }
        catch (XmlException exception)
        {
            failure = new UnreadablePart(part, Locate(part, exception), exception);
            return false;
        }
    }

    /// <summary>
    /// Drops a slide whose part is not well-formed, with PS2103: the slide leaves <see cref="Presentation.Slides"/>, and its part, its notes-slide part and its comment
    /// parts (legacy and modern) join <see cref="DroppedParts"/>.
    /// </summary>
    /// <param name="slide">The slide, as the presentation-part reader made it.</param>
    /// <param name="failure">The failure of its part.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">The repair aborted the operation, as <see cref="RepairPolicy.Strict"/> makes it do.</exception>
    public void DropSlide(Slide slide, UnreadablePart failure)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(failure);
        Report(failure);
        _ = slide.HomePresentation.Slides.DetachItem(slide);
        PartGraphNode part = failure.Part;
        Drop(failure);
        if (failure.HasUnexpectedRoot)
        {
            // The part is kept with its relationships, so what they lead to is kept too.
            return;
        }

        foreach (PartGraphEdge edge in part.Outgoing)
        {
            if (PresentationPartReader.IsKind(edge, PartKind.NotesSlide)
                || PresentationPartReader.IsKind(edge, PartKind.LegacyComments)
                || PresentationPartReader.IsKind(edge, PartKind.ModernComments))
            {
                Drop(edge.Target);
            }
        }
    }

    /// <summary>Drops a notes slide whose part is not well-formed, with PS2103: its part joins <see cref="DroppedParts"/> and its slide has no notes.</summary>
    /// <param name="failure">The failure of the notes-slide part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">The repair aborted the operation, as <see cref="RepairPolicy.Strict"/> makes it do.</exception>
    public void DropNotesSlide(UnreadablePart failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        Report(failure);
        Drop(failure);
    }

    /// <summary>
    /// Drops a layout whose part is not well-formed, with PS2103: the layout leaves the layouts of its master and its part joins <see cref="DroppedParts"/>; the slides
    /// whose layout part it is are bound to the first layout of that master (<see cref="TryRebind"/>).
    /// </summary>
    /// <param name="layout">The layout, as <see cref="SlideMasterPartMapper.Read"/> or <see cref="SlideLayoutPartMapper.AttachUnlistedLayouts"/> made it.</param>
    /// <param name="failure">The failure of its part.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">The repair aborted the operation, as <see cref="RepairPolicy.Strict"/> makes it do.</exception>
    public void DropLayout(SlideLayout layout, UnreadablePart failure)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(failure);
        Report(failure);
        SlideMaster? master = layout.Master;
        _ = master?.Layouts.DetachItem(layout);
        _droppedLayouts[failure.Part] = master;
        Drop(failure);
    }

    /// <summary>
    /// Gives the layout that a slide whose layout part was dropped (<see cref="DropLayout"/>) is bound to: the first layout of the master that the dropped layout
    /// belonged to, as the master is when this is called. Call it after <see cref="StructureRepairs.AddBlankLayouts"/>, which gives a master left without layouts
    /// its blank layout.
    /// </summary>
    /// <param name="layoutPart">The layout part of a slide (<see cref="SlidePartReadResult.LayoutPart"/>).</param>
    /// <param name="layout">The first layout of the master, or <see langword="null"/> when the part was not dropped, the dropped layout had no master or the master has no layouts.</param>
    /// <returns><see langword="true"/> when the part is a dropped layout part, so that the slide is rebound.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layoutPart"/> is <see langword="null"/>.</exception>
    public bool TryRebind(PartGraphNode layoutPart, out SlideLayout? layout)
    {
        ArgumentNullException.ThrowIfNull(layoutPart);
        if (!_droppedLayouts.TryGetValue(layoutPart, out SlideMaster? master))
        {
            layout = null;
            return false;
        }

        layout = master is { Layouts.Count: > 0 } ? master.Layouts[0] : null;
        return true;
    }

    /// <summary>
    /// Repairs a master whose part is not well-formed: a master that slides depend on fails the load; an unused master is dropped with PS2103, its part joining
    /// <see cref="DroppedParts"/>.
    /// </summary>
    /// <remarks>
    /// The dependents are found through the relationships of the part graph, before any slide is read. A slide master has dependents when a slide of
    /// <paramref name="slideParts"/> relates to a layout part that relates to the master part, or that the master part relates to (FR-DOM-046 counts a master whose
    /// layouts have dependent slides as used). Dropping the last slide master also fails the load, because a presentation has at least one master (INV-DOM-3). The notes
    /// master has dependents when a slide relates to a notes slide; a handout master has none.
    /// </remarks>
    /// <param name="master">The slide master, the notes master or the handout master, as the presentation-part reader made it.</param>
    /// <param name="failure">The failure of its part.</param>
    /// <param name="slideParts">The parts of the slides of the load (<see cref="PresentationPartReadResult.Slides"/>).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="master"/> is not a master.</exception>
    /// <exception cref="CorruptDocumentException">Slides depend on the master, or it is the last slide master.</exception>
    /// <exception cref="DiagnosticAbortedException">The repair aborted the operation, as <see cref="RepairPolicy.Strict"/> makes it do.</exception>
    public void DropMaster(SlideBase master, UnreadablePart failure, IEnumerable<PartGraphNode> slideParts)
    {
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(failure);
        ArgumentNullException.ThrowIfNull(slideParts);
        Presentation presentation = master.HomePresentation;
        switch (master)
        {
            case SlideMaster slideMaster:
                if (HasDependentSlides(failure.Part, slideParts))
                {
                    Fail(failure, "slides use its layouts");
                }

                if (presentation.Masters.Count == 1 && ReferenceEquals(presentation.Masters[0], slideMaster))
                {
                    Fail(failure, "it is the only slide master");
                }

                Report(failure);
                _ = presentation.Masters.DetachItem(slideMaster);
                break;
            case NotesMaster notesMaster:
                if (HasNotesSlides(slideParts))
                {
                    Fail(failure, "slides have notes");
                }

                Report(failure);
                if (ReferenceEquals(presentation.NotesMaster, notesMaster))
                {
                    _ = presentation.SetNotesMaster(null);
                }

                break;
            case HandoutMaster handoutMaster:
                Report(failure);
                if (ReferenceEquals(presentation.HandoutMaster, handoutMaster))
                {
                    _ = presentation.SetHandoutMaster(null);
                }

                break;
            default:
                throw new ArgumentException("Only a slide master, a notes master or a handout master is a master.", nameof(master));
        }

        Drop(failure);
    }

    /// <summary>
    /// Keeps a part that is not well-formed as its raw bytes, with PS2103: the part is dispatched to <see cref="PartKind.Unknown"/>, so that it is preserved as read with
    /// its relationships and gives no model content. This is the repair of every kind that has no repair of its own.
    /// </summary>
    /// <param name="part">The dispatched part.</param>
    /// <param name="failure">The failure of the part.</param>
    /// <returns>The part dispatched to <see cref="PartKind.Unknown"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The part is a slide, a notes slide, a layout, a master or a theme, which have repairs of their own, or <paramref name="failure"/> is about another part.
    /// </exception>
    /// <exception cref="CorruptDocumentException">The part is the main part, which is fatal (FR-PPTX-222).</exception>
    /// <exception cref="DiagnosticAbortedException">The repair aborted the operation, as <see cref="RepairPolicy.Strict"/> makes it do.</exception>
    public DispatchedPart KeepRaw(DispatchedPart part, UnreadablePart failure)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(failure);
        if (!ReferenceEquals(part.Node, failure.Part))
        {
            throw new ArgumentException("The failure is about another part.", nameof(failure));
        }

        switch (part.Kind)
        {
            case PartKind.Presentation:
                PptxReader.ThrowMalformedMainPart(_context.Scope.Diagnostics, _format, part.Node.Name.Value, failure.Cause);
                break;
            case PartKind.Slide or PartKind.NotesSlide or PartKind.SlideLayout or PartKind.SlideMaster or PartKind.NotesMaster or PartKind.HandoutMaster or PartKind.Theme:
                throw new ArgumentException("A part of the kind " + part.Kind.ToString() + " has a repair of its own.", nameof(part));
        }

        Report(failure);
        return part.IsPreserved ? part : part with { Row = PptxPartTable.Get(PartKind.Unknown), Basis = PartDispatchBasis.None };
    }

    // A slide master is used when a slide's layout part relates to it, or it relates to that layout part.
    private static bool HasDependentSlides(PartGraphNode masterPart, IEnumerable<PartGraphNode> slideParts)
    {
        var layouts = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        foreach (PartGraphEdge edge in masterPart.Outgoing)
        {
            if (PresentationPartReader.IsKind(edge, PartKind.SlideLayout))
            {
                _ = layouts.Add(edge.Target);
            }
        }

        foreach (PartGraphNode slidePart in slideParts)
        {
            ArgumentNullException.ThrowIfNull(slidePart, nameof(slideParts));
            if (CommonSlideDataMapper.FindRelated(slidePart, PartKind.SlideLayout) is not { } layoutPart)
            {
                continue;
            }

            if (layouts.Contains(layoutPart) || ReferenceEquals(CommonSlideDataMapper.FindRelated(layoutPart, PartKind.SlideMaster), masterPart))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasNotesSlides(IEnumerable<PartGraphNode> slideParts)
    {
        foreach (PartGraphNode slidePart in slideParts)
        {
            ArgumentNullException.ThrowIfNull(slidePart, nameof(slideParts));
            if (CommonSlideDataMapper.FindRelated(slidePart, PartKind.NotesSlide) is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static DiagnosticLocation Locate(PartGraphNode part, XmlException exception)
    {
        int? line = exception.LineNumber > 0 ? exception.LineNumber : null;
        int? column = line is not null && exception.LinePosition > 0 ? exception.LinePosition : null;
        return new DiagnosticLocation(PartName: part.Name.Value, Line: line, Column: column);
    }

    // PS2103 for the part: through the repair log when there is one (once per part), otherwise to the reporter, de-duplicated by part, as PackageRepairs reports. A
    // repair that the policy refuses has asked the operation to abort; it stops here, before the model changes.
    private void Report(UnreadablePart failure)
    {
        if (failure.HasUnexpectedRoot)
        {
            return;
        }

        string name = failure.Part.Name.Value;
        DiagnosticsReporter diagnostics = _context.Scope.Diagnostics;
        if (_report is not null)
        {
            _ = _report.Repairs.Report(DiagnosticDescriptors.PartUnreadable, name, location: failure.Location);
        }
        else
        {
            diagnostics.Report(DiagnosticDescriptors.PartUnreadable, failure.Location, default, name);
        }

        diagnostics.ThrowIfAborted();
    }

    // The catalog's "master with dependents: fail": the load ends with PS2103 as an error, the XML failure inside.
    [DoesNotReturn]
    private void Fail(UnreadablePart failure, string why)
    {
        string where = failure.Location.Line is { } line
            ? string.Create(CultureInfo.InvariantCulture, $" (line {line}, position {failure.Location.Column ?? 0})")
            : string.Empty;
        PptxReader.ThrowCorrupt(
            _context.Scope.Diagnostics,
            _format,
            failure.HasUnexpectedRoot ? DiagnosticDescriptors.UnexpectedRootElement.Code : DiagnosticDescriptors.PartUnreadable.Code,
            "The master part " + MessageText.Sanitize(failure.Part.Name.Value) + (failure.HasUnexpectedRoot ? " has another root element than a master" : " is not well-formed XML") + where + " and cannot be dropped: " + why + ".",
            failure.Location,
            failure.Cause);
    }

    private void Drop(UnreadablePart failure)
    {
        if (!failure.IsOtherKind)
        {
            Drop(failure.Part);
        }
    }

    private void Drop(PartGraphNode part)
    {
        if (_droppedSet.Add(part))
        {
            _dropped.Add(part);
        }
    }
}
