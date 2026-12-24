// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>
/// Writes the soft mask that a layer asks for (T27.05.03, FR-PDF-094): the soft-mask dictionary <c>&lt;&lt; /Type /Mask /S … /G n 0 R &gt;&gt;</c>
/// and the group it names, written as top-level objects before the call returns. The mask is drawn from its sub-list in the coordinate
/// system that is active where the ExtGState is applied, which is the space of the layer content.
/// </summary>
/// <param name="page">The page that holds the mask sub-list in its resources.</param>
/// <param name="mask">The mask of the layer.</param>
/// <param name="depth">The number of sub-lists and layers around the layer, which limits the nesting of the mask content.</param>
/// <param name="ct">Checked between the commands of the mask content.</param>
/// <returns>The reference to the soft-mask dictionary for <c>/SMask</c> of the ExtGState.</returns>
internal delegate ExtGStateSoftMask SoftMaskFactory(DisplayList page, SoftMask mask, int depth, CancellationToken ct);

/// <summary>What the page emitter does with one layer (spec 27 FR-PDF-091, FR-PDF-092).</summary>
internal enum LayerTreatment
{
    /// <summary>The layer changes nothing but the clip around it: its content is written in place, without a group.</summary>
    Inline,

    /// <summary>The content is a single fill or stroke with a solid paint: it is written in place and the layer opacity is multiplied into the alpha of its color.</summary>
    ScaledInline,

    /// <summary>The content is a transparency group Form XObject, painted with the ExtGState of the layer.</summary>
    Group,

    /// <summary>Nothing of the layer is visible (opacity 0), so nothing is written.</summary>
    Invisible,
}

/// <summary>
/// Turns <c>PushLayer</c> … <c>PopLayer</c> into transparency group Form XObjects (spec 27 FR-PDF-091, FR-PDF-092, FR-PDF-095, FR-PDF-099,
/// SR-PDF-023, SR-PDF-060; ISO 32000-2 sections 8.10 and 11.6.6): <see cref="Classify"/> decides how a layer is written, and
/// <see cref="TryWriteGroup"/> writes the group and the ExtGState of the layer for the emitter, which brackets the call with the clip of the
/// layer and the operators <c>q /GSn gs /Xn Do Q</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which layers are groups.</b> A layer with opacity 1, the Normal blend mode, no soft mask and no effects does nothing of its own and is
/// written in place, so are layers without painting commands (FR-PDF-092); the exception is an isolated layer whose content blends with a
/// mode other than Normal, which keeps its group because isolation then changes the result. A layer with the Normal blend mode whose content is one
/// fill or stroke with a solid paint is written in place when the content writer applies the alpha of colors, with its opacity multiplied into
/// the alpha of that one command; one object cannot overlap itself, so the result equals that of the group. Every other layer with an opacity
/// below 1, a blend mode, or a soft mask is a group. Opacity 0 draws nothing. A composite operator other than source-over and effects never
/// reach the writer: the backend does not declare them (<see cref="PdfBackendCapabilities"/>), so the planner draws such layers as raster
/// islands (<see cref="Islands"/>, T27.05.05); a page that was not planned for the backend and still has one throws
/// <see cref="NotSupportedException"/>, as does a layer that needs transparency in a PDF/A-1 document (flattening, FR-PDF-102, is T27.15.03)
/// and a soft mask while <see cref="SoftMasks"/> is not set (T27.05.03).
/// </para>
/// <para>
/// <b>The group.</b> The Form XObject is <c>&lt;&lt; /Type /XObject /Subtype /Form /BBox [...] /Group &lt;&lt; /S /Transparency /I … /K false /CS
/// /DeviceRGB &gt;&gt; /Resources … &gt;&gt;</c>: <c>/I</c> is the <see cref="LayerParams.Isolated"/> flag, <c>/K</c> is always false (FR-PDF-099), and the
/// colors blend in DeviceRGB (RR-PDF-007). The content is the commands of the layer in the space of the invoking content, so no
/// <c>/Matrix</c> is needed, and starts from the state of the place it is painted except that the opacities are 1 (ISO 32000-2 section
/// 11.6.6), which the content writer knows. The box is the bounds of the content without clips (<see cref="SubListBounds.ComputeRange"/>),
/// cut down to <see cref="LayerParams.Bounds"/> when that hint (in page space) can be brought into the space of the group, and the hint alone when
/// the content has no known extent. Each layer is its own Form XObject; groups are not shared.
/// </para>
/// <para>
/// <b>The ExtGState</b> sets <c>/CA</c> and <c>/ca</c> to the opacity (rounded to 1/10,000), <c>/BM</c> when the mode is not Normal and
/// <c>/SMask</c> when the layer has a mask; for a group that needs none of them (an isolated layer kept for its content) it is left out. The
/// objects are numbered in the order in which the stream names them: soft mask, ExtGState, then the Form XObject and what its content names.
/// </para>
/// <para>An instance writes top-level objects, so no other object may be open when <see cref="TryWriteGroup"/> is called. It is not thread-safe.</para>
/// </remarks>
internal sealed class LayerWriter
{
    private const int InitialGroupCapacity = 1024;
    private const double Units = 10_000;
    private const double MaxOpacityUnits = 10_000;

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly PdfContentWriterSettings _settings;
    private readonly PdfStreamFilter _filter;
    private readonly ExtGStateRegistry _states;
    private readonly FormXObjectRegistry? _forms;
    private readonly TilingPatternWriter? _patterns;
    private readonly Func<PdfResourceScope, OpacityStateBinding?>? _opacityStates;
    private int _clampedValues;

    /// <summary>Creates a writer.</summary>
    /// <param name="objects">The object layer that numbers the Form XObjects.</param>
    /// <param name="streams">The stream writer that writes them.</param>
    /// <param name="contentSettings">The settings of the content writer of the pages; the group content uses them as the content of a transparency group.</param>
    /// <param name="filter">The filter of the group content, as for page content.</param>
    /// <param name="states">The registry of the ExtGState dictionaries of the document.</param>
    /// <param name="forms">The registry of the shared sub-lists, which the group content may draw, or <see langword="null"/> to inline every sub-list.</param>
    /// <param name="patterns">The writer of the tiling patterns, or <see langword="null"/> to refuse pattern paints in the content.</param>
    /// <param name="opacityStates">Binds the ExtGState registry to the resource scope of one group (T27.04.01), or <see langword="null"/> when colors with an alpha below 1 are not supported yet; the binding of the page is never passed on (FR-PDF-135).</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/>, <paramref name="streams"/>, <paramref name="contentSettings"/> or <paramref name="states"/> is <see langword="null"/>.</exception>
    public LayerWriter(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        PdfContentWriterSettings contentSettings,
        PdfStreamFilter filter,
        ExtGStateRegistry states,
        FormXObjectRegistry? forms = null,
        TilingPatternWriter? patterns = null,
        Func<PdfResourceScope, OpacityStateBinding?>? opacityStates = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(contentSettings);
        ArgumentNullException.ThrowIfNull(states);
        _objects = objects;
        _streams = streams;
        _settings = contentSettings with { InheritsGraphicsState = true, StartsTransparencyGroup = true, OpacityStates = null };
        _filter = filter;
        _states = states;
        _forms = forms;
        _patterns = patterns;
        _opacityStates = opacityStates;
    }

    /// <summary>Gets the number of group Form XObjects written so far.</summary>
    public int GroupCount { get; private set; }

    /// <summary>Gets the number of groups written so far that are painted with an ExtGState, so that the page that invoked them has transparency (FR-PDF-098).</summary>
    public int TransparentGroupCount { get; private set; }

    /// <summary>Gets or sets the writer of the soft masks (T27.05.03); <see langword="null"/> refuses layers with a mask.</summary>
    public SoftMaskFactory? SoftMasks { get; set; }

    /// <summary>
    /// Gets or sets the writer of the raster islands (T27.05.05) that the content of groups, shared sub-lists, patterns and soft masks draws:
    /// every emitter that is given this layer writer uses it, or <see langword="null"/> to refuse islands.
    /// </summary>
    public RasterIslandWriter? Islands { get; set; }

    /// <summary>
    /// Gets or sets the router of the gradient paints (S27.06) of the document, which the content of pages, groups, shared sub-lists, patterns
    /// and soft masks uses: every emitter that is given this layer writer uses it, or <see langword="null"/> to refuse gradients.
    /// </summary>
    public NonSolidPaintRouter? Paints { get; set; }

    /// <summary>Gets or sets what draws the patterns that are over the limits (T27.07.04), which every emitter that is given this layer writer uses, or <see langword="null"/> to write every pattern.</summary>
    public PatternIslandWriter? PatternIslands { get; set; }

    /// <summary>Gets or sets the text of the document (S27.10), which every emitter that is given this layer writer uses, or <see langword="null"/> to refuse glyph runs.</summary>
    public Text.PdfTextWriter? Text { get; set; }

    /// <summary>Returns the number of real operands that the content writers of the groups clamped since the last call, for <c>PS2706</c>.</summary>
    /// <returns>The count; it starts again at zero.</returns>
    public int TakeClampedValueCount()
    {
        int count = _clampedValues;
        _clampedValues = 0;
        return count;
    }

    /// <summary>Decides how a layer is written (see the remarks of the class).</summary>
    /// <param name="page">The page that holds the resources the commands refer to.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="content">The commands between <c>PushLayer</c> and <c>PopLayer</c>.</param>
    /// <param name="payloads">The payloads of the commands.</param>
    /// <param name="canScaleColorAlpha"><see langword="true"/> when the content writer of the invoking content applies the alpha of colors (<see cref="PdfContentWriter.AppliesColorAlpha"/>), which <see cref="LayerTreatment.ScaledInline"/> needs.</param>
    /// <returns>The treatment.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The layer needs a composite operator or effects, which the planner draws as raster islands, or a soft mask or transparency flattening whose writer is not available.</exception>
    public LayerTreatment Classify(DisplayList page, in LayerParams layer, ReadOnlySpan<Command> content, CommandPayloads payloads, bool canScaleColorAlpha)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (layer.Composite != CompositeOperator.SourceOver)
        {
            throw new NotSupportedException("A layer with the composite operator " + layer.Composite.ToString() + " cannot be written to PDF as a group; the planner draws it as a raster island (T27.05.05, FR-DLS-079), so plan the page for PdfBackendCapabilities.");
        }

        if (layer.Opacity <= 0f)
        {
            return LayerTreatment.Invisible;
        }

        if (layer.Effects is { IsEmpty: false })
        {
            throw new NotSupportedException("A layer with effects cannot be written to PDF as a group; the planner draws it as a raster island (T27.05.05, FR-PDF-096), so plan the page for PdfBackendCapabilities.");
        }

        PaintScan paints = ScanPaints(page, content);
        if (paints.Count == 0)
        {
            return LayerTreatment.Inline;
        }

        bool transparent = layer.Opacity < 1f || layer.Blend != BlendMode.Normal || layer.Mask is not null;
        if (!transparent)
        {
            return layer.Isolated && ContainsBlend(page, content, payloads, 0) ? LayerTreatment.Group : LayerTreatment.Inline;
        }

        if (!_states.AllowsTransparency)
        {
            throw new NotSupportedException("A transparent layer cannot be written to PDF/A-1 yet; it needs the transparency flattening of T27.15.03 (FR-PDF-102).");
        }

        if (layer.Mask is not null && SoftMasks is null)
        {
            throw new NotSupportedException("A layer with a soft mask cannot be written to PDF yet; it needs the soft masks of T27.05.03 (FR-PDF-094).");
        }

        return canScaleColorAlpha && layer.Mask is null && layer.Blend == BlendMode.Normal && paints.IsSingleSolid
            ? LayerTreatment.ScaledInline
            : LayerTreatment.Group;
    }

    /// <summary>
    /// Writes the group Form XObject of a layer and the ExtGState that paints it, and names both in the resources of the content that
    /// invokes them. The caller writes <c>q</c>, the clip of the layer, <c>/GSn gs</c> (when <paramref name="state"/> is not
    /// <see langword="null"/>), <c>/Xn Do</c> and <c>Q</c> (FR-PDF-095, SR-PDF-023).
    /// </summary>
    /// <param name="page">The page that holds the resources the commands refer to.</param>
    /// <param name="layer">The parameters of the layer, for which <see cref="Classify"/> said <see cref="LayerTreatment.Group"/>.</param>
    /// <param name="content">The commands between <c>PushLayer</c> and <c>PopLayer</c>.</param>
    /// <param name="payloads">The payloads of the commands.</param>
    /// <param name="depth">The number of sub-lists and layers around the layer, which limits the nesting of the content.</param>
    /// <param name="localToPage">The matrix from the space of the invoking content to page space (the space of <see cref="LayerParams.Bounds"/>), or <see langword="null"/> when it is not known, which ignores the hint.</param>
    /// <param name="resources">The resources of the page, Form XObject or pattern that invokes the group.</param>
    /// <param name="ct">Checked between the commands of the content.</param>
    /// <param name="state">Receives the resource name of the ExtGState, such as <c>GS1</c>, or <see langword="null"/> when the group needs none.</param>
    /// <param name="form">Receives the resource name of the Form XObject, such as <c>X1</c>.</param>
    /// <param name="tags">The marked content of the invoking stream when the content has tags or artifacts of its own; otherwise <see langword="null"/>.</param>
    /// <param name="placement">Where the group is drawn, or <see langword="null"/> when that is not known.</param>
    /// <returns><see langword="false"/>, with nothing written, when the content paints nothing inside the bounds, so that the layer draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="resources"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Groups nest deeper than <see cref="PdfPageEmitter.MaxSubListDepth"/>, or the scopes of the content are not balanced.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    /// <exception cref="NotSupportedException">The layer has a soft mask and <see cref="SoftMasks"/> is not set, or the content uses a construct whose writer belongs to a later story.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public bool TryWriteGroup(
        DisplayList page,
        in LayerParams layer,
        ReadOnlySpan<Command> content,
        CommandPayloads payloads,
        int depth,
        PdfMatrix? localToPage,
        PdfResourceScope resources,
        CancellationToken ct,
        out string? state,
        out string? form,
        MarkedContentWriter? tags = null,
        StreamPlacement? placement = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(resources);
        state = null;
        form = null;
        if (depth > PdfPageEmitter.MaxSubListDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Layers and sub-lists nest deeper than {PdfPageEmitter.MaxSubListDepth}."),
                nameof(depth));
        }

        SubListBox box = ResolveBox(SubListBounds.ComputeRange(page, content, payloads), layer.Bounds, localToPage);
        if (box.IsEmpty)
        {
            return false;
        }

        // The order of first reference in the stream: the soft mask that the ExtGState names, the ExtGState, then the group.
        ExtGStateSoftMask? mask = null;
        if (layer.Mask is { } softMask)
        {
            SoftMaskFactory factory = SoftMasks ?? throw new NotSupportedException("A layer with a soft mask cannot be written to PDF yet; it needs the soft masks of T27.05.03 (FR-PDF-094).");
            mask = factory(page, softMask, depth, ct);
        }

        long opacity = (long)Math.Round(Math.Clamp((double)layer.Opacity, 0.0, 1.0) * MaxOpacityUnits, MidpointRounding.AwayFromZero);
        BlendMode? blend = layer.Blend == BlendMode.Normal ? null : layer.Blend;
        if (opacity != ExtGStateRegistry.OpaqueAlphaUnits || blend is not null || mask is not null)
        {
            state = resources.Use(PdfResourceKind.ExtGState, _states.GetState(new ExtGStateParameters(opacity, opacity, blend, mask)));
            TransparentGroupCount++;
        }

        form = resources.Use(PdfResourceKind.Form, WriteForm(page, layer.Isolated, box, content, payloads, depth, localToPage, tags, placement ?? StreamPlacement.Unknown, ct));
        return true;
    }

    // The space in which a hint of the layer in page space and the content meet: the content bounds, cut down to the hint; the hint
    // alone when the content has no known extent (glyph runs); the content bounds when the hint cannot be brought into this space.
    private static SubListBox ResolveBox(SubListBox computed, RectangleF? hint, PdfMatrix? localToPage)
    {
        if (hint is not { } rect || localToPage is not { } toPage || !TryTransformByInverse(rect, toPage, out SubListBox hinted))
        {
            return computed;
        }

        if (computed == SubListBox.Unbounded)
        {
            return hinted;
        }

        if (computed.IsEmpty)
        {
            return computed;
        }

        SubListBox cut = new(
            Math.Max(computed.MinX, hinted.MinX),
            Math.Max(computed.MinY, hinted.MinY),
            Math.Min(computed.MaxX, hinted.MaxX),
            Math.Min(computed.MaxY, hinted.MaxY));
        return cut.IsEmpty ? SubListBox.Empty : cut;
    }

    // The bounds of the four corners of a rectangle in page space brought into the local space, the inverse of the matrix from local to page.
    private static bool TryTransformByInverse(RectangleF rect, PdfMatrix toPage, out SubListBox box)
    {
        box = SubListBox.Empty;
        double determinant = (toPage.A * toPage.D) - (toPage.B * toPage.C);
        if (!double.IsFinite(determinant) || Math.Abs(determinant) < 1e-12)
        {
            return false;
        }

        double ia = toPage.D / determinant;
        double ib = -toPage.B / determinant;
        double ic = -toPage.C / determinant;
        double id = toPage.A / determinant;
        double ie = ((toPage.C * toPage.F) - (toPage.D * toPage.E)) / determinant;
        double iff = ((toPage.B * toPage.E) - (toPage.A * toPage.F)) / determinant;
        for (int corner = 0; corner < 4; corner++)
        {
            double x = (corner & 1) == 0 ? rect.Left : rect.Right;
            double y = (corner & 2) == 0 ? rect.Top : rect.Bottom;
            double tx = (x * ia) + (y * ic) + ie;
            double ty = (x * ib) + (y * id) + iff;
            if (!double.IsFinite(tx) || !double.IsFinite(ty))
            {
                return false;
            }

            box = box.Union(new SubListBox(tx, ty, tx, ty));
        }

        box = new SubListBox(
            Math.Max(box.MinX, -SubListBounds.Limit),
            Math.Max(box.MinY, -SubListBounds.Limit),
            Math.Min(box.MaxX, SubListBounds.Limit),
            Math.Min(box.MaxY, SubListBounds.Limit));
        return !box.IsEmpty;
    }

    private int WriteForm(
        DisplayList page,
        bool isolated,
        SubListBox box,
        ReadOnlySpan<Command> content,
        CommandPayloads payloads,
        int depth,
        PdfMatrix? localToPage,
        MarkedContentWriter? tags,
        StreamPlacement placement,
        CancellationToken ct)
    {
        // FR-PDF-022: numbered at first reference, which is now; the objects that the content names get later numbers.
        int number = _objects.AllocateObjectNumber();
        using PooledBufferWriter buffer = new(InitialGroupCapacity);
        PdfResourceScope resources = new();
        PdfContentWriter writer = new(buffer, _settings with { OpacityStates = _opacityStates?.Invoke(resources) });
        MarkedContentWriter? formTags = tags?.ForForm(writer, number);
        PdfPageEmitter emitter = new(writer, resources, _forms, _patterns, this) { Tags = formTags, Placement = placement };
        emitter.EmitLayerContent(page, content, payloads, depth, localToPage, ct);
        _clampedValues += writer.ClampedValueCount;
        _ = _streams.Write(number, buffer.WrittenSpan, _filter, (box, isolated, resources, formTags?.Key), WriteEntries);

        // FR-PDF-098: a transparency group is transparency, so every page that draws it, directly or through a Form XObject or pattern, has a page group.
        _states.Transparency?.MarkTransparent(number);
        GroupCount++;
        return number;
    }

    private static void WriteEntries(PdfValueWriter values, (SubListBox Box, bool Isolated, PdfResourceScope Resources, int? StructParents) group)
    {
        values.WriteName("Type"u8);
        values.WriteName("XObject"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Form"u8);
        values.WriteName("BBox"u8);
        values.BeginArray();

        // Rounded outward, so that rounding to the precision of the file never trims the content.
        values.WriteReal(Math.Floor(group.Box.MinX * Units) / Units);
        values.WriteReal(Math.Floor(group.Box.MinY * Units) / Units);
        values.WriteReal(Math.Ceiling(group.Box.MaxX * Units) / Units);
        values.WriteReal(Math.Ceiling(group.Box.MaxY * Units) / Units);
        values.EndArray();

        // ISO 32000-2 Table 147: a transparency group with the isolated flag of the layer, never a knockout group (FR-PDF-099), in DeviceRGB.
        values.WriteName("Group"u8);
        values.BeginDictionary();
        values.WriteName("S"u8);
        values.WriteName("Transparency"u8);
        values.WriteName("I"u8);
        values.WriteBoolean(group.Isolated);
        values.WriteName("K"u8);
        values.WriteBoolean(false);
        values.WriteName("CS"u8);
        values.WriteName("DeviceRGB"u8);
        values.EndDictionary();
        if (group.StructParents is { } key)
        {
            values.WriteName("StructParents"u8);
            values.WriteInteger(key);
        }

        values.WriteName("Resources"u8);
        group.Resources.Write(values);
    }

    // Counts the commands that paint, and tells whether the only one is a fill or stroke with a solid paint. A construct that cannot be written in
    // place in a simple way (an image, a glyph run, a sub-list, a glyph clip, a nested layer) counts twice, so it is never the single one.
    private static PaintScan ScanPaints(DisplayList page, ReadOnlySpan<Command> content)
    {
        int count = 0;
        bool solid = false;
        foreach (Command command in content)
        {
            switch (command.Opcode)
            {
                case Opcode.FillPath:
                    count++;
                    solid = page.Resources[command.AsFillPath().Paint] is SolidPaint;
                    break;
                case Opcode.StrokePath:
                    count++;
                    solid = page.Resources[command.AsStrokePath().Paint] is SolidPaint;
                    break;
                case Opcode.DrawImage:
                case Opcode.DrawGlyphRun:
                case Opcode.DrawList:
                case Opcode.PushClipGlyphs:
                case Opcode.PushLayer:
                case Opcode.PopLayer:
                    count += 2;
                    break;
                default:
                    break;
            }
        }

        return new PaintScan(count, count == 1 && solid);
    }

    // Tells whether the commands, or a sub-list that they draw, hold a layer with a blend mode other than Normal. Past the nesting limit the
    // answer is yes, which keeps the group.
    private static bool ContainsBlend(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth)
    {
        if (depth > PdfPageEmitter.MaxSubListDepth)
        {
            return true;
        }

        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushLayer:
                    if (command.AsPushLayer(payloads).Parameters.Blend != BlendMode.Normal)
                    {
                        return true;
                    }

                    break;
                case Opcode.DrawList:
                    {
                        SubList subList = page.Resources.SubLists[command.AsDrawList(payloads).SubList];
                        if (ContainsBlend(page, subList.Commands, subList.Payloads, depth + 1))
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

    private readonly record struct PaintScan(int Count, bool IsSingleSolid);
}
