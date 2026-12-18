// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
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
/// cell, a chart part, a ref that does not parse) write no group; the run spans of text mode come with T29.08.01. Their scopes are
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
/// <b>What is not written yet.</b> Structure tags are tracked and write nothing (their accessibility attributes are T29.10.03), and a link writes nothing
/// until <c>LinkTarget</c> exists in the display list (spec 03 section 4.8): the <c>&lt;a&gt;</c> writer is <c>SvgLinkWriter</c> (T29.10.01), and the wiring waits for the
/// target type. A command whose writer belongs to a later story throws <see cref="NotSupportedException"/> naming that story, so that the
/// output is never silently different from the display list (as the PDF emitter does): gradient and pattern paints (T29.04.01 to T29.04.03), sub-lists (T29.04.04), layers
/// (T29.05.01), images (T29.07.01) and glyph runs (T29.08.01).
/// </para>
/// <para>An instance writes one page and is not thread-safe.</para>
/// </remarks>
internal sealed class SvgPageEmitter
{
    /// <summary>The deepest nesting of scopes that the emitter accepts; a display list that nests deeper is refused before the stack grows without bound.</summary>
    public const int MaxScopeDepth = 4096;

    private static readonly string[] s_definitionCodes = BuildDefinitionCodes();

    private readonly SvgPageBuffer _body;
    private readonly SvgDefinitions _definitions;
    private readonly SvgGroupWriter _groups;
    private readonly bool _accessibility;
    private readonly float? _hairlineWidth;
    private readonly Action<SvgShapeGroup>? _onShape;
    private readonly SvgEventAttributes _events;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private readonly List<OpenScope> _scopes = [];
    private DisplayList? _page;
    private int _shapeGroups;

    /// <summary>Creates an emitter.</summary>
    /// <param name="body">The buffer that receives the markup of the page body; nothing may have been written to it.</param>
    /// <param name="definitions">The definitions of the document, whose ID prefix the shape IDs share (FR-SVG-014, FR-SVG-015).</param>
    /// <param name="accessibility">The <c>Accessibility</c> option: <see langword="true"/> to mark artifacts <c>aria-hidden</c> (FR-SVG-017).</param>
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
    /// <exception cref="ArgumentNullException"><paramref name="body"/> or <paramref name="definitions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="body"/> is sealed or already holds markup.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="hairlineWidth"/> is not positive and finite.</exception>
    public SvgPageEmitter(
        SvgPageBuffer body,
        SvgDefinitions definitions,
        bool accessibility = true,
        Action<SvgShapeGroup>? onShape = null,
        DiagnosticsReporter? diagnostics = null,
        float? hairlineWidth = null,
        SvgEventAttributes? events = null)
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

        _body = body;
        _definitions = definitions;
        _groups = new SvgGroupWriter(body, definitions);
        _accessibility = accessibility;
        _hairlineWidth = hairlineWidth;
        _onShape = onShape;
        _events = events ?? new SvgEventAttributes(allowed: false, diagnostics);
        _diagnostics = diagnostics;
    }

    private enum ScopeKind : byte
    {
        Tag,
        Artifact,
        Element,
        Transform,
        Clip,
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
    /// <exception cref="NotSupportedException">The page uses a construct whose writer belongs to a later story (see the remarks of the class).</exception>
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
        if (page.Background is { } background && SvgPaintWriter.IsVisible(background))
        {
            WriteBackground(page, background);
        }

        EmitCommands(page.Commands, page.Payloads, ct);
    }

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

    private void EmitCommands(ReadOnlySpan<Command> commands, CommandPayloads payloads, CancellationToken ct)
    {
        for (int index = 0; index < commands.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            Command command = commands[index];
            switch (command.Opcode)
            {
                case Opcode.BeginElement:
                    Open(ScopeKind.Element, TryOpenShapeGroup(command.AsBeginElement(payloads).ElementRef));
                    break;
                case Opcode.EndElement:
                    CloseGroup(ScopeKind.Element, command, index);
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
                    CloseGroup(ScopeKind.Artifact, command, index);
                    break;
                case Opcode.BeginTag:
                    // SR-SVG-006: tags map to accessibility attributes only, which T29.10.03 writes.
                    Open(ScopeKind.Tag, wroteGroup: false);
                    break;
                case Opcode.EndTag:
                    CloseGroup(ScopeKind.Tag, command, index);
                    break;
                case Opcode.Link:
                    // FR-SVG-080: a link becomes an <a> (SvgLinkWriter) once the display list can name the target (LinkTarget, spec 03 section 4.8); until then it draws nothing.
                    break;
                case Opcode.PushTransform:
                    // FR-SVG-022: nothing is written until something is drawn inside, so that transforms that follow each other fold into one group.
                    Open(ScopeKind.Transform, wroteGroup: false);
                    _groups.PushTransform(command.AsPushTransform(payloads).Transform);
                    break;
                case Opcode.PopTransform:
                    CloseGroup(ScopeKind.Transform, command, index);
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
                    CloseGroup(ScopeKind.Clip, command, index);
                    break;
                case Opcode.PushLayer:
                case Opcode.PopLayer:
                    throw NotYet("A layer", "the layers of T29.05.01");
                case Opcode.FillPath:
                    FillPath(command.AsFillPath());
                    break;
                case Opcode.StrokePath:
                    StrokePath(command.AsStrokePath());
                    break;
                case Opcode.DrawImage:
                    throw NotYet("An image", "the image writer of T29.07.01");
                case Opcode.DrawGlyphRun:
                    throw NotYet("A glyph run", "the text writer of T29.08.01");
                case Opcode.DrawList:
                    throw NotYet("A sub-list", "the shared content of T29.04.04");
                default:
                    throw new ArgumentException(
                        string.Create(CultureInfo.InvariantCulture, $"Command {index} has the undefined opcode {(byte)command.Opcode}."),
                        nameof(commands));
            }
        }

        if (_scopes.Count != 0)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: a {_scopes[^1].Kind} scope is still open at the end of its command stream."),
                nameof(commands));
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
        if (_scopes.Count >= MaxScopeDepth)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The display list nests deeper than {MaxScopeDepth} scopes."));
        }

        _scopes.Add(new OpenScope(kind, wroteGroup));
    }

    // Pops the innermost scope, which must be of the expected kind, and ends the group that it wrote.
    private void CloseGroup(ScopeKind expected, Command command, int index)
    {
        if (_scopes.Count == 0)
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
        if (expected == ScopeKind.Transform)
        {
            // The group of a transform may be shared with the transforms around it, and is ended, or not written at all, by the group writer.
            _groups.PopTransform();
        }
        else if (scope.WroteGroup)
        {
            _ = _body.EndElement();
        }
    }

    // FR-SVG-020, FR-SVG-021, FR-SVG-024, SR-SVG-004: <rect> or <path> with fill, fill-opacity and fill-rule.
    private void FillPath(FillPathView fill)
    {
        DisplayList page = _page!;
        Path path = page.Resources[fill.Path];
        ColorF color = SolidColor(page.Resources[fill.Paint], "A fill");
        if (path.IsEmpty || !SvgPaintWriter.IsVisible(color))
        {
            return;
        }

        WriteFilledPath(path, fill.FillRule, color);
    }

    // The element of a filled path; the rule is written after the paint, as SR-SVG-004 lists it.
    private void WriteFilledPath(Path path, FillRule rule, ColorF color)
    {
        string? ruleValue = SvgPathData.FillRuleValue(rule);
        _groups.Flush();
        if (!SvgPathData.StartShape(_body, path, FillRule.NonZero))
        {
            return;
        }

        SvgPaintWriter.WriteFill(_body, color);
        if (ruleValue is not null)
        {
            _ = _body.Attribute(SvgPathData.FillRuleAttribute, ruleValue);
        }

        _ = _body.EndElement();
    }

    // FR-SVG-024 to FR-SVG-026, SR-SVG-004, SR-SVG-010: the stroke as attributes, or as its outline when SVG would cap the dashes differently.
    private void StrokePath(StrokePathView stroke)
    {
        DisplayList page = _page!;
        Path path = page.Resources[stroke.Path];
        StrokeStyle style = page.Resources[stroke.Stroke];
        ColorF color = SolidColor(page.Resources[stroke.Paint], "A stroke");
        if (path.IsEmpty || !SvgPaintWriter.IsVisible(color))
        {
            return;
        }

        if (SvgStrokeWriter.NeedsOutline(style) && SvgStrokeWriter.TryCreateOutline(path, style, _groups.CurrentTransform, out Path outline))
        {
            if (!outline.IsEmpty)
            {
                WriteFilledPath(outline, FillRule.NonZero, color);
            }

            return;
        }

        _groups.Flush();
        if (!SvgPathData.StartShape(_body, path, FillRule.NonZero, strokeOrder: style.IsDashed))
        {
            return;
        }

        _ = _body.Attribute(SvgPaintWriter.FillAttribute, "none");
        SvgPaintWriter.WriteStroke(_body, color);
        SvgStrokeWriter.WriteAttributes(_body, style, _hairlineWidth);
        _ = _body.EndElement();
    }

    // The color of a paint that is a single color. The other kinds belong to S29.04.
    private static ColorF SolidColor(Paint paint, string use)
    {
        if (paint is SolidPaint solid)
        {
            return solid.Color;
        }

        throw NotYet(use + " with a " + paint.Kind + " paint", "the gradient and pattern writers of T29.04.01 to T29.04.03");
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

    private readonly record struct OpenScope(ScopeKind Kind, bool WroteGroup);
}
