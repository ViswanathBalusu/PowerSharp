// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Accessibility;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Effects;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg;

/// <summary>
/// Translates one display list into the body of one SVG page (spec 29 FR-SVG-015 to FR-SVG-017, FR-SVG-085, SR-SVG-006): it walks the commands
/// in order, turns element markers into shape groups, artifacts into <c>aria-hidden</c> groups and the page background into a
/// <c>&lt;rect&gt;</c>, and records the markup in an <see cref="SvgPageBuffer"/> that the page exporter replays after the root, the title and the
/// definitions (FR-SVG-013).
/// </summary>
/// <remarks>
/// <para>
/// <b>Shape groups (FR-SVG-015).</b> A <c>BeginElement</c> marker whose ref is a scope and one shape step (<c>slide:257/shape:4</c>, also
/// <c>layout:</c>, <c>master:</c>, <c>notes:</c>, <c>notesMaster</c> and <c>handoutMaster</c>) opens <c>&lt;g id="{prefix}s257-4" data-ref="slide:257/shape:4"&gt;</c> and its
/// <c>EndElement</c> closes it, so the nesting of groups on the slide is the nesting of the markers. The letter after the prefix is <c>s</c> for a slide, <c>l</c> for a layout,
/// <c>m</c> for a master and <c>n</c> for a notes page; the two masters without an ID are <c>nm</c> and <c>hm</c>, written <c>{prefix}nm-4</c>. Markers of anything else (a paragraph, a run, a table
/// cell, a chart part, a ref that does not parse) write no group; the runs name the spans of <c>OnTextSpan</c>. Their scopes are
/// still checked for balance.
/// </para>
/// <para>
/// <b>IDs (FR-SVG-016).</b> An ID is unique in the page. A shape ID that is taken, because the same shape is drawn in pieces or a callback chose it, gets <c>-2</c>, <c>-3</c>, …
/// and, when it was a callback that chose the ID, <c>PS2902</c> (warning, with the ref of the shape). The IDs of the definitions (<c>{prefix}lg1</c>, …,
/// <c>{prefix}gl12</c>) and of the title (<c>{prefix}title</c>) are taken from the start, whether or not the page has used them yet, because a
/// definition is numbered when it is first used, which may be after the callback ran.
/// </para>
/// <para>
/// <b>Callbacks (FR-SVG-086).</b> The <c>onShape</c> action runs once per shape group, in document order, before the group is written, and sees an
/// <see cref="SvgShapeGroup"/>. An exception of the action leaves the emitter unchanged; the action of an export is
/// <see cref="SvgCallbackInvoker.InvokeShape"/>, which wraps the public <see cref="SvgShapeContext"/> around the group and turns an exception of the
/// callback into <see cref="SvgExportException"/> with <c>PS2909</c> (T29.11.01). The event handlers that the action set through
/// <see cref="SvgShapeContext.SetEventHandler"/> are written after the other attributes when the export allows them, and dropped, once and counted, when it does not
/// (<see cref="SvgEventAttributes"/>, FR-SVG-088, T29.11.02).
/// </para>
/// <para>
/// <b>Background and artifacts (FR-SVG-017).</b> A page background that is not fully transparent is a <c>&lt;rect&gt;</c> of the size of the page, which is the
/// <c>viewBox</c>, filled <c>#rrggbb</c> with <c>fill-opacity</c> below 1. With <c>accessibility</c> on, the background rectangle and the content between <c>BeginArtifact</c> and
/// <c>EndArtifact</c> are wrapped in <c>&lt;g aria-hidden="true"&gt;</c>; with it off, artifacts add no group.
/// </para>
/// <para>
/// <b>Transforms and clips (FR-SVG-022, FR-SVG-023, SR-SVG-001, SR-SVG-002).</b> <c>PushTransform</c> and <c>PushClip</c>/<c>PushClipGlyphs</c> open scopes, which <see cref="SvgGroupWriter"/> writes as
/// <c>&lt;g transform="matrix(…)"&gt;</c> groups (folded when nothing separates the transforms, and only when something is written inside) and <c>&lt;g clip-path="url(#cpN)"&gt;</c> groups with interned
/// <c>clipPath</c> definitions. A glyph clip is the clip of the outline of the glyph run (<see cref="GlyphRunGeometry.GetOutline(GlyphRun)"/>), nonzero. Everything that writes content calls
/// <see cref="SvgGroupWriter.Flush"/> first, so the pending transforms are written outside it.
/// </para>
/// <para>
/// <b>Fills and strokes (FR-SVG-020 to FR-SVG-026, SR-SVG-004, SR-SVG-010).</b> A solid fill is a <c>&lt;rect&gt;</c> or <c>&lt;path&gt;</c> (<see cref="SvgPathData"/>) with <c>fill</c>, <c>fill-opacity</c> and
/// <c>fill-rule</c>; a solid stroke is one with <c>fill="none"</c> and the stroke attributes of <see cref="SvgStrokeWriter"/>, or, for a dashed stroke whose caps SVG would draw differently, the filled
/// outline of the stroke. A fill or stroke that the alpha makes invisible, and one of an empty path, write nothing. Hairlines are <c>vector-effect</c> hairlines, or a fixed width
/// (<c>hairlineWidth</c>, the <c>Simple</c> preset).
/// </para>
/// <para>
/// <b>Gradients (FR-SVG-027, FR-SVG-028, SR-SVG-011).</b> A linear or radial gradient fill or stroke is <c>fill="url(#lg1)"</c> or <c>stroke="url(#rg1)"</c>, with the gradient defined once in the
/// definitions (<see cref="SvgGradientWriter"/>, in the space of the command, which is where the groups put the element). A gradient that is one color everywhere is written as that solid color, one that draws
/// nothing writes nothing, and one that the profile cannot draw (a focal radius under <see cref="SvgProfile.Svg11"/>, a focal point outside the end circle) is a
/// raster island of the fill.
/// </para>
/// <para>
/// <b>Rectangle and shape gradients (FR-SVG-029, FR-SVG-030).</b> A rectangle gradient is written as the clipped linear gradients and the focus fill of the exact decomposition that PDF and XPS share
/// (<see cref="SvgRectGradientWriter"/>): <c>&lt;g clip-path&gt;</c> of the filled path, or of the outline of a stroke (a hairline has none and needs an island), around a group of the paint transform. A
/// gradient that is one color or nothing is written as that solid color or not at all. With <c>splitRectGradients</c> off the fill is a raster island, and so is a shape gradient, which is
/// fill-only.
/// </para>
/// <para>
/// <b>Patterns and tiled images (FR-SVG-031, SR-SVG-012).</b> A <see cref="PatternPaint"/> is <c>fill="url(#ptN)"</c> with a user-space <c>&lt;pattern&gt;</c> (<see cref="SvgPatternWriter"/>) whose content is the tile:
/// a sub-list, drawn by an emitter of its own with the definitions of the document, or an image, which the image writer draws. An <see cref="ImagePaint"/> that tiles is a pattern of one image or of two or four mirrored copies (the flip modes); one that does not (<see cref="ImageTileMode.None"/>)
/// is the image itself inside the clip of the painted area. Equal patterns are written once.
/// </para>
/// <para>
/// <b>Sub-lists (FR-SVG-033).</b> A <c>DrawList</c> command is a transform scope. With <see cref="SvgSharedContent"/> a sub-list that the document draws more than once is written once as
/// <c>&lt;g id="{prefix}syN"&gt;</c> in the definitions and drawn with <c>&lt;use href="#{prefix}syN"&gt;</c> (<c>xlink:href</c> under <see cref="SvgProfile.Svg11"/>) inside the group of the matrix; any other sub-list is
/// inlined: its commands are emitted where it is drawn, in the group of the matrix. A sub-list with element markers, tags or links is never shared (see <see cref="SvgSharedContent"/>). Sub-lists nest
/// at most <see cref="MaxSubListDepth"/> deep.
/// </para>
/// <para>
/// <b>Layers (FR-SVG-040, FR-SVG-041, SR-SVG-003, SR-SVG-013).</b> <c>PushLayer</c> writes the clip of the layer as a <c>&lt;g clip-path&gt;</c> around the group and then, for a layer that is not plain, one
/// <c>&lt;g opacity="…"&gt;</c> that <c>PopLayer</c> ends (<see cref="SvgLayerWriter"/>); under <see cref="SvgProfile.Svg2"/> the group also carries <c>style="mix-blend-mode:…; isolation:isolate"</c>. A plain layer,
/// one that paints nothing and one whose opacity is written as 1 with the Normal blend mode writes no group, and one whose opacity is written as 0 draws nothing, nor does its content. Effects
/// are a filter on the group (<see cref="SvgFilterBuilder"/>) or a raster island, as <see cref="SvgEffectRouter"/> decides.
/// </para>
/// <para>
/// <b>Soft masks (FR-SVG-042, FR-SVG-043, SR-SVG-003).</b> A layer with a soft mask that paints is a group with <c>mask="url(#mkN)"</c> (<see cref="SvgMaskWriter"/>): the mask sub-list is drawn by an emitter of its own into a
/// <c>&lt;mask maskUnits="userSpaceOnUse"&gt;</c> in the space of the layer, whose region is the page (or the tile of a pattern) seen from that space. A mask that is 0 everywhere hides the layer, which is then not
/// written, and one that is 1 everywhere is no mask. Equal masks in equal regions are one definition. A sub-list with a soft mask is never shared (<see cref="SvgSharedContent"/>), because its region depends on where it is drawn.
/// </para>
/// <para>
/// <b>Accessibility (FR-SVG-083 to FR-SVG-085, SR-SVG-006, TR-SVG-006).</b> With <c>accessibility</c> on, a <c>BeginTag</c> whose tag has alternate text (<see cref="SvgAccessibilityWriter.ForTag"/>) opens
/// <c>&lt;g role aria-label&gt;</c> (or <c>&lt;g aria-hidden="true"&gt;</c> for a decorative figure) and its <c>EndTag</c> closes it; a tag without alternate text writes no group, and with
/// <c>accessibility</c> off no tag writes one. When the emitter is given a <see cref="SvgModelLookup"/>, shape groups get the role, label or <c>aria-hidden</c> of
/// <see cref="SvgAccessibilityWriter.CreateShapeAction"/> before the callback runs. The root attributes and the <c>&lt;title&gt;</c> belong to the start of the document, which the page exporter writes
/// before the body: <see cref="WriteRootAccessibility"/> and <see cref="WriteTitle"/> are what it calls, and write nothing with <c>accessibility</c> off. Elements stay in display-list order (FR-SVG-085).
/// </para>
/// <para>
/// <b>Images (FR-SVG-050 to FR-SVG-057).</b> A raster image is an <c>&lt;image&gt;</c> (<see cref="SvgImageWriter"/>). A vector image is its sub-list inside the clip of its destination.
/// </para>
/// <para>
/// <b>Raster islands (FR-SVG-047).</b> What SVG cannot express is a picture (<see cref="SvgRasterIslandWriter"/>): a layer of the page with its content; a fill, a stroke or an image, recorded in a list of its
/// own, so that only it is rendered; and a sub-list as a whole when one of its layers needs an island, because the commands of a sub-list have no bounds and are not rendered in part.
/// </para>
/// <para>
/// <b>What is not written yet.</b> A link draws nothing here; the document writer lays the <c>&lt;a&gt;</c> elements of the page over its drawing (<c>SvgLinkWriter</c>).
/// Content whose writer is not among the <c>services</c> throws <see cref="NotSupportedException"/>, so that the output is never silently different from the display list (as the PDF emitter does).
/// A blend mode under Svg11 that no layer isolates is a picture with its backdrop. A composite operator that no layer isolates can change the page wherever nothing was drawn yet, so one picture
/// takes the place of the background and of everything up to the end of that layer (<see cref="SvgPageReplacement"/>, FR-DLS-079).
/// </para>
/// <para>An instance writes one page and is not thread-safe.</para>
/// </remarks>
internal sealed class SvgPageEmitter
{
    /// <summary>The deepest nesting of scopes that the emitter accepts; a display list that nests deeper is refused before the stack grows without bound.</summary>
    public const int MaxScopeDepth = 4096;

    /// <summary>The deepest nesting of sub-lists (<c>DrawList</c> commands inside <c>DrawList</c> commands) that the emitter accepts.</summary>
    public const int MaxSubListDepth = 64;

    private static readonly string[] s_definitionCodes = BuildDefinitionCodes();

    private readonly SvgPageBuffer _body;
    private readonly SvgDefinitions _definitions;
    private readonly SvgGroupWriter _groups;
    private readonly bool _accessibility;
    private readonly float? _hairlineWidth;
    private readonly Action<SvgShapeGroup>? _onShape;
    private readonly SvgEventAttributes _events;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly SvgProfile _profile;
    private readonly SvgSharedContent? _shared;
    private readonly SvgLayerWriter _layers;
    private readonly bool _splitRectGradients;
    private readonly SvgImagePlacementWriter? _imageWriter;
    private readonly SvgImagePlacementWriter? _givenImageWriter;
    private readonly Matrix3x2 _outer;
    private readonly bool _vectorMasks;
    private readonly SvgPageServices _services;
    private readonly List<ElementRef> _runs = [];
    private readonly Dictionary<PatternPaint, string?> _tilePatterns = [];
    private readonly Dictionary<MaskKey, SvgMaskResult> _masks = [];
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private readonly List<OpenScope> _scopes = [];
    private SvgRegion? _visible;
    private DisplayList? _page;
    private int _shapeGroups;

    // What of the page a picture replaces.
    private SvgPageReplacement? _replacement;

    // FR-WEB-161: the groups of the layer plan that are open, with the number of elements of each, and the next one of the plan.
    private readonly Stack<(int Close, int Elements)> _openSegments = new();
    private int _nextSegment;

    // The number of lines that are being written in reading order, and the runs of one that is drawn as outlines first.
    private int _linesDepth;
    private List<(GlyphRun Run, Matrix3x2 Transform)>? _lineTexts;

    /// <summary>Creates an emitter.</summary>
    /// <param name="body">The buffer that receives the markup of the page body; nothing may have been written to it.</param>
    /// <param name="definitions">The definitions of the document, whose ID prefix the shape IDs share (FR-SVG-014, FR-SVG-015).</param>
    /// <param name="accessibility">The <c>Accessibility</c> option: <see langword="true"/> to mark artifacts <c>aria-hidden</c> (FR-SVG-017) and to write the labelled groups of structure tags (SR-SVG-006, FR-SVG-084).</param>
    /// <param name="onShape">The callback of FR-SVG-086, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The reporter of <c>PS2902</c>, or <see langword="null"/> to report nothing.</param>
    /// <param name="hairlineWidth">
    /// <see langword="null"/> to write hairlines as <c>stroke-width="1"</c> with <c>vector-effect="non-scaling-stroke"</c> (FR-SVG-026); a width in points
    /// (<see cref="SvgStrokeWriter.SimpleHairlineWidth"/> in the <c>Simple</c> preset, spec 29 section 6.1) to write them as that fixed width.
    /// </param>
    /// <param name="events">
    /// The event attributes of the export (FR-SVG-088), shared by the pages of a deck so that <c>PS2910</c> is reported once; <see langword="null"/> for an export
    /// without <c>AllowEventAttributes</c>, which drops the handlers that callbacks set.
    /// </param>
    /// <param name="profile">The profile of the document: <see cref="SvgProfile.Svg11"/> (the default of the spec) or <see cref="SvgProfile.Svg2"/>. It decides the <c>fr</c> of radial gradients and the <c>href</c> of <c>&lt;use&gt;</c>.</param>
    /// <param name="sharedContent">The sub-lists that the document draws more than once (FR-SVG-033), counted before the first page is emitted; <see langword="null"/> inlines every sub-list.</param>
    /// <param name="modelLookup">
    /// Finds the model node of a ref. With <paramref name="accessibility"/> on, shape groups then get their role, label or <c>aria-hidden</c> from <see cref="SvgAccessibilityWriter.CreateShapeAction"/> before
    /// <paramref name="onShape"/> runs (FR-SVG-084); <see langword="null"/> leaves the groups as the callback makes them.
    /// </param>
    /// <param name="hostsText">The probe of <see cref="SvgAccessibilityWriter.ForShape"/> for text shapes, or <see langword="null"/>; used with <paramref name="modelLookup"/>.</param>
    /// <param name="splitRectGradients">The <c>SplitRectGradients</c> option (FR-SVG-029): <see langword="true"/> to write rectangle gradients as the exact wedges of <see cref="PowerSharp.Rendering.Export.RectGradientDecomposition"/>, <see langword="false"/> for a raster island.</param>
    /// <param name="imageWriter">Writes the image of an image tile (FR-SVG-031) in place of the image writer of <paramref name="services"/>; without either an image paint throws <see cref="NotSupportedException"/>.</param>
    /// <param name="visibleRegion">
    /// The part of the space of the sub-list that is seen, for an emitter that writes a sub-list (<see cref="EmitSubList"/>): the tile of a pattern, or the region of a soft mask. The region of a soft mask is this region seen from the layer (FR-SVG-042);
    /// <see cref="EmitPage"/> sets it to the page. <see langword="null"/> when the placement of the content is not known, which makes a soft mask throw <see cref="NotSupportedException"/>.
    /// </param>
    /// <param name="vectorMasks"><see langword="false"/> (the <c>Simple</c> preset) when soft masks need raster islands.</param>
    /// <param name="services">The writers of text and pictures that the emitters of a document share; <see langword="null"/> makes such content throw <see cref="NotSupportedException"/>.</param>
    /// <param name="outerTransform">The matrix from the space of the sub-list to the page, for an emitter that writes a sub-list; it scales the resolution of islands and the lengths of effects.</param>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> or <paramref name="definitions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="body"/> is sealed or already holds markup.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="hairlineWidth"/> is not positive and finite, or <paramref name="profile"/> is not defined.</exception>
    public SvgPageEmitter(
        SvgPageBuffer body,
        SvgDefinitions definitions,
        bool accessibility = true,
        Action<SvgShapeGroup>? onShape = null,
        DiagnosticsReporter? diagnostics = null,
        float? hairlineWidth = null,
        SvgEventAttributes? events = null,
        SvgProfile profile = SvgProfile.Svg11,
        SvgSharedContent? sharedContent = null,
        SvgModelLookup? modelLookup = null,
        Func<Shape, bool>? hostsText = null,
        bool splitRectGradients = true,
        SvgImagePlacementWriter? imageWriter = null,
        SvgRegion? visibleRegion = null,
        bool vectorMasks = true,
        SvgPageServices? services = null,
        Matrix3x2? outerTransform = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(definitions);
        if (body.IsSealed || body.OperationCount != 0)
        {
            throw new ArgumentException("The body buffer is empty and open.", nameof(body));
        }

        if (hairlineWidth is { } width && !(float.IsFinite(width) && width > 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(hairlineWidth), hairlineWidth, "A fixed hairline width is positive and finite.");
        }

        if (profile is not (SvgProfile.Svg11 or SvgProfile.Svg2))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "The profile is Svg11 or Svg2.");
        }

        _body = body;
        _definitions = definitions;
        _groups = new SvgGroupWriter(body, definitions);
        _accessibility = accessibility;
        _hairlineWidth = hairlineWidth;
        _onShape = modelLookup is null ? onShape : SvgAccessibilityWriter.CreateShapeAction(modelLookup, accessibility, onShape, hostsText);
        _events = events ?? new SvgEventAttributes(allowed: false, diagnostics);
        _diagnostics = diagnostics;
        _profile = profile;
        _shared = sharedContent;
        _layers = new SvgLayerWriter(profile);
        _splitRectGradients = splitRectGradients;
        _givenImageWriter = imageWriter;
        _visible = visibleRegion;
        _vectorMasks = vectorMasks;
        _services = services ?? new SvgPageServices();
        _imageWriter = imageWriter ?? (_services.Images is null ? null : WriteTileImage);
        _outer = outerTransform ?? Matrix3x2.Identity;
    }

    private enum ScopeKind : byte
    {
        Tag,
        Artifact,
        Element,
        Transform,
        Clip,
        Layer,
    }

    /// <summary>Gets the definitions of the document.</summary>
    public SvgDefinitions Definitions => _definitions;

    /// <summary>Gets the event attributes of the export: whether handlers are written, and how many were written and dropped.</summary>
    public SvgEventAttributes Events => _events;

    /// <summary>Gets the number of shape groups written so far.</summary>
    public int ShapeGroupCount => _shapeGroups;

    /// <summary>Writes the page: the background, then every command in order.</summary>
    /// <param name="page">The page.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The page size is not positive, or the scopes of the commands are not balanced.</exception>
    /// <exception cref="NotSupportedException">The page uses a construct that cannot be written (see the remarks of the class).</exception>
    /// <exception cref="InvalidOperationException">The emitter has written a page already.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void EmitPage(DisplayList page, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_page is not null)
        {
            throw new InvalidOperationException("A page emitter writes one page.");
        }

        if (!(page.PageSize.Width > 0f && page.PageSize.Height > 0f))
        {
            throw new ArgumentException("An SVG page needs a positive width and height.", nameof(page));
        }

        _page = page;
        _visible = new SvgRegion(0d, 0d, page.PageSize.Width, page.PageSize.Height);
        _replacement = SvgPageReplacement.Find(_layers, page, ct);
        if (_replacement is { } replaced)
        {
            // FR-DLS-079: the background is part of what the operator acts on.
            SvgRasterIslandWriter islands = RequireIslands(
                page.Commands[replaced.First] is { Opcode: Opcode.PushLayer } push
                    ? "A layer with the composite operator " + push.AsPushLayer(page.Payloads).Parameters.Composite + " that no layer isolates"
                    : "Content with a composite operator that no layer isolates");
            var sheet = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
            islands.WriteReplacement(_body, IslandRequest.ForCommandRange(page, replaced.First, replaced.Last - replaced.First + 1, sheet, islands.Dpi, IslandBackground.Backdrop), _accessibility, ct);
        }
        else if (page.Background is { } background && SvgPaintWriter.IsVisible(background))
        {
            WriteBackground(page, background);
        }

        EmitCommands(page.Commands, page.Payloads, 0, ct);
    }

    /// <summary>Adds the accessibility attributes of the root to its open start tag when <c>Accessibility</c> is on (FR-SVG-083); the page exporter calls it after <see cref="SvgRootWriter.Start"/>.</summary>
    /// <param name="writer">The writer, with the start tag of the root element open.</param>
    /// <param name="idPrefix">The ID prefix of the export; <see cref="WriteTitle"/> must use the same.</param>
    /// <param name="accessibility">The <c>Accessibility</c> option; with <see langword="false"/> nothing is written.</param>
    /// <param name="roleDescription">The <c>aria-roledescription</c>, or <see langword="null"/> for a slide.</param>
    /// <returns>The writer.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root, and only it, is not open.</exception>
    public static SvgXmlWriter WriteRootAccessibility(SvgXmlWriter writer, string idPrefix, bool accessibility, string? roleDescription = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(idPrefix);
        return accessibility ? SvgAccessibilityWriter.WriteRootAttributes(writer, idPrefix, roleDescription) : writer;
    }

    /// <summary>
    /// Writes <c>&lt;title id="{prefix}title"&gt;</c> as the first child of the root when <c>Accessibility</c> is on (FR-SVG-083); the page exporter calls it before the definitions and the body.
    /// With <c>Accessibility</c> off no title is written, because the title of a root shows as a tooltip.
    /// </summary>
    /// <param name="writer">The writer, with the root element open and nothing written inside it yet.</param>
    /// <param name="idPrefix">The ID prefix of the export.</param>
    /// <param name="accessibility">The <c>Accessibility</c> option.</param>
    /// <param name="slideTitle">The title of the slide, or <see langword="null"/> when it has none.</param>
    /// <param name="slideNumber">The number of the slide, one or more, for the fallback title.</param>
    /// <param name="fallbackFormat">The fallback title with <c>{0}</c> for the slide number, or <see langword="null"/> for <see cref="SvgAccessibilityWriter.DefaultFallbackTitle"/>.</param>
    /// <returns>The writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="idPrefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root, and only it, is not open.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slideNumber"/> is less than one.</exception>
    public static SvgXmlWriter WriteTitle(SvgXmlWriter writer, string idPrefix, bool accessibility, string? slideTitle, int slideNumber, string? fallbackFormat = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(idPrefix);
        return accessibility
            ? SvgAccessibilityWriter.WriteTitle(writer, idPrefix, SvgAccessibilityWriter.ResolveTitle(slideTitle, slideNumber, fallbackFormat))
            : writer;
    }

    /// <summary>
    /// Writes the commands of one sub-list as the content of a definition (FR-SVG-033): no background, and the caller has opened the element that holds the content.
    /// </summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <param name="depth">The number of sub-lists that the content is nested in.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The scopes of the commands are not balanced, or sub-lists nest deeper than <see cref="MaxSubListDepth"/>.</exception>
    /// <exception cref="NotSupportedException">The sub-list uses a construct that cannot be written.</exception>
    /// <exception cref="InvalidOperationException">The emitter has written a page or a sub-list already.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void EmitSubList(DisplayList page, SubListId id, int depth, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_page is not null)
        {
            throw new InvalidOperationException("A page emitter writes one page or one sub-list.");
        }

        _page = page;
        SubList subList = page.Resources.SubLists[id];
        if (NeedsRendering(id, ct))
        {
            RenderSubList(id, ct);
            return;
        }

        EmitCommands(subList.Commands, subList.Payloads, depth, ct);
    }

    // The matrix from the current space to the page.
    private Matrix3x2 ToPage => _groups.CurrentTransform * _outer;

    private static NotSupportedException NotYet(string construct, string owner)
    {
        return new NotSupportedException(construct + " cannot be written to SVG yet; it needs " + owner + ".");
    }

    private static string[] BuildDefinitionCodes()
    {
        SvgDefinitionKind[] kinds = Enum.GetValues<SvgDefinitionKind>();
        string[] codes = new string[kinds.Length];
        for (int i = 0; i < kinds.Length; i++)
        {
            codes[i] = SvgDefinitions.GetCode(kinds[i]);
        }

        return codes;
    }

    // The ID prefix letters of a scope that holds shapes, and whether the scope has an ID; null for scopes whose elements are not shapes.
    private static string? ScopeLetters(RefScope scope, out bool hasId)
    {
        hasId = true;
        switch (scope.Kind)
        {
            case RefScopeKind.Slide:
                return "s";
            case RefScopeKind.Layout:
                return "l";
            case RefScopeKind.Master:
                return "m";
            case RefScopeKind.Notes:
                return "n";
            case RefScopeKind.NotesMaster:
                hasId = false;
                return "nm";
            case RefScopeKind.HandoutMaster:
                hasId = false;
                return "hm";
            default:
                return null;
        }
    }

    private void WriteBackground(DisplayList page, ColorF background)
    {
        // FR-SVG-017: a rect covering the viewBox, which is the page in points. x and y are 0, the default.
        bool wrap = _accessibility;
        if (wrap)
        {
            _ = _body.StartElement("g").Attribute("aria-hidden", "true");
        }

        _ = _body.StartElement("rect")
            .Attribute("width", page.PageSize.Width)
            .Attribute("height", page.PageSize.Height);
        SvgPaintWriter.WriteFill(_body, background);
        _ = _body.EndElement();
        if (wrap)
        {
            _ = _body.EndElement();
        }
    }

    // The scopes that a command stream opens are closed by it: floor is the number of scopes that were open when the stream began (an inlined sub-list is drawn inside the scopes around its DrawList).
    private void EmitCommands(ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth, CancellationToken ct)
    {
        int floor = _scopes.Count;
        Dictionary<int, SvgLayerExtent>? layers = null;
        Dictionary<int, SvgTextLine>? lines = _services.Text is null ? null : SvgTextOrder.Find(_page!, commands, payloads);
        EmitRange(commands, payloads, 0, commands.Length, depth, floor, lines, ref layers, ct);
        if (depth == 0)
        {
            MoveSegments(commands.Length);
        }

        if (_scopes.Count != floor)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: a {_scopes[^1].Kind} scope is still open at the end of its command stream."),
                nameof(commands));
        }
    }

    // TR-SVG-010: the pieces of a line in the order in which it is read. Where that would show, because they lie on each other, they are drawn as outlines in the order of the page, and
    // the invisible text over them has the order of the line.
    private void EmitLine(ReadOnlySpan<Command> commands, CommandPayloads payloads, int start, SvgTextLine line, int depth, int floor, Dictionary<int, SvgTextLine> lines, ref Dictionary<int, SvgLayerExtent>? layers, CancellationToken ct)
    {
        _linesDepth++;
        if (line.CanMove)
        {
            foreach ((int from, int to) in line.Pieces)
            {
                EmitRange(commands, payloads, from, to, depth, floor, lines, ref layers, ct);
            }
        }
        else
        {
            List<(GlyphRun Run, Matrix3x2 Transform)> texts = [];
            _lineTexts = texts;
            EmitRange(commands, payloads, start, line.End, depth, floor, lines: null, ref layers, ct);
            _lineTexts = null;
            SvgTextOrder.Sort(texts, static text => text);
            _groups.Flush();
            foreach ((GlyphRun run, Matrix3x2 transform) in texts)
            {
                if (transform == _groups.CurrentTransform)
                {
                    _services.Text!.WriteOverlay(_body, run);
                }
                else if (Affine.TryInvert(_groups.CurrentTransform, out Matrix3x2 inverse))
                {
                    _services.Text!.WriteOverlay(_body, run, transform * inverse);
                }
            }
        }

        _linesDepth--;
    }

    private void EmitRange(ReadOnlySpan<Command> commands, CommandPayloads payloads, int start, int end, int depth, int floor, Dictionary<int, SvgTextLine>? lines, ref Dictionary<int, SvgLayerExtent>? layers, CancellationToken ct)
    {
        for (int index = start; index < end; index++)
        {
            ct.ThrowIfCancellationRequested();
            if (depth == 0 && _linesDepth == 0)
            {
                MoveSegments(index);
            }

            if (lines is not null && _lineTexts is null && !(depth == 0 && index <= (_replacement?.Last ?? -1)) && lines.Remove(index, out SvgTextLine? line) && !(depth == 0 && HasSegmentWithin(index, line.End)))
            {
                EmitLine(commands, payloads, index, line, depth, floor, lines, ref layers, ct);
                index = line.End - 1;
                continue;
            }

            if (depth == 0 && _replacement is { } replaced && replaced.Holds(index))
            {
                continue;
            }

            Command command = commands[index];
            switch (command.Opcode)
            {
                case Opcode.BeginElement:
                    {
                        string marker = command.AsBeginElement(payloads).ElementRef;
                        Open(ScopeKind.Element, TryOpenShapeGroup(marker));
                        NoteRun(marker);
                    }

                    break;
                case Opcode.EndElement:
                    CloseGroup(ScopeKind.Element, command, index, floor);
                    break;
                case Opcode.BeginArtifact:
                    // FR-SVG-017: content that is not part of the structure is hidden from assistive technology, when asked.
                    if (_accessibility)
                    {
                        _groups.Flush();
                        _ = _body.StartElement("g").Attribute("aria-hidden", "true");
                    }

                    Open(ScopeKind.Artifact, _accessibility);
                    break;
                case Opcode.EndArtifact:
                    CloseGroup(ScopeKind.Artifact, command, index, floor);
                    break;
                case Opcode.BeginTag:
                    // SR-SVG-006: a tag maps to accessibility attributes only, on a group that is written when there are any.
                    Open(ScopeKind.Tag, TryOpenTagGroup(command.AsBeginTag().Tag));
                    break;
                case Opcode.EndTag:
                    CloseGroup(ScopeKind.Tag, command, index, floor);
                    break;
                case Opcode.Link:
                    // FR-SVG-080: a link draws nothing here; the document writer lays the links of the page over its drawing.
                    break;
                case Opcode.PushTransform:
                    // FR-SVG-022: nothing is written until something is drawn inside, so that transforms that follow each other fold into one group.
                    Open(ScopeKind.Transform, wroteGroup: false);
                    _groups.PushTransform(command.AsPushTransform(payloads).Transform);
                    break;
                case Opcode.PopTransform:
                    CloseGroup(ScopeKind.Transform, command, index, floor);
                    break;
                case Opcode.PushClip:
                    {
                        PushClipView clip = command.AsPushClip();
                        Open(ScopeKind.Clip, wroteGroup: true);
                        _ = _groups.StartClip(_page!.Resources[clip.Path], clip.FillRule, clip.Antialias);
                        break;
                    }

                case Opcode.PushClipGlyphs:
                    // FR-SVG-023: the outline of the glyph run is the clip path (page space, nonzero).
                    Open(ScopeKind.Clip, wroteGroup: true);
                    _ = _groups.StartClip(GlyphClipOutline(command.AsPushClipGlyphs().GlyphRun), FillRule.NonZero);
                    break;
                case Opcode.PopClip:
                    CloseGroup(ScopeKind.Clip, command, index, floor);
                    break;
                case Opcode.PushLayer:
                    // FR-SVG-040, FR-SVG-041, SR-SVG-003: the extent of every layer of the stream is found once, at the first one.
                    layers ??= _layers.Scan(_page!, commands, payloads, ct);
                    index = PushLayer(command.AsPushLayer(payloads).Parameters, layers[index], index, depth, ct);
                    break;
                case Opcode.PopLayer:
                    CloseGroup(ScopeKind.Layer, command, index, floor);
                    break;
                case Opcode.FillPath:
                    FillPath(command.AsFillPath(), depth, ct);
                    break;
                case Opcode.StrokePath:
                    StrokePath(command.AsStrokePath(), depth, ct);
                    break;
                case Opcode.DrawImage:
                    {
                        DrawImageView image = command.AsDrawImage(payloads);
                        if (depth == 0 && GetImage(image.Image).VectorContent is { } vector && NeedsBackdrop(vector, ct))
                        {
                            RenderCommands(index, 1, IslandBackground.Backdrop, ct);
                        }
                        else
                        {
                            DrawImage(image, depth, ct);
                        }
                    }

                    break;
                case Opcode.DrawGlyphRun:
                    DrawGlyphRun(command.AsDrawGlyphRun(payloads), depth, ct);
                    break;
                case Opcode.DrawList:
                    {
                        DrawListView list = command.AsDrawList(payloads);
                        if (depth == 0 && NeedsBackdrop(list.SubList, ct))
                        {
                            RenderCommands(index, 1, IslandBackground.Backdrop, ct);
                        }
                        else
                        {
                            DrawSubList(list.SubList, list.Transform, depth, ct);
                        }
                    }

                    break;
                default:
                    throw new ArgumentException(
                        string.Create(CultureInfo.InvariantCulture, $"Command {index} has the undefined opcode {(byte)command.Opcode}."),
                        nameof(commands));
            }
        }
    }

    // Whether a group of the layer plan starts or ends among the commands of a line, which then keep their order.
    private bool HasSegmentWithin(int start, int end)
    {
        if (_services.Layers is not { } plan)
        {
            return false;
        }

        foreach ((int close, int _) in _openSegments)
        {
            if (close > start && close < end)
            {
                return true;
            }
        }

        for (int i = _nextSegment; i < plan.Segments.Count && plan.Segments[i].Open < end; i++)
        {
            if (plan.Segments[i].Open > start || plan.Segments[i].Close < end)
            {
                return true;
            }
        }

        return false;
    }

    // Ends the groups of the layer plan that are over before a command and starts those that begin with it. Those in commands that were skipped or rendered are left out.
    private void MoveSegments(int index)
    {
        if (_services.Layers is not { } plan)
        {
            return;
        }

        while (_openSegments.TryPeek(out (int Close, int Elements) open) && open.Close <= index)
        {
            for (int i = 0; i < open.Elements; i++)
            {
                _ = _body.EndElement();
            }

            _ = _openSegments.Pop();
        }

        for (; _nextSegment < plan.Segments.Count && plan.Segments[_nextSegment].Open <= index; _nextSegment++)
        {
            SvgLayerSegment segment = plan.Segments[_nextSegment];
            if (segment.Open == index && segment.Close > index)
            {
                _openSegments.Push((segment.Close, StartSegment(segment)));
            }
        }
    }

    // The group is in the space of the page, whatever transforms are around it, so that its own transform and clip are too.
    private int StartSegment(in SvgLayerSegment segment)
    {
        _groups.Flush();
        Matrix3x2 current = _groups.CurrentTransform;
        Matrix3x2 inverse = Matrix3x2.Identity;
        bool isMoved = segment.Name is not null && !current.IsIdentity && Affine.TryInvert(current, out inverse);
        if (isMoved)
        {
            _ = _body.StartElement("g").Attribute(SvgGroupWriter.TransformAttribute, SvgGroupWriter.FormatProduct([inverse]));
        }

        _ = _body.StartElement("g");
        if (segment.Name is not null)
        {
            _ = _body.Attribute("data-layer", segment.Name);
        }

        if (segment.IsText)
        {
            _ = _body.Attribute("data-text", "1");
        }

        if (!isMoved)
        {
            return 1;
        }

        _ = _body.StartElement("g").Attribute(SvgGroupWriter.TransformAttribute, SvgGroupWriter.FormatProduct([current]));
        return 3;
    }

    // SR-SVG-006, FR-SVG-084: a group with the role, label or aria-hidden of a tag that has alternate text. Returns whether a group was written, so that the end marker closes it.
    private bool TryOpenTagGroup(TagId id)
    {
        if (!_accessibility || _page!.Resources[id] is not StructureTag tag)
        {
            return false;
        }

        SvgAccessibilityAttributes attributes = SvgAccessibilityWriter.ForTag(tag);
        if (attributes.IsEmpty)
        {
            return false;
        }

        _groups.Flush();
        _ = _body.StartElement("g");
        _ = SvgAccessibilityWriter.Write(_body, attributes);
        return true;
    }

    // FR-SVG-033, SR-SVG-005: a sub-list that the document draws more than once is a <use> of its definition, any other is inlined; both under the matrix of the command.
    private void DrawSubList(SubListId id, Matrix3x2 transform, int depth, CancellationToken ct)
    {
        if (depth >= MaxSubListDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Sub-lists nest deeper than {MaxSubListDepth}."),
                nameof(id));
        }

        DisplayList page = _page!;
        SubList subList = page.Resources.SubLists[id];
        string? definition = null;
        bool shared = _shared is not null && _shared.TryUse(page, id, () => DefineSubList(page, id, transform * ToPage, depth + 1, ct), out definition);
        if (shared && definition is null)
        {
            // A shared sub-list that draws nothing.
            return;
        }

        Open(ScopeKind.Transform, wroteGroup: false);
        _groups.PushTransform(transform);
        if (shared)
        {
            _groups.Flush();
            _ = _body.StartElement("use").Attribute(_profile == SvgProfile.Svg11 ? "xlink:href" : "href", "#" + definition).EndElement();
        }
        else if (NeedsRendering(id, ct))
        {
            RenderSubList(id, ct);
        }
        else
        {
            EmitCommands(subList.Commands, subList.Payloads, depth + 1, ct);
        }

        _scopes.RemoveAt(_scopes.Count - 1);
        _groups.PopTransform();
    }

    // The content of a shared sub-list: one <g> without an ID, written by an emitter of its own into a buffer of its own, which shares the definitions of the document.
    private SvgPageBuffer? DefineSubList(DisplayList page, SubListId id, Matrix3x2 toPage, int depth, CancellationToken ct)
    {
        var buffer = new SvgPageBuffer(_body.CoordinateDecimals);
        var emitter = new SvgPageEmitter(buffer, _definitions, _accessibility, onShape: null, _diagnostics, _hairlineWidth, _events, _profile, _shared, splitRectGradients: _splitRectGradients, imageWriter: _givenImageWriter, vectorMasks: _vectorMasks, services: _services, outerTransform: toPage);
        _ = buffer.StartElement("g");
        emitter.EmitSubList(page, id, depth, ct);
        return buffer.OperationCount == 1 ? null : buffer.EndElement();
    }

    // FR-SVG-040, FR-SVG-041, SR-SVG-003: the clip around the layer, then the group of its opacity, blend mode and isolation; a layer that changes nothing of its own writes neither.
    // Returns the index of the last command it consumed: the PushLayer itself, whose content and PopLayer follow in the loop, or the PopLayer of a layer that draws nothing.
    private int PushLayer(LayerParams layer, SvgLayerExtent extent, int index, int depth, CancellationToken ct)
    {
        // FR-SVG-041: under Svg11 a blend on the page is a picture of the layer over what lies under it (FR-RAS-261).
        if (depth == 0 && _layers.NeedsBackdrop(layer, extent))
        {
            RenderCommands(index, extent.End - index + 1, IslandBackground.Backdrop, ct);
            return extent.End;
        }

        SvgLayerTreatment treatment = _layers.Classify(layer, extent);
        if (treatment == SvgLayerTreatment.Invisible)
        {
            return extent.End;
        }

        SvgEffectRoute effects = extent.Paints ? RouteEffects(layer, ToPage) : SvgEffectRoute.None;
        if (treatment == SvgLayerTreatment.Island || effects == SvgEffectRoute.Island || (layer.Mask is not null && extent.Paints && !_vectorMasks))
        {
            if (depth > 0)
            {
                // The sub-list is rendered as a whole before it comes to this.
                throw NotYet("A layer of a sub-list that needs a raster island", "a raster island writer (T25.06.03)");
            }

            RenderCommands(index, extent.End - index + 1, IslandBackground.Transparent, ct);
            return extent.End;
        }

        // FR-SVG-042, FR-SVG-043: the soft mask is defined before anything of the layer is written, so that a mask that hides the layer (or does nothing) leaves no group behind.
        string? maskId = null;
        if (layer.Mask is { } softMask && extent.Paints)
        {
            SvgMaskResult mask = DefineMask(softMask, depth, ct);
            if (mask.Outcome == SvgMaskOutcome.Hidden)
            {
                return extent.End;
            }

            if (mask.Outcome == SvgMaskOutcome.Opaque)
            {
                treatment = _layers.Classify(layer, extent, ignoreMask: true);
            }
            else
            {
                maskId = mask.Id;
            }
        }

        string? filterId = effects == SvgEffectRoute.Filter ? DefineFilter(layer, index, depth) : null;
        int groups = 0;
        if (layer.ClipPathId is { } clip)
        {
            // The display list gives the clip of a layer no fill rule, so it is the nonzero rule; it is in the space of the PushLayer.
            _ = _groups.StartClip(_page!.Resources[clip], FillRule.NonZero);
            groups++;
        }

        if (treatment == SvgLayerTreatment.Group || filterId is not null)
        {
            _groups.Flush();
            _layers.StartGroup(_body, layer, maskId, filterId);
            groups++;
        }

        Open(ScopeKind.Layer, groups);
        return index;
    }

    // FR-SVG-042, FR-SVG-043: the <mask> of a soft mask in the space of the layer, whose region is what is seen of the page (or of the tile) in that space. The sub-list is drawn by an emitter
    // of its own, which writes into the mask: no accessibility groups, no shape callbacks, a fresh transform stack, and the region as what is visible. Equal masks in equal regions are drawn once.
    private SvgMaskResult DefineMask(SoftMask mask, int depth, CancellationToken ct)
    {
        if (_visible is not { } visible)
        {
            throw NotYet("A soft mask in content whose placement on the page is not known", "the placement of the shared sub-lists that hold it (FR-SVG-042, FR-SVG-033)");
        }

        if (!Affine.TryInvert(_groups.CurrentTransform, out Matrix3x2 inverse)
            || !SvgRegion.TryMap(visible, inverse, _body.CoordinateDecimals, out SvgRegion region))
        {
            // A space that collapses to a line or a point has no area in which anything is seen.
            return new SvgMaskResult(SvgMaskOutcome.Hidden, null);
        }

        var key = new MaskKey(mask, region);
        if (_masks.TryGetValue(key, out SvgMaskResult known))
        {
            return known;
        }

        if (depth >= MaxSubListDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Layers and sub-lists nest deeper than {MaxSubListDepth}."),
                nameof(mask));
        }

        var content = new SvgPageBuffer(_body.CoordinateDecimals);
        var emitter = new SvgPageEmitter(content, _definitions, accessibility: false, onShape: null, _diagnostics, _hairlineWidth, _events, _profile, _shared, splitRectGradients: _splitRectGradients, imageWriter: _givenImageWriter, visibleRegion: region, vectorMasks: _vectorMasks, services: _services, outerTransform: ToPage);
        emitter.EmitSubList(_page!, mask.SubList, depth + 1, ct);
        SvgMaskResult result = SvgMaskWriter.Define(_definitions, _profile, mask, region, content);
        _masks.Add(key, result);
        return result;
    }

    // A sub-list is looked through before it is written: what is found then is noted only when it makes the whole list an image.
    private SvgEffectRoute RouteEffects(in LayerParams layer, Matrix3x2 toPage, bool isScan = false)
    {
        if (layer.Effects is not { IsEmpty: false } effects)
        {
            return SvgEffectRoute.None;
        }

        SvgEffectRouter router = _services.Effects ?? throw NotYet("A layer with effects", "an effect router");
        SvgEffectRoute route = router.Route(effects, toPage, id => _page!.Resources[id]);
        if (route == SvgEffectRoute.Island || (route == SvgEffectRoute.None && !isScan))
        {
            _services.Log?.AddEffects(effects);
        }

        return route;
    }

    // FR-SVG-044, FR-SVG-046: the filter of the effects of a layer, over the bounds of the layer or what is seen of the page.
    private string? DefineFilter(in LayerParams layer, int index, int depth)
    {
        DisplayList page = _page!;
        RectangleF? bounds = depth > 0 ? null : layer.Bounds ?? (page.HasCommandBounds ? page.GetCommandBounds(index) : null);
        RectangleF content;
        if (bounds is { } known)
        {
            // The router took no space that cannot be inverted.
            _ = Affine.TryInvert(ToPage, out Matrix3x2 inverse);
            content = Affine.TransformBounds(known, inverse);
        }
        else if (!TryGetVisible(out content))
        {
            return null;
        }

        return SvgFilterBuilder.Define(_definitions, _body.CoordinateDecimals, layer.Effects!, content, ToPage, id => page.Resources[id]);
    }

    // What is seen of the page, the tile or the region of a mask in the current space.
    private bool TryGetVisible(out RectangleF area)
    {
        area = default;
        if (_visible is not { } visible)
        {
            throw NotYet("Content whose placement on the page is not known", "the placement of the shared sub-lists that hold it (FR-SVG-033)");
        }

        if (!Affine.TryInvert(_groups.CurrentTransform, out Matrix3x2 inverse) || !SvgRegion.TryMap(visible, inverse, _body.CoordinateDecimals, out SvgRegion region))
        {
            return false;
        }

        area = RectangleF.FromEdges((float)region.MinX, (float)region.MinY, (float)region.MaxX, (float)region.MaxY);
        return area.IsFinite && area.Width > 0f && area.Height > 0f;
    }

    // What is seen in the current space, or null when it is not known.
    private RectangleF? Visible()
    {
        return _visible is not null && TryGetVisible(out RectangleF area) ? area : null;
    }

    private const string TooSmall = "whose tile is too small for the coordinate precision";

    private SvgRasterIslandWriter RequireIslands(string construct)
    {
        return _services.Islands ?? throw NotYet(construct, "a raster island writer (T25.06.03)");
    }

    // The resolution at which a space is rendered, so that the picture has the given one on the page.
    private static float DpiOf(float dpi, Matrix3x2 toPage)
    {
        double scale = Math.Max(
            Math.Sqrt(((double)toPage.M11 * toPage.M11) + ((double)toPage.M12 * toPage.M12)),
            Math.Sqrt(((double)toPage.M21 * toPage.M21) + ((double)toPage.M22 * toPage.M22)));
        return (float)Math.Clamp(dpi * scale, 1e-3, 1e6);
    }

    // FR-SVG-047: whether a layer of a sub-list needs an island. A sub-list has no command bounds and its commands cannot be rendered in part, so all of it is rendered.
    private bool NeedsRendering(SubListId id, CancellationToken ct)
    {
        if (_layers.CompositesWithin(_page!, id, ct))
        {
            return true;
        }

        SubList subList = _page!.Resources.SubLists[id];
        CommandPayloads payloads = subList.Payloads;
        Dictionary<int, SvgLayerExtent>? extents = null;
        var saved = new Stack<Matrix3x2>();
        Matrix3x2 current = ToPage;
        for (int index = 0; index < subList.CommandCount; index++)
        {
            Command command = subList.Commands[index];
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    saved.Push(current);
                    current = command.AsPushTransform(payloads).Transform * current;
                    break;
                case Opcode.PopTransform when saved.Count > 0:
                    current = saved.Pop();
                    break;
                case Opcode.PushLayer:
                    {
                        LayerParams layer = command.AsPushLayer(payloads).Parameters;
                        if (layer.Effects is not { IsEmpty: false } && layer.Mask is null && !layer.Isolated)
                        {
                            break;
                        }

                        extents ??= _layers.Scan(_page, subList.Commands, payloads, ct);
                        SvgLayerExtent extent = extents[index];
                        if (extent.Paints
                            && ((layer.Mask is not null && !_vectorMasks) || RouteEffects(layer, current, isScan: true) == SvgEffectRoute.Island || _layers.Classify(layer, extent) == SvgLayerTreatment.Island))
                        {
                            return true;
                        }

                        break;
                    }

                default:
                    break;
            }
        }

        return false;
    }

    private void RenderSubList(SubListId id, CancellationToken ct)
    {
        SvgRasterIslandWriter islands = RequireIslands("A sub-list with a layer that SVG cannot express");
        if (TryGetVisible(out RectangleF area))
        {
            _groups.Flush();
            if (!TryRenderOutside(islands, area, builder => builder.DrawList(new DisplayListBuilder.SubListImporter(builder, _page!).MapSubList(id), Matrix3x2.Identity), _accessibility, ct))
            {
                islands.Write(_body, IslandRequest.ForSubList(_page!, id, area, DpiOf(islands.Dpi, ToPage)), Matrix3x2.Identity, _accessibility, ct);
            }
        }
    }

    // The resolution of a picture is that of the axis which the page shows larger. In a space that is stretched, or that lies askew, a picture along its axes has many more pixels than the page shows of it.
    // Then it is made along the axes of the page, or of the tile or mask that is written, and never has more pixels than that.
    private bool TryRenderOutside(SvgRasterIslandWriter islands, RectangleF area, Action<DisplayListBuilder> record, bool overlay, CancellationToken ct)
    {
        const double WorthIt = 2.0;
        Matrix3x2 current = _groups.CurrentTransform;
        if (_visible is not { } visible || !Affine.TryInvert(current, out Matrix3x2 inverse))
        {
            return false;
        }

        var seen = RectangleF.FromEdges((float)visible.MinX, (float)visible.MinY, (float)visible.MaxX, (float)visible.MaxY);
        RectangleF mapped = Affine.TransformBounds(area, current);
        if (!mapped.IsFinite || RectangleF.Intersect(mapped, seen) is not { Width: > 0f, Height: > 0f } shown)
        {
            return false;
        }

        float dpi = DpiOf(islands.Dpi, _outer);
        double inside = DpiOf(islands.Dpi, ToPage);
        if ((double)area.Width * area.Height * inside * inside <= WorthIt * shown.Width * shown.Height * dpi * dpi)
        {
            return false;
        }

        var builder = new DisplayListBuilder(_page!.PageSize);
        builder.PushTransform(current);
        record(builder);
        builder.PopTransform();
        DisplayList list = builder.Build();
        islands.Write(_body, IslandRequest.ForCommandRange(list, 0, list.CommandCount, shown, dpi), inverse, overlay, ct);
        return true;
    }

    // Whether a sub-list that the page draws holds a blend that sees the page, which Svg11 shows as a picture with its backdrop only.
    private bool NeedsBackdrop(SubListId id, CancellationToken ct)
    {
        return _profile == SvgProfile.Svg11 && SvgLayerWriter.HasExposedBlend(_page!, id, ct);
    }

    // An island of commands of the page. The renderer applies the scopes around them, so the picture is drawn in the space of the page.
    private void RenderCommands(int index, int count, IslandBackground background, CancellationToken ct)
    {
        SvgRasterIslandWriter islands = RequireIslands("A layer that SVG cannot express");
        DisplayList page = _page!;
        var pageArea = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
        RectangleF? area = page.HasCommandBounds ? RectangleF.Intersect(page.GetCommandBounds(index), pageArea) : pageArea;
        if (area is { Width: > 0f, Height: > 0f } bounds && Affine.TryInvert(_groups.CurrentTransform, out Matrix3x2 inverse))
        {
            _groups.Flush();
            islands.Write(_body, IslandRequest.ForCommandRange(page, index, count, bounds, islands.Dpi, background), inverse, _accessibility, ct);
        }
    }

    // An island of one command in the current space, recorded in a list of its own.
    private void RenderAlone(SvgPageBuffer body, string construct, RectangleF bounds, Action<DisplayListBuilder> record, CancellationToken ct)
    {
        SvgRasterIslandWriter islands = RequireIslands(construct);
        RectangleF? area = bounds;
        if (_visible is not null && ReferenceEquals(body, _body))
        {
            area = TryGetVisible(out RectangleF visible) ? RectangleF.Intersect(bounds, visible) : null;
        }

        if (area is not { Width: > 0f, Height: > 0f } painted || !painted.IsFinite)
        {
            return;
        }

        if (_visible is not null && ReferenceEquals(body, _body) && TryRenderOutside(islands, painted, record, overlay: false, ct))
        {
            return;
        }

        var builder = new DisplayListBuilder(_page!.PageSize);
        record(builder);
        DisplayList list = builder.Build();
        islands.Write(body, IslandRequest.ForCommandRange(list, 0, list.CommandCount, painted, DpiOf(islands.Dpi, ToPage)), Matrix3x2.Identity, overlay: false, ct);
    }

    private void RenderFill(Path path, FillRule rule, Paint paint, CancellationToken ct)
    {
        _groups.Flush();
        RenderAlone(
            _body,
            "A fill with a " + paint.Kind + " paint",
            path.Bounds,
            builder => builder.FillPath(builder.AddPath(path), new DisplayListBuilder.SubListImporter(builder, _page!).CopyPaint(paint), rule),
            ct);
    }

    private void RenderStroke(Path path, StrokeStyle style, Paint paint, CancellationToken ct)
    {
        RectangleF bounds = path.Bounds;
        if (SvgStrokeWriter.TryCreateOutline(path, style, _groups.CurrentTransform, Visible(), out Path outline, out bool isTooFine))
        {
            bounds = outline.Bounds;
        }
        else if (isTooFine)
        {
            // No part of a stroke lies further from its path than the tip of a miter or the corner of a square cap.
            float reach = 0.5f * style.Width * Math.Max(style.MiterLimit, 1.5f);
            bounds = new RectangleF(bounds.X - reach, bounds.Y - reach, bounds.Width + (2f * reach), bounds.Height + (2f * reach));
        }
        else
        {
            // A hairline is one pixel wide.
            float margin = 144f / DpiOf(72f, ToPage);
            bounds = new RectangleF(bounds.X - margin, bounds.Y - margin, bounds.Width + (2f * margin), bounds.Height + (2f * margin));
        }

        _groups.Flush();
        RenderAlone(
            _body,
            "A stroke with a " + paint.Kind + " paint",
            bounds,
            builder => builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), new DisplayListBuilder.SubListImporter(builder, _page!).CopyPaint(paint)),
            ct);
    }

    // FR-SVG-050, FR-SVG-056: a raster image as <image>, a vector image as the shapes of its content.
    private void DrawImage(DrawImageView view, int depth, CancellationToken ct)
    {
        if (_services.Images is not { } images)
        {
            throw NotYet("An image", "an image writer");
        }

        ImageResource image = GetImage(view.Image);
        string opacity = SvgLayerWriter.FormatOpacity(view.Opacity);
        if (opacity == "0")
        {
            return;
        }

        if (image.VectorContent is not { } content)
        {
            _groups.Flush();
            if (!images.TryWrite(_body, image, view.Transform, view.SourceRect, view.Interpolation, view.Opacity, ct))
            {
                RenderImage(_body, image, view.Transform, view.SourceRect, view.Interpolation, view.Opacity, ct);
            }

            return;
        }

        _ = _groups.StartClip(SvgCropPolicy.UnitSquare(view.Transform), FillRule.NonZero);
        if (opacity != "1")
        {
            _groups.Flush();
            _ = _body.StartElement("g").Attribute(SvgLayerWriter.OpacityAttribute, opacity);
        }

        Matrix3x2 transform = VectorImage.DestinationTransform(image, view.Transform, view.SourceRect);
        bool asPicture = _services.MetafileDpi is not null && image.Format is ImageFormat.Emf or ImageFormat.Wmf;
        if (asPicture || HidesContent(image, view.SourceRect))
        {
            // FR-SVG-054, FR-SVG-056: a clip hides the cropped parts of a vector picture but leaves them in the file, so such a picture is the pixels of its visible part.
            _groups.Flush();
            float dpi = asPicture ? _services.MetafileDpi!.Value : RequireIslands("A cropped vector picture").Dpi;
            RenderVector(_body, image, content, view.SourceRect, transform, dpi, ct);
        }
        else
        {
            DrawSubList(content, transform, depth, ct);
        }

        if (opacity != "1")
        {
            _ = _body.EndElement();
        }

        _ = _body.EndElement();
    }

    private ImageResource GetImage(ImageId id)
    {
        return _page!.Resources[id] as ImageResource
            ?? throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Image {id.Index} of the display list is not an image resource."), nameof(id));
    }

    private bool HidesContent(ImageResource image, RectangleF sourceRect)
    {
        return _services.Images is { DeleteCroppedAreas: true } && SvgCropPolicy.HidesContent(image, sourceRect);
    }

    private void RenderVector(SvgPageBuffer body, ImageResource image, SubListId content, RectangleF sourceRect, Matrix3x2 transform, float dpi, CancellationToken ct)
    {
        SvgRasterIslandWriter islands = RequireIslands("A vector image as pixels");
        bool hides = HidesContent(image, sourceRect);
        RectangleF area = hides ? SvgCropPolicy.VisiblePart(image, sourceRect) : VectorImage.VisibleBounds(image);
        if (area is { Width: > 0f, Height: > 0f })
        {
            // No invisible text for a cropped picture: its runs can reach into the parts that are deleted.
            bool overlay = !hides && _accessibility && ReferenceEquals(body, _body);
            islands.Write(body, IslandRequest.ForSubList(_page!, content, area, DpiOf(dpi, transform * ToPage)), transform, overlay, ct, inside: hides);
        }
    }

    // An image that cannot be decoded, for which the raster backend draws its placeholder, or that has an effect only that backend applies.
    private void RenderImage(SvgPageBuffer body, ImageResource image, Matrix3x2 transform, RectangleF sourceRect, ImageInterpolation interpolation, float opacity, CancellationToken ct)
    {
        RenderAlone(
            body,
            "An image that cannot be copied",
            Affine.TransformBounds(new RectangleF(0f, 0f, 1f, 1f), transform),
            builder => builder.DrawImage(new DisplayListBuilder.SubListImporter(builder, _page!).CopyImage(image), transform, sourceRect, interpolation, opacity),
            ct);
    }

    // The image of a tile, or of an image paint that does not tile.
    private void WriteTileImage(SvgPageBuffer buffer, DisplayList page, ImageId id, Matrix3x2 placement)
    {
        ImageResource image = GetImage(id);
        var whole = new RectangleF(0f, 0f, 1f, 1f);
        if (image.VectorContent is { } content)
        {
            RenderVector(buffer, image, content, whole, VectorImage.DestinationTransform(image, placement), _services.MetafileDpi ?? RequireIslands("A vector image in a tile").Dpi, CancellationToken.None);
        }
        else if (!_services.Images!.TryWrite(buffer, image, placement, whole, ImageInterpolation.Bilinear, 1f, CancellationToken.None))
        {
            RenderImage(buffer, image, placement, whole, ImageInterpolation.Bilinear, 1f, CancellationToken.None);
        }
    }

    // FR-SVG-015: the group of a shape marker. Returns whether a group was written, so that the end marker closes it.
    private bool TryOpenShapeGroup(string markerRef)
    {
        if (!ElementRef.TryParse(markerRef, out ElementRef? reference)
            || reference.Range is not null
            || reference.Steps.Count != 1
            || reference.Steps[0].Kind != RefStepKind.Shape
            || ScopeLetters(reference.Scope, out bool hasScopeId) is not { } letters)
        {
            return false;
        }

        string scopePart = hasScopeId ? string.Concat(letters, reference.Scope.Id.ToString(CultureInfo.InvariantCulture)) : letters;
        string generated = string.Concat(_definitions.IdPrefix, scopePart, "-", reference.Steps[0].Id.ToString(CultureInfo.InvariantCulture));

        var group = new SvgShapeGroup(reference, generated);
        _onShape?.Invoke(group);

        bool fromCallback = group.IdAssigned;
        string id = Claim(fromCallback ? group.Id : generated, out bool collided);
        if (collided && fromCallback)
        {
            ReportCollision(reference);
        }

        _groups.Flush();
        _ = _body.StartElement("g").Attribute("id", id).Attribute("data-ref", reference.ToString());
        foreach (KeyValuePair<string, string> attribute in group.Attributes)
        {
            _ = _body.Attribute(attribute.Key, attribute.Value);
        }

        // FR-SVG-088: the handlers that callbacks set, written last and only with AllowEventAttributes; otherwise dropped and counted.
        _events.Write(_body, group);

        _shapeGroups++;
        return true;
    }

    // Takes an ID for the page: the candidate when it is free, otherwise the first of candidate-2, candidate-3, … that is.
    private string Claim(string candidate, out bool collided)
    {
        collided = IsTaken(candidate);
        if (!collided)
        {
            _ = _ids.Add(candidate);
            return candidate;
        }

        for (int n = 2; ; n++)
        {
            string next = string.Concat(candidate, "-", n.ToString(CultureInfo.InvariantCulture));
            if (!IsTaken(next))
            {
                _ = _ids.Add(next);
                return next;
            }
        }
    }

    private bool IsTaken(string id)
    {
        return _ids.Contains(id) || IsReserved(id);
    }

    // {prefix}title and {prefix}{kind}{digits}: the IDs that the title and the definitions are given (FR-SVG-014, spec 29 section 6.7).
    private bool IsReserved(string id)
    {
        string prefix = _definitions.IdPrefix;
        if (!id.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        ReadOnlySpan<char> rest = id.AsSpan(prefix.Length);
        if (rest.SequenceEqual("title"))
        {
            return true;
        }

        if (rest.Length < 3)
        {
            return false;
        }

        foreach (char c in rest[2..])
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        ReadOnlySpan<char> code = rest[..2];
        foreach (string known in s_definitionCodes)
        {
            if (code.SequenceEqual(known))
            {
                return true;
            }
        }

        return false;
    }

    private void ReportCollision(ElementRef reference)
    {
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is not null && reporter.IsEnabled(DiagnosticDescriptors.CallbackIDCollidedAndWasSuffixed))
        {
            reporter.Report(
                DiagnosticDescriptors.CallbackIDCollidedAndWasSuffixed,
                deduplicationKey: reference.ToString(),
                elementRef: reference.ToString());
        }
    }

    private void Open(ScopeKind kind, bool wroteGroup)
    {
        Open(kind, wroteGroup ? 1 : 0);
    }

    // The scope of a layer writes up to two groups, the clip and the layer itself; the end marker closes them both.
    private void Open(ScopeKind kind, int groups)
    {
        if (_scopes.Count >= MaxScopeDepth)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The display list nests deeper than {MaxScopeDepth} scopes."));
        }

        _scopes.Add(new OpenScope(kind, groups));
    }

    // Pops the innermost scope, which must be of the expected kind, and ends the group that it wrote.
    private void CloseGroup(ScopeKind expected, Command command, int index, int floor)
    {
        if (_scopes.Count <= floor)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: {command.Opcode} at command {index} has no scope to close."),
                nameof(command));
        }

        OpenScope scope = _scopes[^1];
        if (scope.Kind != expected)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: {command.Opcode} at command {index} closes a {scope.Kind} scope."),
                nameof(command));
        }

        _scopes.RemoveAt(_scopes.Count - 1);
        if (scope.IsRun)
        {
            _runs.RemoveAt(_runs.Count - 1);
        }

        if (expected == ScopeKind.Transform)
        {
            // The group of a transform may be shared with the transforms around it, and is ended, or not written at all, by the group writer.
            _groups.PopTransform();
        }
        else
        {
            for (int group = 0; group < scope.Groups; group++)
            {
                _ = _body.EndElement();
            }
        }
    }

    // FR-SVG-020, FR-SVG-021, FR-SVG-024, FR-SVG-027 to FR-SVG-031, SR-SVG-004: <rect> or <path> with fill, fill-opacity and fill-rule.
    private void FillPath(FillPathView fill, int depth, CancellationToken ct)
    {
        DisplayList page = _page!;
        Path path = page.Resources[fill.Path];
        if (!path.IsEmpty && TryResolvePaint(page.Resources[fill.Paint], path, "A fill", depth, ct, out ResolvedPaint paint))
        {
            FillPath(path, fill.FillRule, paint, ct);
        }
    }

    private void FillPath(Path path, FillRule rule, in ResolvedPaint paint, CancellationToken ct)
    {
        if (paint.Rendered is not null || (paint.Clipped is not null && !DrawClipped(paint.Clipped, path, path, rule)))
        {
            // FR-SVG-029, FR-SVG-030: a fill-only island.
            RenderFill(path, rule, paint.Rendered ?? paint.Clipped!, ct);
            return;
        }

        if (paint.Clipped is not null)
        {
            return;
        }

        WriteFilledPath(path, rule, paint);
    }

    // The element of a filled path; the rule is written after the paint, as SR-SVG-004 lists it.
    private void WriteFilledPath(Path path, FillRule rule, ResolvedPaint paint)
    {
        string? ruleValue = SvgPathData.FillRuleValue(rule);
        _groups.Flush();
        if (!SvgPathData.StartShape(_body, path, FillRule.NonZero))
        {
            return;
        }

        paint.WriteFill(_body);
        if (ruleValue is not null)
        {
            _ = _body.Attribute(SvgPathData.FillRuleAttribute, ruleValue);
        }

        _ = _body.EndElement();
    }

    // FR-SVG-024 to FR-SVG-026, SR-SVG-004, SR-SVG-010: the stroke as attributes, or as its outline when SVG would cap the dashes differently.
    private void StrokePath(StrokePathView stroke, int depth, CancellationToken ct)
    {
        DisplayList page = _page!;
        Path path = page.Resources[stroke.Path];
        StrokeStyle style = page.Resources[stroke.Stroke];
        if (!path.IsEmpty && TryResolvePaint(page.Resources[stroke.Paint], path, "A stroke", depth, ct, out ResolvedPaint paint))
        {
            StrokePath(path, style, page.Resources[stroke.Paint], paint, ct);
        }
    }

    private void StrokePath(Path path, StrokeStyle style, Paint source, in ResolvedPaint paint, CancellationToken ct)
    {
        if (paint.Rendered is not null)
        {
            RenderStroke(path, style, paint.Rendered, ct);
            return;
        }

        if (paint.Clipped is not null)
        {
            // FR-SVG-029, SR-SVG-012: content drawn through a clip can only be cut by a shape, so the stroke is its outline (the nonzero rule). A hairline has no outline in the space of the path.
            if (!SvgStrokeWriter.TryCreateOutline(path, style, _groups.CurrentTransform, Visible(), out Path stroked, out _)
                || (!stroked.IsEmpty && !DrawClipped(paint.Clipped, stroked, path, FillRule.NonZero)))
            {
                RenderStroke(path, style, paint.Clipped, ct);
            }

            return;
        }

        if (SvgStrokeWriter.NeedsOutline(style))
        {
            if (SvgStrokeWriter.TryCreateOutline(path, style, _groups.CurrentTransform, Visible(), out Path outline, out bool isTooFine))
            {
                if (!outline.IsEmpty)
                {
                    WriteFilledPath(outline, FillRule.NonZero, paint);
                }

                return;
            }

            if (isTooFine)
            {
                RenderStroke(path, style, source, ct);
                return;
            }
        }

        _groups.Flush();
        if (!SvgPathData.StartShape(_body, path, FillRule.NonZero, strokeOrder: style.IsDashed))
        {
            return;
        }

        _ = _body.Attribute(SvgPaintWriter.FillAttribute, "none");
        paint.WriteStroke(_body);
        SvgStrokeWriter.WriteAttributes(_body, style, _hairlineWidth);
        _ = _body.EndElement();
    }

    // FR-SVG-060 to FR-SVG-072: a glyph run as text, or as outlines with invisible text over them.
    private void DrawGlyphRun(DrawGlyphRunView view, int depth, CancellationToken ct)
    {
        if (_services.Text is not { } writer)
        {
            throw NotYet("A glyph run", "a text writer");
        }

        DisplayList page = _page!;
        if (page.Resources[view.GlyphRun] is not GlyphRun run || run.GlyphCount == 0)
        {
            return;
        }

        // A run without paints is the searchable layer over glyphs that are drawn another way, such as color glyphs (FR-SVG-070).
        if (view.FillPaint is null && view.Stroke is null)
        {
            EndOutlined(writer, run, _accessibility);
            return;
        }

        Path? outline = null;
        ResolvedPaint fill = default;
        ResolvedPaint stroke = default;
        bool fills = view.FillPaint is { } fillPaint && Resolve(fillPaint, "Text", out fill);
        bool strokes = view.Stroke is not null && view.StrokePaint is { } strokePaint && Resolve(strokePaint, "A text outline", out stroke);
        if (!fills && !strokes)
        {
            return;
        }

        StrokeStyle? style = strokes ? page.Resources[view.Stroke!.Value] : null;
        bool bold = run.SyntheticStyle.IsBold;

        // What <text> cannot show as the display list means it: content cut to the glyphs, a stroke that is an outline, a paint in a skewed space, and an emboldened run whose
        // extra stroke would show through a translucent fill or meet another stroke.
        bool direct = fill is { Clipped: null, Rendered: null }
            && stroke.Rendered is null
            && stroke.Clipped is null
            && !(style is not null && SvgStrokeWriter.NeedsOutline(style))
            && !(run.SyntheticStyle.IsOblique && (fill.ReferenceId is not null || strokes))
            && !(bold && (strokes || fill.ReferenceId is not null || SvgPaintWriter.FormatOpacity(fill.Color) != "1"));
        SvgTextPlan? plan = direct ? writer.Plan(run) : null;
        if (plan is not null && _lineTexts is null)
        {
            _groups.Flush();
            writer.Write(_body, run, plan, WritePaint, bold ? fill.Color : null, _runs.Count > 0 ? WriteSpan : null);
            return;
        }

        if (fills && !strokes && !bold && fill is { Clipped: null, ReferenceId: null, Rendered: null })
        {
            _groups.Flush();
            writer.Outlines.Write(_body, run, fill.Color);
        }
        else if (!Outline().IsEmpty)
        {
            if (fills)
            {
                FillPath(Outline(), FillRule.NonZero, fill, ct);
            }

            if (strokes)
            {
                StrokePath(Outline(), style!, page.Resources[view.StrokePaint!.Value], stroke, ct);
            }
        }

        EndOutlined(writer, run, _accessibility || plan is not null);

        Path Outline()
        {
            return outline ??= GlyphRunGeometry.GetOutline(run);
        }

        bool Resolve(PaintId id, string use, out ResolvedPaint resolved)
        {
            Paint paint = page.Resources[id];
            return TryResolvePaint(paint, paint.Kind is PaintKind.Solid or PaintKind.LinearGradient or PaintKind.Pattern ? Path.Empty : Outline(), use, depth, ct, out resolved);
        }

        void WritePaint(SvgPageBuffer body)
        {
            if (fills)
            {
                fill.WriteFill(body);
            }
            else
            {
                _ = body.Attribute(SvgPaintWriter.FillAttribute, "none");
            }

            if (style is not null)
            {
                stroke.WriteStroke(body);
                SvgStrokeWriter.WriteAttributes(body, style, _hairlineWidth);
            }
        }
    }

    // Writes the invisible text over a run, or keeps it for the end of the line.
    private void EndOutlined(SvgTextWriter writer, GlyphRun run, bool overlay)
    {
        if (_lineTexts is not { } texts)
        {
            _groups.Flush();
            writer.EndOutlined(_body, run, overlay);
            return;
        }

        writer.EndOutlined(_body, run, overlay: false);
        if (overlay)
        {
            texts.Add((run, _groups.CurrentTransform));
        }
    }

    // FR-SVG-086: the marker of a run around its glyph runs names the target of OnTextSpan.
    private void NoteRun(string marker)
    {
        if (_services.OnTextSpan is not null && ElementRef.TryParse(marker, out ElementRef? reference) && reference.Range is null && reference.Steps[^1].Kind == RefStepKind.Run)
        {
            _runs.Add(reference);
            _scopes[^1] = _scopes[^1] with { IsRun = true };
        }
    }

    // The ID, class and data attributes that OnTextSpan gives the <tspan> of a run.
    private void WriteSpan(SvgPageBuffer body)
    {
        ElementRef reference = _runs[^1];
        var span = new SvgShapeGroup(reference, string.Empty);
        _services.OnTextSpan!(span);
        if (span.IdAssigned)
        {
            string id = Claim(span.Id, out bool collided);
            if (collided)
            {
                ReportCollision(reference);
            }

            _ = body.Attribute("id", id);
        }

        foreach (KeyValuePair<string, string> attribute in span.Attributes)
        {
            _ = body.Attribute(attribute.Key, attribute.Value);
        }
    }

    // Decides how a paint is written. Returns false when it draws nothing: a color or gradient that is invisible, or a paint that cannot be inverted (FR-DLS-037).
    // The path is the geometry that the paint paints, whose bounds the alignment of an image paint refers to.
    private bool TryResolvePaint(Paint paint, Path path, string use, int depth, CancellationToken ct, out ResolvedPaint resolved)
    {
        resolved = default;
        switch (paint.Kind)
        {
            case PaintKind.Solid:
                {
                    ColorF color = ((SolidPaint)paint).Color;
                    resolved = new ResolvedPaint(color, null, null);
                    return SvgPaintWriter.IsVisible(color);
                }

            case PaintKind.LinearGradient:
            case PaintKind.RadialGradient:
                {
                    if (!PaintSpace.TryCompute(paint, _groups.CurrentTransform, out _))
                    {
                        return false;
                    }

                    SvgGradientPlan plan = SvgGradientWriter.Plan(paint, _profile);
                    switch (plan.Outcome)
                    {
                        case SvgGradientOutcome.Nothing:
                            return false;
                        case SvgGradientOutcome.Solid:
                            resolved = new ResolvedPaint(plan.Color, null, null);
                            return true;
                        case SvgGradientOutcome.Island:
                            return Rendered(paint, use, out resolved);
                        default:
                            resolved = new ResolvedPaint(default, SvgGradientWriter.Define(_definitions, _body.CoordinateDecimals, paint, _profile), null);
                            return true;
                    }
                }

            case PaintKind.RectGradient:
                {
                    // FR-SVG-029: clipped wedges, or a fill-only island when SplitRectGradients is off.
                    var rect = (RectGradientPaint)paint;
                    if (!PaintSpace.TryCompute(paint, _groups.CurrentTransform, out _))
                    {
                        return false;
                    }

                    SvgRectGradientPlan plan = SvgRectGradientWriter.Plan(rect, _splitRectGradients);
                    switch (plan.Outcome)
                    {
                        case SvgRectGradientOutcome.Nothing:
                            return false;
                        case SvgRectGradientOutcome.Solid:
                            resolved = new ResolvedPaint(plan.Color, null, null);
                            return true;
                        case SvgRectGradientOutcome.Island:
                            return Rendered(paint, use, out resolved);
                        default:
                            resolved = new ResolvedPaint(default, null, rect);
                            return true;
                    }
                }

            case PaintKind.ShapeGradient:
                {
                    // FR-SVG-030: a fill-only raster island clipped to the path, unless the stops make it one color or nothing.
                    var shape = (ShapeGradientPaint)paint;
                    if (!PaintSpace.TryCompute(paint, _groups.CurrentTransform, out _))
                    {
                        return false;
                    }

                    if (SvgGradientWriter.PlanStops(shape.Stops) is not { } plan)
                    {
                        return Rendered(paint, use, out resolved);
                    }

                    if (plan.Outcome == SvgGradientOutcome.Nothing)
                    {
                        return false;
                    }

                    resolved = new ResolvedPaint(plan.Color, null, null);
                    return true;
                }

            case PaintKind.Pattern:
                {
                    // FR-SVG-031: a user-space pattern whose tile is the sub-list or the image.
                    if (!PaintSpace.TryCompute(paint, _groups.CurrentTransform, out _))
                    {
                        return false;
                    }

                    if (!SvgPatternWriter.IsWritable(SvgPatternWriter.GridOf((PatternPaint)paint), _body.CoordinateDecimals))
                    {
                        return Rendered(paint, use, out resolved, TooSmall);
                    }

                    string? id = DefinePattern((PatternPaint)paint, depth, ct);
                    resolved = new ResolvedPaint(default, id, null);
                    return id is not null;
                }

            case PaintKind.Image:
                {
                    var image = (ImagePaint)paint;
                    if (!PaintSpace.TryCompute(paint, _groups.CurrentTransform, out _))
                    {
                        return false;
                    }

                    if (image.TileMode == ImageTileMode.None)
                    {
                        // SR-SVG-012: a clipped image.
                        resolved = new ResolvedPaint(default, null, image);
                        return true;
                    }

                    if (TryCreateImageGrid(image, path, out SvgTileGrid grid) && !SvgPatternWriter.IsWritable(grid, _body.CoordinateDecimals))
                    {
                        return Rendered(paint, use, out resolved, TooSmall);
                    }

                    string? id = DefineImagePattern(image, path);
                    resolved = new ResolvedPaint(default, id, null);
                    return id is not null;
                }

            default:
                return Rendered(paint, use, out resolved);
        }
    }

    private bool Rendered(Paint paint, string use, out ResolvedPaint resolved, string? reason = null)
    {
        _ = RequireIslands(use + " with a " + paint.Kind + " paint " + (reason ?? "that " + _profile + " cannot draw"));
        resolved = new ResolvedPaint(default, null, null, paint);
        return true;
    }

    // FR-SVG-029, SR-SVG-012: content that only a clip can cut to a shape, drawn inside the clip of the painted area: the wedges of a rectangle gradient, the image of an untiled image paint.
    // `area` is what the clip cuts to (the path of a fill, the outline of a stroke); `geometry` is the path of the command, whose bounds an image paint aligns to.
    // Returns false, with nothing written, for wedges that need an island.
    private bool DrawClipped(Paint paint, Path area, Path geometry, FillRule rule)
    {
        if (paint is RectGradientPaint rect)
        {
            return SvgRectGradientWriter.WriteClipped(_groups, _body, _definitions, _profile, rect, area, rule);
        }

        var image = (ImagePaint)paint;
        DisplayList page = _page!;
        if (!TryCreateImageGrid(image, geometry, out SvgTileGrid grid))
        {
            return true;
        }

        _ = _groups.StartClip(area, rule);
        _imageWriter!(_body, page, image.Image, SvgPatternWriter.ImagePlacement(grid, image.Transform));
        _ = _body.EndElement();
        return true;
    }

    // The grid of an image paint over the bounds of the geometry it paints, in the space of the paint (FR-DLS-036, the fill box of the reference evaluator).
    private bool TryCreateImageGrid(ImagePaint paint, Path geometry, out SvgTileGrid grid)
    {
        grid = default;
        if (_imageWriter is null)
        {
            throw NotYet("An image paint", "an image writer");
        }

        if (!Affine.TryInvert(paint.Transform, out Matrix3x2 inverse))
        {
            return false;
        }

        return SvgPatternWriter.TryCreateGrid(paint, GetImage(paint.Image), Affine.TransformBounds(geometry.Bounds, inverse), out grid);
    }

    // FR-SVG-031, SR-SVG-012: the pattern of a tiled image paint; null when it paints nothing.
    private string? DefineImagePattern(ImagePaint paint, Path geometry)
    {
        if (!TryCreateImageGrid(paint, geometry, out SvgTileGrid grid))
        {
            return null;
        }

        return SvgPatternWriter.DefineImagePattern(_definitions, _body.CoordinateDecimals, _page!, paint.Image, grid, paint.TileMode, paint.Transform, _imageWriter!);
    }

    // FR-SVG-031: the pattern of a PatternPaint; null when the tile draws nothing. A sub-list tile is drawn by an emitter of its own into the pattern, with the definitions of the document.
    private string? DefinePattern(PatternPaint paint, int depth, CancellationToken ct)
    {
        DisplayList page = _page!;
        if (paint.TileImage is { } tileImage)
        {
            if (_imageWriter is null)
            {
                throw NotYet("A pattern paint with an image tile", "an image writer");
            }

            return SvgPatternWriter.DefineImagePattern(_definitions, _body.CoordinateDecimals, page, tileImage, SvgPatternWriter.GridOf(paint), ImageTileMode.Tile, paint.Transform, _imageWriter);
        }

        if (_tilePatterns.TryGetValue(paint, out string? known))
        {
            return known;
        }

        if (depth >= MaxSubListDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Sub-lists nest deeper than {MaxSubListDepth}."),
                nameof(paint));
        }

        // The tile is a page of its own: no accessibility groups, no shape callbacks, a fresh transform stack.
        SubListId tile = paint.TileSubList!.Value;
        var buffer = new SvgPageBuffer(_body.CoordinateDecimals);
        SvgTileGrid grid = SvgPatternWriter.GridOf(paint);
        var tileRegion = new SvgRegion(grid.OriginX, grid.OriginY, grid.OriginX + grid.TileWidth, grid.OriginY + grid.TileHeight);
        var emitter = new SvgPageEmitter(buffer, _definitions, accessibility: false, onShape: null, _diagnostics, _hairlineWidth, _events, _profile, _shared, splitRectGradients: _splitRectGradients, imageWriter: _givenImageWriter, visibleRegion: tileRegion, vectorMasks: _vectorMasks, services: _services, outerTransform: paint.Transform * ToPage);
        SvgOpenTilePattern open = SvgPatternWriter.BeginTilePattern(buffer, grid, paint.Transform);
        emitter.EmitSubList(page, tile, depth + 1, ct);
        string? id = SvgPatternWriter.EndTilePattern(_definitions, open);
        _tilePatterns.Add(paint, id);
        return id;
    }

    // The outline of a glyph run in the current space, which is the clip path of a glyph clip (FR-SVG-023).
    private Path GlyphClipOutline(GlyphRunId id)
    {
        if (_page!.Resources[id] is GlyphRun run)
        {
            return GlyphRunGeometry.GetOutline(run);
        }

        throw new ArgumentException(
            string.Create(CultureInfo.InvariantCulture, $"Glyph run {id.Index} of the display list is not a glyph run, so its outline cannot clip."),
            nameof(id));
    }

    private readonly record struct OpenScope(ScopeKind Kind, int Groups, bool IsRun = false);

    // A soft mask in a region of its layer's space: the same mask over another part of the space is another <mask>.
    private readonly record struct MaskKey(SoftMask Mask, SvgRegion Region);

    // A paint as it is written: a solid color, the ID of a gradient or pattern definition (a paint server, written as url(#id)), a paint that is drawn as content inside a clip of the painted area, or one
    // that is rendered.
    private readonly record struct ResolvedPaint(ColorF Color, string? ReferenceId, Paint? Clipped, Paint? Rendered = null)
    {
        public void WriteFill(SvgPageBuffer body)
        {
            if (ReferenceId is null)
            {
                SvgPaintWriter.WriteFill(body, Color);
            }
            else
            {
                SvgGradientWriter.WriteFill(body, ReferenceId);
            }
        }

        public void WriteStroke(SvgPageBuffer body)
        {
            if (ReferenceId is null)
            {
                SvgPaintWriter.WriteStroke(body, Color);
            }
            else
            {
                SvgGradientWriter.WriteStroke(body, ReferenceId);
            }
        }
    }
}
