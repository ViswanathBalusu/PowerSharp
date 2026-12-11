// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// Applies the <c>clip-path</c> and <c>mask</c> properties of an element while the render tree walks it (spec 14 section 6.9.8,
/// FR-IMG-513, FR-IMG-514): it opens the clip scopes and the layer with the soft mask that the element is drawn in, and tells the walk
/// which of them it opened, so that the walk closes them in order.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where it applies.</b> Both properties act in the user space of the element, after its own <c>transform</c>: the walk calls
/// <see cref="TryOpen"/> once the transform of the element is pushed. The clip comes first, then the mask, so the element is clipped
/// and then multiplied by the mask; opacity and blend mode of the element come after both, as in CSS Masking 1. The first layer
/// that clipping or masking opens takes the element's opacity, blend mode and isolation (<c>compositingConsumed</c>), so that the
/// blend mode acts on what lies behind the element and not on the transparent inside of the mask's layer.
/// </para>
/// <para>
/// <b>Invalid references.</b> A <c>clip-path</c> or <c>mask</c> that names no element, an element of another kind, or has a value that
/// is not <c>none</c> or <c>url(#id)</c> acts as <c>none</c> (PS1410 for an unsupported value, PS1411 for a cycle). Only a reference that
/// resolves and covers nothing hides the element.
/// </para>
/// </remarks>
internal sealed class SvgClipMask
{
    private readonly SvgBoundingBox _boxes;
    private readonly SvgClipping _clipping;
    private readonly SvgMasking _masking;

    /// <summary>Initializes the clipping and masking of one interpretation.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cascade">The cascade of the document.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="reporter">The reporter that receives PS1410, PS1411 and PS1416.</param>
    /// <param name="languages">The system languages of <c>systemLanguage</c>.</param>
    /// <param name="text">The source of glyph runs and boxes of text, or <see langword="null"/> while there is none.</param>
    /// <param name="renderer">The renderer of the content of masks.</param>
    internal SvgClipMask(
        SvgDocument document,
        Cascade cascade,
        SvgLimits limits,
        DiagnosticsReporter reporter,
        IReadOnlyList<string> languages,
        ISvgTextClipSource? text,
        ISvgContentRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(reporter);
        var nesting = new SvgNesting(limits);
        _boxes = new SvgBoundingBox(document, cascade, limits, languages, text);
        _clipping = new SvgClipping(document, cascade, limits, reporter, languages, text, _boxes, nesting);
        _masking = new SvgMasking(document, cascade, reporter, renderer, nesting);
    }

    /// <summary>Tells whether an element has a <c>clip-path</c> or <c>mask</c> property that is not <c>none</c>.</summary>
    /// <param name="style">The style of the element.</param>
    /// <returns><see langword="true"/> when <see cref="TryOpen"/> has work to do.</returns>
    internal static bool HasClipOrMask(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return !IsNone(style.GetValue(CssProperty.ClipPath)) || !IsNone(style.GetValue(CssProperty.Mask));
    }

    /// <summary>
    /// Opens the clip and mask scopes of an element on a builder whose current transform is the user space of the element.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="element">The element.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="viewportWidth">The width that percentages refer to.</param>
    /// <param name="viewportHeight">The height that percentages refer to.</param>
    /// <param name="userToViewport">The transform from the user space of the element to the nearest viewport space.</param>
    /// <param name="depth">The nesting depth of the element.</param>
    /// <param name="geometry">The geometry of the element when it is a shape, whose bounds are its bounding box, or <see langword="null"/>.</param>
    /// <param name="compositing">The opacity, blend mode and isolation of the element.</param>
    /// <param name="scopes">Receives the scopes that were opened, in order, also when the result is <see langword="false"/>.</param>
    /// <param name="compositingConsumed">Whether a layer that was opened took <paramref name="compositing"/>, so that the caller must not apply it again.</param>
    /// <returns><see langword="false"/> when the element is not rendered (its clip covers nothing or its mask hides it, or a limit dropped it).</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and the limits are strict.</exception>
    internal bool TryOpen(
        DisplayListBuilder builder,
        SvgElement element,
        SvgStyle style,
        double viewportWidth,
        double viewportHeight,
        Matrix3x2 userToViewport,
        int depth,
        Path? geometry,
        SvgCompositing compositing,
        SvgScopeList scopes,
        out bool compositingConsumed)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(scopes);
        compositingConsumed = false;
        SvgCompositing? pending = compositing;

        RectangleF? cachedBounds = null;
        bool haveBounds = false;
        RectangleF? GetBounds()
        {
            if (!haveBounds)
            {
                haveBounds = true;
                cachedBounds = geometry is not null && geometry.Bounds is { IsFinite: true } own
                    ? own
                    : _boxes.Compute(element, style, viewportWidth, viewportHeight);
            }

            return cachedBounds;
        }

        Func<RectangleF?> bounds = GetBounds;
        var space = new SvgClipSpace(bounds, viewportWidth, viewportHeight, Matrix3x2.Identity, 0);
        bool ok = true;
        if (_clipping.TryResolveProperty(style, space, out SvgClipPlan? plan) && plan is not null)
        {
            ok = _clipping.Emit(plan, builder, scopes, ref pending);
        }

        if (ok)
        {
            SvgMaskStatus status = _masking.TryCreate(style, bounds, viewportWidth, viewportHeight, userToViewport, depth, builder, out SoftMask? mask);
            if (status == SvgMaskStatus.NotRendered)
            {
                ok = false;
            }
            else if (status == SvgMaskStatus.Created)
            {
                SvgCompositing? taken = pending;
                builder.PushLayer(new LayerParams(taken?.Opacity ?? 1f, taken?.Blend ?? BlendMode.Normal, isolated: true, mask: mask));
                scopes.Add(SvgScopeKind.Layer);
                pending = null;
            }
        }

        compositingConsumed = pending is null;
        return ok;
    }

    private static bool IsNone(string value)
    {
        return SvgReferences.Parse(value, out _) == SvgReferenceKind.None;
    }
}
