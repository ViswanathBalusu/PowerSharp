// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Layers;

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>
/// Remembers which objects of the document use transparency, so that the writer can tell whether a page needs the page group
/// <c>/Group &lt;&lt; /S /Transparency /CS /DeviceRGB &gt;&gt;</c> (spec 27 FR-PDF-098; ISO 32000-2 section 11.6.6, Table 147): a page that
/// paints with a constant opacity below 1, a blend mode other than Normal, a soft mask, a transparency group or an image with a soft mask has
/// transparency, and so does a page that draws a Form XObject or a pattern whose own content has it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is marked.</b> The objects that carry transparency into a content stream: an ExtGState with <c>/CA</c> or <c>/ca</c> below 1, a
/// <c>/BM</c> other than Normal or an <c>/SMask</c> other than <c>/None</c> (<see cref="IsTransparent(ExtGStateParameters)"/>, marked by the
/// <see cref="ExtGStateRegistry"/> when it writes one), every transparency group Form XObject of a layer (<see cref="LayerWriter"/>), and every
/// Form XObject or pattern whose resources name a marked object (the registries that write them ask <see cref="Uses"/> when the content is
/// complete), and an image XObject with an <c>/SMask</c> (<see cref="MarkTransparent"/>, called by the image writer, S27.08).
/// </para>
/// <para>
/// <b>What a page asks.</b> <see cref="Uses"/> looks at the resource scope of the page after its content is written: the page has
/// transparency when the scope names a marked ExtGState, Form XObject, pattern or image. Because a shared Form XObject is marked once, the
/// first time it is written, a later page that only draws it gets its group too. Objects are never unmarked. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PageTransparencyTracker
{
    private readonly HashSet<int> _objects = [];
    private readonly Func<int, bool> _isMarked;

    /// <summary>Creates a tracker with nothing marked.</summary>
    public PageTransparencyTracker()
    {
        _isMarked = _objects.Contains;
    }

    /// <summary>Gets the number of objects marked so far.</summary>
    public int MarkedCount => _objects.Count;

    /// <summary>Tells whether an ExtGState with these parameters brings transparency into the content that sets it.</summary>
    /// <param name="parameters">The parameters of the ExtGState.</param>
    /// <returns><see langword="true"/> when an opacity is below 1, the blend mode is not Normal or the soft mask is not <c>/None</c>.</returns>
    public static bool IsTransparent(ExtGStateParameters parameters)
    {
        return parameters.StrokingAlphaUnits is < ExtGStateRegistry.OpaqueAlphaUnits
            || parameters.NonStrokingAlphaUnits is < ExtGStateRegistry.OpaqueAlphaUnits
            || parameters.BlendMode is { } blend && blend != BlendMode.Normal
            || parameters.SoftMask is { IsNone: false };
    }

    /// <summary>Marks an object as one that uses transparency; marking it again changes nothing.</summary>
    /// <param name="objectNumber">The object number of the ExtGState, Form XObject, pattern or image, 1 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is below 1.</exception>
    public void MarkTransparent(int objectNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(objectNumber, 1);
        _ = _objects.Add(objectNumber);
    }

    /// <summary>Tells whether an object was marked.</summary>
    /// <param name="objectNumber">The object number.</param>
    /// <returns><see langword="true"/> when <see cref="MarkTransparent"/> was called for it.</returns>
    public bool IsMarked(int objectNumber)
    {
        return _objects.Contains(objectNumber);
    }

    /// <summary>Tells whether the content stream that owns a resource scope uses transparency.</summary>
    /// <param name="resources">The resources of the page, Form XObject or pattern, complete.</param>
    /// <returns><see langword="true"/> when the scope names a marked ExtGState, Form XObject, pattern or image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resources"/> is <see langword="null"/>.</exception>
    public bool Uses(PdfResourceScope resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return _objects.Count != 0
            && (resources.UsesAny(PdfResourceKind.ExtGState, _isMarked)
                || resources.UsesAny(PdfResourceKind.Form, _isMarked)
                || resources.UsesAny(PdfResourceKind.Pattern, _isMarked)
                || resources.UsesAny(PdfResourceKind.Image, _isMarked));
    }
}
