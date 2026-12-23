// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations.Fonts;

/// <summary>The error codes of the font operations (spec 12 section 12.3, FR-LYT-455) with their hints.</summary>
internal static class FontOperationErrors
{
    public const string UnreadableCode = "PSA1201";

    public const string ForbiddenCode = "PSA1202";

    public const string NotFoundCode = "PSA1203";

    public const string UnusedCode = "PSA1204";

    public const string TooLargeCode = "PSA1205";

    public const string NotEmbeddedCode = "PSA1206";

    public const string StillOverflowsCode = "PSA1207";

    public const string NeedsLayoutCode = "PSA1208";

    private const int MostNames = 10;

    public static IReadOnlyList<string> Codes { get; } =
        [UnreadableCode, ForbiddenCode, NotFoundCode, UnusedCode, TooLargeCode, NotEmbeddedCode, StillOverflowsCode, NeedsLayoutCode];

    public static void NeedsLayout(ValidationContext context, string operation)
    {
        context.Report(
            NeedsLayoutCode, string.Empty, operation + " needs the layout services of the package PowerSharp.Rendering.",
            hint: "Reference PowerSharp.Rendering and set ApplyOptions.Layout to RenderingLayoutServices.Default.");
    }

    public static void Unreadable(ValidationContext context, string pointer)
    {
        context.Report(
            UnreadableCode, pointer, "The data is no font that can be read.", expected: ["TTF", "OTF", "TTC", "WOFF", "WOFF2"],
            hint: "Give a TrueType or OpenType font, a collection, of which the first font counts, or a WOFF or WOFF2 file as data:font/ttf;base64,<data>.");
    }

    public static void TooLarge(ValidationContext context, string pointer, long limit)
    {
        string text = TextOperationErrors.Say($"{limit} bytes");
        context.Report(TooLargeCode, pointer, "The font file is larger than " + text + ".", expected: ["at most " + text], hint: "Embed one font file of at most " + text + ", or a smaller family.");
    }

    /// <summary>Reports why a font cannot be embedded.</summary>
    public static bool CheckReady(ValidationContext context, string pointer, FontSource source, string requested)
    {
        switch (source.Status)
        {
            case FontSourceStatus.Ready:
                return true;
            case FontSourceStatus.Unreadable:
                Unreadable(context, pointer);
                return false;
            case FontSourceStatus.Forbidden:
                context.Report(
                    ForbiddenCode, pointer, "The font " + Quote(source.Typeface) + " does not allow embedding: its fsType says " + source.Permission + ".",
                    expected: ["Installable", "Editable", "PreviewAndPrint"], found: source.Permission,
                    hint: "The license of the font forbids embedding. Choose another font, or leave the font out and replace it with replaceFont.");
                return false;
            default:
                context.Report(
                    NotFoundCode, pointer, "No available font has the name " + Quote(requested) + ".", expected: source.Near, found: MessageText.Sanitize(requested),
                    hint: source.Near.Count > 0
                        ? "Families with a similar name: " + string.Join(", ", source.Near.Select(MessageText.Sanitize)) + "."
                        : "Give the font file in data, or make the font available to the layout services.");
                return false;
        }
    }

    public static void NotEmbedded(ValidationContext context, string pointer, string typeface)
    {
        string[] embedded = [.. context.Presentation.FontsForReading.EmbeddedFonts.Select(static font => MessageText.Sanitize(font.Typeface))];
        context.Report(
            NotEmbeddedCode, pointer, "The presentation does not embed " + Quote(typeface) + ".", expected: [.. embedded.Take(MostNames)], found: MessageText.Sanitize(typeface),
            hint: embedded.Length > 0 ? "Embedded typefaces: " + Join(embedded) + "." : "The presentation embeds no font, so there is nothing to remove.");
    }

    public static void Unused(ValidationContext context, string typeface, string? target)
    {
        string[] used = [.. context.Presentation.FontsForReading.GetUsedFonts().Select(static font => MessageText.Sanitize(font.Typeface)).Distinct(StringComparer.OrdinalIgnoreCase)];
        context.ReportWarning(
            UnusedCode, "/from", PsaCodes.Format(UnusedCode, "Nothing in the scope refers to " + Quote(typeface) + "."), target, [.. used.Take(MostNames)], MessageText.Sanitize(typeface),
            used.Length > 0 ? "Typefaces of the presentation: " + Join(used) + ". A typeface of the theme needs includeTheme." : "The presentation names no typeface.");
    }

    public static void StillOverflows(ApplyContext context, string target, string size, double points)
    {
        context.ReportWarning(
            StillOverflowsCode, "/target", PsaCodes.Format(StillOverflowsCode, TextOperationErrors.Say($"At {size} it is still {points:0.#} pt too high.")), target, null,
            TextOperationErrors.Say($"{points:0.#} pt"), "Shorten the text, split it over two slides with duplicateSlide and deleteParagraph, or make the shape larger.");
    }

    private static string Join(string[] names)
    {
        return string.Join(", ", names.Take(MostNames)) + (names.Length > MostNames ? TextOperationErrors.Say($" and {names.Length - MostNames} more") : string.Empty);
    }

    private static string Quote(string name)
    {
        return "\"" + MessageText.Sanitize(name) + "\"";
    }
}
