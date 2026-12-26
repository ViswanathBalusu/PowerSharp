// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp;

/// <summary>
/// Copies slides, layouts and masters of other presentations into a presentation (spec 07 section 6.7, FR-DOM-281 to FR-DOM-289); get it from <see cref="Presentation.Importer"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>What comes along.</b> A copied slide keeps its shapes, pictures, media, charts, tables, SmartArt, embedded objects, notes, comments, tags, customer data, animations and transition. Binary content is
/// stored once, however often it is used. The copy holds nothing of the source, which may be changed or disposed afterwards.
/// </para>
/// <para>
/// <b>Links.</b> Links between slides of one import lead to the copies. A link to any other slide of the source is reset and reported as <c>PS0717</c>. Custom shows, sections and VBA projects do not come along.
/// </para>
/// <para><b>Atomicity.</b> An import is one step for undo, and one that fails leaves the presentation as it was.</para>
/// </remarks>
public sealed class Importer
{
    private readonly Presentation _target;

    // The copies of the running import, which are attached when all of them are complete; until then they may link to each other.
    private Slide[]? _pending;

    internal Importer(Presentation target)
    {
        _target = target;
    }

    /// <summary>Gets or sets the clone hooks, which a test replaces.</summary>
    internal IReadOnlyList<CloneHook> Hooks { get; set; } = CloneHooks.All;

    /// <summary>Copies slides of another presentation.</summary>
    /// <param name="source">The presentation of the slides; it is not changed.</param>
    /// <param name="slides">The slides, in the order that the copies get.</param>
    /// <param name="index">The position of the first copy.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>What was created, reused and reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="slides"/> or a slide is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of slides.</exception>
    /// <exception cref="ArgumentException">
    /// A slide is not one of <paramref name="source"/> or is listed twice, <paramref name="source"/> is the presentation itself, or the options name something of another presentation.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The presentation would have more slides than the limit allows.</exception>
    public ImportResult ImportSlides(Presentation source, IReadOnlyList<Slide> slides, int index, CloneOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _target.Slides.Count);
        if (ReferenceEquals(source, _target))
        {
            throw new ArgumentException("The slides belong to the presentation itself. Copy them with Slides.InsertClone.", nameof(source));
        }

        options ??= CloneOptions.Default;
        _ = source.Slides.PositionsOf(slides, nameof(slides));
        LayoutResolver.ThrowIfInvalid(_target, options);
        _target.Slides.ThrowIfNoRoom(slides.Count);

        var warnings = new CollectingDiagnosticsSink();
        var remapper = new ReferenceRemapper(_target);
        ShapeImporter importer = CreateImporter(source, remapper.Map, new DiagnosticsReporter(warnings) { EmitTelemetry = false });
        return ImportTransaction.Run(_target, _ =>
        {
            var layouts = new LayoutResolver(importer, options);
            var copies = new Slide[slides.Count];
            _pending = copies;
            RunBatch(() =>
            {
                if (options.ReplaceNotesMaster && source.NotesMaster is { } notesMaster)
                {
                    SetNotesMaster(notesMaster, importer);
                }

                bool[] looks = new bool[copies.Length];
                for (int i = 0; i < copies.Length; i++)
                {
                    copies[i] = SlideCloner.CreateEmpty(_target, layouts.Resolve(slides[i], out looks[i]));
                    remapper.Add(slides[i], copies[i]);
                }

                for (int i = 0; i < copies.Length; i++)
                {
                    SlideCloner.Fill(slides[i], copies[i], options, importer);
                    if (!looks[i])
                    {
                        SlideCloner.Bind(slides[i], copies[i]);
                    }
                }

                importer.AddStyles();
                for (int i = 0; i < copies.Length; i++)
                {
                    _target.Slides.AttachAt(index + i, copies[i]);
                    if (options.IncludeComments)
                    {
                        remapper.CopyComments(slides[i], copies[i]);
                    }

                    ReferenceRemapper.ReportMacros(slides[i], copies[i], importer);
                }

                importer.Complete();
                SlideCloner.Place(copies, index, options);
                if (options.ReplaceNotesMaster && source.NotesMaster is null && !_target.Slides.Any(static slide => slide.Notes is not null))
                {
                    _target.RemoveNotesMaster();
                }
            });
            return new ImportResult(copies, layouts, warnings.Diagnostics);
        });
    }

    private void SetNotesMaster(NotesMaster source, ShapeImporter importer)
    {
        _ = _target.SetNotesMaster(PageCloner.Clone(source, importer));
    }

    /// <summary>Copies a layout of another presentation into a master (FR-DOM-053).</summary>
    /// <param name="source">The layout.</param>
    /// <param name="master">The master that gets the copy.</param>
    /// <param name="index">The position among the layouts of the master.</param>
    /// <returns>The copy.</returns>
    internal SlideLayout ImportLayout(SlideLayout source, SlideMaster master, int index)
    {
        return ImportPage(source.HomePresentation, importer =>
        {
            SlideLayout copy = PageCloner.Clone(source, importer);
            master.Layouts.AttachAt(index, copy);
            SmartArtThemeFonts.OnCopied(source, copy);
            return copy;
        });
    }

    /// <summary>Copies a master of another presentation with its theme and all its layouts (FR-DOM-053, FR-DOM-054).</summary>
    /// <param name="source">The master.</param>
    /// <param name="index">The position among the masters.</param>
    /// <returns>The copy.</returns>
    internal SlideMaster ImportMaster(SlideMaster source, int index)
    {
        return ImportPage(source.HomePresentation, importer =>
        {
            SlideMaster copy = PageCloner.Clone(source, importer);
            _target.Masters.AttachAt(index, copy);
            return copy;
        });
    }

    private TPage ImportPage<TPage>(Presentation source, Func<ShapeImporter, TPage> import)
        where TPage : SlideBase
    {
        ShapeImporter importer = CreateImporter(source, static _ => null, reporter: null);
        return ImportTransaction.Run(_target, _ =>
        {
            TPage? copy = null;
            RunBatch(() =>
            {
                copy = import(importer);
                importer.AddStyles();
                importer.Complete();
            });
            return copy!;
        });
    }

    /// <summary>Whether a slide is one of the copies that the running import has not attached yet.</summary>
    /// <param name="slide">A slide.</param>
    internal bool IsPending(Slide slide)
    {
        return _pending is { } pending && Array.IndexOf(pending, slide) >= 0;
    }

    private ShapeImporter CreateImporter(Presentation source, Func<ModelNode, ModelNode?> map, DiagnosticsReporter? reporter)
    {
        return new ShapeImporter(source, _target, map, Hooks, reporter);
    }

    // One change of the presentation, whatever the import adds.
    private void RunBatch(Action import)
    {
        PresentationVersion stamp = _target.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        stamp.BeginBatch();
        try
        {
            import();
        }
        finally
        {
            _pending = null;
            stamp.EndBatch(_target, changed: false);
        }
    }
}

public sealed partial class Presentation
{
    private Importer? _importer;

    /// <summary>Gets what copies slides of other presentations into this one (spec 07 section 6.7).</summary>
    public Importer Importer => System.Threading.Volatile.Read(ref _importer) ?? System.Threading.Interlocked.CompareExchange(ref _importer, new Importer(this), null) ?? _importer!;

    /// <summary>Whether a slide is a copy that the running import attaches to this presentation when it is complete.</summary>
    /// <param name="slide">A slide.</param>
    internal bool IsBeingImported(Slide slide)
    {
        return _importer?.IsPending(slide) == true;
    }
}
