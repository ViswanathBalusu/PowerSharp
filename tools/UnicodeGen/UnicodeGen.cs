#!/usr/bin/env dotnet
// UnicodeGen: the Unicode data generator of the repository (spec 12 section 6.3, FR-LYT-100).
//
//   dotnet run tools/UnicodeGen/UnicodeGen.cs -- <command> [options]
//
// Commands (T12.07.01, the input pipeline):
//   fetch   Download the UCD files of chapter 12 section 6.3 into eng/unicode/<version>/ and check them against the
//           SHA-256 values of eng/unicode/versions.json. Files that are present and match are not downloaded again.
//           A version that is not pinned yet needs --pin: the tool then records the URL and SHA-256 of every file it
//           fetched. Hashes that are already pinned are never rewritten; a download that does not match fails.
//   verify  Check the SHA-256 of every file and that every file of the catalog is pinned (no parsing).
//   parse   Verify, parse every file into property maps, cross-check the maps and print counts per property.
//           Hash verification happens on every run of parse: a mismatch is an error and nothing is parsed.
//   generate  (T12.07.02, T12.07.03, T12.07.04) Parse like parse, pack the properties of chapter 12 section 6.3 into
//           multi-stage tries (TrieBuilder.cs, UnicodeTableGenerator.cs) and write them as C# sources: the full set to
//           src/PowerSharp.Text/Unicode/Generated/, the core subset to src/PowerSharp.Primitives/Unicode/Generated/, and the
//           expected values of the core sample to tests/PowerSharp.Primitives.Tests/Unicode/CoreUnicodeSample.g.cs, and (T12.04.02) the
//           OpenType language system tags of eng/opentype/ to src/PowerSharp.Text/Shaping/LanguageSystemTags.g.cs, and (T12.08.03)
//           the Indic shaper's character classes to src/PowerSharp.Text/Shaping/Shapers/Indic/IndicCategories.g.cs, and (T12.08.06)
//           the Universal Shaping Engine's overridden classes to src/PowerSharp.Text/Shaping/Shapers/Use/UseCategories.g.cs. Files whose
//           content is unchanged are not rewritten and stale *.g.cs files of the two folders are removed. Fails when a set
//           exceeds its NFR-LYT-011 budget.
//           --check writes nothing and exits 1 when the committed files differ from a regeneration (CI).
//   help    This text.
//
// Options:
//   --version <v>   Unicode version such as 17.0.0 (default: "current" of eng/unicode/versions.json)
//   --pin           (fetch) allow downloading a version or files that versions.json does not list yet and record them
//   --refresh       (fetch) download again even when a file with the pinned hash is present
//   --current       (fetch --pin) make the version the default of versions.json
//   --check         (generate) compare instead of writing
//   --root <dir>    repository root (default: the nearest ancestor of the current directory or of this file that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 hash mismatch, failed download, malformed UCD data or inconsistent maps, 2 usage or input error.
// This is a repository tool, not library code: only the fetch command uses the network, and only to www.unicode.org.

//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include UcdParsers.cs
#:include UcdManifest.cs
#:include TrieBuilder.cs
#:include UnicodeTableGenerator.cs
#:include OpenTypeTagsGen.cs
#:include IndicCategoriesGen.cs
#:include UseCategoriesGen.cs
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.UnicodeGen;

return await UnicodeGenTool.RunAsync(args, Console.Out, Console.Error, UnicodeGenTool.ScriptPath()).ConfigureAwait(false);

/// <summary>Command line of UnicodeGen.</summary>
internal sealed record UnicodeGenOptions(string Command, string? Version, bool Pin, bool Refresh, bool MakeCurrent, string? Root, bool Check = false);

/// <summary>The command line tool.</summary>
internal static class UnicodeGenTool
{
    private const int Success = 0;
    private const int Failed = 1;
    private const int UsageError = 2;

    private static readonly Regex s_noticeYears = new(@"Copyright ©\s*(?<first>\d{4})-(?<last>\d{4}) Unicode, Inc\.", RegexOptions.CultureInvariant);

    /// <summary>Returns the path of this source file (resolved at compile time), used to find the repository when run from elsewhere.</summary>
    /// <param name="path">Filled in by the compiler.</param>
    /// <returns>The source path.</returns>
    public static string ScriptPath([CallerFilePath] string path = "")
    {
        return path;
    }

    /// <summary>Runs the tool.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="scriptPath">Path of this source file.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error, string scriptPath)
    {
        UnicodeGenOptions? options = ParseOptions(args, error);
        if (options is null)
        {
            return UsageError;
        }

        if (options.Command == "help")
        {
            output.WriteLine("Usage: dotnet run tools/UnicodeGen/UnicodeGen.cs -- <fetch|verify|parse|generate|help> [--version <v>] [--pin] [--refresh] [--current] [--check] [--root <dir>]");
            output.WriteLine("See the header of tools/UnicodeGen/UnicodeGen.cs and eng/unicode/README.md.");
            return Success;
        }

        string? root = options.Root is null ? FindRoot(Directory.GetCurrentDirectory(), scriptPath) : Path.GetFullPath(options.Root);
        if (root is null || !File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            error.WriteLine("UnicodeGen: repository root not found (use --root)");
            return UsageError;
        }

        string manifestPath = Path.Combine(root, "eng", "unicode", "versions.json");
        UcdManifest? manifest;
        try
        {
            manifest = File.Exists(manifestPath) ? UcdManifest.Parse(File.ReadAllText(manifestPath, Encoding.UTF8)) : null;
        }
        catch (InvalidDataException ex)
        {
            error.WriteLine("UnicodeGen: " + ex.Message);
            return UsageError;
        }

        string? version = options.Version ?? manifest?.Current;
        if (version is null)
        {
            error.WriteLine("UnicodeGen: eng/unicode/versions.json does not exist; name a version with --version and add --pin to create it");
            return UsageError;
        }

        if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+$", RegexOptions.CultureInvariant))
        {
            error.WriteLine("UnicodeGen: the version must look like 17.0.0");
            return UsageError;
        }

        string directory = Path.Combine(root, "eng", "unicode", version);
        if (options.Command == "fetch")
        {
            return await FetchAsync(options, manifest, manifestPath, version, directory, output, error).ConfigureAwait(false);
        }

        UcdVersionEntry? entry = manifest?.Find(version);
        if (entry is null)
        {
            error.WriteLine($"UnicodeGen: Unicode {version} is not pinned in eng/unicode/versions.json (run fetch --pin)");
            return UsageError;
        }

        return options.Command switch
        {
            "verify" => Verify(entry, directory, output, error),
            "generate" => Generate(entry, directory, root, options.Check, output, error),
            _ => Parse(entry, directory, root, output, error),
        };
    }

    private static int Verify(UcdVersionEntry entry, string directory, TextWriter output, TextWriter error)
    {
        List<string> problems = UcdVerifier.Verify(directory, entry);
        if (problems.Count > 0)
        {
            error.WriteLine($"UnicodeGen: the UCD files of {entry.Version} do not match eng/unicode/versions.json:");
            foreach (string problem in problems)
            {
                error.WriteLine("  " + problem);
            }

            return Failed;
        }

        output.WriteLine(Invariant($"UnicodeGen: {entry.Files.Count} files of Unicode {entry.Version} match their pinned SHA-256."));
        return Success;
    }

    private static int Parse(UcdVersionEntry entry, string directory, string root, TextWriter output, TextWriter error)
    {
        UcdDataSet? data = Load(entry, directory, error);
        if (data is null)
        {
            return Failed;
        }

        foreach (string line in data.Summary())
        {
            output.WriteLine(line);
        }

        if (!IsConsistent(data, root, error))
        {
            return Failed;
        }

        output.WriteLine("UnicodeGen: all files parsed, hashes verified, maps cross-checked.");
        return Success;
    }

    private static UcdDataSet? Load(UcdVersionEntry entry, string directory, TextWriter error)
    {
        try
        {
            return UcdDataSet.Load(directory, entry);
        }
        catch (UcdVerificationException ex)
        {
            error.WriteLine("UnicodeGen: " + ex.Message);
            return null;
        }
        catch (Exception ex) when (ex is InvalidDataException or UcdFormatException)
        {
            error.WriteLine("UnicodeGen: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Builds the tables and writes them, or with <paramref name="check"/> compares them with the files on disk. Files
    /// whose content does not change are not rewritten; *.g.cs files of the output folder that the generator no longer
    /// produces are removed (or, with check, reported).
    /// </summary>
    private static int Generate(UcdVersionEntry entry, string directory, string root, bool check, TextWriter output, TextWriter error)
    {
        UcdDataSet? data = Load(entry, directory, error);
        if (data is null || !IsConsistent(data, root, error))
        {
            return Failed;
        }

        List<UnicodeTableSet> sets;
        List<GeneratedFile> files = [];
        try
        {
            UnicodeTableSet text = UnicodeTableGenerator.BuildTextTables(data);
            UnicodeTableSet core = UnicodeTableGenerator.BuildCoreTables(data);
            sets = [text, core];
            foreach (UnicodeTableSet set in sets)
            {
                files.AddRange(UnicodeTableGenerator.Emit(set));
            }

            files.Add(UnicodeTableGenerator.EmitCoreSample(data, core));
            files.Add(EmitLanguageSystemTags(root));
            files.Add(EmitIndicCategories(data, root));
            files.Add(UseCategoriesGenerator.Generate(data, root));
        }
        catch (InvalidDataException ex)
        {
            error.WriteLine("UnicodeGen: " + ex.Message);
            return Failed;
        }

        foreach (UnicodeTableSet set in sets)
        {
            foreach (string line in set.SizeReport())
            {
                output.WriteLine(line);
            }

            if (set.SizeInBytes > set.BudgetBytes)
            {
                error.WriteLine(Invariant($"UnicodeGen: the tables of {set.Namespace} take {set.SizeInBytes} bytes, more than the {set.BudgetBytes} bytes NFR-LYT-011 allows"));
                return Failed;
            }
        }

        HashSet<string> expected = new(files.Select(f => f.RelativePath), StringComparer.OrdinalIgnoreCase);
        List<string> stale = [];
        foreach (UnicodeTableSet set in sets)
        {
            string outputDirectory = Path.Combine(root, set.OutputDirectory.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(outputDirectory))
            {
                stale.AddRange(Directory.GetFiles(outputDirectory, "*.g.cs").Where(p => !expected.Contains(Path.GetRelativePath(root, p).Replace(Path.DirectorySeparatorChar, '/'))));
            }
        }

        stale.Sort(StringComparer.Ordinal);
        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        int changed = 0;
        foreach (GeneratedFile file in files)
        {
            string path = Path.Combine(root, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            string? current = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).ReplaceLineEndings("\n") : null;
            if (current == file.Content)
            {
                continue;
            }

            changed++;
            if (check)
            {
                error.WriteLine($"UnicodeGen: {file.RelativePath} {(current is null ? "is missing" : "differs from a regeneration")}");
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file.Content, utf8);
                output.WriteLine($"wrote    {file.RelativePath}");
            }
        }

        foreach (string path in stale)
        {
            string relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
            if (check)
            {
                error.WriteLine($"UnicodeGen: {relative} is not produced by the generator any more");
            }
            else
            {
                File.Delete(path);
                output.WriteLine($"removed  {relative}");
            }
        }

        if (check)
        {
            if (changed + stale.Count > 0)
            {
                error.WriteLine("UnicodeGen: the committed Unicode tables are not what the generator produces; run 'dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate' and commit the result.");
                return Failed;
            }

            output.WriteLine(Invariant($"UnicodeGen: the {files.Count} generated files are up to date."));
            return Success;
        }

        output.WriteLine(Invariant($"UnicodeGen: {files.Count} files generated, {changed} written, {stale.Count} removed."));
        return Success;
    }

    /// <summary>
    /// Builds the OpenType language system tag table (T12.04.02, FR-LYT-144) from the committed registry extract and ISO 639 relations
    /// of eng/opentype/; it is written and checked together with the Unicode tables.
    /// </summary>
    private static GeneratedFile EmitLanguageSystemTags(string root)
    {
        string Read(string relativePath)
        {
            string path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : throw new InvalidDataException(relativePath + " does not exist");
        }

        List<LanguageSystemRow> registry = OpenTypeTagsGenerator.ParseRegistry(Read(OpenTypeTagsGenerator.RegistryPath));
        Iso639Relations iso = OpenTypeTagsGenerator.ParseIso639(Read(OpenTypeTagsGenerator.Iso639Path));
        return OpenTypeTagsGenerator.Emit(OpenTypeTagsGenerator.BuildMap(registry, iso), registry);
    }

    /// <summary>
    /// Builds the character classes of the Indic shaper (T12.08.03, FR-LYT-173) from the parsed UCD and the reordering class tables of
    /// eng/opentype/indic-reordering.tsv; they are written and checked together with the Unicode tables.
    /// </summary>
    private static GeneratedFile EmitIndicCategories(UcdDataSet data, string root)
    {
        string path = Path.Combine(root, IndicCategoriesGenerator.ReorderingPath.Replace('/', Path.DirectorySeparatorChar));
        string text = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : throw new InvalidDataException(IndicCategoriesGenerator.ReorderingPath + " does not exist");
        return IndicCategoriesGenerator.Emit(IndicCategoriesGenerator.Build(data, IndicCategoriesGenerator.ParseReordering(text)), data.Version);
    }

    private static bool IsConsistent(UcdDataSet data, string root, TextWriter error)
    {
        List<string> problems = data.CrossCheck();
        string? noticeProblem = CheckNoticeYear(data, root);
        if (noticeProblem is not null)
        {
            problems.Add(noticeProblem);
        }

        if (problems.Count > 0)
        {
            error.WriteLine("UnicodeGen: the UCD data is inconsistent:");
            foreach (string problem in problems.Take(50))
            {
                error.WriteLine("  " + problem);
            }

            return false;
        }

        return true;
    }

    /// <summary>THIRD-PARTY-NOTICES.md names the copyright years of the Unicode data; they follow the files in use.</summary>
    private static string? CheckNoticeYear(UcdDataSet data, string root)
    {
        string path = Path.Combine(root, "THIRD-PARTY-NOTICES.md");
        int? newest = data.Headers.Values.Max(h => h.CopyrightYear);
        if (!File.Exists(path) || newest is null)
        {
            return null;
        }

        Match match = s_noticeYears.Match(File.ReadAllText(path, Encoding.UTF8));
        if (!match.Success)
        {
            return "THIRD-PARTY-NOTICES.md has no 'Copyright © 1991-YYYY Unicode, Inc.' line";
        }

        int noticeYear = int.Parse(match.Groups["last"].Value, NumberStyles.None, CultureInfo.InvariantCulture);
        return noticeYear == newest
            ? null
            : Invariant($"THIRD-PARTY-NOTICES.md says Copyright 1991-{noticeYear} but the newest data file header says {newest}; correct the notice");
    }

    private static async Task<int> FetchAsync(UnicodeGenOptions options, UcdManifest? manifest, string manifestPath, string version, string directory, TextWriter output, TextWriter error)
    {
        UcdVersionEntry? pinnedVersion = manifest?.Find(version);
        if (pinnedVersion is null && !options.Pin)
        {
            error.WriteLine($"UnicodeGen: Unicode {version} is not pinned in eng/unicode/versions.json; add --pin to download it and record the SHA-256 of every file");
            return UsageError;
        }

        Directory.CreateDirectory(directory);
        using HttpClient client = new() { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PowerSharp-UnicodeGen/1.0");

        List<UcdFileEntry> entries = [];
        bool pinnedSomething = false;
        int failures = 0;
        foreach (UcdFileSpec spec in UcdCatalog.Files)
        {
            UcdFileEntry? pinned = pinnedVersion?.Files.FirstOrDefault(f => f.Name == spec.Name);
            string path = Path.Combine(directory, spec.Name);
            if (pinned is not null)
            {
                entries.Add(pinned);
                if (!options.Refresh && File.Exists(path) && UcdVerifier.ComputeSha256(path) == pinned.Sha256)
                {
                    output.WriteLine($"ok       {spec.Name}");
                    continue;
                }
            }
            else if (!options.Pin)
            {
                error.WriteLine($"UnicodeGen: {spec.Name} is not pinned for {version}; add --pin to download it and record its SHA-256");
                failures++;
                continue;
            }

            string url = pinned?.Url ?? UcdCatalog.UrlFor(version, spec);
            string temporary = path + ".download";
            string? downloadError = await DownloadAsync(client, url, temporary).ConfigureAwait(false);
            if (downloadError is not null)
            {
                error.WriteLine($"UnicodeGen: {spec.Name}: {downloadError}");
                failures++;
                TryDelete(temporary);
                continue;
            }

            string hash = UcdVerifier.ComputeSha256(temporary);
            if (pinned is not null && hash != pinned.Sha256)
            {
                error.WriteLine($"UnicodeGen: {spec.Name}: SHA-256 mismatch, versions.json pins {pinned.Sha256} but {url} gave {hash}; the file was not replaced");
                failures++;
                TryDelete(temporary);
                continue;
            }

            File.Move(temporary, path, overwrite: true);
            if (pinned is null)
            {
                entries.Add(new UcdFileEntry(spec.Name, url, hash));
                pinnedSomething = true;
                output.WriteLine($"pinned   {spec.Name}  {hash}");
            }
            else
            {
                output.WriteLine($"fetched  {spec.Name}");
            }
        }

        if (pinnedSomething || (options.MakeCurrent && options.Pin && manifest is not null && manifest.Current != version && failures == 0))
        {
            // Files of the pinned version that the catalog no longer lists stay in the manifest.
            IEnumerable<UcdFileEntry> others = pinnedVersion?.Files.Where(f => entries.All(e => e.Name != f.Name)) ?? [];
            UcdVersionEntry updated = new(version, [.. entries, .. others]);
            UcdManifest result = manifest is null ? new UcdManifest(version, [updated]) : manifest.With(updated);
            if (options.MakeCurrent && options.Pin)
            {
                result = result.WithCurrent(version);
            }

            File.WriteAllText(manifestPath, result.ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            output.WriteLine($"UnicodeGen: recorded {entries.Count} files of Unicode {version} in eng/unicode/versions.json.");
        }

        return failures == 0 ? Success : Failed;
    }

    private static async Task<string?> DownloadAsync(HttpClient client, string url, string temporaryPath)
    {
        try
        {
            using HttpResponseMessage response = await client.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return Invariant($"HTTP {(int)response.StatusCode} for {url}");
            }

            if (!string.Equals(response.RequestMessage?.RequestUri?.Host, UcdCatalog.Host, StringComparison.Ordinal))
            {
                return $"{url} redirected away from {UcdCatalog.Host}";
            }

            await using Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            await using FileStream target = File.Create(temporaryPath);
            await source.CopyToAsync(target).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            return $"download of {url} failed: {ex.Message}";
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // A leftover .download file is harmless and ignored by git.
        }
    }

    private static UnicodeGenOptions? ParseOptions(string[] args, TextWriter error)
    {
        string? command = null;
        string? version = null;
        string? root = null;
        bool pin = false;
        bool refresh = false;
        bool makeCurrent = false;
        bool check = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--pin":
                    pin = true;
                    break;
                case "--refresh":
                    refresh = true;
                    break;
                case "--current":
                    makeCurrent = true;
                    break;
                case "--check":
                    check = true;
                    break;
                case "--version" or "--root":
                    if (i + 1 >= args.Length)
                    {
                        error.WriteLine($"UnicodeGen: {args[i]} needs a value");
                        return null;
                    }

                    if (args[i] == "--version")
                    {
                        version = args[++i];
                    }
                    else
                    {
                        root = args[++i];
                    }

                    break;
                case "-h" or "--help":
                    command = "help";
                    break;
                default:
                    if (args[i].StartsWith('-') || command is not null)
                    {
                        error.WriteLine($"UnicodeGen: unknown argument '{args[i]}'");
                        return null;
                    }

                    command = args[i];
                    break;
            }
        }

        if (command is not ("fetch" or "verify" or "parse" or "generate" or "help"))
        {
            error.WriteLine("UnicodeGen: name a command: fetch, verify, parse, generate or help");
            return null;
        }

        if (check && command != "generate")
        {
            error.WriteLine("UnicodeGen: --check belongs to the generate command");
            return null;
        }

        return new UnicodeGenOptions(command, version, pin, refresh, makeCurrent, root, check);
    }

    private static string? FindRoot(string startDirectory, string scriptPath)
    {
        foreach (string start in new[] { startDirectory, Path.GetDirectoryName(scriptPath) ?? string.Empty })
        {
            DirectoryInfo? directory = start.Length == 0 ? null : new DirectoryInfo(start);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    private static string Invariant(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }
}
