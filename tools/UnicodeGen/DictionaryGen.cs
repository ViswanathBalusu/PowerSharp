#!/usr/bin/env dotnet
// DictionaryGen: the word list generator of the repository (spec 12 section 6.9.1, FR-LYT-116, T12.08.08).
//
//   dotnet run tools/UnicodeGen/DictionaryGen.cs -- <command> [options]
//
// It turns the dictionaries of ICU that segment Thai, Lao, Khmer and Myanmar text into the compact tries that
// src/PowerSharp.Text/Unicode/LineBreaking/WordList.cs reads, one embedded file per script.
//
// Commands:
//   fetch     Download the word lists named in eng/dictionaries/versions.json (and the ICU license text) into
//             eng/dictionaries/<version>/ and check them against the SHA-256 values of the manifest. Files that are present
//             and match are not downloaded again. A download that does not match is rejected.
//   verify    Check the SHA-256 of every file against the manifest.
//   generate  Verify, read the words of every list, build the tries (WordListBuilder.cs, compiled from the library
//             sources) and write src/PowerSharp.Text/Unicode/LineBreaking/Data/<name>.wlist. Files whose content is
//             unchanged are not rewritten. --check writes nothing and exits 1 when a committed file differs from a
//             regeneration (CI).
//   help      This text.
//
// Options:
//   --root <dir>   repository root (default: the nearest ancestor of the current directory or of this file that holds PowerSharp.slnx)
//   --check        (generate) compare instead of writing
//
// Exit codes: 0 success, 1 hash mismatch, failed download, a word list that does not fit the format or a stale file, 2 usage
// or input error. This is a repository tool, not library code: only the fetch command uses the network, and only to
// https://raw.githubusercontent.com/unicode-org/icu/, the official repository of ICU.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include ../../src/PowerSharp.Text/Unicode/LineBreaking/WordListBuilder.cs
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Text.Unicode;

return await DictionaryGenTool.RunAsync(args, Console.Out, Console.Error, DictionaryGenTool.ScriptPath()).ConfigureAwait(false);

/// <summary>One file of the manifest.</summary>
internal sealed record DictionaryFile(string Name, string Url, string Sha256, string? Script, string? Output, int? Words);

/// <summary>The manifest eng/dictionaries/versions.json.</summary>
internal sealed record DictionaryManifest(string Version, string Source, string License, IReadOnlyList<DictionaryFile> Files);

/// <summary>The command line tool.</summary>
internal static class DictionaryGenTool
{
    private const int Success = 0;
    private const int Failed = 1;
    private const int UsageError = 2;
    private const string AllowedUrlPrefix = "https://raw.githubusercontent.com/unicode-org/icu/";
    private const string OutputDirectory = "src/PowerSharp.Text/Unicode/LineBreaking/Data";

    /// <summary>The scripts of the manifest and their value in <c>SegmentationScript</c>; the library tests check that a generated file has the script of its entry.</summary>
    private static readonly Dictionary<string, byte> s_scripts = new(StringComparer.Ordinal)
    {
        ["Thai"] = 0,
        ["Lao"] = 1,
        ["Khmer"] = 2,
        ["Myanmar"] = 3,
    };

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
        string command = args.Length > 0 ? args[0] : "help";
        string? rootOption = null;
        bool check = false;
        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when index + 1 < args.Length:
                    rootOption = args[++index];
                    break;
                default:
                    error.WriteLine("DictionaryGen: unknown option " + args[index]);
                    return UsageError;
            }
        }

        if (command is "help" or "--help" or "-h")
        {
            output.WriteLine("Usage: dotnet run tools/UnicodeGen/DictionaryGen.cs -- <fetch|verify|generate|help> [--check] [--root <dir>]");
            output.WriteLine("See the header of tools/UnicodeGen/DictionaryGen.cs.");
            return Success;
        }

        if (command is not ("fetch" or "verify" or "generate"))
        {
            error.WriteLine("DictionaryGen: unknown command " + command);
            return UsageError;
        }

        string? root = rootOption is null ? FindRoot(Directory.GetCurrentDirectory(), scriptPath) : Path.GetFullPath(rootOption);
        if (root is null || !File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            error.WriteLine("DictionaryGen: repository root not found (use --root)");
            return UsageError;
        }

        DictionaryManifest manifest;
        try
        {
            manifest = ReadManifest(Path.Combine(root, "eng", "dictionaries", "versions.json"));
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
        {
            error.WriteLine("DictionaryGen: eng/dictionaries/versions.json: " + ex.Message);
            return UsageError;
        }

        string directory = Path.Combine(root, "eng", "dictionaries", manifest.Version);
        switch (command)
        {
            case "fetch":
                return await FetchAsync(manifest, directory, output, error).ConfigureAwait(false);
            case "verify":
                return Verify(manifest, directory, output, error);
            default:
                return Generate(manifest, directory, root, check, output, error);
        }
    }

    private static string? FindRoot(string start, string scriptPath)
    {
        foreach (string origin in new[] { start, Path.GetDirectoryName(scriptPath) ?? start })
        {
            for (DirectoryInfo? directory = new(origin); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
                {
                    return directory.FullName;
                }
            }
        }

        return null;
    }

    private static DictionaryManifest ReadManifest(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
        JsonElement rootElement = document.RootElement;
        if (rootElement.GetProperty("schemaVersion").GetInt32() != 1)
        {
            throw new InvalidDataException("schemaVersion is not 1");
        }

        List<DictionaryFile> files = [];
        foreach (JsonElement element in rootElement.GetProperty("files").EnumerateArray())
        {
            string name = element.GetProperty("name").GetString() ?? throw new InvalidDataException("a file has no name");
            string url = element.GetProperty("url").GetString() ?? throw new InvalidDataException(name + " has no url");
            if (!url.StartsWith(AllowedUrlPrefix, StringComparison.Ordinal))
            {
                throw new InvalidDataException(name + ": the url must start with " + AllowedUrlPrefix);
            }

            if (name.Contains('/', StringComparison.Ordinal) || name.Contains('\\', StringComparison.Ordinal) || name.Contains("..", StringComparison.Ordinal))
            {
                throw new InvalidDataException(name + " is not a plain file name");
            }

            string sha = element.GetProperty("sha256").GetString() ?? throw new InvalidDataException(name + " has no sha256");
            string? script = element.TryGetProperty("script", out JsonElement s) ? s.GetString() : null;
            string? outputName = element.TryGetProperty("output", out JsonElement o) ? o.GetString() : null;
            int? words = element.TryGetProperty("words", out JsonElement w) ? w.GetInt32() : null;
            if (script is not null && !s_scripts.ContainsKey(script))
            {
                throw new InvalidDataException(name + ": the script " + script + " is not Thai, Lao, Khmer or Myanmar");
            }

            if (script is not null && (outputName is null || outputName.Length == 0 || outputName.Any(c => !char.IsAsciiLetterLower(c))))
            {
                throw new InvalidDataException(name + ": output must be a lower-case name");
            }

            files.Add(new DictionaryFile(name, url, sha.ToLowerInvariant(), script, outputName, words));
        }

        return new DictionaryManifest(
            rootElement.GetProperty("version").GetString() ?? throw new InvalidDataException("no version"),
            rootElement.GetProperty("source").GetString() ?? string.Empty,
            rootElement.GetProperty("license").GetString() ?? string.Empty,
            files);
    }

    private static string HashOf(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static List<string> Problems(DictionaryManifest manifest, string directory)
    {
        List<string> problems = [];
        foreach (DictionaryFile file in manifest.Files)
        {
            string path = Path.Combine(directory, file.Name);
            if (!File.Exists(path))
            {
                problems.Add(file.Name + " is missing (run fetch)");
            }
            else if (HashOf(path) != file.Sha256)
            {
                problems.Add(file.Name + " does not match its pinned SHA-256");
            }
        }

        return problems;
    }

    private static int Verify(DictionaryManifest manifest, string directory, TextWriter output, TextWriter error)
    {
        List<string> problems = Problems(manifest, directory);
        if (problems.Count > 0)
        {
            error.WriteLine("DictionaryGen: the files of ICU " + manifest.Version + " do not match eng/dictionaries/versions.json:");
            foreach (string problem in problems)
            {
                error.WriteLine("  " + problem);
            }

            return Failed;
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"DictionaryGen: {manifest.Files.Count} files of ICU {manifest.Version} match their pinned SHA-256."));
        return Success;
    }

    private static async Task<int> FetchAsync(DictionaryManifest manifest, string directory, TextWriter output, TextWriter error)
    {
        Directory.CreateDirectory(directory);
        using HttpClient client = new();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PowerSharp-DictionaryGen");
        foreach (DictionaryFile file in manifest.Files)
        {
            string path = Path.Combine(directory, file.Name);
            if (File.Exists(path) && HashOf(path) == file.Sha256)
            {
                output.WriteLine("present  " + file.Name);
                continue;
            }

            byte[] data;
            try
            {
                data = await client.GetByteArrayAsync(new Uri(file.Url)).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                error.WriteLine("DictionaryGen: " + file.Url + ": " + ex.Message);
                return Failed;
            }

            if (Convert.ToHexStringLower(SHA256.HashData(data)) != file.Sha256)
            {
                error.WriteLine("DictionaryGen: the download of " + file.Name + " does not match its pinned SHA-256; the file on disk is left alone");
                return Failed;
            }

            await File.WriteAllBytesAsync(path, data).ConfigureAwait(false);
            output.WriteLine("fetched  " + file.Name);
        }

        return Success;
    }

    private static int Generate(DictionaryManifest manifest, string directory, string root, bool check, TextWriter output, TextWriter error)
    {
        List<string> problems = Problems(manifest, directory);
        if (problems.Count > 0)
        {
            error.WriteLine("DictionaryGen: the files of ICU " + manifest.Version + " do not match eng/dictionaries/versions.json:");
            foreach (string problem in problems)
            {
                error.WriteLine("  " + problem);
            }

            return Failed;
        }

        int changed = 0;
        int generated = 0;
        foreach (DictionaryFile file in manifest.Files.Where(f => f.Script is not null))
        {
            List<string> words = ReadWords(Path.Combine(directory, file.Name));
            byte[] data;
            try
            {
                data = WordListBuilder.Build(s_scripts[file.Script!], words);
            }
            catch (ArgumentException ex)
            {
                error.WriteLine("DictionaryGen: " + file.Name + ": " + ex.Message);
                return Failed;
            }

            int distinct = words.Distinct(StringComparer.Ordinal).Count();
            if (file.Words is int expected && expected != distinct)
            {
                error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"DictionaryGen: {file.Name} has {distinct} words, the manifest says {expected}"));
                return Failed;
            }

            string relative = OutputDirectory + "/" + file.Output + ".wlist";
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            byte[]? current = File.Exists(path) ? File.ReadAllBytes(path) : null;
            generated++;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{file.Script,-8} {distinct,6} words -> {data.Length,7} bytes  {relative}"));
            if (current is not null && current.AsSpan().SequenceEqual(data))
            {
                continue;
            }

            changed++;
            if (check)
            {
                error.WriteLine("DictionaryGen: " + relative + (current is null ? " is missing" : " differs from a regeneration"));
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, data);
                output.WriteLine("wrote    " + relative);
            }
        }

        if (check && changed > 0)
        {
            error.WriteLine("DictionaryGen: the committed word lists are not what the generator produces; run 'dotnet run tools/UnicodeGen/DictionaryGen.cs -- generate' and commit the result.");
            return Failed;
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"DictionaryGen: {generated} word lists generated, {changed} {(check ? "differ" : "written")}."));
        return Success;
    }

    /// <summary>
    /// Reads the words of an ICU dictionary: one word per line, UTF-8 with a byte order mark, lines that start with '#' (after white space)
    /// are comments. The words are used as they are: every word of ICU 79.1 is already in Unicode normalization form C, which the
    /// library tests check.
    /// </summary>
    private static List<string> ReadWords(string path)
    {
        List<string> words = [];
        foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
        {
            string word = line.Trim().TrimStart('\uFEFF').Trim();
            if (word.Length == 0 || word[0] == '#')
            {
                continue;
            }

            words.Add(word);
        }

        return words;
    }
}
