using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary>
/// <c>powersharp-corpus retire &lt;id&gt; --reason &lt;text&gt;</c> (FR-TST-041, FR-TST-050): sets the status of an entry to
/// <c>retired</c> and records the reason in <c>notes</c>. The entry stays in the manifest, so its id and hash stay
/// taken: <c>add</c> never reuses either.
/// </summary>
/// <remarks>
/// Finding codes: RET001 the id is not in the corpus; RET002 the entry is already retired. A subset that still lists
/// the id is reported as warning RET010 (subset membership is changed in a pull request, spec 36 section 6.6).
/// </remarks>
internal static class RetireCommand
{
    /// <summary>Retires an entry.</summary>
    /// <param name="id">The entry id.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(string id, string? reason, CorpusLayout layout, TextWriter output, TextWriter error)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Cli.Fail(error, "retire needs --reason <text>: a retired entry records why (FR-TST-050)");
        }

        var model = CorpusModel.TryLoad(layout, out IReadOnlyList<Finding> findings);
        if (model is null)
        {
            return Reject(output, findings, "the manifests are not valid; run 'validate' and fix them first");
        }

        if (model.FindById(id) is not var (manifest, entry))
        {
            return Reject(output, [new Finding("RET001", CorpusLayout.ManifestRelativeDirectory, 0, FormattableString.Invariant($"the id '{id}' is not in the corpus"))], "nothing was changed");
        }

        string file = layout.Relative(manifest.Path);
        if (CorpusModel.IsRetired(entry))
        {
            return Reject(output, [new Finding("RET002", file, 0, FormattableString.Invariant($"'{id}' is already retired"))], "nothing was changed");
        }

        string text = reason.Trim();
        string? existing = CorpusModel.StringOf(entry, "notes");
        entry["notes"] = string.IsNullOrWhiteSpace(existing) ? text : existing.TrimEnd() + " Retired: " + text;
        entry["status"] = "retired";
        findings = model.Save(manifest);
        if (findings.Count > 0)
        {
            return Reject(output, findings, "the change would make the manifests invalid");
        }

        foreach ((string name, string subsetFile, IReadOnlyList<string> ids) in CorpusSubsets.Read(layout))
        {
            if (ids.Contains(id, StringComparer.Ordinal))
            {
                output.WriteLine(FormattableString.Invariant($"{subsetFile}: warning RET010: the subset '{name}' still lists the retired id '{id}'; remove it in the same pull request"));
            }
        }

        output.WriteLine(FormattableString.Invariant($"corpus retire: {id} retired in {file}; the id and the hash stay taken."));
        return Cli.Success;
    }

    private static int Reject(TextWriter output, IReadOnlyList<Finding> findings, string reason)
    {
        foreach (Finding finding in findings)
        {
            output.WriteLine(finding.ToString());
        }

        output.WriteLine(FormattableString.Invariant($"corpus retire: {reason} ({findings.Count} errors)."));
        return Cli.ValidationFailed;
    }
}
