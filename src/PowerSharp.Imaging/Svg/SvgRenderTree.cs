// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Svg;

/// <summary>The options of a <see cref="SvgRenderTree"/>: limits, conditional processing and the sources of the features that later tasks add.</summary>
internal sealed record SvgRenderOptions
{
    private readonly ImageLimits _limits = ImageLimits.Default;

    /// <summary>
    /// Gets the limits: <see cref="ImageLimits.MaxSvgDepth"/> bounds the nesting of rendered elements, <c>use</c> instances included, and
    /// <see cref="ImageLimits.MaxSvgUseExpansions"/> the <c>use</c> instantiations; <see cref="ImageLimits.Action"/> decides whether
    /// exceeding one drops the excess (PS1416) or throws.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    internal ImageLimits Limits
    {
        get => _limits;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _limits = value;
        }
    }

    /// <summary>Gets the system languages of <c>systemLanguage</c> (FR-IMG-519), or <see langword="null"/> for <c>en</c> alone (the render culture is not known here).</summary>
    internal IReadOnlyList<string>? SystemLanguages { get; init; }

    /// <summary>Gets the source of gradient and pattern paints (task T14.06.06), or <see langword="null"/>: references to paint servers then use their fallback.</summary>
    internal ISvgPaintServerSource? PaintServers { get; init; }

    /// <summary>Gets the source of markers (task T14.19.02), or <see langword="null"/>: shapes then have no markers.</summary>
    internal ISvgMarkerSource? Markers { get; init; }

    /// <summary>Gets the source of glyph runs and boxes of text for clip paths and bounding boxes (task T14.19.01), or <see langword="null"/>: text children of a <c>clipPath</c> then contribute nothing (PS1410).</summary>
    internal ISvgTextClipSource? TextClips { get; init; }

    /// <summary>Gets the source of laid-out text (task T14.19.01), or <see langword="null"/>: <c>text</c> elements are then not rendered. It also serves the clip paths, filters and bounding boxes when <see cref="TextClips"/> is not set.</summary>
    internal SvgTextSource? Text { get; init; }

    /// <summary>Gets the rasterizer, sink and resolution of filters (task T14.19.03), or <see langword="null"/>: filtered elements are then drawn unfiltered (PS1410).</summary>
    internal SvgFilterSettings? Filters { get; init; }

    /// <summary>Gets how a glyph of a font is interpreted, or <see langword="null"/> for a picture.</summary>
    internal SvgGlyphOptions? Glyph { get; init; }

    /// <summary>
    /// Gets a value that tells whether the commands of each rendered element are enclosed in an element scope whose ref is the element name, so that a
    /// reader of the display list sees the structure of the document (spec 14 section 6.10). Text that is not anchored at its start has
    /// <see cref="MiddleText"/> or <see cref="EndText"/> for its name.
    /// </summary>
    internal bool MarkElements { get; init; }

    /// <summary>The ref of a text element with <c>text-anchor: middle</c>.</summary>
    internal const string MiddleText = "text-middle";

    /// <summary>The ref of a text element with <c>text-anchor: end</c>.</summary>
    internal const string EndText = "text-end";
}

/// <summary>
/// Walks the element tree of an SVG document in document order and emits its rendering into a display list (spec 14 section 6.9,
/// RR-IMG-010, FR-IMG-502, FR-IMG-509, FR-IMG-524, FR-IMG-526): viewports, groups, <c>switch</c>, <c>use</c> and the shapes, which
/// <see cref="SvgPainter"/> paints.
/// </summary>
/// <remarks>
/// <para>
/// <b>Groups become layers only when needed</b> (RR-IMG-010). A container (<c>g</c>, <c>a</c>, <c>switch</c>, a nested <c>svg</c>, the
/// target of a <c>use</c>) and a <c>use</c> element open a layer only for <c>opacity</c> below 1, a <c>mix-blend-mode</c> other than
/// <c>normal</c> or <c>isolation: isolate</c> (FR-IMG-524; masks and filters add theirs in their tasks); otherwise they emit only their
/// transform, and nothing at all when the transform is the identity. A container with <c>opacity</c> 0, a singular transform or no
/// child element that renders emits nothing. The root <c>svg</c> opens a layer only for its <c>opacity</c>: the image is composited as an isolated
/// whole, so its own blend mode and isolation have nothing to act on.
/// </para>
/// <para>
/// <b>Structure</b> (spec 14 section 6.9.1). The root establishes the viewport of the given size and clips to it unless its
/// <c>overflow</c> is <c>visible</c> or <c>auto</c> (RR-IMG-042); a nested <c>svg</c> establishes a viewport at its x, y, width and height
/// and clips the same way. <c>defs</c>, <c>symbol</c> (rendered only through <c>use</c>), paint servers, clip paths, masks, markers,
/// filters and the descriptive elements render nothing. <c>display: none</c> removes an element with its subtree, and an element whose
/// <c>requiredExtensions</c> or <c>systemLanguage</c> fails is skipped (<see cref="SvgSwitch"/>); <c>switch</c> renders its first child
/// that passes. <c>a</c> renders as <c>g</c>, without a link. The <c>transform</c> attribute (with <c>transform-origin</c>) applies to
/// containers, <c>use</c>, shapes and nested <c>svg</c> (SVG 2); one in error is ignored with PS1410, and the root's is ignored (the image
/// is placed by its reference).
/// </para>
/// <para>
/// <b>use</b>. <see cref="SvgUseExpander"/> instantiates the target, with the <c>use</c> element as inheritance parent; the transform of
/// the <c>use</c> element applies first, then the clip of a <c>symbol</c> or <c>svg</c> target's viewport, then the content transform. When
/// <c>MaxSvgUseExpansions</c> is reached, interpretation stops and keeps what it produced (spec 14 section 6.9.11).
/// </para>
/// <para>
/// <b>Clip paths and masks</b> (spec 14 section 6.9.8, FR-IMG-513, FR-IMG-514). The <c>clip-path</c> and <c>mask</c> of a container, <c>use</c>,
/// shape or nested <c>svg</c> are applied by <see cref="SvgClipMask"/> right after its transform: clip scopes, or a layer with a soft
/// mask that takes the element's opacity and blend mode. The content of a <c>mask</c> is rendered by this tree into a sub-list.
/// </para>
/// <para>
/// <b>Not rendered yet.</b> <c>text</c> (task T14.19.01) and <c>image</c> (an <c>ImageResource</c> needs the identity of the encoded bytes,
/// which the scene pipeline provides) are skipped by this walk; the filter, clip path and mask of the root <c>svg</c> are not applied (filters of other elements are, when <see cref="SvgRenderOptions.Filters"/> names a rasterizer: T14.19.03).
/// </para>
/// <para>
/// <b>Safety.</b> The walk keeps its own stack, so no recursion depends on the input: the nesting of rendered elements, <c>use</c> instances
/// included, is bounded by <c>MaxSvgDepth</c> (PS1416, the subtree is dropped; FR-IMG-703). The checkpoint is ticked for every element, so
/// cancellation is honoured (FR-IMG-704). A transform whose product with the current transform is not finite drops the element. An instance
/// belongs to one interpretation, renders once, and is not safe for concurrent use.
/// </para>
/// </remarks>
internal sealed class SvgRenderTree : ISvgPaintServerHost, ISvgContentRenderer, ISvgElementRenderer
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private readonly SvgRenderOptions _options;
    private readonly SvgDocument _document;
    private readonly DiagnosticsReporter _reporter;
    private readonly SvgLimits _limits;
    private readonly IReadOnlyList<string> _languages;
    private readonly SvgPainter _painter;
    private readonly List<WorkItem> _work = [];
    private readonly List<ScopeKind> _scopes = [];
    private readonly List<SvgFilterSession> _filterSessions = [];
    private readonly CancellationToken _cancellation;
    private CancellationCheckpoint _checkpoint;
    private DisplayListBuilder? _builder;
    private SvgClipMask? _clipMask;
    private SvgFilters? _filters;
    private bool _stopped;

    /// <summary>Initializes the render tree of one interpretation.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The options.</param>
    /// <param name="reporter">The reporter that receives PS1410, PS1411, PS1412 and PS1416.</param>
    /// <param name="ct">The token that cancels the interpretation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal SvgRenderTree(SvgDocument document, SvgRenderOptions options, DiagnosticsReporter reporter, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(reporter);
        _options = options;
        _document = document;
        _reporter = reporter;
        _checkpoint = new CancellationCheckpoint(ct);
        _cancellation = ct;
        _limits = new SvgLimits(options.Limits, reporter);
        _languages = options.SystemLanguages ?? SvgSwitch.CreateDefaultLanguages((string?)null);
        Cascade = Cascade.Create(document, reporter, _checkpoint, options.Glyph);
        UseExpander = new SvgUseExpander(document, Cascade, options.Limits, reporter);
        _painter = new SvgPainter(document, reporter, options.PaintServers, options.Markers, this);
    }

    // The tree that renders the content of a paint server (a pattern tile) into another builder: it shares the document, the cascade
    // and the options of its parent, and has a work stack, scopes and use counters of its own.
    private SvgRenderTree(SvgRenderTree parent)
    {
        _options = parent._options;
        _document = parent._document;
        _reporter = parent._reporter;
        _checkpoint = parent._checkpoint;
        _cancellation = parent._cancellation;
        _limits = parent._limits;
        _languages = parent._languages;
        Cascade = parent.Cascade;
        UseExpander = new SvgUseExpander(_document, Cascade, _options.Limits, _reporter);
        _painter = new SvgPainter(_document, _reporter, _options.PaintServers, _options.Markers, this);
    }

    private enum ScopeKind : byte
    {
        Transform,
        Layer,
        Clip,

        // The content of the element goes to the builder of a filter session until this scope is closed (T14.19.03).
        Filter,
    }

    private enum ItemKind : byte
    {
        Enter,
        Exit,

        // The end of the element scope of SvgRenderOptions.MarkElements.
        EndMark,
    }

    private enum EnterMode : byte
    {
        // An element in the tree or the target of a use without a viewport.
        Normal,

        // A symbol or svg that a use instantiates: the instance has established its viewport, so only its content renders.
        ViewportContent,
    }

    /// <summary>Gets the cascade of the document.</summary>
    internal Cascade Cascade { get; }

    /// <summary>Gets the expander of the <c>use</c> elements.</summary>
    internal SvgUseExpander UseExpander { get; }

    /// <summary>Gets a value that tells whether a limit stopped the interpretation before the end of the document.</summary>
    internal bool IsStopped => _stopped;

    /// <inheritdoc/>
    SvgDocument ISvgPaintServerHost.Document => _document;

    /// <inheritdoc/>
    Cascade ISvgPaintServerHost.Cascade => Cascade;

    /// <inheritdoc/>
    DiagnosticsReporter ISvgPaintServerHost.Reporter => _reporter;

    /// <inheritdoc/>
    SvgLimits ISvgPaintServerHost.Limits => _limits;

    /// <inheritdoc/>
    void ISvgPaintServerHost.RenderContent(DisplayListBuilder builder, SvgElement container, double viewportWidth, double viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(container);
        var content = new SvgRenderTree(this);
        content._builder = builder;
        SvgStyle style = Cascade.GetStyle(container);
        content.PushChildren(container, style, viewportWidth, viewportHeight, Matrix3x2.Identity, depth: 2);
        content.Run();
    }

    // The text that clip paths, filters and bounding boxes see: the source set for them, else the text source of the options, attached to this interpretation.
    private ISvgTextClipSource? GetTextClipSource()
    {
        _options.Text?.Attach(this);
        return _options.TextClips ?? _options.Text;
    }

    // The clipping and masking of this interpretation, created when the first element needs it.
    private SvgClipMask ClipMask => _clipMask ??= new SvgClipMask(_document, Cascade, _limits, _reporter, _languages, GetTextClipSource(), this);

    // The filters of this interpretation, created when the first element needs them.
    private SvgFilters Filters => _filters ??= new SvgFilters(_document, Cascade, _limits, _options.Limits, _reporter, _languages, GetTextClipSource(), _options.Filters, this, _cancellation);

    /// <inheritdoc/>
    void ISvgContentRenderer.RenderChildren(DisplayListBuilder target, SvgElement container, SvgStyle containerStyle, double viewportWidth, double viewportHeight, Matrix3x2 userToViewport, int depth)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(containerStyle);

        // The content of a mask runs on this tree's own work stack, above the entries of the element that has the mask, into another builder.
        DisplayListBuilder? saved = _builder;
        int floor = _work.Count;
        _builder = target;
        try
        {
            PushChildren(container, containerStyle, viewportWidth, viewportHeight, userToViewport, depth);
            Run(floor);
        }
        finally
        {
            _builder = saved;
        }
    }

    /// <inheritdoc/>
    void ISvgElementRenderer.RenderElement(DisplayListBuilder target, SvgElement element, SvgStyle parentStyle, double viewportWidth, double viewportHeight, Matrix3x2 userToViewport, int depth)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(parentStyle);

        // The element referenced by an feImage runs on this tree's own work stack, above the entries of the filtered element, into another builder.
        DisplayListBuilder? saved = _builder;
        int floor = _work.Count;
        _builder = target;
        try
        {
            _work.Add(WorkItem.ForEnter(element, parentStyle, null, viewportWidth, viewportHeight, userToViewport, depth, EnterMode.Normal));
            Run(floor);
        }
        finally
        {
            _builder = saved;
        }
    }

    /// <summary>Renders the document at its intrinsic size (spec 14 section 6.1.9), in pixels: one user unit of the root viewport per unit of the builder.</summary>
    /// <param name="builder">The builder that receives the commands; its current transform maps image pixels to its space.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The instance has rendered already.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and <see cref="ImageLimits.Action"/> is <c>Fail</c>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal void Render(DisplayListBuilder builder)
    {
        (double width, double height) = SvgImageElement.GetIntrinsicSize(_document);
        Render(builder, width, height);
    }

    /// <summary>Renders the document into a viewport of a given size at the origin of the builder's current space (RR-IMG-010).</summary>
    /// <param name="builder">The builder that receives the commands.</param>
    /// <param name="width">The width of the root viewport, in the units of the builder.</param>
    /// <param name="height">The height of the root viewport.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The instance has rendered already.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and <see cref="ImageLimits.Action"/> is <c>Fail</c>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal void Render(DisplayListBuilder builder, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (_builder is not null)
        {
            throw new InvalidOperationException("A render tree renders once; create another for another rendering.");
        }

        _builder = builder;
        SvgElement root = _document.Root;
        SvgStyle style = Cascade.GetStyle(root);
        if (SvgPainter.IsDisplayNone(style))
        {
            return;
        }

        var viewport = SvgViewport.ForRoot(root, style, width, height);
        float opacity = SvgPainter.GetOpacity(style, CssProperty.Opacity);
        if (!viewport.IsRenderable || !(opacity > 0f))
        {
            return;
        }

        int opened = 0;
        if (opacity < 1f)
        {
            PushLayer(new LayerParams(opacity, BlendMode.Normal, isolated: true), ref opened);
        }

        if (viewport.Clips)
        {
            PushClip(viewport.Bounds, style, ref opened);
        }

        if (!TryPushTransform(viewport.Transform, ref opened))
        {
            Close(opened);
            return;
        }

        PushExit(opened, default, hasUse: false);
        PushChildren(root, style, viewport.UserWidth, viewport.UserHeight, viewport.Transform, depth: 2);
        Run();
    }

    /// <summary>
    /// Renders one element as a glyph (FR-LYT-336): as a <c>use</c> element outside the document would, in a square viewport that does not
    /// clip, with the glyph origin at 0, 0 and the y axis down.
    /// </summary>
    /// <param name="builder">The builder that receives the commands.</param>
    /// <param name="element">The element of the glyph; it may be the root element.</param>
    /// <param name="size">The side of the viewport.</param>
    internal void RenderGlyph(DisplayListBuilder builder, SvgElement element, double size)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(element);
        _builder = builder;
        SvgElement root = _document.Root;
        SvgStyle style = Cascade.GetStyle(root);
        var viewport = SvgViewport.ForRoot(root, style, size, size);
        int opened = 0;
        if (!viewport.IsRenderable || !TryPushTransform(viewport.Transform, ref opened))
        {
            return;
        }

        PushExit(opened, default, hasUse: false);
        if (ReferenceEquals(element, root))
        {
            PushChildren(root, style, viewport.UserWidth, viewport.UserHeight, viewport.Transform, depth: 2);
        }
        else
        {
            _work.Add(WorkItem.ForEnter(element, Cascade.Outer ?? style, null, viewport.UserWidth, viewport.UserHeight, viewport.Transform, 2, EnterMode.Normal));
        }

        Run();
    }

    private static bool IsInvertible(in Matrix3x2 matrix)
    {
        double determinant = ((double)matrix.M11 * matrix.M22) - ((double)matrix.M12 * matrix.M21);
        return determinant != 0.0 && double.IsFinite(determinant);
    }

    private static Path CreateRectangle(RectangleF bounds)
    {
        float right = bounds.X + bounds.Width;
        float bottom = bounds.Y + bounds.Height;
        return new PathBuilder()
            .MoveTo(new Vector2(bounds.X, bounds.Y))
            .LineTo(new Vector2(right, bounds.Y))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(bounds.X, bottom))
            .Close()
            .ToPath();
    }

    private static bool IsFinite(in Matrix3x2 matrix)
    {
        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21)
            && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
    }

    // Runs the work stack down to a floor: 0 for a whole interpretation, the height of the stack for the content of a mask that is rendered in between.
    private void Run(int floor = 0)
    {
        while (_work.Count > floor)
        {
            WorkItem item = _work[^1];
            _work.RemoveAt(_work.Count - 1);
            if (item.Kind == ItemKind.Exit)
            {
                Close(item.ScopeCount);
                if (item.HasUse)
                {
                    UseExpander.Leave(item.Use);
                }
            }
            else if (item.Kind == ItemKind.EndMark)
            {
                _builder!.EndElement();
            }
            else if (!_stopped)
            {
                if (_options.MarkElements && item.Mode == EnterMode.Normal)
                {
                    _builder!.BeginElement(GetMark(item));
                    _work.Add(WorkItem.ForEndMark());
                }

                Enter(item);
            }
        }
    }

    private string GetMark(in WorkItem item)
    {
        SvgElement element = item.Element!;
        if (element.Name != "text")
        {
            return element.Name;
        }

        SvgStyle style = item.Style ?? Cascade.ComputeStyle(element, item.ParentStyle);
        return style.GetValue(CssProperty.TextAnchor) switch
        {
            "middle" => SvgRenderOptions.MiddleText,
            "end" => SvgRenderOptions.EndText,
            _ => element.Name,
        };
    }

    private void Enter(in WorkItem item)
    {
        _checkpoint.Tick();
        SvgElement element = item.Element!;
        bool isViewportContent = item.Mode == EnterMode.ViewportContent;
        if (!isViewportContent && !IsRendered(element.Name))
        {
            return;
        }

        SvgStyle style = item.Style ?? Cascade.ComputeStyle(element, item.ParentStyle);
        if (SvgPainter.IsDisplayNone(style) || !SvgSwitch.IsConditionTrue(element, _languages))
        {
            return;
        }

        if (item.Depth > _limits.MaxDepth)
        {
            _limits.Exceeded(SvgLimits.DepthId, _limits.MaxDepth, item.Depth, s_location);
            return;
        }

        var context = SvgLengthContext.ForElement(style, item.ViewportWidth, item.ViewportHeight);
        if (isViewportContent)
        {
            EnterViewportContent(item, element, style);
            return;
        }

        switch (element.Name)
        {
            case "g" or "a":
                EnterGroup(item, element, style, context, onlyChild: null);
                break;
            case "switch":
                if (SvgSwitch.SelectChild(element, _languages) is { } selected)
                {
                    EnterGroup(item, element, style, context, selected);
                }

                break;
            case "svg":
                EnterNestedSvg(item, element, style, context);
                break;
            case "use":
                EnterUse(item, element, style, context);
                break;
            case "text":
                EnterText(item, element, style, context);
                break;
            default:
                EnterShape(item, element, style, context);
                break;
        }
    }

    // The elements that the walk renders: containers, use, text and the shapes (image comes with its task).
    private static bool IsRendered(string name)
    {
        return name is "g" or "a" or "switch" or "svg" or "use" or "text" || SvgShapes.IsShape(name);
    }

    private void EnterGroup(in WorkItem item, SvgElement element, SvgStyle style, in SvgLengthContext context, SvgElement? onlyChild)
    {
        if (onlyChild is null && !HasRenderableChild(element))
        {
            return;
        }

        if (!TryGetTransform(element, style, context, out Matrix3x2 transform))
        {
            return;
        }

        SvgCompositing compositing = SvgPainter.GetCompositing(style);
        if (compositing.IsInvisible)
        {
            return;
        }

        int opened = 0;
        Matrix3x2 userToViewport = transform * item.UserToViewport;
        if (!TryPushTransform(transform, ref opened)
            || !TryOpenClipMask(item, element, style, userToViewport, null, compositing, ref opened, out bool layered))
        {
            Close(opened);
            return;
        }

        if (!layered && compositing.NeedsGroupLayer)
        {
            PushLayer(compositing.ToLayerParams(), ref opened);
        }

        if (!TryOpenFilter(item, element, style, userToViewport, null, compositing, compositingApplied: true, ref opened, out _))
        {
            Close(opened);
            return;
        }

        PushExit(opened, default, hasUse: false);
        if (onlyChild is not null)
        {
            _work.Add(WorkItem.ForEnter(onlyChild, style, null, item.ViewportWidth, item.ViewportHeight, userToViewport, item.Depth + 1, EnterMode.Normal));
        }
        else
        {
            PushChildren(element, style, item.ViewportWidth, item.ViewportHeight, userToViewport, item.Depth + 1);
        }
    }

    private void EnterNestedSvg(in WorkItem item, SvgElement element, SvgStyle style, in SvgLengthContext context)
    {
        if (!HasRenderableChild(element) || !TryGetTransform(element, style, context, out Matrix3x2 transform))
        {
            return;
        }

        SvgCompositing compositing = SvgPainter.GetCompositing(style);
        var viewport = SvgViewport.ForNestedSvg(element, style, context);
        if (compositing.IsInvisible || !viewport.IsRenderable)
        {
            return;
        }

        int opened = 0;
        if (!TryPushTransform(transform, ref opened)
            || !TryOpenClipMask(item, element, style, transform * item.UserToViewport, null, compositing, ref opened, out bool layered))
        {
            Close(opened);
            return;
        }

        if (!layered && compositing.NeedsGroupLayer)
        {
            PushLayer(compositing.ToLayerParams(), ref opened);
        }

        if (!TryOpenFilter(item, element, style, transform * item.UserToViewport, null, compositing, compositingApplied: true, ref opened, out _))
        {
            Close(opened);
            return;
        }

        if (viewport.Clips)
        {
            PushClip(viewport.Bounds, style, ref opened);
        }

        if (!TryPushTransform(viewport.Transform, ref opened))
        {
            Close(opened);
            return;
        }

        PushExit(opened, default, hasUse: false);
        PushChildren(element, style, viewport.UserWidth, viewport.UserHeight, viewport.Transform, item.Depth + 1);
    }

    // The symbol or svg that a use instantiated: the instance placed and clipped the viewport, so the element is a group of its content.
    private void EnterViewportContent(in WorkItem item, SvgElement element, SvgStyle style)
    {
        SvgCompositing compositing = SvgPainter.GetCompositing(style);
        if (compositing.IsInvisible || !HasRenderableChild(element))
        {
            return;
        }

        int opened = 0;
        if (!TryOpenClipMask(item, element, style, item.UserToViewport, null, compositing, ref opened, out bool layered))
        {
            Close(opened);
            return;
        }

        if (!layered && compositing.NeedsGroupLayer)
        {
            PushLayer(compositing.ToLayerParams(), ref opened);
        }

        if (!TryOpenFilter(item, element, style, item.UserToViewport, null, compositing, compositingApplied: true, ref opened, out _))
        {
            Close(opened);
            return;
        }

        PushExit(opened, default, hasUse: false);
        PushChildren(element, style, item.ViewportWidth, item.ViewportHeight, item.UserToViewport, item.Depth + 1);
    }

    private void EnterUse(in WorkItem item, SvgElement element, SvgStyle style, in SvgLengthContext context)
    {
        if (!TryGetTransform(element, style, context, out Matrix3x2 transform))
        {
            return;
        }

        SvgCompositing compositing = SvgPainter.GetCompositing(style);
        if (compositing.IsInvisible)
        {
            return;
        }

        SvgUseInstance instance = UseExpander.Enter(element, style, context);
        if (!instance.IsInstantiated)
        {
            // MaxSvgUseExpansions stops the interpretation with what it produced (spec 14 section 6.9.11).
            _stopped |= UseExpander.IsExhausted;
            return;
        }

        int opened = 0;
        bool placed = TryPushTransform(transform, ref opened);
        bool layered = false;
        if (placed && !TryOpenClipMask(item, element, style, transform * item.UserToViewport, null, compositing, ref opened, out layered))
        {
            Close(opened);
            UseExpander.Leave(instance);
            return;
        }

        if (placed && !layered && compositing.NeedsGroupLayer)
        {
            PushLayer(compositing.ToLayerParams(), ref opened);
        }

        if (placed && !TryOpenFilter(item, element, style, transform * item.UserToViewport, null, compositing, compositingApplied: true, ref opened, out _))
        {
            Close(opened);
            UseExpander.Leave(instance);
            return;
        }

        if (placed && instance.Clips)
        {
            // The clip rectangle is placed by the translation of the use element (SvgUseInstance.ClipTransform).
            RectangleF bounds = instance.ClipBounds;
            Matrix3x2 clipTransform = instance.ClipTransform;
            PushClip(new RectangleF(bounds.X + clipTransform.M31, bounds.Y + clipTransform.M32, bounds.Width, bounds.Height), style, ref opened);
        }

        Matrix3x2 content = instance.ContentTransform;
        if (!placed || !TryPushTransform(content, ref opened))
        {
            Close(opened);
            UseExpander.Leave(instance);
            return;
        }

        PushExit(opened, instance, hasUse: true);
        Matrix3x2 userToViewport = instance.HasViewport ? content : content * transform * item.UserToViewport;
        _work.Add(WorkItem.ForEnter(
            instance.Target!,
            null,
            instance.TargetStyle,
            instance.ContentViewportWidth,
            instance.ContentViewportHeight,
            userToViewport,
            item.Depth + 1,
            instance.HasViewport ? EnterMode.ViewportContent : EnterMode.Normal));
    }

    private void EnterText(in WorkItem item, SvgElement element, SvgStyle style, in SvgLengthContext context)
    {
        if (_options.Text is not { } source || !TryGetTransform(element, style, context, out Matrix3x2 transform))
        {
            return;
        }

        SvgCompositing compositing = SvgPainter.GetCompositing(style);
        if (compositing.IsInvisible)
        {
            return;
        }

        source.Attach(this);
        if (!source.TryLayout(element, style, context, out SvgTextLayoutResult? layout))
        {
            return;
        }

        int opened = 0;
        Matrix3x2 userToViewport = transform * item.UserToViewport;
        if (TryPushTransform(transform, ref opened)
            && TryOpenClipMask(item, element, style, userToViewport, null, compositing, ref opened, out bool layered))
        {
            _painter.PaintText(_builder!, element, style, layout, context, userToViewport, compositingApplied: layered);
        }

        Close(opened);
    }

    private void EnterShape(in WorkItem item, SvgElement element, SvgStyle style, in SvgLengthContext context)
    {
        if (!SvgPainter.IsVisible(style) || !TryGetTransform(element, style, context, out Matrix3x2 transform))
        {
            return;
        }

        if (SvgShapes.CreatePath(element, context, _reporter) is not { } geometry)
        {
            return;
        }

        int opened = 0;
        Matrix3x2 userToViewport = transform * item.UserToViewport;
        SvgCompositing compositing = SvgPainter.GetCompositing(style);
        if (TryPushTransform(transform, ref opened)
            && TryOpenClipMask(item, element, style, userToViewport, geometry, compositing, ref opened, out bool layered)
            && TryOpenFilter(item, element, style, userToViewport, geometry, compositing, layered, ref opened, out bool filtered))
        {
            _painter.PaintShape(_builder!, element, style, geometry, context, userToViewport, compositingApplied: layered || filtered);
        }

        Close(opened);
    }

    // Opens the clip scopes and the masked layer of an element, whose transform is pushed; false when the element is not rendered.
    // layered tells that a layer took the opacity and blend mode of the element, so that the caller does not open its own.
    private bool TryOpenClipMask(in WorkItem item, SvgElement element, SvgStyle style, Matrix3x2 userToViewport, Path? geometry, SvgCompositing compositing, ref int opened, out bool layered)
    {
        layered = false;
        if (!SvgClipMask.HasClipOrMask(style))
        {
            return true;
        }

        if (compositing.IsInvisible)
        {
            return false;
        }

        // A list of its own: the content of a mask is rendered in the middle of the call and opens scopes of its own.
        var opening = new SvgScopeList();
        bool rendered = ClipMask.TryOpen(
            _builder!,
            element,
            style,
            item.ViewportWidth,
            item.ViewportHeight,
            userToViewport,
            item.Depth,
            geometry,
            compositing,
            opening,
            out layered);
        for (int i = 0; i < opening.Count; i++)
        {
            _scopes.Add(opening[i] == SvgScopeKind.Layer ? ScopeKind.Layer : ScopeKind.Clip);
            opened++;
        }

        return rendered;
    }

    // Opens the filter scope of an element whose transform, clip, mask and opacity scopes are open (T14.19.03): the content of the element goes to
    // the builder of a filter session until the scope is closed, and closing it draws the filtered result. compositingApplied tells that a layer
    // already applies the opacity and blend mode of the element; filtered tells that a session was opened, which then applies them to its result
    // through the layer that this method opens for a shape. A filter that maps to a display-list effect (T14.19.04) opens a clip to its region
    // and a layer with the effect instead of a session; filtered is then true as well. False when the element is not rendered.
    private bool TryOpenFilter(in WorkItem item, SvgElement element, SvgStyle style, Matrix3x2 userToViewport, Path? geometry, SvgCompositing compositing, bool compositingApplied, ref int opened, out bool filtered)
    {
        filtered = false;
        if (!SvgFilters.HasFilter(style))
        {
            return true;
        }

        if (compositing.IsInvisible)
        {
            return false;
        }

        SvgFilterStatus status = Filters.TryOpen(
            _builder!,
            element,
            style,
            item.ViewportWidth,
            item.ViewportHeight,
            userToViewport,
            geometry,
            item.Depth,
            out SvgFilterSession? session,
            out SvgFilterEffect mapped);
        if (status == SvgFilterStatus.NotRendered)
        {
            return false;
        }

        if (status == SvgFilterStatus.Mapped)
        {
            // T14.19.04: the content is drawn in a layer whose effect reproduces the filter, clipped to the filter region; opacity and
            // blend mode act on the result through the layer below them, as for a rasterized filter.
            if (!compositingApplied && compositing.NeedsGroupLayer)
            {
                PushLayer(compositing.ToLayerParams(), ref opened);
            }

            PushClip(mapped.Region, style, ref opened);
            if (mapped.Effect is { } effect)
            {
                PushLayer(new LayerParams(1f, effects: EffectStack.Create(effect)), ref opened);
            }

            filtered = true;
            return true;
        }

        if (session is null)
        {
            return true;
        }

        if (!compositingApplied && compositing.NeedsGroupLayer)
        {
            PushLayer(compositing.ToLayerParams(), ref opened);
        }

        _filterSessions.Add(session);
        _builder = session.Content;
        _scopes.Add(ScopeKind.Filter);
        opened++;
        filtered = true;
        return true;
    }

    // The transform of an element; false when it is singular, so that nothing of the element can be seen.
    private bool TryGetTransform(SvgElement element, SvgStyle style, in SvgLengthContext context, out Matrix3x2 transform)
    {
        if (!SvgTransformList.TryGetElementTransform(element, style, context, out transform))
        {
            ReportIgnored("transform");
            transform = Matrix3x2.Identity;
        }

        return IsInvertible(transform);
    }

    // A container without a child that the walk renders emits nothing, not even its transform or layer.
    private static bool HasRenderableChild(SvgElement element)
    {
        foreach (SvgNode node in element.Nodes)
        {
            if (node is SvgElement child && IsRendered(child.Name))
            {
                return true;
            }
        }

        return false;
    }

    // Children are pushed in reverse, so that they are entered in document order.
    private void PushChildren(SvgElement element, SvgStyle style, double viewportWidth, double viewportHeight, Matrix3x2 userToViewport, int depth)
    {
        IReadOnlyList<SvgNode> nodes = element.Nodes;
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            if (nodes[i] is SvgElement child)
            {
                _work.Add(WorkItem.ForEnter(child, style, null, viewportWidth, viewportHeight, userToViewport, depth, EnterMode.Normal));
            }
        }
    }

    private void PushExit(int scopeCount, in SvgUseInstance use, bool hasUse)
    {
        if (scopeCount > 0 || hasUse)
        {
            _work.Add(WorkItem.ForExit(scopeCount, use, hasUse));
        }
    }

    private bool TryPushTransform(Matrix3x2 transform, ref int opened)
    {
        if (transform.IsIdentity)
        {
            return true;
        }

        DisplayListBuilder builder = _builder!;
        if (!IsFinite(transform) || !IsFinite(Matrix3x2.Multiply(transform, builder.CurrentTransform)))
        {
            return false;
        }

        builder.PushTransform(transform);
        _scopes.Add(ScopeKind.Transform);
        opened++;
        return true;
    }

    private void PushLayer(LayerParams parameters, ref int opened)
    {
        _builder!.PushLayer(parameters);
        _scopes.Add(ScopeKind.Layer);
        opened++;
    }

    private void PushClip(RectangleF bounds, SvgStyle style, ref int opened)
    {
        DisplayListBuilder builder = _builder!;
        builder.PushClip(builder.AddPath(CreateRectangle(bounds)), FillRule.NonZero, SvgRenderingHints.IsAntialiased(style));
        _scopes.Add(ScopeKind.Clip);
        opened++;
    }

    private void Close(int count)
    {
        for (int i = 0; i < count; i++)
        {
            ScopeKind kind = _scopes[^1];
            _scopes.RemoveAt(_scopes.Count - 1);

            // A filter scope switches the builder, so it is read again for every scope.
            switch (kind)
            {
                case ScopeKind.Transform:
                    _builder!.PopTransform();
                    break;
                case ScopeKind.Layer:
                    _builder!.PopLayer();
                    break;
                case ScopeKind.Filter:
                    SvgFilterSession session = _filterSessions[^1];
                    _filterSessions.RemoveAt(_filterSessions.Count - 1);
                    _builder = session.Parent;
                    session.Complete();
                    break;
                default:
                    _builder!.PopClip();
                    break;
            }
        }
    }

    private void ReportIgnored(string key)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            _reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: key);
        }
    }

    /// <summary>
    /// An entry of the work stack: entering an element with what it inherits (the style it inherits from, or its own style for a <c>use</c>
    /// target, the viewport size, the transform to the nearest viewport space, its depth), or leaving the scopes an element opened.
    /// </summary>
    private readonly record struct WorkItem(
        ItemKind Kind,
        SvgElement? Element,
        SvgStyle? ParentStyle,
        SvgStyle? Style,
        double ViewportWidth,
        double ViewportHeight,
        Matrix3x2 UserToViewport,
        int Depth,
        EnterMode Mode,
        int ScopeCount,
        SvgUseInstance Use,
        bool HasUse)
    {
        internal static WorkItem ForEnter(SvgElement element, SvgStyle? parentStyle, SvgStyle? style, double viewportWidth, double viewportHeight, Matrix3x2 userToViewport, int depth, EnterMode mode)
        {
            return new WorkItem(ItemKind.Enter, element, parentStyle, style, viewportWidth, viewportHeight, userToViewport, depth, mode, 0, default, false);
        }

        internal static WorkItem ForEndMark()
        {
            return new WorkItem(ItemKind.EndMark, null, null, null, 0.0, 0.0, Matrix3x2.Identity, 0, EnterMode.Normal, 0, default, false);
        }

        internal static WorkItem ForExit(int scopeCount, in SvgUseInstance use, bool hasUse)
        {
            return new WorkItem(ItemKind.Exit, null, null, null, 0.0, 0.0, Matrix3x2.Identity, 0, EnterMode.Normal, scopeCount, use, hasUse);
        }
    }
}
