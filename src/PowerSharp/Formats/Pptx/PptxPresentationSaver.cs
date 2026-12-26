// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.History;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Disclosure;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Fonts;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Media;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Security.Signatures;
using PowerSharp.Shapes;
using PowerSharp.Vba;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Writes a <see cref="Presentation"/> as a PPTX-family package (spec 21 sections 3.3 and 6.6, FR-PPTX-002, FR-PPTX-003, FR-PPTX-005, FR-PPTX-006, FR-PPTX-007, IR-PPTX-002): it decides
/// for every part whether the bytes of the source are still right, has the mapper of the part write the others, and hands the result to <see cref="PptxWriter"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Fidelity.</b> A save of a loaded presentation starts with the parts of the source package and replaces only those that an edit concerns, so an unedited presentation saves every part
/// byte for byte, and the parts that no mapper writes (charts, SmartArt, media, preserved parts) are copied whatever is edited around them. A part is written from the model when the
/// <see cref="SourcePartTracker"/> calls it dirty, when it is new, when a relationship that its XML names has changed, or when <see cref="PptxSaveOptions.ForceRewrite"/> asks for it. A part
/// whose relationships alone have changed keeps its XML. Parts without a mapper, and parts that were kept as read because they are damaged, are always copied.
/// </para>
/// <para>
/// <b>Relationships.</b> The content that the model keeps but does not interpret names relationships by identifier. Relationships of the source therefore keep their identifiers, and one is
/// dropped only when the XML of the source named it and the XML that is written does not. An internal relationship that leads nowhere is dropped when nothing names it; otherwise it
/// becomes an external relationship to <c>NULL</c>, as PowerPoint writes for a picture it lost, so that the XML stays valid.
/// </para>
/// <para>
/// <b>Order.</b> The pages and the presentation part are serialized first, into a blob store of the save, because their writers add relationships while they run and the part plan needs all
/// of them; every other part is written when the archive reaches it.
/// </para>
/// <para>
/// <b>Encryption.</b> A presentation with a password is written to a <see cref="PackageSpool"/> and encrypted from there with its settings (<see cref="EncryptedContainerWriter"/>, FR-SEC-008). What was
/// loaded from an RC4-encrypted PPT gets agile encryption with the default parameters. Every copy of plain content that a save makes follows the policy of the blob store (FR-SEC-009).
/// </para>
/// <para>
/// <b>Conformance.</b> The mappers write Transitional; <see cref="ConformanceTranslator"/> turns what they wrote into the class of the save. When that is another class than that of the source,
/// every part is written.
/// </para>
/// <para>
/// <b>Not implemented.</b> An option that the writer does not carry out fails with <see cref="FeatureNotSupportedException"/> before anything is written: a thumbnail service (T21.10.02),
/// and what a new or edited chart has without a writer yet (E16).
/// </para>
/// <para>
/// <b>The model.</b> A save reads the model. It changes it in two documented ways: <see cref="SaveOptions.LinkedResources"/> can embed linked pictures, and comments get the keys and the
/// storage that their parts need. The presentation must not be edited while it is saved.
/// </para>
/// </remarks>
internal sealed class PptxPresentationSaver
{
    // The class that every mapper writes; ConformanceTranslator makes another class of it.
    private const OoxmlConformance MapperClass = OoxmlConformance.Transitional;

    private const string LostTarget = "NULL";
    private const string ImageDataRelationshipType = "http://schemas.microsoft.com/office/2007/relationships/hdphoto";
    private const string DiagramDataSuffix = "/diagramData";
    private const string SlideLayoutSuffix = "/slideLayout";
    private const string DiagramDrawingRelationshipType = "http://schemas.microsoft.com/office/2007/relationships/diagramDrawing";
    private const string WaveContentType = "audio/x-wav";
    private const string UnknownContentType = "application/octet-stream";

    // How much written XML waits in buffers of the shared pool until the archive is written: for one part, and for all of them.
    private const long MaxKeptPart = 2 * 1024 * 1024;
    private const long MaxKeptBytes = 16 * 1024 * 1024;

    private static readonly LoadedParts s_nothing = new(null);

    private readonly Presentation _presentation;
    private readonly DocumentFormat _format;
    private readonly SaveOptions _options;
    private readonly OperationScope _scope;
    private readonly LoadedParts _loaded;
    private readonly PptxReadContext _xml;
    private readonly BlobStore _blobs;
    private readonly PptxVariant _variant;
    private readonly OoxmlConformance _conformance;
    private readonly CancellationCheckpoint _checkpoint;
    private readonly PartNameAllocator _names = new();
    private readonly Dictionary<PartName, PartDraft> _drafts = [];
    private readonly Dictionary<SlideBase, PartName> _pageNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, PartName> _themes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<HyperlinkSound, PartName> _sounds = [];
    private readonly HashSet<PartName> _removedPages = [];
    private readonly HashSet<SlideBase> _relinkedPages = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Slide> _commentedSlides = new(ReferenceEqualityComparer.Instance);
    private long _keptBytes;
    private PptxSaveSettings _settings = null!;
    private ImagePartWriter _images = null!;

    // The pages with a picture that the compression of the save writes with a cropped image of its own.
    private HashSet<SlideBase> _recroppedPages = [];
    private HyperlinkPartBindings _links = null!;
    private CustomXmlPlan _customXml = null!;
    private FieldCacheUpdater _fields = null!;
    private ClonedParts _shapeParts = null!;
    private SmartArt.SmartArtPartTracker _diagrams = null!;
    private Charts.ChartPartSaver _charts = null!;
    private CommentPartsPlan? _comments;
    private MacroPolicyResult? _macros;
    private ImmutableArray<Relationship> _package = [];
    private bool _viewChanged;

    // What the save copies of the source; filled when the source is signed or the caller of PlanChanges asks.
    private PartChangeTracker? _changes;
    private bool _trackChanges;

    // The output is for the library itself, so it gets no password and no signature.
    private bool _isCopy;

    // Receives what Strict cannot hold instead of a diagnostic, for a save that only looks for it.
    private ICollection<(string PartName, string Construct)>? _strictContent;

    // The plan of a save of a part of the slides, or null when every slide is saved.
    private SlideSubsetPlan? _subset;

    private PptxPresentationSaver(Presentation presentation, DocumentFormat format, SaveOptions options, OperationScope scope)
    {
        _presentation = presentation;
        _format = format;
        _options = options;
        _scope = scope;
        _loaded = presentation.SourcePackage is { Content.Tracker: not null } source ? new LoadedParts(source) : s_nothing;
        _xml = new PptxReadContext(scope);
        _blobs = scope.Register(new BlobStore(presentation.Blobs.Options, scope.Diagnostics));
        _variant = PptxWriter.ResolveVariant(format, presentation.SourceFormat ?? DocumentFormat.Unknown);
        _conformance = options.Pptx.Conformance == OoxmlConformance.AsLoaded ? _loaded.Conformance : options.Pptx.Conformance;
        _checkpoint = scope.CreateCheckpoint(1);
    }

    private bool IsNew => _loaded.Source is null;

    private bool Force => _options.Pptx.ForceRewrite;

    // What the caller removed is left out of a copy too; what the next save has to sign is not for it.
    private SignatureCollection? Signatures => _presentation.ExistingSecurity?.Signatures;

    /// <summary>Saves a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">The writable stream that receives the document, from its current position. It is neither sought nor closed.</param>
    /// <param name="format">The format, a member of the PPTX family.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">A token that cancels the save. What was written to <paramref name="output"/> until then is incomplete.</param>
    /// <exception cref="ArgumentException">
    /// The options are invalid, a slide of <see cref="SaveOptions.Slides"/> is not one of the presentation, or <paramref name="output"/> is the stream that the presentation is still read from.
    /// </exception>
    /// <exception cref="InvalidOperationException">The presentation has no slide master with a layout, or it asks for a thumbnail that nothing can draw.</exception>
    /// <exception cref="FeatureNotSupportedException">An option asks for something that the writer cannot do yet; nothing was written.</exception>
    /// <exception cref="PowerSharpException">A limit was exceeded, the source changed or is damaged, or the macro policy refuses the save.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static void Save(Presentation presentation, Stream output, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (presentation.SourcePackage is { OriginalStream: { } original } && ReferenceEquals(original, output))
        {
            throw new ArgumentException(
                "The presentation is still read from this stream, so it cannot be saved to it. Save to another stream, or load with SourceAccess.CopyToTemp or SourceAccess.LoadIntoMemory.",
                nameof(output));
        }

        using OperationScope scope = PptxWriter.CreateScope(options, cancellationToken);
        try
        {
            scope.Run(save =>
            {
                new PptxPresentationSaver(presentation, format, options, save).Run(output);
                save.Diagnostics.ThrowIfAborted();
            });
        }
        finally
        {
            presentation.SourcePackage?.ReleaseCharges();
        }
    }

    /// <summary>Plans a save without keeping its output and tells which parts of the source it would not copy (FR-SEC-161).</summary>
    /// <param name="presentation">The loaded presentation.</param>
    /// <param name="options">The options.</param>
    /// <returns>The flags of the parts, or <see langword="null"/> for a presentation that was not loaded from a package.</returns>
    internal static PartChangeTracker? PlanChanges(Presentation presentation, SaveOptions options)
    {
        using OperationScope scope = PptxWriter.CreateScope(options, CancellationToken.None);
        try
        {
            PptxPresentationSaver? saver = null;
            scope.Run(save =>
            {
                saver = new PptxPresentationSaver(presentation, DocumentFormat.Pptx, options, save) { _trackChanges = true };
                saver.Run(Stream.Null);
            });
            return saver!._changes;
        }
        finally
        {
            presentation.SourcePackage?.ReleaseCharges();
        }
    }

    /// <summary>Saves a presentation for a reader in the library: without encryption, and without the signatures of the next save, whatever its security asks for (FR-PPT-370).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">Receives the package.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <param name="format">The format. The default keeps the macros.</param>
    internal static void SaveCopy(Presentation presentation, Stream output, SaveOptions options, CancellationToken cancellationToken, DocumentFormat format = DocumentFormat.Pptm)
    {
        using OperationScope scope = PptxWriter.CreateScope(options, cancellationToken);
        try
        {
            scope.Run(save =>
            {
                new PptxPresentationSaver(presentation, format, options, save) { _isCopy = true }.Run(output);
                save.Diagnostics.ThrowIfAborted();
            });
        }
        finally
        {
            presentation.SourcePackage?.ReleaseCharges();
        }
    }

    /// <summary>Finds what a save as Strict would drop, by one that keeps nothing (FR-PPTX-184, FR-PKG-501).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the save; its class is taken as Strict.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>The parts and the constructs, in the order of the parts; none when Strict holds everything.</returns>
    internal static IReadOnlyList<(string PartName, string Construct)> FindStrictContent(Presentation presentation, SaveOptions options, CancellationToken cancellationToken)
    {
        SaveOptions strict = options with { Pptx = options.Pptx with { Conformance = OoxmlConformance.Strict, Thumbnail = ThumbnailPolicy.Preserve }, Diagnostics = DiagnosticsOptions.Default };
        using OperationScope scope = PptxWriter.CreateScope(strict, cancellationToken);
        var found = new HashSet<(string PartName, string Construct)>();
        try
        {
            scope.Run(save => new PptxPresentationSaver(presentation, DocumentFormat.Pptm, strict, save) { _isCopy = true, _strictContent = found }.Run(Stream.Null));
        }
        finally
        {
            presentation.SourcePackage?.ReleaseCharges();
        }

        return [.. found.OrderBy(static item => item.PartName, StringComparer.Ordinal).ThenBy(static item => item.Construct, StringComparer.Ordinal)];
    }

    // ---- the steps ----------------------------------------------------------------------------------------------------------------------------------------------------

    private void Run(Stream output)
    {
        RequireSupportedOptions();
        Charts.ChartSaveRefresh.Apply(_presentation, _options, _scope);
        _loaded.Source?.Document.Verify();
        _ = LinkedResourceEmbedder.Embed(_presentation, _options, _scope);
        _settings = PptxSaveSettings.Create(_presentation, _options);
        if (SlideSubsetPlanner.Plan(_presentation, _options.Slides) is { IsSubset: true } subset)
        {
            _subset = subset;
        }

        SeedDrafts();
        NamePages();
        ApplyMacroPolicy();
        if (_subset is not null)
        {
            FindLinksToOmittedShows(_subset);
        }

        _images = ImagePartWriter.Create(_presentation, _names, _settings, _scope);
        PlanImages();
        _links = new HyperlinkPartBindings
        {
            PartOfSlide = slide => _pageNames.TryGetValue(slide, out PartName part) ? part : null,
            IsCustomShowWritten = _subset is null ? null : _subset.Includes,
            AddAudio = AddSound,
            MacroCleanup = _macros?.Hyperlinks,
        };
        _recroppedPages = _images.ListRecroppedPages();
        _shapeParts = new ClonedParts(_drafts, _names, ReadDraft);
        _diagrams = new SmartArt.SmartArtPartTracker(_scope, _xml, _images.CreateHost, relationships => new RelationshipHyperlinkHost(relationships, _links))
        {
            Policy = _options.Pptx.SmartArtDrawing,
            Layout = _options.Layout.SmartArt,
            IsPlan = _trackChanges,
            IsForced = Force,
        };
        _charts = new Charts.ChartPartSaver(
            _scope,
            _xml,
            _images.CreateHost,
            relationships => new RelationshipHyperlinkHost(relationships, _links),
            new Lazy<Charts.ChartPartSharing>(() => new Charts.ChartPartSharing(_presentation, EnumeratePages())))
        {
            WriteStyleParts = _options.Charts.WriteStyleParts,
        };
        PlanThemes();
        _customXml = CustomXmlMapper.Plan(_presentation, _names, _loaded.Content?.CustomXml);
        foreach (CustomDataPartContent part in _customXml.Parts)
        {
            Overlay(part);
        }

        PlanComments();
        _fields = new FieldCacheUpdater(_presentation, SavedSlides, _options.TimeProvider, IsNew || _subset is not null || _loaded.IsDirty(_loaded.MainName!.Value));
        foreach (SlideBase page in EnumeratePages())
        {
            _checkpoint.Check();
            PlanPage(page);
        }

        _diagrams.ReportOmittedDrawings();
        PartName main = PlanMain();
        PlanPackage(main);
        RedirectImages();
        ResolveLostTargets();
        if (_options.Pptx.PartNaming == PartNamingPolicy.Normalize)
        {
            NormalizeNames();
        }

        ApplyConformance();
        WriteArchive(output);
    }

    private void RequireSupportedOptions()
    {
        PptxSaveOptions pptx = _options.Pptx;
        ThumbnailPlanner.RequireService(pptx.Thumbnail, _options.Layout.Thumbnail);

        // Flat XML has no encrypted form, so a presentation that asks for a password is never written as it (FR-SEC-058).
        if (_format == DocumentFormat.PptxFlatXml && _presentation.ExistingSecurity is { HasPassword: true })
        {
            ThrowNotSupported("Writing a password-protected presentation as flat XML (call Security.RemovePassword first)", "E32");
        }

        if (!_isCopy && Signatures is { Queued.Count: > 0 } signatures)
        {
            SignatureStage.RequireSignable(signatures.Queued);
            if (signatures.Signer is null || _format == DocumentFormat.PptxFlatXml)
            {
                ThrowNotSupported("Signing", "E32");
            }
        }
    }

    // An option asks for other fallbacks than those of the file, so the page is written although nothing on it changed.
    private bool ReplacesChartFallback(SlideBase page)
    {
        ExtendedChartFallback policy = _options.Charts.ExtendedFallback;
        return policy is ExtendedChartFallback.Snapshot or ExtendedChartFallback.Placeholder
            && page.Shapes.Descendants().Any(shape => shape is ChartFrame frame && Charts.ChartExFallbackWriter.Replaces(frame, policy));
    }

    // Every reachable part of the source, as it is. What the model no longer holds loses its relationships in the course of the plan and falls out, because nothing leads to it.
    private void SeedDrafts()
    {
        if (_loaded.Content is not { } content)
        {
            return;
        }

        foreach (SourcePart part in content.Tracker!.Parts)
        {
            _ = _names.Reserve(part.Name);
            if (!part.IsReachable || _presentation.IsPreservedPartRemoved(part.Name))
            {
                continue;
            }

            PartKind kind = content.KeptRaw.Contains(part.Name) ? PartKind.Unknown : _loaded.KindOf(part.Name);
            _drafts.Add(part.Name, new PartDraft(part.Name, kind, _loaded.ContentTypeOf(part.Name), StrictNameTranslator.TranslateRelationshipTypes([.. part.Relationships.Select(_presentation.WithReplacedTarget)])) { Source = part.Name, Blob = _presentation.FindReplacedPart(part.Name) });
        }

        foreach (Relationship relationship in _drafts.Values.SelectMany(static draft => draft.Relationships))
        {
            if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && relationship.Type == MediaWriter.MediaRelationshipType && _drafts.TryGetValue(target, out PartDraft? media))
            {
                media.IsMedia = true;
            }
        }

        foreach (PartGraphNode dropped in content.Dropped)
        {
            _ = _drafts.Remove(dropped.Name);
        }
    }

    // The slides that the save writes, in their order: a slide that SaveOptions.Slides leaves out is for the save like one that was removed (FR-PPTX-009).
    private IEnumerable<Slide> SavedSlides => _subset is null ? _presentation.Slides : _subset.Slides;

    private IEnumerable<SlideBase> EnumeratePages()
    {
        foreach (SlideMaster master in _presentation.Masters)
        {
            yield return master;
            foreach (SlideLayout layout in master.Layouts)
            {
                yield return layout;
            }
        }

        if (_presentation.NotesMaster is { } notesMaster)
        {
            yield return notesMaster;
        }

        if (_presentation.HandoutMaster is { } handoutMaster)
        {
            yield return handoutMaster;
        }

        foreach (Slide slide in SavedSlides)
        {
            yield return slide;
            if (slide.Notes is { } notes)
            {
                yield return notes;
            }
        }
    }

    // Loaded pages keep the names of their parts, and new ones get the next free names once every kept name is known.
    private void NamePages()
    {
        var added = new List<SlideBase>();
        foreach (SlideBase page in EnumeratePages())
        {
            if (_loaded.FindPage(page) is { } source)
            {
                _pageNames.Add(page, source.Part.Name);
                EnsurePageDraft(source.Part.Name, KindOf(page));
            }
            else
            {
                added.Add(page);
            }
        }

        foreach (SlideBase page in added)
        {
            _pageNames.Add(page, _names.Allocate(KindOf(page)));
        }

        if (_loaded.Source is not { } package)
        {
            return;
        }

        foreach (KeyValuePair<SlideBase, SourcePage> page in package.Pages)
        {
            if (!_pageNames.ContainsKey(page.Key))
            {
                _ = _removedPages.Add(page.Value.Part.Name);
                _ = _drafts.Remove(page.Value.Part.Name);
            }
        }

        // What a damaged relationship or content type calls a slide or a master, and no page was read from, is kept as it is: it does not need the layout of one.
        HashSet<PartName> pages = [.. _pageNames.Values];
        foreach (PartDraft draft in _drafts.Values.Where(draft => draft.Kind is PartKind.Slide or PartKind.SlideMaster && !pages.Contains(draft.Name)).ToArray())
        {
            _drafts[draft.Name] = new PartDraft(draft.Name, PartKind.Unknown, draft.ContentType, draft.Relationships) { Source = draft.Source, Blob = draft.Blob, IsMedia = draft.IsMedia };
        }
    }

    // A damaged content type or relationship can give the part of a page another kind, or none, although the page was read from it. It is saved as what it is.
    private void EnsurePageDraft(PartName name, PartKind kind)
    {
        PartDraft? draft = _drafts.GetValueOrDefault(name);
        if (draft?.Kind != kind)
        {
            _drafts[name] = new PartDraft(name, kind, ContentTypeOf(name, kind), draft?.Relationships ?? _loaded.RelationshipsOf(name)) { Source = name, Blob = draft?.Blob };
        }
    }

    private string ContentTypeOf(PartName name, PartKind kind)
    {
        return _loaded.KindOf(name) == kind ? _loaded.ContentTypeOf(name) : PptxPartTable.Get(kind).WriteContentType!;
    }

    // A link to a slide is a relationship, which tells that its page has to be written; a link to a custom show is in the XML alone.
    private void FindLinksToOmittedShows(SlideSubsetPlan subset)
    {
        if (_presentation.CustomShows.All(subset.Includes))
        {
            return;
        }

        foreach (SlideBase page in EnumeratePages())
        {
            if (HyperlinkQuery.OfPage(page, null).Any(use => use.Value.CustomShowTarget is CustomShow show && !subset.Includes(show)))
            {
                _ = _relinkedPages.Add(page);
            }
        }
    }

    // The decision comes before the pages are written, because a save that drops the project also drops the links that run its macros.
    private void ApplyMacroPolicy()
    {
        PartName main = _loaded.MainName ?? PartName.Parse(PptxPartTable.Get(PartKind.Presentation).NamePattern!);
        PartName? source = _loaded.FindRelated(main, PartKind.VbaProject);
        bool untouched = _presentation.IsVbaProjectUntouched;
        VbaSignatureRequest? signing = _isCopy || !_variant.IsMacroEnabled ? null : _options.Vba.Signature;
        if (untouched && _variant.IsMacroEnabled && signing is null)
        {
            return;
        }

        // A project that is dropped is not parsed for it: a damaged one must not stop a save that leaves it out.
        VbaProject? project = untouched && signing is null ? new VbaProject() : _presentation.VbaProject;
        if (project is null && source is null)
        {
            return;
        }

        var candidate = new PartPlanEntry(new PlannedPart(main, _variant.MainContentType, []), PartKind.Presentation);

        // A project that the caller assigned is not that of the source, whose part is then not copied for it.
        PartName? loaded = _presentation.IsVbaProjectLoaded ? source : null;
        bool isVerbatim = loaded is not null && project is { IsEdited: false };
        ImmutableArray<Relationship> relationships = _loaded.RelationshipsOf(source);
        if (_variant.IsMacroEnabled && project is not null)
        {
            relationships = VbaSignatureInvalidation.Keep(relationships, isVerbatim, _scope);
        }

        _macros = MacroPolicyApplier.Apply([candidate], _variant, project, _options, _scope, _presentation, loaded, relationships);
        if (source is { } stale)
        {
            _ = _drafts.Remove(stale);
        }

        if (_macros.Vba.Entry is { } entry)
        {
            VbaSignedProject? signed = signing is null ? null : SignProject(_macros.Content!, signing);
            _drafts[entry.Name] = new PartDraft(
                entry.Name,
                entry.Kind,
                entry.Part.ContentType,
                signed is null ? entry.Part.Relationships : AddSignatureParts(entry.Name, entry.Part.Relationships, _loaded.RelationshipsOf(source), signed))
            {
                Source = entry.Part.Source,
                Blob = signed is { HadStreams: true } ? new VbaPartWriter.ProjectBlob(signed.Project) : isVerbatim ? null : _macros.Content,
            };
        }

        foreach (HyperlinkUse use in _macros.Hyperlinks?.Links ?? [])
        {
            for (ModelNode? node = use.Container; node is not null; node = node.Parent)
            {
                if (node is SlideBase page)
                {
                    _ = _relinkedPages.Add(page);
                    break;
                }
            }
        }
    }

    // The signature is over the bytes that the part gets (FR-VBA-126).
    private VbaSignedProject SignProject(IBlobSource content, VbaSignatureRequest request)
    {
        using Stream stream = content.OpenRead();
        byte[] project = new byte[(int)content.Length];
        stream.ReadExactly(project);
        return VbaSigner.Sign(project, request, _scope);
    }

    // The parts of new signatures take the place of those that the source has: nothing leads to these any more, so they fall out.
    private ImmutableArray<Relationship> AddSignatureParts(PartName project, ImmutableArray<Relationship> relationships, ImmutableArray<Relationship> loaded, VbaSignedProject signed)
    {
        HashSet<PartName> replaced = [.. (loaded.IsDefault ? [] : loaded).Where(VbaSignatureLocator.IsSignature).Select(static relationship => relationship.ResolvedTarget).OfType<PartName>()];
        var ids = new RelationshipIdAllocator();
        ImmutableArray<Relationship>.Builder result = ImmutableArray.CreateBuilder<Relationship>();
        foreach (Relationship relationship in relationships.Where(static relationship => !VbaSignatureLocator.IsSignature(relationship)))
        {
            _ = ids.Reserve(relationship.Id);
            result.Add(relationship);
        }

        foreach (VbaNewSignature signature in signed.Signatures)
        {
            string stem = signature.Scheme == VbaSignatureScheme.V3 ? "/ppt/vbaProjectSignatureV3" : "/ppt/vbaProjectSignatureAgile";
            var name = PartName.Parse(stem + ".bin");
            for (int number = 2; _drafts.ContainsKey(name) && !replaced.Contains(name); number++)
            {
                name = PartName.Parse(FormattableString.Invariant($"{stem}{number}.bin"));
            }

            (string relationshipType, string contentType) = VbaSignatureLocator.PartTypesOf(signature.Scheme);
            _ = _names.Reserve(name);
            _drafts[name] = new PartDraft(name, PartKind.Unknown, contentType, []) { Blob = new VbaPartWriter.ProjectBlob(signature.Data) };
            result.Add(new Relationship(ids.Allocate(), relationshipType, project.MakeRelative(name), TargetMode.Internal) { ResolvedTarget = name });
        }

        return result.ToImmutable();
    }

    // ---- images -------------------------------------------------------------------------------------------------------------------------------------------------------

    private void PlanImages()
    {
        foreach (PartPlanEntry entry in _images.Entries)
        {
            if (entry.Part.Source is { } source && source == entry.Name && _drafts.ContainsKey(source))
            {
                continue;
            }

            if (_images.TryGetContent(entry.Name, out IBlobSource? content))
            {
                _drafts[entry.Name] = new PartDraft(entry.Name, entry.Kind, entry.Part.ContentType, entry.Part.Relationships) { Blob = content };
            }
        }
    }

    // With other bytes or fewer parts than in the source, every part that shows a loaded image has to lead to the part that the image is in now.
    private void RedirectImages()
    {
        // The pages may have asked for images that nobody had asked for before.
        PlanImages();
        if (_options.Pptx.ImageDeduplication != ImageDeduplication.Full && _options.Pptx.PictureCompression is null)
        {
            return;
        }

        var moved = new Dictionary<PartName, PartName>();
        foreach (PartDraft draft in _drafts.Values)
        {
            if (draft.Kind == PartKind.Image && draft.Source is { } loaded && _images.GetWrittenPart(loaded) is { } written && written != loaded)
            {
                moved.Add(loaded, written);
            }
        }

        PlanImages();
        if (moved.Count == 0)
        {
            return;
        }

        foreach (PartDraft draft in _drafts.Values)
        {
            if (draft.Relationships.Any(relationship => IsMoved(relationship, out _)))
            {
                draft.Relationships =
                [
                    .. draft.Relationships.Select(relationship => IsMoved(relationship, out PartName target)
                        ? relationship with { Target = draft.Name.MakeRelative(target), ResolvedTarget = target }
                        : relationship),
                ];
            }
        }

        bool IsMoved(Relationship relationship, out PartName target)
        {
            target = default;
            return relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } current } && moved.TryGetValue(current, out target);
        }
    }

    // ---- themes and the parts beside the pages ------------------------------------------------------------------------------------------------------------------------

    // A theme part is written when its theme changed or when the master has another theme than the one that was read from its part. Masters that share an unchanged part go on sharing it.
    private void PlanThemes()
    {
        var planned = new List<SlideBase>();
        foreach (SlideBase page in EnumeratePages())
        {
            if (!IsMaster(page))
            {
                continue;
            }

            if (!Force
                && _loaded.Content is { } content
                && content.Themes.TryGet(page, out LoadedThemePart? loaded)
                && _drafts.ContainsKey(loaded.Part)
                && !_loaded.IsDirty(loaded.Part)
                && content.Tracker!.TryGetSourcePart(ThemePartWiring.GetTheme(page), out PartName read)
                && read == loaded.Part)
            {
                _themes.Add(page, loaded.Part);
            }
            else
            {
                planned.Add(page);
            }
        }

        if (planned.Count == 0)
        {
            return;
        }

        MasterThemePlan plan = ThemePartWiring.Plan(planned, _names, _loaded.Content?.Themes, _images);
        foreach (CustomDataPartContent part in plan.Parts)
        {
            Overlay(part, isChanged: true);
        }

        foreach (SlideBase master in planned)
        {
            _ = plan.TryGetThemePart(master, out PartName part);
            _themes.Add(master, part);
        }
    }

    // Takes a part that a mapper planned, unless the part of the source still has its content.
    private void Overlay(CustomDataPartContent part, bool isChanged = false)
    {
        PlannedPart planned = part.Entry.Part;
        bool isLoaded = planned.Source == planned.Name && _loaded.HasPart(planned.Name);
        if (!isChanged && !planned.ContentChanged && !Force && isLoaded && !_loaded.IsDirty(planned.Name) && _drafts.ContainsKey(planned.Name))
        {
            return;
        }

        _drafts[planned.Name] = new PartDraft(planned.Name, part.Entry.Kind, planned.ContentType, planned.Relationships)
        {
            Source = isLoaded ? planned.Name : null,
            Write = output => part.Write(output, _scope, MapperClass),
        };
    }

    // ---- comments -----------------------------------------------------------------------------------------------------------------------------------------------------

    // The comment parts are planned only when a comment or an author changed, is new, or must change its storage: the plan of the mapper concerns every slide.
    private void PlanComments()
    {
        bool hasNewAuthor = _presentation.CommentAuthors.Any(author => !IsFromPart(author, PartKind.CommentAuthors, PartKind.ModernAuthors));
        bool hasDirtyAuthors = RelatedParts(_loaded.MainName, PartKind.CommentAuthors, PartKind.ModernAuthors).Any(_loaded.IsDirty);
        foreach (Slide slide in SavedSlides)
        {
            if (HasChangedComments(slide))
            {
                _ = _commentedSlides.Add(slide);
            }
        }

        if (!hasNewAuthor && !hasDirtyAuthors && _commentedSlides.Count == 0)
        {
            return;
        }

        _comments = CommentPartsWiring.Plan(
            _presentation,
            [.. SavedSlides],
            _settings.CommentStorage,
            _names,
            slide => [.. _loaded.RelationshipsOf(_loaded.FindPage(slide)?.Part.Name).Where(relationship => !IsKeptRaw(relationship))],
            [.. _loaded.RelationshipsOf(_loaded.MainName).Where(relationship => !IsKeptRaw(relationship))]);
        bool legacyTouched = false;
        bool modernTouched = false;
        foreach (SlideCommentParts parts in _comments.Slides)
        {
            if (_commentedSlides.Contains(parts.Slide))
            {
                if (NeedsCommentPart(parts.Slide, parts.LegacyPart, CommentStorage.Legacy))
                {
                    legacyTouched = true;
                    AddCommentPart(parts.LegacyPart);
                }

                if (NeedsCommentPart(parts.Slide, parts.ModernPart, CommentStorage.Modern))
                {
                    AddCommentPart(parts.ModernPart);
                    modernTouched = true;
                }
            }
        }

        // The legacy authors part holds the number of the last comment of each author, so it changes with the comments.
        if (_comments.AuthorsPart is { } legacy && (legacyTouched || hasNewAuthor || !_drafts.ContainsKey(legacy) || _loaded.IsDirty(legacy)))
        {
            AddCommentPart(legacy);
        }

        // A modern comment can have an author that only the legacy part of the source names.
        if (_comments.ModernAuthorsPart is { } modern
            && (hasNewAuthor
                || !_drafts.ContainsKey(modern)
                || _loaded.IsDirty(modern)
                || (modernTouched && _presentation.CommentAuthors.Any(author => !IsFromPart(author, PartKind.ModernAuthors, PartKind.ModernAuthors)))))
        {
            AddCommentPart(modern);
        }
    }

    // Whether the comments of a slide in one storage differ from those of the part of the source: an edit in one part leaves the other as it is.
    private bool NeedsCommentPart(Slide slide, PartName? part, CommentStorage storage)
    {
        if (part is not { } name)
        {
            return false;
        }

        if (Force || !_drafts.ContainsKey(name) || !_loaded.HasPart(name) || _loaded.IsDirty(name))
        {
            return true;
        }

        PartKind kind = storage == CommentStorage.Legacy ? PartKind.LegacyComments : PartKind.ModernComments;
        return slide.Comments.Any(comment =>
        {
            CommentStorage target = _settings.CommentStorage == CommentStorage.AsLoaded ? comment.Storage : _settings.CommentStorage;
            bool isInPart = IsFromPart(comment, kind, kind);
            return target == storage ? !isInPart || comment.IsAnchorRetargeted : isInPart;
        });
    }

    private bool HasChangedComments(Slide slide)
    {
        if (RelatedParts(_loaded.FindPage(slide)?.Part.Name, PartKind.LegacyComments, PartKind.ModernComments).Any(_loaded.IsDirty))
        {
            return true;
        }

        if (slide.CommentsOrNull is not { Count: > 0 } comments)
        {
            return false;
        }

        CommentStorage storage = _settings.CommentStorage;
        return Force
            || comments.Any(comment => comment.IsAnchorRetargeted || !IsFromPart(comment, PartKind.LegacyComments, PartKind.ModernComments) || (storage != CommentStorage.AsLoaded && comment.Storage != storage));
    }

    private bool IsFromPart(ModelNode node, PartKind first, PartKind second)
    {
        return _loaded.Content?.Tracker is { } tracker
            && tracker.TryGetSourcePart(node, out PartName part)
            && _loaded.KindOf(part) is var kind
            && (kind == first || kind == second);
    }

    private IEnumerable<PartName> RelatedParts(PartName? owner, PartKind first, PartKind second)
    {
        foreach (Relationship relationship in _loaded.RelationshipsOf(owner))
        {
            PartKind kind = CommentPartsWiring.KindOf(relationship);
            if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && (kind == first || kind == second))
            {
                yield return target;
            }
        }
    }

    private bool IsKeptRaw(Relationship relationship)
    {
        return relationship.ResolvedTarget is { } target && _loaded.Content is { } content && content.KeptRaw.Contains(target);
    }

    private void AddCommentPart(PartName? part)
    {
        if (part is not { } name)
        {
            return;
        }

        CommentPartsPlan plan = _comments!;
        PartPlanEntry entry = plan.CreateEntries().First(candidate => candidate.Name == name);
        bool isLoaded = _loaded.HasPart(name);
        ModelNode? node = _loaded.Source?.PartNodes.GetValueOrDefault(name);
        _drafts[name] = new PartDraft(name, entry.Kind, isLoaded ? _loaded.ContentTypeOf(name) : entry.Part.ContentType, _loaded.RelationshipsOf(name))
        {
            Source = isLoaded ? name : null,
            Write = output => _ = plan.TryWritePart(name, output, _scope, node, MapperClass),
        };
    }

    // Returns whether the slide has to be written for its comments: its XML names the relationship to the modern comments.
    private bool PlanSlideComments(Slide slide, PartName name, ref ImmutableArray<Relationship> relationships)
    {
        if (_comments is null || !_commentedSlides.Contains(slide))
        {
            CommentPartsWiring.SetCommentRelationship(slide, relationships.FirstOrDefault(static relationship => CommentPartsWiring.KindOf(relationship) == PartKind.ModernComments)?.Id);
            return false;
        }

        ImmutableArray<Relationship> planned = _comments.PlanSlideRelationships(slide, name, relationships);
        bool changed = !SameRelationships(planned, relationships);
        relationships = planned;
        return changed;
    }

    // ---- pages --------------------------------------------------------------------------------------------------------------------------------------------------------

    private void PlanPage(SlideBase page)
    {
        PartName name = _pageNames[page];
        SourcePage? source = _loaded.FindPage(page);
        ImmutableArray<Relationship> existing = _loaded.RelationshipsOf(source?.Part.Name);
        bool rewrite = source is null || Force || _loaded.IsDirty(name) || _relinkedPages.Contains(page) || ShowsChangedImage(existing) || _recroppedPages.Contains(page) || _fields.IsOutdated(page) || ReplacesChartFallback(page) || Charts.ChartDirtyTracker.HasChangedChart(page) || _diagrams.HasOutdatedDrawing(page);
        SlideMasterPartRelationships? masterRelationships = null;
        ImmutableArray<Relationship> relationships;
        switch (page)
        {
            case SlideMaster master:
                masterRelationships = SlideMasterPartMapper.PlanRelationships(master, existing, name, layout => _pageNames[layout], _themes[master]);
                relationships = masterRelationships.Relationships;
                break;
            case SlideLayout layout:
                relationships = SlideLayoutPartMapper.PlanRelationships(existing, name, _pageNames[layout.Master!]);
                break;
            case NotesMaster:
                relationships = NotesMasterPartMapper.PlanRelationships(existing, name, _themes[page]);
                break;
            case HandoutMaster:
                relationships = HandoutMasterPartMapper.PlanRelationships(existing, name, _themes[page]);
                break;
            case NotesSlide notes:
                relationships = NotesSlidePartMapper.PlanRelationships(existing, name, _pageNames[OwnerOf(notes)], _pageNames[RequireNotesMaster()]);
                break;
            default:
                var slide = (Slide)page;
                relationships = SlidePartMapper.PlanRelationships(existing, name, _pageNames[RequireLayout(slide)], slide.Notes is { } slideNotes ? _pageNames[slideNotes] : null);
                rewrite |= PlanSlideComments(slide, name, ref relationships);
                break;
        }

        if (!IsMaster(page))
        {
            relationships = PlanThemeOverride(page, name, rewrite, relationships);
        }

        relationships = RestorePreserved(name, relationships, page);

        // The identifiers of the layouts are in the XML of a master; the other links between pages are in the relationships alone.
        bool changed = !SameRelationships(relationships, existing);
        if (!rewrite && !(changed && page is SlideMaster) && !relationships.Any(LeadsToRemovedPage))
        {
            if (changed)
            {
                _drafts[name].Relationships = relationships;
            }

            return;
        }

        CustomerDataPlan customer = CustomerDataMapper.Plan(page.ExistingCustomData, name, relationships, _customXml, _names, _loaded.Content?.Tags);
        foreach (CustomDataPartContent part in customer.Parts)
        {
            Overlay(part);
        }

        // The lists of the shapes use relationships of the same part, after those of the page.
        var shapes = new Dictionary<Shape, CustomerDataLinks>(ReferenceEqualityComparer.Instance);
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (shape.ExistingCustomData is not { IsEmpty: false } data)
            {
                continue;
            }

            CustomerDataPlan plan = CustomerDataMapper.Plan(data, name, customer.Relationships, _customXml, _names, _loaded.Content?.Tags);
            foreach (CustomDataPartContent part in plan.Parts)
            {
                Overlay(part);
            }

            customer = customer with { Relationships = plan.Relationships };
            if (plan.Links is { } links)
            {
                shapes.Add(shape, links);
            }
        }

        WritePage(page, name, source, customer, shapes, masterRelationships);
    }

    // Spec 19 FR-MTH-213: a picture where the service is present and linear text without it, unless the options say something else.
    private MathShapeWrapperWriter CreateMathWriter(RelationshipCollection relationships)
    {
        IMathSnapshotService? service = _options.Layout.MathSnapshot;
        MathFallbackPolicy policy = _options.Pptx.MathFallback ?? (service is null ? MathFallbackPolicy.LinearText : MathFallbackPolicy.Picture);
        return new MathShapeWrapperWriter(policy, service is null ? null : AddPicture);

        string? AddPicture(Shape shape)
        {
            ReadOnlyMemory<byte> png = service!.RenderPicture(shape, MathShapeWrapperWriter.PictureDotsPerInch, _scope.Cancellation);
            return png.IsEmpty ? null : relationships.AddInternal(RelationshipBlipWriteHost.ImageRelationshipType, _images.AddGenerated(png)).Id;
        }
    }

    private Func<ChartFrame, string?>? CreateChartPictures(RelationshipCollection relationships)
    {
        return _options.Layout.ChartSnapshot is not { } service ? null : frame =>
        {
            ReadOnlyMemory<byte> png = service.RenderPicture(frame, Charts.ChartExFallbackWriter.PictureDotsPerInch, _scope.Cancellation);
            return png.IsEmpty ? null : relationships.AddInternal(RelationshipBlipWriteHost.ImageRelationshipType, _images.AddGenerated(png)).Id;
        };
    }

    private void WritePage(SlideBase page, PartName name, SourcePage? source, CustomerDataPlan customer, Dictionary<Shape, CustomerDataLinks> shapeCustomerData, SlideMasterPartRelationships? masterRelationships)
    {
        RelationshipCollection relationships = ToCollection(name, customer.Relationships);
        RelationshipBlipWriteHost images = _images.CreateHost(relationships);
        var hyperlinks = new RelationshipHyperlinkHost(relationships, _links);
        var shapes = new PageShapeWriters(images, hyperlinks, source?.Readers, _shapeParts)
        {
            FieldText = field => _fields.GetText(page, field),
            Diagrams = _diagrams.ForPage(relationships, _shapeParts),
            Charts = _charts.ForPage(relationships, _shapeParts),
            Math = CreateMathWriter(relationships),
        };
        shapes.ChartFallbacks.Policy = _options.Charts.ExtendedFallback;
        shapes.ChartFallbacks.AddPicture = CreateChartPictures(relationships);
        shapes.Seams.CustomData = (services, shape) =>
        {
            if (!shapeCustomerData.TryGetValue(shape, out CustomerDataLinks? links))
            {
                return false;
            }

            CustomerDataMapper.Write(services.Writer, links);
            return true;
        };
        using var canonical = CanonicalNodeWriter.ForSave(source?.Readers, _scope);
        var options = new PageWriteOptions
        {
            Layout = source?.Layout,
            Conformance = MapperClass,
            CustomerData = customer,
            BlipHost = images,
            HyperlinkHost = hyperlinks,
            ShapeTree = shapes.ShapeTree,
            MapRelationship = source is null && PageShapeReaders.FindPageHome(_presentation, page) is { } home ? shapes.MapPage(home, _scope) : null,
            Canonical = canonical.Write,
            HasContentEdits = canonical.HasContentEdits,
            AddSound = audio => Animation.TransitionSoundMapping.AddRelationship(_presentation, relationships, _shapeParts, audio),
        };
        PooledByteStream content = _scope.Register(new PooledByteStream());
        switch (page)
        {
            case SlideMaster master:
                SlideMasterPartMapper.Write(master, masterRelationships!, content, _scope, name.Value, options);
                break;
            case SlideLayout layout:
                SlideLayoutPartMapper.Write(layout, content, _scope, name.Value, options);
                break;
            case NotesMaster notesMaster:
                NotesMasterPartMapper.Write(notesMaster, content, _scope, name.Value, options);
                break;
            case HandoutMaster handoutMaster:
                HandoutMasterPartMapper.Write(handoutMaster, content, _scope, name.Value, options);
                break;
            case NotesSlide notes:
                NotesSlidePartMapper.Write(notes, content, _scope, name.Value, options);
                break;
            default:
                SlidePartMapper.Write((Slide)page, content, _scope, name.Value, options);
                break;
        }

        AddWritten(name, KindOf(page), source is not null, [.. relationships], content);
    }

    private IBlobSource ReadDraft(PartDraft draft)
    {
        if (draft.Blob is { } blob)
        {
            return blob;
        }

        using Stream content = _loaded.FindPart(draft.Source!.Value)!.OpenRead();
        return _blobs.Get(_blobs.Add(content, _scope.Cancellation));
    }

    // Adds a part whose XML is complete, with the relationships that are still in use.
    private void AddWritten(PartName name, PartKind kind, bool isLoaded, ImmutableArray<Relationship> relationships, PooledByteStream content)
    {
        ImmutableArray<Relationship> used = isLoaded ? DropUnused(_loaded.FindPart(name)!, kind, relationships, content) : relationships;

        // The bytes stay where they are when that takes little memory. The store copies them, and moves large ones out of the memory.
        bool isKept = content.Length <= MaxKeptPart && _keptBytes + content.Length <= MaxKeptBytes;
        _keptBytes += isKept ? content.Length : 0;
        IBlobSource blob = isKept ? content : _blobs.Get(_blobs.Add(content.Written));
        if (!isKept)
        {
            content.Dispose();
        }

        _drafts[name] = new PartDraft(name, kind, ContentTypeOf(name, kind), used)
        {
            Source = isLoaded ? name : null,
            Blob = blob,
        };
    }

    // A relationship goes when the XML of the source named it and the XML that replaces it does not. One that no XML ever named, such as the one to the layout, is the planner's concern.
    private ImmutableArray<Relationship> DropUnused(OpcPart original, PartKind kind, ImmutableArray<Relationship> relationships, PooledByteStream content)
    {
        // Most slides have a relationship to their layout and no other, and then the part that is replaced is not decompressed.
        var ids = relationships.Where(relationship => kind != PartKind.Slide || !relationship.Type.EndsWith(SlideLayoutSuffix, StringComparison.Ordinal)).Select(static relationship => relationship.Id).ToHashSet(StringComparer.Ordinal);
        if (ids.Count == 0)
        {
            return relationships;
        }

        HashSet<string> unused;
        using (var bytes = new PooledByteStream())
        {
            using (Stream source = original.OpenRead())
            {
                source.CopyTo(bytes);
            }

            // A slide has thousands of elements of animation behind the few that can name a relationship.
            HashSet<string> quoted = RelationshipUse.FindQuoted(bytes.Written, ids);
            using Stream before = bytes.OpenRead();
            unused = RelationshipUse.Find(_xml, before, original.Name.Value, quoted, anyAttribute: false);
        }

        if (unused.Count == 0)
        {
            return relationships;
        }

        using (Stream written = content.OpenRead())
        {
            unused.ExceptWith(RelationshipUse.Find(_xml, written, original.Name.Value, unused, anyAttribute: true));
        }

        if (unused.Count == 0)
        {
            return relationships;
        }

        // The XML of a page does not name the drawing of a SmartArt; its data part does.
        ImmutableArray<Relationship> kept = [.. relationships.Where(relationship => !unused.Contains(relationship.Id))];
        var drawings = relationships.Where(relationship => unused.Contains(relationship.Id)).Select(FindDrawing).OfType<string>().ToHashSet(StringComparer.Ordinal);
        if (drawings.Count == 0)
        {
            return kept;
        }

        drawings.ExceptWith(kept.Select(FindDrawing).OfType<string>());
        return [.. kept.Where(relationship => relationship.Type != DiagramDrawingRelationshipType || !drawings.Contains(relationship.Id))];
    }

    private string? FindDrawing(Relationship relationship)
    {
        return relationship.Type.EndsWith(DiagramDataSuffix, StringComparison.Ordinal)
            && relationship.ResolvedTarget is { } target
            && _loaded.FindPart(target) is { } data
            ? RelationshipUse.FindDiagramDrawing(_xml, data)
            : null;
    }

    private ImmutableArray<Relationship> PlanThemeOverride(SlideBase page, PartName name, bool rewrite, ImmutableArray<Relationship> relationships)
    {
        CustomDataPartContent? part = ThemeOverridePartMapper.Plan(ThemeOverridePartMapper.GetOverride(page), _names, _loaded.Content?.Themes, _images);
        if (part is not null)
        {
            Overlay(part);
        }

        return part is null && !rewrite ? relationships : ThemeOverridePartMapper.PlanRelationships(relationships, name, part?.Entry.Name, _loaded.Content?.Themes);
    }

    private bool ShowsChangedImage(ImmutableArray<Relationship> relationships)
    {
        return (_settings.DiscardsImageEditingData && relationships.Any(static relationship => relationship.Type == ImageDataRelationshipType))
            || (_options.Pptx.PictureCompression is not null && relationships.Any(IsChangedImage));

        bool IsChangedImage(Relationship relationship)
        {
            return relationship.ResolvedTarget is { } target
                && _drafts.TryGetValue(target, out PartDraft? image)
                && image.Kind == PartKind.Image
                && (!image.IsSourceContent || (_images.GetWrittenPart(target) is { } written && written != target));
        }
    }

    private bool LeadsToRemovedPage(Relationship relationship)
    {
        return relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && _removedPages.Contains(target);
    }

    private Slide OwnerOf(NotesSlide notes)
    {
        return _presentation.Slides.First(slide => ReferenceEquals(slide.Notes, notes));
    }

    private NotesMaster RequireNotesMaster()
    {
        return _presentation.NotesMaster ?? throw new InvalidOperationException("Cannot save the presentation: a notes slide needs a notes master.");
    }

    private SlideLayout RequireLayout(Slide slide)
    {
        SlideLayout? layout = slide.Layout is { } own && _pageNames.ContainsKey(own) ? own : _presentation.Masters.SelectMany(static master => master.Layouts).FirstOrDefault();
        return layout ?? throw new InvalidOperationException("Cannot save the presentation: a slide needs a slide layout (INV-DOM-1).");
    }

    private PartName AddSound(HyperlinkSound sound)
    {
        if (_sounds.TryGetValue(sound, out PartName known))
        {
            return known;
        }

        foreach (PartDraft draft in _drafts.Values)
        {
            if (draft.Kind == PartKind.Audio && !draft.IsMedia && draft.IsSourceContent && HasContent(draft, sound.Data.Span))
            {
                _sounds.Add(sound, draft.Name);
                return draft.Name;
            }
        }

        // A frame with a:wavAudioFile that has the same bytes has written the part already, or uses this one (FR-MED-006).
        BlobId id = _blobs.Add(sound.Data.Span);
        if (_drafts.Values.FirstOrDefault(draft => draft.ImportedContent == id && draft.Kind == PartKind.Audio && !draft.IsMedia) is { } added)
        {
            _sounds.Add(sound, added.Name);
            return added.Name;
        }

        PartName name = _names.Allocate(PartKind.Audio, "wav");
        _drafts.Add(name, new PartDraft(name, PartKind.Audio, WaveContentType, []) { Blob = _blobs.Get(id), ImportedContent = id });
        _sounds.Add(sound, name);
        return name;
    }

    private bool HasContent(PartDraft draft, ReadOnlySpan<byte> data)
    {
        OpcPart part = _loaded.FindPart(draft.Source!.Value)!;
        if (part.Length is { } length && length != data.Length)
        {
            return false;
        }

        using Stream content = part.OpenRead();
        byte[] buffer = new byte[81920];
        int position = 0;
        for (int read = content.Read(buffer); read > 0; read = content.Read(buffer))
        {
            if (read > data.Length - position || !data.Slice(position, read).SequenceEqual(buffer.AsSpan(0, read)))
            {
                return false;
            }

            position += read;
        }

        return position == data.Length;
    }

    // ---- the presentation part and its settings -----------------------------------------------------------------------------------------------------------------------

    private PartName PlanMain()
    {
        PartName name = _loaded.MainName ?? _names.AllocateFixedOrNumbered(PartKind.Presentation);
        ImmutableArray<Relationship> existing = _loaded.RelationshipsOf(_loaded.MainName);
        var targets = new List<PresentationPartTarget>();
        var missing = new List<PartKind>();
        foreach (PartKind kind in DefaultSettingsParts.Kinds)
        {
            if (_loaded.Content?.Settings.Get(kind) is { } part && _drafts.ContainsKey(part.Name))
            {
                targets.Add(new PresentationPartTarget(kind, part.Name));
                PlanSettings(kind, part.Name);
            }
            else
            {
                missing.Add(kind);
            }
        }

        ImmutableArray<Relationship> current = DropRemovedItems(existing);
        if (_comments is not null)
        {
            current = _comments.PrunePresentationRelationships(current);
            targets.AddRange(_comments.PresentationTargets);
        }

        PresentationPartRelationships planned = PresentationPartWriter.PlanRelationships(_presentation, name, current, page => _pageNames[page], targets, subset: _subset);

        // The lists of pages are in the XML, the other relationships are not. The guides of the views are saved in this part too (p15:sldGuideLst).
        bool rewrite = IsNew || Force || _viewChanged || _subset is not null || _loaded.IsDirty(name) || !_presentation.FontsForReading.IsAsRead || !SameRelationships(PagesOf(RestorePreserved(name, planned.Relationships, null)), PagesOf(existing));
        if (!rewrite)
        {
            SetMain(name, RestorePreserved(name, RelateNewItems(name, planned.Relationships), null));
            return name;
        }

        foreach (PartKind kind in missing)
        {
            PartName added = _names.AllocateFixedOrNumbered(kind);
            targets.Add(new PresentationPartTarget(kind, added));
            PlanSettings(kind, added);
        }

        EmbeddedFontListPlan fonts = EmbeddedFontListMapper.Plan(_presentation.FontsForReading, _names);
        foreach ((PartName font, IBlobSource data) in fonts.Parts)
        {
            _drafts.Add(font, new PartDraft(font, PartKind.EmbeddedFont, PptxPartTable.Get(PartKind.EmbeddedFont).WriteContentType!, []) { Blob = data });
            targets.Add(new PresentationPartTarget(PartKind.EmbeddedFont, font));
        }

        if (_presentation.Masters.Count > 0
            && !current.Any(relationship => CommentPartsWiring.KindOf(relationship) == PartKind.Theme && relationship.ResolvedTarget is { } theme && _drafts.ContainsKey(theme)))
        {
            targets.Add(new PresentationPartTarget(PartKind.Theme, _themes[_presentation.Masters[0]]));
        }

        planned = PresentationPartWriter.PlanRelationships(
            _presentation,
            name,
            current,
            page => _pageNames[page],
            targets,
            relationships => CustomerDataMapper.Plan(_presentation.ExistingCustomData, name, relationships, _customXml, _names, _loaded.Content?.Tags),
            _subset);
        foreach (CustomDataPartContent part in planned.CustomerData?.Parts ?? [])
        {
            Overlay(part);
        }

        PooledByteStream content = _scope.Register(new PooledByteStream());
        new PresentationPartWriter(_presentation, planned, MapperClass, _loaded.Content?.MainResult?.ExtensionLists, _loaded.Content?.MainMce, subset: _subset, fonts: fonts).Write(content, _scope);
        AddWritten(name, PartKind.Presentation, !IsNew, RestorePreserved(name, _customXml.RelateAll(name, planned.Relationships), null), content);
        SetMain(name, _drafts[name].Relationships);
        return name;
    }

    // The content type of the variant and the relationship to the project are the last word on the main part.
    private void SetMain(PartName name, ImmutableArray<Relationship> relationships)
    {
        PartDraft main = _drafts[name];
        main.ContentType = _variant.MainContentType;
        main.Relationships = relationships;
        if (_macros is not null)
        {
            PartPlanEntry entry = _macros.Vba.ApplyTo(main.ToEntry());
            main.ContentType = entry.Part.ContentType;
            main.Relationships = entry.Part.Relationships;
        }
    }

    private void PlanSettings(PartKind kind, PartName name)
    {
        bool isLoaded = _loaded.HasPart(name);
        bool isDirty = !isLoaded || _loaded.IsDirty(name) || (Force && !_loaded.Content!.KeptRaw.Contains(name));
        ImmutableArray<Relationship> existing = _loaded.RelationshipsOf(name);
        switch (kind)
        {
            case PartKind.TableStyles:
                // A part that was read into the model is written when the model changed it or a new or restyled table uses a built-in style that it does not define; else it is copied.
                bool isPreserved = isLoaded && _loaded.Content!.TableStyles!.IsPreserved;
                bool isChanged = !_presentation.TableStyles.IsAsRead;
                if (!isLoaded || (!isPreserved && (Force || isChanged || _presentation.TableStyles.FindMissingBuiltIns().Count > 0)))
                {
                    AddSettings(kind, name, output => TableStylesPartMapper.Write(_presentation, output, _scope, name.Value, null, MapperClass));
                }
                else if (isChanged)
                {
                    // The part is kept as it is, so the styles of the model are not saved.
                    _scope.Diagnostics.Report(DiagnosticDescriptors.AlternateContentFallbackDropped, new DiagnosticLocation(PartName: name.Value), deduplicationKey: "PS2112:tableStyles");
                }

                break;

            case PartKind.PresentationProperties:
                SlideShowRange range = _presentation.SlideShow.Range;
                SlideShowRange savedRange = _subset?.MapShowRange(range) ?? range;
                if (isDirty || HasChangedProperties() || savedRange != range)
                {
                    ModelNode? node = _loaded.Source?.PartNodes.GetValueOrDefault(name);
                    AddSettings(kind, name, output => WriteSettings(output, name, (writer, emitter) => PresPropsPartMapper.Write(writer, emitter, _presentation, node, savedRange)));
                }

                break;

            default:
                if (isDirty || existing.Any(LeadsToRemovedPage))
                {
                    _viewChanged = isLoaded;
                    RelationshipCollection relationships = ToCollection(name, existing);
                    var links = new RelationshipHyperlinkHost(relationships, _links);
                    PooledByteStream content = _scope.Register(new PooledByteStream());
                    WriteSettings(content, name, (writer, emitter) => ViewPropsPartMapper.Write(writer, emitter, _presentation, links.AddSlideRelationship));
                    AddWritten(name, kind, isLoaded, [.. relationships], content);
                }

                break;
        }
    }

    private void AddSettings(PartKind kind, PartName name, Action<Stream> write)
    {
        bool isLoaded = _loaded.HasPart(name);
        _drafts[name] = new PartDraft(name, kind, isLoaded ? _loaded.ContentTypeOf(name) : PptxPartTable.Get(kind).WriteContentType!, _loaded.RelationshipsOf(name))
        {
            Source = isLoaded ? name : null,
            Write = write,
        };
    }

    private void WriteSettings(Stream output, PartName name, Action<PptxXmlWriter, PreservedXmlEmitter> write)
    {
        using var writer = new PptxXmlWriter(output, _scope, name.Value, MapperClass);
        write(writer, new PreservedXmlEmitter(_scope, null, name.Value));
        writer.Complete();
    }

    private bool HasChangedProperties()
    {
        return _loaded.Content is { ImageSettings: { } read } content
            && (read.DiscardEditingData != _presentation.ImageSettings.DiscardEditingData
                || read.DefaultTargetPpi != _presentation.ImageSettings.DefaultTargetPpi
                || content.ChartPropertiesFollowDataPoint != _presentation.ChartPropertiesFollowDataPoint);
    }

    // The custom XML items that left the model since the load; nothing else tells the presentation part about them.
    private ImmutableArray<Relationship> DropRemovedItems(ImmutableArray<Relationship> relationships)
    {
        return _loaded.Content?.CustomXml is { Count: > 0 } items
            ? [.. relationships.Where(relationship => relationship.ResolvedTarget is not { } target || !items.TryGetPart(target, out CustomXmlPart? part) || _customXml.TryGetItemName(part!, out _))]
            : relationships;
    }

    private ImmutableArray<Relationship> RelateNewItems(PartName name, ImmutableArray<Relationship> relationships)
    {
        PartName[] items = [.. _customXml.Parts.Where(static part => part.Entry.Kind == PartKind.CustomXmlItem).Select(static part => part.Entry.Name)];
        if (items.Length == 0)
        {
            return relationships;
        }

        // An item whose last reference went from the pages stays in the presentation (FR-DOM-206); an item that something still leads to needs no relationship here that the file did not have.
        var reached = _drafts.Values.Where(draft => draft.Name != name).SelectMany(static draft => draft.Relationships).Concat(relationships).Select(static relationship => relationship.ResolvedTarget).OfType<PartName>().ToHashSet();
        return items.All(reached.Contains) ? relationships : _customXml.RelateAll(name, relationships);
    }

    private static ImmutableArray<Relationship> PagesOf(ImmutableArray<Relationship> relationships)
    {
        return
        [
            .. relationships.Where(static relationship => relationship.TargetMode == TargetMode.Internal
                && CommentPartsWiring.KindOf(relationship) is PartKind.SlideMaster or PartKind.Slide or PartKind.NotesMaster or PartKind.HandoutMaster),
        ];
    }

    // ---- the package --------------------------------------------------------------------------------------------------------------------------------------------------

    private void PlanPackage(PartName main)
    {
        RelationshipCollection relationships = ToCollection(null, StrictNameTranslator.TranslateRelationshipTypes(_loaded.Content?.Tracker!.PackageRelationships ?? []));
        if (IsNew)
        {
            _ = relationships.AddInternal(TypeOf(PartKind.Presentation), main);
        }

        PlanProperties(PartKind.CoreProperties, static (properties, _, output, _) => CorePropertiesMapper.Write(properties.Core, output), relationships);
        PlanProperties(
            PartKind.ExtendedProperties,
            static (properties, saver, output, name) => ExtendedPropertiesMapper.Write(properties.Extended, saver._scope, output, MapperClass, name),
            relationships);
        PlanProperties(
            PartKind.CustomProperties,
            static (properties, saver, output, name) => CustomPropertiesMapper.Write(properties, saver._scope, output, MapperClass, name),
            relationships);

        ImmutableArray<Relationship> package = [.. relationships];
        if (_presentation.ExistingSecurity is not null || _loaded.Content?.Labels is not null)
        {
            LabelInfoPlan labels = LabelInfoWiring.Plan(_presentation.Security, _names, _loaded.Content?.Labels);
            if (labels.Part is { } part)
            {
                Overlay(part);
            }

            package = labels.RelatePackage(package);
        }

        _package = KeepThumbnailTypeAsLoaded(RestorePreserved(null, PlanOperationLog(PlanThumbnail(package)), null));
    }

    /// <summary>Gets the slide that a thumbnail shows (FR-PPTX-211).</summary>
    /// <param name="slides">The slides of the package.</param>
    /// <returns>The first slide that is not hidden, the first one when all are hidden, or <see langword="null"/> when there is none.</returns>
    internal static Slide? FirstShown(IEnumerable<Slide> slides)
    {
        return slides.FirstOrDefault(static slide => !slide.Hidden) ?? slides.FirstOrDefault();
    }

    // PowerPoint writes the thumbnail relationship of a Strict package with the Strict Office prefix, which the OPC type replaces on load. A Strict save of such a
    // package keeps the type it had (TR-PPTX-002); every other save writes the OPC type (SR-PKG-009).
    private ImmutableArray<Relationship> KeepThumbnailTypeAsLoaded(ImmutableArray<Relationship> package)
    {
        const string Misplaced = OoxmlNamespaces.StrictRelationshipTypePrefix + "metadata/thumbnail";
        if (_conformance != OoxmlConformance.Strict
            || !(_loaded.Content?.Tracker!.PackageRelationships.Any(static relationship => relationship.Type == Misplaced) ?? false))
        {
            return package;
        }

        return [.. package.Select(relationship => CommentPartsWiring.KindOf(relationship) == PartKind.Thumbnail ? relationship with { Type = Misplaced } : relationship)];
    }

    private ImmutableArray<Relationship> PlanThumbnail(ImmutableArray<Relationship> package)
    {
        package = [.. package.Where(relationship => CommentPartsWiring.KindOf(relationship) != PartKind.Thumbnail || relationship.ResolvedTarget is not { } loaded || !_presentation.IsPreservedPartRemoved(loaded))];
        Slide? shown = FirstShown(SavedSlides);
        ThumbnailPlan plan = ThumbnailPlanner.Plan(_options.Pptx.Thumbnail, _options.Layout.Thumbnail, shown, StateOfThumbnail(package, shown), _scope);
        if (plan.Action == ThumbnailAction.Keep)
        {
            return package;
        }

        // A loaded thumbnail of another name or type is not reached any more and falls out.
        var name = PartName.Parse(ThumbnailPlanner.PartName);
        bool isWritten = plan.Action == ThumbnailAction.Write;
        package = [.. package.Where(relationship => CommentPartsWiring.KindOf(relationship) != PartKind.Thumbnail || (isWritten && relationship.ResolvedTarget == name))];
        if (!isWritten)
        {
            return package;
        }

        _drafts[name] = new PartDraft(name, PartKind.Thumbnail, PptxPartTable.Get(PartKind.Thumbnail).WriteContentType!, []) { Blob = _blobs.Get(_blobs.Add(plan.Jpeg.Span)) };
        _ = _names.Reserve(name);
        if (package.Any(static relationship => CommentPartsWiring.KindOf(relationship) == PartKind.Thumbnail))
        {
            return package;
        }

        RelationshipCollection relationships = ToCollection(null, package);
        _ = relationships.AddInternal(TypeOf(PartKind.Thumbnail), name);
        return [.. relationships];
    }

    private ImmutableArray<Relationship> PlanOperationLog(ImmutableArray<Relationship> package)
    {
        if (_subset is not null)
        {
            // The log tells of the slides that are left out, so a file with some of the slides does not get the loaded one either (FR-ENH-263).
            foreach (Relationship log in package.Where(EmbeddedOperationLogPart.IsLog).Concat(_loaded.Content?.Preserved?.GetLinks(null).Select(static link => link.Relationship).Where(EmbeddedOperationLogPart.IsLog) ?? []))
            {
                _ = _drafts.Remove(log.ResolvedTarget!.Value);
            }

            return [.. package.Where(static relationship => !EmbeddedOperationLogPart.IsLog(relationship))];
        }

        if (!_options.Pptx.EmbedOperationLog || _presentation.OperationLog is not { Count: > 0 } entries)
        {
            return package;
        }

        // A log that was loaded is written in its place.
        Relationship? loaded = package.FirstOrDefault(EmbeddedOperationLogPart.IsLog);
        PartName name = loaded?.ResolvedTarget ?? EmbeddedOperationLogPart.Name;
        _drafts[name] = new PartDraft(name, PartKind.Unknown, EmbeddedOperationLogPart.ContentType, []) { Blob = _blobs.Get(_blobs.Add(EmbeddedOperationLogPart.Write(entries))) };
        _ = _names.Reserve(name);
        if (loaded is not null)
        {
            return package;
        }

        RelationshipCollection relationships = ToCollection(null, package);
        _ = relationships.AddInternal(EmbeddedOperationLogPart.RelationshipType, name);
        return [.. relationships];
    }

    // The thumbnail is a picture of the slide with its layout, master and theme.
    private LoadedThumbnail StateOfThumbnail(ImmutableArray<Relationship> package, Slide? shown)
    {
        if (!package.Any(static relationship => CommentPartsWiring.KindOf(relationship) == PartKind.Thumbnail))
        {
            return LoadedThumbnail.None;
        }

        if (!ReferenceEquals(shown, _loaded.Content?.FirstShown))
        {
            return _subset is null ? LoadedThumbnail.Stale : LoadedThumbnail.Foreign;
        }

        SlideBase?[] pages = [shown, shown?.Layout, shown?.Layout?.Master];
        foreach (SlideBase page in pages.OfType<SlideBase>())
        {
            if (_loaded.FindPage(page) is not { } source
                || _loaded.IsDirty(source.Part.Name)
                || (_loaded.FindRelated(source.Part.Name, PartKind.Theme) is { } theme && _loaded.IsDirty(theme)))
            {
                return LoadedThumbnail.Stale;
            }
        }

        return LoadedThumbnail.Current;
    }

    // The document properties are compared as they are written, because a save can change a copy of them (the modification time, the revision, the statistics) without an edit.
    private void PlanProperties(PartKind kind, Action<DocumentProperties, PptxPresentationSaver, Stream, string> write, RelationshipCollection relationships)
    {
        PartName? existing = null;
        foreach (PartGraphEdge edge in _loaded.Content?.Parts!.Graph.PackageEdges ?? [])
        {
            if (existing is null && PresentationPartReader.IsKind(edge, kind) && _drafts.ContainsKey(edge.Target.Name))
            {
                existing = edge.Target.Name;
            }
        }

        string partName = existing?.Value ?? PptxPartTable.Get(kind).NamePattern!;
        byte[] current = Serialize(_settings.Properties);
        byte[] inModel = Serialize(_presentation.ExistingProperties ?? new DocumentProperties());
        if (existing is { } name && !_loaded.Content!.KeptRaw.Contains(name))
        {
            if (!Force && !_loaded.IsDirty(name) && current.AsSpan().SequenceEqual(inModel))
            {
                return;
            }
        }
        else if (!IsNew || kind == PartKind.CustomProperties)
        {
            // The file has no such part, or a damaged one, and the model says no more than that. Only the core properties can get a value from the options of the save alone.
            byte[] said = kind == PartKind.CoreProperties ? current : inModel;
            if (said.AsSpan().SequenceEqual(Serialize(new DocumentProperties())))
            {
                return;
            }
        }

        PartName target = existing ?? _names.AllocateFixedOrNumbered(kind);
        _drafts[target] = new PartDraft(target, kind, existing is null ? PptxPartTable.Get(kind).WriteContentType! : _loaded.ContentTypeOf(target), _loaded.RelationshipsOf(existing))
        {
            Source = existing,
            Blob = _blobs.Get(_blobs.Add(current)),
        };
        if (existing is null)
        {
            _ = relationships.AddInternal(TypeOf(kind), target);
        }

        byte[] Serialize(DocumentProperties properties)
        {
            using var output = new MemoryStream();
            write(properties, this, output, partName);
            return output.ToArray();
        }
    }

    // ---- relationships ------------------------------------------------------------------------------------------------------------------------------------------------

    // The planners know the relationships of the model; those that lead to preserved parts are put back, except the one to a damaged theme that the master has a new theme for.
    private ImmutableArray<Relationship> RestorePreserved(PartName? owner, ImmutableArray<Relationship> relationships, SlideBase? page)
    {
        if (_loaded.Content?.Preserved is not { } preserved || (owner is { } name && !_loaded.HasPart(name)))
        {
            return relationships;
        }

        ImmutableArray<Relationship>.Builder? restored = null;
        foreach (PreservedLink link in preserved.GetLinks(owner))
        {
            Relationship relationship = link.Relationship;
            if (relationship.ResolvedTarget is { } target
                && (_drafts.ContainsKey(target) || (owner is not null && _presentation.IsPreservedPartRemoved(target)))
                && !relationships.Any(existing => string.Equals(existing.Id, relationship.Id, StringComparison.Ordinal))
                && !(page is not null && IsMaster(page) && CommentPartsWiring.KindOf(relationship) == PartKind.Theme))
            {
                (restored ??= relationships.ToBuilder()).Add(relationship with { Type = StrictNameTranslator.TranslateRelationshipType(relationship.Type) });
            }
        }

        return restored?.ToImmutable() ?? relationships;
    }

    // An internal relationship to a part that is not saved: the part was missing in the source, or it belongs to a page that was removed.
    private void ResolveLostTargets()
    {
        _package = [.. _package.Where(relationship => !IsLost(relationship))];
        foreach (PartDraft draft in _drafts.Values)
        {
            if (!draft.Relationships.Any(IsLost))
            {
                continue;
            }

            var lost = draft.Relationships.Where(IsLost).Select(static relationship => relationship.Id).ToHashSet(StringComparer.Ordinal);
            HashSet<string> named = [];
            // Preserved XML of a part that is written anew can still name a preserved part that was removed; the source tells which IDs it names.
            bool removed = draft.Relationships.Any(relationship => lost.Contains(relationship.Id) && relationship.ResolvedTarget is { } target && _presentation.IsPreservedPartRemoved(target));
            if ((draft.Write is null || (removed && _loaded.HasPart(draft.Source ?? draft.Name))) && PptxPartTable.Get(draft.Kind).Payload == PartPayload.Xml)
            {
                using Stream content = draft.Blob?.OpenRead() ?? _loaded.FindPart(draft.Source ?? draft.Name)!.OpenRead();
                named = RelationshipUse.Find(_xml, content, draft.Name.Value, lost, anyAttribute: false);
            }

            draft.Relationships =
            [
                .. draft.Relationships
                    .Where(relationship => !IsLost(relationship) || named.Contains(relationship.Id))
                    .Select(relationship => IsLost(relationship) ? relationship with { Target = LostTarget, TargetMode = TargetMode.External, ResolvedTarget = null } : relationship),
            ];
        }
    }

    // PartNamingPolicy.Normalize (spec 21 section 6.4): the parts are numbered in the order in which a walk from the pages, in their order, and then from the package finds them. The names are
    // in the relationships only, so the XML of the parts stays as it is.
    private void NormalizeNames()
    {
        var entries = new List<PartNamingEntry>(_drafts.Count);
        var found = new HashSet<PartName>();
        var pages = _pageNames.Values.ToHashSet();
        foreach (SlideBase page in EnumeratePages())
        {
            Walk(_pageNames[page], page is Slide slide ? slide.Id : 0);
        }

        foreach (Relationship relationship in _package)
        {
            if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target })
            {
                Walk(target, 0);
            }
        }

        ImmutableArray<PartName> names = PartNameAllocator.Normalize(entries);
        var renamed = new Dictionary<PartName, PartName>(entries.Count);
        for (int i = 0; i < names.Length; i++)
        {
            renamed.Add(entries[i].Current, names[i]);
        }

        // What the walk did not find is not in the package either.
        PartDraft[] drafts = [.. _drafts.Values.Where(draft => renamed.ContainsKey(draft.Name))];
        _drafts.Clear();
        foreach (PartDraft draft in drafts)
        {
            PartName name = renamed[draft.Name];
            _drafts.Add(name, draft.Rename(name, [.. draft.Relationships.Select(relationship => Rename(relationship, name.MakeRelative))]));
        }

        _package = [.. _package.Select(relationship => Rename(relationship, static target => target.Value.TrimStart('/')))];

        void Walk(PartName start, uint slideId)
        {
            var open = new Stack<PartName>([start]);
            while (open.TryPop(out PartName name))
            {
                if (!_drafts.TryGetValue(name, out PartDraft? draft) || !found.Add(name))
                {
                    continue;
                }

                entries.Add(new PartNamingEntry(draft.Kind, name, entries.Count, SlideId: draft.Kind == PartKind.ModernComments ? slideId : 0));
                foreach (Relationship relationship in draft.Relationships.AsEnumerable().Reverse())
                {
                    if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && !pages.Contains(target))
                    {
                        open.Push(target);
                    }
                }
            }
        }

        Relationship Rename(Relationship relationship, Func<PartName, string> write)
        {
            return relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && renamed.TryGetValue(target, out PartName name) && name != target
                ? relationship with { Target = write(name), ResolvedTarget = name }
                : relationship;
        }
    }

    private bool IsLost(Relationship relationship)
    {
        return relationship.TargetMode == TargetMode.Internal && (relationship.ResolvedTarget is not { } target || !_drafts.ContainsKey(target));
    }

    internal static RelationshipCollection ToCollection(PartName? owner, ImmutableArray<Relationship> relationships)
    {
        var collection = new RelationshipCollection(owner);
        foreach (Relationship relationship in relationships)
        {
            // A target that is no part name cannot be added as internal; it leads nowhere, so it is written like the other lost targets.
            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is null)
            {
                collection.Add(relationship.Type, LostTarget, TargetMode.External, relationship.Id);
            }
            else
            {
                collection.Add(relationship.Type, relationship.Target, relationship.TargetMode, relationship.Id);
            }
        }

        return collection;
    }

    private static bool SameRelationships(ImmutableArray<Relationship> left, ImmutableArray<Relationship> right)
    {
        return left == right || (left.Length == right.Length && new HashSet<Relationship>(left).SetEquals(right));
    }

    private static string TypeOf(PartKind kind)
    {
        return PptxPartTable.Get(kind).RelationshipTypes[0];
    }

    private static bool IsMaster(SlideBase page)
    {
        return page is SlideMaster or NotesMaster or HandoutMaster;
    }

    private static PartKind KindOf(SlideBase page)
    {
        return page switch
        {
            SlideMaster => PartKind.SlideMaster,
            SlideLayout => PartKind.SlideLayout,
            NotesMaster => PartKind.NotesMaster,
            HandoutMaster => PartKind.HandoutMaster,
            NotesSlide => PartKind.NotesSlide,
            _ => PartKind.Slide,
        };
    }

    // ---- the archive --------------------------------------------------------------------------------------------------------------------------------------------------

    private void WriteArchive(Stream output)
    {
        PartPlan plan = BuildPlan();
        if (_loaded.Source is { } loaded && (_trackChanges || SignatureSaveStage.IsSigned(loaded.Package)))
        {
            _changes = new PartChangeTracker(loaded.Content.Tracker!, plan.Dirty);
            if (SignatureSaveStage.Run(loaded.Package, Signatures, _changes, _options.Security.Signatures, _format == DocumentFormat.PptxFlatXml, _scope) is { } removal)
            {
                Remove(removal);
                plan = BuildPlan();
            }
        }

        var content = new DraftContent(this);
        if (_loaded.Source is not { Package.Format: PackageFormat.Zip } source)
        {
            WriteTo(output, plan, content, null);
            return;
        }

        using Stream raw = source.Document.OpenRead();
        using var zip = ZipPackageReader.Open(raw, _scope, ZipRecoveryMode.OnFailure);
        WriteTo(output, plan, content, new ZipRawEntrySource(zip));
    }

    private PartPlan BuildPlan()
    {
        return PartPlan.Build(_loaded.Content?.Tracker, [.. _drafts.Values.Select(static draft => draft.ToEntry())], _package, new DirtyPartPlanOptions(PlanClass, Force));
    }

    // Only the relationships go: the plan leaves out what nothing leads to any more, the certificate parts of a removed signature included. A part of the
    // presentation that a damaged file also names as a signature stays, because the presentation still leads to it.
    private void Remove(SignatureRemoval removal)
    {
        if (removal.All)
        {
            _package = [.. _package.Where(static relationship => !string.Equals(relationship.Type, PackageSignatureInfo.OriginRelationshipType, StringComparison.Ordinal))];
            return;
        }

        foreach (PartDraft draft in _drafts.Values)
        {
            if (draft.Relationships.Any(IsRemoved))
            {
                draft.Relationships = draft.Relationships.RemoveAll(IsRemoved);
            }
        }

        bool IsRemoved(Relationship relationship)
        {
            return string.Equals(relationship.Type, PackageSignatureInfo.SignatureRelationshipType, StringComparison.Ordinal)
                && relationship.ResolvedTarget is { } target
                && _drafts.TryGetValue(target, out PartDraft? signature)
                && removal.Parts.Contains(signature.Source ?? target);
        }
    }

    private void WriteTo(Stream output, PartPlan plan, DraftContent content, IRawEntrySource? source)
    {
        // A plan keeps no output, so there is nothing to encrypt.
        if (_trackChanges || _isCopy || _presentation.ExistingSecurity is not { HasPassword: true } security)
        {
            WriteSealed(output, plan, content, source);
            return;
        }

        // Encryption is the last stage, after the signatures: it reads the finished package, and only its result reaches the output (FR-PPTX-008, FR-SEC-058).
        using var package = new PackageSpool(_blobs);
        WriteSealed(package, plan, content, source);
        EncryptedContainerWriter.Write(package, _format, security, output, _scope);
    }

    // The manifest of the provenance covers the bytes of the finished package, signatures included, so it goes in behind them (FR-ENH-162). A reader of the library gets a copy without one.
    private void WriteSealed(Stream output, PartPlan plan, DraftContent content, IRawEntrySource? source)
    {
        if (_trackChanges || _isCopy || _format == DocumentFormat.PptxFlatXml || _presentation.PackageSealer is not { } sealer)
        {
            WritePlain(output, plan, content, source);
            return;
        }

        using var finished = new PackageSpool(_blobs);
        WritePlain(finished, plan, content, source);
        using var prepared = new SealingSpool(_blobs);
        using Stream package = finished.OpenRead();
        sealer.Seal(package, prepared, output, _scope);
    }

    private sealed class SealingSpool(BlobStore blobs) : ISealingSpool, IDisposable
    {
        private readonly PackageSpool _spool = new(blobs);

        public Stream Writer => _spool;

        public Stream OpenRead()
        {
            return _spool.OpenRead();
        }

        public void Dispose()
        {
            _spool.Dispose();
        }
    }

    private void WritePlain(Stream output, PartPlan plan, DraftContent content, IRawEntrySource? source)
    {
        if (!_isCopy && Signatures is { Queued.Count: > 0, Signer: { } signer } signatures)
        {
            // Signing is the last stage: the signer reads the finished package (FR-SEC-164).
            SignatureStage.Run(signer, signatures.Queued, complete => _ = PptxWriter.WritePackage(complete, plan, content, source, _settings, _scope), _settings.Zip, _blobs, output, _scope);
            return;
        }

        if (_format != DocumentFormat.PptxFlatXml && _conformance == OoxmlConformance.Strict && _options.Pptx.StrictContent == StrictContentPolicy.Fail)
        {
            // Content that Strict cannot hold is found while the parts are written, and then nothing may have reached the output.
            using var complete = new PackageSpool(_blobs);
            _ = PptxWriter.WritePackage(complete, plan, content, source, _settings, _scope);
            using Stream finished = complete.OpenRead();
            finished.CopyTo(output);
            return;
        }

        if (_format == DocumentFormat.PptxFlatXml)
        {
            FlatOpcPptxWriter.Write(output, plan, content, source, _settings, _blobs, _scope);
            return;
        }

        _ = PptxWriter.WritePackage(output, plan, content, source, _settings, _scope);
    }

    // ---- the conformance class ----------------------------------------------------------------------------------------------------------------------------------------

    // The mappers have written Transitional. What they wrote is translated when the archive reaches it, and so is every Office part of the source when the class of the document changes or the
    // save rewrites everything; the relationship types follow with the relationships parts.
    private void ApplyConformance()
    {
        bool rewritesSource = PlanClass != _loaded.Conformance && PlanClass != OoxmlConformance.AsLoaded;
        if (_conformance == OoxmlConformance.Transitional && !rewritesSource)
        {
            return;
        }

        rewritesSource |= Force;
        var translator = new ConformanceTranslator(_scope, _conformance, ReportStrictContent);
        foreach (PartDraft draft in _drafts.Values.ToList())
        {
            if (draft.IsSourceContent && !rewritesSource)
            {
                continue;
            }

            if (_conformance == OoxmlConformance.Strict && StrictConstraints.FindPart(draft.ContentType) is not null)
            {
                ReportStrictContent(draft.Name.Value, draft.ContentType);
                _ = _drafts.Remove(draft.Name);
            }
            else if (ConformanceTranslator.IsTranslated(draft.ContentType))
            {
                _drafts[draft.Name] = new PartDraft(draft.Name, draft.Kind, draft.ContentType, draft.Relationships)
                {
                    Source = draft.Source,
                    Write = output =>
                    {
                        using Stream content = OpenDraft(draft);
                        translator.Translate(content, output, draft.Name.Value);
                    },
                };
            }
        }

        // The relationships to the parts that Strict cannot hold go with them; no XML that stays names them.
        if (_conformance == OoxmlConformance.Strict)
        {
            foreach (PartDraft draft in _drafts.Values)
            {
                draft.Relationships = [.. draft.Relationships.Where(relationship => relationship.ResolvedTarget is not { } target || _drafts.ContainsKey(target) || !IsStrictOmission(target))];
            }
        }
    }

    private bool IsStrictOmission(PartName target)
    {
        return _loaded.HasPart(target) && StrictConstraints.FindPart(_loaded.ContentTypeOf(target)) is not null;
    }

    private Stream OpenDraft(PartDraft draft)
    {
        if (draft.Write is not { } write)
        {
            return draft.Blob?.OpenRead() ?? _loaded.FindPart(draft.Source!.Value)!.OpenRead();
        }

        var content = new MemoryStream();
        write(content);
        content.Position = 0;
        return content;
    }

    private void ReportStrictContent(string partName, string construct)
    {
        if (_strictContent is { } found)
        {
            found.Add((partName, construct));
            return;
        }

        var location = new DiagnosticLocation(PartName: partName);
        if (_options.Pptx.StrictContent == StrictContentPolicy.DropWithWarning)
        {
            _scope.Diagnostics.Report(DiagnosticDescriptors.StrictIncompatibleContent, location, deduplicationKey: partName + "|" + construct);
            return;
        }

        string message = "The Strict conformance class cannot hold " + construct + " of the part " + partName + " (StrictContentPolicy.Fail). Nothing was written.";
        _scope.Diagnostics.ReportAndThrow(
            new Diagnostic
            {
                Code = DiagnosticDescriptors.StrictIncompatibleContent.Code,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = message,
                Location = location,
            },
            new FeatureNotSupportedException(DiagnosticDescriptors.StrictIncompatibleContent.Code, message, location));
    }

    // The class that the part plan compares with that of the source. A document of the first edition is Transitional as it is, so saving it as such changes nothing.
    private OoxmlConformance PlanClass => _conformance == OoxmlConformance.Transitional && _loaded.Conformance == OoxmlConformance.Ecma376First ? OoxmlConformance.AsLoaded : _conformance;

    [DoesNotReturn]
    private void ThrowNotSupported(string feature, string task)
    {
        string message = FormattableString.Invariant($"{feature} is not implemented yet for the format {_format} (spec 21, {task}). Nothing was written.");
        _scope.Diagnostics.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = message,
            },
            new FeatureNotSupportedException(FormatErrorCodes.Write, message));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------------

    // What the presentation was loaded from, or nothing for a new one, so that the steps ask the same questions of both.
    private sealed class LoadedParts(PptxSourcePackage? source)
    {
        public PptxSourcePackage? Source => source;

        public PackageContent? Content => source?.Content;

        public PartName? MainName => source?.Content.Main?.Name;

        public OoxmlConformance Conformance => source?.Content.Tracker!.Conformance ?? OoxmlConformance.Transitional;

        public SourcePage? FindPage(SlideBase page)
        {
            return source?.Pages.GetValueOrDefault(page);
        }

        public OpcPart? FindPart(PartName name)
        {
            return source?.Package.GetPart(name);
        }

        public bool HasPart(PartName name)
        {
            return source is not null && source.Content.Tracker!.TryGetPart(name, out _);
        }

        public bool IsDirty(PartName name)
        {
            return source is not null && source.Content.Tracker!.IsDirty(name);
        }

        public PartKind KindOf(PartName name)
        {
            return source is not null && source.Content.Parts!.TryGetPart(name, out DispatchedPart? part) ? part.Kind : PartKind.Unknown;
        }

        public string ContentTypeOf(PartName name)
        {
            return source is not null && source.Content.Tracker!.TryGetPart(name, out SourcePart? part) && part!.ContentType.Length > 0
                ? part.ContentType
                : PptxPartTable.Get(KindOf(name)).WriteContentType ?? UnknownContentType;
        }

        // With the Transitional types that the mappers know, whatever the class of the source.
        public ImmutableArray<Relationship> RelationshipsOf(PartName? name)
        {
            return name is { } part && source is not null && source.Content.Tracker!.TryGetPart(part, out SourcePart? found)
                ? StrictNameTranslator.TranslateRelationshipTypes(source.ReplaceTarget is { } replace ? [.. found!.Relationships.Select(replace)] : found!.Relationships)
                : [];
        }

        public PartName? FindRelated(PartName owner, PartKind kind)
        {
            foreach (Relationship relationship in RelationshipsOf(owner))
            {
                if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } && CommentPartsWiring.KindOf(relationship) == kind && HasPart(target))
                {
                    return target;
                }
            }

            return null;
        }
    }

    private sealed class DraftContent(PptxPresentationSaver saver) : IPptxPartContent
    {
        public void WritePart(PartPlanEntry entry, Stream output)
        {
            PartDraft draft = saver._drafts[entry.Name];
            if (draft.Write is { } write)
            {
                write(output);
                return;
            }

            using Stream content = draft.Blob?.OpenRead() ?? saver._loaded.FindPart(draft.Source!.Value)!.OpenRead();
            content.CopyTo(output);
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            PartDraft draft = saver._drafts[entry.Name];
            if (draft.Blob is { } blob)
            {
                return blob;
            }

            if (draft.Write is null && saver._loaded.Content!.Binaries!.TryGet(draft.Source!.Value, out RegisteredBinaryPart? registered))
            {
                return saver._presentation.Blobs.Get(saver._loaded.Content.Binaries.GetBlobId(registered!));
            }

            using var copy = new PackageSpool(saver._blobs);
            WritePart(entry, copy);
            using Stream part = copy.OpenRead();
            return saver._blobs.Get(saver._blobs.Add(part, saver._scope.Cancellation));
        }
    }
}
