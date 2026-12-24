// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Builder;

namespace PowerSharp.Import.Markdown;

/// <summary>What <see cref="MarkdownImporter"/> made: the deck, or the reasons why there is none.</summary>
public sealed class MarkdownImportResult
{
    internal MarkdownImportResult(Presentation? presentation, MarkdownBuildReport report)
    {
        Presentation = presentation;
        Report = report;
    }

    /// <summary>Gets the deck, which the caller disposes, or <see langword="null"/> when the import failed.</summary>
    public Presentation? Presentation { get; }

    /// <summary>Gets the report.</summary>
    public MarkdownBuildReport Report { get; }
}

/// <summary>The report of the deck builder and where in the Markdown its items come from (spec 40 FR-ENH-066).</summary>
public sealed record MarkdownBuildReport
{
    /// <summary>Gets the report of the builder; it is empty when the Markdown could not be read. Its items are JSON Pointers into the outline, such as <c>/slides/0/title</c>.</summary>
    public required BuildReport Build { get; init; }

    /// <summary>Gets the lines of each item of the outline, slide by slide; an item comes before those in it.</summary>
    public IReadOnlyList<MarkdownSourceRange> Sources { get => field ?? []; init; }

    /// <summary>Gets what the deck does not hold, or shows in another way than the Markdown.</summary>
    public IReadOnlyList<MarkdownNote> Notes { get => field ?? []; init; }

    /// <summary>Gets why the Markdown could not be read. What the builder refused is in <see cref="BuildReport.Errors"/> of <see cref="Build"/>.</summary>
    public IReadOnlyList<MarkdownParseError> Errors { get => field ?? []; init; }

    /// <summary>Returns the report as compact JSON; the same report gives the same text.</summary>
    /// <returns>
    /// The members of <see cref="BuildReport.ToJson"/> with <c>sources</c> and <c>notes</c>. The errors of <see cref="Errors"/> come first in <c>errors</c> and have <c>line</c> and
    /// <c>column</c>.
    /// </returns>
    public string ToJson()
    {
        JsonObject root = JsonNode.Parse(Build.ToJson())!.AsObject();
        JsonArray errors = root["errors"]!.AsArray();
        for (int i = 0; i < Errors.Count; i++)
        {
            MarkdownParseError error = Errors[i];
            errors.Insert(i, (JsonNode)new JsonObject { ["code"] = error.Code, ["line"] = error.Line, ["column"] = error.Column, ["message"] = error.Message });
        }

        var sources = new JsonArray();
        foreach (MarkdownSourceRange source in Sources)
        {
            sources.Add((JsonNode)new JsonObject { ["item"] = source.Item, ["startLine"] = source.StartLine, ["endLine"] = source.EndLine });
        }

        var notes = new JsonArray();
        foreach (MarkdownNote note in Notes)
        {
            notes.Add((JsonNode)new JsonObject { ["line"] = note.Line, ["message"] = note.Message });
        }

        root["sources"] = sources;
        root["notes"] = notes;
        return root.ToJsonString();
    }
}

/// <summary>The lines of the Markdown that an item of the outline comes from.</summary>
/// <param name="Item">The JSON Pointer of the item, such as <c>/slides/2/bullets/0</c>.</param>
/// <param name="StartLine">The first line, counted from 1 with the front matter.</param>
/// <param name="EndLine">The last line.</param>
public sealed record MarkdownSourceRange(string Item, int StartLine, int EndLine);

/// <summary>Something of the Markdown that the deck does not hold, or holds in another way.</summary>
/// <param name="Line">The line.</param>
/// <param name="Message">What happened.</param>
public sealed record MarkdownNote(int Line, string Message);

/// <summary>Why the Markdown could not be read.</summary>
/// <param name="Code">The code, <c>PSA4004</c>.</param>
/// <param name="Line">The line, counted from 1.</param>
/// <param name="Column">The column, counted from 1.</param>
/// <param name="Message">What is wrong.</param>
public sealed record MarkdownParseError(string Code, int Line, int Column, string Message);
