// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.RichText;

/// <summary>One limit of chapter 11 section 8.2: its identifier, its default and the unit of the value.</summary>
/// <param name="Id">The identifier, the dotted name of the chapter such as <c>Text.MaxRunLength</c>.</param>
/// <param name="Default">The default value, in the unit of the limit (milliseconds for <c>Text.RegexTimeoutCap</c>).</param>
/// <param name="Unit">The unit of the value.</param>
internal readonly record struct TextLimitRegistration(LimitId Id, long Default, string Unit);

/// <summary>
/// The limits of the text model, with the defaults of spec 11 section 8.2, and the checks that every enforcement site shares (FR-TXT-340,
/// FR-TXT-342): the readers of the text parts, the editing APIs that insert paragraphs and items or set run text, and the operations that
/// replace and set text read their numbers here and nowhere else, so that the documented and the enforced values cannot diverge.
/// </summary>
/// <remarks>
/// <para>
/// <b>Registration.</b> The limit catalog of chapter 05 (<c>eng/limits/limits.json</c>) cannot list these limits yet: their dotted names
/// (<c>Text.MaxRunLength</c>) break its identifier rule, and <c>Text.MaxTotalLength</c> (256 Mi per presentation) overlaps <c>MaxTextLength</c>
/// (characters per text body). The spec scan baseline records the gap (<c>chapter 11, Missing</c>). Until the catalog registers them,
/// <see cref="All"/> is the registration of this assembly: the identifier, the default and the unit of each of the six limits under the names
/// that chapter 11 gives. The values are the <c>Server</c> values that chapter 11 states, and nothing configures them (the readers take them
/// from <c>TextReaderSettings</c>, which tests lower).
/// </para>
/// <para>
/// <b>Failure.</b> A check that fails delivers PS1111 (<c>DiagnosticDescriptors.TextLimitExceeded</c>) with the name of the limit, its
/// value and the observed value, then throws <see cref="ResourceLimitExceededException"/> for the limit. The exception carries the code of the
/// resource limit failure of chapter 05 (PS0511), whose message names the limit as well; the diagnostic is the one that carries PS1111. Every
/// check runs before the call it guards changes anything, so a failed call leaves the model as it was (FR-TXT-340).
/// </para>
/// <para>
/// <b>Where.</b> <see cref="MaxParagraphsPerBody"/> is checked by the insertion of paragraphs, <see cref="MaxItemsPerParagraph"/> by the
/// insertion of inline items and the text of a paragraph given to a paragraph-level API, <see cref="MaxRunLength"/> by every constructor and
/// setter of run text and cached field text, and <see cref="MaxTotalLength"/> by the readers (a running total per load) and by the callers of
/// <see cref="RequireTotalLength(DiagnosticsReporter, long, long)"/>, which are <c>SetText</c> and the replacement of text: they know the total of the presentation and the
/// change they are about to make. <see cref="RegexTimeoutCap"/> and <see cref="MaxMatches"/> are the bounds of <c>TextSearchOptions</c>.
/// </para>
/// </remarks>
internal static class TextLimits
{
    /// <summary>The most paragraphs of one text body, <c>Text.MaxParagraphsPerBody</c>: 100,000.</summary>
    internal const int MaxParagraphsPerBody = 100_000;

    /// <summary>The most inline items of one paragraph, <c>Text.MaxItemsPerParagraph</c>: 100,000.</summary>
    internal const int MaxItemsPerParagraph = 100_000;

    /// <summary>The longest text of one <c>a:t</c> or one run, <c>Text.MaxRunLength</c>: 1,048,576 UTF-16 units.</summary>
    internal const int MaxRunLength = 1_048_576;

    /// <summary>The most UTF-16 units of text in one presentation, <c>Text.MaxTotalLength</c>: 268,435,456.</summary>
    internal const long MaxTotalLength = 268_435_456;

    /// <summary>The upper bound of <c>TextSearchOptions.RegexTimeout</c>, <c>Text.RegexTimeoutCap</c>: 10 s.</summary>
    internal static readonly TimeSpan RegexTimeoutCap = TimeSpan.FromSeconds(10);

    /// <summary>The default of <c>TextSearchOptions.MaxMatches</c>, <c>Text.MaxMatches</c>: 100,000.</summary>
    internal const int MaxMatches = 100_000;

    private static readonly LimitId s_paragraphsPerBodyId = new("Text.MaxParagraphsPerBody");
    private static readonly LimitId s_itemsPerParagraphId = new("Text.MaxItemsPerParagraph");
    private static readonly LimitId s_runLengthId = new("Text.MaxRunLength");
    private static readonly LimitId s_totalLengthId = new("Text.MaxTotalLength");
    private static readonly LimitId s_regexTimeoutCapId = new("Text.RegexTimeoutCap");
    private static readonly LimitId s_maxMatchesId = new("Text.MaxMatches");

    private static readonly ImmutableArray<TextLimitRegistration> s_all =
    [
        new(s_paragraphsPerBodyId, MaxParagraphsPerBody, "paragraphs per body"),
        new(s_itemsPerParagraphId, MaxItemsPerParagraph, "inline items per paragraph"),
        new(s_runLengthId, MaxRunLength, "UTF-16 units per a:t or run"),
        new(s_totalLengthId, MaxTotalLength, "UTF-16 units per presentation"),
        new(s_regexTimeoutCapId, 10_000, "milliseconds"),
        new(s_maxMatchesId, MaxMatches, "matches"),
    ];

    /// <summary>Gets the identifier of <c>Text.MaxParagraphsPerBody</c>.</summary>
    internal static LimitId ParagraphsPerBodyId => s_paragraphsPerBodyId;

    /// <summary>Gets the identifier of <c>Text.MaxItemsPerParagraph</c>.</summary>
    internal static LimitId ItemsPerParagraphId => s_itemsPerParagraphId;

    /// <summary>Gets the identifier of <c>Text.MaxRunLength</c>.</summary>
    internal static LimitId RunLengthId => s_runLengthId;

    /// <summary>Gets the identifier of <c>Text.MaxTotalLength</c>.</summary>
    internal static LimitId TotalLengthId => s_totalLengthId;

    /// <summary>Gets the identifier of <c>Text.RegexTimeoutCap</c>.</summary>
    internal static LimitId RegexTimeoutCapId => s_regexTimeoutCapId;

    /// <summary>Gets the identifier of <c>Text.MaxMatches</c>.</summary>
    internal static LimitId MaxMatchesId => s_maxMatchesId;

    /// <summary>Gets the six limits of chapter 11 section 8.2 in the order of the table, with their defaults.</summary>
    internal static ImmutableArray<TextLimitRegistration> All => s_all;

    /// <summary>
    /// Stops an operation when an observed value is above a limit: delivers PS1111 with the limit, its configured value and the observed value,
    /// then throws <see cref="ResourceLimitExceededException"/> (FR-TXT-340).
    /// </summary>
    /// <param name="reporter">The reporter that receives PS1111.</param>
    /// <param name="limit">The limit.</param>
    /// <param name="configured">The configured value of <paramref name="limit"/>.</param>
    /// <param name="observed">The value that was observed.</param>
    /// <param name="location">Where it was observed, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException"><paramref name="observed"/> is greater than <paramref name="configured"/>.</exception>
    internal static void Require(DiagnosticsReporter reporter, LimitId limit, long configured, long observed, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        if (observed > configured)
        {
            Fail(reporter, limit, configured, observed, location);
        }
    }

    /// <summary>Refuses a change after which the presentation of <paramref name="owner"/> holds more text than it may.</summary>
    internal static void RequireTotalLength(ModelNode owner, long currentLength, long delta)
    {
        RequireTotalLength(ReporterOf(owner), currentLength, delta);
    }

    /// <summary>Refuses a regular expression that did not finish in its time (FR-TXT-301), with the limit that bounds the time.</summary>
    internal static void RegexTimedOut(ModelNode owner, TimeSpan timeout)
    {
        long milliseconds = (long)timeout.TotalMilliseconds;
        Fail(ReporterOf(owner), s_regexTimeoutCapId, milliseconds, milliseconds + 1, null);
    }

    /// <summary>
    /// Requires that a body may take paragraphs more than it has (<c>Text.MaxParagraphsPerBody</c>).
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="adding">The number of paragraphs about to be added; 1 for one insertion.</param>
    /// <exception cref="ResourceLimitExceededException">The body would hold more than <see cref="MaxParagraphsPerBody"/> paragraphs; nothing was added.</exception>
    internal static void RequireParagraphRoom(TextBody body, int adding = 1)
    {
        long count = (long)body.Paragraphs.Count + adding;
        if (count > MaxParagraphsPerBody)
        {
            Fail(ReporterOf(body), s_paragraphsPerBodyId, MaxParagraphsPerBody, count, null);
        }
    }

    /// <summary>
    /// Requires that a paragraph may take items more than it has (<c>Text.MaxItemsPerParagraph</c>).
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="adding">The number of items about to be added; 1 for one insertion.</param>
    /// <exception cref="ResourceLimitExceededException">The paragraph would hold more than <see cref="MaxItemsPerParagraph"/> items; nothing was added.</exception>
    internal static void RequireItemRoom(Paragraph paragraph, int adding = 1)
    {
        long count = (long)paragraph.Items.Count + adding;
        if (count > MaxItemsPerParagraph)
        {
            Fail(ReporterOf(paragraph), s_itemsPerParagraphId, MaxItemsPerParagraph, count, null);
        }
    }

    /// <summary>
    /// Requires that a text may be the text of one run or of one field's cached value (<c>Text.MaxRunLength</c>).
    /// </summary>
    /// <param name="owner">The node whose text is set, whose presentation receives PS1111, or <see langword="null"/> for a detached node that has none.</param>
    /// <param name="length">The length of the text in UTF-16 units.</param>
    /// <exception cref="ResourceLimitExceededException">The text is longer than <see cref="MaxRunLength"/>.</exception>
    internal static void RequireRunLength(ModelNode? owner, int length)
    {
        if (length > MaxRunLength)
        {
            Fail(ReporterOf(owner), s_runLengthId, MaxRunLength, length, null);
        }
    }

    /// <summary>
    /// Requires that the text of one paragraph that a paragraph-level API splits at U+000B and U+2028 fits: no run of it longer than
    /// <see cref="MaxRunLength"/> and no more items than <see cref="MaxItemsPerParagraph"/> (the runs and the breaks). Nothing is allocated.
    /// </summary>
    /// <param name="owner">The node that receives the paragraph, or <see langword="null"/> when there is none yet.</param>
    /// <param name="text">The text, already checked with <see cref="TextValidation.ThrowIfInvalidParagraphText"/>.</param>
    /// <exception cref="ResourceLimitExceededException">A run of the text is too long, or it would have too many items.</exception>
    internal static void RequireParagraphText(ModelNode? owner, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        long items = 0;
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            bool end = i == text.Length;
            if (!end && !TextValidation.IsLineBreak(text[i]))
            {
                continue;
            }

            int segment = i - start;
            if (segment > MaxRunLength)
            {
                Fail(ReporterOf(owner), s_runLengthId, MaxRunLength, segment, null);
            }

            if (segment > 0)
            {
                items++;
            }

            if (!end)
            {
                items++;
            }

            start = i + 1;
        }

        if (items > MaxItemsPerParagraph)
        {
            Fail(ReporterOf(owner), s_itemsPerParagraphId, MaxItemsPerParagraph, items, null);
        }
    }

    /// <summary>
    /// Requires that a change leaves the presentation within <see cref="MaxTotalLength"/> (FR-TXT-340, FR-TXT-342): for <c>SetText</c> and
    /// the replacement of text, which call it before they change anything with the length of the text of the presentation and the units that
    /// the change adds (negative or zero when it only shortens).
    /// </summary>
    /// <param name="reporter">The reporter that receives PS1111.</param>
    /// <param name="currentLength">The UTF-16 units of text that the presentation holds now.</param>
    /// <param name="delta">The units that the change adds; the result of the change is <paramref name="currentLength"/> plus this.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The result would be longer than <see cref="MaxTotalLength"/>; nothing was changed.</exception>
    internal static void RequireTotalLength(DiagnosticsReporter reporter, long currentLength, long delta)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        long result = currentLength > long.MaxValue - Math.Max(delta, 0) ? long.MaxValue : currentLength + delta;
        Require(reporter, s_totalLengthId, MaxTotalLength, result);
    }

    /// <summary>
    /// Gets the reporter of the presentation that holds a node, or a reporter that delivers to nobody for a detached node: a check that fails
    /// throws either way, and the exception is what the caller gets.
    /// </summary>
    /// <param name="node">The node, or <see langword="null"/>.</param>
    /// <returns>The reporter.</returns>
    internal static DiagnosticsReporter ReporterOf(ModelNode? node)
    {
        return node?.Presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
    }

    // Delivers PS1111, then throws the exception of the limit. The diagnostic carries the limit, its value and the observed value as
    // arguments and in its message; PS1111 has no placeholders in the registry, which says that the details are "in the diagnostic".
    [DoesNotReturn]
    private static void Fail(DiagnosticsReporter reporter, LimitId limit, long configured, long observed, DiagnosticLocation? location)
    {
        string configuredText = MessageText.Invariant(configured);
        string observedText = MessageText.Invariant(observed);
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.TextLimitExceeded;
        var diagnostic = new Diagnostic
        {
            Code = descriptor.Code,
            Severity = descriptor.DefaultSeverity,
            Category = descriptor.Category,
            Message = "Text limit exceeded: " + limit.Name + " allows " + configuredText + " and " + observedText + " was found.",
            Location = location,
            Arguments =
            [
                new KeyValuePair<string, string>("limit", limit.Name),
                new KeyValuePair<string, string>("configured", configuredText),
                new KeyValuePair<string, string>("observed", observedText),
            ],
        };
        reporter.ReportAndThrow(diagnostic, new ResourceLimitExceededException(limit, configured, observed, location));
    }
}
