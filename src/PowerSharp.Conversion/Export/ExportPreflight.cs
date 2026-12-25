// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;

namespace PowerSharp.Conversion.Export;

/// <summary>Runs the lint rules of a format before its export (spec 27 section 12.5, FR-PDF-485, FR-PDF-488), with what the request says about slides, title, language and options.</summary>
internal static class ExportPreflight
{
    // The rest is counted by the rules, so that the result of a great presentation stays readable.
    private const int MaxFindingsPerRule = 20;

    /// <summary>Checks a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="format">The name of the format.</param>
    /// <param name="selected">The 1-based positions of the selected slides, hidden ones included.</param>
    /// <param name="includeHidden">Whether the hidden ones of them are exported.</param>
    /// <param name="options">The options of the exporter, or <see langword="null"/> for its defaults.</param>
    /// <param name="profile">The profile of a PDF file, or <see langword="null"/>.</param>
    /// <param name="rendering">The options that the layout is measured with; they have the fonts.</param>
    /// <param name="isTrial">Whether no export follows, so that the rules also look for what the exporter itself would report.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>The findings as JSON, each with its suggested operations.</returns>
    public static IReadOnlyList<JsonElement> Run(
        Presentation presentation, string format, IReadOnlyList<int> selected, bool includeHidden, object? options, PdfProfile? profile, RenderOptions rendering, bool isTrial, CancellationToken ct)
    {
        using var measurement = new LayoutMeasurement(rendering);
        LintRuleRegistryBuilder rules = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement));
        foreach (ILintRuleModule module in ExportLintModules.All)
        {
            rules = rules.Add(module);
        }

        var linter = new DeckLinter(rules.Build());
        var pdf = options as PdfExportOptions;
        LintReport report = linter.Lint(
            presentation,
            new LintOptions
            {
                Profile = "export:" + format + (profile is null ? string.Empty : ":" + profile.Compliance),
                OnlyEnabledRules = true,
                MaxFindingsPerRule = MaxFindingsPerRule,
                Export = new ExportLintSettings
                {
                    Slides = selected.Select(position => presentation.Slides[position - 1]).ToHashSet(),
                    IncludeHidden = includeHidden,
                    EmbedsObjects = pdf?.Attachments.EmbedOleData == true,
                    Language = pdf is null ? null : DocumentMetadata.GetLanguage(presentation, pdf.Metadata),
                    Title = pdf is null ? null : DocumentMetadata.GetInformation(presentation, pdf.Metadata).Title,
                    SufficientResolution = pdf is null ? null : pdf.Images.SufficientResolution ?? 0,
                    // Without options of its own a rule that needs fonts takes those of the host.
                    Options = options ?? rendering,
                    SkipsTrials = !isTrial,
                },
            },
            ct);
        return [.. report.Findings.Select(static finding => Read(finding.ToJson(OperationRegistry.Core)))];
    }

    private static JsonElement Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
