// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>
/// Opens files that the round-trip harness made of corpus files and records whether PowerPoint needed a repair (T36.15.05, FR-TST-097, FR-TST-176). It opens only the files of
/// the list, by their hash, and only those made of a file that the corpus has (FR-TST-504).
/// </summary>
internal static class OpenChecker
{
    /// <summary>Opens the files.</summary>
    /// <param name="list">The list.</param>
    /// <param name="folder">The folder of the files.</param>
    /// <param name="catalog">The corpus.</param>
    /// <param name="session">The session, which is not started yet.</param>
    /// <param name="runner">The runner of the session.</param>
    /// <returns>The report, with a result for every file.</returns>
    public static OpenCheckReport Run(OpenCheckList list, string folder, CorpusCatalog catalog, IPowerPointSession session, FileRunner runner)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(catalog);
        var corpus = catalog.Files.ToDictionary(static file => file.Id, StringComparer.Ordinal);
        PowerPointInfo? info = runner.Start();
        List<OpenCheckResult> results = [];
        foreach (OpenCheckItem item in list.Items)
        {
            if (Exclusion(item, corpus, session) is { } reason)
            {
                results.Add(new OpenCheckResult(item, OpenOutcome.Skipped, null, reason));
                continue;
            }

            byte[]? content = Read(Path.Combine(folder, item.Name), item.Sha256);
            FileRun run = content is null ? new FileRun(OpenOutcome.Skipped, null, "the file is missing or has another hash than the list") : runner.Run(content, item.Format);
            results.Add(new OpenCheckResult(item, run.Outcome, run.Opened?.Slides, run.Message));
        }

        return new OpenCheckReport(session.Platform, info?.Version ?? "unknown", info?.Build ?? "unknown", results, runner.Stopped);
    }

    private static string? Exclusion(OpenCheckItem item, Dictionary<string, CorpusFile> corpus, IPowerPointSession session)
    {
        return item.Name.Length == 0 || item.Name != Path.GetFileName(item.Name) || item.Name.Contains('\\', StringComparison.Ordinal) ? "the name is no plain file name"
            : !corpus.TryGetValue(item.Corpus, out CorpusFile? source) ? "the corpus has no such file"
            : source.HasTag("hostile") || source.HasTag("malformed") ? "a hostile or malformed file (FR-TST-500)"
            : !source.OpensWithoutRepair ? "the manifest expects that PowerPoint repairs the original too"
            : !session.Formats.Contains(item.Format) ? $"PowerPoint on {session.Platform} does not open the format {item.Format} without a question"
            : item.IsControl && session.AsksBeforeRepair ? $"PowerPoint on {session.Platform} asks a person about a damaged file"
            : null;
    }

    private static byte[]? Read(string path, string sha256)
    {
        byte[]? content = File.Exists(path) ? File.ReadAllBytes(path) : null;
        return content is not null && Convert.ToHexStringLower(SHA256.HashData(content)) == sha256 ? content : null;
    }
}
