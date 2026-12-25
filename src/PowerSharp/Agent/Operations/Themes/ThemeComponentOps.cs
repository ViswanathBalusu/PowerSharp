// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Operations.Themes;

/// <summary>Sets colors of the theme of masters.</summary>
public sealed record SetThemeColorsOperation() : DeckOperation("setThemeColors")
{
    /// <summary>Gets the ref of the master; every slide master by default.</summary>
    public string? Master { get; init; }

    /// <summary>Gets the colors by slot: <c>dark1</c>, <c>light1</c>, <c>dark2</c>, <c>light2</c>, <c>accent1</c> to <c>accent6</c>, <c>hyperlink</c>, <c>followedHyperlink</c>.</summary>
    public required ThemeColorsJson Colors { get; init; }

    /// <summary>Gets the new name of the color scheme.</summary>
    public string? Name { get; init; }
}

/// <summary>Sets fonts of the theme of masters.</summary>
public sealed record SetThemeFontsOperation() : DeckOperation("setThemeFonts")
{
    /// <summary>Gets the ref of the master; every slide master by default.</summary>
    public string? Master { get; init; }

    /// <summary>Gets the fonts of headings.</summary>
    public ThemeFontSetJson? Major { get; init; }

    /// <summary>Gets the fonts of body text.</summary>
    public ThemeFontSetJson? Minor { get; init; }

    /// <summary>Gets the new name of the font scheme.</summary>
    public string? Name { get; init; }
}

/// <summary>Replaces one style of the format scheme of masters.</summary>
public sealed record SetThemeFormatStyleOperation() : DeckOperation("setThemeFormatStyle")
{
    /// <summary>Gets the ref of the master; every slide master by default.</summary>
    public string? Master { get; init; }

    /// <summary>Gets the list: <c>fill</c>, <c>line</c>, <c>effect</c> or <c>backgroundFill</c>.</summary>
    public required string List { get; init; }

    /// <summary>Gets the position in the list, from 1.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the fill, line or effects specification.</summary>
    public required ThemeStyleValueJson Value { get; init; }
}

/// <summary>Sets the color map of a master, or of the override of a slide, layout or notes page.</summary>
public sealed record SetColorMapOperation() : DeckOperation("setColorMap")
{
    /// <summary>Gets the ref of the master, slide, layout or notes page.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the map.</summary>
    public required ColorMapJson Map { get; init; }
}

/// <summary>Sets the theme override of a slide, layout or notes page.</summary>
public sealed record SetThemeOverrideOperation() : DeckOperation("setThemeOverride")
{
    /// <summary>Gets the ref of the slide, layout or notes page.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the colors that the override changes, or <c>"inherit"</c>.</summary>
    public ThemeColorsJson? Colors { get; init; }

    /// <summary>Gets the fonts that the override changes (<c>major</c>, <c>minor</c>), or <c>"inherit"</c>.</summary>
    public ThemeOverrideFontsJson? Fonts { get; init; }
}

/// <summary>Removes the theme override of a slide, layout or notes page.</summary>
public sealed record ClearThemeOverrideOperation() : DeckOperation("clearThemeOverride")
{
    /// <summary>Gets the ref of the slide, layout or notes page.</summary>
    public required string Target { get; init; }
}

/// <summary>
/// Sets or removes the style reference of a shape. A part that is left out stays, a part that is <see langword="null"/> goes back to
/// index 0 or no font; when all four are <see langword="null"/>, the style is removed.
/// </summary>
public sealed record SetShapeStyleOperation() : DeckOperation("setShapeStyle")
{
    /// <summary>Gets the ref of the auto shape, connector or picture.</summary>
    public required string Shape { get; init; }

    /// <summary>Gets the line reference.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StylePartJson? Line { get; init; }

    /// <summary>Gets the fill reference; 1001 and up count the background fills.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StylePartJson? Fill { get; init; }

    /// <summary>Gets the effect reference.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StylePartJson? Effect { get; init; }

    /// <summary>Gets the font reference.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StylePartJson? Font { get; init; }
}

/// <summary>Validation and application of the operations on parts of themes.</summary>
internal static class ThemeComponentOps
{
    private const int MaxTypeface = 255;

    private static readonly ConditionalWeakTable<SetThemeFormatStyleOperation, object> s_styles = [];

    private static readonly Dictionary<string, ThemeColorSlot> s_slots = Enum.GetValues<ThemeColorSlot>()
        .ToDictionary(static slot => JsonNamingPolicy.CamelCase.ConvertName(slot.ToString()), static slot => slot, StringComparer.Ordinal);

    private static readonly string[] s_mapNames = ["bg1", "tx1", "bg2", "tx2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    private static readonly string[] s_lists = ["fill", "line", "effect", "backgroundFill"];

    public static void ValidateColors(SetThemeColorsOperation operation, ValidationContext context)
    {
        _ = ThemeOps.TryMasters(context, operation.Master, []);
        _ = Colors(context, operation.Colors.Value, "/colors");
        if (operation.Name is { } name)
        {
            _ = context.CheckRange<int>(name.Length, 1, ThemeOps.MaxNameLength, "/name");
        }
    }

    public static void ApplyColors(SetThemeColorsOperation operation, ApplyContext context)
    {
        List<(ThemeColorSlot Slot, ColorSpec Color)> colors = Colors(null, operation.Colors.Value, "/colors");
        foreach ((SlideBase master, Theme theme) in ThemeOps.Masters(context, operation.Master))
        {
            var reference = ElementRef.Of(master);
            context.ReportChanging(reference);
            foreach ((ThemeColorSlot slot, ColorSpec color) in colors)
            {
                theme.Colors[slot] = color;
            }

            if (operation.Name is { } name)
            {
                theme.Colors.Name = name;
            }

            context.ReportChanged(reference);
        }
    }

    public static void ValidateFonts(SetThemeFontsOperation operation, ValidationContext context)
    {
        _ = ThemeOps.TryMasters(context, operation.Master, []);
        Fonts(context, operation.Major, "/major");
        Fonts(context, operation.Minor, "/minor");
        if (operation.Name is { } name)
        {
            _ = context.CheckRange<int>(name.Length, 1, ThemeOps.MaxNameLength, "/name");
        }
    }

    public static void ApplyFonts(SetThemeFontsOperation operation, ApplyContext context)
    {
        foreach ((SlideBase master, Theme theme) in ThemeOps.Masters(context, operation.Master))
        {
            var reference = ElementRef.Of(master);
            context.ReportChanging(reference);
            Write(theme.Fonts.Major, operation.Major);
            Write(theme.Fonts.Minor, operation.Minor);
            if (operation.Name is { } name)
            {
                theme.Fonts.Name = name;
            }

            context.ReportChanged(reference);
        }
    }

    public static void ValidateStyle(SetThemeFormatStyleOperation operation, ValidationContext context)
    {
        var masters = new List<(SlideBase Master, Theme Theme)>();
        bool found = ThemeOps.TryMasters(context, operation.Master, masters);
        if (!s_lists.Contains(operation.List, StringComparer.Ordinal))
        {
            context.Report(PsaCodes.SchemaViolation, "/list", "The list is not known.", null, s_lists, MessageText.Sanitize(operation.List), "Use one of the lists that expected names.");
            return;
        }

        var reader = new SpecReader(context);
        object? parsed = operation.List switch
        {
            "line" => LineRequest.Parse(reader, operation.Value.Value, "/value"),
            "effect" => EffectsRequest.Parse(reader, operation.Value.Value, "/value"),
            _ => FillRequest.Parse(reader, operation.Value.Value, "/value", FillUse.Shape),
        };
        if (parsed is FillRequest { Fill: null, Picture: null } || parsed is FillRequest { Background: true } || parsed is EffectsRequest { Inherit: true })
        {
            context.Report(
                PsaCodes.SchemaViolation, "/value", "A theme style has a value of its own.", null, ["a fill, line or effects that do not inherit"], null,
                "Give the fill, line or effects of the style.");
            return;
        }

        if (found)
        {
            foreach ((_, Theme theme) in masters)
            {
                int count = Count(theme.Formats, operation.List);
                if (operation.Index < 1 || operation.Index > count)
                {
                    string range = string.Create(CultureInfo.InvariantCulture, $"1 to {count}");
                    context.Report(
                        "PSA0805", "/index", PsaCodes.Format("PSA0805", "The " + operation.List + " style list has " + range + "."), null, [range],
                        operation.Index.ToString(CultureInfo.InvariantCulture), "Use an index of the list.");
                    break;
                }
            }
        }

        if (parsed is not null)
        {
            s_styles.AddOrUpdate(operation, parsed);
        }
    }

    public static void ApplyStyle(SetThemeFormatStyleOperation operation, ApplyContext context)
    {
        object parsed = s_styles.TryGetValue(operation, out object? value) ? value : throw new InvalidOperationException("The style was not parsed.");
        int index = operation.Index - 1;
        foreach ((SlideBase master, Theme theme) in ThemeOps.Masters(context, operation.Master))
        {
            var reference = ElementRef.Of(master);
            context.ReportChanging(reference);
            FormatScheme formats = theme.Formats;
            switch (parsed)
            {
                case LineRequest line:
                    formats.SetLineStyle(index, line.Change(formats.LineStyles[index])!);
                    break;
                case EffectsRequest effects:
                    EffectStyle style = formats.EffectStyles[index];
                    formats.SetEffectStyle(index, style with { Effects = effects.Apply(style.Effects, () => style.Effects as EffectList ?? EffectList.Empty, false) });
                    break;
                case FillRequest fill when operation.List == "fill":
                    formats.SetFillStyle(index, fill.Resolve(context, null)!);
                    break;
                case FillRequest fill:
                    formats.SetBackgroundFillStyle(index, fill.Resolve(context, null)!);
                    break;
                default:
                    break;
            }

            context.ReportChanged(reference);
        }
    }

    public static void ValidateColorMap(SetColorMapOperation operation, ValidationContext context)
    {
        if (!context.TryResolveTarget(operation.Target, "/target", out SlideBase? page))
        {
            return;
        }

        if (page is not (SlideMaster or NotesMaster or HandoutMaster or Slide or SlideLayout or NotesSlide))
        {
            context.Report(
                PsaCodes.WrongTargetKind, "/target", "The target has no color map.", operation.Target, ["a master, slide, layout or notes page"], page.GetType().Name,
                "Give the ref of a page.");
            return;
        }

        JsonElement map = operation.Map.Value;
        if (map.ValueKind == JsonValueKind.String && map.GetString() is "default" or "inverted" or "master")
        {
            if (map.ValueEquals("master"u8) && page is SlideMaster or NotesMaster or HandoutMaster)
            {
                MapError(context, "\"master\" removes an override; a master has its own map.", "master");
            }

            return;
        }

        if (map.ValueKind != JsonValueKind.Object
            || !s_mapNames.All(name => map.TryGetProperty(name, out JsonElement slot) && slot.ValueKind == JsonValueKind.String && s_slots.ContainsKey(slot.GetString()!))
            || map.EnumerateObject().Count() != s_mapNames.Length)
        {
            MapError(context, "A map is default, inverted, master or names each of " + string.Join(", ", s_mapNames) + " with a slot.", map.ValueKind.ToString());
        }
    }

    public static void ApplyColorMap(SetColorMapOperation operation, ApplyContext context)
    {
        SlideBase page = context.ResolveTarget<SlideBase>(operation.Target);
        JsonElement value = operation.Map.Value;
        ColorMap? map = value.ValueKind == JsonValueKind.Object ? Map(value) : value.GetString() switch
        {
            "default" => ColorMap.Default,
            "inverted" => ColorMap.Inverted,
            _ => null,
        };
        var reference = ElementRef.Of(page);
        context.ReportChanging(reference);
        switch (page)
        {
            case SlideMaster master:
                master.ColorMap = map!;
                break;
            case NotesMaster master:
                master.ColorMap = map!;
                break;
            case HandoutMaster master:
                master.ColorMap = map!;
                break;
            case Slide slide:
                slide.ColorMapOverride = map;
                break;
            case SlideLayout layout:
                layout.ColorMapOverride = map;
                break;
            default:
                ((NotesSlide)page).ColorMapOverride = map;
                break;
        }

        context.ReportChanged(reference);
    }

    public static void ValidateOverride(SetThemeOverrideOperation operation, ValidationContext context)
    {
        Overridable(context, operation.Target);
        if (operation.Colors is { } colors && !IsInherit(colors.Value))
        {
            _ = Colors(context, colors.Value, "/colors");
        }

        if (operation.Fonts is { } fonts && !IsInherit(fonts.Value))
        {
            var reader = new SpecReader(context);
            if (reader.Object(fonts.Value, "/fonts", "major", "minor"))
            {
                Fonts(context, FontSet(reader, fonts.Value, "major"), "/fonts/major");
                Fonts(context, FontSet(reader, fonts.Value, "minor"), "/fonts/minor");
            }
        }

        if (operation.Colors is null && operation.Fonts is null)
        {
            context.Report(PsaCodes.SchemaViolation, "", "An override changes colors, fonts or both.", null, ["colors", "fonts"], null, "Give colors or fonts, or use clearThemeOverride.");
        }
    }

    public static void ApplyOverride(SetThemeOverrideOperation operation, ApplyContext context)
    {
        SlideBase page = context.ResolveTarget<SlideBase>(operation.Target);
        var reference = ElementRef.Of(page);
        context.ReportChanging(reference);
        ThemeOverride @override = OverrideOf(page) ?? Create(page);
        if (operation.Colors is { } colors)
        {
            if (IsInherit(colors.Value))
            {
                @override.Colors = null;
            }
            else
            {
                @override.InitializeFromInherited(@override.Colors is null ? ThemeComponents.Colors : ThemeComponents.None);
                foreach ((ThemeColorSlot slot, ColorSpec color) in Colors(null, colors.Value, "/colors"))
                {
                    @override.Colors![slot] = color;
                }
            }
        }

        if (operation.Fonts is { } fonts)
        {
            if (IsInherit(fonts.Value))
            {
                @override.Fonts = null;
            }
            else
            {
                @override.InitializeFromInherited(@override.Fonts is null ? ThemeComponents.Fonts : ThemeComponents.None);
                var reader = new SpecReader(null!);
                Write(@override.Fonts!.Major, FontSet(reader, fonts.Value, "major"));
                Write(@override.Fonts.Minor, FontSet(reader, fonts.Value, "minor"));
            }
        }

        if (@override.IsEmpty)
        {
            SetOverride(page, null);
        }

        context.ReportChanged(reference);
    }

    public static void ValidateClearOverride(ClearThemeOverrideOperation operation, ValidationContext context)
    {
        Overridable(context, operation.Target);
    }

    public static void ApplyClearOverride(ClearThemeOverrideOperation operation, ApplyContext context)
    {
        SlideBase page = context.ResolveTarget<SlideBase>(operation.Target);
        if (OverrideOf(page) is null)
        {
            return;
        }

        var reference = ElementRef.Of(page);
        context.ReportChanging(reference);
        SetOverride(page, null);
        context.ReportChanged(reference);
    }

    public static void ValidateShapeStyle(SetShapeStyleOperation operation, ValidationContext context)
    {
        bool none = operation.Line is null && operation.Fill is null && operation.Effect is null && operation.Font is null;
        if (none)
        {
            context.Report(PsaCodes.SchemaViolation, "", "No part of the style is given.", null, ["line", "fill", "effect", "font"], null, "Give the parts to set, or null for all four to remove the style.");
        }

        if (!context.TryResolveTarget(operation.Shape, "/shape", out Shape? shape))
        {
            return;
        }

        if (shape is not (AutoShape or Connector or PictureFrame))
        {
            context.Report(
                "PSA0810", "/shape", PsaCodes.Format("PSA0810", "A " + shape.GetType().Name + " has no style reference."), operation.Shape,
                ["an auto shape, connector or picture"], shape.GetType().Name, "Format the shape directly with setFill and setLine.");
            return;
        }

        FormatScheme formats = TextImport.PageOf(shape)!.GetEffectiveTheme().Formats;
        var reader = new SpecReader(context);
        Matrix(context, reader, operation.Line, "/line", formats.LineStyles.Count, 0);
        Matrix(context, reader, operation.Fill, "/fill", formats.FillStyles.Count, formats.BackgroundFillStyles.Count);
        Matrix(context, reader, operation.Effect, "/effect", formats.EffectStyles.Count, 0);
        if (operation.Font is { } font && font.Value.ValueKind != JsonValueKind.Null && reader.Object(font.Value, "/font", "collection", "color"))
        {
            if (Collection(font.Value) is null)
            {
                context.Report(PsaCodes.SchemaViolation, "/font/collection", "The collection is major, minor or none.", null, ["major", "minor", "none"], null, "Give the font collection.");
            }

            _ = reader.Color(font.Value, "color", "/font");
        }
    }

    public static void ApplyShapeStyle(SetShapeStyleOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Shape);
        var reference = ElementRef.Of(shape);
        context.ReportChanging(reference);
        bool remove = new[] { operation.Line, operation.Fill, operation.Effect, operation.Font }.All(static part => part?.Value.ValueKind == JsonValueKind.Null);
        ShapeStyleReference? style = null;
        if (!remove)
        {
            style = ShapeStyleReference.Of(shape);
            if (style is null)
            {
                style = new ShapeStyleReference();
                SetStyle(shape, style);
            }

            var reader = new SpecReader(null!);
            if (operation.Line is { } line)
            {
                style.Line = Reference(reader, line.Value);
            }

            if (operation.Fill is { } fill)
            {
                style.Fill = Reference(reader, fill.Value);
            }

            if (operation.Effect is { } effect)
            {
                style.Effect = Reference(reader, effect.Value);
            }

            if (operation.Font is { } font)
            {
                style.Font = font.Value.ValueKind == JsonValueKind.Null
                    ? new FontReference(ThemeFontCollectionIndex.None, null)
                    : new FontReference(Collection(font.Value)!.Value, reader.Color(font.Value, "color", "/font"));
            }
        }
        else
        {
            SetStyle(shape, null);
        }

        context.ReportChanged(reference);
    }

    private static void SetStyle(Shape shape, ShapeStyleReference? style)
    {
        switch (shape)
        {
            case AutoShape auto:
                auto.Style = style;
                break;
            case Connector connector:
                connector.Style = style;
                break;
            default:
                ((PictureFrame)shape).Style = style;
                break;
        }
    }

    private static StyleMatrixReference Reference(SpecReader reader, JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Null
            ? new StyleMatrixReference(0, null)
            : new StyleMatrixReference(value.GetProperty("index").GetInt32(), reader.Color(value, "color", ""));
    }

    private static ThemeFontCollectionIndex? Collection(JsonElement font)
    {
        return font.TryGetProperty("collection", out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() switch
            {
                "major" => ThemeFontCollectionIndex.Major,
                "minor" => ThemeFontCollectionIndex.Minor,
                "none" => ThemeFontCollectionIndex.None,
                _ => null,
            }
            : null;
    }

    private static void Matrix(ValidationContext context, SpecReader reader, StylePartJson? part, string pointer, int count, int backgrounds)
    {
        if (part is null || part.Value.ValueKind == JsonValueKind.Null || !reader.Object(part.Value, pointer, "index", "color"))
        {
            return;
        }

        _ = reader.Color(part.Value, "color", pointer);
        int index = part.Value.TryGetProperty("index", out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : -1;
        if ((index >= 0 && index <= count) || (index > 1000 && index <= 1000 + backgrounds))
        {
            return;
        }

        string range = backgrounds > 0
            ? string.Create(CultureInfo.InvariantCulture, $"0 to {count}, or 1001 to {1000 + backgrounds}")
            : string.Create(CultureInfo.InvariantCulture, $"0 to {count}");
        context.Report(
            "PSA0809", pointer + "/index", PsaCodes.Format("PSA0809", "The theme has the indexes " + range + "."), null, [range],
            index.ToString(CultureInfo.InvariantCulture), "Use an index from " + range + "; 0 is none.");
    }

    private static void Overridable(ValidationContext context, string target)
    {
        if (context.TryResolveTarget(target, "/target", out SlideBase? page) && page is not (Slide or SlideLayout or NotesSlide))
        {
            context.Report(
                "PSA0808", "/target", PsaCodes.Format("PSA0808", "A " + page.GetType().Name + " cannot carry a theme override."), target,
                ["a slide, layout or notes page"], page.GetType().Name, "Change the theme of a master with setThemeColors or setThemeFonts.");
        }
    }

    private static ThemeOverride? OverrideOf(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.ThemeOverride,
            SlideLayout layout => layout.ThemeOverride,
            _ => ((NotesSlide)page).ThemeOverride,
        };
    }

    private static ThemeOverride Create(SlideBase page)
    {
        SetOverride(page, new ThemeOverride());
        return OverrideOf(page)!;
    }

    private static void SetOverride(SlideBase page, ThemeOverride? value)
    {
        switch (page)
        {
            case Slide slide:
                slide.ThemeOverride = value;
                break;
            case SlideLayout layout:
                layout.ThemeOverride = value;
                break;
            default:
                ((NotesSlide)page).ThemeOverride = value;
                break;
        }
    }

    private static bool IsInherit(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.String && value.ValueEquals("inherit"u8);
    }

    private static ThemeFontSetJson? FontSet(SpecReader reader, JsonElement fonts, string name)
    {
        if (!fonts.TryGetProperty(name, out JsonElement set) || set.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string pointer = "/fonts/" + name;
        return new ThemeFontSetJson
        {
            Latin = reader.Text(set, "latin", pointer),
            EastAsian = reader.Text(set, "eastAsian", pointer),
            ComplexScript = reader.Text(set, "complexScript", pointer),
            Scripts = set.TryGetProperty("scripts", out JsonElement scripts) && scripts.ValueKind == JsonValueKind.Object
                ? scripts.EnumerateObject().ToDictionary(static entry => entry.Name, static entry => entry.Value.ValueKind == JsonValueKind.Null ? null! : entry.Value.ToString(), StringComparer.Ordinal)
                : null,
        };
    }

    private static void Fonts(ValidationContext context, ThemeFontSetJson? set, string pointer)
    {
        if (set is null)
        {
            return;
        }

        foreach ((string name, string? typeface) in new[] { ("latin", set.Latin), ("eastAsian", set.EastAsian), ("complexScript", set.ComplexScript) })
        {
            if (typeface is not null)
            {
                _ = context.CheckRange<int>(typeface.Length, 0, MaxTypeface, pointer + "/" + name);
            }
        }

        foreach ((string code, string? typeface) in set.Scripts ?? new Dictionary<string, string>())
        {
            if (code.Length != 4 || !code.All(char.IsAsciiLetter))
            {
                context.Report(
                    "PSA0804", pointer + "/scripts", PsaCodes.Format("PSA0804", "A script code is four letters, such as Jpan."), null, ["a script code of four letters"],
                    MessageText.Sanitize(code), "Use an ISO 15924 code.");
            }
            else if (typeface is not null)
            {
                _ = context.CheckRange<int>(typeface.Length, 1, MaxTypeface, pointer + "/scripts/" + code);
            }
        }
    }

    private static void Write(ThemeFontCollection fonts, ThemeFontSetJson? set)
    {
        if (set is null)
        {
            return;
        }

        if (set.Latin is { } latin)
        {
            fonts.Latin = new ThemeFont(latin);
        }

        if (set.EastAsian is { } eastAsian)
        {
            fonts.EastAsian = new ThemeFont(eastAsian);
        }

        if (set.ComplexScript is { } complex)
        {
            fonts.ComplexScript = new ThemeFont(complex);
        }

        foreach ((string code, string? typeface) in set.Scripts ?? new Dictionary<string, string>())
        {
            if (typeface is null)
            {
                _ = fonts.RemoveScriptFont(code);
            }
            else
            {
                fonts.SetScriptFont(code, typeface);
            }
        }
    }

    // The colors by slot; what is wrong is reported when a context is given.
    private static List<(ThemeColorSlot Slot, ColorSpec Color)> Colors(ValidationContext? context, JsonElement value, string pointer)
    {
        var colors = new List<(ThemeColorSlot Slot, ColorSpec Color)>();
        if (value.ValueKind != JsonValueKind.Object || !value.EnumerateObject().Any())
        {
            context?.Report(PsaCodes.SchemaViolation, pointer, "The colors are an object with at least one slot.", null, [.. s_slots.Keys], value.ValueKind.ToString(), "Give colors by slot.");
            return colors;
        }

        foreach (JsonProperty member in value.EnumerateObject())
        {
            string at = pointer + "/" + member.Name;
            if (!s_slots.TryGetValue(member.Name, out ThemeColorSlot slot))
            {
                context?.Report(PsaCodes.SchemaViolation, at, "The theme has no such slot.", null, [.. s_slots.Keys], MessageText.Sanitize(member.Name), "Use the slots that expected lists.");
                continue;
            }

            ColorSpec? color = null;
            _ = member.Value.ValueKind switch
            {
                JsonValueKind.String => member.Value.GetString()!.Length <= 1024 && ColorLiteral.TryParseString(member.Value.GetString()!, out color, out _),
                JsonValueKind.Object => ColorLiteral.TryParseObject(member.Value, out color, out _),
                _ => false,
            };
            if (color is null || color.Kind == ColorKind.Scheme)
            {
                context?.Report(
                    "PSA0803", at, PsaCodes.Format("PSA0803", "A theme color is a color of its own, not a scheme reference."), null, ["a color such as #1F4E79"],
                    MessageText.Sanitize(member.Value.ToString()), "Give a literal color.");
                continue;
            }

            colors.Add((slot, color));
        }

        return colors;
    }

    private static int Count(FormatScheme formats, string list)
    {
        return list switch
        {
            "fill" => formats.FillStyles.Count,
            "line" => formats.LineStyles.Count,
            "effect" => formats.EffectStyles.Count,
            _ => formats.BackgroundFillStyles.Count,
        };
    }

    private static ColorMap Map(JsonElement value)
    {
        ThemeColorSlot Slot(string name)
        {
            return s_slots[value.GetProperty(name).GetString()!];
        }

        var map = new ColorMap
        {
            Background1 = Slot("bg1"),
            Text1 = Slot("tx1"),
            Background2 = Slot("bg2"),
            Text2 = Slot("tx2"),
            Accent1 = Slot("accent1"),
            Accent2 = Slot("accent2"),
            Accent3 = Slot("accent3"),
            Accent4 = Slot("accent4"),
            Accent5 = Slot("accent5"),
            Accent6 = Slot("accent6"),
            Hyperlink = Slot("hlink"),
            FollowedHyperlink = Slot("folHlink"),
        };
        return map;
    }

    private static void MapError(ValidationContext context, string detail, string found)
    {
        context.Report("PSA0807", "/map", PsaCodes.Format("PSA0807", detail), null, ["default", "inverted", "master", "all twelve names with a slot"], found, detail);
    }
}
