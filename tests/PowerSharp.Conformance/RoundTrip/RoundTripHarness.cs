// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Harness;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// The round-trip harness (T36.03.04). For each file it loads and saves without an edit and compares the output with the input (FR-TST-090 to FR-TST-092), then loads and saves that
/// output and requires the same bytes again (FR-TST-093). A <see cref="FeatureNotSupportedException"/> of the first pass gives <see cref="RoundTripOutcome.NotSupported"/> and no
/// failure, so a format can be registered before its loader and saver are complete. Any other exception is a failure, and so is any exception of the second pass: what the library
/// has written it must support.
/// </summary>
/// <example>
/// Two lines run a format over files of the corpus:
/// <code>
/// IRoundTripSubject pptx = RoundTripSubject.Create("pptx", static s => Presentation.Load(s, new LoadOptions { Format = DocumentFormat.Pptx }), static (p, s) => p.Save(s, DocumentFormat.Pptx));
/// new RoundTripHarness(pptx).RunIds(["team-authored/svg-picture"]).AssertSucceeded();
/// </code>
/// </example>
public sealed class RoundTripHarness
{
    private readonly IRoundTripSubject _subject;
    private readonly NormalizationProfile _profile;
    private readonly CorpusCatalog? _catalog;

    /// <summary>Initializes a harness.</summary>
    /// <param name="subject">The load and save functions.</param>
    /// <param name="profile">The normalization rules; <see langword="null"/> for those of the repository.</param>
    /// <param name="catalog">The corpus; <see langword="null"/> for that of the repository.</param>
    public RoundTripHarness(IRoundTripSubject subject, NormalizationProfile? profile = null, CorpusCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        _subject = subject;
        _profile = profile ?? NormalizationProfile.Default;
        _catalog = catalog;
    }

    private CorpusCatalog Catalog => _catalog ?? CorpusApi.Default;

    /// <summary>Runs the files of a subset of the corpus.</summary>
    /// <param name="name">The name of the subset, for example <c>m1-roundtrip</c>.</param>
    /// <returns>The results. A subset without files gives a report without results, which <see cref="RoundTripReport.AssertSucceeded"/> does not let pass.</returns>
    /// <exception cref="CorpusException">There is no such subset.</exception>
    public RoundTripReport RunSubset(string name)
    {
        return Run("the subset '" + name + "'", Catalog.Subset(name));
    }

    /// <summary>Runs files by their manifest IDs.</summary>
    /// <param name="ids">The IDs.</param>
    /// <returns>The results, in the order of the IDs.</returns>
    /// <exception cref="CorpusException">The manifest has no file with one of the IDs.</exception>
    public RoundTripReport RunIds(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return Run("a list of files", [.. ids.Select(Catalog.Get)]);
    }

    /// <summary>Runs one file that is not in the corpus.</summary>
    /// <param name="name">A name for the report.</param>
    /// <param name="input">The bytes.</param>
    /// <returns>The result.</returns>
    public RoundTripFileResult RunFile(string name, byte[] input)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(input);
        List<RoundTripFinding> failures = [];
        PackageComparison? comparison = null;
        byte[]? first = LoadAndSave(input, "first", failures, out string? refusal);
        if (refusal is not null)
        {
            return NotRun(name, RoundTripOutcome.NotSupported, refusal, isNotCached: false);
        }

        if (first is not null)
        {
            comparison = PackageComparer.Compare(input, first, _profile);
            failures.AddRange(comparison.Failures);
            byte[]? second = LoadAndSave(first, "second", failures, out refusal);
            if (refusal is not null)
            {
                failures.Add(new RoundTripFinding("PSH-RT-008", PackageComparer.PackagePlace, null, "SecondPass", null, "the output of the library is " + refusal, null));
            }

            if (second is not null && PackageComparer.DescribeByteDifference(first, second) is { } difference)
            {
                failures.Add(new RoundTripFinding("PSH-RT-006", PackageComparer.PackagePlace, null, "SecondSave", "the bytes of the first save", difference, null));
            }
        }

        return new RoundTripFileResult(
            name,
            failures.Count == 0 ? RoundTripOutcome.Passed : RoundTripOutcome.Failed,
            failures,
            comparison?.Accepted ?? [],
            comparison?.AcceptedCounts ?? new Dictionary<string, int>(),
            comparison?.IsTruncated ?? false,
            SkipReason: null);
    }

    private static RoundTripFileResult NotRun(string id, RoundTripOutcome outcome, string reason, bool isNotCached)
    {
        return new RoundTripFileResult(id, outcome, [], [], new Dictionary<string, int>(), IsTruncated: false, reason) { IsNotCached = isNotCached };
    }

    private RoundTripReport Run(string selection, IReadOnlyList<CorpusFile> files)
    {
        return new RoundTripReport(selection, _subject.Format, [.. files.Select(RunFile)]);
    }

    private RoundTripFileResult RunFile(CorpusFile file)
    {
        if (!string.Equals(file.Format, _subject.Format, StringComparison.Ordinal))
        {
            return NotRun(file.Id, RoundTripOutcome.Skipped, "a file of the format " + file.Format, isNotCached: false);
        }

        return file.IsCached ? RunFile(file.Id, file.ReadAllBytes()) : NotRun(file.Id, RoundTripOutcome.Skipped, "not in the cache", isNotCached: true);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the subject throws is the finding; the other files must still run.")]
    private byte[]? LoadAndSave(byte[] input, string pass, List<RoundTripFinding> failures, out string? refusal)
    {
        refusal = null;
        string step = "Load";
        object? document = null;
        try
        {
            // A copy, so that a subject that changes or keeps its input cannot change what its output is compared with.
            document = _subject.Load(new MemoryStream([.. input], writable: false));
            step = "Save";
            using MemoryStream output = new();
            _subject.Save(document, output);
            return output.ToArray();
        }
        catch (FeatureNotSupportedException ex)
        {
            refusal = "not supported by " + step + ": " + ex.Message;
            return null;
        }
        catch (Exception ex)
        {
            failures.Add(new RoundTripFinding("PSH-RT-008", PackageComparer.PackagePlace, null, step, null, "the " + pass + " pass threw " + ex.GetType().FullName + ": " + ex.Message, null));
            return null;
        }
        finally
        {
            (document as IDisposable)?.Dispose();
        }
    }
}
