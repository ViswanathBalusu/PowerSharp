// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Suites;

namespace PowerSharp.CorpusTool;

/// <summary>
/// Finds out whether a presentation is valid against the ECMA-376 schemas, for <c>expectations.schemaValid</c> of its manifest entry (FR-TST-194, T36.05.04): an input file with
/// schema errors is no failure of PowerSharp, but the harnesses must know about them.
/// </summary>
internal static class SchemaExpectation
{
    private const int ShownFindings = 10;

    /// <summary>Validates a file.</summary>
    /// <param name="root">The repository root, whose standards cache holds the schemas.</param>
    /// <param name="path">The file.</param>
    /// <param name="format">The format that the scanner found.</param>
    /// <returns>Whether the file is valid, or <see langword="null"/> when it was not checked; and lines that tell the maintainer about it.</returns>
    public static (bool? Valid, IReadOnlyList<string> Lines) Check(string root, string path, string format)
    {
        if (format is not ("pptx" or "potx" or "ppsx" or "pptm" or "potm" or "ppsm" or "ppam"))
        {
            return (null, []);
        }

        SchemaSets sets;
        try
        {
            sets = SchemaSets.FromCache(new SchemaCache(ExternalSuites.Open(root)));
        }
        catch (SuiteNotCachedException exception)
        {
            return (null, ["corpus add: the schemas were not checked, schemaValid is assumed: " + exception.Message]);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return (null, ["corpus add: the schemas were not checked, schemaValid is assumed: the repository has no tests/external-suites.json."]);
        }

        using FileStream stream = File.OpenRead(path);
        SchemaValidationResult result = new Testing.Conformance.SchemaValidator(sets).Validate(stream);

        // The expectation is about ECMA-376: the extension schemas are optional (FR-TST-193), and PowerPoint itself deviates from them.
        SchemaFinding[] findings = [.. result.Findings.Where(static finding => finding.RuleId != Testing.Conformance.SchemaValidator.ExtensionRule)];
        if (findings.Length == 0)
        {
            return (true, []);
        }

        List<string> lines = [FormattableString.Invariant($"corpus add: the file has {findings.Length} schema errors, so schemaValid is false (FR-TST-194):")];
        lines.AddRange(findings.Take(ShownFindings).Select(static finding => "  " + finding));
        return (false, lines);
    }
}
