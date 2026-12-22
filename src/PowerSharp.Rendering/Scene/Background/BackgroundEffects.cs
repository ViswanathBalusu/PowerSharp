// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Opens the layer of the effects of a background over the white page (FR-SCN-184).</summary>
internal sealed class BackgroundEffects : IBackgroundEffects
{
    public void Open(PageBuildState page, EffectProperties effects)
    {
        SizeF size = PageGeometry.GetSize(page.Snapshot, page.Request.Page);
        var placement = new EffectPlacement(Matrix3x2.Identity, size, 0);
        _ = new EffectScope(page, placement, () => ShapeOutline.OfBox(size).Boundary, page.PageElement).Open(effects, hasBounds: true);
    }
}