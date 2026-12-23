// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Tables;

/// <summary>
/// Finds the style definition of a table (FR-TBL-062, FR-TBL-063, FR-TBL-067) and turns the values of a definition, direct or references
/// into the style matrix of the theme (FR-TBL-068), into values of their own.
/// </summary>
internal static class TableStyleResolver
{
    // The page that holds the table, or null for a table that is in no presentation.
    internal static SlideBase? PageOf(Table table)
    {
        for (ModelNode? node = table.Parent; node is not null; node = node.Parent)
        {
            if (node is SlideBase page)
            {
                return page;
            }
        }

        return null;
    }

    /// <summary>
    /// The definition in effect: the inline style, the style of the table styles part with the identifier, or the one of the catalog of built-in styles,
    /// which reports PS1305. Null for no style and for an identifier without a definition, which reports PS1303.
    /// </summary>
    internal static TableStyle? Resolve(Table table)
    {
        Guid id;
        switch (table.Style)
        {
            case InlineTableStyleReference inline:
                return inline.Style;
            case TableStyleIdReference reference:
                id = reference.StyleId;
                break;
            case BuiltInTableStyleReference builtIn:
                id = BuiltInTableStyleIds.IdOf(builtIn.Style);
                break;
            default:
                return null;
        }

        if (PageOf(table)?.HomePresentation is not { } presentation)
        {
            return null;
        }

        if (presentation.TableStyles.Find(id) is { } style)
        {
            return style;
        }

        TableStyle? builtInStyle = BuiltInTableStyleCatalog.Find(id);
        if (presentation.EditDiagnostics is { } diagnostics)
        {
            Primitives.Diagnostics.DiagnosticDescriptor descriptor = builtInStyle is null ? DiagnosticDescriptors.TableStyleIDNotFound : DiagnosticDescriptors.BuiltInStyleDefinitionSupplied;
            diagnostics.Report(descriptor, deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"{descriptor.Code} {id:B}"));
        }

        return builtInStyle;
    }

    // The reference a new table gets when none is asked for: the "def" of the part, which is Medium Style 2 - Accent 1 without one.
    internal static TableStyleReference DefaultReference(TableStyleCollection styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        Guid id = styles.DefaultStyleId;
        return BuiltInTableStyleIds.TryFind(id, out BuiltInTableStyle builtIn) ? new BuiltInTableStyleReference(builtIn) : new TableStyleIdReference(id);
    }

    // A reference to nothing (index 0, a damaged theme, a table in no presentation) is no fill: the style did define the property.
    internal static Fill ResolveFill(StyledFill fill, EffectiveTheme? theme)
    {
        if (fill is DirectStyledFill direct)
        {
            return direct.Fill;
        }

        var reference = (ReferencedStyledFill)fill;
        Fill? entry = theme?.GetFillStyle(reference.Index, reference.Color);
        return entry is null ? Fill.None : Bind(entry, reference.Color);
    }

    internal static LineProperties? ResolveLine(StyledLine line, EffectiveTheme? theme)
    {
        if (line is DirectStyledLine direct)
        {
            return direct.Line;
        }

        var reference = (ReferencedStyledLine)line;
        LineProperties? entry = theme?.GetLineStyle(reference.Index, reference.Color);
        return entry?.Fill is { } fill ? entry with { Fill = Bind(fill, reference.Color) } : entry;
    }

    internal static EffectProperties ResolveEffects(StyledEffect effect, EffectiveTheme? theme)
    {
        if (effect is DirectStyledEffect direct)
        {
            return direct.Effects;
        }

        var reference = (ReferencedStyledEffect)effect;
        EffectProperties? entry = theme?.GetEffectStyle(reference.Index, reference.Color)?.Effects;
        return entry is EffectList list ? Bind(list, reference.Color) : entry ?? EffectList.Empty;
    }

    // Replaces the placeholder color of a theme entry with the color of the reference, keeping the transforms of both, so that
    // the value means the same without the reference.
    private static ColorSpec Bind(ColorSpec color, ColorSpec? placeholder)
    {
        return placeholder is not null && color.Kind == ColorKind.Scheme && color.Scheme == SchemeColor.PlaceholderColor
            ? placeholder.WithTransforms([.. placeholder.Transforms, .. color.Transforms])
            : color;
    }

    private static Fill Bind(Fill fill, ColorSpec? placeholder)
    {
        if (placeholder is null)
        {
            return fill;
        }

        switch (fill)
        {
            case SolidFill solid:
                return solid with { Color = Bind(solid.Color, placeholder) };
            case GradientFill gradient:
                var stops = new GradientStop[gradient.Stops.Count];
                for (int i = 0; i < stops.Length; i++)
                {
                    stops[i] = new GradientStop(gradient.Stops[i].Position, Bind(gradient.Stops[i].Color, placeholder));
                }

                return gradient with { Stops = stops };
            case PatternFill pattern:
                return pattern with
                {
                    Foreground = pattern.Foreground is { } foreground ? Bind(foreground, placeholder) : null,
                    Background = pattern.Background is { } background ? Bind(background, placeholder) : null,
                };
            default:
                return fill;
        }
    }

    private static EffectList Bind(EffectList effects, ColorSpec? placeholder)
    {
        if (placeholder is null)
        {
            return effects;
        }

        return effects with
        {
            FillOverlay = effects.FillOverlay is { } overlay ? overlay with { Fill = Bind(overlay.Fill, placeholder) } : null,
            Glow = effects.Glow is { } glow ? glow with { Color = Bind(glow.Color, placeholder) } : null,
            InnerShadow = effects.InnerShadow is { } inner ? inner with { Color = Bind(inner.Color, placeholder) } : null,
            OuterShadow = effects.OuterShadow is { } outer ? outer with { Color = Bind(outer.Color, placeholder) } : null,
            PresetShadow = effects.PresetShadow is { } preset ? preset with { Color = Bind(preset.Color, placeholder) } : null,
        };
    }
}
