using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Coverage;

/// <summary>The line and branch coverage of one assembly.</summary>
/// <param name="Name">The assembly name as the report spells it (the <c>name</c> of the Cobertura package).</param>
/// <param name="LinesCovered">Lines with at least one hit.</param>
/// <param name="LinesValid">Lines that can be hit.</param>
/// <param name="BranchesCovered">Branches that were taken.</param>
/// <param name="BranchesValid">Branches that exist.</param>
internal sealed record AssemblyCoverage(string Name, int LinesCovered, int LinesValid, int BranchesCovered, int BranchesValid)
{
    /// <summary>Gets the percentage of covered lines, or <see langword="null"/> for an assembly without instrumented lines.</summary>
    public double? LinePercent => LinesValid == 0 ? null : 100.0 * LinesCovered / LinesValid;

    /// <summary>Gets the percentage of covered branches, or <see langword="null"/> for an assembly without branches.</summary>
    public double? BranchPercent => BranchesValid == 0 ? null : 100.0 * BranchesCovered / BranchesValid;
}

/// <summary>A Cobertura file that cannot be read.</summary>
internal sealed class CoverageFormatException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="CoverageFormatException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    public CoverageFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CoverageFormatException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="inner">The cause.</param>
    public CoverageFormatException(string message, Exception inner)
        : base(message, inner)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CoverageFormatException"/> class.</summary>
    public CoverageFormatException()
    {
    }
}

/// <summary>
/// Reads the Cobertura reports that <c>dotnet test</c> writes with <c>-p:PowerSharpCoverage=true</c> (one
/// <c>&lt;Project&gt;.cobertura.xml</c> per test project, tests/Directory.Build.props) and totals them per assembly
/// (FR-TST-440, FR-TST-441).
/// </summary>
/// <remarks>
/// <para>
/// A report holds one <c>package</c> per instrumented assembly. Lines are counted from the <c>line</c> elements, not from
/// the rate attributes, so that several reports of the same assembly (the assembly is exercised by more than one test project)
/// can be merged: a line is identified by its source file and number, it is covered when any report hits it, and a branch line
/// takes the larger covered count and the larger total of the reports. That is exact for one report and a lower bound for
/// several, because two runs may cover different branches of the same line.
/// </para>
/// <para>
/// Assembly names are compared without regard to case. The class-level <c>lines</c> element is used when a class has one,
/// otherwise the lines of its methods.
/// </para>
/// </remarks>
internal static partial class CoberturaReport
{
    /// <summary>The file name suffix of the reports.</summary>
    public const string FileSuffix = ".cobertura.xml";

    /// <summary>Reads reports from files and directories and totals them per assembly.</summary>
    /// <param name="paths">Report files, or directories searched recursively for <c>*.cobertura.xml</c>.</param>
    /// <returns>The assemblies ordered by name (ordinal, ignoring case).</returns>
    /// <exception cref="CoverageFormatException">A path does not exist or a report is not Cobertura XML.</exception>
    public static IReadOnlyList<AssemblyCoverage> Read(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Accumulator accumulator = new();
        int files = 0;
        foreach (string file in ExpandFiles(paths))
        {
            using FileStream stream = File.OpenRead(file);
            accumulator.Add(Load(stream, file));
            files++;
        }

        if (files == 0)
        {
            throw new CoverageFormatException("no Cobertura report (*.cobertura.xml) was found in the given paths");
        }

        return accumulator.ToResult();
    }

    /// <summary>Reads one report from a stream.</summary>
    /// <param name="xml">The report.</param>
    /// <returns>The assemblies of the report ordered by name (ordinal, ignoring case).</returns>
    /// <exception cref="CoverageFormatException">The stream is not Cobertura XML.</exception>
    public static IReadOnlyList<AssemblyCoverage> Read(Stream xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        Accumulator accumulator = new();
        accumulator.Add(Load(xml, "report"));
        return accumulator.ToResult();
    }

    /// <summary>Gets the coverage of all assemblies that match one of the patterns, as if they were one assembly.</summary>
    /// <param name="assemblies">The assemblies.</param>
    /// <param name="patterns">Names with <c>*</c> wildcards.</param>
    /// <returns>The sums, or <see langword="null"/> when no assembly matches.</returns>
    public static AssemblyCoverage? Total(IEnumerable<AssemblyCoverage> assemblies, IReadOnlyList<string> patterns)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        List<AssemblyCoverage> matched = [.. assemblies.Where(a => patterns.Any(p => Glob.IsMatch(p, a.Name)))];
        return matched.Count == 0
            ? null
            : new AssemblyCoverage(
                "(total)",
                matched.Sum(a => a.LinesCovered),
                matched.Sum(a => a.LinesValid),
                matched.Sum(a => a.BranchesCovered),
                matched.Sum(a => a.BranchesValid));
    }

    private static IEnumerable<string> ExpandFiles(IEnumerable<string> paths)
    {
        List<string> files = [];
        foreach (string path in paths)
        {
            if (File.Exists(path))
            {
                files.Add(Path.GetFullPath(path));
            }
            else if (Directory.Exists(path))
            {
                files.AddRange(Directory.EnumerateFiles(path, "*" + FileSuffix, SearchOption.AllDirectories).Select(Path.GetFullPath));
            }
            else
            {
                throw new CoverageFormatException($"the coverage path '{path}' does not exist");
            }
        }

        return files.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    }

    private static List<PackageLines> Load(Stream stream, string source)
    {
        XDocument document;
        try
        {
            XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(stream, settings);
            document = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new CoverageFormatException($"{source} is not valid XML: {ex.Message}", ex);
        }

        if (document.Root is null || document.Root.Name.LocalName != "coverage")
        {
            throw new CoverageFormatException($"{source} is not a Cobertura report (the root element is not 'coverage')");
        }

        List<PackageLines> packages = [];
        foreach (XElement package in document.Root.Descendants("package"))
        {
            string? name = (string?)package.Attribute("name");
            if (string.IsNullOrEmpty(name))
            {
                throw new CoverageFormatException($"{source} has a package without a name");
            }

            Dictionary<LineKey, LineData> lines = [];
            foreach (XElement cls in package.Descendants("class"))
            {
                string file = ((string?)cls.Attribute("filename") ?? string.Empty).Replace('\\', '/');
                IEnumerable<XElement> classLines = cls.Elements("lines").Elements("line");
                if (!cls.Elements("lines").Any())
                {
                    classLines = cls.Elements("methods").Elements("method").Elements("lines").Elements("line");
                }

                foreach (XElement line in classLines)
                {
                    if (!int.TryParse((string?)line.Attribute("number"), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                    {
                        throw new CoverageFormatException($"{source} has a line without a number in {file}");
                    }

                    long.TryParse((string?)line.Attribute("hits"), NumberStyles.None, CultureInfo.InvariantCulture, out long hits);
                    int covered = 0;
                    int total = 0;
                    Match condition = ConditionCoverage().Match((string?)line.Attribute("condition-coverage") ?? string.Empty);
                    if (condition.Success)
                    {
                        covered = int.Parse(condition.Groups["covered"].Value, CultureInfo.InvariantCulture);
                        total = int.Parse(condition.Groups["total"].Value, CultureInfo.InvariantCulture);
                    }

                    LineKey key = new(file, number);
                    lines[key] = lines.TryGetValue(key, out LineData existing)
                        ? new LineData(existing.Hits + hits, Math.Max(existing.BranchesCovered, covered), Math.Max(existing.BranchesTotal, total))
                        : new LineData(hits, covered, total);
                }
            }

            packages.Add(new PackageLines(name, lines));
        }

        return packages;
    }

    [GeneratedRegex(@"\((?<covered>\d+)/(?<total>\d+)\)")]
    private static partial Regex ConditionCoverage();

    private readonly record struct LineKey(string File, int Number);

    private readonly record struct LineData(long Hits, int BranchesCovered, int BranchesTotal);

    private sealed record PackageLines(string Name, Dictionary<LineKey, LineData> Lines);

    private sealed class Accumulator
    {
        private readonly Dictionary<string, (string Name, Dictionary<LineKey, LineData> Lines)> _assemblies = new(StringComparer.OrdinalIgnoreCase);

        public void Add(IEnumerable<PackageLines> packages)
        {
            foreach (PackageLines package in packages)
            {
                if (!_assemblies.TryGetValue(package.Name, out (string Name, Dictionary<LineKey, LineData> Lines) target))
                {
                    target = (package.Name, []);
                    _assemblies.Add(package.Name, target);
                }

                foreach ((LineKey key, LineData data) in package.Lines)
                {
                    target.Lines[key] = target.Lines.TryGetValue(key, out LineData existing)
                        ? new LineData(existing.Hits + data.Hits, Math.Max(existing.BranchesCovered, data.BranchesCovered), Math.Max(existing.BranchesTotal, data.BranchesTotal))
                        : data;
                }
            }
        }

        public IReadOnlyList<AssemblyCoverage> ToResult()
        {
            return [.. _assemblies.Values
                .Select(a => new AssemblyCoverage(
                    a.Name,
                    a.Lines.Values.Count(l => l.Hits > 0),
                    a.Lines.Count,
                    a.Lines.Values.Sum(l => l.BranchesCovered),
                    a.Lines.Values.Sum(l => l.BranchesTotal)))
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Name, StringComparer.Ordinal)];
        }
    }
}

/// <summary>Matching of assembly names with <c>*</c> wildcards.</summary>
internal static class Glob
{
    /// <summary>Tells whether a name matches a pattern.</summary>
    /// <param name="pattern">A name in which <c>*</c> stands for any characters.</param>
    /// <param name="name">The assembly name.</param>
    /// <returns><see langword="true"/> when the whole name matches, ignoring case.</returns>
    public static bool IsMatch(string pattern, string name)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(name);
        return Matches(pattern.AsSpan(), name.AsSpan());
    }

    /// <summary>Tells whether a pattern contains a wildcard.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns><see langword="true"/> when it contains <c>*</c>.</returns>
    public static bool HasWildcard(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return pattern.Contains('*', StringComparison.Ordinal);
    }

    private static bool Matches(ReadOnlySpan<char> pattern, ReadOnlySpan<char> name)
    {
        int star = pattern.IndexOf('*');
        if (star < 0)
        {
            return pattern.Equals(name, StringComparison.OrdinalIgnoreCase);
        }

        ReadOnlySpan<char> head = pattern[..star];
        if (!name.StartsWith(head, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ReadOnlySpan<char> restPattern = pattern[(star + 1)..];
        ReadOnlySpan<char> rest = name[head.Length..];
        for (int skip = 0; skip <= rest.Length; skip++)
        {
            if (Matches(restPattern, rest[skip..]))
            {
                return true;
            }
        }

        return false;
    }
}
