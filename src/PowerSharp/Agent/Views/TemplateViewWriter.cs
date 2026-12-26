// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// Writes a <see cref="TemplateView"/> as compact JSON, published as schemas/agent/template-view.schema.json, and as prompt text (FR-AIX-122). The names,
/// tokens, units and escaping are those of a <see cref="DeckView"/>: colors by slot, <c>bounds</c> in EMU, layout and placeholder types as their file tokens.
/// </summary>
internal static class TemplateViewWriter
{
    private static readonly Lazy<TemplateViewJsonContext> s_context =
        new(static () => new TemplateViewJsonContext(new JsonSerializerOptions(TemplateViewJsonContext.Default.Options) { Encoder = DeckViewJsonContext.Encoder }));

    internal static string ToJson(TemplateView view)
    {
        return JsonSerializer.Serialize(Of(view), s_context.Value.TemplateViewContract);
    }

    /// <summary>
    /// Writes one line for the slide size and for each master, layout, color variant and placeholder, two spaces deeper for each level. The members and
    /// their order are those of the JSON, and names and typefaces stand in blocks of document content.
    /// </summary>
    internal static string ToPromptText(TemplateView view)
    {
        TemplateViewContract contract = Of(view);
        var text = new StringBuilder("slideSize={widthEmu=");
        _ = text.Append(Show(contract.SlideSize.WidthEmu)).Append(" heightEmu=").Append(Show(contract.SlideSize.HeightEmu)).Append(" preset=");
        UntrustedText.AppendEscaped(text, contract.SlideSize.Preset);
        _ = text.Append(" orientation=");
        UntrustedText.AppendEscaped(text, contract.SlideSize.Orientation);
        _ = text.Append("}\n").Append("themes:\n");
        foreach (TemplateThemeContract theme in contract.Themes)
        {
            Node(text, theme.Master, theme.Name);
            Colors(text, theme.Colors);
            Fonts(text, " major={latin=", theme.Major);
            Fonts(text, " minor={latin=", theme.Minor);
            _ = text.Append('\n').Append(theme.Variants is null ? string.Empty : "    variants:\n");
            foreach (TemplateVariantContract variant in theme.Variants ?? [])
            {
                _ = text.Append("      name=");
                UntrustedText.AppendBlock(text, variant.Name);
                Colors(text, variant.Colors);
                _ = text.Append('\n');
            }
        }

        _ = text.Append("layouts:\n");
        foreach (TemplateLayoutContract layout in contract.Layouts)
        {
            Node(text, layout.Ref, layout.Name);
            _ = text.Append(" type=").Append(layout.Type);
            if (layout.Hint is { } hint)
            {
                _ = text.Append(" hint=").Append(JsonNamingPolicy.CamelCase.ConvertName(hint.ToString()));
            }

            _ = text.Append('\n').Append(layout.Placeholders.Count == 0 ? string.Empty : "    placeholders:\n");
            foreach (TemplatePlaceholderContract placeholder in layout.Placeholders)
            {
                Placeholder(text, placeholder);
            }
        }

        return text.ToString();
    }

    private static void Node(StringBuilder text, ElementRef reference, string name)
    {
        _ = text.Append("  [");
        UntrustedText.AppendEscaped(text, reference.ToString());
        _ = text.Append("] name=");
        UntrustedText.AppendBlock(text, name);
    }

    private static void Colors(StringBuilder text, IReadOnlyDictionary<string, string> colors)
    {
        _ = text.Append(" colors={").AppendJoin(' ', colors.Select(static color => color.Key + "=" + color.Value)).Append('}');
    }

    private static void Fonts(StringBuilder text, string start, TemplateFontsContract fonts)
    {
        _ = text.Append(start);
        UntrustedText.AppendBlock(text, fonts.Latin);
        if (fonts.EastAsian is { } eastAsian)
        {
            _ = text.Append(" eastAsian=");
            UntrustedText.AppendBlock(text, eastAsian);
        }

        if (fonts.ComplexScript is { } complexScript)
        {
            _ = text.Append(" complexScript=");
            UntrustedText.AppendBlock(text, complexScript);
        }

        _ = text.Append('}');
    }

    private static void Placeholder(StringBuilder text, TemplatePlaceholderContract placeholder)
    {
        _ = text.Append("      type=").Append(placeholder.Type).Append(" index=").Append(Show(placeholder.Index));
        if (placeholder.Bounds is { } bounds)
        {
            _ = text.Append(" bounds={x=").Append(Show(bounds.X)).Append(" y=").Append(Show(bounds.Y))
                .Append(" cx=").Append(Show(bounds.Cx)).Append(" cy=").Append(Show(bounds.Cy)).Append('}');
        }

        if (placeholder.FontSizePt is { } size)
        {
            _ = text.Append(" fontSizePt=").Append(size.ToString("R", CultureInfo.InvariantCulture));
        }

        if (placeholder.CapacityCharacters is { } characters)
        {
            _ = text.Append(" capacityCharacters=").Append(Show(characters));
        }

        if (placeholder.CapacityLines is { } lines)
        {
            _ = text.Append(" capacityLines=").Append(Show(lines));
        }

        _ = text.Append('\n');
    }

    private static string Show(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static TemplateViewContract Of(TemplateView view)
    {
        return new TemplateViewContract
        {
            SlideSize = new TemplateSlideSizeContract
            {
                WidthEmu = view.SlideSize.WidthEmu,
                HeightEmu = view.SlideSize.HeightEmu,
                Preset = view.SlideSize.Preset,
                Orientation = view.SlideSize.Orientation,
            },
            Themes = [.. view.Themes.Select(Of)],
            Layouts = [.. view.Layouts.Select(Of)],
        };
    }

    private static TemplateThemeContract Of(TemplateTheme theme)
    {
        return new TemplateThemeContract
        {
            Master = theme.Master,
            Name = theme.Name,
            Colors = Of(theme.Colors),
            Major = Of(theme.Major),
            Minor = Of(theme.Minor),
            Variants = theme.Variants.Count == 0 ? null : [.. theme.Variants.Select(static variant => new TemplateVariantContract { Name = variant.Name, Colors = Of(variant.Colors) })],
        };
    }

    // In slot order: a dictionary that nothing is removed from keeps the order in which it was filled.
    private static Dictionary<string, string> Of(IReadOnlyList<TemplateColor> colors)
    {
        var result = new Dictionary<string, string>(colors.Count);
        foreach (TemplateColor color in colors)
        {
            result.Add(JsonNamingPolicy.CamelCase.ConvertName(color.Slot.ToString()), color.Hex);
        }

        return result;
    }

    private static TemplateFontsContract Of(TemplateFonts fonts)
    {
        return new TemplateFontsContract
        {
            Latin = fonts.Latin,
            EastAsian = fonts.EastAsian.Length == 0 ? null : fonts.EastAsian,
            ComplexScript = fonts.ComplexScript.Length == 0 ? null : fonts.ComplexScript,
        };
    }

    private static TemplateLayoutContract Of(TemplateLayout layout)
    {
        return new TemplateLayoutContract
        {
            Ref = layout.Ref,
            Name = layout.Name,
            Type = layout.Type == SlideLayoutType.Unknown ? "unknown" : SlideLayoutTypeTokens.ToToken(layout.Type),
            Hint = layout.Hint,
            Placeholders = [.. layout.Placeholders.Select(Of)],
        };
    }

    private static TemplatePlaceholderContract Of(TemplatePlaceholder placeholder)
    {
        return new TemplatePlaceholderContract
        {
            Type = placeholder.Role == PlaceholderType.Unknown ? "unknown" : PlaceholderTokens.ToToken(placeholder.Role),
            Index = placeholder.Index,
            Bounds = placeholder.Bounds is { } bounds
                ? new TemplateBoundsContract { X = bounds.X.Emu, Y = bounds.Y.Emu, Cx = bounds.Width.Emu, Cy = bounds.Height.Emu }
                : null,
            FontSizePt = placeholder.FontSizePoints,
            CapacityCharacters = placeholder.CapacityCharacters,
            CapacityLines = placeholder.CapacityLines,
            Prompt = placeholder.Prompt,
        };
    }
}

internal sealed class TemplateViewContract
{
    public required TemplateSlideSizeContract SlideSize { get; init; }

    public required IReadOnlyList<TemplateThemeContract> Themes { get; init; }

    public required IReadOnlyList<TemplateLayoutContract> Layouts { get; init; }
}

internal sealed class TemplateSlideSizeContract
{
    public required long WidthEmu { get; init; }

    public required long HeightEmu { get; init; }

    public required string Preset { get; init; }

    public required string Orientation { get; init; }
}

internal sealed class TemplateThemeContract
{
    public required ElementRef Master { get; init; }

    public required string Name { get; init; }

    public required IReadOnlyDictionary<string, string> Colors { get; init; }

    public required TemplateFontsContract Major { get; init; }

    public required TemplateFontsContract Minor { get; init; }

    public IReadOnlyList<TemplateVariantContract>? Variants { get; init; }
}

internal sealed class TemplateVariantContract
{
    public required string Name { get; init; }

    public required IReadOnlyDictionary<string, string> Colors { get; init; }
}

internal sealed class TemplateFontsContract
{
    public required string Latin { get; init; }

    public string? EastAsian { get; init; }

    public string? ComplexScript { get; init; }
}

internal sealed class TemplateLayoutContract
{
    public required ElementRef Ref { get; init; }

    public required string Name { get; init; }

    public required string Type { get; init; }

    public SlideKind? Hint { get; init; }

    public required IReadOnlyList<TemplatePlaceholderContract> Placeholders { get; init; }
}

internal sealed class TemplatePlaceholderContract
{
    public required string Type { get; init; }

    public required uint Index { get; init; }

    public TemplateBoundsContract? Bounds { get; init; }

    public double? FontSizePt { get; init; }

    public int? CapacityCharacters { get; init; }

    public int? CapacityLines { get; init; }

    public string? Prompt { get; init; }
}

internal sealed class TemplateBoundsContract
{
    public required long X { get; init; }

    public required long Y { get; init; }

    public required long Cx { get; init; }

    public required long Cy { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(TemplateViewContract))]
internal sealed partial class TemplateViewJsonContext : JsonSerializerContext;
