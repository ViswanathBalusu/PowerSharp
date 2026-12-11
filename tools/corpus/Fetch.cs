using System.Globalization;
using System.Text.Json;

namespace PowerSharp.CorpusTool;

/// <summary>One corpus file to fetch: the identity and hash an active manifest entry gives it.</summary>
/// <param name="Id">The entry id.</param>
/// <param name="Sha256">The key in the store.</param>
/// <param name="Size">The size in bytes, when the manifest gives one.</param>
/// <param name="ManifestFile">The repository-relative manifest file.</param>
/// <param name="Line">The line of the hash in the manifest.</param>
internal sealed record CorpusFile(string Id, string Sha256, long? Size, string ManifestFile, int Line);

/// <summary>The cache <c>corpus/.cache/</c> (ignored by git): <c>&lt;first two digits&gt;/&lt;key&gt;</c>, the layout of the store.</summary>
/// <param name="Root">The cache directory.</param>
internal sealed record CorpusCache(string Root)
{
    /// <summary>The repository-relative cache directory.</summary>
    public const string RelativeDirectory = "corpus/.cache";

    /// <summary>Creates the cache of a repository.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <returns>The cache.</returns>
    public static CorpusCache Of(CorpusLayout layout)
    {
        return new CorpusCache(Path.Combine(layout.Root, "corpus", ".cache"));
    }

    /// <summary>Gets the path of the verified file of a key.</summary>
    /// <param name="sha256">The key.</param>
    /// <returns>The path; the file may not exist.</returns>
    public string PathOf(string sha256)
    {
        Sha256Hex.Require(sha256);
        return Path.Combine(Root, sha256[..2], sha256);
    }

    /// <summary>Gets the path of the file a download of a key is written to until its hash is verified.</summary>
    /// <param name="sha256">The key.</param>
    /// <returns>The path.</returns>
    public string PartialPathOf(string sha256)
    {
        return PathOf(sha256) + ".partial";
    }
}

/// <summary>Reads which files the manifests ask for.</summary>
internal static class CorpusFiles
{
    private static readonly JsonDocumentOptions s_strict = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    /// <summary>Reads the active entries of every manifest.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <param name="findings">Receives the manifests and entries that cannot be used (CAC004, CAC005).</param>
    /// <returns>
    /// The files in ordinal order of the entry id, one per hash. Retired entries are skipped: their content is
    /// no longer needed (FR-TST-050). Run <c>validate</c> for the complete rules.
    /// </returns>
    public static IReadOnlyList<CorpusFile> Read(CorpusLayout layout, FindingBag findings)
    {
        List<CorpusFile> files = [];
        if (!Directory.Exists(layout.ManifestDirectory))
        {
            return files;
        }

        List<string> paths = [.. Directory.EnumerateFiles(layout.ManifestDirectory, "*.json", SearchOption.TopDirectoryOnly)];
        paths.Sort(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            ReadManifest(layout, path, files, findings);
        }

        files.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        HashSet<string> seen = new(StringComparer.Ordinal);
        return [.. files.Where(f => seen.Add(f.Sha256))];
    }

    private static void ReadManifest(CorpusLayout layout, string path, List<CorpusFile> files, FindingBag findings)
    {
        string relative = layout.Relative(path);
        byte[] bytes;
        JsonDocument document;
        try
        {
            byte[] raw = File.ReadAllBytes(path);
            ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
            bytes = raw.AsSpan().StartsWith(bom) ? raw[bom.Length..] : raw;
            document = JsonDocument.Parse(bytes, s_strict);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            findings.Add("CAC004", relative, 0, "the manifest cannot be read (run 'validate'): " + ex.Message);
            return;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("entries", out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array)
            {
                findings.Add("CAC004", relative, 0, "the manifest has no 'entries' array (run 'validate')");
                return;
            }

            var lines = JsonLineIndex.Build(bytes);
            int index = 0;
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                string pointer = "/entries/" + index.ToString(CultureInfo.InvariantCulture);
                index++;
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                string? status = StringOf(entry, "status");
                if (string.Equals(status, "retired", StringComparison.Ordinal))
                {
                    continue;
                }

                string id = StringOf(entry, "id") ?? pointer;
                string? sha256 = StringOf(entry, "sha256");
                int line = lines.LineOf(pointer + "/sha256");
                if (!Sha256Hex.IsValid(sha256))
                {
                    findings.Add("CAC005", relative, line, FormattableString.Invariant($"the entry '{id}' has no valid sha256 (64 lower-case hexadecimal digits)"));
                    continue;
                }

                long? size = entry.TryGetProperty("size", out JsonElement sizeElement) && sizeElement.ValueKind == JsonValueKind.Number && sizeElement.TryGetInt64(out long value) && value >= 0
                    ? value
                    : null;
                files.Add(new CorpusFile(id, sha256, size, relative, line));
            }
        }
    }

    private static string? StringOf(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}

/// <summary>Settings of a fetch.</summary>
/// <param name="Jobs">The number of files downloaded at the same time.</param>
/// <param name="Retries">How often a download that is interrupted is continued within one run; the files stay for the next run.</param>
/// <param name="RetryDelay">The pause before the first retry; it doubles for each further one.</param>
internal sealed record FetchOptions(int Jobs, int Retries, TimeSpan RetryDelay)
{
    /// <summary>The default number of parallel downloads.</summary>
    public const int DefaultJobs = 8;

    /// <summary>The largest number of parallel downloads.</summary>
    public const int MaxJobs = 64;

    /// <summary>Gets the defaults: 8 jobs, 2 retries starting at half a second.</summary>
    public static FetchOptions Default { get; } = new(DefaultJobs, 2, TimeSpan.FromMilliseconds(500));
}

/// <summary>The outcome of a fetch.</summary>
/// <param name="Total">The files the manifests ask for.</param>
/// <param name="Downloaded">The files downloaded (including those that continued a partial file).</param>
/// <param name="Resumed">Of the downloaded files, those that continued an interrupted download.</param>
/// <param name="Cached">The files that were in the cache with the right hash.</param>
/// <param name="Findings">One finding per file that could not be fetched, plus the manifest findings.</param>
internal sealed record FetchReport(int Total, int Downloaded, int Resumed, int Cached, IReadOnlyList<Finding> Findings);

/// <summary>
/// <c>powersharp-corpus fetch</c> (FR-TST-041, NFR-TST-007): downloads the files of the manifests by hash into
/// <c>corpus/.cache/</c>, in parallel, continues interrupted downloads and verifies every hash.
/// </summary>
/// <remarks>
/// Finding codes: CAC004 a manifest cannot be read; CAC005 an entry has no valid sha256; CAC010 the file is not in
/// the store; CAC011 the hash of the download does not match (the file is deleted); CAC012 the download failed and
/// the partial file stays for the next run; CAC013 the store refuses the request or the download does not fit the
/// manifest size.
/// </remarks>
internal static class Fetcher
{
    private const int BufferSize = 81920;

    private enum Result
    {
        Cached,
        Downloaded,
        Resumed,
        Failed,
    }

    /// <summary>Fetches every file of the manifests.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <param name="store">The backend.</param>
    /// <param name="options">The settings.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The report; its findings are in deterministic order whatever the order the downloads finished in.</returns>
    public static async Task<FetchReport> RunAsync(CorpusLayout layout, ICorpusStore store, FetchOptions options, CancellationToken cancellationToken)
    {
        FindingBag findings = new();
        IReadOnlyList<CorpusFile> files = CorpusFiles.Read(layout, findings);
        var cache = CorpusCache.Of(layout);
        var results = new Result[files.Count];
        var failures = new Finding?[files.Count];
        ParallelOptions parallel = new() { MaxDegreeOfParallelism = Math.Clamp(options.Jobs, 1, FetchOptions.MaxJobs), CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(Enumerable.Range(0, files.Count), parallel, async (i, token) =>
        {
            CorpusFile file = files[i];
            (Result result, string? code, string? message) = await FetchOneAsync(cache, store, file, options, token);
            results[i] = result;
            if (code is not null)
            {
                failures[i] = new Finding(code, file.ManifestFile, file.Line, FormattableString.Invariant($"{file.Id} ({file.Sha256}): {message}"));
            }
        });

        foreach (Finding? failure in failures)
        {
            if (failure is not null)
            {
                findings.Add(failure.Code, failure.File, failure.Line, failure.Message);
            }
        }

        return new FetchReport(
            files.Count,
            results.Count(r => r is Result.Downloaded or Result.Resumed),
            results.Count(r => r == Result.Resumed),
            results.Count(r => r == Result.Cached),
            findings.Sorted());
    }

    private static async Task<(Result Result, string? Code, string? Message)> FetchOneAsync(CorpusCache cache, ICorpusStore store, CorpusFile file, FetchOptions options, CancellationToken cancellationToken)
    {
        string final = cache.PathOf(file.Sha256);
        string partial = cache.PartialPathOf(file.Sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(final)!);

        if (File.Exists(final))
        {
            if (string.Equals(await Sha256Hex.OfFileAsync(final, cancellationToken), file.Sha256, StringComparison.Ordinal))
            {
                return (Result.Cached, null, null);
            }

            File.Delete(final);
        }

        bool resumed = false;
        bool freshRetryUsed = false;
        int interruptions = 0;
        while (true)
        {
            long offset = File.Exists(partial) ? new FileInfo(partial).Length : 0;
            if (file.Size is long expected && offset > expected)
            {
                File.Delete(partial);
                offset = 0;
            }

            DownloadState state = new();
            string? problem = null;
            try
            {
                if (file.Size is null || offset < file.Size || !File.Exists(partial))
                {
                    problem = await DownloadAsync(store, file, partial, offset, state, cancellationToken);
                }
                else
                {
                    state.Continued = true;
                }
            }
            catch (BlobNotFoundException ex)
            {
                return (Result.Failed, "CAC010", ex.Message);
            }
            catch (StoreException ex)
            {
                return (Result.Failed, "CAC013", ex.Message);
            }
            catch (Exception ex) when (IsTransient(ex, cancellationToken))
            {
                problem = ex.Message;
            }

            resumed |= state.Continued;
            if (problem is not null)
            {
                if (problem.Length == 0 || interruptions >= options.Retries)
                {
                    return problem.Length == 0
                        ? (Result.Failed, "CAC013", "the download is longer than the size in the manifest; the partial file was deleted")
                        : (Result.Failed, "CAC012", FormattableString.Invariant($"the download was interrupted ({problem}); the partial file is kept and the next run continues it"));
                }

                interruptions++;
                await Task.Delay(TimeSpan.FromTicks(options.RetryDelay.Ticks << (interruptions - 1)), cancellationToken);
                continue;
            }

            string actual = await Sha256Hex.OfFileAsync(partial, cancellationToken);
            if (string.Equals(actual, file.Sha256, StringComparison.Ordinal))
            {
                File.Move(partial, final, overwrite: true);
                return (resumed ? Result.Resumed : Result.Downloaded, null, null);
            }

            // Never keep a file whose hash is wrong (FR-TST-041). A partial file that was continued may have been
            // damaged before, so such a download is repeated once from the start.
            File.Delete(partial);
            if (state.Continued && !freshRetryUsed)
            {
                freshRetryUsed = true;
                resumed = false;
                continue;
            }

            return (Result.Failed, "CAC011", FormattableString.Invariant($"the hash of the download is {actual}, not the one of the manifest; the file was deleted"));
        }
    }

    /// <summary>Downloads from an offset into the partial file.</summary>
    /// <returns>
    /// <see langword="null"/> when the blob was read to its end; a message when the stream ended before the size
    /// of the manifest; an empty string when the data exceeds that size (the partial file is deleted).
    /// </returns>
    private static async Task<string?> DownloadAsync(ICorpusStore store, CorpusFile file, string partial, long offset, DownloadState state, CancellationToken cancellationToken)
    {
        await using BlobRead blob = await store.OpenReadAsync(file.Sha256, offset, cancellationToken);
        FileMode mode;
        if (blob.StartOffset == 0)
        {
            mode = FileMode.Create;
        }
        else if (blob.StartOffset == offset)
        {
            mode = FileMode.Append;
            state.Continued = true;
        }
        else
        {
            throw new StoreException(FormattableString.Invariant($"the store started at {blob.StartOffset} but {offset} was requested"));
        }

        long position = blob.StartOffset;
        await using (FileStream destination = new(partial, mode, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
        {
            byte[] buffer = new byte[BufferSize];
            int read;
            while ((read = await blob.Content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                position += read;
                if (file.Size is long expected && position > expected)
                {
                    break;
                }

                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        if (file.Size is long size)
        {
            if (position > size)
            {
                File.Delete(partial);
                return string.Empty;
            }

            if (position < size)
            {
                return FormattableString.Invariant($"the stream ended after {position} of {size} bytes");
            }
        }

        return null;
    }

    private sealed class DownloadState
    {
        /// <summary>Gets or sets a value that tells whether the attempt continued a partial file.</summary>
        public bool Continued { get; set; }
    }

    private static bool IsTransient(Exception ex, CancellationToken cancellationToken)
    {
        return ex switch
        {
            HttpRequestException http => http.StatusCode is null or >= System.Net.HttpStatusCode.InternalServerError or System.Net.HttpStatusCode.RequestTimeout or System.Net.HttpStatusCode.TooManyRequests,
            IOException => true,
            TimeoutException => true,
            OperationCanceledException => !cancellationToken.IsCancellationRequested,
            _ => false,
        };
    }
}

/// <summary>The outcome of re-hashing the cache.</summary>
/// <param name="Total">The files the manifests ask for.</param>
/// <param name="Verified">The files in the cache with the right hash.</param>
/// <param name="Missing">The files that are not in the cache.</param>
/// <param name="Corrupt">The files whose content does not hash to the manifest value.</param>
/// <param name="Findings">One finding per missing or corrupt file, plus the manifest findings.</param>
internal sealed record VerifyReport(int Total, int Verified, int Missing, int Corrupt, IReadOnlyList<Finding> Findings);

/// <summary>
/// <c>powersharp-corpus verify</c> (FR-TST-041): re-hashes the cache against the manifests. It deletes nothing;
/// <c>fetch</c> replaces a corrupt file.
/// </summary>
/// <remarks>Finding codes: CAC001 a file is not in the cache; CAC002 a file in the cache does not hash to the manifest value.</remarks>
internal static class CacheVerifier
{
    /// <summary>Verifies the cache.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <param name="jobs">The number of files hashed at the same time.</param>
    /// <param name="presentOnly">Whether a file that is not in the cache is accepted, for a cache that holds a subset.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The report, in deterministic order.</returns>
    public static async Task<VerifyReport> RunAsync(CorpusLayout layout, int jobs, bool presentOnly, CancellationToken cancellationToken)
    {
        FindingBag findings = new();
        IReadOnlyList<CorpusFile> files = CorpusFiles.Read(layout, findings);
        var cache = CorpusCache.Of(layout);
        string?[] actual = new string?[files.Count];
        ParallelOptions parallel = new() { MaxDegreeOfParallelism = Math.Clamp(jobs, 1, FetchOptions.MaxJobs), CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(Enumerable.Range(0, files.Count), parallel, async (i, token) =>
        {
            string path = cache.PathOf(files[i].Sha256);
            actual[i] = File.Exists(path) ? await Sha256Hex.OfFileAsync(path, token) : null;
        });

        int verified = 0;
        int missing = 0;
        int corrupt = 0;
        for (int i = 0; i < files.Count; i++)
        {
            CorpusFile file = files[i];
            if (actual[i] is null)
            {
                missing++;
                if (!presentOnly)
                {
                    findings.Add("CAC001", file.ManifestFile, file.Line, FormattableString.Invariant($"{file.Id} ({file.Sha256}): not in the cache; run 'fetch'"));
                }
            }
            else if (!string.Equals(actual[i], file.Sha256, StringComparison.Ordinal))
            {
                corrupt++;
                findings.Add("CAC002", file.ManifestFile, file.Line, FormattableString.Invariant($"{file.Id} ({file.Sha256}): the cached file hashes to {actual[i]}; run 'fetch' to replace it"));
            }
            else
            {
                verified++;
            }
        }

        return new VerifyReport(files.Count, verified, missing, corrupt, findings.Sorted());
    }
}

/// <summary>The options of <c>fetch</c> and <c>verify</c>, collected while the command line is parsed.</summary>
internal sealed class StoreOptions
{
    /// <summary>Gets the <c>--store</c> value.</summary>
    public string? Store { get; private set; }

    /// <summary>Gets the <c>--jobs</c> value.</summary>
    public int? Jobs { get; private set; }

    /// <summary>Gets a value that tells whether <c>--present-only</c> was given.</summary>
    public bool PresentOnly { get; private set; }

    /// <summary>Takes an option of <c>fetch</c> and <c>verify</c> from the arguments.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="index">The index of the option; it is moved to the last argument that was used.</param>
    /// <returns>A message when the option is wrong; otherwise <see langword="null"/>.</returns>
    public string? Take(IReadOnlyList<string> args, ref int index)
    {
        string option = args[index];
        if (option == "--present-only")
        {
            PresentOnly = true;
            return null;
        }

        if (index + 1 >= args.Count)
        {
            return FormattableString.Invariant($"{option} needs a value");
        }

        string value = args[++index];
        if (option == "--store")
        {
            Store = value;
            return null;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int jobs) || jobs < 1 || jobs > FetchOptions.MaxJobs)
        {
            return FormattableString.Invariant($"--jobs needs a number from 1 to {FetchOptions.MaxJobs}");
        }

        Jobs = jobs;
        return null;
    }
}

/// <summary>The commands <c>fetch</c> and <c>verify</c>.</summary>
internal static class StoreCommands
{
    /// <summary>The variable that sets the number of parallel downloads (default 8).</summary>
    public const string JobsVariable = "POWERSHARP_CORPUS_JOBS";

    /// <summary>Runs <c>fetch</c> or <c>verify</c>.</summary>
    /// <param name="command"><c>fetch</c> or <c>verify</c>.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="environment">Looks up an environment variable; <see langword="null"/> reads the process environment.</param>
    /// <returns>The exit code (<see cref="Cli.Success"/>, <see cref="Cli.ValidationFailed"/> or <see cref="Cli.UsageError"/>).</returns>
    public static int Run(string command, CorpusLayout layout, StoreOptions options, TextWriter output, TextWriter error, Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        int jobs = options.Jobs ?? JobsFrom(environment(JobsVariable));
        try
        {
            return command == "verify" ? Verify(layout, options, output, jobs) : Fetch(layout, options, output, jobs, environment);
        }
        catch (StoreException ex)
        {
            error.WriteLine(ex.Message);
            return Cli.UsageError;
        }
    }

    private static int Verify(CorpusLayout layout, StoreOptions options, TextWriter output, int jobs)
    {
        VerifyReport report = CacheVerifier.RunAsync(layout, jobs, options.PresentOnly, CancellationToken.None).GetAwaiter().GetResult();
        WriteFindings(output, report.Findings);
        string accepted = options.PresentOnly ? " (accepted)" : string.Empty;
        output.WriteLine(FormattableString.Invariant($"corpus verify: {report.Total} files, {report.Verified} verified, {report.Missing} missing{accepted}, {report.Corrupt} corrupt, {report.Findings.Count} errors."));
        return report.Findings.Count == 0 ? Cli.Success : Cli.ValidationFailed;
    }

    private static int Fetch(CorpusLayout layout, StoreOptions options, TextWriter output, int jobs, Func<string, string?> environment)
    {
        using ICorpusStore store = StoreFactory.Create(options.Store, environment);
        FetchOptions fetchOptions = FetchOptions.Default with { Jobs = jobs };
        FetchReport report = Fetcher.RunAsync(layout, store, fetchOptions, CancellationToken.None).GetAwaiter().GetResult();
        WriteFindings(output, report.Findings);
        output.WriteLine(FormattableString.Invariant($"corpus fetch: {report.Total} files, {report.Downloaded} downloaded ({report.Resumed} resumed), {report.Cached} already in the cache, {report.Findings.Count} errors."));
        return report.Findings.Count == 0 ? Cli.Success : Cli.ValidationFailed;
    }

    private static void WriteFindings(TextWriter output, IReadOnlyList<Finding> findings)
    {
        foreach (Finding finding in findings)
        {
            output.WriteLine(finding.ToString());
        }
    }

    private static int JobsFrom(string? value)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int jobs) && jobs >= 1
            ? Math.Min(jobs, FetchOptions.MaxJobs)
            : FetchOptions.DefaultJobs;
    }
}
