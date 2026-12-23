// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>Why a lint report says less than the caller may expect.</summary>
/// <remarks>The values are stable: new kinds are only ever appended.</remarks>
public enum LintNoteKind
{
    /// <summary>An enabled rule needs layout measurements and no registered module provides them, so it did not run.</summary>
    LayoutUnavailable = 0,

    /// <summary>The options configure a rule that is not registered, so it did not run.</summary>
    RuleNotRegistered = 1,

    /// <summary>A rule failed with an exception, or changed the presentation, on the deck or on some slides; what it reported there is discarded.</summary>
    RuleFailed = 2,

    /// <summary>A ref of <see cref="LintOptions.Scope"/> addresses nothing in the presentation.</summary>
    ScopeNotFound = 3,

    /// <summary>A rule reported more than <see cref="LintOptions.MaxFindingsPerRule"/> findings; the first ones it reported, slide by slide, are kept.</summary>
    FindingsTruncated = 4,

    /// <summary>The lint of an applied batch could not be finished, so nothing was checked; the batch itself is not affected (<see cref="ApplyResult.Lint"/>).</summary>
    RunFailed = 5,
}

/// <summary>Something that a lint run did not check or left out: a deck without findings is clean only when no note says otherwise.</summary>
public sealed class LintNote
{
    internal LintNote(LintNoteKind kind, string? ruleId, ElementRef? reference, string message, Exception? exception = null)
    {
        Kind = kind;
        RuleId = ruleId;
        Ref = reference;
        Message = message;
        Exception = exception;
    }

    /// <summary>Gets the kind of the note.</summary>
    public LintNoteKind Kind { get; }

    /// <summary>Gets the code of the rule the note is about, or <see langword="null"/> for <see cref="LintNoteKind.ScopeNotFound"/> and <see cref="LintNoteKind.RunFailed"/>.</summary>
    public string? RuleId { get; }

    /// <summary>Gets the scope ref that was not found, or the deck or first slide a rule failed on; otherwise <see langword="null"/>.</summary>
    public ElementRef? Ref { get; }

    /// <summary>Gets the message, which says what is missing from the report and what to do about it.</summary>
    public string Message { get; }

    /// <summary>
    /// Gets the first exception of a rule that failed, or the exception that ended the run (<see cref="LintNoteKind.RunFailed"/>), for the log of the host, or <see langword="null"/>. Its message can hold document text,
    /// so <see cref="Message"/> names only its type.
    /// </summary>
    public Exception? Exception { get; }

    /// <summary>Returns <see cref="Message"/>.</summary>
    /// <returns>The message.</returns>
    public override string ToString()
    {
        return Message;
    }
}

/// <summary>The result of a lint run (spec 38 section 7). The same deck, rules and options always give the same findings and notes in the same order.</summary>
public sealed class LintReport
{
    internal LintReport(long version, bool isLayoutAvailable, LintFinding[] findings, LintNote[] notes)
    {
        Version = version;
        IsLayoutAvailable = isLayoutAvailable;
        Findings = findings.AsReadOnly();
        Notes = notes.AsReadOnly();
    }

    /// <summary>Gets the <see cref="Presentation.Version"/> that was checked.</summary>
    public long Version { get; }

    /// <summary>
    /// Gets a value indicating whether a registered module provides layout measurements. When <see langword="false"/>, overflow, overlap,
    /// contrast and the other layout problems of spec 38 section 7 were not checked.
    /// </summary>
    public bool IsLayoutAvailable { get; }

    /// <summary>
    /// Gets the findings: those on the deck and its sections first, then slide by slide in deck order with the notes of a slide after the
    /// slide, then masters, layouts and the rest; within a page by ref, then by rule code (FR-AIX-162). Refs are compared step by step
    /// with numbers as numbers, so <c>shape:4</c> comes before <c>shape:10</c>.
    /// <para>
    /// Suggested operations that address text by position (paragraph, run, range) are written for the deck as it was linted. To apply the
    /// fixes of several findings as one batch, take the findings from the last to the first and keep the operations of each finding in their
    /// order: a fix then never moves what an earlier finding of this list addresses.
    /// </para>
    /// </summary>
    public IReadOnlyList<LintFinding> Findings { get; }

    /// <summary>Gets what was not checked or left out, by kind, rule code and ref.</summary>
    public IReadOnlyList<LintNote> Notes { get; }

    /// <summary>
    /// Returns the report as compact JSON through the source-generated <c>LintJsonContext</c> (FR-AIX-162): <c>layout</c>
    /// (<c>available</c> or <c>unavailable</c>), <c>findings</c> in the order of <see cref="Findings"/>, <c>notes</c> and, last,
    /// <c>version</c>. Each finding has the members of <see cref="LintFinding.ToJson"/>. The same report always gives the same text,
    /// independent of culture and platform; the exceptions of failed rules are not part of it.
    /// </summary>
    /// <param name="registry">The registry of the operations that the host knows; see <see cref="LintFinding.ToJson"/>.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A suggested operation has a type that <paramref name="registry"/> does not know.</exception>
    public string ToJson(OperationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return LintJsonWriter.Write(this, registry);
    }

    /// <summary>Returns this report with another version, for the result of a batch, which names the version that the caller sees.</summary>
    /// <param name="version">The version.</param>
    /// <returns>The report.</returns>
    internal LintReport WithVersion(long version)
    {
        return new LintReport(version, IsLayoutAvailable, [.. Findings], [.. Notes]);
    }
}
