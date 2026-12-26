// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering;

/// <summary>
/// Builds the pages of one version of a presentation with one set of options and one font provider (spec 24 section 4.1). All pages of an export
/// come from one session.
/// </summary>
/// <remarks>
/// <para>
/// A session does not copy the presentation. It remembers <see cref="Presentation.Version"/>, and <see cref="BuildPage"/> refuses to work after the
/// presentation changed; create a new session then. Building pages never changes the presentation.
/// </para>
/// <para>
/// Different threads can build pages of one session at the same time, as long as no thread changes the presentation. The result does not depend on
/// the number of threads or the order of the pages.
/// </para>
/// <para>
/// What cannot be drawn as declared is reported to <see cref="RenderOptions.Diagnostics"/> and does not stop the page: PS2401 to PS2414 for scene construction itself, and the codes of
/// text, pictures, tables, charts, SmartArt, ink and 3D models for their content. An element that fails is left out and reported as PS2414.
/// </para>
/// <para>Dispose the session to release its caches. Pages that it returned stay valid. The presentation is not disposed.</para>
/// </remarks>
public sealed class RenderSession : IDisposable
{
    private readonly ISceneBuilder _builder;
    private readonly MaterializationCache _images;
    private readonly SessionFonts _fonts;
    private State? _state;

    private RenderSession(SessionSnapshot snapshot, SessionFonts fonts, ISceneBuilder builder, SessionCaches caches)
    {
        _fonts = fonts;
        PresentationVersion = snapshot.Version;
        Options = snapshot.Options;
        _builder = builder;
        Caches = caches;
        _state = new State(snapshot, caches);
        _images = new MaterializationCache(
            // The backends draw their own placeholder for a picture that cannot be decoded and report it (spec 25 FR-RAS-178).
            new ImageMaterializer(ImageOptionsBridge.ToMaterializerOptions(snapshot)),
            SessionCaches.ImageBytes);
    }

    /// <summary>Gets the caches, for their counters.</summary>
    internal SessionCaches Caches { get; }

    /// <summary>Gets the version of the presentation that the session shows.</summary>
    public long PresentationVersion { get; }

    /// <summary>Gets the options of the session.</summary>
    public RenderOptions Options { get; }

    /// <summary>
    /// Gets the source of the pixels of the pictures on the pages of the session. Pass it to the backend that draws them, for example as
    /// <see cref="Raster.RasterBackendOptions.ImageMaterializer"/>. It keeps what it decoded and works until the session or the presentation is disposed.
    /// </summary>
    public IImageMaterializer ImageMaterializer => _images;

    // The file of a picture, which the PDF export embeds unchanged when it can (FR-PDF-142).
    internal IBlobSource? FindBlob(BlobId id)
    {
        return _state?.Snapshot.Presentation.Blobs.TryGet(id, out IBlobSource? source) == true ? source : null;
    }

    /// <summary>Creates a session for the current version of a presentation.</summary>
    /// <param name="presentation">The presentation. It must not change or be disposed while the session builds pages.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The session.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    public static RenderSession Create(Presentation presentation, RenderOptions? options = null)
    {
        return Create(presentation, options, fonts: null);
    }

    /// <summary>Gets the fonts that the pages are drawn with, those of the presentation included.</summary>
    internal IFontProvider FontProvider => _fonts.Provider;

    /// <summary>Creates a session with a font provider, which the caller keeps, and a builder.</summary>
    internal static RenderSession Create(Presentation presentation, RenderOptions? options, IFontProvider? fonts, ISceneBuilder? builder = null, CacheSwitch caches = CacheSwitch.Enabled)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        RenderOptions used = options ?? new RenderOptions();
        if (fonts is null)
        {
            used = SessionFonts.Resolve(presentation, used);
        }

        var sessionFonts = SessionFonts.Create(presentation, used, fonts);
        var snapshot = new SessionSnapshot(presentation, used, sessionFonts.Provider);
        return new RenderSession(snapshot, sessionFonts, builder ?? SceneBuilder.Instance, new SessionCaches(caches) { Store = RenderCacheStage.Create(snapshot) });
    }

    /// <summary>Lists the pages of a selection for <see cref="RenderOptions.PageLayout"/>, to pass to <see cref="BuildPage"/>.</summary>
    /// <remarks>
    /// Hidden slides are left out unless <see cref="RenderOptions.IncludeHiddenSlides"/> or <see cref="PageSelection.IncludeHidden"/> is
    /// <see langword="true"/>. With a <see cref="NotesPageLayout"/>, notes that need
    /// more room follow on pages with a <see cref="PageRef.SubPage"/> above 0. Layouts and masters are never listed; address them with a <see cref="PageRef"/> of their kind.
    /// </remarks>
    /// <param name="selection">The slides.</param>
    /// <returns>The pages in the order of the selection; empty when every selected slide is hidden.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selection"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="selection"/> names a slide that does not exist.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed after the session was created.</exception>
    /// <exception cref="ObjectDisposedException">The session or the presentation was disposed.</exception>
    public IReadOnlyList<PageRef> GetPages(PageSelection selection)
    {
        return ListPages(selection, CancellationToken.None);
    }

    /// <summary>Lists the pages; long notes and comments are laid out for it, which the token cancels.</summary>
    internal IReadOnlyList<PageRef> ListPages(PageSelection selection, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(selection);
        State? state = Volatile.Read(ref _state);
        ObjectDisposedException.ThrowIf(state is null, this);
        state.Snapshot.ThrowIfStale();
        IReadOnlyList<PageRef> pages = PageEnumerator.GetPages(state.Snapshot, state.Caches, selection, ct);
        state.Snapshot.ThrowIfStale();
        return pages;
    }

    /// <summary>
    /// Builds one page. Slides, layouts, masters, the notes master, the handout master, notes pages and handout pages can be built, hidden slides included.
    /// </summary>
    /// <param name="page">The page. Its source must be a page of the presentation that fits its kind.</param>
    /// <param name="ct">A token that cancels the build.</param>
    /// <returns>The page.</returns>
    /// <exception cref="ArgumentException"><paramref name="page"/> names no page of the presentation, or one of a kind that cannot be built.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed after the session was created; the message names both versions.</exception>
    /// <exception cref="ObjectDisposedException">The session or the presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.DiagnosticAbortedException">The sink of <see cref="RenderOptions.Diagnostics"/> asked to stop.</exception>
    public ScenePage BuildPage(PageRef page, CancellationToken ct = default)
    {
        return BuildOutputPage(page, output: null, ct);
    }

    /// <summary>Gets the pages of an output, which links to slides are counted in.</summary>
    internal OutputPages GetOutput(IReadOnlyList<PageRef> pages)
    {
        State? state = Volatile.Read(ref _state);
        ObjectDisposedException.ThrowIf(state is null, this);
        return OutputPages.Of(state.Snapshot, pages);
    }

    /// <summary>Builds one page of an output, or one that stands alone, whose links lead to the pages of all slides.</summary>
    internal ScenePage BuildOutputPage(PageRef page, OutputPages? output, CancellationToken ct)
    {
        return Build(state => output is null ? CreateRequest(state, page, ct) : CreateRequest(state, page, ct) with { Output = output }, ct);
    }

    /// <summary>
    /// Builds a page that shows one shape and the shapes in it, drawn as on their slide (FR-SCN-387), for example to export it as a vector picture. The elements, links and
    /// metrics of the page are those of the shape, in points of the page.
    /// </summary>
    /// <param name="shape">The ref of a shape or group on a slide, layout or master. A hidden shape is drawn too; hidden shapes in it are left out.</param>
    /// <param name="options">What the page shows, or <see langword="null"/> for the defaults: the shape with its line and effects, without a background.</param>
    /// <param name="ct">A token that cancels the build.</param>
    /// <returns>The page, of the kind <see cref="ScenePageKind.ShapeImage"/>. A side that would be 0, as of a level line, is 1 point.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> names no shape of the presentation, or <paramref name="options"/> has unknown bounds.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed after the session was created; the message names both versions.</exception>
    /// <exception cref="ObjectDisposedException">The session or the presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.DiagnosticAbortedException">The sink of <see cref="RenderOptions.Diagnostics"/> asked to stop.</exception>
    public ScenePage BuildShapePage(ElementRef shape, ShapePageOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ShapePageOptions used = options ?? new ShapePageOptions();
        if (!Enum.IsDefined(used.Bounds))
        {
            throw new ArgumentException(FormattableString.Invariant($"There are no bounds of the kind {used.Bounds}."), nameof(options));
        }

        return Build(state => CreateRequest(state, shape, used), ct);
    }

    /// <summary>Builds the page of a paragraph in the text of a shape (FR-SCN-386).</summary>
    internal ScenePage BuildParagraphPage(ElementRef shape, Paragraph paragraph, CancellationToken ct)
    {
        return Build(
            state =>
            {
                PageBuildRequest request = CreateRequest(state, shape, new ShapePageOptions());
                return request with { Shape = request.Shape! with { Paragraph = paragraph } };
            },
            ct);
    }

    /// <summary>Builds a page of the size of a slide with a part of it, for transitions that move shapes.</summary>
    /// <exception cref="ArgumentException">The slide is not one of the presentation of the session.</exception>
    internal ScenePage BuildPart(Slide slide, PagePart part, CancellationToken ct)
    {
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        return Build(
            state => ReferenceEquals(presentation, state.Snapshot.Presentation)
                ? CreateRequest(state, page, ct) with { Part = part }
                : throw new ArgumentException("The slide is not one of the presentation of the session.", nameof(slide)),
            ct);
    }

    /// <summary>Builds the page of a slide at a moment of its animations, so that one session serves all frames of a show.</summary>
    /// <param name="slide">The slide, which must be in the presentation of the session.</param>
    /// <param name="state">What its animated shapes look like.</param>
    /// <param name="ct">A token that cancels the build.</param>
    internal ScenePage BuildFrame(Slide slide, SlideAnimationState state, CancellationToken ct)
    {
        PageRef page = SlidePages.Find(slide).Page;
        return Build(current => CreateRequest(current, page, ct) with { Animation = state }, ct);
    }

    private ScenePage Build(Func<State, PageBuildRequest> createRequest, CancellationToken ct)
    {
        State? state = Volatile.Read(ref _state);
        ObjectDisposedException.ThrowIf(state is null, this);
        SessionSnapshot snapshot = state.Snapshot;
        ct.ThrowIfCancellationRequested();
        snapshot.ThrowIfStale();
        snapshot.Reporter.ThrowIfAborted();
        PageBuildRequest request = createRequest(state);
        ScenePage result;
        try
        {
            result = state.Caches.Store is { } store ? store.GetPage(request, _builder, ct) : _builder.Build(request, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && snapshot.IsStale)
        {
            // A change during the build can break it anywhere; the change is what the caller has to know.
            snapshot.ThrowIfStale(exception);
            throw;
        }

        // A page that was read while the presentation changed can mix two versions.
        snapshot.ThrowIfStale();
        snapshot.Reporter.ThrowIfAborted();
        return result;
    }

    /// <summary>
    /// Builds the pages of a selection and yields them in page order (FR-SCN-470). Up to <see cref="RenderOptions.MaxDegreeOfParallelism"/> pages
    /// (by default the number of processors) are built at a time on the thread pool, and no more finished pages wait than that. With a degree of 1,
    /// and on platforms without threads, each page is built on the calling thread when it is asked for. The pages are the same whatever the degree.
    /// </summary>
    /// <remarks><see cref="RenderOptions.Progress"/> is told of each page before it is yielded, on the thread that enumerates the pages.</remarks>
    /// <param name="selection">The slides.</param>
    /// <param name="ct">A token that cancels the builds.</param>
    /// <returns>The pages, built while they are enumerated. Links to slides are counted in this output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selection"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="selection"/> names a slide that does not exist.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed after the session was created.</exception>
    /// <exception cref="ObjectDisposedException">The session or the presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled; mostly thrown while the pages are enumerated.</exception>
    public IEnumerable<ScenePage> BuildPages(PageSelection selection, CancellationToken ct = default)
    {
        IReadOnlyList<PageRef> pages = ListPages(selection, ct);
        return BuildPages(pages, Options.MaxDegreeOfParallelism, ct);
    }

    /// <summary>Builds pages in the order of a list, each when it is asked for. The list is the output that links to slides are counted in.</summary>
    internal IEnumerable<ScenePage> BuildPages(IReadOnlyList<PageRef> pages, int? maxDegreeOfParallelism, CancellationToken ct)
    {
        OutputPages output = GetOutput(pages);
        int degree = Math.Min(ParallelismPolicy.EffectiveDegree(maxDegreeOfParallelism), pages.Count);
        foreach (ScenePage page in ParallelPageBuilder.Build(pages, degree, page => BuildOutputPage(page, output, ct), Options.Progress, ct))
        {
            yield return page;
        }
    }

    /// <summary>
    /// Releases the caches of the session and ends its diagnostics. Builds that run on other threads finish; later ones throw
    /// <see cref="ObjectDisposedException"/>. Calling it more than once does nothing.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _state, null) is { } state)
        {
            state.Caches.Clear();
            _images.Dispose();
            _fonts.Dispose();
            _ = state.Snapshot.Reporter.Complete();
        }
    }

    private static PageBuildRequest CreateRequest(State state, PageRef page, CancellationToken ct)
    {
        SessionSnapshot snapshot = state.Snapshot;
        SlideBase source = FindSource(snapshot, page);
        if (page.Kind is ScenePageKind.NotesPage)
        {
            var slide = (Slide)source;
            var notes = new PageBuildRequest(snapshot, state.Caches, page, GeneratedNotesPage.FindSource(slide, snapshot.Presentation)) { Slide = slide };
            if (SlideWithNotesComposer.Find(notes) is { } below)
            {
                return notes with { OwnSize = SlideWithNotesComposer.GetSize(notes, slide, below.Notes, ct) ?? throw NoPage(page) };
            }

            return page.SubPage == 0 || page.SubPage < NotesContinuation.CountPages(notes, ct) ? notes : throw NoPage(page);
        }

        var request = new PageBuildRequest(snapshot, state.Caches, page, source) { Animation = page.Step?.GetState() };
        return page.Kind is ScenePageKind.HandoutPage ? HandoutPageBuilder.Complete(request, ct) : request;
    }

    private static PageBuildRequest CreateRequest(State state, ElementRef reference, ShapePageOptions options)
    {
        if (reference.Resolve(state.Snapshot.Presentation).Node is not Shape shape || shape.FindAncestor<SlideBase>() is not { } source)
        {
            throw new ArgumentException(FormattableString.Invariant($"'{reference}' is not a shape of the presentation."), nameof(reference));
        }

        var page = new PageRef(ScenePageKind.ShapeImage, (source as Slide)?.Index ?? 0, reference);
        return new PageBuildRequest(state.Snapshot, state.Caches, page, source) { Shape = new ShapePageContent(shape, options) };
    }

    private static ArgumentException NoPage(PageRef page)
    {
        return new ArgumentException(FormattableString.Invariant($"There is no page {page.Index}, part {page.SubPage}, of '{page.Source}'."), nameof(page));
    }

    // The slide of a notes page, and of the others the page that they are drawn from.
    private static SlideBase FindSource(SessionSnapshot snapshot, PageRef page)
    {
        Presentation presentation = snapshot.Presentation;
        if (page.Source is null)
        {
            throw new ArgumentException("The page has no source.", nameof(page));
        }

        // CreateRequest looks for the further pages of notes.
        if (page.Index < 0 || page.SubPage < 0 || (page.SubPage > 0 && page.Kind is not ScenePageKind.NotesPage))
        {
            throw NoPage(page);
        }

        if (page.Kind is ScenePageKind.HandoutPage)
        {
            return HandoutPageBuilder.FindSource(presentation, page, HandoutPageBuilder.LayoutOf(snapshot.Options).IncludeCommentPages || page.Slides?.CommentPage is not null);
        }

        if (page.Kind is not (ScenePageKind.Slide or ScenePageKind.NotesPage or ScenePageKind.Layout or ScenePageKind.Master or ScenePageKind.NotesMaster or ScenePageKind.HandoutMaster))
        {
            throw new ArgumentException(page.Kind is ScenePageKind.ShapeImage
                ? "The page of a shape is built by BuildShapePage."
                : FormattableString.Invariant($"Pages of the kind {page.Kind} cannot be built."), nameof(page));
        }

        RefResolution resolution = page.Source.Resolve(presentation);
        return (page.Kind, resolution.Node) switch
        {
            (ScenePageKind.Slide or ScenePageKind.NotesPage, Slide slide) => slide,
            (ScenePageKind.Layout, SlideLayout layout) => layout,
            (ScenePageKind.Master, SlideMaster master) => master,
            (ScenePageKind.NotesMaster, NotesMaster notesMaster) => notesMaster,
            (ScenePageKind.HandoutMaster, HandoutMaster handoutMaster) => handoutMaster,
            _ => throw new ArgumentException(FormattableString.Invariant($"'{page.Source}' is not a page of the kind {page.Kind} in the presentation."), nameof(page)),
        };
    }

    // Held in one reference, so that a build sees both or neither when another thread disposes the session.
    private sealed record State(SessionSnapshot Snapshot, SessionCaches Caches);
}
