// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agent.TestKit;

/// <summary>Writes an <see cref="ApplyResult"/> as text, for failure messages and for the comparison of a dry run with the real run.</summary>
internal static class ApplyResultText
{
    /// <summary>Writes the whole result in a form that two equal results share, one line per operation and per error.</summary>
    /// <param name="result">The result.</param>
    /// <param name="includeVersionAfter">Whether the version after the batch is part of the text; a dry run and the real run differ in it by design.</param>
    /// <returns>The text.</returns>
    internal static string Fingerprint(ApplyResult result, bool includeVersionAfter)
    {
        var builder = new StringBuilder();
        builder.Append("status=").Append(result.Status).Append(" versionBefore=").Append(Number(result.VersionBefore));
        if (includeVersionAfter)
        {
            builder.Append(" versionAfter=").Append(Number(result.VersionAfter));
        }

        builder.Append(" moreErrors=").Append(result.HasMoreErrors).Append('\n');
        foreach (OperationResult operation in result.Operations)
        {
            builder.Append("op ").Append(Number(operation.Index)).Append(' ').Append(operation.Op).Append(" id=").Append(operation.Id ?? "(none)")
                .Append(' ').Append(operation.Status)
                .Append(" created=").Append(Refs(operation.Created))
                .Append(" changed=").Append(Refs(operation.Changed))
                .Append(" deleted=").Append(Refs(operation.Deleted)).Append(" moreDiagnostics=").Append(operation.HasMoreDiagnostics).Append('\n');
            foreach (OperationDiagnostic diagnostic in operation.Diagnostics)
            {
                builder.Append("  diagnostic ").Append(diagnostic).Append(" severity=").Append(diagnostic.Severity)
                    .Append(" ref=").Append(diagnostic.Ref ?? "(none)")
                    .Append(" expected=[").Append(string.Join(", ", diagnostic.Expected)).Append(']')
                    .Append(" found=").Append(diagnostic.Found ?? "(none)")
                    .Append(" hint=").Append(diagnostic.Hint ?? "(none)").Append('\n');
            }
        }

        foreach (OpError error in result.Errors)
        {
            builder.Append("error ").Append(error.Code)
                .Append(" op=").Append(error.OperationIndex is { } index ? Number(index) : "(none)")
                .Append(" id=").Append(error.OperationId ?? "(none)")
                .Append(" at=").Append(error.JsonPointer)
                .Append(" target=").Append(error.Target ?? "(none)")
                .Append(" expected=[").Append(string.Join(", ", error.Expected)).Append(']')
                .Append(" found=").Append(error.Found ?? "(none)")
                .Append(" hint=").Append(error.Hint ?? "(none)")
                .Append(" correlation=").Append(error.CorrelationId is null ? "(none)" : "(set)")
                .Append(" message=").Append(Mask(error)).Append('\n');
        }

        if (result.Lint is { } lint)
        {
            // Without the version of the report, which is the version after the batch.
            foreach (LintFinding finding in lint.Findings)
            {
                builder.Append("lint ").Append(finding.RuleId).Append(' ').Append(finding.Ref).Append(": ").Append(finding.Message).Append('\n');
            }

            foreach (LintNote note in lint.Notes)
            {
                builder.Append("lint note ").Append(note).Append('\n');
            }
        }

        return builder.ToString();
    }

    /// <summary>Writes a short summary for a failure message: the status, the version and each operation and error.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The text.</returns>
    internal static string Summary(ApplyResult result)
    {
        var builder = new StringBuilder();
        builder.Append("Result: ").Append(result.Status).Append(result.IsDryRun ? " (dry run)" : string.Empty)
            .Append(", version ").Append(Number(result.VersionBefore)).Append(" -> ").Append(Number(result.VersionAfter)).Append('.');
        foreach (OperationResult operation in result.Operations)
        {
            builder.Append(Environment.NewLine).Append("  ").Append(operation)
                .Append(" created=").Append(Refs(operation.Created)).Append(" changed=").Append(Refs(operation.Changed)).Append(" deleted=").Append(Refs(operation.Deleted));
            foreach (OperationDiagnostic diagnostic in operation.Diagnostics)
            {
                builder.Append(Environment.NewLine).Append("    ").Append(diagnostic);
            }
        }

        foreach (OpError error in result.Errors)
        {
            builder.Append(Environment.NewLine).Append("  ").Append(error)
                .Append(" [target=").Append(error.Target ?? "(none)").Append(", expected=[").Append(string.Join(", ", error.Expected))
                .Append("], found=").Append(error.Found ?? "(none)").Append(']');
        }

        return builder.ToString();
    }

    /// <summary>Writes a list of refs, comma separated.</summary>
    /// <param name="refs">The refs.</param>
    /// <returns>The text; empty for no refs.</returns>
    internal static string Refs(IReadOnlyList<ElementRef> refs)
    {
        return string.Join(",", refs.Select(static reference => reference.ToString()));
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    // The correlation ID of an internal error depends on the version at which it happened, so a dry run on the deck that the real run then
    // changes does not repeat it; the message is compared with the ID masked, and the ID itself is compared only for presence.
    private static string Mask(OpError error)
    {
        return error.CorrelationId is { Length: > 0 } id ? error.Message.Replace(id, "<correlation id>", StringComparison.Ordinal) : error.Message;
    }
}
