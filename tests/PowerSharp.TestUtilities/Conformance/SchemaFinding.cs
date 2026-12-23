// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Testing.Conformance;

/// <summary>One error of the schema harness (FR-TST-192).</summary>
/// <param name="RuleId">The rule of <see cref="Reporting.HarnessRules.Schema"/>.</param>
/// <param name="Part">The part name, with a leading slash.</param>
/// <param name="Line">The line in the part as it is stored, or 0 when it is not known.</param>
/// <param name="Column">The column, or 0 when it is not known.</param>
/// <param name="Path">The element path, for example <c>/p:sld[1]/p:cSld[1]</c>, with the prefixes of the part.</param>
/// <param name="Message">The message of the schema validator.</param>
public sealed record SchemaFinding(string RuleId, string Part, int Line, int Column, string Path, string Message)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Part}({Line},{Column}): {RuleId} {Path}: {Message}");
    }
}

/// <summary>The result of the validation of a package.</summary>
/// <param name="Conformance">The conformance class whose schemas were used.</param>
/// <param name="Findings">The errors, in the order of the parts and of their content.</param>
/// <param name="ValidatedParts">The names of the parts that were validated, in the order of the package.</param>
/// <param name="Notes">What was not validated and why: XML parts without a schema root, and the skipped extension pass.</param>
public sealed record SchemaValidationResult(ConformanceClass Conformance, IReadOnlyList<SchemaFinding> Findings, IReadOnlyList<string> ValidatedParts, IReadOnlyList<string> Notes)
{
    /// <summary>Gets a value indicating whether there is no error.</summary>
    public bool IsValid => Findings.Count == 0;
}
