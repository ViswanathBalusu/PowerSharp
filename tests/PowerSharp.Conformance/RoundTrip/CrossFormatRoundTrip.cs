// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Harness;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>One step of a chain of formats: it turns the bytes of a file into the bytes of a file of another format.</summary>
/// <param name="From">The format that it reads, as <c>CorpusFile.Format</c> writes it, for example <c>pptx</c>.</param>
/// <param name="To">The format that it writes.</param>
/// <param name="Convert">Converts a file. It adds each loss that the library reports, as <c>PS2241:effect.glow</c>: the code, a colon and the feature key.</param>
public sealed record FormatConversion(string From, string To, Func<byte[], ICollection<string>, byte[]> Convert);

/// <summary>What a chain of formats did to one file.</summary>
/// <param name="Result">The differences between the input and the last output, those that no rule accepts and those that one does, with the number for each rule.</param>
/// <param name="ReportedLosses">The losses that the steps reported, each once, in order.</param>
/// <param name="UnseenLosses">The reported losses for which no rule accepted a difference: the loss was announced, and the comparison does not show it.</param>
public sealed record CrossFormatFileResult(RoundTripFileResult Result, IReadOnlyList<string> ReportedLosses, IReadOnlyList<string> UnseenLosses);

/// <summary>
/// The round trip through other formats (T36.25.01, FR-TST-096): the steps of a chain convert a file one after another, for example PPTX to PPT to PPTX, and the last output is
/// compared with the input. A difference is accepted by a normalization rule of the repository or by a rule of the profile of the chain, which the chapter of the format in the middle
/// owns; every other difference is a failure.
/// </summary>
/// <remarks>
/// <para>
/// A rule of the profile can name losses. It then accepts a difference only when a step of the chain reported one of them for the file, so a feature that is lost without a word
/// fails, whatever the profile says about the feature.
/// </para>
/// <para>The chain runs twice, and both last outputs must be the same bytes (FR-TST-093).</para>
/// </remarks>
public sealed class CrossFormatRoundTrip
{
    private readonly IReadOnlyList<FormatConversion> _steps;
    private readonly CrossFormatProfile _profile;
    private readonly NormalizationProfile _normalizations;

    /// <summary>Initializes a chain.</summary>
    /// <param name="steps">The steps. Each reads what the one before it writes, and the last writes the format that the first reads.</param>
    /// <param name="profile">The rules of the chain.</param>
    /// <param name="normalizations">The normalization rules; <see langword="null"/> for those of the repository.</param>
    /// <exception cref="ArgumentException">The steps are no such chain, or the profile is for another one.</exception>
    public CrossFormatRoundTrip(IReadOnlyList<FormatConversion> steps, CrossFormatProfile profile, NormalizationProfile? normalizations = null)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(profile);
        if (steps.Count < 2 || steps[^1].To != steps[0].From || steps.Zip(steps.Skip(1)).Any(static pair => pair.First.To != pair.Second.From))
        {
            throw new ArgumentException("The steps do not lead from a format through another one back to it.", nameof(steps));
        }

        Formats = [steps[0].From, .. steps.Select(static step => step.To)];
        if (!Formats.SequenceEqual(profile.Chain, StringComparer.Ordinal))
        {
            throw new ArgumentException("The profile is for " + string.Join(" to ", profile.Chain) + ".", nameof(profile));
        }

        _steps = steps;
        _profile = profile;
        _normalizations = normalizations ?? NormalizationProfile.Default;
    }

    /// <summary>Gets the formats of the chain, the first and the last being the same.</summary>
    public IReadOnlyList<string> Formats { get; }

    /// <summary>Runs files of the corpus by their manifest IDs.</summary>
    /// <param name="ids">The IDs.</param>
    /// <param name="catalog">The corpus; <see langword="null"/> for that of the repository.</param>
    /// <returns>The results, in the order of the IDs. A file of another format and one that is not in the cache are skipped.</returns>
    /// <exception cref="CorpusException">The manifest has no file with one of the IDs.</exception>
    public CrossFormatReport RunIds(IEnumerable<string> ids, CorpusCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(ids);
        catalog ??= CorpusApi.Default;
        return Run(ids.Select(catalog.Get).Select(file => new KeyValuePair<string, Func<byte[]?>>(file.Id, () => file.Format == Formats[0] && file.IsCached ? file.ReadAllBytes() : null)));
    }

    /// <summary>Runs files that are not in the corpus.</summary>
    /// <param name="files">A name for the report and the bytes of each file.</param>
    /// <returns>The results, in the order of the files.</returns>
    public CrossFormatReport RunFiles(params IEnumerable<KeyValuePair<string, byte[]>> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return Run(files.Select(static file => new KeyValuePair<string, Func<byte[]?>>(file.Key, () => file.Value)));
    }

    /// <summary>Runs one file.</summary>
    /// <param name="name">A name for the report.</param>
    /// <param name="input">The bytes.</param>
    /// <returns>The result. A step that throws <see cref="FeatureNotSupportedException"/> gives <see cref="RoundTripOutcome.NotSupported"/>, any other exception a failure.</returns>
    public CrossFormatFileResult RunFile(string name, byte[] input)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(input);
        SortedSet<string> losses = new(StringComparer.Ordinal);
        List<RoundTripFinding> failures = [];
        byte[]? output = Convert(input, losses, failures, out string? refusal);
        if (refusal is not null)
        {
            return new CrossFormatFileResult(NotRun(name, RoundTripOutcome.NotSupported, refusal, isNotCached: false), [.. losses], []);
        }

        List<RoundTripFinding> accepted = [];
        SortedDictionary<string, int> counts = new(StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal);
        bool isTruncated = false;
        if (output is not null)
        {
            // The rules of the chain are for the differences that the normalizations of the repository leave.
            PackageComparison comparison = PackageComparer.Compare(input, output, _normalizations);
            isTruncated = comparison.IsTruncated;
            accepted.AddRange(comparison.Accepted);
            foreach ((string rule, int count) in comparison.AcceptedCounts)
            {
                counts.Add(rule, count);
            }

            var types = PartTypes.Of(input, output);
            foreach (RoundTripFinding finding in comparison.Failures)
            {
                if (_profile.FindRule(finding, types.Get(finding.Part), losses) is not { } rule)
                {
                    failures.Add(finding);
                    continue;
                }

                accepted.Add(finding with { AcceptedByRule = rule.Id });
                counts[rule.Id] = counts.GetValueOrDefault(rule.Id) + 1;
                seen.UnionWith(losses.Where(rule.Explains));
            }

            byte[]? again = Convert(input, new List<string>(), failures, out refusal);
            if (again is null || PackageComparer.DescribeByteDifference(output, again) is not null)
            {
                string difference = again is null ? refusal ?? "nothing" : PackageComparer.DescribeByteDifference(output, again)!;
                failures.Add(new RoundTripFinding("PSH-RT-006", PackageComparer.PackagePlace, null, "SecondRun", "the bytes of the first run", difference, null));
            }
        }

        RoundTripOutcome outcome = failures.Count == 0 ? RoundTripOutcome.Passed : RoundTripOutcome.Failed;
        return new CrossFormatFileResult(new RoundTripFileResult(name, outcome, failures, accepted, counts, isTruncated, SkipReason: null), [.. losses], [.. losses.Where(loss => !seen.Contains(loss))]);
    }

    private static RoundTripFileResult NotRun(string name, RoundTripOutcome outcome, string reason, bool isNotCached)
    {
        return new RoundTripFileResult(name, outcome, [], [], new Dictionary<string, int>(), IsTruncated: false, reason) { IsNotCached = isNotCached };
    }

    private CrossFormatReport Run(IEnumerable<KeyValuePair<string, Func<byte[]?>>> files)
    {
        return new CrossFormatReport(Formats, _profile, [.. files.Select(file => file.Value() is { } input
            ? RunFile(file.Key, input)
            : new CrossFormatFileResult(NotRun(file.Key, RoundTripOutcome.Skipped, "not in the cache, or not a file of the format " + Formats[0], isNotCached: true), [], []))]);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a step throws is the finding; the other files must still run.")]
    private byte[]? Convert(byte[] input, ICollection<string> losses, List<RoundTripFinding> failures, out string? refusal)
    {
        refusal = null;

        // A copy, so that a step that changes its input cannot change what the output is compared with.
        byte[] current = [.. input];
        foreach (FormatConversion step in _steps)
        {
            string name = step.From + " to " + step.To;
            try
            {
                current = step.Convert(current, losses);
            }
            catch (FeatureNotSupportedException ex)
            {
                refusal = "not supported by " + name + ": " + ex.Message;
                return null;
            }
            catch (Exception ex)
            {
                failures.Add(new RoundTripFinding("PSH-RT-008", PackageComparer.PackagePlace, null, name, null, "threw " + ex.GetType().FullName + ": " + ex.Message, null));
                return null;
            }
        }

        return current;
    }

    // The content types of the parts of the input, and of those that only the output has.
    private sealed class PartTypes
    {
        private readonly Dictionary<string, string?> _types = new(StringComparer.Ordinal);

        public static PartTypes Of(params ReadOnlySpan<byte[]> packages)
        {
            var types = new PartTypes();
            foreach (byte[] package in packages)
            {
                try
                {
                    foreach (PackagePart part in PackageSnapshot.Read(package).Parts.Values)
                    {
                        _ = types._types.TryAdd(part.Name, part.ContentType);
                    }
                }
                catch (InvalidDataException)
                {
                    // The comparison has reported it.
                }
            }

            return types;
        }

        public string? Get(string part)
        {
            return _types.GetValueOrDefault(part);
        }
    }
}

/// <summary>The results of a chain of formats, in the order of the files.</summary>
public sealed class CrossFormatReport
{
    private readonly CrossFormatProfile _profile;

    internal CrossFormatReport(IReadOnlyList<string> formats, CrossFormatProfile profile, IReadOnlyList<CrossFormatFileResult> files)
    {
        _profile = profile;
        Files = files;
        Results = new RoundTripReport("files through " + string.Join(" to ", formats), formats[0], [.. files.Select(static file => file.Result)]);
        LossesByRule = new SortedDictionary<string, int>(
            files.SelectMany(static file => file.Result.AcceptedCounts)
                .Where(count => profile.Rules.Any(rule => rule.Id == count.Key))
                .GroupBy(static count => count.Key, StringComparer.Ordinal)
                .ToDictionary(static group => group.Key, static group => group.Sum(static count => count.Value), StringComparer.Ordinal),
            StringComparer.Ordinal);
    }

    /// <summary>Gets the result of each file with the losses that were reported for it.</summary>
    public IReadOnlyList<CrossFormatFileResult> Files { get; }

    /// <summary>Gets the results as those of a round trip, for the reports of the harness.</summary>
    public RoundTripReport Results { get; }

    /// <summary>Gets the number of differences in all files that each rule of the profile accepted. A rule that accepted none is not there.</summary>
    public IReadOnlyDictionary<string, int> LossesByRule { get; }

    /// <summary>Ends the test as <see cref="RoundTripReport.AssertSucceeded"/> does.</summary>
    public void AssertSucceeded()
    {
        Results.AssertSucceeded();
    }

    /// <summary>Gives the counts, the findings of the files that did not pass, and what was lost by rule.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        StringBuilder text = new(Results.ToString());
        foreach (CrossFormatRule rule in _profile.Rules.Where(rule => LossesByRule.ContainsKey(rule.Id)))
        {
            int files = Files.Count(file => file.Result.AcceptedCounts.ContainsKey(rule.Id));
            text.Append(CultureInfo.InvariantCulture, $"\n{rule.Id}: {LossesByRule[rule.Id]} in {files} files: {rule.Description}");
        }

        return text.ToString();
    }
}
