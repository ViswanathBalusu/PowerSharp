// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>One difference that a round trip made.</summary>
/// <param name="RuleId">The rule of the harness (<c>HarnessRules.RoundTrip</c>).</param>
/// <param name="Part">The part, the source of the relationship, or <c>(package)</c>.</param>
/// <param name="Path">The path in the XML of the part, if there is one.</param>
/// <param name="Kind">What differs.</param>
/// <param name="Expected">The value in the input, if it has one.</param>
/// <param name="Actual">The value in the output, if it has one.</param>
/// <param name="AcceptedByRule">The normalization rule that accepts the difference; <see langword="null"/> for a failure.</param>
public sealed record RoundTripFinding(string RuleId, string Part, string? Path, string Kind, string? Expected, string? Actual, string? AcceptedByRule)
{
    /// <summary>Gets the start tag of the element the difference is in, in the input; <see langword="null"/> when there is none.</summary>
    public string? Context { get; init; }

    /// <summary>Gives the finding as one line.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return RuleId + " " + Part + (Path is null ? string.Empty : " " + Path) + ": " + Kind
            + ", expected " + Show(Expected) + ", actual " + Show(Actual) + (AcceptedByRule is null ? string.Empty : " (accepted by " + AcceptedByRule + ")");

        static string Show(string? value)
        {
            return value is null ? "nothing" : value.Length > 300 ? "\"" + value[..300] + "\"..." : "\"" + value + "\"";
        }
    }
}

/// <summary>How the round trip of one file ended.</summary>
public enum RoundTripOutcome
{
    /// <summary>The file was not run; this is no success.</summary>
    Skipped,

    /// <summary>
    /// The library said with a <c>FeatureNotSupportedException</c> that it cannot load or save the file yet, so there is nothing to compare; this is no success and no damage.
    /// </summary>
    NotSupported,

    /// <summary>Every difference is accepted by a rule and the second save gave the same bytes.</summary>
    Passed,

    /// <summary>There is a finding that no rule accepts.</summary>
    Failed,
}

/// <summary>The result of one file.</summary>
/// <param name="Id">The manifest ID, or the name a test gave.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Failures">The findings that no rule accepts.</param>
/// <param name="Accepted">The differences that a rule accepts, up to the cap for each part.</param>
/// <param name="AcceptedCounts">The number of all accepted differences by rule.</param>
/// <param name="IsTruncated">Whether a part has more failures than the cap.</param>
/// <param name="SkipReason">Why the file was not run or not compared.</param>
public sealed record RoundTripFileResult(
    string Id,
    RoundTripOutcome Outcome,
    IReadOnlyList<RoundTripFinding> Failures,
    IReadOnlyList<RoundTripFinding> Accepted,
    IReadOnlyDictionary<string, int> AcceptedCounts,
    bool IsTruncated,
    string? SkipReason)
{
    /// <summary>Gets whether the file was skipped because its bytes are not in the cache.</summary>
    public bool IsNotCached { get; init; }
}

/// <summary>The results of a run, in the order of the files.</summary>
public sealed class RoundTripReport
{
    private const int MaxLinesPerFile = 40;

    internal RoundTripReport(string selection, string format, IReadOnlyList<RoundTripFileResult> results)
    {
        Selection = selection;
        Format = format;
        Results = results;
    }

    /// <summary>Gets what was selected, for messages.</summary>
    public string Selection { get; }

    /// <summary>Gets the format of the subject.</summary>
    public string Format { get; }

    /// <summary>Gets the result of each file.</summary>
    public IReadOnlyList<RoundTripFileResult> Results { get; }

    /// <summary>Gets whether at least one file was run, every file that was run passed, and none was left out because it is not in the cache or not supported yet.</summary>
    public bool IsSuccess => Results.Any(static r => r.Outcome == RoundTripOutcome.Passed)
        && !Results.Any(static r => r.Outcome is RoundTripOutcome.Failed or RoundTripOutcome.NotSupported || r.IsNotCached);

    /// <summary>Ends the test: as failed when a file failed; as inconclusive, never as passed, when nothing was run or a file is not in the cache or not supported yet.</summary>
    /// <exception cref="AssertFailedException">A file failed. The message lists the findings.</exception>
    /// <exception cref="AssertInconclusiveException">No file failed, but the run is no success.</exception>
    public void AssertSucceeded()
    {
        if (Results.Any(static r => r.Outcome == RoundTripOutcome.Failed))
        {
            Assert.Fail(ToString());
        }

        if (Results.Any(static r => r.IsNotCached))
        {
            Assert.Inconclusive(ToString() + "\nGet the files with: " + CorpusApi.FetchCommand);
        }

        if (Results.Any(static r => r.Outcome == RoundTripOutcome.NotSupported))
        {
            Assert.Inconclusive("The library does not support the round trip of each file yet, which is not a success. " + ToString());
        }

        if (!IsSuccess)
        {
            Assert.Inconclusive("The round trip ran no file, which is not a success. " + ToString());
        }
    }

    /// <summary>Gives the counts and, for each file that did not pass, the findings or the reason.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        StringBuilder text = new();
        text.Append(CultureInfo.InvariantCulture, $"Round trip of {Selection} as {Format}: {Count(RoundTripOutcome.Passed)} passed, {Count(RoundTripOutcome.Failed)} failed, {Count(RoundTripOutcome.NotSupported)} not supported, {Count(RoundTripOutcome.Skipped)} skipped");
        foreach (RoundTripFileResult result in Results.Where(static r => r.Outcome != RoundTripOutcome.Passed))
        {
            string summary = result.SkipReason ?? string.Create(CultureInfo.InvariantCulture, $"{result.Failures.Count}{(result.IsTruncated ? " or more" : string.Empty)} findings");
            text.Append('\n').Append(result.Id).Append(": ").Append(summary);
            foreach (RoundTripFinding finding in result.Failures.Take(MaxLinesPerFile))
            {
                text.Append("\n  ").Append(finding);
            }

            if (result.Failures.Count > MaxLinesPerFile)
            {
                text.Append("\n  ...");
            }
        }

        return text.ToString();

        int Count(RoundTripOutcome outcome)
        {
            return Results.Count(r => r.Outcome == outcome);
        }
    }
}
