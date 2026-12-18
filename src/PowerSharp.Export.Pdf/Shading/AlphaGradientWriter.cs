// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>
/// Writes the soft masks of gradients with stop alphas below 1 (spec 27 FR-PDF-114, section 6.5 step 2, RR-PDF-008; ISO 32000-2 sections
/// 11.6.5.2 and 11.6.4.3): the color of such a gradient is an opaque shading, and its alpha is a luminosity soft mask whose group paints a
/// DeviceGray shading with the same geometry and a function of the stop alphas. <see cref="GetMaskState"/> gives the ExtGState that sets the
/// mask; <see cref="GradientFillWriter"/> applies it with <c>gs</c> after the <c>cm</c> of the paint transform and before <c>sh</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The group.</b> The mask group is the Form XObject <c>&lt;&lt; /Type /XObject /Subtype /Form /BBox [...] /Group &lt;&lt; /S /Transparency /I true
/// /K false /CS /DeviceRGB &gt;&gt; /Resources &lt;&lt; /Shading &lt;&lt; /Sh1 n 0 R &gt;&gt; &gt;&gt; &gt;&gt;</c> whose content is <c>/Sh1 sh</c>: the alpha shading. A
/// soft mask is read in the coordinate system that is current where the ExtGState is applied (section 11.6.5.2), which is paint space because
/// the ExtGState follows the <c>cm</c>; the alpha shading has the coordinates and domain of the color shading, so the two agree at every point.
/// The box is the bounds of the fill in paint space (the fill bounds under the inverse paint transform), rounded outward to 1/10,000, as
/// section 6.5 step 2 asks; the fill is clipped to its path, which lies inside it. The group is isolated and never a knockout group
/// (FR-PDF-099), and its color space is DeviceRGB as for every luminosity mask (FR-PDF-094): the gray g of the shading is the color (g, g, g),
/// whose luminosity 0.30 g + 0.59 g + 0.11 g is g (RR-PDF-008).
/// </para>
/// <para>
/// <b>The dictionary.</b> <c>&lt;&lt; /Type /Mask /S /Luminosity /G n 0 R &gt;&gt;</c> without <c>/BC</c>: the backdrop is black, so where the
/// alpha shading paints nothing (outside the cone of a radial gradient, or outside the box) the mask is 0, as the color shading paints nothing
/// there either. The ExtGState is <c>&lt;&lt; /Type /ExtGState /SMask m 0 R &gt;&gt;</c> from the <see cref="ExtGStateRegistry"/>, which interns
/// it and tells the page that it holds transparency (FR-PDF-098). The color shading itself is painted at fill opacity 1, which the content
/// writer sets inside its <c>q</c> (the alpha comes from the mask alone).
/// </para>
/// <para>
/// <b>Numbering and sharing.</b> The dictionary is numbered first, then the group, then the alpha shading and its functions when they are
/// new; the ExtGState that names the dictionary is numbered last, because the registry interns it by the dictionary's number. A mask is
/// written once for each alpha shading and box, so a gradient filled again over the same bounds, on any page, uses the same objects
/// (FR-PDF-120). Every object is written before the call returns, as a top-level object, so no other object may be open. An instance is not
/// thread-safe.
/// </para>
/// <para>
/// <b>PDF/A-1.</b> A soft mask is not allowed there (FR-PDF-303); <see cref="AllowsMasks"/> is <see langword="false"/> and the caller refuses
/// the gradient before anything is written, because flattening transparency is the job of FR-PDF-102.
/// </para>
/// </remarks>
internal sealed class AlphaGradientWriter
{
    private const double Units = 10_000;
    private const int InitialGroupCapacity = 1024;

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly ExtGStateRegistry _states;
    private readonly PdfStreamFilter _filter;
    private readonly PdfContentWriterSettings _groupSettings;
    private readonly Dictionary<MaskKey, int> _masks = [];

    /// <summary>Creates a writer.</summary>
    /// <param name="objects">The object layer that numbers the mask objects.</param>
    /// <param name="streams">The stream writer that writes the mask groups.</param>
    /// <param name="states">The registry of the ExtGState dictionaries of the document.</param>
    /// <param name="filter">The filter of the mask group content, as for page content.</param>
    /// <param name="settings">
    /// The settings of the content writer of the groups that <see cref="TryGetPaintedMaskState{TState}"/> lets a caller paint, as for page
    /// content but without opacity states (the content is opaque gray) and as the content of a transparency group that inherits an unknown
    /// graphics state; <see langword="null"/> for <see cref="PdfContentWriterSettings.Default"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/>, <paramref name="streams"/> or <paramref name="states"/> is <see langword="null"/>.</exception>
    public AlphaGradientWriter(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        ExtGStateRegistry states,
        PdfStreamFilter filter = PdfStreamFilter.Flate,
        PdfContentWriterSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(states);
        _objects = objects;
        _streams = streams;
        _states = states;
        _filter = filter;
        _groupSettings = (settings ?? PdfContentWriterSettings.Default) with { OpacityStates = null, InheritsGraphicsState = true, StartsTransparencyGroup = true };
    }

    /// <summary>Gets a value that tells whether the document may hold soft masks: <see langword="false"/> for PDF/A-1 (FR-PDF-303).</summary>
    public bool AllowsMasks => _states.AllowsTransparency;

    /// <summary>Gets the number of soft-mask dictionaries written so far.</summary>
    public int MaskCount => _masks.Count;

    /// <summary>
    /// Gets the ExtGState that sets the luminosity soft mask of an alpha shading over a box in paint space, writing the mask, its group and
    /// the shading when they are new.
    /// </summary>
    /// <param name="shadingKey">What the alpha shading is built from, compared by value; equal keys must give the same shading.</param>
    /// <param name="box">The bounds of the fill in paint space; an empty box masks everything out.</param>
    /// <param name="shading">Gets the object number of the DeviceGray alpha shading; called at most once, after the mask and its group are numbered.</param>
    /// <returns>The object number of the ExtGState.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shadingKey"/> or <paramref name="shading"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, or the document is PDF/A-1.</exception>
    public int GetMaskState(object shadingKey, SubListBox box, Func<int> shading)
    {
        ArgumentNullException.ThrowIfNull(shadingKey);
        ArgumentNullException.ThrowIfNull(shading);
        RequireMasks();
        long[] bounds = Round(box);
        MaskKey key = new(shadingKey, bounds[0], bounds[1], bounds[2], bounds[3]);
        if (!_masks.TryGetValue(key, out int mask))
        {
            RequireNoOpenObject();

            // FR-PDF-022: the dictionary that the ExtGState names, then the group that the dictionary names, then the shading of the group.
            mask = _objects.AllocateObjectNumber();
            int group = _objects.AllocateObjectNumber();
            _masks.Add(key, mask);
            WriteGroup(group, bounds, shading());
            _objects.WriteObject(mask, group, static (values, group) => WriteDictionary(values, group));
        }

        return _states.GetState(new ExtGStateParameters(null, null, SoftMask: ExtGStateSoftMask.Of(mask)));
    }

    /// <summary>
    /// Gets the ExtGState that sets one luminosity soft mask whose group content a caller paints: opaque gray geometry whose gray is the alpha
    /// of the color geometry that the caller paints under the mask (spec 27 FR-PDF-114 with RR-PDF-003). A fill made of several gradients
    /// that overlap, such as the wedges of a rectangle gradient (<see cref="RectGradientWriter"/>), paints its colors opaque
    /// (<see cref="GradientChannel.Color"/>) under one mask whose group paints the same geometry with <see cref="GradientChannel.Alpha"/>, so
    /// an overlap is covered twice with the same opaque values in each and never shows, where a mask per gradient would compose its alpha twice.
    /// </summary>
    /// <typeparam name="TState">The type of the state of the callback.</typeparam>
    /// <param name="key">What the group content is painted from, compared by value; equal keys and boxes must give the same content.</param>
    /// <param name="box">The box of the group in the space where the ExtGState will be applied; an empty box masks everything out.</param>
    /// <param name="state">Passed to <paramref name="paintGray"/>.</param>
    /// <param name="paintGray">
    /// Paints the group content, in the space where the ExtGState will be applied, with a content writer of the settings given to this writer
    /// and the resources of the group; called at most once, after the mask and its group are numbered and with no object open, so it may
    /// write shadings. It returns <see langword="false"/> when a <c>q</c> would exceed the depth limit.
    /// </param>
    /// <param name="extGState">The object number of the ExtGState, or 0 when <paramref name="paintGray"/> returned <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="false"/> when <paramref name="paintGray"/> returned <see langword="false"/>: the objects that were numbered are written
    /// with the content painted so far, and are not kept for a later call; the caller then fails the page (FR-PDF-066).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="paintGray"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, or the document is PDF/A-1.</exception>
    public bool TryGetPaintedMaskState<TState>(object key, SubListBox box, TState state, Func<PdfContentWriter, PdfResourceScope, TState, bool> paintGray, out int extGState)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(paintGray);
        RequireMasks();
        long[] bounds = Round(box);
        MaskKey maskKey = new(new PaintedContent(key), bounds[0], bounds[1], bounds[2], bounds[3]);
        if (!_masks.TryGetValue(maskKey, out int mask))
        {
            RequireNoOpenObject();
            mask = _objects.AllocateObjectNumber();
            int group = _objects.AllocateObjectNumber();
            using PooledBufferWriter buffer = new(InitialGroupCapacity);
            PdfResourceScope resources = new();
            PdfContentWriter content = new(buffer, _groupSettings);
            bool painted = paintGray(content, resources, state);
            content.Finish();
            _ = _streams.Write(group, buffer.WrittenSpan, _filter, (bounds, resources), static (values, state) => WriteGroupEntries(values, state.bounds, state.resources));
            _objects.WriteObject(mask, group, static (values, group) => WriteDictionary(values, group));
            if (!painted)
            {
                extGState = 0;
                return false;
            }

            _masks.Add(maskKey, mask);
        }

        extGState = _states.GetState(new ExtGStateParameters(null, null, SoftMask: ExtGStateSoftMask.Of(mask)));
        return true;
    }

    private void RequireMasks()
    {
        if (!AllowsMasks)
        {
            throw new InvalidOperationException("PDF/A-1 allows no soft mask (FR-PDF-303); a gradient with transparent stops is flattened first (FR-PDF-102).");
        }
    }

    private void RequireNoOpenObject()
    {
        if (_objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"Object {_objects.OpenObjectNumber} is open; soft masks are written between objects."));
        }
    }

    // The box rounded outward to 1/10,000, so that rounding never trims the mask; an empty box is [0 0 0 0], which masks everything out.
    private static long[] Round(SubListBox box)
    {
        if (box.IsEmpty || !double.IsFinite(box.MinX) || !double.IsFinite(box.MinY) || !double.IsFinite(box.MaxX) || !double.IsFinite(box.MaxY))
        {
            return [0, 0, 0, 0];
        }

        return
        [
            (long)Math.Floor(box.MinX * Units),
            (long)Math.Floor(box.MinY * Units),
            (long)Math.Ceiling(box.MaxX * Units),
            (long)Math.Ceiling(box.MaxY * Units),
        ];
    }

    private void WriteGroup(int number, long[] bounds, int shading)
    {
        PdfResourceScope resources = new();
        string name = resources.Use(PdfResourceKind.Shading, shading);
        Span<byte> content = stackalloc byte[PdfName.MaxLength + 8];
        content[0] = (byte)'/';
        int length = 1 + PdfName.Encode(name, content[1..]);
        " sh\n"u8.CopyTo(content[length..]);
        length += 4;
        _ = _streams.Write(number, content[..length], _filter, (bounds, resources), static (values, state) => WriteGroupEntries(values, state.bounds, state.resources));
    }

    private static void WriteGroupEntries(PdfValueWriter values, long[] bounds, PdfResourceScope resources)
    {
        values.WriteName("Type"u8);
        values.WriteName("XObject"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Form"u8);
        values.WriteName("BBox"u8);
        values.BeginArray();
        foreach (long bound in bounds)
        {
            values.WriteReal(bound / Units);
        }

        values.EndArray();

        // FR-PDF-094, FR-PDF-099: a transparency group in DeviceRGB, whose luminosity is taken, never a knockout group.
        values.WriteName("Group"u8);
        values.BeginDictionary();
        values.WriteName("S"u8);
        values.WriteName("Transparency"u8);
        values.WriteName("I"u8);
        values.WriteBoolean(true);
        values.WriteName("K"u8);
        values.WriteBoolean(false);
        values.WriteName("CS"u8);
        values.WriteName("DeviceRGB"u8);
        values.EndDictionary();
        values.WriteName("Resources"u8);
        resources.Write(values);
    }

    // ISO 32000-2 Table 144: << /Type /Mask /S /Luminosity /G n 0 R >>; the backdrop /BC is black, its default.
    private static void WriteDictionary(PdfValueWriter values, int group)
    {
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Mask"u8);
        values.WriteName("S"u8);
        values.WriteName("Luminosity"u8);
        values.WriteName("G"u8);
        values.WriteReference(group);
        values.EndDictionary();
    }

    // A mask by the alpha shading it paints (or the key of the content a caller paints) and its box in units of 1/10,000.
    private readonly record struct MaskKey(object Content, long MinX, long MinY, long MaxX, long MaxY);

    // The key of group content that a caller paints, kept apart from the keys of alpha shadings.
    private sealed record PaintedContent(object Key);
}
