using System.Globalization;
using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary>
/// <c>powersharp-corpus privacy-scan &lt;file|dir&gt;</c> (FR-TST-073, FR-TST-074): prints the privacy findings of a file,
/// or of every file below a directory, without touching the corpus. Exit code 1 when a file must be rejected
/// (produced by Aspose software); findings that need a review do not change the exit code.
/// </summary>
internal static class PrivacyScanCommand
{
    private static readonly string[] s_skippedDirectories = [".git", "Aspose.Slides"];

    /// <summary>Scans a file or a directory.</summary>
    /// <param name="target">The file or directory, absolute or relative to <paramref name="currentDirectory"/>.</param>
    /// <param name="currentDirectory">The directory relative paths are resolved against.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(string target, string currentDirectory, TextWriter output, TextWriter error)
    {
        string full = Path.GetFullPath(target, currentDirectory);
        List<(string Display, string Path)> files = [];
        if (File.Exists(full))
        {
            if (AddCommand.HasAsposeSegment(full))
            {
                output.WriteLine(new Finding("ADD005", target.Replace('\\', '/'), 0, "files below an Aspose.Slides directory are never read (ADR-0006)").ToString());
                return Cli.ValidationFailed;
            }

            files.Add((target.Replace('\\', '/'), full));
        }
        else if (Directory.Exists(full))
        {
            Collect(full, string.Empty, files);
            files.Sort(static (a, b) => string.CompareOrdinal(a.Display, b.Display));
        }
        else
        {
            return Cli.Fail(error, FormattableString.Invariant($"privacy-scan target not found: '{target}'"));
        }

        int review = 0;
        int rejected = 0;
        int unreadable = 0;
        foreach ((string display, string path) in files)
        {
            PrivacyScanResult result;
            try
            {
                result = PrivacyScanner.ScanFile(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                output.WriteLine(new Finding("SCN001", display, 0, "the file cannot be read: " + ex.Message).ToString());
                unreadable++;
                continue;
            }

            foreach (PrivacyFinding finding in result.Findings)
            {
                output.WriteLine(finding.Format(display));
            }

            review += result.ReviewFindings.Count;
            rejected += result.Rejected ? 1 : 0;
        }

        output.WriteLine(FormattableString.Invariant($"corpus privacy-scan: {files.Count} files, {review} findings to review, {rejected} files rejected, {unreadable} unreadable."));
        return rejected + unreadable == 0 ? Cli.Success : Cli.ValidationFailed;
    }

    private static void Collect(string directory, string relative, List<(string Display, string Path)> files)
    {
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            files.Add((relative + Path.GetFileName(file), file));
        }

        foreach (string sub in Directory.EnumerateDirectories(directory))
        {
            string name = Path.GetFileName(sub);
            if (Array.Exists(s_skippedDirectories, skipped => string.Equals(skipped, name, StringComparison.OrdinalIgnoreCase))
                || (File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            Collect(sub, relative + name + "/", files);
        }
    }
}

/// <summary>
/// <c>powersharp-corpus privacy-review &lt;id&gt; --reviewer &lt;name&gt; [--accept]</c> (FR-TST-073, spec 36 section 6.6 step 3): a
/// maintainer records the privacy review of an entry. The command scans the verified file of the cache first, prints
/// the findings, and writes <c>privacyReview { reviewer, date }</c> only when the scan found nothing that rejects the
/// file and either found nothing to review or the maintainer confirms with <c>--accept</c> that every finding was
/// looked at and is harmless (or consented to). The date comes from the clock the caller passes.
/// </summary>
/// <remarks>
/// Finding codes: PRV031 unknown id; PRV032 the entry is retired; PRV033 the file is not in the cache (run
/// <c>fetch</c>); PRV034 the cached file does not have the hash of the entry; PRV035 findings need <c>--accept</c>; PRV036
/// the entry was already reviewed; PRV020 and PRV021 the file was produced by Aspose software and is never accepted.
/// </remarks>
internal static class PrivacyReviewCommand
{
    /// <summary>Records a review.</summary>
    /// <param name="id">The entry id.</param>
    /// <param name="reviewer">The name of the maintainer.</param>
    /// <param name="accept">Whether the maintainer confirms that the findings were checked.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="time">The clock for the review date; <see langword="null"/> uses the system clock (UTC).</param>
    /// <returns>The exit code.</returns>
    public static int Run(string id, string? reviewer, bool accept, CorpusLayout layout, TextWriter output, TextWriter error, TimeProvider? time = null)
    {
        string name = reviewer?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return Cli.Fail(error, "privacy-review needs --reviewer <name>: the maintainer who looked at the findings (FR-TST-073)");
        }

        var model = CorpusModel.TryLoad(layout, out IReadOnlyList<Finding> findings);
        if (model is null)
        {
            return Reject(output, findings, "the manifests are not valid; run 'validate' and fix them first");
        }

        if (model.FindById(id) is not var (manifest, entry))
        {
            return Reject(output, [new Finding("PRV031", CorpusLayout.ManifestRelativeDirectory, 0, FormattableString.Invariant($"the id '{id}' is not in the corpus"))], "nothing was changed");
        }

        string file = layout.Relative(manifest.Path);
        if (CorpusModel.IsRetired(entry))
        {
            return Reject(output, [new Finding("PRV032", file, 0, FormattableString.Invariant($"'{id}' is retired; a retired entry is not reviewed"))], "nothing was changed");
        }

        if (CorpusModel.StringOf(entry["privacyReview"] as JsonObject, "reviewer") is { } previous)
        {
            return Reject(output, [new Finding("PRV036", file, 0, FormattableString.Invariant($"'{id}' was already reviewed by {previous}; a review is recorded once"))], "nothing was changed");
        }

        string sha256 = CorpusModel.StringOf(entry, "sha256") ?? string.Empty;
        string path = CorpusCache.Of(layout).PathOf(sha256);
        if (!File.Exists(path))
        {
            return Reject(output, [new Finding("PRV033", file, 0, FormattableString.Invariant($"the file of '{id}' is not in the cache ({CorpusCache.RelativeDirectory}); run 'fetch' first so that the scan reads the verified file"))], "nothing was changed");
        }

        PrivacyScanResult result;
        try
        {
            string actual = Sha256Hex.OfFileAsync(path, CancellationToken.None).GetAwaiter().GetResult();
            if (!string.Equals(actual, sha256, StringComparison.Ordinal))
            {
                return Reject(output, [new Finding("PRV034", file, 0, FormattableString.Invariant($"the cached file of '{id}' has the sha256 {actual}, not {sha256}; run 'verify' and 'fetch'"))], "nothing was changed");
            }

            result = PrivacyScanner.ScanFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Reject(output, [new Finding("PRV033", file, 0, FormattableString.Invariant($"the cached file of '{id}' cannot be read: {ex.Message}"))], "nothing was changed");
        }

        foreach (PrivacyFinding finding in result.Findings)
        {
            output.WriteLine(finding.Format(id));
        }

        if (result.Rejected)
        {
            output.WriteLine(FormattableString.Invariant($"corpus privacy-review: '{id}' was produced by Aspose software and is never accepted (ADR-0006, FR-TST-074); retire it. Nothing was changed."));
            return Cli.ValidationFailed;
        }

        IReadOnlyList<PrivacyFinding> review = result.ReviewFindings;
        if (review.Count > 0 && !accept)
        {
            output.WriteLine(new Finding("PRV035", file, 0, FormattableString.Invariant($"{review.Count} findings need a decision; check each one in the file, then run the command again with --accept")).ToString());
            output.WriteLine("corpus privacy-review: nothing was changed.");
            return Cli.ValidationFailed;
        }

        var today = DateOnly.FromDateTime((time ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        entry["privacyReview"] = new JsonObject
        {
            ["reviewer"] = name,
            ["date"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
        findings = model.Save(manifest);
        if (findings.Count > 0)
        {
            return Reject(output, findings, "the change would make the manifests invalid");
        }

        output.WriteLine(FormattableString.Invariant($"corpus privacy-review: {id} reviewed by {name} on {today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} ({review.Count} findings checked); it may enter subsets."));
        return Cli.Success;
    }

    private static int Reject(TextWriter output, IReadOnlyList<Finding> findings, string reason)
    {
        foreach (Finding finding in findings)
        {
            output.WriteLine(finding.ToString());
        }

        output.WriteLine(FormattableString.Invariant($"corpus privacy-review: {reason} ({findings.Count} errors)."));
        return Cli.ValidationFailed;
    }
}

/// <summary>
/// <c>powersharp-corpus privacy-check</c> (FR-TST-073, FR-TST-074, spec 36 section 6.6 step 3): a file stays out of every
/// subset until a maintainer records the review. The command reads the subsets and the manifests and reports each member
/// whose privacy review is pending (PRV040), and each active entry whose producer names Aspose software (PRV041). CI
/// runs it with <c>validate</c>.
/// </summary>
internal static class PrivacyCheckCommand
{
    /// <summary>Checks the subsets and the producers of a corpus.</summary>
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

            output.WriteLine(FormattableString.Invariant($"corpus privacy-check: the manifests are not valid; run 'validate' and fix them first ({findings.Count} errors)."));
            return Cli.ValidationFailed;
        }

        int errors = 0;
        int members = 0;
        IReadOnlyList<(string Name, string File, IReadOnlyList<string> Ids)> subsets = CorpusSubsets.Read(layout);
        foreach ((string name, string subsetFile, IReadOnlyList<string> ids) in subsets)
        {
            foreach (string id in ids)
            {
                members++;
                if (model.FindById(id) is { } found && !CorpusModel.IsRetired(found.Entry) && IsPending(found.Entry))
                {
                    output.WriteLine(new Finding("PRV040", subsetFile, 0, FormattableString.Invariant($"the subset '{name}' lists '{id}', whose privacy review is pending; a file stays out of every subset until a maintainer records the review (FR-TST-073)")).ToString());
                    errors++;
                }
            }
        }

        foreach ((ManifestDocument manifest, JsonObject entry) in model.Entries)
        {
            var producer = entry["producer"] as JsonObject;
            if (!CorpusModel.IsRetired(entry) && PrivacyScanner.IsAsposeProducer(CorpusModel.StringOf(producer, "application")))
            {
                output.WriteLine(new Finding("PRV041", layout.Relative(manifest.Path), 0, FormattableString.Invariant($"{CorpusModel.IdOf(entry)}: the producer names Aspose software; no file produced by Aspose software may be in the corpus (ADR-0006, FR-TST-074); retire it")).ToString());
                errors++;
            }
        }

        output.WriteLine(FormattableString.Invariant($"corpus privacy-check: {subsets.Count} subsets, {members} members, {errors} errors."));
        return errors == 0 ? Cli.Success : Cli.ValidationFailed;
    }

    private static bool IsPending(JsonObject entry)
    {
        return entry["privacyReview"] is not JsonObject review || CorpusModel.StringOf(review, "reviewer") is null;
    }
}
