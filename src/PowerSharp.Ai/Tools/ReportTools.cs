// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Inspection;
using PowerSharp.SecurityScanning;

namespace PowerSharp.Ai;

/// <summary>How a tool writes a report (FR-ENH-906).</summary>
internal enum ReportFormat
{
    /// <summary>The report of the tool.</summary>
    Json,

    /// <summary>A SARIF 2.1.0 log.</summary>
    Sarif,
}

/// <summary>What the tools that report on a deck share: they read, say where something is, and never do anything about it (FR-ENH-902, FR-ENH-903).</summary>
internal static class Reports
{
    internal const string FormatProperty = """
        "format": { "type": "string", "enum": ["json", "sarif"], "default": "json", "description": "json for the report, or sarif for a SARIF 2.1.0 log of the findings in the member sarif." }
        """;

    /// <summary>The refs of a SARIF log are inside of its locations, so what is left out is only counted.</summary>
    private static readonly TrimmableList s_results = TrimmableList.Plain("sarif.runs.0.results");

    /// <summary>The property with the categories of a report.</summary>
    internal static string CategoriesProperty<T>(IEnumerable<T> values, string description)
        where T : struct, Enum
    {
        string names = string.Join(",", values.Select(static value => "\"" + NameOf(value) + "\""));
        return "\"categories\": { \"type\": \"array\", \"minItems\": 1, \"items\": { \"type\": \"string\", \"enum\": [" + names + "] }, \"description\": \"" + description + "\" }";
    }

    internal static string NameOf<T>(T value)
        where T : struct, Enum
    {
        return JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    }

    /// <summary>The schema of a report or, in the member <c>sarif</c>, of a SARIF log.</summary>
    internal static JsonElement Schema(string name)
    {
        JsonObject schema = JsonNode.Parse(ToolSchemas.Published(
            name,
            """
            "sarif": { "type": "object", "description": "The SARIF 2.1.0 log, when format is sarif. It takes the place of all other members." }
            """).GetRawText())!.AsObject();
        JsonNode? required = schema["required"];
        _ = schema.Remove("required");
        schema["anyOf"] = new JsonArray(new JsonObject { ["required"] = required }, new JsonObject { ["required"] = new JsonArray("sarif") });
        return JsonElement.Parse(schema.ToJsonString());
    }

    /// <summary>Makes the outcome of a report, or ends the call with the error of the request.</summary>
    internal static ToolOutcome Finish(
        ToolsetOptions options, DeckHandle deck, string? report, (string? Code, string? Pointer, string? Message) error, ReportFormat format, params ReadOnlySpan<TrimmableList> lists)
    {
        if (report is null)
        {
            throw new ToolFailureException(new ToolError(error.Code!, error.Message!) { Pointer = error.Pointer ?? string.Empty, Hint = PsaCodes.DefaultHint(error.Code!) });
        }

        var budget = new ResultBudget(options.MaxResultTokens, options.Tokens);
        string text = format == ReportFormat.Sarif ? budget.Fit("{\"sarif\":" + ToolJson.Write(ToolJson.Read(report)) + "}", s_results) : budget.Fit(report, lists);
        return new ToolOutcome(text) { Deck = deck };
    }
}

/// <summary><c>inspect_document</c>: what a deck carries besides its visible content (FR-ENH-080).</summary>
internal sealed class InspectTool(ToolsetOptions options) : Tool<ScanArguments>(s_definition.Value, options, ToolJsonContext.Default.ScanArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "inspect_document",
        "Inspect document",
        "Lists what a deck carries besides its visible content: notes, comments, hidden slides, personal properties, embedded files, links, macros. It has counts and refs, never the values. Remove it with the operation sanitizeDocument. Example: {}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            {{Reports.CategoriesProperty(InspectionOptions.AllCategories, "What to look for; the usual categories by default.")}},
            {{Reports.FormatProperty}}
            """),
        Reports.Schema("inspection-report"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(ScanArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(
            ResolveDeck(arguments.Deck),
            deck =>
            {
                InspectDocumentResult result = InspectDocumentTool.Run(deck.Presentation, arguments.Categories, Reports.NameOf(arguments.Format));
                return Reports.Finish(Options, deck.Handle, result.Report, (result.ErrorCode, result.JsonPointer, result.ErrorMessage), arguments.Format, TrimmableList.OfMany("findings", "refs"));
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>scan_security</c>: active content, disguised files and deceptive links (FR-ENH-200).</summary>
internal sealed class ScanTool(ToolsetOptions options) : Tool<ScanArguments>(s_definition.Value, options, ToolJsonContext.Default.ScanArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "scan_security",
        "Scan security",
        "Looks for macros, programs in embedded objects, controls, external links and links that deceive. It opens no link and runs nothing, and does not say that a file is safe: read notice and gaps. Example: {\"categories\":[\"macros\",\"hyperlinks\"]}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            {{Reports.CategoriesProperty(ScanOptions.AllChecks, "The checks to run; all of them by default.")}},
            {{Reports.FormatProperty}}
            """),
        Reports.Schema("security-report"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(ScanArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(
            ResolveDeck(arguments.Deck),
            deck =>
            {
                ScanSecurityResult result = ScanSecurityTool.Run(deck.Presentation, arguments.Categories, Reports.NameOf(arguments.Format), cancellationToken);
                return Reports.Finish(
                    Options, deck.Handle, result.Report, (result.ErrorCode, result.JsonPointer, result.ErrorMessage), arguments.Format, TrimmableList.OfMany("findings", "refs"), TrimmableList.OfMany("gaps", "refs"));
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>check_accessibility</c>: a deck against WCAG 2.2 or EN 301 549 (FR-ENH-220).</summary>
internal sealed class CheckAccessibilityReportTool(ToolsetOptions options) : Tool<AccessibilityArguments>(s_definition.Value, options, ToolJsonContext.Default.AccessibilityArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "check_accessibility",
        "Check accessibility",
        "Checks a deck against WCAG 2.2 or EN 301 549, criterion by criterion, and says what a person still has to look at. Example: {\"standard\":\"en301549\"}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "standard": { "type": "string", "enum": ["wcag22", "en301549"], "default": "wcag22", "description": "Whose numbers name the criteria." },
            {{Reports.FormatProperty}}
            """),
        Reports.Schema("accessibility-report"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(AccessibilityArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(
            ResolveDeck(arguments.Deck),
            deck =>
            {
                CheckAccessibilityResult result = CheckAccessibilityTool.Run(
                    deck.Presentation, arguments.Standard, Reports.NameOf(arguments.Format), deck.Linter.Registry, cancellationToken);
                return Reports.Finish(Options, deck.Handle, result.Report, (result.ErrorCode, result.JsonPointer, result.ErrorMessage), arguments.Format, TrimmableList.Plain("criteria"));
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>check_brand_kit</c>: fonts, colors, logos and positions against a brand kit or a template (FR-ENH-102).</summary>
internal sealed class CheckBrandTool(ToolsetOptions options) : Tool<BrandArguments>(s_definition.Value, options, ToolJsonContext.Default.BrandArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "check_brand_kit",
        "Check brand kit",
        "Checks a deck against the fonts, colors, logos and positions of a brand kit. Give either kit or fromTemplate. get_schema with brand-kit has the members of a kit. Example: {\"kit\":{\"allowedFonts\":[\"Aptos\"]}}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "kit": { "type": "object", "description": "The brand kit; its schema is brand-kit." },
            "fromTemplate": { "type": "string", "description": "Handle of an open deck whose theme and layouts are the kit." },
            {{Reports.FormatProperty}}
            """),
        Reports.Schema("lint-report"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(BrandArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        if (arguments.Kit is null == arguments.FromTemplate is null)
        {
            throw new ToolFailureException(ToolError.Argument(arguments.Kit is null ? "/kit" : "/fromTemplate", "Give either kit or fromTemplate."));
        }

        DeckHandle target = ResolveDeck(arguments.Deck);

        // One deck at a time, so that two calls with the same decks the other way round cannot wait for each other.
        JsonElement kit = arguments.Kit ?? JsonElement.Parse(await KitOfAsync(arguments.FromTemplate!, cancellationToken).ConfigureAwait(false));
        return await Session.UseAsync(
            target,
            deck =>
            {
                CheckBrandKitResult result = CheckBrandKitTool.Run(
                    deck.Presentation, kit, arguments.Format == ReportFormat.Sarif ? BrandReportFormat.Sarif : BrandReportFormat.Json, cancellationToken);
                return Reports.Finish(
                    Options, deck.Handle, result.Report, (result.ErrorCode, result.JsonPointer, result.ErrorMessage), arguments.Format, TrimmableList.Of("notes", "ref"), TrimmableList.Of("findings", "ref"));
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<string> KitOfAsync(string template, CancellationToken cancellationToken)
    {
        DeckHandle handle = DeckHandle.TryParse(template, out DeckHandle found) && Session.Contains(found)
            ? found
            : throw new ToolFailureException(ToolError.NoDeck(template) with { Pointer = "/fromTemplate" });
        return await Session.UseAsync(handle, static deck => deck.Presentation.DeriveBrandKit().ToJson(), cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>derive_brand_kit</c>: the brand kit that the theme and the layouts of a deck are (FR-ENH-903).</summary>
internal sealed class DeriveBrandTool(ToolsetOptions options) : Tool<DeckArguments>(s_definition.Value, options, ToolJsonContext.Default.DeckArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "derive_brand_kit",
        "Derive brand kit",
        "Makes a brand kit of the theme and the layouts of a deck: fonts, colors, logos and title positions. Use it with check_brand_kit and the operation applyBrandKit. Example: {}",
        ToolSchemas.Input(ToolSchemas.DeckProperty),
        ToolSchemas.Published("brand-kit"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(DeckArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(
            ResolveDeck(arguments.Deck),
            deck => new ToolOutcome(new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(deck.Presentation.DeriveBrandKit().ToJson())) { Deck = deck.Handle },
            cancellationToken).ConfigureAwait(false);
    }
}
