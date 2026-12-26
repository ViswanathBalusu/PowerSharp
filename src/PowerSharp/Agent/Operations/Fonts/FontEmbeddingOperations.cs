// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PowerSharp.Formats;

namespace PowerSharp.AgentInterface.Operations.Fonts;

/// <summary>Embeds a font (spec 12 section 12.3, FR-LYT-453). It needs the layout services of the rendering package.</summary>
public sealed record EmbedFontOperation() : DeckOperation("embedFont")
{
    /// <summary>Gets the name of an installed typeface, of which every style is embedded. Give exactly one of this and <see cref="Data"/>.</summary>
    public string? Typeface { get; init; }

    /// <summary>Gets a font file as a data URI: TTF, OTF, WOFF, WOFF2 or a collection, of which the first font counts.</summary>
    public string? Data { get; init; }

    /// <summary>Gets which characters are embedded.</summary>
    [JsonConverter(typeof(FontEmbeddingScopeConverter))]
    public FontEmbeddingScope Scope { get; init; }
}

/// <summary>Removes the embedded fonts of a typeface (spec 12 section 12.3, FR-LYT-453); text that names it is not changed.</summary>
public sealed record RemoveEmbeddedFontOperation() : DeckOperation("removeEmbeddedFont")
{
    /// <summary>Gets the typeface.</summary>
    public required string Typeface { get; init; }
}

/// <summary>Sets how fonts are embedded when the presentation is saved (spec 12 section 12.3, FR-LYT-453).</summary>
public sealed record SetFontEmbeddingOperation() : DeckOperation("setFontEmbedding")
{
    /// <summary>Gets whether the file embeds its fonts, or <see langword="null"/> to leave that.</summary>
    public bool? EmbedTrueTypeFonts { get; init; }

    /// <summary>Gets which characters are embedded, or <see langword="null"/> to leave that.</summary>
    [JsonConverter(typeof(FontEmbeddingScopeConverter))]
    public FontEmbeddingScope? Scope { get; init; }
}

/// <summary>Leaves only the used characters in the embedded fonts (spec 12 section 12.3, FR-LYT-453). It needs the layout services of the rendering package.</summary>
public sealed record CompressEmbeddedFontsOperation() : DeckOperation("compressEmbeddedFonts");

internal sealed class FontEmbeddingScopeConverter() : JsonStringEnumConverter<FontEmbeddingScope>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class FontEmbeddingOperations
{
    // The largest font file of a request; the services read none that is larger than Font.MaxFileSize.
    internal const int MaxDataBytes = 64 * 1024 * 1024;

    // The fonts that the validator found, so that they are read once.
    private static readonly ConditionalWeakTable<EmbedFontOperation, FontSource> s_sources = [];

    public static void Validate(EmbedFontOperation operation, ValidationContext context)
    {
        if ((operation.Typeface is null) == (operation.Data is null))
        {
            context.Report(
                PsaCodes.SchemaViolation, "/typeface", "embedFont needs exactly one of typeface and data.", null, ["typeface", "data"], operation.Data is null ? "neither" : "both",
                "Give the name of an installed font in typeface, or a font file in data.");
            return;
        }

        if (context.Layout.FontEmbedding is not IFontEmbedder embedder)
        {
            FontOperationErrors.NeedsLayout(context, "embedFont");
            return;
        }

        FontSource? source;
        if (operation.Typeface is { } typeface)
        {
            if (!CheckName(context, typeface, "/typeface"))
            {
                return;
            }

            source = embedder.Find(context.Presentation, typeface);
        }
        else
        {
            source = Decode(context, operation.Data!) is { } data ? embedder.Read(data) : null;
        }

        if (source is not null && FontOperationErrors.CheckReady(context, operation.Data is null ? "/typeface" : "/data", source, operation.Typeface ?? string.Empty))
        {
            s_sources.AddOrUpdate(operation, source);
        }
    }

    public static void Apply(EmbedFontOperation operation, ApplyContext context)
    {
        if (!s_sources.TryGetValue(operation, out FontSource? source))
        {
            throw new InvalidOperationException("The font was not found by the validator.");
        }

        EmbeddedFont font = ((IFontEmbedder)context.Layout.FontEmbedding!).Embed(context.Presentation, source, operation.Scope);
        context.ReportChanged(ElementRef.Deck);
        context.ReportData(ToData(new JsonObject { ["typeface"] = font.Typeface, ["styles"] = Names(source.Styles), ["subset"] = font.IsSubset }));
    }

    public static void Validate(RemoveEmbeddedFontOperation operation, ValidationContext context)
    {
        if (CheckName(context, operation.Typeface, "/typeface")
            && !context.Presentation.FontsForReading.EmbeddedFonts.Any(font => string.Equals(font.Typeface, operation.Typeface, StringComparison.OrdinalIgnoreCase)))
        {
            FontOperationErrors.NotEmbedded(context, "/typeface", operation.Typeface);
        }
    }

    public static void Apply(RemoveEmbeddedFontOperation operation, ApplyContext context)
    {
        _ = context.Presentation.FontsForReading.RemoveEmbeddedFont(operation.Typeface);
        context.ReportChanged(ElementRef.Deck);
    }

    public static void Validate(SetFontEmbeddingOperation operation, ValidationContext context)
    {
        if (operation.EmbedTrueTypeFonts is null && operation.Scope is null)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/embedTrueTypeFonts", "setFontEmbedding has nothing to set.", null, ["embedTrueTypeFonts", "scope"], "neither", "Give embedTrueTypeFonts, scope or both.");
        }
    }

    public static void Apply(SetFontEmbeddingOperation operation, ApplyContext context)
    {
        // A dry run comes here too and must leave no new object; the detached view changes the same state.
        PresentationFonts fonts = context.Presentation.FontsForReading;
        fonts.EmbedTrueTypeFonts = operation.EmbedTrueTypeFonts ?? fonts.EmbedTrueTypeFonts;
        if (operation.Scope is { } scope)
        {
            fonts.EmbedScope = scope;
        }

        context.ReportChanged(ElementRef.Deck);
    }

    public static void Validate(CompressEmbeddedFontsOperation operation, ValidationContext context)
    {
        _ = operation;
        if (context.Layout.FontEmbedding is not IFontEmbedder)
        {
            FontOperationErrors.NeedsLayout(context, "compressEmbeddedFonts");
        }
    }

    public static void Apply(CompressEmbeddedFontsOperation operation, ApplyContext context)
    {
        _ = operation;
        (IReadOnlyList<string> compressed, IReadOnlyList<string> kept) = ((IFontEmbedder)context.Layout.FontEmbedding!).Compress(context.Presentation);
        context.ReportChanged(ElementRef.Deck);
        context.ReportData(ToData(new JsonObject { ["compressed"] = Names(compressed), ["kept"] = Names(kept) }));
    }

    internal static bool CheckName(ValidationContext context, string name, string pointer)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            return true;
        }

        context.Report(PsaCodes.ValueOutOfRange, pointer, "The name of the typeface is empty.", null, ["a typeface name"], "an empty name", "Give the family name, such as Aptos.");
        return false;
    }

    internal static JsonElement ToData(JsonObject data)
    {
        return JsonElement.Parse(data.ToJsonString());
    }

    internal static JsonArray Names(IReadOnlyList<string> names)
    {
        return new JsonArray([.. names.Select(static name => (JsonNode)JsonValue.Create(name))]);
    }

    private static byte[]? Decode(ValidationContext context, string data)
    {
        int comma = data.IndexOf(',', StringComparison.Ordinal);
        if (!data.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || comma < 0 || !data.AsSpan(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
        {
            FontOperationErrors.Unreadable(context, "/data");
            return null;
        }

        ReadOnlySpan<char> text = data.AsSpan(comma + 1);
        if (text.Length / 4L * 3 > MaxDataBytes)
        {
            FontOperationErrors.TooLarge(context, "/data", MaxDataBytes);
            return null;
        }

        byte[] buffer = new byte[(text.Length / 4 * 3) + 3];
        if (!Convert.TryFromBase64Chars(text, buffer, out int written) || written == 0)
        {
            FontOperationErrors.Unreadable(context, "/data");
            return null;
        }

        return buffer.AsSpan(0, written).ToArray();
    }
}
