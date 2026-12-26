// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>
/// Writes the soft masks of layers (spec 27 FR-PDF-094, RR-PDF-008; ISO 32000-2 section 11.6.5.2, Table 144): an alpha or luminosity
/// <see cref="SoftMask"/> becomes the dictionary <c>&lt;&lt; /Type /Mask /S /Alpha | /Luminosity /G n 0 R … &gt;&gt;</c> whose <c>/G</c> is a
/// transparency group Form XObject with the commands of the mask sub-list. <see cref="Write"/> is the <see cref="SoftMaskFactory"/> that
/// <see cref="LayerWriter.SoftMasks"/> takes; the ExtGState of the layer names the dictionary with <c>/SMask</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The group.</b> The Form XObject is <c>&lt;&lt; /Type /XObject /Subtype /Form /BBox [...] /Group &lt;&lt; /S /Transparency /I true /K false
/// [/CS /DeviceRGB] &gt;&gt; /Resources … &gt;&gt;</c>. Its content is the commands of the sub-list, written like the content of a layer group, in
/// the space that is active where the ExtGState is applied with <c>gs</c> (section 11.6.5.2: the mask's coordinate system is the CTM at that
/// moment, and the form has no <c>/Matrix</c>), which is the space of the layer content because the page emitter writes <c>q [clip] /GSn gs
/// /Xn Do Q</c>. <c>/CS /DeviceRGB</c> is written for luminosity masks only (FR-PDF-094); an alpha mask uses the alpha of the group alone. The box is
/// the bounds of the sub-list without clips, rounded outward to 1/10,000 point, and <c>[0 0 0 0]</c> when the sub-list paints nothing, so
/// an alpha mask of nothing hides the layer. The group is isolated and never a knockout group (FR-PDF-099), which is what a mask rendered on its
/// own backdrop is.
/// </para>
/// <para>
/// <b>The dictionary.</b> <c>/S /Alpha</c> takes the alpha of the group, <c>/S /Luminosity</c> its luminosity composited on the backdrop
/// <c>/BC</c> in DeviceRGB, where the luminosity of a DeviceRGB color is 0.30 R + 0.59 G + 0.11 B. The raster backend takes the luminance of
/// BT.709 instead, so the paints, the pictures and the backdrop of such a mask are written as grays of that luminance, which a viewer gives back
/// unchanged (RR-PDF-008, D-177; <see cref="MaskLuminance"/>). The backdrop color of a
/// <see cref="SoftMask"/> has an alpha; the raster backend composites the sub-list on the backdrop premultiplied by that alpha, and since
/// luminance is linear in the channels, <c>/BC</c> is the gray of the straight color times its alpha, which gives the same mask. <c>/BC</c> is left out
/// when that is black, the default of the entry. A transfer table of the mask becomes <c>/TR</c>, a sampled function (<c>/FunctionType 0</c>) of 256
/// 8-bit samples that map the value <c>i / 255</c> to <c>table[i] / 255</c>, the 8-bit mapping that the raster backend applies; a table that maps
/// every value to itself is the same as none and is left out.
/// </para>
/// <para>
/// <b>Numbering and sharing.</b> The dictionary is numbered first, because the ExtGState that the layer writer builds next refers to it, then
/// the group (the dictionary refers to it), the objects that the group content names, and the transfer function. The objects are written
/// before the call returns, as top-level objects, so no other object may be open. A mask is written once for each distinct sub-list (by the
/// identity that <see cref="FormXObjectRegistry.KeyOf"/> gives), kind, backdrop and table, so a mask used by several layers is one object; the
/// transfer functions are shared the same way.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class SoftMaskWriter
{
    private const int InitialMaskCapacity = 1024;
    private const double Units = 10_000;

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly PdfContentWriterSettings _settings;
    private readonly PdfStreamFilter _filter;
    private readonly FormXObjectRegistry? _forms;
    private readonly TilingPatternWriter? _patterns;
    private readonly Func<PdfResourceScope, OpacityStateBinding?>? _opacityStates;
    private readonly Dictionary<MaskKey, int> _masks = [];
    private readonly Dictionary<string, int> _transferFunctions = [];
    private readonly List<object> _active = [];
    private int _clampedValues;

    /// <summary>Creates a writer.</summary>
    /// <param name="objects">The object layer that numbers the objects of the masks.</param>
    /// <param name="streams">The stream writer that writes the groups and the transfer functions.</param>
    /// <param name="contentSettings">The settings of the content writer of the pages; the mask content uses them as the content of a transparency group.</param>
    /// <param name="filter">The filter of the mask content, as for page content.</param>
    /// <param name="forms">The registry of the shared sub-lists, which the mask content may draw and whose identities name the masks, or <see langword="null"/> to inline every sub-list.</param>
    /// <param name="patterns">The writer of the tiling patterns, or <see langword="null"/> to refuse pattern paints in the mask content.</param>
    /// <param name="opacityStates">Binds the ExtGState registry to the resource scope of one mask group (T27.04.01), or <see langword="null"/> when colors with an alpha below 1 are not supported yet; the binding of the page is never passed on (FR-PDF-135).</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/>, <paramref name="streams"/> or <paramref name="contentSettings"/> is <see langword="null"/>.</exception>
    public SoftMaskWriter(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        PdfContentWriterSettings contentSettings,
        PdfStreamFilter filter,
        FormXObjectRegistry? forms = null,
        TilingPatternWriter? patterns = null,
        Func<PdfResourceScope, OpacityStateBinding?>? opacityStates = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(contentSettings);
        _objects = objects;
        _streams = streams;
        _settings = contentSettings with { InheritsGraphicsState = true, StartsTransparencyGroup = true, OpacityStates = null };
        _filter = filter;
        _forms = forms;
        _patterns = patterns;
        _opacityStates = opacityStates;
    }

    /// <summary>Gets or sets the writer of the layer groups that the mask content uses for the layers in it; <see langword="null"/> refuses layers that need a group there.</summary>
    public LayerWriter? Layers { get; set; }

    /// <summary>Gets the number of soft-mask dictionaries written so far.</summary>
    public int MaskCount => _masks.Count;

    /// <summary>Returns the number of real operands that the content writers of the mask groups clamped since the last call, for <c>PS2706</c>.</summary>
    /// <returns>The count; it starts again at zero.</returns>
    public int TakeClampedValueCount()
    {
        int count = _clampedValues;
        _clampedValues = 0;
        return count;
    }

    /// <summary>Writes the soft mask of a layer, or finds it if an equal mask was written already (the <see cref="SoftMaskFactory"/> of the layer writer).</summary>
    /// <param name="page">The page that holds the mask sub-list in its resources.</param>
    /// <param name="mask">The mask of the layer.</param>
    /// <param name="depth">The number of sub-lists and layers around the layer, which limits the nesting of the mask content.</param>
    /// <param name="ct">Checked between the commands of the mask content.</param>
    /// <returns>The reference to the soft-mask dictionary for <c>/SMask</c> of the ExtGState.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="mask"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Layers and sub-lists nest deeper than <see cref="PdfPageEmitter.MaxSubListDepth"/>.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, or the mask sub-list paints with a mask of its own sub-list, which damages the display list.</exception>
    /// <exception cref="NotSupportedException">The mask content uses a construct whose writer belongs to a later story.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public ExtGStateSoftMask Write(DisplayList page, SoftMask mask, int depth, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(mask);
        if (depth > PdfPageEmitter.MaxSubListDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Layers and sub-lists nest deeper than {PdfPageEmitter.MaxSubListDepth}."),
                nameof(depth));
        }

        object source = _forms is not null ? _forms.KeyOf(page, mask.SubList) : page.Resources.SubLists[mask.SubList];
        long? backdrop = mask.Kind == SoftMaskKind.Luminosity ? BackdropGray(mask.BackdropColor) : null;
        ReadOnlySpan<byte> table = mask.TransferTable;
        string? tableKey = IsIdentity(table) ? null : Convert.ToBase64String(table);
        MaskKey key = new(source, mask.Kind, backdrop.GetValueOrDefault(), tableKey);
        if (_masks.TryGetValue(key, out int existing))
        {
            return ExtGStateSoftMask.Of(existing);
        }

        if (_objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException("Object " + _objects.OpenObjectNumber.ToString(CultureInfo.InvariantCulture) + " is open; soft masks are written between objects.");
        }

        if (_active.Contains(source))
        {
            throw new InvalidOperationException("The sub-list of a soft mask paints with a layer whose mask it is; the display list is damaged.");
        }

        _active.Add(source);
        try
        {
            // FR-PDF-022: numbered at first reference. The ExtGState names the dictionary, the dictionary names the group, the group names its content.
            int dictionary = _objects.AllocateObjectNumber();
            int group = WriteGroup(page, mask, depth, ct);
            int transfer = tableKey is null ? 0 : WriteTransferFunction(tableKey, table);
            _objects.WriteObject(dictionary, new MaskEntries(mask.Kind, group, backdrop.GetValueOrDefault(), transfer), static (values, entries) => WriteDictionary(values, entries));
            _masks.Add(key, dictionary);
            return ExtGStateSoftMask.Of(dictionary);
        }
        finally
        {
            _active.RemoveAt(_active.Count - 1);
        }
    }

    // The luminance of the backdrop composited on black at its alpha, in units of 1/10,000 (see the remarks of the class); 0 when there is none.
    private static long BackdropGray(ColorF? backdrop)
    {
        ColorF color = backdrop ?? new ColorF(0f, 0f, 0f, 1f);
        double alpha = Math.Clamp((double)color.A, 0.0, 1.0);
        double gray = MaskLuminance.Of(Math.Clamp(color.R * alpha, 0.0, 1.0), Math.Clamp(color.G * alpha, 0.0, 1.0), Math.Clamp(color.B * alpha, 0.0, 1.0));
        return (long)Math.Round(gray * Units, MidpointRounding.AwayFromZero);
    }

    private static bool IsIdentity(ReadOnlySpan<byte> table)
    {
        if (table.IsEmpty)
        {
            return true;
        }

        for (int i = 0; i < table.Length; i++)
        {
            if (table[i] != i)
            {
                return false;
            }
        }

        return true;
    }

    private int WriteGroup(DisplayList page, SoftMask mask, int depth, CancellationToken ct)
    {
        int number = _objects.AllocateObjectNumber();
        using PooledBufferWriter buffer = new(InitialMaskCapacity);
        PdfResourceScope resources = new();
        PdfContentWriter content = new(buffer, _settings with { OpacityStates = _opacityStates?.Invoke(resources) });
        PdfPageEmitter emitter = new(content, resources, _forms, _patterns, Layers);
        (DisplayList source, SubListId commands) = mask.Kind == SoftMaskKind.Luminosity ? MaskLuminance.Convert(page, mask.SubList) : (page, mask.SubList);
        emitter.EmitSubList(source, commands, depth, ct);
        _clampedValues += content.ClampedValueCount;

        SubListBox box = SubListBounds.Compute(page, mask.SubList);
        _ = _streams.Write(number, buffer.WrittenSpan, _filter, (box, mask.Kind == SoftMaskKind.Luminosity, resources), WriteGroupEntries);
        return number;
    }

    private static void WriteGroupEntries(PdfValueWriter values, (SubListBox Box, bool Luminosity, PdfResourceScope Resources) group)
    {
        values.WriteName("Type"u8);
        values.WriteName("XObject"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Form"u8);
        values.WriteName("BBox"u8);
        values.BeginArray();
        SubListBox box = group.Box.IsEmpty ? new SubListBox(0, 0, 0, 0) : group.Box;

        // Rounded outward, so that rounding to the precision of the file never trims the content.
        values.WriteReal(Math.Floor(box.MinX * Units) / Units);
        values.WriteReal(Math.Floor(box.MinY * Units) / Units);
        values.WriteReal(Math.Ceiling(box.MaxX * Units) / Units);
        values.WriteReal(Math.Ceiling(box.MaxY * Units) / Units);
        values.EndArray();

        // FR-PDF-094, FR-PDF-099: a transparency group, in DeviceRGB when its luminosity is taken, never a knockout group.
        values.WriteName("Group"u8);
        values.BeginDictionary();
        values.WriteName("S"u8);
        values.WriteName("Transparency"u8);
        values.WriteName("I"u8);
        values.WriteBoolean(true);
        values.WriteName("K"u8);
        values.WriteBoolean(false);
        if (group.Luminosity)
        {
            values.WriteName("CS"u8);
            values.WriteName("DeviceRGB"u8);
        }

        values.EndDictionary();
        values.WriteName("Resources"u8);
        group.Resources.Write(values);
    }

    // A sampled function of one input and one output with 256 8-bit samples: the input i / 255 gives the sample i exactly, the 8-bit mapping of the mask.
    private int WriteTransferFunction(string key, ReadOnlySpan<byte> table)
    {
        if (_transferFunctions.TryGetValue(key, out int existing))
        {
            return existing;
        }

        int number = _objects.AllocateObjectNumber();
        _ = _streams.Write<object?>(number, table, _filter, null, static (values, _) => WriteFunctionEntries(values));
        _transferFunctions.Add(key, number);
        return number;
    }

    private static void WriteFunctionEntries(PdfValueWriter values)
    {
        values.WriteName("FunctionType"u8);
        values.WriteInteger(0);
        values.WriteName("Domain"u8);
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(1);
        values.EndArray();
        values.WriteName("Range"u8);
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(1);
        values.EndArray();
        values.WriteName("Size"u8);
        values.BeginArray();
        values.WriteInteger(SoftMask.TransferTableLength);
        values.EndArray();
        values.WriteName("BitsPerSample"u8);
        values.WriteInteger(8);
    }

    private static void WriteDictionary(PdfValueWriter values, MaskEntries entries)
    {
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Mask"u8);
        values.WriteName("S"u8);
        values.WriteName(entries.Kind == SoftMaskKind.Luminosity ? "Luminosity"u8 : "Alpha"u8);
        values.WriteName("G"u8);
        values.WriteReference(entries.Group);
        if (entries.Backdrop != 0)
        {
            values.WriteName("BC"u8);
            values.BeginArray();
            values.WriteReal(entries.Backdrop / Units);
            values.WriteReal(entries.Backdrop / Units);
            values.WriteReal(entries.Backdrop / Units);
            values.EndArray();
        }

        if (entries.Transfer != 0)
        {
            values.WriteName("TR"u8);
            values.WriteReference(entries.Transfer);
        }

        values.EndDictionary();
    }

    private readonly record struct MaskKey(object Source, SoftMaskKind Kind, long Backdrop, string? Table);

    private readonly record struct MaskEntries(SoftMaskKind Kind, int Group, long Backdrop, int Transfer);
}
