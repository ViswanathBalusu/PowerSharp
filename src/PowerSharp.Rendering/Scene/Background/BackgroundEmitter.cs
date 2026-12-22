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
using PowerSharp.Shapes;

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
        EffectiveBackground background = request.Source.GetEffectiveBackground();
        return GetOpaqueColor(background, request.Colors) is { } color
            ? ColorModeFilter.MapBackground(color, GetMode(background), request.Snapshot.Options.ColorMode)
            : s_white;
    }

    public void Emit(PageBuildState page)
    {
        EffectiveBackground background = page.Request.Source.GetEffectiveBackground();
        Fill fill = background.Fill.Value;
        if (fill is NoFill || GetOpaqueColor(background, page.Colors) is not null)
        {
            return;
        }

        SizeF size = PageGeometry.GetSize(page.Request);
        DisplayListBuilder builder = page.Builder;
        var outline = new PathBuilder()
            .MoveTo(Vector2.Zero)
            .LineTo(new Vector2(size.Width, 0))
            .LineTo(new Vector2(size.Width, size.Height))
            .LineTo(new Vector2(0, size.Height))
            .Close()
            .ToPath();
        using ColorModeFilter.ColorModeScope colors = ColorModeFilter.OpenBackground(builder, GetMode(background));
        if (ColorModeFilter.Of(builder) is { FillsWhite: true })
        {
            // White over the white page.
            return;
        }

        using var scope = EmissionScope.Open(builder);
        builder.BeginArtifact(ArtifactKind.Background);
        if (HasEffects(background))
        {
            page.Components.BackgroundEffects?.Open(page, background.Effects.Value);
        }

        if (fill is SolidFill solid)
        {
            ColorF color = page.Colors.Resolve(solid.Color);
            builder.FillPath(builder.AddPath(outline), builder.AddPaint(new SolidPaint(color)));
            return;
        }

        var area = new FillArea(fill, outline, size, page.Colors.Theme, page.PageElement);
        if (!page.Components.TryFill(page, area))
        {
            page.ReportOnce(DiagnosticDescriptors.ContributorFallback, "background fill");
        }
    }

    private static ColorF? GetOpaqueColor(EffectiveBackground background, PageColorContext colors)
    {
        if (background.Fill.Value is not SolidFill solid || HasEffects(background))
        {
            return null;
        }

        ColorF color = colors.Resolve(solid.Color);
        return color.A >= 1f ? color : null;
    }

    private static BlackWhiteMode? GetMode(EffectiveBackground background)
    {
        return background.Source.BackgroundOrNull?.BlackWhiteMode;
    }

    private static bool HasEffects(EffectiveBackground background)
    {
        return background.Effects.Value is not EffectList { IsEmpty: true };
    }
}
