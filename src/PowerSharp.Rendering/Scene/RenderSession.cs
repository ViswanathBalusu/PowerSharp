// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Scene;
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
            new ImageMaterializer(new ImageMaterializerOptions { Blobs = snapshot.Presentation.Blobs, Diagnostics = snapshot.Options.Diagnostics }),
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

    /// <summary>Creates a session with a font provider, which the caller keeps, and a builder.</summary>
    internal static RenderSession Create(Presentation presentation, RenderOptions? options, IFontProvider? fonts, ISceneBuilder? builder = null, CacheSwitch caches = CacheSwitch.Enabled)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        RenderOptions used = options ?? new RenderOptions();
        var sessionFonts = SessionFonts.Create(presentation, used, fonts);
        var snapshot = new SessionSnapshot(presentation, used, sessionFonts.Provider);
        return new RenderSession(snapshot, sessionFonts, builder ?? SceneBuilder.Instance, new SessionCaches(caches));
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
        ArgumentNullException.ThrowIfNull(selection);
        State? state = Volatile.Read(ref _state);
        ObjectDisposedException.ThrowIf(state is null, this);
        state.Snapshot.ThrowIfStale();
        IReadOnlyList<PageRef> pages = PageEnumerator.GetPages(state.Snapshot, state.Caches, selection);
        state.Snapshot.ThrowIfStale();
        return pages;
    }

    /// <summary>Builds one page. Slides, layouts, masters, the notes master and the handout master can be built, hidden slides included.</summary>
    /// <param name="page">The page. Its source must be a page of the presentation that fits its kind.</param>
    /// <param name="ct">A token that cancels the build.</param>
    /// <returns>The page.</returns>
    /// <exception cref="ArgumentException"><paramref name="page"/> names no page of the presentation, or one of a kind that cannot be built.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed after the session was created; the message names both versions.</exception>
    /// <exception cref="NotSupportedException"><paramref name="page"/> is a notes page, which cannot be drawn yet.</exception>
    /// <exception cref="ObjectDisposedException">The session or the presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.DiagnosticAbortedException">The sink of <see cref="RenderOptions.Diagnostics"/> asked to stop.</exception>
    public ScenePage BuildPage(PageRef page, CancellationToken ct = default)
    {
        State? state = Volatile.Read(ref _state);
        ObjectDisposedException.ThrowIf(state is null, this);
        SessionSnapshot snapshot = state.Snapshot;
        ct.ThrowIfCancellationRequested();
        snapshot.ThrowIfStale();
        snapshot.Reporter.ThrowIfAborted();
        var request = new PageBuildRequest(snapshot, state.Caches, page, FindSource(snapshot.Presentation, page));
        ScenePage result;
        try
        {
            result = _builder.Build(request, ct);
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

    private static SlideBase FindSource(Presentation presentation, PageRef page)
    {
        if (page.Source is null)
        {
            throw new ArgumentException("The page has no source.", nameof(page));
        }

        if (page.Kind is ScenePageKind.NotesPage)
        {
            // T24.09.02 and T24.09.04 draw them.
            throw new NotSupportedException("Notes pages cannot be drawn yet.");
        }

        if (page.Index < 0 || page.SubPage != 0)
        {
            throw new ArgumentException(FormattableString.Invariant($"There is no page {page.Index}, part {page.SubPage}, of '{page.Source}'."), nameof(page));
        }

        if (page.Kind is ScenePageKind.HandoutPage)
        {
            return HandoutPageBuilder.FindSource(presentation, page);
        }

        if (page.Kind is not (ScenePageKind.Slide or ScenePageKind.Layout or ScenePageKind.Master or ScenePageKind.NotesMaster or ScenePageKind.HandoutMaster))
        {
            throw new ArgumentException(FormattableString.Invariant($"Pages of the kind {page.Kind} cannot be built."), nameof(page));
        }

        RefResolution resolution = page.Source.Resolve(presentation);
        return (page.Kind, resolution.Node) switch
        {
            (ScenePageKind.Slide, Slide slide) => slide,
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
