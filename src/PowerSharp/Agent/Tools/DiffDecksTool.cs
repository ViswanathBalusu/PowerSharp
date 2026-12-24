// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diffing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <see cref="DiffDecksTool"/> answers: a report, or the error of the request.</summary>
public sealed class DiffDecksResult
{
    internal DiffDecksResult(string? report, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Report = report;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the report: compact JSON of the schema <c>deck-diff</c> or a SARIF log, or <see langword="null"/> when the request is invalid.</summary>
    public string? Report { get; }

    /// <summary>Gets <c>PSA4010</c> for a deck that is not open, <c>PSA3805</c> for another error of the request, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the error in the request, such as <c>/format</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the request.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>diffDecks</c> (spec 40 section 12, FR-ENH-001, FR-ENH-906): what changed between two decks. For <c>includeVisual</c> a host renders the diff with
/// <c>PowerSharp.Rendering</c>.
/// </summary>
public static class DiffDecksTool
{
    /// <summary>Compares two decks.</summary>
    /// <param name="before">The deck before the changes; it is not changed.</param>
    /// <param name="after">The deck after the changes; it is not changed.</param>
    /// <param name="format"><c>json</c> (the default) or <c>sarif</c>, which has one result of the level <c>note</c> for each change.</param>
    /// <param name="options">The options of the diff, or <see langword="null"/> for the defaults.</param>
    /// <returns>The report, or the error of the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="before"/> or <paramref name="after"/> is <see langword="null"/>.</exception>
    public static DiffDecksResult Run(Presentation before, Presentation after, string? format = null, DiffOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (!ReportFormats.TryParse(format, out ReportFormat chosen, out string wrong))
        {
            return new DiffDecksResult(null, PsaCodes.SchemaViolation, ReportFormats.Pointer, PsaCodes.Format(PsaCodes.SchemaViolation, wrong));
        }

        DeckDiff diff = Presentation.Diff(before, after, options);
        return new DiffDecksResult(chosen == ReportFormat.Sarif ? diff.Changes.Select(ToFinding).ToSarif(new SarifOptions { Presentation = after }) : diff.ToJson(), null, null, null);
    }

    /// <summary>Compares two open decks by their handles.</summary>
    /// <param name="before">The handle of the deck before the changes.</param>
    /// <param name="after">The handle of the deck after the changes.</param>
    /// <param name="findDeck">Gives the open deck of a handle, or <see langword="null"/> when there is none. The host keeps the decks.</param>
    /// <param name="format"><c>json</c> (the default) or <c>sarif</c>.</param>
    /// <param name="options">The options of the diff, or <see langword="null"/> for the defaults.</param>
    /// <returns>The report, or the error of the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="findDeck"/> is <see langword="null"/>.</exception>
    public static DiffDecksResult RunByHandles(string? before, string? after, Func<string, Presentation?> findDeck, string? format = null, DiffOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(findDeck);
        return Find(before) is not { } old ? NotOpen("/before", before)
            : Find(after) is not { } current ? NotOpen("/after", after)
            : Run(old, current, format, options);

        Presentation? Find(string? handle)
        {
            return !string.IsNullOrEmpty(handle) && findDeck(handle) is { IsDisposed: false } deck ? deck : null;
        }

        static DiffDecksResult NotOpen(string pointer, string? handle)
        {
            return new DiffDecksResult(null, "PSA4010", pointer, PsaCodes.Format("PSA4010", "The handle is '" + MessageText.Sanitize(handle ?? string.Empty) + "'."));
        }
    }

    // The rule is the kind of change and of element, for example diff.changed.shape. The place is the element in the after deck, and for a removed one in the before deck.
    private static Finding ToFinding(DiffChange change)
    {
        string kind = change.Kind.ToString().ToLowerInvariant();
        string element = change.ElementKind.ToString().ToLowerInvariant();
        var properties = new List<LintValue> { new("change", kind), new("element", element) };
        Add("before", change.BeforeRef?.ToString());
        Add("after", change.AfterRef?.ToString());
        Add("property", change.PropertyPath);
        Add("beforeValue", TextOf(change.BeforeValue));
        Add("afterValue", TextOf(change.AfterValue));
        string message = change.PropertyPath is { } path
            ? "The " + element + " has another value of " + MessageText.Sanitize(path) + "."
            : "The " + element + " was " + kind + ".";
        return new Finding("diff." + kind + "." + element, DiagnosticSeverity.Info, message, [(change.AfterRef ?? change.BeforeRef)!], null, properties);

        void Add(string name, string? value)
        {
            if (value is not null)
            {
                properties.Add(new LintValue(name, value));
            }
        }
    }

    private static string? TextOf(JsonElement? value)
    {
        return value switch
        {
            null => null,
            { ValueKind: JsonValueKind.String } text => text.GetString(),
            { } other => other.GetRawText(),
        };
    }
}
