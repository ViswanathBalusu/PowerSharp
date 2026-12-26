// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Fonts;

/// <summary>The operations on fonts and on text that has to fit (spec 12 section 12.3).</summary>
internal sealed class FontOperationModule : IOperationModule
{
    private FontOperationModule()
    {
    }

    internal static FontOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new FontOperationModule());

    public string Name => "PowerSharp.Fonts";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<ReplaceFontOperation>(
            "replaceFont", "Fonts", OperationFlags.Idempotent, FontOperationJsonContext.Default.ReplaceFontOperation,
            static () => Schema("replaceFont"), ReplaceFontOperations.Validate, ReplaceFontOperations.Apply),
        new OperationDescriptor<EmbedFontOperation>(
            "embedFont", "Fonts", OperationFlags.Idempotent, FontOperationJsonContext.Default.EmbedFontOperation,
            static () => Schema("embedFont"), FontEmbeddingOperations.Validate, FontEmbeddingOperations.Apply),
        new OperationDescriptor<RemoveEmbeddedFontOperation>(
            "removeEmbeddedFont", "Fonts", OperationFlags.Destructive, FontOperationJsonContext.Default.RemoveEmbeddedFontOperation,
            static () => Schema("removeEmbeddedFont"), FontEmbeddingOperations.Validate, FontEmbeddingOperations.Apply),
        new OperationDescriptor<SetFontEmbeddingOperation>(
            "setFontEmbedding", "Fonts", OperationFlags.Idempotent, FontOperationJsonContext.Default.SetFontEmbeddingOperation,
            static () => Schema("setFontEmbedding"), FontEmbeddingOperations.Validate, FontEmbeddingOperations.Apply),
        new OperationDescriptor<CompressEmbeddedFontsOperation>(
            "compressEmbeddedFonts", "Fonts", OperationFlags.Destructive | OperationFlags.Idempotent, FontOperationJsonContext.Default.CompressEmbeddedFontsOperation,
            static () => Schema("compressEmbeddedFonts"), FontEmbeddingOperations.Validate, FontEmbeddingOperations.Apply),
        new OperationDescriptor<FitTextOperation>(
            "fitText", "Fonts", OperationFlags.Idempotent, FontOperationJsonContext.Default.FitTextOperation,
            static () => Schema("fitText"), FitTextOperations.Validate, FitTextOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ReplaceFontOperation))]
[JsonSerializable(typeof(EmbedFontOperation))]
[JsonSerializable(typeof(RemoveEmbeddedFontOperation))]
[JsonSerializable(typeof(SetFontEmbeddingOperation))]
[JsonSerializable(typeof(CompressEmbeddedFontsOperation))]
[JsonSerializable(typeof(FitTextOperation))]
internal sealed partial class FontOperationJsonContext : JsonSerializerContext;

/// <summary>The bounds, descriptions and examples that the schemas of the font operations have beyond what their types say.</summary>
internal static class FontSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(ReplaceFontOperation), null, """{ "examples": [ { "op": "replaceFont", "from": "Calibri", "to": "Aptos", "includeTheme": true } ] }"""),
            new(typeof(ReplaceFontOperation), "from", """{ "minLength": 1 }"""),
            new(typeof(ReplaceFontOperation), "to", """{ "minLength": 1 }"""),
            new(typeof(ReplaceFontOperation), "targets", """{ "minItems": 1, "maxItems": 1000, "description": "Refs of slides, shapes, cells, texts or paragraphs; the whole deck when both are left out." }"""),
            new(typeof(ReplaceFontOperation), "slots", """{ "description": "latin, eastAsian, complexScript and symbol; all when left out." }"""),
            new(typeof(EmbedFontOperation), null, """{ "examples": [ { "op": "embedFont", "typeface": "Aptos", "scope": "usedCharacters" } ] }"""),
            new(typeof(EmbedFontOperation), "typeface", """{ "description": "An installed typeface. Give exactly one of typeface and data." }"""),
            new(typeof(EmbedFontOperation), "data", """{ "description": "A TTF, OTF, TTC, WOFF or WOFF2 file as data:font/ttf;base64,<data>." }"""),
            new(typeof(RemoveEmbeddedFontOperation), null, """{ "examples": [ { "op": "removeEmbeddedFont", "typeface": "Aptos" } ] }"""),
            new(typeof(SetFontEmbeddingOperation), null, """{ "examples": [ { "op": "setFontEmbedding", "embedTrueTypeFonts": true, "scope": "allCharacters" } ] }"""),
            new(typeof(CompressEmbeddedFontsOperation), null, """{ "examples": [ { "op": "compressEmbeddedFonts" } ] }"""),
            new(typeof(FitTextOperation), null, """{ "examples": [ { "op": "fitText", "target": "slide:256/shape:2", "mode": "shrinkFont", "minSize": "12pt" } ] }"""),
            new(typeof(FitTextOperation), "targets", """{ "minItems": 1, "maxItems": 1000, "description": "Refs of shapes or their texts." }"""),
            new(typeof(FitTextOperation), "minSize", """{ "description": "With the mode shrinkFont; 10pt when left out." }"""),
            new(typeof(FitTextOperation), "maxSize", """{ "description": "With the mode shrinkFont; the largest size of the text when left out." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}
