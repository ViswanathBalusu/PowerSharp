using System.Globalization;
using System.Text.Json;

namespace PowerSharp.Coverage;

/// <summary>A target for assemblies that match a name pattern (FR-TST-441).</summary>
/// <param name="Name">Label of the rule in reports, for example <c>Core libraries</c>.</param>
/// <param name="Assemblies">Assembly names; a name with <c>*</c> matches the assemblies present in the report and may match none.</param>
/// <param name="Lines">Minimum percentage of covered lines of each matching assembly, or <see langword="null"/>.</param>
/// <param name="Branches">Minimum percentage of covered branches of each matching assembly, or <see langword="null"/>.</param>
internal sealed record CoverageRule(string Name, IReadOnlyList<string> Assemblies, double? Lines, double? Branches);

/// <summary>The target of all product assemblies together.</summary>
/// <param name="Include">Name patterns of the assemblies that count; tools and anything else in the report do not.</param>
/// <param name="Lines">Minimum percentage of covered lines.</param>
internal sealed record OverallRule(IReadOnlyList<string> Include, double Lines);

/// <summary>A file of coverage targets that cannot be used.</summary>
internal sealed class CoverageTargetsException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="CoverageTargetsException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    public CoverageTargetsException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CoverageTargetsException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="inner">The cause.</param>
    public CoverageTargetsException(string message, Exception inner)
        : base(message, inner)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CoverageTargetsException"/> class.</summary>
    public CoverageTargetsException()
    {
    }
}

/// <summary>
/// The contents of <c>eng/coverage-targets.json</c> (T36.11.02): the targets of FR-TST-441, the milestone from which they are
/// enforced, the milestone the project is in, and the drop that FR-TST-442 allows.
/// </summary>
/// <param name="EnforcedFrom">The milestone number from which a missed target fails the gate (7 for M7); before it the gate only reports.</param>
/// <param name="CurrentMilestone">The milestone number the project is in; <c>--milestone</c> overrides it.</param>
/// <param name="MaxDropPoints">The largest line coverage drop in percentage points that needs no justification.</param>
/// <param name="Overall">The target of all product assemblies together, or <see langword="null"/>.</param>
/// <param name="Rules">The per-assembly targets.</param>
internal sealed record CoverageTargets(int EnforcedFrom, int CurrentMilestone, double MaxDropPoints, OverallRule? Overall, IReadOnlyList<CoverageRule> Rules)
{
    /// <summary>The value of the <c>version</c> property this code reads.</summary>
    public const int SupportedVersion = 1;

    /// <summary>Tells whether missed targets fail the gate in a milestone.</summary>
    /// <param name="milestone">The milestone number.</param>
    /// <returns><see langword="true"/> from <see cref="EnforcedFrom"/> on.</returns>
    public bool IsEnforced(int milestone)
    {
        return milestone >= EnforcedFrom;
    }

    /// <summary>Reads the targets from a file.</summary>
    /// <param name="path">The JSON file.</param>
    /// <returns>The targets.</returns>
    /// <exception cref="CoverageTargetsException">The file is missing or malformed.</exception>
    public static CoverageTargets Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new CoverageTargetsException($"the targets file '{path}' does not exist");
        }

        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (CoverageTargetsException ex)
        {
            throw new CoverageTargetsException($"{path}: {ex.Message}", ex);
        }
    }

    /// <summary>Reads the targets from JSON text.</summary>
    /// <param name="json">The text of <c>eng/coverage-targets.json</c>.</param>
    /// <returns>The targets.</returns>
    /// <exception cref="CoverageTargetsException">The text is malformed or a value is out of range.</exception>
    public static CoverageTargets Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new CoverageTargetsException("not valid JSON: " + ex.Message, ex);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new CoverageTargetsException("the top level must be an object");
            }

            int version = root.TryGetProperty("version", out JsonElement versionElement) && versionElement.TryGetInt32(out int v) ? v : 0;
            if (version != SupportedVersion)
            {
                throw new CoverageTargetsException($"'version' must be {SupportedVersion.ToString(CultureInfo.InvariantCulture)}");
            }

            int enforcedFrom = ReadMilestone(root, "enforcedFrom");
            int current = ReadMilestone(root, "currentMilestone");
            double maxDrop = root.TryGetProperty("maxDropPoints", out JsonElement dropElement) ? ReadPercent(dropElement, "maxDropPoints", 100) : 0.5;

            OverallRule? overall = null;
            if (root.TryGetProperty("overall", out JsonElement overallElement))
            {
                overall = new OverallRule(
                    ReadNames(overallElement, "include", "overall"),
                    ReadRequiredPercent(overallElement, "lines", "overall"));
            }

            List<CoverageRule> rules = [];
            if (root.TryGetProperty("targets", out JsonElement targets))
            {
                if (targets.ValueKind != JsonValueKind.Array)
                {
                    throw new CoverageTargetsException("'targets' must be an array");
                }

                int index = 0;
                foreach (JsonElement target in targets.EnumerateArray())
                {
                    string label = $"targets[{index.ToString(CultureInfo.InvariantCulture)}]";
                    string name = target.TryGetProperty("name", out JsonElement nameElement) && nameElement.ValueKind == JsonValueKind.String
                        ? nameElement.GetString()!
                        : throw new CoverageTargetsException($"{label} needs a 'name'");
                    double? lines = target.TryGetProperty("lines", out JsonElement linesElement) ? ReadPercent(linesElement, label + ".lines", 100) : null;
                    double? branches = target.TryGetProperty("branches", out JsonElement branchesElement) ? ReadPercent(branchesElement, label + ".branches", 100) : null;
                    if (lines is null && branches is null)
                    {
                        throw new CoverageTargetsException($"{label} ('{name}') needs 'lines', 'branches' or both");
                    }

                    rules.Add(new CoverageRule(name, ReadNames(target, "assemblies", label), lines, branches));
                    index++;
                }
            }

            if (rules.Count == 0 && overall is null)
            {
                throw new CoverageTargetsException("the file defines no target ('targets' or 'overall')");
            }

            return new CoverageTargets(enforcedFrom, current, maxDrop, overall, rules);
        }
    }

    private static int ReadMilestone(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out JsonElement element) || element.ValueKind != JsonValueKind.String || Milestones.Start(element.GetString()) is not { } number)
        {
            throw new CoverageTargetsException($"'{property}' must be a milestone such as \"M7\"");
        }

        return number;
    }

    private static double ReadRequiredPercent(JsonElement owner, string property, string label)
    {
        return owner.TryGetProperty(property, out JsonElement element)
            ? ReadPercent(element, label + "." + property, 100)
            : throw new CoverageTargetsException($"{label} needs '{property}'");
    }

    private static double ReadPercent(JsonElement element, string label, double max)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out double value) || value < 0 || value > max)
        {
            throw new CoverageTargetsException($"{label} must be a number between 0 and {max.ToString(CultureInfo.InvariantCulture)}");
        }

        return value;
    }

    private static List<string> ReadNames(JsonElement owner, string property, string label)
    {
        if (!owner.TryGetProperty(property, out JsonElement element) || element.ValueKind != JsonValueKind.Array)
        {
            throw new CoverageTargetsException($"{label} needs '{property}' as an array of assembly names");
        }

        List<string> names = [];
        foreach (JsonElement item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
            {
                throw new CoverageTargetsException($"{label}.{property} must contain non-empty strings");
            }

            names.Add(item.GetString()!);
        }

        if (names.Count == 0)
        {
            throw new CoverageTargetsException($"{label}.{property} must not be empty");
        }

        return names;
    }
}
