// Fetches the redistributable copies of the standards listed in docs/standards/README.md (T00.04.02, FR-GEN-005).
//
//   dotnet run tools/fetch-standards/FetchStandards.cs -- [--dry-run] [--only <key>] [--refresh] [--root <dir>]
//
// For every index entry whose Fetch column is "yes" the script downloads the first URL of the URL cell into
// docs/standards/cache/ (ignored by git, never committed), computes the SHA-256 of the file and
//   - writes it into the entry's SHA-256 cell when the cell is empty or "—", or
//   - compares it with the recorded hash and fails (exit 1) on a mismatch.
// Entries with Fetch = "no" (paid, restrictive terms, living pages without a snapshot) are skipped.
//
//   --dry-run      list what would be fetched and skipped; no network access, no file is written
//   --only <key>   handle only the entry that has this citation key (case-insensitive), for example "RFC 1950"
//   --refresh      download again even when a cached copy with the recorded hash exists
//   --root <dir>   repository root (default: the nearest ancestor of the current directory that holds docs/standards/README.md)
//
// Exit codes: 0 success, 1 hash mismatch or failed download, 2 usage or input error.
// The first run downloads from the network: it needs the repository owner's approval.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This
// repository allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

return await StandardsFetcher.RunAsync(args, Console.Out, Console.Error, StandardsFetcher.ScriptPath()).ConfigureAwait(false);

/// <summary>Command-line options.</summary>
internal sealed record FetchOptions(bool DryRun, bool Refresh, string? Only, string? Root, bool Help);

/// <summary>One row of the standards index.</summary>
/// <param name="Keys">Backticked citation keys of the first column.</param>
/// <param name="Url">First URL of the URL cell, or <see langword="null"/>.</param>
/// <param name="Fetch">Whether the Fetch column starts with "yes".</param>
/// <param name="RecordedHash">Lower-case SHA-256 recorded in the table, or empty when the cell is "—".</param>
/// <param name="LineIndex">0-based line of the row in the index file.</param>
internal sealed record IndexEntry(IReadOnlyList<string> Keys, string? Url, bool Fetch, string RecordedHash, int LineIndex);

/// <summary>Reads the standards index, downloads the copies and records or verifies their hashes.</summary>
internal static class StandardsFetcher
{
    private const int Success = 0;
    private const int Failed = 1;
    private const int UsageError = 2;
    private const string CacheRelative = "docs/standards/cache";

    private static readonly Regex BacktickedToken = new("`(?<token>[^`]+)`", RegexOptions.CultureInvariant);
    private static readonly Regex UrlPattern = new(@"https?://[^\s;`]+", RegexOptions.CultureInvariant);
    private static readonly Regex HashPattern = new("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);
    private static readonly Regex EmptyShaCell = new(@"\|\s*(?:—|-)?\s*\|(?<end>\s*)$", RegexOptions.CultureInvariant);
    private static readonly Regex NonSlug = new("[^a-z0-9]+", RegexOptions.CultureInvariant);

    /// <summary>Returns the path of this source file (resolved at compile time), used to find the repository when run from elsewhere.</summary>
    /// <param name="path">Filled in by the compiler.</param>
    /// <returns>The source path.</returns>
    public static string ScriptPath([CallerFilePath] string path = "")
    {
        return path;
    }

    /// <summary>Runs the script.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="scriptPath">Path of this source file.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error, string scriptPath)
    {
        FetchOptions? options = ParseOptions(args, error);
        if (options is null)
        {
            return UsageError;
        }

        if (options.Help)
        {
            output.WriteLine("Usage: dotnet run tools/fetch-standards/FetchStandards.cs -- [--dry-run] [--only <key>] [--refresh] [--root <dir>]");
            return Success;
        }

        string? root = options.Root is null ? FindRoot(Directory.GetCurrentDirectory(), scriptPath) : Path.GetFullPath(options.Root);
        string? indexPath = root is null ? null : Path.Combine(root, "docs", "standards", "README.md");
        if (root is null || indexPath is null || !File.Exists(indexPath))
        {
            error.WriteLine("fetch-standards: docs/standards/README.md not found (use --root)");
            return UsageError;
        }

        string text = File.ReadAllText(indexPath, Encoding.UTF8);
        string[] lines = text.Split('\n');
        IReadOnlyList<IndexEntry> entries;
        try
        {
            entries = ReadIndex(lines);
        }
        catch (InvalidDataException ex)
        {
            error.WriteLine("fetch-standards: " + ex.Message);
            return UsageError;
        }

        if (options.Only is not null)
        {
            entries = [.. entries.Where(e => e.Keys.Any(k => string.Equals(k, options.Only, StringComparison.OrdinalIgnoreCase)))];
            if (entries.Count == 0)
            {
                error.WriteLine(FormattableString.Invariant($"fetch-standards: no index entry has the key '{options.Only}'"));
                return UsageError;
            }
        }

        string cacheDirectory = Path.Combine(root, "docs", "standards", "cache");
        Dictionary<int, string> filled = [];
        int result = options.DryRun
            ? DryRun(entries, output)
            : await FetchAllAsync(entries, options, cacheDirectory, filled, output, error).ConfigureAwait(false);

        if (filled.Count > 0)
        {
            foreach ((int lineIndex, string hash) in filled)
            {
                lines[lineIndex] = EmptyShaCell.Replace(lines[lineIndex], FormattableString.Invariant($"| {hash} |${{end}}"), 1);
            }

            File.WriteAllText(indexPath, string.Join('\n', lines), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            output.WriteLine(FormattableString.Invariant($"fetch-standards: recorded {filled.Count} new SHA-256 values in docs/standards/README.md."));
        }

        return result;
    }

    /// <summary>Reads every entry of the tables whose first header cell is <c>Key(s)</c>.</summary>
    /// <param name="lines">Lines of the index file.</param>
    /// <returns>The entries in file order.</returns>
    /// <exception cref="InvalidDataException">A key table lacks the URL, Fetch or SHA-256 column, or SHA-256 is not the last column.</exception>
    internal static IReadOnlyList<IndexEntry> ReadIndex(string[] lines)
    {
        List<IndexEntry> entries = [];
        int i = 0;
        while (i < lines.Length)
        {
            if (!lines[i].StartsWith('|') || !string.Equals(SplitRow(lines[i])[0], "Key(s)", StringComparison.Ordinal))
            {
                i++;
                continue;
            }

            List<string> header = SplitRow(lines[i]);
            int urlColumn = header.IndexOf("URL");
            int fetchColumn = header.IndexOf("Fetch");
            int shaColumn = header.IndexOf("SHA-256");
            if (urlColumn < 0 || fetchColumn < 0 || shaColumn != header.Count - 1)
            {
                throw new InvalidDataException(FormattableString.Invariant(
                    $"line {i + 1}: the key table needs 'URL' and 'Fetch' columns and 'SHA-256' as its last column"));
            }

            i += 2; // header and delimiter row
            while (i < lines.Length && lines[i].StartsWith('|'))
            {
                List<string> cells = SplitRow(lines[i]);
                if (cells.Count != header.Count)
                {
                    throw new InvalidDataException(FormattableString.Invariant($"line {i + 1}: expected {header.Count} columns, found {cells.Count}"));
                }

                string[] keys = [.. BacktickedToken.Matches(cells[0]).Select(m => m.Groups["token"].Value.Trim()).Where(k => k.Length > 0)];
                string sha = cells[shaColumn].Trim('`', ' ');
                if (sha.Length > 0 && sha is not ("—" or "-") && !HashPattern.IsMatch(sha))
                {
                    throw new InvalidDataException(FormattableString.Invariant($"line {i + 1}: the SHA-256 cell '{sha}' is neither '—' nor 64 hexadecimal digits"));
                }

                entries.Add(new IndexEntry(
                    keys,
                    FirstUrl(cells[urlColumn]),
                    cells[fetchColumn].StartsWith("yes", StringComparison.Ordinal),
                    HashPattern.IsMatch(sha) ? sha.ToLowerInvariant() : string.Empty,
                    i));
                i++;
            }
        }

        return entries;
    }

    private static FetchOptions? ParseOptions(string[] args, TextWriter error)
    {
        bool dryRun = false;
        bool refresh = false;
        bool help = false;
        string? only = null;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--refresh":
                    refresh = true;
                    break;
                case "-h" or "--help":
                    help = true;
                    break;
                case "--only" or "--root":
                    if (i + 1 >= args.Length)
                    {
                        error.WriteLine(FormattableString.Invariant($"fetch-standards: {args[i]} needs a value"));
                        return null;
                    }

                    if (args[i] == "--only")
                    {
                        only = args[++i];
                    }
                    else
                    {
                        root = args[++i];
                    }

                    break;
                default:
                    error.WriteLine(FormattableString.Invariant($"fetch-standards: unknown argument '{args[i]}'"));
                    return null;
            }
        }

        return new FetchOptions(dryRun, refresh, only, root, help);
    }

    private static string? FindRoot(string start, string scriptPath)
    {
        foreach (string candidate in new[] { start, Path.GetDirectoryName(scriptPath) ?? start })
        {
            DirectoryInfo? directory = new(candidate);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "docs", "standards", "README.md")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    private static int DryRun(IReadOnlyList<IndexEntry> entries, TextWriter output)
    {
        int fetch = 0;
        int skipped = 0;
        int problems = 0;
        HashSet<string> used = new(StringComparer.Ordinal);
        foreach (IndexEntry entry in entries)
        {
            string name = entry.Keys.Count > 0 ? entry.Keys[0] : FormattableString.Invariant($"(line {entry.LineIndex + 1})");
            if (!entry.Fetch)
            {
                skipped++;
                output.WriteLine(FormattableString.Invariant($"skip         {name} (Fetch = no)"));
            }
            else if (entry.Url is null)
            {
                problems++;
                output.WriteLine(FormattableString.Invariant($"error        {name}: Fetch = yes but the URL cell holds no http(s) URL"));
            }
            else
            {
                fetch++;
                string file = UniqueFileStem(entry, used) + (UrlExtension(entry.Url) ?? ".<by content type>");
                string recorded = entry.RecordedHash.Length > 0 ? "verify against recorded hash" : "record new hash";
                output.WriteLine(FormattableString.Invariant($"would fetch  {name}  {entry.Url}  -> {CacheRelative}/{file}  ({recorded})"));
            }
        }

        output.WriteLine(FormattableString.Invariant(
            $"fetch-standards: dry run, {entries.Count} entries: {fetch} would be fetched, {skipped} skipped (Fetch = no), {problems} with a missing URL. Nothing was downloaded or written."));
        return problems == 0 ? Success : Failed;
    }

    private static async Task<int> FetchAllAsync(
        IReadOnlyList<IndexEntry> entries,
        FetchOptions options,
        string cacheDirectory,
        Dictionary<int, string> filled,
        TextWriter output,
        TextWriter error)
    {
        Directory.CreateDirectory(cacheDirectory);
        using HttpClient client = new() { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PowerSharp-fetch-standards/1.0");

        int ok = 0;
        int skipped = 0;
        int failures = 0;
        HashSet<string> used = new(StringComparer.Ordinal);
        foreach (IndexEntry entry in entries)
        {
            string name = entry.Keys.Count > 0 ? entry.Keys[0] : FormattableString.Invariant($"(line {entry.LineIndex + 1})");
            if (!entry.Fetch)
            {
                skipped++;
                output.WriteLine(FormattableString.Invariant($"skip      {name} (Fetch = no)"));
                continue;
            }

            if (entry.Url is null)
            {
                failures++;
                error.WriteLine(FormattableString.Invariant($"error     {name}: Fetch = yes but the URL cell holds no http(s) URL"));
                continue;
            }

            string stem = UniqueFileStem(entry, used);
            try
            {
                string? existing = options.Refresh ? null : Directory.GetFiles(cacheDirectory, stem + ".*").Order(StringComparer.Ordinal).FirstOrDefault(f => !f.EndsWith(".download", StringComparison.Ordinal));
                string? cachedHash = existing is null ? null : await HashFileAsync(existing).ConfigureAwait(false);
                if (cachedHash is not null && (entry.RecordedHash.Length == 0 || entry.RecordedHash == cachedHash))
                {
                    Record(entry, cachedHash, name, "cached", filled, output);
                    ok++;
                    continue;
                }

                string temporary = Path.Combine(cacheDirectory, stem + ".download");
                string? contentType = await DownloadAsync(client, entry.Url, temporary).ConfigureAwait(false);
                string hash = await HashFileAsync(temporary).ConfigureAwait(false);
                if (entry.RecordedHash.Length > 0 && entry.RecordedHash != hash)
                {
                    File.Delete(temporary);
                    failures++;
                    error.WriteLine(FormattableString.Invariant(
                        $"mismatch  {name}: {entry.Url} now hashes to {hash}, the index records {entry.RecordedHash}. The cached copy was not replaced; review the change, then update the index by hand."));
                    continue;
                }

                string target = Path.Combine(cacheDirectory, stem + (UrlExtension(entry.Url) ?? ExtensionForContentType(contentType)));
                File.Move(temporary, target, overwrite: true);
                Record(entry, hash, name, "downloaded", filled, output);
                ok++;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
            {
                failures++;
                File.Delete(Path.Combine(cacheDirectory, stem + ".download"));
                error.WriteLine(FormattableString.Invariant($"error     {name}: {entry.Url}: {ex.Message}"));
            }
        }

        output.WriteLine(FormattableString.Invariant(
            $"fetch-standards: {entries.Count} entries: {ok} verified or recorded, {skipped} skipped (Fetch = no), {failures} failed."));
        return failures == 0 ? Success : Failed;
    }

    private static void Record(IndexEntry entry, string hash, string name, string how, Dictionary<int, string> filled, TextWriter output)
    {
        if (entry.RecordedHash.Length == 0)
        {
            filled[entry.LineIndex] = hash;
            output.WriteLine(FormattableString.Invariant($"recorded  {name} ({how}) sha256 {hash}"));
        }
        else
        {
            output.WriteLine(FormattableString.Invariant($"verified  {name} ({how}) sha256 {hash}"));
        }
    }

    private static async Task<string?> DownloadAsync(HttpClient client, string url, string temporaryPath)
    {
        using HttpResponseMessage response = await client.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        await using FileStream target = File.Create(temporaryPath);
        await source.CopyToAsync(target).ConfigureAwait(false);
        return response.Content.Headers.ContentType?.MediaType;
    }

    private static async Task<string> HashFileAsync(string path)
    {
        await using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream).ConfigureAwait(false));
    }

    private static string? FirstUrl(string cell)
    {
        Match match = UrlPattern.Match(cell);
        if (!match.Success)
        {
            return null;
        }

        string url = match.Value.TrimEnd('.', ',');
        if (url.EndsWith(')') && !url.Contains('(', StringComparison.Ordinal))
        {
            url = url[..^1];
        }

        return url;
    }

    private static string UniqueFileStem(IndexEntry entry, HashSet<string> used)
    {
        string source = entry.Keys.Count > 0 ? entry.Keys[0] : FormattableString.Invariant($"entry-line-{entry.LineIndex + 1}");
        string stem = NonSlug.Replace(source.ToLowerInvariant(), "-").Trim('-');
        stem = stem.Length == 0 ? FormattableString.Invariant($"entry-line-{entry.LineIndex + 1}") : stem[..Math.Min(stem.Length, 80)];
        string candidate = stem;
        for (int n = 2; !used.Add(candidate); n++)
        {
            candidate = FormattableString.Invariant($"{stem}-{n}");
        }

        return candidate;
    }

    private static string? UrlExtension(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        string extension = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
        return extension.Length is >= 2 and <= 6 && extension.Skip(1).All(char.IsAsciiLetterOrDigit) ? extension : null;
    }

    private static string ExtensionForContentType(string? contentType)
    {
        return contentType switch
        {
            "application/pdf" => ".pdf",
            "text/plain" => ".txt",
            "application/json" => ".json",
            "application/xml" or "text/xml" => ".xml",
            "application/zip" => ".zip",
            _ => ".html",
        };
    }

    private static List<string> SplitRow(string line)
    {
        string text = line.Trim();
        if (text.StartsWith('|'))
        {
            text = text[1..];
        }

        if (text.EndsWith('|') && !text.EndsWith("\\|", StringComparison.Ordinal))
        {
            text = text[..^1];
        }

        List<string> cells = [];
        StringBuilder current = new();
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] == '|')
            {
                current.Append('|');
                i++;
            }
            else if (text[i] == '|')
            {
                cells.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(text[i]);
            }
        }

        cells.Add(current.ToString().Trim());
        return cells;
    }
}
