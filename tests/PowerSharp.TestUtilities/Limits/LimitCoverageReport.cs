// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Testing.Limits;

/// <summary>
/// The report of which limits of the catalog of spec 05 section 8.1 have a test that references them (TR-DIA-005, FR-DIA-138): it
/// lists the limits without one, so that the epics that enforce them see what is still untested.
/// </summary>
/// <remarks>
/// <para>
/// A limit counts as covered when a limit test exercised it in this process (<see cref="LimitAssertions.Exercised"/>) or when a C#
/// source file of a test project names it as <c>LimitIds.MaxName</c> or <c>nameof(ResourceLimits.MaxName)</c>. The scan of the sources
/// is a reference check, not proof that the test exceeds the limit; <see cref="LimitAssertions.ExceedsBy"/> is the proof. The report is
/// deterministic: limits are listed in catalog order and the evidence of a limit is the first reference in ordinal path order.
/// </para>
/// </remarks>
public sealed partial class LimitCoverageReport
{
    private readonly Dictionary<LimitId, string> _evidence;

    private LimitCoverageReport(Dictionary<LimitId, string> evidence)
    {
        _evidence = evidence;
        Covered = [.. LimitIds.All.Where(evidence.ContainsKey)];
        Uncovered = [.. LimitIds.All.Where(id => !evidence.ContainsKey(id))];
    }

    /// <summary>Gets the limits that have a test, in catalog order.</summary>
    public IReadOnlyList<LimitId> Covered { get; }

    /// <summary>Gets the limits without a test, in catalog order.</summary>
    public IReadOnlyList<LimitId> Uncovered { get; }

    /// <summary>Gets the number of limits of the catalog.</summary>
    public int Total => Covered.Count + Uncovered.Count;

    /// <summary>Gets what shows that a limit is covered: the relative path of the first source file that references it, or <c>ExceedsBy</c> for a limit exercised in this process.</summary>
    /// <param name="limit">The limit.</param>
    /// <returns>The evidence, or <see langword="null"/> when the limit is not covered.</returns>
    public string? GetEvidence(LimitId limit)
    {
        return _evidence.TryGetValue(limit, out string? evidence) ? evidence : null;
    }

    /// <summary>Creates a report from the limits that are known to have a test.</summary>
    /// <param name="covered">The limits with a test; names that are not limits of the catalog are ignored.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="covered"/> is <see langword="null"/>.</exception>
    public static LimitCoverageReport Create(IEnumerable<LimitId> covered)
    {
        ArgumentNullException.ThrowIfNull(covered);
        var evidence = new Dictionary<LimitId, string>();
        foreach (LimitId id in covered)
        {
            evidence.TryAdd(id, "given");
        }

        return new LimitCoverageReport(Restrict(evidence));
    }

    /// <summary>Creates a report from the C# sources under some directories, and from the limits that limit tests exercised in this process.</summary>
    /// <param name="sourceRoots">The directories to scan, for example the <c>tests</c> directory of the repository; <c>bin</c> and <c>obj</c> directories are skipped.</param>
    /// <param name="includeExercised">Whether the limits of <see cref="LimitAssertions.Exercised"/> count as covered.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sourceRoots"/> is <see langword="null"/>.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory does not exist.</exception>
    public static LimitCoverageReport FromSources(IEnumerable<string> sourceRoots, bool includeExercised = true)
    {
        ArgumentNullException.ThrowIfNull(sourceRoots);
        var evidence = new Dictionary<LimitId, string>();
        if (includeExercised)
        {
            foreach (LimitId id in LimitAssertions.Exercised)
            {
                evidence[id] = "ExceedsBy";
            }
        }

        foreach (string root in sourceRoots)
        {
            string full = Path.GetFullPath(root);
            if (!Directory.Exists(full))
            {
                throw new DirectoryNotFoundException("The source directory '" + root + "' does not exist.");
            }

            foreach (string file in EnumerateSources(full))
            {
                string text = File.ReadAllText(file);
                if (!text.Contains("LimitIds", StringComparison.Ordinal) && !text.Contains("ResourceLimits", StringComparison.Ordinal))
                {
                    continue;
                }

                string relative = Path.GetRelativePath(full, file).Replace('\\', '/');
                foreach (Regex pattern in new[] { LimitIdsReference(), NameofReference() })
                {
                    foreach (Match match in pattern.Matches(text))
                    {
                        evidence.TryAdd(new LimitId(match.Groups["name"].Value), relative);
                    }
                }
            }
        }

        return new LimitCoverageReport(Restrict(evidence));
    }

    /// <summary>Creates the report for the <c>tests</c> directory of the repository that holds the running test assembly.</summary>
    /// <param name="includeExercised">Whether the limits of <see cref="LimitAssertions.Exercised"/> count as covered.</param>
    /// <returns>The report.</returns>
    /// <exception cref="CorpusException">No directory above the test assembly holds <c>PowerSharp.slnx</c>.</exception>
    public static LimitCoverageReport FromRepositoryTests(bool includeExercised = true)
    {
        string root = CorpusCatalog.FindRepositoryRoot(AppContext.BaseDirectory);
        return FromSources([Path.Combine(root, "tests")], includeExercised);
    }

    /// <summary>Fails the test when a limit has no test; the message is <see cref="ToString"/>.</summary>
    /// <exception cref="AssertFailedException">At least one limit is uncovered.</exception>
    public void AssertAllCovered()
    {
        if (Uncovered.Count > 0)
        {
            Assert.Fail(ToString());
        }
    }

    /// <summary>Describes the report: the limits without a test, one per line, or a statement that there are none.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        if (Uncovered.Count == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Every one of the {Total} limits of spec 05 section 8.1 is referenced by a test.");
        }

        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{Uncovered.Count} of {Total} limits of spec 05 section 8.1 have no test that references them:");
        foreach (LimitId id in Uncovered)
        {
            text.AppendLine().Append("  ").Append(id.Name);
        }

        return text.ToString();
    }

    private static Dictionary<LimitId, string> Restrict(Dictionary<LimitId, string> evidence)
    {
        var known = new HashSet<LimitId>(LimitIds.All);
        return evidence.Where(pair => known.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    private static List<string> EnumerateSources(string root)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true };
        var pending = new Stack<string>();
        pending.Push(root);
        var files = new List<string>();
        while (pending.Count > 0)
        {
            string directory = pending.Pop();
            files.AddRange(Directory.EnumerateFiles(directory, "*.cs", options));
            foreach (string child in Directory.EnumerateDirectories(directory, "*", options))
            {
                string name = Path.GetFileName(child);
                if (!string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase) && !string.Equals(name, "obj", StringComparison.OrdinalIgnoreCase))
                {
                    pending.Push(child);
                }
            }
        }

        files.Sort(StringComparer.Ordinal);
        return files;
    }

    [GeneratedRegex(@"\bLimitIds\s*\.\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant)]
    private static partial Regex LimitIdsReference();

    [GeneratedRegex(@"\bnameof\s*\(\s*(?:[A-Za-z0-9_.]*\.)?ResourceLimits\s*\.\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex NameofReference();
}
