// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Fuzz.Campaign;

namespace PowerSharp.Fuzz.Release;

/// <summary>What the gate found for one registered fuzz target.</summary>
/// <param name="Target">The target name.</param>
/// <param name="FuzzSeconds">The seconds the target ran in all recorded campaign runs.</param>
/// <param name="Runs">The number of campaign runs in which the target ran.</param>
/// <param name="OpenFindings">The open reports of findings of the target (issues and draft advisories that are not closed).</param>
/// <param name="LatestRunFindings">The findings of the last recorded run of the target; 0 when it never ran.</param>
/// <param name="Problems">What keeps the target from passing; empty when it passes.</param>
public sealed record FuzzGateTarget(string Target, double FuzzSeconds, int Runs, int OpenFindings, int LatestRunFindings, IReadOnlyList<string> Problems)
{
    /// <summary>Gets the time the target ran in all recorded campaign runs.</summary>
    public TimeSpan Fuzzed => TimeSpan.FromSeconds(FuzzSeconds);

    /// <summary>Gets a value indicating whether the target meets the gate.</summary>
    public bool Passed => Problems.Count == 0;
}

/// <summary>The outcome of <see cref="FuzzGate.Evaluate"/>.</summary>
/// <param name="Version">The version that is about to be published, as given.</param>
/// <param name="Applies">Whether the gate applies to the version (<see cref="FuzzGate.Applies"/>), or it was enforced.</param>
/// <param name="Required">The cumulative campaign time that every target needs.</param>
/// <param name="Targets">The registered targets in ordinal order of their names; empty when the gate does not apply.</param>
/// <param name="Problems">What keeps the release from passing and belongs to no single registered target; empty when there is nothing.</param>
public sealed record FuzzGateReport(string Version, bool Applies, TimeSpan Required, IReadOnlyList<FuzzGateTarget> Targets, IReadOnlyList<string> Problems)
{
    /// <summary>Gets a value indicating whether the release may be published as far as fuzzing is concerned: the gate does not apply, or every check passed.</summary>
    public bool Passed => !Applies || (Problems.Count == 0 && Targets.All(static target => target.Passed));

    /// <summary>
    /// Writes the outcome as Markdown for the job summary: one line per target with its cumulative time and its result, and the problems that
    /// belong to no target. It names no signature, kind, input or message of a finding (FR-TST-503), only counts.
    /// </summary>
    /// <returns>The Markdown text with <c>\n</c> line ends.</returns>
    public string ToMarkdown()
    {
        var text = new StringBuilder();
        _ = text.Append("### Fuzzing release gate\n\n");
        if (!Applies)
        {
            _ = text.Append(string.Create(CultureInfo.InvariantCulture, $"Version {Escape(Version)} is not a stable release of 1.0 or later, so the gate of FR-TST-243 does not apply.\n"));
            return text.ToString();
        }

        _ = text.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"Version {Escape(Version)} needs at least {Required.TotalHours:F0} cumulative campaign hours and no open findings for every registered target (FR-TST-243). Result: {(Passed ? "passed" : "refused")}.\n\n"));
        foreach (string problem in Problems)
        {
            _ = text.Append("- ").Append(Escape(problem)).Append('\n');
        }

        if (Problems.Count > 0)
        {
            _ = text.Append('\n');
        }

        if (Targets.Count == 0)
        {
            return text.ToString();
        }

        _ = text.Append("| Target | Hours | Runs | Open reports | Findings in last run | Result |\n|---|---:|---:|---:|---:|---|\n");
        foreach (FuzzGateTarget target in Targets)
        {
            _ = text.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"| {Escape(target.Target)} | {target.Fuzzed.TotalHours:F2} | {target.Runs} | {target.OpenFindings} | {target.LatestRunFindings} | {(target.Passed ? "ok" : Escape(string.Join("; ", target.Problems)))} |\n"));
        }

        return text.ToString();
    }

    private static string Escape(string text)
    {
        return text.Replace("|", "\\|", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');
    }
}

/// <summary>
/// The release gate of the fuzzing campaigns (T36.23.04, FR-TST-243, goal G8): before 1.0 is published, every registered fuzz target must have
/// run at least 24 cumulative hours in the nightly campaigns (<see cref="FuzzStatistics"/>, which never trims the cumulative time) and must
/// have no open finding.
/// </summary>
/// <remarks>
/// <para>
/// Open findings (the spec names no source): the nightly campaign reports each new signature as an issue or a draft security advisory
/// (T36.23.02) and the finding store is not kept between nights, so a finding is open while its report is open. The caller reads the open
/// reports (<c>FindingReporter.ReadKnown</c> turns the lists of <c>gh</c> into keys, <c>&lt;target&gt;/&lt;signature-hash&gt;</c>) and hands the keys over.
/// A finding of the last recorded run of a target also counts: the finding may not be reported (a failed reporting step), and a fix is only
/// shown to hold by a night in which the target ran clean. A report of a target that is not registered (any more) counts too, so a target
/// cannot leave the registry to hide a finding. Every one of these is conservative: the gate refuses when in doubt.
/// </para>
/// <para>
/// Scope: the gate applies to a stable version of 1.0.0 or later (<see cref="Applies"/>); previews, release candidates and 0.x versions are
/// published without it, and the caller can enforce it for them. A version that is not a version is an error, never a pass.
/// </para>
/// </remarks>
public static partial class FuzzGate
{
    /// <summary>The cumulative campaign hours that every target needs before 1.0 (FR-TST-243).</summary>
    public const int RequiredHours = 24;

    /// <summary>Gets the cumulative campaign time that every target needs before 1.0.</summary>
    public static TimeSpan Required => TimeSpan.FromHours(RequiredHours);

    /// <summary>Tells whether the gate applies to a version: a stable version (no pre-release label) of 1.0.0 or later.</summary>
    /// <param name="version">The version or the tag, with or without the leading <c>v</c>; a build label after <c>+</c> is ignored.</param>
    /// <returns><see langword="true"/> for a stable version of 1.0.0 or later.</returns>
    /// <exception cref="FormatException">The text is not a semantic version.</exception>
    public static bool Applies(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        Match match = SemanticVersion().Match(version);
        if (!match.Success || !int.TryParse(match.Groups["major"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int major)
            || !int.TryParse(match.Groups["minor"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out _)
            || !int.TryParse(match.Groups["patch"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            throw new FormatException($"'{version}' is not a semantic version such as 1.0.0 or v1.2.3-rc.1.");
        }

        return major >= 1 && !match.Groups["pre"].Success;
    }

    /// <summary>Checks the registered targets against the recorded campaigns and the open reports.</summary>
    /// <param name="version">The version that is about to be published.</param>
    /// <param name="registeredTargets">The names of the registered fuzz targets (<c>TargetRegistry</c>) of the commit that is released.</param>
    /// <param name="statistics">The statistics of the nightly campaigns.</param>
    /// <param name="openFindings">The keys (<c>&lt;target&gt;/&lt;signature-hash&gt;</c>) of the findings that have an open report.</param>
    /// <param name="enforce">Whether to apply the gate to a version that <see cref="Applies"/> says it does not apply to.</param>
    /// <param name="required">The cumulative time per target. Default: <see cref="Required"/>; a smaller value is for tests only.</param>
    /// <returns>The report.</returns>
    /// <exception cref="FormatException">The version is not a semantic version.</exception>
    public static FuzzGateReport Evaluate(
        string version,
        IReadOnlyCollection<string> registeredTargets,
        FuzzStatistics statistics,
        IReadOnlySet<string> openFindings,
        bool enforce = false,
        TimeSpan? required = null)
    {
        ArgumentNullException.ThrowIfNull(registeredTargets);
        ArgumentNullException.ThrowIfNull(statistics);
        ArgumentNullException.ThrowIfNull(openFindings);
        TimeSpan needed = required ?? Required;
        if (!Applies(version) && !enforce)
        {
            return new FuzzGateReport(version, false, needed, [], []);
        }

        List<string> problems = [];
        if (registeredTargets.Count == 0)
        {
            problems.Add("No fuzz target is registered, so there is nothing to show for goal G8.");
        }

        if (statistics.WasDamaged)
        {
            problems.Add("The campaign statistics could not be read, so no cumulative time is known.");
        }

        Dictionary<string, int> openByTarget = new(StringComparer.Ordinal);
        foreach (string key in openFindings)
        {
            string target = TargetOf(key);
            openByTarget[target] = openByTarget.GetValueOrDefault(target) + 1;
        }

        SortedSet<string> names = new(registeredTargets, StringComparer.Ordinal);
        List<FuzzGateTarget> targets = [];
        foreach (string name in names)
        {
            FuzzCumulative? total = statistics.CumulativeOf(name);
            double seconds = total?.FuzzSeconds ?? 0;
            int runs = total?.Runs ?? 0;
            int open = openByTarget.GetValueOrDefault(name);
            int latest = statistics.TrendOf(name).Latest?.Findings ?? 0;
            List<string> targetProblems = [];
            if (seconds < needed.TotalSeconds)
            {
                targetProblems.Add(string.Create(CultureInfo.InvariantCulture, $"needs {(needed.TotalSeconds - seconds) / 3600:F2} more hours"));
            }

            if (open > 0)
            {
                targetProblems.Add(string.Create(CultureInfo.InvariantCulture, $"{open} open finding(s)"));
            }

            if (latest > 0)
            {
                targetProblems.Add(string.Create(CultureInfo.InvariantCulture, $"{latest} finding(s) in the last run"));
            }

            targets.Add(new FuzzGateTarget(name, seconds, runs, open, latest, targetProblems));
        }

        foreach ((string target, int count) in openByTarget.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (!names.Contains(target))
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{count} open finding(s) of the target '{target}', which is not registered."));
            }
        }

        return new FuzzGateReport(version, true, needed, targets, problems);
    }

    private static string TargetOf(string key)
    {
        int slash = key.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? key : key[..slash];
    }

    [GeneratedRegex(@"^v?(?<major>[0-9]{1,9})\.(?<minor>[0-9]{1,9})\.(?<patch>[0-9]{1,9})(?<pre>-[0-9A-Za-z][0-9A-Za-z.\-]*)?(?:\+[0-9A-Za-z][0-9A-Za-z.\-]*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex SemanticVersion();
}
