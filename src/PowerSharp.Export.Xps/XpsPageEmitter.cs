// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Threading;
using System.Xml;
using PowerSharp.Export.Xps.Images;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps;

/// <summary>
/// Writes the command of a display list that draws something (<c>FillPath</c>, <c>StrokePath</c>, <c>DrawImage</c>, <c>DrawGlyphRun</c>) on behalf of
/// a <see cref="XpsPageEmitter"/>; the writers of the stories that own these commands plug in here (T28.06.01, T28.08.02), and a handler may also take over fills and strokes, which the emitter writes itself (T28.03.04).
/// </summary>
/// <param name="emitter">The emitter. A handler that writes markup calls <see cref="XpsPageEmitter.PrepareContent"/> first and then writes through <see cref="XpsPageEmitter.Page"/>.</param>
/// <param name="command">The command; one of the four opcodes above.</param>
/// <param name="page">The display list that holds the resources of the command.</param>
/// <param name="payloads">The payload tables of the command stream that holds the command (the page's, or those of an inlined sub-list).</param>
/// <returns><see langword="true"/> when the command was handled (also when it draws nothing); <see langword="false"/> to refuse it, which makes the emitter throw <see cref="NotSupportedException"/>.</returns>
internal delegate bool XpsContentHandler(XpsPageEmitter emitter, Command command, DisplayList page, CommandPayloads payloads);

/// <summary>
/// Translates one display list into the content of one FixedPage (spec 28 FR-XPS-021, FR-XPS-022, FR-XPS-029, FR-XPS-032, SR-XPS-010, SR-XPS-011,
/// SR-XPS-014, SR-XPS-023): it walks the commands in order and maps transforms and clips to nested <c>Canvas</c> elements of a
/// <see cref="FixedPageWriter"/>, inlines sub-lists and ignores structure tags, artifacts and element markers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Transforms (FR-XPS-021, SR-XPS-010, SR-XPS-023).</b> <c>PushTransform</c> opens a scope but writes nothing yet. The canvas is written when something is
/// written inside it (<see cref="PrepareContent"/>, which every writer of content calls first), and the transforms that were pushed in a row, with no clip between them
/// (tags, artifacts and element markers write nothing and do not separate them), become <em>one</em> canvas whose <c>RenderTransform</c> is their product: a point
/// goes through the innermost matrix first, so the pushes <c>A</c>, then <c>B</c> give <c>B × A</c>, in the row-vector convention that the display list and XPS share. The
/// product is formed in double precision from the single-precision entries and rounded once, to a millionth, when it is written
/// (<see cref="XpsNumberFormat.Matrix(double, double, double, double, double, double)"/>); a product that is written as the identity writes no canvas. A scope in which
/// nothing is written writes nothing. When a transform that belongs to a written canvas is popped, the canvas ends, because the content that follows lies in the space of
/// the transforms that remain; those are written again, as a canvas of their own, only if something is written inside them.
/// </para>
/// <para>
/// <b>Clips (FR-XPS-022, SR-XPS-011).</b> A <c>PushClip</c> is one canvas with <c>Clip</c> in the abbreviated geometry syntax with <c>F1</c> (non-zero) or <c>F0</c>
/// (even-odd), never combined with a <c>RenderTransform</c> in the same element, so that the order of the two does not depend on how a consumer reads an element that has
/// both. The path is in the space that surrounds the canvas, which is the space of the display-list scope. XPS has no switch for antialiasing a clip, so the flag is not used.
/// A clip whose path is empty shows nothing: the content inside it is skipped (no canvas is written and no content handler runs), while its scopes are still checked for balance.
/// <c>PushClipGlyphs</c> is a clip with the combined outline of the glyph run (<see cref="GlyphRunGeometry.GetOutline(GlyphRun)"/>) and the non-zero rule, as in the SVG
/// exporter; T28.06.04 owns glyph clips of color fonts and the <c>.notdef</c> glyph.
/// </para>
/// <para>
/// <b>Sub-lists (FR-XPS-029, SR-XPS-014).</b> <c>DrawList</c> is inlined: its matrix is a transform scope around the commands of the sub-list, which use the resources of the
/// page. With <c>ReuseSharedContent</c> (<see cref="XpsSharedContent"/>, T28.04.05) a sub-list that the document draws more than once is instead a rectangle filled with the <c>VisualBrush</c> of
/// the shared remote dictionary. Inlining expands a sub-list once per use, so the emitter refuses a page that expands to more than <see cref="MaxCommands"/> commands, and one whose sub-lists nest deeper than
/// <see cref="MaxSubListDepth"/>.
/// </para>
/// <para>
/// <b>Ignored (FR-XPS-032).</b> <c>BeginTag</c>/<c>EndTag</c>, <c>BeginArtifact</c>/<c>EndArtifact</c> and <c>BeginElement</c>/<c>EndElement</c> write nothing; text and
/// alternate text come from <c>UnicodeString</c> and the document structure part. Their scopes are checked for balance. A <c>Link</c> writes nothing until T28.09.01.
/// </para>
/// <para>
/// <b>Fills and strokes (FR-XPS-024, SR-XPS-013, SR-XPS-020).</b> A <c>FillPath</c> or <c>StrokePath</c> with a solid paint is one <c>Path</c> element (<see cref="XpsPathWriter"/>, <see cref="XpsStrokeWriter"/>)
/// inside the canvases that are pending; an empty path and a color that is transparent at 8 bits write nothing, not even a canvas. A page background that is visible is a <c>Path</c> that fills the page
/// rectangle, written first in the root canvas. A <see cref="XpsContentHandler"/> is asked first and may write the command itself.
/// </para>
/// <para>
/// <b>What is not written yet.</b> A command whose writer belongs to a later story throws <see cref="NotSupportedException"/> naming that story, so that the output is never
/// silently different from the display list (as the SVG and PDF emitters do), unless a <see cref="XpsContentHandler"/> writes it: fills and strokes with a shape gradient, a sweep gradient or a
/// radial gradient that XPS cannot express (a focal radius, or a focal point that is not inside the end circle: raster islands, T28.05.03), with an image paint (T28.04.04), a pattern of an image
/// when no image registry is given (T28.08.01), layers (T28.05.01), glyph runs (T28.06.01) and images (T28.08.02). Content that a clip with an empty path hides is skipped before that check.
/// </para>
/// <para>
/// <b>Brushes (FR-XPS-040 to FR-XPS-042, SR-XPS-013).</b> A solid paint is an attribute, and a linear or radial gradient the property element <c>Path.Fill</c> or <c>Path.Stroke</c>
/// with a gradient brush (<see cref="XpsBrushWriter"/>). A gradient that draws nothing (all stops transparent, a transform that cannot be inverted) writes nothing, and one that is a single color
/// (one stop, or an axis that is a point) is a solid fill. A rectangle gradient is clipped canvases with linear brushes and a focus fill (<see cref="XpsRectGradientWriter"/>, FR-XPS-043), and a
/// pattern a tiled <c>VisualBrush</c> or <c>ImageBrush</c> (<see cref="XpsPatternWriter"/>, FR-XPS-045). A gradient or pattern that the page uses more than once is an entry of
/// <c>FixedPage.Resources</c> (<see cref="XpsPageBrushResources"/>, FR-XPS-047) and a <c>{StaticResource}</c> reference.
/// </para>
/// <para>
/// The emitter writes into the root canvas of a page that <see cref="FixedPageWriter.Begin"/> started; ending the page with <see cref="FixedPageWriter.Complete"/> is left to
/// the caller. An instance writes one page and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class XpsPageEmitter
{
    /// <summary>The deepest nesting of scopes (of the page and the sub-lists inlined into it together) that the emitter accepts.</summary>
    public const int MaxScopeDepth = 4096;

    /// <summary>The deepest chain of sub-lists that is inlined; the display-list builder allows 32 by default.</summary>
    public const int MaxSubListDepth = 64;

    /// <summary>The most commands that one page may expand to, the commands of every inlined use of a sub-list included.</summary>
    public const int MaxCommands = 16_777_216;

    private const string IdentityMatrix = "1,0,0,1,0,0";

    private readonly FixedPageWriter _page;
    private readonly XpsContentHandler? _content;
    private readonly int _maxCommands;
    private readonly XpsPageBrushResources? _resources;
    private readonly XpsImageSourceResolver? _images;
    private readonly XpsSharedContent? _shared;

    private readonly List<ScopeKind> _scopes = [];

    // The open transforms and clips that change what is drawn, outermost first.
    private readonly List<Entry> _entries = [];

    // The canvases that are open for the entries, in order. Group k covers the entries from the end of group k-1 up to its End (exclusive); the entries from the end of the
    // last group on are pending: pushed, and not written yet.
    private readonly List<Group> _groups = [];

    private DisplayList? _display;
    private int _hiddenClips;
    private long _commandCount;

    // The depth of the command stream that is being written: 0 for the page, one more for each sub-list inlined into it.
    private int _depth;

    // The opacity of a layer around one element with one brush, which goes into that brush (FR-XPS-050).
    private float _alpha = 1f;

    // Set while the text of a raster island is written over it: only glyph runs, transparent.
    private bool _textOnly;

    /// <summary>Creates an emitter.</summary>
    /// <param name="page">The writer of the FixedPage part, just begun: only its root canvas is open.</param>
    /// <param name="content">The writer of the commands that draw something, or <see langword="null"/> to refuse them until their stories land.</param>
    /// <param name="maxCommands">The most commands that the page may expand to; <see cref="MaxCommands"/> unless a test needs a lower bound.</param>
    /// <param name="resources">
    /// The brushes that the page keeps in <c>FixedPage.Resources</c> (<see cref="XpsPageBrushResources.Scan"/>, FR-XPS-047); the page writer wrote them already (<see cref="XpsPageBrushResources.Write"/>). <see langword="null"/> writes every brush where it is used.
    /// </param>
    /// <param name="images">The resolver of the image parts of image tiles of patterns (the seam of T28.08.01), or <see langword="null"/> to refuse them.</param>
    /// <param name="shared">The shared content of the document with <c>ReuseSharedContent</c> (<see cref="XpsSharedContent"/>, FR-XPS-029), or <see langword="null"/> to inline every sub-list.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Content was written to <paramref name="page"/> already (more than the root canvas is open).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCommands"/> is below 1.</exception>
    public XpsPageEmitter(
        FixedPageWriter page,
        XpsContentHandler? content = null,
        int maxCommands = MaxCommands,
        XpsPageBrushResources? resources = null,
        XpsImageSourceResolver? images = null,
        XpsSharedContent? shared = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCommands, 1);
        if (page.OpenCanvases != 1)
        {
            throw new ArgumentException("The page writer holds only its root canvas.", nameof(page));
        }

        _page = page;
        _content = content;
        _maxCommands = maxCommands;
        _resources = resources;
        _images = images;
        _shared = shared;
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

    /// <summary>Gets or sets the export that the emitter writes for: images, glyph runs, layers and raster islands need it.</summary>
    public XpsRendition? Rendition { get; set; }

    /// <summary>Gets a value that tells whether only the transparent text of a raster island is being written.</summary>
    public bool IsTextOnly => _textOnly;

    /// <summary>Gets the opacity that the brush of the current element takes over from its layer.</summary>
    public float Alpha => _alpha;

    /// <summary>Gives a color the opacity that the current element takes over from its layer.</summary>
    public ColorF Tint(ColorF color)
    {
        return _alpha >= 1f ? color : new ColorF(color.R, color.G, color.B, color.A * _alpha);
    }

    /// <summary>Gets the writer of the page, for a <see cref="XpsContentHandler"/>: the canvases that the display-list scopes need are open once <see cref="PrepareContent"/> returned.</summary>
    public FixedPageWriter Page => _page;

    /// <summary>Gets the transform from the current space to the page (in points): the product of the open transform scopes, written or not; the identity when there are none.</summary>
    public Matrix3x2 CurrentTransform => _entries.Count == 0 ? Matrix3x2.Identity : _entries[^1].Product;

    /// <summary>Gets a value that tells whether a clip with an empty path is open, so that everything drawn now is invisible.</summary>
    public bool IsHidden => _hiddenClips > 0;

    /// <summary>Writes the page: the commands in order, inside the root canvas.</summary>
    /// <param name="page">The page.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The page size is not positive, the scopes of the commands are not balanced, sub-lists nest too deep or expand to too many commands, or a value is too large to write.</exception>
    /// <exception cref="NotSupportedException">The page uses a construct whose writer belongs to a later story (see the remarks of the class).</exception>
    /// <exception cref="InvalidOperationException">The emitter has written a page already.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void EmitPage(DisplayList page, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_display is not null)
        {
            throw new InvalidOperationException("A page emitter writes one page.");
        }

        if (!(page.PageSize.Width > 0f && page.PageSize.Height > 0f))
        {
            throw new ArgumentException("An XPS page needs a positive width and height.", nameof(page));
        }

        _display = page;
        if (page.Background is { } background)
        {
            // FR-XPS-024: the background is a fill of the page rectangle, written first, in the root canvas, where no transform or clip is pending.
            _ = XpsPathWriter.WriteRectangle(_page, page.PageSize.Width, page.PageSize.Height, background);
        }

        EmitCommands(page.Commands, page.Payloads, 0, ct);
    }

    /// <summary>
    /// Writes the canvases of the transforms and clips that are pending, so that markup written next lies inside them. Call it before writing anything that belongs to the
    /// current scopes (a path, an image, glyphs).
    /// </summary>
    /// <exception cref="InvalidOperationException">A clip with an empty path is open: nothing is visible then, and content is not written (check <see cref="IsHidden"/>).</exception>
    public void PrepareContent()
    {
        if (_hiddenClips > 0)
        {
            throw new InvalidOperationException("A clip with an empty path hides the content; do not write it.");
        }

        int index = _groups.Count == 0 ? 0 : _groups[^1].End;
        int end = _entries.Count;
        while (index < end)
        {
            if (_entries[index].IsClip)
            {
                Entry barrier = _entries[index];
                bool wrote = barrier.Geometry is not null || barrier.Opacity < 1f || barrier.Mask is not null;
                if (wrote)
                {
                    _page.StartCanvas(clip: barrier.Geometry, opacity: Math.Clamp(barrier.Opacity, 0f, 1f));
                    barrier.Mask?.Invoke();
                }

                _groups.Add(new Group(index + 1, wrote));
                index++;
                continue;
            }

            int runEnd = index;
            while (runEnd < end && !_entries[runEnd].IsClip)
            {
                runEnd++;
            }

            string? transform = FormatProduct(index, runEnd);
            if (transform is not null)
            {
                _page.StartCanvas(transform: transform);
            }

            _groups.Add(new Group(runEnd, Wrote: transform is not null));
            index = runEnd;
        }
    }

    private static NotSupportedException NotYet(string construct, string owner)
    {
        return new NotSupportedException(construct + " cannot be written to XPS yet; it needs " + owner + ".");
    }

    private static void RequireFinite(Matrix3x2 transform)
    {
        if (!(float.IsFinite(transform.M11) && float.IsFinite(transform.M12) && float.IsFinite(transform.M21)
            && float.IsFinite(transform.M22) && float.IsFinite(transform.M31) && float.IsFinite(transform.M32)))
        {
            throw new ArgumentOutOfRangeException(nameof(transform), "A transform has finite entries.");
        }
    }

    // The value of the RenderTransform of the entries [from, to), all transforms: the product, in double precision, of p x entries[to - 1] x ... x entries[from]; null
    // when it is written as the identity, which a canvas leaves out.
    private string? FormatProduct(int from, int to)
    {
        Matrix3x2 first = _entries[from].Matrix;
        double a = first.M11, b = first.M12, c = first.M21, d = first.M22, e = first.M31, f = first.M32;
        for (int i = from + 1; i < to; i++)
        {
            // new = inner x outer: the entries of the inner matrix are rows applied first.
            Matrix3x2 inner = _entries[i].Matrix;
            double na = (inner.M11 * a) + (inner.M12 * c);
            double nb = (inner.M11 * b) + (inner.M12 * d);
            double nc = (inner.M21 * a) + (inner.M22 * c);
            double nd = (inner.M21 * b) + (inner.M22 * d);
            double ne = (inner.M31 * a) + (inner.M32 * c) + e;
            double nf = (inner.M31 * b) + (inner.M32 * d) + f;
            a = na;
            b = nb;
            c = nc;
            d = nd;
            e = ne;
            f = nf;
        }

        string text = XpsNumberFormat.Matrix(a, b, c, d, e, f);
        return string.Equals(text, IdentityMatrix, StringComparison.Ordinal) ? null : text;
    }

    private void PushTransformEntry(Matrix3x2 transform)
    {
        RequireFinite(transform);
        Matrix3x2 product = _entries.Count == 0 ? transform : Matrix3x2.Multiply(transform, _entries[^1].Product);
        _entries.Add(new Entry(IsClip: false, transform, product, Geometry: null, Hides: false));
    }

    // A clip with a geometry, or with none (null) when its path is empty, which hides what is drawn inside.
    private void PushClipEntry(string? geometry)
    {
        _entries.Add(new Entry(IsClip: true, Matrix3x2.Identity, CurrentTransform, geometry, Hides: geometry is null));
        if (geometry is null)
        {
            _hiddenClips++;
        }
    }

    // Closes the innermost transform or clip entry and ends the canvas that it is part of, when that has been written.
    private void PopEntry()
    {
        int top = _entries.Count - 1;
        int written = _groups.Count == 0 ? 0 : _groups[^1].End;
        if (top < written)
        {
            // The innermost canvas is the innermost element that is open, because every scope that was opened after it has been closed. The transforms that it
            // covered besides this one are pending again.
            Group group = _groups[^1];
            _groups.RemoveAt(_groups.Count - 1);
            if (group.Wrote)
            {
                _page.EndCanvas();
            }
        }

        if (_entries[top].Alpha is { } outer)
        {
            _alpha = outer;
        }

        if (_entries[top].Hides)
        {
            _hiddenClips--;
        }

        _entries.RemoveAt(top);
    }

    private void EmitCommands(ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth, CancellationToken ct)
    {
        DisplayList display = _display!;
        int scopesAtStart = _scopes.Count;
        int outerDepth = _depth;
        _depth = depth;
        for (int index = 0; index < commands.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            if (++_commandCount > _maxCommands)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The page expands to more than {_maxCommands} commands once its sub-lists are inlined."),
                    nameof(commands));
            }

            Command command = commands[index];

            // FR-XPS-052 to FR-XPS-054: content without a vector form is replaced by a raster island, its whole scope at once.
            if (depth == 0 && !_textOnly && _hiddenClips == 0 && Rendition is { } rendition
                && XpsRasterIslandWriter.Needs(rendition, display, command, payloads, depth))
            {
                int last = command.Opcode == Opcode.PushLayer ? Closing(commands, index) : index;
                XpsRasterIslandWriter.Write(rendition, this, display, index, last, OutermostEnd(commands, index), ct);
                index = last;
                continue;
            }

            switch (command.Opcode)
            {
                case Opcode.BeginTag:
                    // FR-XPS-032: structure tags are ignored.
                    Open(ScopeKind.Tag);
                    break;
                case Opcode.EndTag:
                    Close(ScopeKind.Tag, command, index, scopesAtStart);
                    break;
                case Opcode.BeginArtifact:
                    Open(ScopeKind.Artifact);
                    break;
                case Opcode.EndArtifact:
                    Close(ScopeKind.Artifact, command, index, scopesAtStart);
                    break;
                case Opcode.BeginElement:
                    Open(ScopeKind.Element);
                    break;
                case Opcode.EndElement:
                    Close(ScopeKind.Element, command, index, scopesAtStart);
                    break;
                case Opcode.Link:
                    // FR-XPS-090: the navigation path comes with T28.09.01; until then a link draws nothing.
                    break;
                case Opcode.PushTransform:
                    Open(ScopeKind.Transform);
                    PushTransformEntry(command.AsPushTransform(payloads).Transform);
                    break;
                case Opcode.PopTransform:
                    Close(ScopeKind.Transform, command, index, scopesAtStart);
                    PopEntry();
                    break;
                case Opcode.PushClip:
                    {
                        PushClipView clip = command.AsPushClip();
                        Open(ScopeKind.Clip);
                        PushClipEntry(ClipGeometry(display.Resources[clip.Path], clip.FillRule));
                        break;
                    }

                case Opcode.PushClipGlyphs:
                    Open(ScopeKind.Clip);
                    PushClipEntry(ClipGeometry(GlyphClipOutline(display, command.AsPushClipGlyphs().GlyphRun), FillRule.NonZero));
                    break;
                case Opcode.PopClip:
                    Close(ScopeKind.Clip, command, index, scopesAtStart);
                    PopEntry();
                    break;
                case Opcode.PushLayer:
                    if (Rendition is null)
                    {
                        throw NotYet("A layer", "the opacity and group writer of T28.05.01, which needs the export that the page belongs to");
                    }

                    Open(ScopeKind.Layer);
                    PushLayerEntry(command.AsPushLayer(payloads).Parameters, !_textOnly && HasSingleBrush(commands, index, payloads));
                    break;
                case Opcode.PopLayer:
                    Close(ScopeKind.Layer, command, index, scopesAtStart);
                    PopEntry();
                    break;
                case Opcode.FillPath:
                    Draw(command, payloads, "A fill", string.Empty);
                    break;
                case Opcode.StrokePath:
                    Draw(command, payloads, "A stroke", string.Empty);
                    break;
                case Opcode.DrawImage:
                    Draw(command, payloads, "An image", "the image writer of T28.08.02");
                    break;
                case Opcode.DrawGlyphRun:
                    Draw(command, payloads, "A glyph run", "the Glyphs writer of T28.06.01");
                    break;
                case Opcode.DrawList:
                    DrawList(command.AsDrawList(payloads), depth, ct);
                    break;
                default:
                    throw new ArgumentException(
                        string.Create(CultureInfo.InvariantCulture, $"Command {index} has the undefined opcode {(byte)command.Opcode}."),
                        nameof(commands));
            }
        }

        _depth = outerDepth;
        if (_scopes.Count != scopesAtStart)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: a {_scopes[^1]} scope is still open at the end of its command stream."),
                nameof(commands));
        }
    }

    // The command that closes the scope that the command at an index opens.
    private static int Closing(ReadOnlySpan<Command> commands, int open)
    {
        int depth = 0;
        for (int i = open; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement)
            {
                depth++;
            }
            else if (opcode is Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement && --depth == 0)
            {
                return i;
            }
        }

        throw new ArgumentException("The display list is not balanced.", nameof(commands));
    }

    // The command that closes the outermost scope that is open around an index; -1 when none is.
    private static int OutermostEnd(ReadOnlySpan<Command> commands, int index)
    {
        var open = new Stack<int>();
        for (int i = 0; i < index; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement)
            {
                open.Push(i);
            }
            else if (opcode is Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement)
            {
                _ = open.Pop();
            }
        }

        int outer = -1;
        foreach (int i in open)
        {
            outer = i;
        }

        return outer < 0 ? -1 : Closing(commands, outer);
    }

    // FR-XPS-050: whether a layer holds one element that one brush paints: a solid fill or stroke, an image, or a plain glyph run.
    private bool HasSingleBrush(ReadOnlySpan<Command> commands, int open, CommandPayloads payloads)
    {
        DisplayList display = _display!;
        int end = Closing(commands, open);
        int drawn = 0;
        for (int i = open + 1; i < end; i++)
        {
            Command command = commands[i];
            bool single;
            switch (command.Opcode)
            {
                case Opcode.BeginTag or Opcode.EndTag or Opcode.BeginArtifact or Opcode.EndArtifact or Opcode.BeginElement or Opcode.EndElement
                    or Opcode.PushTransform or Opcode.PopTransform or Opcode.PushClip or Opcode.PopClip or Opcode.Link:
                    continue;
                case Opcode.FillPath:
                    single = display.Resources[command.AsFillPath().Paint].Kind == PaintKind.Solid;
                    break;
                case Opcode.StrokePath:
                    single = display.Resources[command.AsStrokePath().Paint].Kind == PaintKind.Solid;
                    break;
                case Opcode.DrawImage:
                    single = display.Resources[command.AsDrawImage(payloads).Image] is ImageResource { IsVector: false };
                    break;
                case Opcode.DrawGlyphRun:
                    DrawGlyphRunView view = command.AsDrawGlyphRun(payloads);
                    single = !view.HasStroke && view.FillPaint is { } fill && display.Resources[fill].Kind == PaintKind.Solid
                        && display.Resources[view.GlyphRun] is GlyphRun { SyntheticStyle.IsNone: true, Orientation: GlyphOrientation.Horizontal };
                    break;
                default:
                    return false;
            }

            if (!single || ++drawn > 1)
            {
                return false;
            }
        }

        return drawn == 1;
    }

    // FR-XPS-051, FR-XPS-052: a layer of Normal blend is a canvas with group opacity, its mask a VisualBrush or a gradient brush.
    private void PushLayerEntry(LayerParams layer, bool singleBrush)
    {
        if (_textOnly)
        {
            _entries.Add(new Entry(IsClip: true, Matrix3x2.Identity, CurrentTransform, Geometry: null, Hides: false));
            return;
        }

        string? clip = null;
        bool hides = layer.Opacity <= 0f;
        if (layer.ClipPathId is { } id)
        {
            clip = ClipGeometry(_display!.Resources[id], FillRule.NonZero);
            hides |= clip is null;
        }

        if (singleBrush && !hides && clip is null && layer.Mask is null)
        {
            _entries.Add(new Entry(IsClip: true, Matrix3x2.Identity, CurrentTransform, Geometry: null, Hides: false, Alpha: _alpha));
            _alpha *= Math.Clamp(layer.Opacity, 0f, 1f);
            return;
        }

        Action? mask = layer.Mask is { } soft && !hides ? MaskWriter(soft) : null;
        _entries.Add(new Entry(IsClip: true, Matrix3x2.Identity, CurrentTransform, clip, hides, layer.Opacity, mask));
        if (hides)
        {
            _hiddenClips++;
        }
    }

    private Action? MaskWriter(SoftMask mask)
    {
        DisplayList display = _display!;
        if (!Matrix3x2.Invert(CurrentTransform, out Matrix3x2 inverse))
        {
            return null;
        }

        // The mask covers the page, expressed in the space of the layer.
        RectangleF area = Affine(new RectangleF(0f, 0f, display.PageSize.Width, display.PageSize.Height), inverse);
        int depth = _depth + 1;
        return () =>
        {
            XmlWriter xml = _page.Xml;
            string ns = _page.Namespace;
            xml.WriteStartElement("Canvas.OpacityMask", ns);
            if (mask.Kind == SoftMaskKind.Luminosity && XpsOpacityWriter.TryLuminosity(display, mask, out (Paint Paint, FillPathView Fill) converted))
            {
                // The gradient as alpha, over the path that the mask fills.
                xml.WriteStartElement("VisualBrush", ns);
                WriteMaskAttributes(xml, area);
                xml.WriteStartElement("VisualBrush.Visual", ns);
                var fragment = FixedPageWriter.CreateFragment(xml, ns);
                fragment.StartCanvas();
                Path path = display.Resources[converted.Fill.Path];
                if (XpsBrushWriter.Plan(converted.Paint).Outcome == XpsBrushOutcome.Gradient)
                {
                    _ = XpsPathWriter.WriteFill(fragment, path, converted.Fill.FillRule, XpsBrushWriter.Prepare(converted.Paint)!);
                }
                else
                {
                    _ = XpsPathWriter.WriteFill(fragment, path, converted.Fill.FillRule, XpsBrushWriter.Plan(converted.Paint).Color);
                }

                fragment.EndCanvas();
            }
            else
            {
                xml.WriteStartElement("VisualBrush", ns);
                WriteMaskAttributes(xml, area);
                xml.WriteStartElement("VisualBrush.Visual", ns);
                WriteTile(xml, ns, mask.SubList, depth);
            }

            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        };
    }

    private static void WriteMaskAttributes(XmlWriter xml, RectangleF area)
    {
        string box = string.Create(
            CultureInfo.InvariantCulture,
            $"{XpsNumberFormat.Coordinate(area.X)},{XpsNumberFormat.Coordinate(area.Y)},{XpsNumberFormat.Coordinate(area.Width)},{XpsNumberFormat.Coordinate(area.Height)}");
        xml.WriteAttributeString("Viewbox", box);
        xml.WriteAttributeString("ViewboxUnits", "Absolute");
        xml.WriteAttributeString("Viewport", box);
        xml.WriteAttributeString("ViewportUnits", "Absolute");
    }

    private static RectangleF Affine(RectangleF area, Matrix3x2 m)
    {
        var a = Vector2.Transform(new Vector2(area.Left, area.Top), m);
        var b = Vector2.Transform(new Vector2(area.Right, area.Top), m);
        var c = Vector2.Transform(new Vector2(area.Right, area.Bottom), m);
        var d = Vector2.Transform(new Vector2(area.Left, area.Bottom), m);
        var low = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        var high = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        return new RectangleF(low.X, low.Y, high.X - low.X, high.Y - low.Y);
    }

    /// <summary>Writes the glyph runs of a range of commands as transparent text (FR-XPS-057); the range is balanced.</summary>
    internal void EmitTextOnly(int first, int count, CancellationToken ct)
    {
        DisplayList display = _display!;
        _textOnly = true;
        try
        {
            EmitCommands(display.Commands.Slice(first, count), display.Payloads, 0, ct);
        }
        finally
        {
            _textOnly = false;
        }
    }

    /// <summary>Fills a path with a paint of the page, for a writer that draws outlines.</summary>
    internal void FillShape(Path path, FillRule rule, Paint paint)
    {
        Fill(path, rule, paint);
    }

    /// <summary>Strokes a path with a paint of the page, for a writer that draws outlines.</summary>
    internal void StrokeShape(Path path, StrokeStyle style, Paint paint)
    {
        Stroke(path, style, paint);
    }

    /// <summary>Fills a path that lies in a space of its own: a canvas with the transform around it.</summary>
    internal void FillTransformed(Path path, Matrix3x2 transform, Paint paint)
    {
        if (_hiddenClips > 0)
        {
            return;
        }

        Open(ScopeKind.Transform);
        PushTransformEntry(transform);
        Fill(path, FillRule.NonZero, paint);
        _scopes.RemoveAt(_scopes.Count - 1);
        PopEntry();
    }

    /// <summary>Gets the brush element of a gradient or pattern paint.</summary>
    internal bool TryGetBrush(Paint paint, [NotNullWhen(true)] out IXpsBrush? brush)
    {
        brush = null;
        if (RoutePaint(paint, "A glyph run").Kind != Route.Brush || paint.Kind == PaintKind.Image)
        {
            return false;
        }

        brush = BrushOf(paint);
        return true;
    }

    /// <summary>Writes a sub-list under a transform, clipped to a rectangle of its space: a vector image.</summary>
    internal void EmitClipped(DisplayList display, SubListId id, Matrix3x2 transform, RectangleF clip, float opacity)
    {
        SubList subList = display.Resources.SubLists[id];
        int depth = _depth + 1;
        Open(ScopeKind.Transform);
        PushTransformEntry(transform);
        Open(ScopeKind.Clip);
        PushClipEntry(ClipGeometry(Rectangle(clip), FillRule.NonZero));
        _entries[^1] = _entries[^1] with { Opacity = opacity };
        EmitCommands(subList.Commands, subList.Payloads, depth, default);
        _scopes.RemoveAt(_scopes.Count - 1);
        PopEntry();
        _scopes.RemoveAt(_scopes.Count - 1);
        PopEntry();
        _depth = depth - 1;
    }

    // The abbreviated geometry of a clip, or null for an empty path, which clips everything away.
    private static string? ClipGeometry(Path path, FillRule rule)
    {
        string geometry = XpsGeometryWriter.Write(path, rule);
        return geometry.Length == 0 ? null : geometry;
    }

    // The outline of a glyph run in the current space, which is the clip of a glyph clip (FR-XPS-076, SR-XPS-011).
    private static Path GlyphClipOutline(DisplayList display, GlyphRunId id)
    {
        if (display.Resources[id] is GlyphRun run)
        {
            return GlyphRunGeometry.GetOutline(run);
        }

        throw new ArgumentException(
            string.Create(CultureInfo.InvariantCulture, $"Glyph run {id.Index} of the display list is not a glyph run, so its outline cannot clip."),
            nameof(id));
    }

    // The commands that draw something: invisible inside a clip with an empty path, otherwise the handler's, otherwise refused.
    private void Draw(Command command, CommandPayloads payloads, string construct, string owner)
    {
        if (_hiddenClips > 0 || (_textOnly && command.Opcode != Opcode.DrawGlyphRun))
        {
            return;
        }

        if (_content is not null && _content(this, command, _display!, payloads))
        {
            return;
        }

        // FR-XPS-024: fills and strokes with a solid paint are written here; a handler may take them over.
        switch (command.Opcode)
        {
            case Opcode.FillPath:
                EmitFill(command.AsFillPath());
                return;
            case Opcode.StrokePath:
                EmitStroke(command.AsStrokePath());
                return;
            default:
                throw NotYet(construct, owner);
        }
    }

    // FR-XPS-024, SR-XPS-013: <Path Data="F1 ..." Fill="..."/>. An empty path and a transparent color draw nothing, so they write nothing, not even a canvas.
    private void EmitFill(FillPathView fill)
    {
        DisplayList display = _display!;
        Fill(display.Resources[fill.Path], fill.FillRule, display.Resources[fill.Paint]);
    }

    private void Fill(Path path, FillRule rule, Paint paint)
    {
        PaintRoute route = RoutePaint(paint, "A fill");
        if (path.IsEmpty || route.Kind == Route.Nothing)
        {
            return;
        }

        switch (route.Kind)
        {
            case Route.Solid:
                PrepareContent();
                _ = XpsPathWriter.WriteFill(_page, path, rule, Tint(route.Color));
                break;
            case Route.Wedges:
                {
                    // FR-XPS-043: clipped canvases; everything is formatted before the canvases that the scopes need are written.
                    XpsRectGradientMarkup? markup = XpsRectGradientWriter.Prepare((RectGradientPaint)paint, path, rule);
                    if (markup is not null)
                    {
                        PrepareContent();
                        markup.Write(_page);
                    }

                    break;
                }

            default:
                {
                    // The brush is formatted before the canvases are written, so that a value that cannot be written leaves no canvas behind.
                    IXpsBrush? brush = BrushFor(paint, path);
                    if (brush is not null)
                    {
                        PrepareContent();
                        _ = XpsPathWriter.WriteFill(_page, path, rule, brush);
                    }
                    break;
                }
        }
    }

    // FR-XPS-024 to FR-XPS-028, SR-XPS-013, SR-XPS-020: <Path Data="..." Stroke="..." StrokeThickness="..." .../>.
    private void EmitStroke(StrokePathView stroke)
    {
        DisplayList display = _display!;
        Path path = display.Resources[stroke.Path];
        Stroke(path, display.Resources[stroke.Stroke], display.Resources[stroke.Paint]);
    }

    private void Stroke(Path path, StrokeStyle style, Paint paint)
    {
        PaintRoute route = RoutePaint(paint, "A stroke");
        if (path.IsEmpty || route.Kind == Route.Nothing)
        {
            return;
        }

        switch (route.Kind)
        {
            case Route.Solid:
                PrepareContent();
                _ = XpsPathWriter.WriteStroke(_page, path, style, Tint(route.Color));
                break;
            case Route.Wedges:
                {
                    // A rectangle gradient fills an area; the area of a stroke is its outline (FR-XPS-043).
                    if (!XpsRectGradientWriter.TryCreateStrokeArea(path, style, CurrentTransform, out Path outline))
                    {
                        throw NotYet("A stroke with a RectGradient paint that is a hairline or whose outline is too large", "the raster island writer of T28.05.03");
                    }

                    XpsRectGradientMarkup? markup = XpsRectGradientWriter.Prepare((RectGradientPaint)paint, outline, FillRule.NonZero);
                    if (markup is not null)
                    {
                        PrepareContent();
                        markup.Write(_page);
                    }

                    break;
                }

            default:
                {
                    IXpsBrush? brush = BrushFor(paint, path);
                    if (brush is not null)
                    {
                        PrepareContent();
                        _ = XpsPathWriter.WriteStroke(_page, path, style, brush);
                    }
                    break;
                }
        }
    }

    private enum Route : byte
    {
        Nothing,
        Solid,
        Brush,
        Wedges,
    }

    private readonly record struct PaintRoute(Route Kind, ColorF Color = default);

    // FR-XPS-040 to FR-XPS-045: what a paint becomes. Solid colors are attributes, gradients and patterns brush elements, rectangle gradients clipped canvases; the sweep and shape gradients and the radial gradients
    // XPS cannot express are raster islands (T28.05.03), and picture fills belong to T28.04.04.
    private PaintRoute RoutePaint(Paint paint, string use)
    {
        switch (paint.Kind)
        {
            case PaintKind.Solid:
            case PaintKind.LinearGradient:
            case PaintKind.RadialGradient:
                {
                    XpsBrushPlan plan = XpsBrushWriter.Plan(paint);
                    return plan.Outcome switch
                    {
                        XpsBrushOutcome.Solid => new PaintRoute(Route.Solid, plan.Color),
                        XpsBrushOutcome.Gradient => new PaintRoute(Route.Brush),
                        XpsBrushOutcome.Island => throw NotYet(use + " with a radial gradient whose focal radius is not zero or whose focal point is not inside its end circle", "the raster island writer of T28.05.03"),
                        _ => new PaintRoute(Route.Nothing),
                    };
                }

            case PaintKind.RectGradient:
                {
                    XpsRectGradientPlan plan = XpsRectGradientWriter.Plan((RectGradientPaint)paint);
                    return plan.Outcome switch
                    {
                        XpsRectGradientOutcome.Wedges => new PaintRoute(Route.Wedges),
                        XpsRectGradientOutcome.Solid => new PaintRoute(Route.Solid, plan.Color),
                        _ => new PaintRoute(Route.Nothing),
                    };
                }

            case PaintKind.Pattern:
                return XpsPatternWriter.IsVisible((PatternPaint)paint) ? new PaintRoute(Route.Brush) : new PaintRoute(Route.Nothing);
            case PaintKind.ShapeGradient:
                // FR-XPS-044: a fill-only island clipped to the path.
                throw NotYet(use + " with a ShapeGradient paint", "the raster island writer of T28.05.03 (FR-XPS-044)");
            case PaintKind.SweepGradient:
                throw NotYet(use + " with a SweepGradient paint", "the raster island writer of T28.05.03, because XPS has no sweep brush");
            case PaintKind.Image:
                return Rendition is null
                    ? throw NotYet(use + " with an Image paint", "the export that its image belongs to")
                    : new PaintRoute(Route.Brush);
            default:
                throw NotYet(use + " with a " + paint.Kind + " paint", "a brush writer of S28.04");
        }
    }

    // An image paint needs the bounds of what it paints for its grid.
    private IXpsBrush? BrushFor(Paint paint, Path path)
    {
        return paint is ImagePaint image
            ? XpsImagePaintWriter.Brush(Rendition!, image, (ImageResource)_display!.Resources[image.Image], path.Bounds, CurrentTransform)
            : BrushOf(paint);
    }

    // The brush of a paint whose route is Brush: a reference to the resource of the page when the brush is used more than once (FR-XPS-047), otherwise the element.
    private IXpsBrush BrushOf(Paint paint)
    {
        if (_resources is not null && _resources.TryGetKey(paint, out string? key))
        {
            return new XpsBrushReference(key);
        }

        return CreateBrush(paint) ?? throw new InvalidOperationException("The paint " + paint.Kind + " is not a brush.");
    }

    /// <summary>Attaches the display list whose resources the brushes refer to, for a writer that makes brushes without writing a page (<see cref="XpsPageBrushResources.Write"/>).</summary>
    /// <param name="display">The display list.</param>
    /// <exception cref="ArgumentNullException"><paramref name="display"/> is <see langword="null"/>.</exception>
    internal void Attach(DisplayList display)
    {
        ArgumentNullException.ThrowIfNull(display);
        _display = display;
    }

    /// <summary>Makes the brush element of a gradient or pattern paint (FR-XPS-041, FR-XPS-042, FR-XPS-045), with every value formatted; the display list must be attached (<see cref="EmitPage"/>, <see cref="Attach"/>).</summary>
    /// <param name="paint">The paint.</param>
    /// <returns>The brush, or <see langword="null"/> when the paint is not written as a brush element (a solid color, a rectangle gradient, an island, or a gradient that is one color or nothing).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No display list is attached.</exception>
    /// <exception cref="NotSupportedException">A pattern needs the image registry (T28.08.01), or a tile is too small, or has a vector image or effects.</exception>
    internal IXpsBrush? CreateBrush(Paint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (_display is null)
        {
            throw new InvalidOperationException("The emitter has no display list.");
        }

        switch (paint.Kind)
        {
            case PaintKind.LinearGradient:
            case PaintKind.RadialGradient:
                return XpsBrushWriter.Plan(paint).Outcome == XpsBrushOutcome.Gradient ? XpsBrushWriter.Prepare(paint) : null;
            case PaintKind.Pattern:
                return XpsPatternWriter.IsVisible((PatternPaint)paint) ? CreatePatternBrush((PatternPaint)paint) : null;
            default:
                return null;
        }
    }

    // FR-XPS-045: a VisualBrush over a canvas of the tile sub-list, or an ImageBrush over the part of the tile image.
    private XpsTileBrush CreatePatternBrush(PatternPaint paint)
    {
        DisplayList display = _display!;
        if (paint.TileSubList is { } tile)
        {
            int depth = _depth + 1;
            return XpsPatternWriter.PrepareVisual(paint, (xml, ns) => WriteTile(xml, ns, tile, depth));
        }

        ImageId id = paint.TileImage!.Value;
        if (_images is null)
        {
            throw NotYet("A pattern with an image tile", "the image registry of T28.08.01");
        }

        if (display.Resources[id] is not ImageResource image)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Image {id.Index} of the display list is not an image resource, so a pattern cannot tile it."),
                nameof(paint));
        }

        if (Rendition is not null && (image.IsVector || !image.Effects.IsEmpty))
        {
            throw NotYet("A pattern whose tile is a vector image or has effects", "a raster island for pattern tiles");
        }

        XpsPatternWriter.RequireBrushImage(image);
        return XpsPatternWriter.PrepareImage(paint, image, _images(display, id));
    }

    // The canvas of the tile of a VisualBrush: the commands of the sub-list in tile space, by an emitter of their own on the same markup. Its content handler and image resolver are the page's;
    // a tile has no resources of its own, and the sub-lists inside it are inlined.
    private void WriteTile(XmlWriter xml, string ns, SubListId tile, int depth)
    {
        var fragment = FixedPageWriter.CreateFragment(xml, ns);
        int remaining = (int)Math.Clamp(_maxCommands - _commandCount, 1L, int.MaxValue);
        var emitter = new XpsPageEmitter(fragment, _content, remaining, resources: null, _images, shared: null) { Rendition = Rendition, _textOnly = _textOnly };
        fragment.StartCanvas();
        emitter.EmitSubList(_display!, tile, depth);
        fragment.EndCanvas();
        _commandCount += emitter._commandCount;
    }

    /// <summary>Writes the commands of a sub-list on their own, in the space of the sub-list: the content of a tile or of a shared entry. The writer takes no page background and no scope of its own.</summary>
    /// <param name="display">The display list that holds the sub-list.</param>
    /// <param name="id">The sub-list.</param>
    /// <param name="depth">The nesting depth of the sub-list; 1 for one that is drawn from a page.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="display"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The sub-lists nest too deep, the scopes are not balanced, or the commands expand to too many.</exception>
    /// <exception cref="NotSupportedException">The sub-list uses a construct whose writer belongs to a later story.</exception>
    internal void EmitSubList(DisplayList display, SubListId id, int depth = 1, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(display);
        _display = display;
        SubList subList = display.Resources.SubLists[id];
        EmitCommands(subList.Commands, subList.Payloads, depth, ct);
    }
    // FR-XPS-029, SR-XPS-014: the sub-list is a transform scope around its inlined commands.
    private void DrawList(DrawListView view, int depth, CancellationToken ct)
    {
        if (depth >= MaxSubListDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Sub-lists nest deeper than {MaxSubListDepth}."),
                nameof(view));
        }

        if (_hiddenClips > 0)
        {
            return;
        }

        if (_shared is not null && !_textOnly && (Rendition is null || IsVectorOnly(_display!, view.SubList, 0)) && _shared.TryReference(_display!, view.SubList, _content, _images, out XpsSharedReference reference))
        {
            // FR-XPS-029: a sub-list that the document draws more than once is a rectangle filled with its VisualBrush of the shared dictionary.
            if (!reference.IsEmpty)
            {
                Open(ScopeKind.Transform);
                PushTransformEntry(view.Transform);
                PrepareContent();
                _ = XpsPathWriter.WriteFill(_page, Rectangle(reference.Bounds), FillRule.NonZero, new XpsBrushReference(reference.Key));
                _scopes.RemoveAt(_scopes.Count - 1);
                PopEntry();
            }

            return;
        }

        SubList subList = _display!.Resources.SubLists[view.SubList];
        Open(ScopeKind.Transform);
        PushTransformEntry(view.Transform);
        EmitCommands(subList.Commands, subList.Payloads, depth + 1, ct);
        _scopes.RemoveAt(_scopes.Count - 1);
        PopEntry();
    }

    // A shared entry has no relationships to fonts or images and is written once: only paths go into it.
    private static bool IsVectorOnly(DisplayList display, SubListId id, int depth)
    {
        if (depth >= MaxSubListDepth)
        {
            return false;
        }

        SubList subList = display.Resources.SubLists[id];
        foreach (Command command in subList.Commands)
        {
            bool vector = command.Opcode switch
            {
                Opcode.DrawGlyphRun or Opcode.DrawImage or Opcode.PushLayer => false,
                Opcode.FillPath => display.Resources[command.AsFillPath().Paint].Kind != PaintKind.Image,
                Opcode.StrokePath => display.Resources[command.AsStrokePath().Paint].Kind != PaintKind.Image,
                Opcode.DrawList => IsVectorOnly(display, command.AsDrawList(subList.Payloads).SubList, depth + 1),
                _ => true,
            };
            if (!vector)
            {
                return false;
            }
        }

        return true;
    }

    private static Path Rectangle(RectangleF area)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(area.Left, area.Top))
            .LineTo(new Vector2(area.Right, area.Top))
            .LineTo(new Vector2(area.Right, area.Bottom))
            .LineTo(new Vector2(area.Left, area.Bottom))
            .Close()
            .ToPath();
    }

    private void Open(ScopeKind kind)
    {
        if (_scopes.Count >= MaxScopeDepth)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The display list nests deeper than {MaxScopeDepth} scopes."));
        }

        _scopes.Add(kind);
    }

    // Pops the innermost scope, which must be of the expected kind.
    private void Close(ScopeKind expected, Command command, int index, int floor)
    {
        if (_scopes.Count <= floor)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: {command.Opcode} at command {index} has no scope to close."),
                nameof(command));
        }

        ScopeKind kind = _scopes[^1];
        if (kind != expected)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: {command.Opcode} at command {index} closes a {kind} scope."),
                nameof(command));
        }

        _scopes.RemoveAt(_scopes.Count - 1);
    }

    private readonly record struct Entry(bool IsClip, Matrix3x2 Matrix, Matrix3x2 Product, string? Geometry, bool Hides, float Opacity = 1f, Action? Mask = null, float? Alpha = null);

    private readonly record struct Group(int End, bool Wrote);
}
