// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>A parser type and the assembly that defines it.</summary>
/// <param name="Assembly">The assembly name.</param>
/// <param name="Name">The simple type name, for example <c>BlockParser</c>.</param>
internal sealed record ParserType(string Assembly, string Name);

/// <summary>The outcome of <see cref="FuzzCoverage.Evaluate"/>: violations, or the reason why the rule cannot be decided yet.</summary>
/// <param name="Violations">The violations; empty when the rule holds or cannot be decided.</param>
/// <param name="InconclusiveReason">Why the rule cannot be decided (the fuzz registry does not exist while parsers do), or <see langword="null"/>.</param>
internal sealed record FuzzGateResult(IReadOnlyList<string> Violations, string? InconclusiveReason);

/// <summary>
/// NFR-NFR-170: every parser and importer has a fuzz harness. The fuzzer of spec 36 section 4.10 keeps its targets in
/// <c>fuzz/</c>: a target is a class that implements <c>IFuzzTarget</c> (FR-TST-211) and is registered in <see cref="RegistryPath"/> (T36.06.02).
/// A parser counts as covered when a fuzz target source refers to the parser type, because a target has to construct or call it to feed it input.
/// </summary>
internal static class FuzzCoverage
{
    /// <summary>The fuzz target registry that T36.06.02 creates; the check cannot run before it exists.</summary>
    public const string RegistryPath = "fuzz/PowerSharp.Fuzz/TargetRegistry.cs";

    /// <summary>The folder that holds the fuzz harness and its targets.</summary>
    public const string FuzzFolder = "fuzz";

    /// <summary>
    /// Decides the rule for a repository: with parsers and without the registry file the answer is inconclusive (the registry is created by T36.06.02);
    /// otherwise the fuzz sources under <c>fuzz/</c> are read and <see cref="Check"/> decides.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="parsers">The parser types of the compiled libraries.</param>
    /// <param name="pending">Parsers whose fuzz target is still to come (see <see cref="Check"/>).</param>
    /// <returns>The violations or the reason why the rule cannot be decided yet.</returns>
    public static FuzzGateResult Evaluate(string root, IReadOnlyCollection<ParserType> parsers, IReadOnlyDictionary<string, string> pending)
    {
        ArgumentNullException.ThrowIfNull(parsers);
        ArgumentNullException.ThrowIfNull(pending);
        string registry = Path.Combine(root, RegistryPath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(registry))
        {
            if (parsers.Count == 0 && pending.Count == 0)
            {
                // Nothing to cover and nothing pending: the rule holds without a registry.
                return new FuzzGateResult([], null);
            }

            return new FuzzGateResult(
                [],
                $"The fuzz target registry {RegistryPath} does not exist yet (T36.06.02), so no parser can be registered. "
                + $"NFR-NFR-170 requires a registered fuzz target for each of the {parsers.Count} parser type(s) found: {string.Join(", ", parsers.Select(static parser => parser.Name))}. "
                + "This check starts to fail for a parser without a target as soon as the registry exists.");
        }

        var fuzzSources = SourceScans.EnumerateCSharpFiles(root, FuzzFolder)
            .ToDictionary(static path => path, path => File.ReadAllText(Path.Combine(root, path)), StringComparer.Ordinal);
        return new FuzzGateResult(Check(parsers, fuzzSources, pending), null);
    }

    /// <summary>Checks that every parser is used by a fuzz target, and that the list of parsers with a pending target is current.</summary>
    /// <param name="parsers">The parser types of the compiled libraries.</param>
    /// <param name="fuzzSources">The text of every C# file under <c>fuzz/</c>, by repository-relative path.</param>
    /// <param name="pending">Parsers whose fuzz target is still to come: simple type name to the backlog task that adds the target.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> Check(
        IEnumerable<ParserType> parsers,
        IReadOnlyDictionary<string, string> fuzzSources,
        IReadOnlyDictionary<string, string> pending)
    {
        ArgumentNullException.ThrowIfNull(parsers);
        ArgumentNullException.ThrowIfNull(fuzzSources);
        ArgumentNullException.ThrowIfNull(pending);

        // Only files that declare an IFuzzTarget count: a helper that merely mentions a parser is not a target.
        string[] targetTexts = [.. fuzzSources.Values.Where(static text => SourceScans.FindFuzzTargetTypes(text).Count > 0)];
        List<string> violations = [];
        HashSet<string> parserNames = [];

        foreach (ParserType parser in parsers)
        {
            parserNames.Add(parser.Name);
            bool covered = targetTexts.Any(text => SourceScans.UsesIdentifier(text, parser.Name));
            if (covered && pending.ContainsKey(parser.Name))
            {
                violations.Add($"{parser.Name} has a fuzz target now; remove it from the list of parsers with a pending target.");
            }
            else if (!covered && !pending.ContainsKey(parser.Name))
            {
                violations.Add($"{parser.Assembly}.{parser.Name} has no registered fuzz target: no class under {FuzzFolder}/ that implements IFuzzTarget refers to it (NFR-NFR-170, FR-TST-211). Add a target and register it in {RegistryPath}, or list the parser as pending with the backlog task that adds its target.");
            }
        }

        foreach (string name in pending.Keys.Where(name => !parserNames.Contains(name)))
        {
            violations.Add($"The pending fuzz target list names {name}, but no such parser exists; remove it.");
        }

        return violations;
    }
}
