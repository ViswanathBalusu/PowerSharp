using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Coverage;

/// <summary>How serious a finding of the gate is.</summary>
internal enum FindingSeverity
{
    /// <summary>For information; never fails the gate.</summary>
    Info,

    /// <summary>A problem that is only reported (a target before it is enforced).</summary>
    Warning,

    /// <summary>A problem that fails the gate.</summary>
    Error,
}

/// <summary>One result of the gate.</summary>
/// <param name="Severity">How serious it is.</param>
/// <param name="Kind"><c>below-target</c>, <c>no-data</c>, <c>dropped</c>, <c>dropped-justified</c> or <c>missing-from-run</c>.</param>
/// <param name="Assembly">The assembly, or <c>(overall)</c>.</param>
/// <param name="Message">The sentence for the report.</param>
internal sealed record GateFinding(FindingSeverity Severity, string Kind, string Assembly, string Message);

/// <summary>What the gate was asked.</summary>
/// <param name="Milestone">The milestone number the project is in; targets are enforced from <see cref="CoverageTargets.EnforcedFrom"/> on.</param>
/// <param name="Baseline">The coverage of the base branch, or <see langword="null"/> to skip the comparison of FR-TST-442.</param>
/// <param name="TouchedAssemblies">The assemblies the pull request touches, or <see langword="null"/> when that is not known (every assembly then counts as touched).</param>
/// <param name="Justification">The justification line of the pull-request description, or <see langword="null"/> when there is none.</param>
internal sealed record GateOptions(int Milestone, IReadOnlyList<AssemblyCoverage>? Baseline, IReadOnlySet<string>? TouchedAssemblies, string? Justification);

/// <summary>The outcome of the gate.</summary>
/// <param name="Milestone">The milestone number the gate ran for.</param>
/// <param name="Enforced">Whether missed targets fail the gate in that milestone.</param>
/// <param name="Assemblies">The coverage of the run.</param>
/// <param name="Baseline">The coverage of the base branch, or <see langword="null"/>.</param>
/// <param name="Overall">The product assemblies together, or <see langword="null"/> when the targets have no overall rule or nothing matched.</param>
/// <param name="Findings">What the gate found, ordered by severity (errors first), assembly and kind.</param>
internal sealed record GateResult(
    int Milestone,
    bool Enforced,
    IReadOnlyList<AssemblyCoverage> Assemblies,
    IReadOnlyList<AssemblyCoverage>? Baseline,
    AssemblyCoverage? Overall,
    IReadOnlyList<GateFinding> Findings)
{
    /// <summary>Gets a value indicating whether the gate passes: no finding is an error.</summary>
    public bool Passed => Findings.All(f => f.Severity != FindingSeverity.Error);

    /// <summary>Gets the number of findings of a severity.</summary>
    /// <param name="severity">The severity.</param>
    /// <returns>The count.</returns>
    public int Count(FindingSeverity severity)
    {
        return Findings.Count(f => f.Severity == severity);
    }
}

/// <summary>
/// The coverage gate (T36.11.02, spec 36 section 4.18). Per assembly it checks the line and branch targets of FR-TST-441 (an
/// error from the milestone that eng/coverage-targets.json names, M7, a warning before), and with the coverage of the base
/// branch it fails an assembly that the pull request touches and whose line coverage drops by more than 0.5 percentage points
/// (FR-TST-442) unless the description of the pull request carries a <c>Coverage-Justification:</c> line.
/// </summary>
internal static partial class CoverageGate
{
    /// <summary>The value of the <c>schema</c> property of the JSON report.</summary>
    public const string Schema = "powersharp-coverage-gate/1";

    /// <summary>The name of the line in the description of a pull request that justifies a drop.</summary>
    public const string JustificationLabel = "Coverage-Justification";

    private const double Epsilon = 1e-9;

    /// <summary>Runs the gate.</summary>
    /// <param name="current">The coverage of the run.</param>
    /// <param name="targets">The targets.</param>
    /// <param name="options">The milestone, the base branch, the touched assemblies and the justification.</param>
    /// <returns>The result.</returns>
    public static GateResult Evaluate(IReadOnlyList<AssemblyCoverage> current, CoverageTargets targets, GateOptions options)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(options);
        bool enforced = targets.IsEnforced(options.Milestone);
        FindingSeverity targetSeverity = enforced ? FindingSeverity.Error : FindingSeverity.Warning;
        string enforcedNote = enforced ? string.Empty : $" (reported only; enforced from M{targets.EnforcedFrom.ToString(CultureInfo.InvariantCulture)})";
        List<GateFinding> findings = [];

        foreach (CoverageRule rule in targets.Rules)
        {
            foreach (string pattern in rule.Assemblies)
            {
                List<AssemblyCoverage> matches = [.. current.Where(a => Glob.IsMatch(pattern, a.Name))];
                if (matches.Count == 0 && !Glob.HasWildcard(pattern))
                {
                    findings.Add(new GateFinding(targetSeverity, "no-data", pattern, $"{pattern}: no coverage data in the run, so the target '{rule.Name}' cannot be checked{enforcedNote}."));
                }

                foreach (AssemblyCoverage assembly in matches)
                {
                    CheckTarget(findings, targetSeverity, enforcedNote, rule, assembly, "lines", rule.Lines, assembly.LinePercent);
                    CheckTarget(findings, targetSeverity, enforcedNote, rule, assembly, "branches", rule.Branches, assembly.BranchPercent);
                }
            }
        }

        AssemblyCoverage? overall = null;
        if (targets.Overall is { } overallRule)
        {
            overall = CoberturaReport.Total(current, overallRule.Include);
            if (overall is null)
            {
                findings.Add(new GateFinding(targetSeverity, "no-data", "(overall)", $"(overall): no product assembly in the run, so the overall target cannot be checked{enforcedNote}."));
            }
            else if (overall.LinePercent is { } linePercent && linePercent + Epsilon < overallRule.Lines)
            {
                findings.Add(new GateFinding(
                    targetSeverity,
                    "below-target",
                    "(overall)",
                    $"(overall): line coverage {Percent(linePercent)} is below the overall target {Percent(overallRule.Lines)}{enforcedNote}."));
            }
        }

        if (options.Baseline is not null)
        {
            CompareWithBaseline(findings, current, options, targets.MaxDropPoints);
        }

        IReadOnlyList<GateFinding> ordered =
        [
            .. findings
                .OrderByDescending(f => f.Severity)
                .ThenBy(f => f.Assembly, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Kind, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal),
        ];
        return new GateResult(options.Milestone, enforced, current, options.Baseline, overall, ordered);
    }

    /// <summary>Reads the justification line of a pull-request description.</summary>
    /// <param name="description">The description. HTML comments (the template's hints) are ignored.</param>
    /// <returns>The text after <c>Coverage-Justification:</c> on the first such line that has a reason; <see langword="null"/> when there is none or the text is a placeholder (<c>&lt;reason&gt;</c>, <c>n/a</c>, <c>none</c>, <c>-</c>).</returns>
    public static string? ReadJustification(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        string text = HtmlComment().Replace(description, string.Empty);
        foreach (Match match in JustificationLine().Matches(text))
        {
            string reason = match.Groups["reason"].Value.Trim();
            if (reason.Length > 0
                && !(reason.StartsWith('<') && reason.EndsWith('>'))
                && !reason.Equals("n/a", StringComparison.OrdinalIgnoreCase)
                && !reason.Equals("none", StringComparison.OrdinalIgnoreCase)
                && reason != "-")
            {
                return reason;
            }
        }

        return null;
    }

    /// <summary>Finds the assemblies a pull request touches from the list of its changed files.</summary>
    /// <param name="changedFiles">The lines of <c>git diff --name-only</c> or <c>--name-status</c> (status and paths separated by tabs).</param>
    /// <returns>
    /// The assembly names: <c>src/&lt;Assembly&gt;/...</c> touches <c>&lt;Assembly&gt;</c>, and <c>tests/&lt;Assembly&gt;.Tests/...</c> touches
    /// <c>&lt;Assembly&gt;</c> too, because removing tests lowers the coverage of the code they test.
    /// </returns>
    public static IReadOnlySet<string> ReadTouchedAssemblies(IEnumerable<string> changedFiles)
    {
        ArgumentNullException.ThrowIfNull(changedFiles);
        HashSet<string> assemblies = new(StringComparer.OrdinalIgnoreCase);
        foreach (string line in changedFiles)
        {
            string[] fields = line.TrimEnd('\r', '\n').Split('\t');
            IEnumerable<string> paths = fields.Length > 1 ? fields.Skip(1) : fields;
            foreach (string path in paths)
            {
                string[] segments = path.Trim().Trim('"').Replace('\\', '/').Split('/');
                if (segments.Length < 3)
                {
                    continue;
                }

                if (segments[0] == "src")
                {
                    assemblies.Add(segments[1]);
                }
                else if (segments[0] == "tests" && segments[1].EndsWith(".Tests", StringComparison.Ordinal))
                {
                    assemblies.Add(segments[1][..^".Tests".Length]);
                }
            }
        }

        return assemblies;
    }

    /// <summary>Renders the Markdown job summary.</summary>
    /// <param name="result">The result of the gate.</param>
    /// <param name="targets">The targets the gate used.</param>
    /// <returns>The Markdown text.</returns>
    public static string RenderMarkdown(GateResult result, CoverageTargets targets)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(targets);
        StringBuilder md = new();
        md.Append("## Coverage gate\n\n");
        md.Append(result.Passed ? "**Passed.** " : "**Failed.** ");
        md.Append(Number(result.Count(FindingSeverity.Error))).Append(" errors, ").Append(Number(result.Count(FindingSeverity.Warning))).Append(" warnings. ");
        md.Append("Milestone M").Append(Number(result.Milestone)).Append(": coverage targets are ");
        md.Append(result.Enforced ? "enforced" : "reported only until M" + Number(targets.EnforcedFrom)).Append(".\n\n");

        if (result.Findings.Count > 0)
        {
            md.Append("### Findings\n\n");
            foreach (GateFinding finding in result.Findings)
            {
                md.Append("- **").Append(finding.Severity).Append("** ").Append(finding.Message).Append('\n');
            }

            md.Append('\n');
        }

        md.Append("### Per assembly\n\n");
        md.Append("| Assembly | Lines | Branches | Line target | Branch target | Base lines | Change |\n|---|---:|---:|---:|---:|---:|---:|\n");
        foreach (AssemblyCoverage assembly in result.Assemblies)
        {
            (double? lineTarget, double? branchTarget) = TargetsOf(assembly, targets);
            AssemblyCoverage? baseline = result.Baseline?.FirstOrDefault(b => string.Equals(b.Name, assembly.Name, StringComparison.OrdinalIgnoreCase));
            double? change = assembly.LinePercent is { } now && baseline?.LinePercent is { } before ? now - before : null;
            md.Append("| ").Append(assembly.Name)
                .Append(" | ").Append(Cell(assembly.LinePercent))
                .Append(" | ").Append(Cell(assembly.BranchPercent))
                .Append(" | ").Append(Cell(lineTarget))
                .Append(" | ").Append(Cell(branchTarget))
                .Append(" | ").Append(Cell(baseline?.LinePercent))
                .Append(" | ").Append(change is null ? "-" : Signed(change.Value))
                .Append(" |\n");
        }

        if (result.Overall is { } overall)
        {
            md.Append("| **(overall)** | ").Append(Cell(overall.LinePercent)).Append(" | ").Append(Cell(overall.BranchPercent))
                .Append(" | ").Append(Cell(targets.Overall?.Lines)).Append(" | - | - | - |\n");
        }

        return md.ToString();
    }

    /// <summary>Renders the result as indented JSON with <c>\n</c> line ends. It holds no time and no machine data.</summary>
    /// <param name="result">The result of the gate.</param>
    /// <param name="targets">The targets the gate used.</param>
    /// <returns>The JSON text with a final line end.</returns>
    public static string RenderJson(GateResult result, CoverageTargets targets)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(targets);
        using MemoryStream stream = new();
        JsonWriterOptions options = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (Utf8JsonWriter json = new(stream, options))
        {
            json.WriteStartObject();
            json.WriteString("schema", Schema);
            json.WriteBoolean("passed", result.Passed);
            json.WriteNumber("milestone", result.Milestone);
            json.WriteBoolean("enforced", result.Enforced);
            json.WriteNumber("enforcedFrom", targets.EnforcedFrom);
            json.WriteNumber("errors", result.Count(FindingSeverity.Error));
            json.WriteNumber("warnings", result.Count(FindingSeverity.Warning));

            json.WriteStartArray("assemblies");
            foreach (AssemblyCoverage assembly in result.Assemblies)
            {
                (double? lineTarget, double? branchTarget) = TargetsOf(assembly, targets);
                AssemblyCoverage? baseline = result.Baseline?.FirstOrDefault(b => string.Equals(b.Name, assembly.Name, StringComparison.OrdinalIgnoreCase));
                WriteAssembly(json, assembly, lineTarget, branchTarget, baseline);
            }

            json.WriteEndArray();

            if (result.Overall is { } overall)
            {
                json.WritePropertyName("overall");
                WriteAssembly(json, overall, targets.Overall?.Lines, null, null);
            }

            json.WriteStartArray("findings");
            foreach (GateFinding finding in result.Findings)
            {
                json.WriteStartObject();
                json.WriteString("severity", finding.Severity.ToString().ToLowerInvariant());
                json.WriteString("kind", finding.Kind);
                json.WriteString("assembly", finding.Assembly);
                json.WriteString("message", finding.Message);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteAssembly(Utf8JsonWriter json, AssemblyCoverage assembly, double? lineTarget, double? branchTarget, AssemblyCoverage? baseline)
    {
        json.WriteStartObject();
        json.WriteString("name", assembly.Name);
        json.WriteNumber("linesCovered", assembly.LinesCovered);
        json.WriteNumber("linesValid", assembly.LinesValid);
        WriteRate(json, "linePercent", assembly.LinePercent);
        json.WriteNumber("branchesCovered", assembly.BranchesCovered);
        json.WriteNumber("branchesValid", assembly.BranchesValid);
        WriteRate(json, "branchPercent", assembly.BranchPercent);
        if (lineTarget is not null)
        {
            WriteRate(json, "lineTarget", lineTarget);
        }

        if (branchTarget is not null)
        {
            WriteRate(json, "branchTarget", branchTarget);
        }

        if (baseline?.LinePercent is { } baseLines)
        {
            WriteRate(json, "baseLinePercent", baseLines);
        }

        json.WriteEndObject();
    }

    private static void WriteRate(Utf8JsonWriter json, string name, double? value)
    {
        if (value is { } rate)
        {
            json.WriteNumber(name, Math.Round(rate, 4));
        }
        else
        {
            json.WriteNull(name);
        }
    }

    private static void CheckTarget(
        List<GateFinding> findings,
        FindingSeverity severity,
        string enforcedNote,
        CoverageRule rule,
        AssemblyCoverage assembly,
        string what,
        double? target,
        double? actual)
    {
        if (target is { } required && actual is { } measured && measured + Epsilon < required)
        {
            findings.Add(new GateFinding(
                severity,
                "below-target",
                assembly.Name,
                $"{assembly.Name}: {what} coverage {Percent(measured)} is below the target {Percent(required)} of '{rule.Name}'{enforcedNote}."));
        }
    }

    private static void CompareWithBaseline(List<GateFinding> findings, IReadOnlyList<AssemblyCoverage> current, GateOptions options, double maxDropPoints)
    {
        foreach (AssemblyCoverage baseline in options.Baseline!)
        {
            if (options.TouchedAssemblies is not null && !options.TouchedAssemblies.Contains(baseline.Name))
            {
                continue;
            }

            AssemblyCoverage? now = current.FirstOrDefault(a => string.Equals(a.Name, baseline.Name, StringComparison.OrdinalIgnoreCase));
            if (now is null)
            {
                findings.Add(new GateFinding(
                    FindingSeverity.Warning,
                    "missing-from-run",
                    baseline.Name,
                    $"{baseline.Name}: covered on the base branch but missing from this run, so its coverage cannot be compared."));
                continue;
            }

            if (now.LinePercent is not { } after || baseline.LinePercent is not { } before)
            {
                continue;
            }

            double drop = before - after;
            if (drop <= maxDropPoints + Epsilon)
            {
                continue;
            }

            string detail = $"{baseline.Name}: line coverage fell from {Percent(before)} to {Percent(after)} ({Points(drop)} points; at most {Points(maxDropPoints)} are allowed).";
            if (options.Justification is { } reason)
            {
                findings.Add(new GateFinding(FindingSeverity.Info, "dropped-justified", baseline.Name, detail + " Justified in the description: " + reason));
            }
            else
            {
                findings.Add(new GateFinding(
                    FindingSeverity.Error,
                    "dropped",
                    baseline.Name,
                    detail + $" Add tests, or state why in the pull-request description with a line '{JustificationLabel}: <reason>' (FR-TST-442)."));
            }
        }
    }

    private static (double? Lines, double? Branches) TargetsOf(AssemblyCoverage assembly, CoverageTargets targets)
    {
        double? lines = null;
        double? branches = null;
        foreach (CoverageRule rule in targets.Rules.Where(r => r.Assemblies.Any(p => Glob.IsMatch(p, assembly.Name))))
        {
            lines = lines is null ? rule.Lines : rule.Lines is null ? lines : Math.Max(lines.Value, rule.Lines.Value);
            branches = branches is null ? rule.Branches : rule.Branches is null ? branches : Math.Max(branches.Value, rule.Branches.Value);
        }

        return (lines, branches);
    }

    private static string Cell(double? percent)
    {
        return percent is { } value ? Percent(value) : "-";
    }

    private static string Percent(double value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture) + "%";
    }

    private static string Points(double value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string Signed(double points)
    {
        return (points >= 0 ? "+" : "-") + Math.Abs(points).ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlComment();

    [GeneratedRegex(@"^[ \t]*(?:[-*][ \t]+)?Coverage-Justification[ \t]*:[ \t]*(?<reason>[^\r\n]*)$", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JustificationLine();
}
