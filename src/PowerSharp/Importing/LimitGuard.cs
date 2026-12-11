// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using CoreDescriptors = PowerSharp.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Formats;

/// <summary>
/// One limit of an importer as the <see cref="LimitGuard"/> checks it (spec 31 section 8.2, FR-IMP-500): the name that appears in the exception,
/// the configured value, what happens on excess and the diagnostic that reports a reduction. The limit records of the importers
/// (<c>PdfImportLimits</c>, <c>HtmlImportLimits</c> and <see cref="PowerSharp.Spreadsheet.Import.WorkbookLimits"/>) hand these out through their indexers.
/// </summary>
/// <param name="Id">The name of the limit, for example <c>PdfImportLimits.MaxPages</c>; it names the limit in <see cref="ResourceLimitExceededException"/>.</param>
/// <param name="Value">The configured limit, in the unit of the limit (bytes, characters, items, levels of nesting or pixels); zero or more.</param>
/// <param name="OnExcess">
/// <see cref="LimitAction.Fail"/> when exceeding the limit fails the import with a <see cref="ResourceLimitExceededException"/> (the "throws" rows of
/// spec 31 section 8.2); <see cref="LimitAction.Clamp"/> when the importer reduces the content (truncates, skips, ignores, rejects or downsamples) and goes on.
/// </param>
/// <param name="Report">
/// The code that reports a reduction, one of <c>PS3104</c>, <c>PS3119</c>, <c>PS3131</c>, <c>PS3135</c> or <c>PS3137</c>; <see langword="default"/> when the
/// reduction is not reported by the limit (a repair, a rejected table candidate, a formula that falls back to its cached value). Ignored for
/// <see cref="LimitAction.Fail"/>, which reports PS0511.
/// </param>
public readonly record struct ImportLimit(LimitId Id, long Value, LimitAction OnExcess, DiagnosticCode Report = default);

/// <summary>
/// The one place where an importer checks its limits and its cancellation token (spec 31 FR-IMP-003, FR-IMP-500; spec 05 section 4.9): it asks before
/// the importer allocates, fails or reduces as the limit says, and looks at cancellation at every check.
/// </summary>
/// <remarks>
/// <para>
/// A check compares an observed value with an <see cref="ImportLimit"/>, which the limit record of the importer provides. A value within the limit does
/// nothing. A value above a limit whose action is <see cref="LimitAction.Fail"/> delivers PS0511 and throws <see cref="ResourceLimitExceededException"/>
/// that names the limit, its configured value and the observed value (FR-DIA-111, FR-DIA-112); nothing was changed by the check, so the importer has not
/// allocated for the value. A value above a limit whose action is <see cref="LimitAction.Clamp"/> reports the diagnostic of the limit (usually PS3119)
/// and returns <see cref="LimitDecision.Clamp"/>: the importer then truncates, skips, ignores or rejects as spec 31 section 8.2 says for that limit.
/// </para>
/// <para>
/// The diagnostic of a reduction goes to the <see cref="Aggregator"/> of the current unit when there is one, so a page that truncates many strings reports
/// PS3119 once with a count (FR-IMP-505); without an aggregator it goes straight to the reporter, which de-duplicates it by limit name. Every check and
/// every charge looks at the caller's token, the time budget and the abort flag first and throws <see cref="OperationCanceledException"/> (or the
/// time-limit exception) when one of them fired; hot loops that do no check of their own call <see cref="Tick"/>, which looks at every
/// <c>checkpointInterval</c>-th call.
/// </para>
/// <para>
/// The guard also keeps the cumulative totals of limits that apply to a whole import, such as <c>MaxTotalDecodedBytes</c> (<see cref="Charge"/>). It is
/// not thread-safe: one guard serves one importing thread, like <see cref="ImportDiagnosticAggregator"/>.
/// </para>
/// </remarks>
public sealed class LimitGuard
{
    private static readonly DiagnosticCode s_ps3104 = CoreDescriptors.PdfSyntaxRecovered.Code;
    private static readonly DiagnosticCode s_ps3119 = CoreDescriptors.PdfLimitReached.Code;
    private static readonly DiagnosticCode s_ps3131 = CoreDescriptors.HtmlCssIgnored.Code;
    private static readonly DiagnosticCode s_ps3135 = CoreDescriptors.ImportResourceUnavailable.Code;
    private static readonly DiagnosticCode s_ps3137 = CoreDescriptors.HtmlStructureLimited.Code;

    private readonly DiagnosticsReporter _reporter;
    private readonly Dictionary<LimitId, long> _charged = [];
    private CancellationCheckpoint _checkpoint;

    /// <summary>Initializes a guard that works inside the operation scope of an import, with the default checkpoint interval.</summary>
    /// <param name="scope">The scope of the import operation: its reporter, its time budget and its cancellation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public LimitGuard(OperationScope scope)
        : this(scope, CancellationCheckpoint.DefaultInterval)
    {
    }

    /// <summary>Initializes a guard that works inside the operation scope of an import.</summary>
    /// <param name="scope">The scope of the import operation: its reporter, its time budget and its cancellation.</param>
    /// <param name="checkpointInterval">The number of <see cref="Tick"/> calls between two looks at the cancellation signals; at least 1.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="checkpointInterval"/> is less than 1.</exception>
    public LimitGuard(OperationScope scope, int checkpointInterval)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _reporter = scope.Diagnostics;
        _checkpoint = scope.Budget.CreateCheckpoint(checkpointInterval);
        CancellationToken = scope.Cancellation;
    }

    /// <summary>Initializes a guard for an import that runs without an operation scope, with the default checkpoint interval.</summary>
    /// <param name="reporter">The reporter that receives PS0511 and the diagnostics of reductions; its abort flag is one of the cancellation signals.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    public LimitGuard(DiagnosticsReporter reporter, CancellationToken cancellationToken)
        : this(reporter, CancellationCheckpoint.DefaultInterval, cancellationToken)
    {
    }

    /// <summary>Initializes a guard for an import that runs without an operation scope.</summary>
    /// <param name="reporter">The reporter that receives PS0511 and the diagnostics of reductions; its abort flag is one of the cancellation signals.</param>
    /// <param name="checkpointInterval">The number of <see cref="Tick"/> calls between two looks at the cancellation signals; at least 1.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="checkpointInterval"/> is less than 1.</exception>
    public LimitGuard(DiagnosticsReporter reporter, int checkpointInterval, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        _reporter = reporter;
        _checkpoint = CancellationCheckpoint.ForBudget(reporter, null, null, checkpointInterval, cancellationToken, cancellationToken);
        CancellationToken = cancellationToken;
    }
    /// <summary>Gets the token that the guard watches, for the importer to pass on to the work that it starts.</summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>
    /// Gets or sets the aggregator that receives the diagnostics of reductions, which is the one of the unit (page, range or chart) that is being imported;
    /// <see langword="null"/> sends them to the reporter directly. The importer sets it when a unit starts and completes the old one.
    /// </summary>
    public ImportDiagnosticAggregator? Aggregator { get; set; }

    /// <summary>Counts one unit of work and looks at the cancellation signals on every <c>checkpointInterval</c>-th call; for loops that do not check a limit.</summary>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget of the operation is spent (PS0512).</exception>
    /// <exception cref="DiagnosticAbortedException">The operation was asked to abort.</exception>
    public void Tick()
    {
        _checkpoint.Tick();
    }

    /// <summary>Looks at the cancellation signals now.</summary>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget of the operation is spent (PS0512).</exception>
    /// <exception cref="DiagnosticAbortedException">The operation was asked to abort.</exception>
    public void ThrowIfCancellationRequested()
    {
        _checkpoint.Check();
    }

    /// <summary>
    /// Compares the observed value of one item with a limit before the importer allocates for it: the size of the file, the nesting of an object, the pixels of
    /// an image, the operators of a page that the importer counts itself.
    /// </summary>
    /// <param name="limit">The limit, from the indexer of a limit record.</param>
    /// <param name="observed">The observed value, in the unit of the limit; zero or more.</param>
    /// <param name="location">Where the value was observed (the page, for example), or <see langword="null"/>.</param>
    /// <returns>
    /// <see cref="LimitDecision.WithinLimit"/> when <paramref name="observed"/> is at most the limit; <see cref="LimitDecision.Clamp"/> when it is above a limit
    /// that reduces content, after the diagnostic of the limit was reported.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="limit"/> has no name, a negative value, or a reduction code that is not one of the import codes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="observed"/> is negative.</exception>
    /// <exception cref="ResourceLimitExceededException"><paramref name="observed"/> is above a limit whose action is <see cref="LimitAction.Fail"/>, after PS0511 was delivered.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public LimitDecision Check(ImportLimit limit, long observed, DiagnosticLocation? location = null)
    {
        Validate(limit);
        ArgumentOutOfRangeException.ThrowIfNegative(observed);
        _checkpoint.Check();
        if (observed <= limit.Value)
        {
            return LimitDecision.WithinLimit;
        }

        Exceed(limit, observed, location);
        return LimitDecision.Clamp;
    }

    /// <summary>
    /// Adds an amount to the running total of a limit that applies to a whole import (decoded bytes, objects, pages, cells) and requires that the total stays within
    /// the limit; call it before the importer allocates the amount.
    /// </summary>
    /// <param name="limit">The limit, from the indexer of a limit record.</param>
    /// <param name="amount">The amount to add, in the unit of the limit; zero or more.</param>
    /// <param name="location">Where the amount arose, or <see langword="null"/>.</param>
    /// <returns>
    /// <paramref name="amount"/> when the new total is within the limit; for a limit that reduces content, the part of the amount that still fits (zero when the total
    /// is at the limit), after the diagnostic of the limit was reported. The total grows by the returned amount only.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="limit"/> has no name, a negative value, or a reduction code that is not one of the import codes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is negative.</exception>
    /// <exception cref="ResourceLimitExceededException">The total including <paramref name="amount"/> would be above a limit whose action is <see cref="LimitAction.Fail"/>, after PS0511 was delivered; the total is unchanged.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public long Charge(ImportLimit limit, long amount, DiagnosticLocation? location = null)
    {
        Validate(limit);
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        _checkpoint.Check();
        _charged.TryGetValue(limit.Id, out long current);
        long remaining = current >= limit.Value ? 0 : limit.Value - current;
        if (amount <= remaining)
        {
            if (amount > 0)
            {
                _charged[limit.Id] = current + amount;
            }

            return amount;
        }

        long observed = long.MaxValue - current < amount ? long.MaxValue : current + amount;
        Exceed(limit, observed, location);
        _charged[limit.Id] = current + remaining;
        return remaining;
    }

    /// <summary>Gets the running total that <see cref="Charge"/> has accumulated for a limit.</summary>
    /// <param name="limit">The limit.</param>
    /// <returns>The total, in the unit of the limit; zero when nothing was charged.</returns>
    /// <exception cref="ArgumentException"><paramref name="limit"/> has no name.</exception>
    public long GetCharged(ImportLimit limit)
    {
        RequireName(limit);
        return _charged.TryGetValue(limit.Id, out long current) ? current : 0;
    }

    /// <summary>Sets the running total of a limit back to zero, for a limit that applies per unit (per page, per evaluation) and is charged through the guard.</summary>
    /// <param name="limit">The limit.</param>
    /// <exception cref="ArgumentException"><paramref name="limit"/> has no name.</exception>
    public void ResetCharged(ImportLimit limit)
    {
        RequireName(limit);
        _charged.Remove(limit.Id);
    }

    private static void RequireName(ImportLimit limit)
    {
        if (string.IsNullOrWhiteSpace(limit.Id.Name))
        {
            throw new ArgumentException("The limit has no name.", nameof(limit));
        }
    }

    private static void Validate(ImportLimit limit)
    {
        RequireName(limit);
        if (limit.Value < 0)
        {
            throw new ArgumentException("The value of the limit '" + limit.Id.Name + "' is negative.", nameof(limit));
        }
    }

    // Fails for a limit that throws and reports the reduction of a limit that does not; the caller reduces the content afterwards.
    private void Exceed(ImportLimit limit, long observed, DiagnosticLocation? location)
    {
        if (limit.OnExcess == LimitAction.Fail)
        {
            _reporter.ThrowLimitExceeded(limit.Id, limit.Value, observed, location);
        }

        DiagnosticDescriptor? descriptor = DescriptorOf(limit);
        if (descriptor is null)
        {
            return;
        }

        KeyValuePair<string, string>[] arguments =
        [
            new KeyValuePair<string, string>("limit", limit.Id.Name),
            new KeyValuePair<string, string>("configured", MessageText.Invariant(limit.Value)),
            new KeyValuePair<string, string>("observed", MessageText.Invariant(observed)),
        ];
        if (Aggregator is { } aggregator)
        {
            aggregator.Report(descriptor, arguments);
        }
        else
        {
            _reporter.Report(descriptor, location, arguments, limit.Id.Name);
        }
    }

    private static DiagnosticDescriptor? DescriptorOf(ImportLimit limit)
    {
        DiagnosticCode code = limit.Report;
        if (code.IsDefault)
        {
            return null;
        }

        if (code == s_ps3119)
        {
            return CoreDescriptors.PdfLimitReached;
        }

        if (code == s_ps3137)
        {
            return CoreDescriptors.HtmlStructureLimited;
        }

        if (code == s_ps3135)
        {
            return CoreDescriptors.ImportResourceUnavailable;
        }

        if (code == s_ps3131)
        {
            return CoreDescriptors.HtmlCssIgnored;
        }

        if (code == s_ps3104)
        {
            return CoreDescriptors.PdfSyntaxRecovered;
        }

        throw new ArgumentException("The code " + code.Value + " of the limit '" + limit.Id.Name + "' does not report a limit; use PS3104, PS3119, PS3131, PS3135 or PS3137.", nameof(limit));
    }
}
