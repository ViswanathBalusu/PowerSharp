// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Export.Pdf.Reuse;

/// <summary>
/// Writes the sub-lists that a document draws more than once as Form XObjects, one each (spec 27 FR-PDF-061, FR-PDF-131, FR-PDF-135,
/// FR-PDF-136, SR-PDF-028), and tells the page emitter when to inline a sub-list instead.
/// </summary>
/// <remarks>
/// <para>
/// <b>Decision.</b> A <see cref="SubListUseCounter"/> counts the <c>DrawList</c> commands of the document. A sub-list that is drawn more than
/// once and has no structure tag, directly or in a sub-list that it draws, becomes a Form XObject; every other sub-list is inlined (a
/// single-use sub-list, and a tagged one so that its marked-content identifiers stay at page level). Count the pages of the document with
/// <see cref="CountPage"/> before the first one is emitted to share across pages; a registry that is asked about a page that was not
/// counted inlines its sub-lists.
/// </para>
/// <para>
/// <b>The Form XObject.</b> On its first use, <see cref="TryUse"/> allocates the object number, emits the commands of the sub-list into a
/// content stream of its own with a <see cref="PdfPageEmitter"/> and a <see cref="PdfResourceScope"/> of its own (FR-PDF-135: the Form
/// XObject names exactly the resources that its content uses and inherits nothing from the page), and writes the stream with
/// <c>/Type /XObject /Subtype /Form /BBox [...] /Resources &lt;&lt;...&gt;&gt;</c>. The box is the bounds of the sub-list in its own space,
/// which is the space of the invoking content, so no <c>/Matrix</c> is needed (section 6.4); the numbers are rounded outward to 1/10,000
/// point. The stream is compressed as page content is (FR-PDF-390). The caller names the Form XObject in the resources of the page or Form
/// XObject that draws it, and writes <c>/Xn Do</c> under the matrix of the <c>DrawList</c>.
/// </para>
/// <para>
/// The Form XObject is written as a top-level stream object while the caller's own content is still in memory, so no other object may be open
/// when <see cref="TryUse"/> is called, which holds while pages are emitted. The graphics state at <c>Do</c> is inherited, so the content
/// writer of a Form XObject starts from an unknown state and writes every state operator it needs. A stroke that has to be drawn as an
/// outline uses the tolerance in the space of the Form XObject, so a Form XObject drawn at a large scale has a coarser outline there.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class FormXObjectRegistry
{
    private const int InitialFormCapacity = 1024;
    private const double Units = 10_000;

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly PdfContentWriterSettings _settings;
    private readonly Func<PdfResourceScope, OpacityStateBinding?>? _opacityStates;
    private readonly PdfStreamFilter _filter;
    private readonly SubListUseCounter _counter;
    private readonly Func<DisplayList, SubListId, object>? _identify;
    private readonly System.Collections.Generic.Dictionary<object, int> _pictures = [];
    private int _clampedValues;

    /// <summary>Creates a registry.</summary>
    /// <param name="objects">The object layer that numbers the Form XObjects.</param>
    /// <param name="streams">The stream writer that writes them.</param>
    /// <param name="contentSettings">The settings of the content writer of the pages; the Form XObjects use them with an inherited graphics state.</param>
    /// <param name="filter">The filter of Form XObject content, as for page content.</param>
    /// <param name="opacityStates">Binds the ExtGState registry of the document to the resource scope of one Form XObject (T27.04.01), or <see langword="null"/> when colors with an alpha below 1 are not supported yet; the binding of the pages is never passed on, so that a Form XObject names only resources of its own (FR-PDF-135).</param>
    /// <param name="identify">Returns the key of a sub-list for a page and an ID, or <see langword="null"/> for the <see cref="SubList"/> instance (see <see cref="SubListUseCounter"/>).</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="identify"/> is <see langword="null"/>.</exception>
    public FormXObjectRegistry(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        PdfContentWriterSettings contentSettings,
        PdfStreamFilter filter,
        Func<PdfResourceScope, OpacityStateBinding?>? opacityStates = null,
        Func<DisplayList, SubListId, object>? identify = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(contentSettings);
        _objects = objects;
        _streams = streams;
        _settings = contentSettings with { InheritsGraphicsState = true, OpacityStates = null };
        _opacityStates = opacityStates;
        _filter = filter;
        _identify = identify;
        _counter = new SubListUseCounter(identify);
    }

    /// <summary>Gets the number of Form XObjects written so far.</summary>
    public int FormCount { get; private set; }

    /// <summary>Gets or sets the writer of the tiling patterns that the content of the Form XObjects paints with (T27.07.02); <see langword="null"/> refuses pattern paints there.</summary>
    public TilingPatternWriter? Patterns { get; set; }

    /// <summary>Gets or sets the writer of the layer groups (T27.05.02) that the content of the Form XObjects uses; <see langword="null"/> refuses layers that need a group there.</summary>
    public LayerWriter? Layers { get; set; }

    /// <summary>Gets or sets the tracker that learns which Form XObjects have transparency in them (T27.05.04, FR-PDF-098); <see langword="null"/> when the document does not track the page groups.</summary>
    public PageTransparencyTracker? Transparency { get; set; }

    /// <summary>Gets the key that names a sub-list in this registry: what <c>identify</c> returns for it, or the <see cref="SubList"/> instance.</summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <returns>The key; keys that are equal stand for sub-lists that draw the same thing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public object KeyOf(DisplayList page, SubListId id)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _identify is null ? page.Resources.SubLists[id] : _identify(page, id);
    }

    /// <summary>Gets the number of pages counted.</summary>
    public int PagesCounted => _counter.PageCount;

    /// <summary>Counts the <c>DrawList</c> commands of a page, once for each time that the page is drawn into the document.</summary>
    /// <param name="page">The page as the backend renders it.</param>
    /// <param name="ct">Checked while the sub-lists of the page are scanned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void CountPage(DisplayList page, CancellationToken ct = default)
    {
        _counter.CountPage(page, ct);
    }

    /// <summary>Gets what the counted pages say about a sub-list.</summary>
    /// <param name="page">The page that holds the sub-list.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <returns>The use; <c>default</c>, not shared, when no counted page drew it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public SubListUse GetUse(DisplayList page, SubListId id)
    {
        return _counter.GetUse(page, id);
    }

    /// <summary>Returns the number of real operands that the content writers of the Form XObjects clamped since the last call, for <c>PS2706</c>.</summary>
    /// <returns>The count; it starts again at zero.</returns>
    public int TakeClampedValueCount()
    {
        int count = _clampedValues;
        _clampedValues = 0;
        return count;
    }

    /// <summary>
    /// Asks for the Form XObject of a sub-list that is about to be drawn: when the sub-list is shared, writes it if this is its first use and
    /// names it in the resources of the content that draws it.
    /// </summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <param name="depth">The number of sub-lists around the <c>DrawList</c> command, which limits the nesting of the Form XObject's own content.</param>
    /// <param name="resources">The resources of the page or Form XObject that draws the sub-list.</param>
    /// <param name="ct">Checked between the commands of the Form XObject.</param>
    /// <param name="name">Receives the resource name for <c>Do</c>, such as <c>X1</c>, or <see langword="null"/> when the sub-list is to be inlined.</param>
    /// <param name="placement">Where the Form XObject is drawn, or <see langword="null"/> when that is not known.</param>
    /// <param name="always">Whether the sub-list is a Form XObject even when the document draws it once.</param>
    /// <returns><see langword="true"/> when the sub-list is a Form XObject and <paramref name="name"/> names it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="resources"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, or the sub-lists draw each other in a cycle.</exception>
    /// <exception cref="NotSupportedException">The sub-list uses a construct whose writer belongs to a later story (see <see cref="PdfPageEmitter"/>).</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public bool TryUse(DisplayList page, SubListId id, int depth, PdfResourceScope resources, CancellationToken ct, out string? name, StreamPlacement? placement = null, bool always = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(resources);
        name = null;
        if (always)
        {
            // FR-PDF-155: the content of a vector picture is a Form XObject even when the document draws it once.
            object key = KeyOf(page, id);
            if (!_pictures.TryGetValue(key, out int form))
            {
                form = WriteForm(page, id, depth, placement ?? StreamPlacement.Unknown, ct);
                _pictures.Add(key, form);
            }

            name = resources.Use(PdfResourceKind.Form, form);
            return true;
        }

        SubListEntry? entry = _counter.Find(page, id);
        if (entry is null || !_counter.Evaluate(entry).IsShared)
        {
            return false;
        }

        if (entry.FormObject == 0)
        {
            entry.FormObject = WriteForm(page, id, depth, placement ?? StreamPlacement.Unknown, ct);
        }

        name = resources.Use(PdfResourceKind.Form, entry.FormObject);
        return true;
    }

    private static void WriteEntries(PdfValueWriter values, (SubListBox Box, PdfResourceScope Resources) form)
    {
        values.WriteName("Type"u8);
        values.WriteName("XObject"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Form"u8);
        values.WriteName("BBox"u8);
        values.BeginArray();
        SubListBox box = form.Box;
        if (box.IsEmpty)
        {
            box = new SubListBox(0, 0, 0, 0);
        }

        // Rounded outward, so that rounding to the precision of the file never trims the content.
        values.WriteReal(Math.Floor(box.MinX * Units) / Units);
        values.WriteReal(Math.Floor(box.MinY * Units) / Units);
        values.WriteReal(Math.Ceiling(box.MaxX * Units) / Units);
        values.WriteReal(Math.Ceiling(box.MaxY * Units) / Units);
        values.EndArray();
        values.WriteName("Resources"u8);
        form.Resources.Write(values);
    }

    private int WriteForm(DisplayList page, SubListId id, int depth, StreamPlacement placement, CancellationToken ct)
    {
        // FR-PDF-022: numbered at first reference, which is now; the objects that the content names get later numbers.
        int number = _objects.AllocateObjectNumber();
        using PooledBufferWriter buffer = new(InitialFormCapacity);
        PdfResourceScope resources = new();
        PdfContentWriter content = new(buffer, _settings with { OpacityStates = _opacityStates?.Invoke(resources) });
        PdfPageEmitter emitter = new(content, resources, this, Patterns, Layers) { Placement = placement };
        emitter.EmitSubList(page, id, depth, ct);
        _clampedValues += content.ClampedValueCount;

        SubListBox box = SubListBounds.Compute(page, id);
        _ = _streams.Write(number, buffer.WrittenSpan, _filter, (box, resources), WriteEntries);

        // FR-PDF-098: a page that draws a Form XObject with transparency in it has a page group.
        if (Transparency?.Uses(resources) == true)
        {
            Transparency.MarkTransparent(number);
        }

        FormCount++;
        return number;
    }
}
