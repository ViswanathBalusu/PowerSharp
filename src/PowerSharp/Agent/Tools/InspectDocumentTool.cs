// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Inspection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <see cref="InspectDocumentTool"/> answers: a report, or the error of an unknown category.</summary>
public sealed class InspectDocumentResult
{
    internal InspectDocumentResult(string? report, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Report = report;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the report: compact JSON of the schema <c>inspection-report</c> or a SARIF log, or <see langword="null"/> when the request is invalid.</summary>
    public string? Report { get; }

    /// <summary>Gets <c>PSA3805</c> when the request is invalid, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the first error in the request, such as <c>/categories/1</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the request.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>inspectDocument</c> (spec 40 section 12, FR-ENH-080, FR-ENH-905): lists what a deck carries besides its visible content. The
/// report has categories, counts, sizes, refs and part names, and never the text or the values that were found. A host resolves deck handles to presentations.
/// </summary>
public static class InspectDocumentTool
{
    private static readonly Dictionary<string, InspectionCategory> s_categories = CreateCategories();

    /// <summary>Inspects a deck.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="categories">
    /// The names of the categories to inspect in camel case, such as <c>speakerNotes</c>, or <see langword="null"/> for the default categories of
    /// <see cref="InspectionOptions"/>.
    /// </param>
    /// <param name="format"><c>json</c> (the default) or <c>sarif</c>, which has the same findings.</param>
    /// <returns>The report, or the first error of the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static InspectDocumentResult Run(Presentation presentation, IReadOnlyList<string>? categories = null, string? format = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        InspectionOptions options = InspectionOptions.Default;
        if (categories is not null)
        {
            if (categories.Count == 0)
            {
                return Error("/categories", "The list of categories is empty.");
            }

            var selected = new List<InspectionCategory>(categories.Count);
            for (int i = 0; i < categories.Count; i++)
            {
                if (categories[i] is not { } name || !s_categories.TryGetValue(name, out InspectionCategory category))
                {
                    return Error(
                        "/categories/" + i.ToString(CultureInfo.InvariantCulture),
                        "'" + MessageText.Sanitize(categories[i] ?? "null") + "' is not a category. The categories are " + string.Join(", ", s_categories.Keys) + ".");
                }

                selected.Add(category);
            }

            options = new InspectionOptions { Categories = selected };
        }

        if (!ReportFormats.TryParse(format, out ReportFormat chosen, out string wrong))
        {
            return Error(ReportFormats.Pointer, wrong);
        }

        InspectionReport report = presentation.Inspect(options);
        return new InspectDocumentResult(
            chosen == ReportFormat.Sarif ? report.ToFindings().ToSarif(new SarifOptions { Presentation = presentation }) : InspectionReportContract.ToJson(report), null, null, null);
    }

    private static InspectDocumentResult Error(string pointer, string message)
    {
        return new InspectDocumentResult(null, PsaCodes.SchemaViolation, pointer, PsaCodes.Format(PsaCodes.SchemaViolation, message));
    }

    private static Dictionary<string, InspectionCategory> CreateCategories()
    {
        var categories = new Dictionary<string, InspectionCategory>(StringComparer.Ordinal);
        foreach (InspectionCategory category in InspectionOptions.AllCategories)
        {
            categories.Add(JsonNamingPolicy.CamelCase.ConvertName(category.ToString()), category);
        }

        return categories;
    }
}
