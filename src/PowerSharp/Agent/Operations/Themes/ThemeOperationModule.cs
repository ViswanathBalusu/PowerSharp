// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.Operations.Package;

namespace PowerSharp.AgentInterface.Operations.Themes;

/// <summary>The operations on themes, color maps, theme overrides and shape styles (S08.08).</summary>
internal sealed class ThemeOperationModule : IOperationModule
{
    private ThemeOperationModule()
    {
    }

    internal static ThemeOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new ThemeOperationModule());

    /// <inheritdoc/>
    public string Name => "PowerSharp.Themes";

    /// <inheritdoc/>
    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<ApplyThemeOperation>("applyTheme", "Themes", OperationFlags.None, ThemeJsonContext.Default.ApplyThemeOperation, static () => Schema("applyTheme"), ThemeOps.ValidateApplyTheme, ThemeOps.ApplyApplyTheme),
        new OperationDescriptor<ApplyDesignOperation>("applyDesign", "Themes", OperationFlags.Destructive, ThemeJsonContext.Default.ApplyDesignOperation, static () => Schema("applyDesign"), ThemeOps.ValidateApplyDesign, ThemeOps.ApplyApplyDesign),
        new OperationDescriptor<ApplyColorVariantOperation>("applyColorVariant", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.ApplyColorVariantOperation, static () => Schema("applyColorVariant"), ThemeOps.ValidateVariant, ThemeOps.ApplyVariant),
        new OperationDescriptor<RenameThemeOperation>("renameTheme", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.RenameThemeOperation, static () => Schema("renameTheme"), ThemeOps.ValidateRename, ThemeOps.ApplyRename),
        new OperationDescriptor<SetThemeColorsOperation>("setThemeColors", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.SetThemeColorsOperation, static () => Schema("setThemeColors"), ThemeComponentOps.ValidateColors, ThemeComponentOps.ApplyColors),
        new OperationDescriptor<SetThemeFontsOperation>("setThemeFonts", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.SetThemeFontsOperation, static () => Schema("setThemeFonts"), ThemeComponentOps.ValidateFonts, ThemeComponentOps.ApplyFonts),
        new OperationDescriptor<SetThemeFormatStyleOperation>("setThemeFormatStyle", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.SetThemeFormatStyleOperation, static () => Schema("setThemeFormatStyle"), ThemeComponentOps.ValidateStyle, ThemeComponentOps.ApplyStyle),
        new OperationDescriptor<SetColorMapOperation>("setColorMap", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.SetColorMapOperation, static () => Schema("setColorMap"), ThemeComponentOps.ValidateColorMap, ThemeComponentOps.ApplyColorMap),
        new OperationDescriptor<SetThemeOverrideOperation>("setThemeOverride", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.SetThemeOverrideOperation, static () => Schema("setThemeOverride"), ThemeComponentOps.ValidateOverride, ThemeComponentOps.ApplyOverride),
        new OperationDescriptor<ClearThemeOverrideOperation>("clearThemeOverride", "Themes", OperationFlags.Destructive | OperationFlags.Idempotent, ThemeJsonContext.Default.ClearThemeOverrideOperation, static () => Schema("clearThemeOverride"), ThemeComponentOps.ValidateClearOverride, ThemeComponentOps.ApplyClearOverride),
        new OperationDescriptor<SetShapeStyleOperation>("setShapeStyle", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.SetShapeStyleOperation, static () => Schema("setShapeStyle"), ThemeComponentOps.ValidateShapeStyle, ThemeComponentOps.ApplyShapeStyle),
        new OperationDescriptor<ConvertColorsToThemeOperation>("convertColorsToTheme", "Themes", OperationFlags.Idempotent, ThemeJsonContext.Default.ConvertColorsToThemeOperation, static () => Schema("convertColorsToTheme"), ConvertColorsOps.Validate, ConvertColorsOps.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

/// <summary>The rules of the schemas of the theme operations.</summary>
internal static class ThemeSchemaConstraints
{
    private const string Colors = """{ "type": "object", "description": "Colors by slot.", "properties": { "dark1": @, "light1": @, "dark2": @, "light2": @, "accent1": @, "accent2": @, "accent3": @, "accent4": @, "accent5": @, "accent6": @, "hyperlink": @, "followedHyperlink": @ }, "additionalProperties": false, "minProperties": 1 }""";
    private const string Color = """{ "type": [ "string", "object" ] }""";
    private const string FontSet = """{ "type": "object", "properties": { "latin": { "type": "string" }, "eastAsian": { "type": "string" }, "complexScript": { "type": "string" }, "scripts": { "type": "object", "additionalProperties": { "type": [ "string", "null" ] } } }, "additionalProperties": false }""";

    /// <summary>Adds the rules of the operations of this module.</summary>
    /// <param name="core">The rules so far.</param>
    /// <returns>All rules.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        string colors = Colors.Replace("@", Color, StringComparison.Ordinal);
        SharedSchemaDefinition[] definitions =
        [
            new("themeVariant", typeof(ThemeVariantJson), """{ "description": "A color variant: its name or index.", "anyOf": [ { "type": "string" }, { "type": "integer", "minimum": 0 } ] }"""),
            new("themeColors", typeof(ThemeColorsJson), """{ "description": "Theme colors by slot, or inherit in an override.", "anyOf": [ { "const": "inherit" }, """ + colors + " ] }"),
            new("themeOverrideFonts", typeof(ThemeOverrideFontsJson), """{ "description": "Theme fonts of an override, or inherit.", "anyOf": [ { "const": "inherit" }, { "type": "object", "properties": { "major": """ + FontSet + """, "minor": """ + FontSet + """ }, "additionalProperties": false } ] }"""),
            new("themeStyleValue", typeof(ThemeStyleValueJson), """{ "description": "A fill, line or effects specification.", "type": [ "string", "object" ] }"""),
            new("colorMap", typeof(ColorMapJson), """{ "description": "A color map: default, inverted, master or all twelve names with their slots.", "type": [ "string", "object" ] }"""),
            new("stylePart", typeof(StylePartJson), """{ "description": "index and color for line, fill and effect; collection and color for the font; null resets.", "type": [ "object", "null" ], "properties": { "index": { "type": "integer", "minimum": 0 }, "collection": { "enum": [ "major", "minor", "none" ] }, "color": { "type": [ "string", "object" ] } }, "additionalProperties": false }"""),
        ];
        SchemaConstraint[] constraints =
        [
            Example(typeof(ApplyThemeOperation), """{ "op": "applyTheme", "theme": { "builtIn": "Office" } }"""),
            Example(typeof(ApplyDesignOperation), """{ "op": "applyDesign", "template": { "deck": "brand" } }"""),
            Example(typeof(ApplyColorVariantOperation), """{ "op": "applyColorVariant", "variant": 0 }"""),
            Example(typeof(RenameThemeOperation), """{ "op": "renameTheme", "master": "master:2147483648", "name": "Contoso" }"""),
            Example(typeof(SetThemeColorsOperation), """{ "op": "setThemeColors", "colors": { "accent1": "#1F4E79", "accent2": "#C55A11" } }"""),
            Example(typeof(SetThemeFontsOperation), """{ "op": "setThemeFonts", "major": { "latin": "Georgia" }, "minor": { "latin": "Verdana" } }"""),
            Example(typeof(SetThemeFormatStyleOperation), """{ "op": "setThemeFormatStyle", "list": "fill", "index": 1, "value": "phClr" }"""),
            new(typeof(SetThemeFormatStyleOperation), "list", """{ "enum": [ "fill", "line", "effect", "backgroundFill" ] }"""),
            new(typeof(SetThemeFormatStyleOperation), "index", """{ "minimum": 1 }"""),
            Example(typeof(SetColorMapOperation), """{ "op": "setColorMap", "target": "slide:256", "map": "inverted" }"""),
            Example(typeof(SetThemeOverrideOperation), """{ "op": "setThemeOverride", "target": "slide:256", "colors": { "accent1": "#C00000" } }"""),
            Example(typeof(ClearThemeOverrideOperation), """{ "op": "clearThemeOverride", "target": "slide:256" }"""),
            Example(typeof(SetShapeStyleOperation), """{ "op": "setShapeStyle", "shape": "slide:256/shape:2", "fill": { "index": 1, "color": "accent2" } }"""),
            Example(typeof(ConvertColorsToThemeOperation), """{ "op": "convertColorsToTheme", "scope": "deck", "maxDeltaE": 2 }"""),
            new(typeof(ConvertColorsToThemeOperation), "maxDeltaE", """{ "minimum": 0, "maximum": 10 }"""),
        ];
        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }

    private static SchemaConstraint Example(Type type, string example)
    {
        return new SchemaConstraint(type, null, """{ "examples": [ """ + example + " ] }");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ApplyThemeOperation))]
[JsonSerializable(typeof(ApplyDesignOperation))]
[JsonSerializable(typeof(ApplyColorVariantOperation))]
[JsonSerializable(typeof(RenameThemeOperation))]
[JsonSerializable(typeof(SetThemeColorsOperation))]
[JsonSerializable(typeof(SetThemeFontsOperation))]
[JsonSerializable(typeof(SetThemeFormatStyleOperation))]
[JsonSerializable(typeof(SetColorMapOperation))]
[JsonSerializable(typeof(SetThemeOverrideOperation))]
[JsonSerializable(typeof(ClearThemeOverrideOperation))]
[JsonSerializable(typeof(SetShapeStyleOperation))]
[JsonSerializable(typeof(ConvertColorsToThemeOperation))]
internal sealed partial class ThemeJsonContext : JsonSerializerContext;
