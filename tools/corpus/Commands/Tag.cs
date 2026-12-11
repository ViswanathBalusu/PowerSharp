using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary>
/// <c>powersharp-corpus tag &lt;id&gt; +tag -tag ...</c> (FR-TST-041, FR-TST-044): adds and removes manual tags of an
/// entry. The scanner tags of the entry are never changed here; manual tags are kept apart in <c>manualTags</c>, in
/// ordinal order.
/// </summary>
/// <remarks>
/// Finding codes: TAG001 the id is not in the corpus; TAG002 the entry is retired; TAG003 a tag to remove is not a
/// manual tag of the entry.
/// </remarks>
internal static class TagCommand
{
    /// <summary>Changes the manual tags of an entry.</summary>
    /// <param name="id">The entry id.</param>
    /// <param name="changes">The changes: <c>+tag</c> adds, <c>-tag</c> removes.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(string id, IReadOnlyList<string> changes, CorpusLayout layout, TextWriter output, TextWriter error)
    {
        SortedSet<string> add = new(StringComparer.Ordinal);
        SortedSet<string> remove = new(StringComparer.Ordinal);
        foreach (string change in changes)
        {
            if (change.Length < 2 || change[0] is not ('+' or '-') || !ManifestSyntax.IsTag(change[1..]))
            {
                return Cli.Fail(error, FormattableString.Invariant($"'{change}' is not a tag change: use +tag to add or -tag to remove; a tag has no spaces or parentheses"));
            }

            (change[0] == '+' ? add : remove).Add(change[1..]);
        }

        string? both = add.FirstOrDefault(remove.Contains);
        if (both is not null)
        {
            return Cli.Fail(error, FormattableString.Invariant($"the tag '{both}' is both added and removed"));
        }

        var model = CorpusModel.TryLoad(layout, out IReadOnlyList<Finding> findings);
        if (model is null)
        {
            return Reject(output, findings, "the manifests are not valid; run 'validate' and fix them first");
        }

        if (model.FindById(id) is not var (manifest, entry))
        {
            return Reject(output, [new Finding("TAG001", CorpusLayout.ManifestRelativeDirectory, 0, FormattableString.Invariant($"the id '{id}' is not in the corpus"))], "nothing was changed");
        }

        string file = layout.Relative(manifest.Path);
        if (CorpusModel.IsRetired(entry))
        {
            return Reject(output, [new Finding("TAG002", file, 0, FormattableString.Invariant($"'{id}' is retired; a retired entry is not changed"))], "nothing was changed");
        }

        SortedSet<string> tags = new(CorpusModel.StringsOf(entry, "manualTags"), StringComparer.Ordinal);
        List<Finding> missing = [.. remove.Where(t => !tags.Contains(t)).Select(t => new Finding("TAG003", file, 0, FormattableString.Invariant($"'{t}' is not a manual tag of '{id}'; scanner tags cannot be removed")))];
        if (missing.Count > 0)
        {
            return Reject(output, missing, "nothing was changed");
        }

        int added = add.Count(tags.Add);
        tags.ExceptWith(remove);
        if (added == 0 && remove.Count == 0)
        {
            output.WriteLine(FormattableString.Invariant($"corpus tag: {id}: no change, manual tags: {Describe(tags)}."));
            return Cli.Success;
        }

        entry["manualTags"] = new JsonArray([.. tags.Select(static t => (JsonNode?)JsonValue.Create(t))]);
        findings = model.Save(manifest);
        if (findings.Count > 0)
        {
            return Reject(output, findings, "the change would make the manifests invalid");
        }

        output.WriteLine(FormattableString.Invariant($"corpus tag: {id}: {added} added, {remove.Count} removed, manual tags: {Describe(tags)}."));
        return Cli.Success;
    }

    private static string Describe(SortedSet<string> tags)
    {
        return tags.Count == 0 ? "(none)" : string.Join(' ', tags);
    }

    private static int Reject(TextWriter output, IReadOnlyList<Finding> findings, string reason)
    {
        foreach (Finding finding in findings)
        {
            output.WriteLine(finding.ToString());
        }

        output.WriteLine(FormattableString.Invariant($"corpus tag: {reason} ({findings.Count} errors)."));
        return Cli.ValidationFailed;
    }
}
