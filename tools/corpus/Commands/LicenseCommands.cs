using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary>Reads the facts the license rules need from a manifest entry.</summary>
internal static class LicenseSubjects
{
    /// <summary>Reads an entry.</summary>
    /// <param name="entry">The manifest entry.</param>
    /// <returns>The facts; missing values are empty.</returns>
    public static LicenseSubject FromEntry(JsonObject entry)
    {
        var producer = entry["producer"] as JsonObject;
        return new LicenseSubject(
            CorpusModel.StringOf(entry, "license") ?? string.Empty,
            CorpusModel.StringOf(entry, "source") ?? string.Empty,
            entry["redistributable"] is JsonValue flag && flag.GetValueKind() == JsonValueKind.True,
            CorpusModel.StringOf(producer, "application") ?? string.Empty,
            CorpusModel.StringOf(producer, "version") ?? string.Empty,
            CorpusModel.StringOf(entry, "attribution") ?? string.Empty,
            CorpusModel.StringOf(entry, "notes"));
    }

    /// <summary>Builds the line index of a manifest, for findings of the form <c>file(line)</c>.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The index, or <see langword="null"/> when the manifest has no bytes on disk.</returns>
    public static JsonLineIndex? LinesOf(ManifestDocument manifest)
    {
        if (manifest.Original is null)
        {
            return null;
        }

        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
        ReadOnlySpan<byte> bytes = manifest.Original;
        return JsonLineIndex.Build(bytes.StartsWith(bom) ? bytes[bom.Length..] : bytes);
    }
}

/// <summary>
/// <c>powersharp-corpus check-licenses</c> (FR-TST-070 to FR-TST-072, FR-TST-075): applies the license rules of
/// <see cref="LicenseChecker"/> to every active entry of every manifest, and checks that each file that is not
/// embeddable carries the tag <see cref="LicenseChecker.NonEmbeddableTag"/>. CI runs it next to <c>validate</c>.
/// </summary>
internal static class CheckLicensesCommand
{
    /// <summary>Checks the licenses of a corpus.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(CorpusLayout layout, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var model = CorpusModel.TryLoad(layout, out IReadOnlyList<Finding> findings);
        if (model is null)
        {
            foreach (Finding finding in findings)
            {
                output.WriteLine(finding.ToString());
            }

            output.WriteLine(FormattableString.Invariant($"corpus check-licenses: the manifests are not valid; run 'validate' and fix them first ({findings.Count} errors)."));
            return Cli.ValidationFailed;
        }

        var permissions = PermissionRegistry.Load(layout, out IReadOnlyList<Finding> problems);
        int errors = problems.Count;
        int warnings = 0;
        foreach (Finding problem in problems)
        {
            output.WriteLine(problem.ToString());
        }

        SpdxLicenseList list = SpdxLicenseList.Default;
        int entries = 0;
        foreach (ManifestDocument manifest in model.Manifests)
        {
            string file = layout.Relative(manifest.Path);
            JsonLineIndex? lines = LicenseSubjects.LinesOf(manifest);
            for (int index = 0; index < manifest.Entries.Count; index++)
            {
                if (manifest.Entries[index] is not JsonObject entry || CorpusModel.IsRetired(entry))
                {
                    continue;
                }

                entries++;
                string id = CorpusModel.IdOf(entry) ?? "(no id)";
                int line = lines?.LineOf(FormattableString.Invariant($"/entries/{index}/license")) ?? 0;
                LicenseVerdict verdict = LicenseChecker.Evaluate(LicenseSubjects.FromEntry(entry), list, permissions);
                foreach (LicenseFinding finding in verdict.Findings)
                {
                    output.WriteLine(new LicenseFinding(finding.Code, finding.IsError, id + ": " + finding.Message).Format(file, line));
                    if (finding.IsError)
                    {
                        errors++;
                    }
                    else
                    {
                        warnings++;
                    }
                }

                if (!verdict.HasErrors && !verdict.Embeddable && !CorpusModel.StringsOf(entry, "manualTags").Contains(LicenseChecker.NonEmbeddableTag, StringComparer.Ordinal))
                {
                    output.WriteLine(new LicenseFinding("LIC030", true, FormattableString.Invariant($"{id}: the license is not embeddable (copyleft, restricted or a written permission); add the manual tag '{LicenseChecker.NonEmbeddableTag}' (FR-TST-072)")).Format(file, line));
                    errors++;
                }
            }
        }

        output.WriteLine(FormattableString.Invariant($"corpus check-licenses: {entries} entries, {errors} errors, {warnings} warnings (SPDX list {list.Version})."));
        return errors == 0 ? Cli.Success : Cli.ValidationFailed;
    }
}

/// <summary>
/// <c>powersharp-corpus notices [--check]</c> (FR-TST-076): generates the notices of the redistributed corpus files whose
/// licenses require attribution into <c>THIRD-PARTY-NOTICES.md</c>. The notices are a block between two marker lines
/// that the command owns; the rest of the file is never touched. The same corpus always gives the same bytes:
/// entries in ordinal order of their id, LF line ends, nothing that depends on the clock or the machine.
/// </summary>
/// <remarks>
/// Finding codes: NOT001 (with <c>--check</c>) the notices are out of date; NOT002 the markers of the file are damaged.
/// Entries whose license check has errors stop the command with their LIC findings, because a notice for an unknown
/// license would be wrong.
/// </remarks>
internal static class NoticesCommand
{
    /// <summary>The first marker line of the generated block.</summary>
    public const string BeginMarker = "<!-- corpus-notices:begin (generated by 'powersharp-corpus notices'; do not edit by hand) -->";

    /// <summary>The last marker line of the generated block.</summary>
    public const string EndMarker = "<!-- corpus-notices:end -->";

    private const string NoticesFile = "THIRD-PARTY-NOTICES.md";
    private const string BeginPrefix = "<!-- corpus-notices:begin";

    /// <summary>Generates the notices.</summary>
    /// <param name="check">Only check that the file is up to date; write nothing.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(bool check, CorpusLayout layout, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var model = CorpusModel.TryLoad(layout, out IReadOnlyList<Finding> findings);
        if (model is null)
        {
            foreach (Finding finding in findings)
            {
                output.WriteLine(finding.ToString());
            }

            output.WriteLine(FormattableString.Invariant($"corpus notices: the manifests are not valid; run 'validate' and fix them first ({findings.Count} errors)."));
            return Cli.ValidationFailed;
        }

        var permissions = PermissionRegistry.Load(layout, out IReadOnlyList<Finding> problems);
        if (problems.Count > 0)
        {
            foreach (Finding problem in problems)
            {
                output.WriteLine(problem.ToString());
            }

            output.WriteLine("corpus notices: the permissions file is not valid; nothing was written.");
            return Cli.ValidationFailed;
        }

        List<NoticeEntry> notices = [];
        int errors = 0;
        foreach ((ManifestDocument manifest, JsonObject entry) in model.Entries)
        {
            if (CorpusModel.IsRetired(entry))
            {
                continue;
            }

            LicenseSubject subject = LicenseSubjects.FromEntry(entry);
            if (!subject.Redistributable)
            {
                continue;
            }

            string id = CorpusModel.IdOf(entry) ?? string.Empty;
            LicenseVerdict verdict = LicenseChecker.Evaluate(subject, SpdxLicenseList.Default, permissions);
            foreach (LicenseFinding finding in verdict.Findings.Where(static f => f.IsError))
            {
                output.WriteLine(new LicenseFinding(finding.Code, true, id + ": " + finding.Message).Format(layout.Relative(manifest.Path)));
                errors++;
            }

            if (!verdict.HasErrors && verdict.AttributionRequired)
            {
                notices.Add(new NoticeEntry(id, subject.License, subject.Source, subject.Attribution));
            }
        }

        if (errors > 0)
        {
            output.WriteLine(FormattableString.Invariant($"corpus notices: the license check failed; nothing was written ({errors} errors)."));
            return Cli.ValidationFailed;
        }

        string path = Path.Combine(layout.Root, NoticesFile);
        string existing = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        string? updated = Splice(existing, Render(notices));
        if (updated is null)
        {
            output.WriteLine(new Finding("NOT002", NoticesFile, 0, "the corpus-notices markers are damaged (one is missing, repeated or out of order); fix them by hand").ToString());
            return Cli.ValidationFailed;
        }

        bool unchanged = string.Equals(existing, updated, StringComparison.Ordinal);
        if (check)
        {
            if (unchanged)
            {
                output.WriteLine(FormattableString.Invariant($"corpus notices: {NoticesFile} is up to date ({notices.Count} entries)."));
                return Cli.Success;
            }

            output.WriteLine(new Finding("NOT001", NoticesFile, 0, "the corpus notices are out of date; run 'powersharp-corpus notices'").ToString());
            return Cli.ValidationFailed;
        }

        if (!unchanged)
        {
            File.WriteAllText(path, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        output.WriteLine(FormattableString.Invariant($"corpus notices: {NoticesFile} {(unchanged ? "unchanged" : "updated")} ({notices.Count} entries)."));
        return Cli.Success;
    }

    /// <summary>Renders the generated block, LF line ends, without a trailing newline.</summary>
    /// <param name="notices">The entries.</param>
    /// <returns>The block from the begin marker to the end marker.</returns>
    internal static string Render(IReadOnlyList<NoticeEntry> notices)
    {
        StringBuilder text = new();
        text.Append(BeginMarker).Append('\n');
        text.Append("## Test corpus files\n\n");
        text.Append("The test corpus files below are redistributed under licenses that require attribution (spec 36, FR-TST-076). Files that are not redistributed, and files under licenses without that requirement, are not listed. Files under copyleft licenses are only used for testing and are never embedded in packages or samples.\n\n");
        if (notices.Count == 0)
        {
            text.Append("No redistributed corpus file requires attribution.\n");
        }
        else
        {
            foreach (NoticeEntry notice in notices.OrderBy(static n => n.Id, StringComparer.Ordinal))
            {
                string source = string.Equals(notice.Source, "team", StringComparison.Ordinal) ? "the PowerSharp team" : notice.Source;
                string attribution = string.Equals(notice.Attribution.Trim(), "none", StringComparison.OrdinalIgnoreCase) ? "see the license text" : Collapse(notice.Attribution);
                text.Append("- `").Append(notice.Id).Append("`: license `").Append(notice.License).Append("`; source ").Append(source).Append("; attribution: ").Append(attribution).Append('\n');
            }
        }

        text.Append(EndMarker);
        return text.ToString();
    }

    private static string Collapse(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Puts the block into the text of the notices file.</summary>
    /// <param name="existing">The current text; empty when the file does not exist.</param>
    /// <param name="block">The generated block.</param>
    /// <returns>The new text, or <see langword="null"/> when the markers of the file are damaged.</returns>
    internal static string? Splice(string existing, string block)
    {
        bool crlf = existing.Contains("\r\n", StringComparison.Ordinal);
        string text = crlf ? existing.Replace("\r\n", "\n", StringComparison.Ordinal) : existing;
        int begin = text.IndexOf(BeginPrefix, StringComparison.Ordinal);
        int end = text.IndexOf(EndMarker, StringComparison.Ordinal);
        string result;
        if (begin < 0 && end < 0)
        {
            string head = text.Length == 0 ? "# Third-party notices\n" : text.TrimEnd('\n') + "\n";
            result = head + "\n" + block + "\n";
        }
        else if (begin < 0 || end < begin || text.IndexOf(BeginPrefix, begin + 1, StringComparison.Ordinal) >= 0 || text.IndexOf(EndMarker, end + 1, StringComparison.Ordinal) >= 0)
        {
            return null;
        }
        else
        {
            result = string.Concat(text.AsSpan(0, begin), block, text.AsSpan(end + EndMarker.Length));
        }

        return crlf ? result.Replace("\n", "\r\n", StringComparison.Ordinal) : result;
    }

    /// <summary>One notice.</summary>
    /// <param name="Id">The entry id.</param>
    /// <param name="License">The license expression.</param>
    /// <param name="Source">The source: <c>team</c> or a URL.</param>
    /// <param name="Attribution">The attribution text.</param>
    internal sealed record NoticeEntry(string Id, string License, string Source, string Attribution);
}
