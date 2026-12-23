// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// What a session captures when it is created: the presentation and its version, the options, the font provider and the reporter of the
/// session (FR-SCN-001). It is immutable and shared by all page builds.
/// </summary>
/// <remarks>The model is not copied. A page is valid only while <see cref="IsStale"/> is <see langword="false"/>, and code that builds pages only reads the model (FR-SCN-007).</remarks>
internal sealed class SessionSnapshot
{
    private readonly bool _isForSlideImages;

    internal SessionSnapshot(Presentation presentation, RenderOptions options, IFontProvider fonts)
    {
        Presentation = presentation;
        Version = presentation.Version;
        Options = options;
        Fonts = fonts;
        Reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
    }

    private SessionSnapshot(SessionSnapshot session, RenderOptions options)
    {
        Presentation = session.Presentation;
        Version = session.Version;
        Options = options;
        Fonts = session.Fonts;
        Reporter = session.Reporter;
        _isForSlideImages = true;
    }

    internal Presentation Presentation { get; }

    /// <summary>
    /// Gets the snapshot for slides that are drawn on notes pages and handouts: the same session, without what belongs to the page around them: comments,
    /// the overlay, the structure and the state of the animations.
    /// </summary>
    internal SessionSnapshot ForSlideImages => field ??= new SessionSnapshot(
        this,
        Options with { PageLayout = SlidePageLayout.Default, Overlay = null, Structure = StructureMode.None, AnimationState = null });

    /// <summary>
    /// Gets a value indicating whether the page of a slide is kept for the notes pages and handouts of the session, because it is what they show. A session whose pages
    /// are slides does not need it twice.
    /// </summary>
    internal bool KeepsSlides => _isForSlideImages || Options is { PageLayout: not SlidePageLayout, Overlay: null, Structure: StructureMode.None };

    /// <summary>Gets the version that was captured.</summary>
    internal long Version { get; }

    internal RenderOptions Options { get; }

    /// <summary>Gets the font provider. The session does not own it.</summary>
    internal IFontProvider Fonts { get; }

    /// <summary>Gets the reporter of the session. It is thread-safe.</summary>
    internal DiagnosticsReporter Reporter { get; }

    /// <summary>Gets whether the presentation changed since the capture.</summary>
    internal bool IsStale => Presentation.Version != Version;

    /// <summary>Throws when the presentation changed or was disposed since the capture.</summary>
    /// <param name="cause">The exception that the change led to, if any.</param>
    internal void ThrowIfStale(Exception? cause = null)
    {
        ObjectDisposedException.ThrowIf(Presentation.IsDisposed, Presentation);
        long current = Presentation.Version;
        if (current != Version)
        {
            throw new InvalidOperationException(
                FormattableString.Invariant($"The presentation changed after the render session was created: the session shows version {Version}, the presentation is at version {current}. Create a new session."),
                cause);
        }
    }
}
