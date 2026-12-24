// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Markdown.Agent;

/// <summary>
/// The operation <c>importMarkdown</c> (spec 40 section 12, FR-ENH-066, FR-ENH-904): makes a new deck from Markdown and returns its handle. It changes no open deck, so it does not run in
/// the engine of the operations; a host resolves deck handles and keeps the new deck.
/// </summary>
public static class ImportMarkdownOperation
{
    /// <summary>Makes a deck from Markdown.</summary>
    /// <param name="markdown">The document.</param>
    /// <param name="template">The handle of the open deck whose masters and layouts the new deck uses, or <see langword="null"/> for the built-in one.</param>
    /// <param name="splitOn">Where slides start: <c>auto</c> (the default), <c>thematicBreak</c>, <c>heading1</c> or <c>heading2</c>.</param>
    /// <param name="findDeck">Returns the open deck of a handle, or <see langword="null"/>.</param>
    /// <param name="keepDeck">Keeps the new deck, which it then owns, and returns its handle. It is called at most once, and not after an error.</param>
    /// <param name="options">The options of the host, such as the resolver of images; <see cref="MarkdownImportOptions.SplitOn"/> comes from <paramref name="splitOn"/>.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>
    /// The handle, the report (<see cref="MarkdownBuildReport.ToJson"/>) and the slides, or the error: <c>PSA4004</c> with the line and the column when the Markdown cannot be read,
    /// <c>PSA4010</c> when the template is not open, <c>PSA3805</c> for another invalid request, or the first code of the builder when it made no deck.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/>, <paramref name="findDeck"/> or <paramref name="keepDeck"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static Task<NewDeckResult> RunAsync(
        string markdown,
        string? template,
        string? splitOn,
        Func<string, Presentation?> findDeck,
        Func<Presentation, string> keepDeck,
        MarkdownImportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(findDeck);
        ArgumentNullException.ThrowIfNull(keepDeck);
        MarkdownSplitOn? split = splitOn switch
        {
            null or "auto" => MarkdownSplitOn.Auto,
            "thematicBreak" => MarkdownSplitOn.ThematicBreak,
            "heading1" => MarkdownSplitOn.Heading1,
            "heading2" => MarkdownSplitOn.Heading2,
            _ => null,
        };
        if (split is not { } known)
        {
            return Task.FromResult(Error("PSA3805", "/splitOn", "'" + MessageText.Sanitize(splitOn!) + "' is not one of auto, thematicBreak, heading1, heading2.", null));
        }

        Presentation? start = template is null ? null : findDeck(template);
        return template is not null && start is null
            ? Task.FromResult(Error("PSA4010", "/template", "There is no open deck '" + MessageText.Sanitize(template) + "'. Name an open deck by its handle, or leave template out.", null))
            : RunAsync(markdown, start, (options ?? new MarkdownImportOptions()) with { SplitOn = known }, keepDeck, cancellationToken);
    }

    private static async Task<NewDeckResult> RunAsync(string markdown, Presentation? template, MarkdownImportOptions options, Func<Presentation, string> keepDeck, CancellationToken cancellationToken)
    {
        MarkdownImportResult result = await MarkdownImporter.ImportAsync(markdown, template, options, cancellationToken).ConfigureAwait(false);
        if (result.Report.Errors is [var error, ..])
        {
            string place = string.Create(CultureInfo.InvariantCulture, $"Line {error.Line}, column {error.Column}: ");
            return Error(error.Code, "/markdown", place + error.Message, result.Report);
        }

        if (result.Presentation is not { } presentation)
        {
            AgentInterface.Operations.OpError? refused = result.Report.Build.Errors.Count > 0 ? result.Report.Build.Errors[0] : null;
            return Error(refused?.Code ?? "PSA4004", "/markdown", refused?.Message ?? "No deck was made.", result.Report);
        }

        return NewDeckResult.Keep(presentation, result.Report.ToJson(), keepDeck);
    }

    private static NewDeckResult Error(string code, string pointer, string message, MarkdownBuildReport? report)
    {
        return NewDeckResult.Failed(code, pointer, message, report?.ToJson());
    }
}
