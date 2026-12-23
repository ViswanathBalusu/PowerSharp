// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// Writes a <see cref="TemplateView"/> as compact JSON (FR-AIX-122), published as schemas/agent/template-view.schema.json. The names, tokens, units and
/// escaping are those of a <see cref="DeckView"/>: colors by slot, <c>bounds</c> in EMU, layout and placeholder types as their file tokens.
/// </summary>
internal static class TemplateViewWriter
{
    private static readonly TemplateViewJsonContext s_context = new(new JsonSerializerOptions(TemplateViewJsonContext.Default.Options) { Encoder = DeckViewJsonContext.Encoder });

    internal static string ToJson(TemplateView view)
    {
        return JsonSerializer.Serialize(
            new TemplateViewContract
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
            },
            s_context.TemplateViewContract);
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
