// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rehearsal;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <see cref="EstimateRehearsalTool"/> answers: a report, or the error of the request.</summary>
public sealed class EstimateRehearsalResult
{
    internal EstimateRehearsalResult(string? report, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Report = report;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the report: compact JSON of the schema <c>rehearsal-report</c>, or <see langword="null"/> when the request is invalid.</summary>
    public string? Report { get; }

    /// <summary>Gets <c>PSA3806</c> when the request is invalid, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the error in the request: <c>/wordsPerMinute</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the request.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>estimateRehearsal</c> (spec 40 section 12, FR-ENH-280, FR-ENH-281, FR-ENH-903): how long a talk with a deck takes, slide by slide, with the parts that the time is
/// made of, and how the notes read. The report has numbers and refs, never the text of the notes. A host resolves deck handles to presentations.
/// </summary>
public static class EstimateRehearsalTool
{
    /// <summary>Estimates the time of a deck.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="wordsPerMinute">How fast the speaker talks, from 1 to 1,000, or <see langword="null"/> for <see cref="RehearsalOptions.DefaultWordsPerMinute"/>.</param>
    /// <returns>The report, or the error of the request. Hidden slides are listed, but do not count for the total.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static EstimateRehearsalResult Run(Presentation presentation, double? wordsPerMinute = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (wordsPerMinute is not (null or (>= 1 and <= 1_000)))
        {
            return new EstimateRehearsalResult(null, PsaCodes.ValueOutOfRange, "/wordsPerMinute", PsaCodes.Format(PsaCodes.ValueOutOfRange, "The speaking rate is from 1 to 1000 words in a minute."));
        }

        var options = new RehearsalOptions { WordsPerMinute = wordsPerMinute ?? RehearsalOptions.DefaultWordsPerMinute };
        return new EstimateRehearsalResult(RehearsalReportContract.ToJson(RehearsalReportContract.From(presentation, options)), null, null, null);
    }
}
