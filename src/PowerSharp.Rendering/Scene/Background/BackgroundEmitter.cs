// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>Applies the effects of a background (T24.04.04), registered in <see cref="SceneComponents.BackgroundEffects"/>.</summary>
internal interface IBackgroundEffects
{
    /// <summary>Opens the scopes around the fill of the background; the caller closes them.</summary>
    void Open(PageBuildState page, EffectProperties effects);
}

/// <summary>
/// Draws the background of a page (FR-SCN-073): an opaque solid one is the color of the page, any other is a fill over the white page inside an
/// artifact.
/// </summary>
internal sealed class BackgroundEmitter : IBackgroundEmitter
{
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);

    public ColorF? GetPageColor(PageBuildRequest request)
    {
        ResolvedBackground? background = BackgroundResolver.Resolve(request.Source, request.Colors.Theme);
        return background is not null && GetOpaqueColor(background, request.Colors) is { } color ? color : s_white;
    }

    public void Emit(PageBuildState page)
    {
        ResolvedBackground? background = BackgroundResolver.Resolve(page.Request.Source, page.Colors.Theme);
        if (background is null || GetOpaqueColor(background, page.Colors) is not null)
        {
            return;
        }

        SizeF size = PageGeometry.GetSize(page.Snapshot, page.Request.Page);
        DisplayListBuilder builder = page.Builder;
        var outline = new PathBuilder()
            .MoveTo(Vector2.Zero)
            .LineTo(new Vector2(size.Width, 0))
            .LineTo(new Vector2(size.Width, size.Height))
            .LineTo(new Vector2(0, size.Height))
            .Close()
            .ToPath();
        using BuilderScope artifact = builder.Artifact(ArtifactKind.Background);
        if (background.Effects is { } effects)
        {
            page.Components.BackgroundEffects?.Open(page, effects);
        }

        if (background.Fill is SolidFill solid)
        {
            ColorF color = page.Colors.Resolve(solid.Color, background.StyleColor);
            builder.FillPath(builder.AddPath(outline), builder.AddPaint(new SolidPaint(color)));
            return;
        }

        var area = new FillArea(background.Fill, outline, size, page.Colors.WithStyleColor(background.StyleColor), page.PageElement);
        if (!page.Components.TryFill(page, area))
        {
            page.ReportOnce(DiagnosticDescriptors.ContributorFallback, "background fill");
        }
    }

    private static ColorF? GetOpaqueColor(ResolvedBackground background, PageColorContext colors)
    {
        if (background is not { Fill: SolidFill solid, Effects: null })
        {
            return null;
        }

        ColorF color = colors.Resolve(solid.Color, background.StyleColor);
        return color.A >= 1f ? color : null;
    }
}
