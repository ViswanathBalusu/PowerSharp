#!/usr/bin/env dotnet
// FillExpectations: writes the expected glyphs of the shaping expectation files with HarfBuzz, an implementation that is independent of PowerSharp (T12.22.03, TR-LYT-004).
//
//   dotnet run tools/ShapingExpectations/FillExpectations.cs -- [--all] [--root <dir>] [--hb-shape <program>] <file.tsv>...
//
// Without --all only the rows whose expectation is empty are filled. The format is described in tests/PowerSharp.Text.Tests/Shaping/Expectations/README.md. The program
// hb-shape is a tool of the developer's computer and no part of the repository, and nothing here uses the shaper of PowerSharp. The fonts are the corpus fonts of
// corpus/fonts/manifest.json, which have to be in corpus/.cache, and their hashes are checked.
//
// Exit codes: 0 success, 1 a row that cannot be shaped, 2 usage error, no hb-shape or no font. File-based apps publish with NativeAOT by default, which would restore the
// ILCompiler packages, so it is off (spec 02 section 2).
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

string? root = null;
string shaper = "hb-shape";
bool all = false;
List<string> files = [];
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--all")
    {
        all = true;
    }
    else if (args[i] is "--root" or "--hb-shape" && i + 1 < args.Length)
    {
        _ = args[i] == "--root" ? root = args[i + 1] : shaper = args[i + 1];
        i++;
    }
    else if (args[i].StartsWith('-'))
    {
        return Usage();
    }
    else
    {
        files.Add(args[i]);
    }
}

for (DirectoryInfo? directory = new(Directory.GetCurrentDirectory()); root is null && directory is not null; directory = directory.Parent)
{
    root = File.Exists(Path.Combine(directory.FullName, "corpus", "fonts", "manifest.json")) ? directory.FullName : null;
}

if (files.Count == 0 || root is null)
{
    return Usage();
}

string version;
try
{
    version = Regex.Match(Run(["--version"]), @"HarfBuzz\) ([0-9.]+)").Groups[1].Value;
}
catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
{
    Console.Error.WriteLine($"FillExpectations: {shaper} cannot be run: {exception.Message}");
    return 2;
}

Dictionary<string, string> fonts;
try
{
    fonts = FindFonts(root);
}
catch (IOException exception)
{
    Console.Error.WriteLine($"FillExpectations: {exception.Message}");
    return 2;
}

Dictionary<int, string> conjunctBreak = ReadConjunctBreak(root);
int failures = 0;
foreach (string file in files)
{
    string[] lines = File.ReadAllLines(file);
    int filled = 0;
    Parallel.For(0, lines.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
    {
        if (lines[i].Length == 0 || lines[i][0] == '#')
        {
            return;
        }

        string[] fields = lines[i].Split('\t');
        if (fields.Length != 8)
        {
            Console.Error.WriteLine($"{file}:{i + 1}: a row has 8 fields");
            Interlocked.Increment(ref failures);
            return;
        }

        if (fields[6].Length != 0 && !all)
        {
            return;
        }

        try
        {
            fields[6] = Shape(fonts[fields[0]], fields);
            lines[i] = string.Join('\t', fields);
            Interlocked.Increment(ref filled);
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Console.Error.WriteLine($"{file}:{i + 1}: {exception.Message}");
            Interlocked.Increment(ref failures);
        }
    });
    File.WriteAllText(file, string.Join('\n', lines) + "\n");
    Console.WriteLine($"{file}: {filled} rows filled by HarfBuzz {version}");
}

return failures == 0 ? 0 : 1;

string Shape(string font, string[] fields)
{
    string[] parts = [.. fields[5].Split('|').Select(static part => part.Trim())];
    (string before, string text, string after) = parts.Length == 3 ? (parts[0], parts[1], parts[2]) : (string.Empty, parts[0], string.Empty);
    List<string> arguments =
    [
        "--font-file=" + font, "--shapers=ot", "--font-funcs=ot", "--no-glyph-names", "--cluster-level=1", "--script=" + fields[1], "--language=" + (fields[2] == "-" ? "und" : fields[2]), "--direction=" + fields[3],
        "--unicodes=" + Codes(text),
    ];
    if (before.Length != 0)
    {
        arguments.Add("--unicodes-before=" + Codes(before));
    }

    if (after.Length != 0)
    {
        arguments.Add("--unicodes-after=" + Codes(after));
    }

    List<string> features = [];
    foreach (string setting in fields[4] == "-" ? [] : fields[4].Split(','))
    {
        if (setting.Contains('='))
        {
            arguments.Add("--variations=" + setting);
        }
        else
        {
            features.AddRange(setting == "-liga" ? ["-liga", "-clig", "-dlig", "-hlig"] : [setting]);
        }
    }

    if (features.Count != 0)
    {
        arguments.Add("--features=" + string.Join(',', features));
    }

    // hb-shape counts clusters in code points, the expectations in UTF-16 code units. Its own clusters follow an older idea of a grapheme cluster (every mark joins, the joiners
    // and the consonants of a conjunct do not), so it is asked for the clusters that shaping alone makes, and those are joined to the grapheme clusters of UAX #29: a glyph gets
    // the last position at or before its cluster where both have a boundary (FR-LYT-149).
    List<int> offsets = [0];
    var characters = new StringBuilder();
    foreach (string code in text.Split(' '))
    {
        int value = int.Parse(code, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        _ = characters.Append(char.ConvertFromUtf32(value));
        offsets.Add(offsets[^1] + (value > 0xFFFF ? 2 : 1));
    }

    string output = Run(arguments).Trim();
    HashSet<int> boundaries = GraphemeBoundaries(characters.ToString());
    HashSet<int> clusters = [.. Regex.Matches(output, "=([0-9]+)").Select(match => offsets[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)])];
    int[] common = [0, .. boundaries.Where(clusters.Contains).Order()];
    return Regex.Replace(output[1..^1], "=([0-9]+)", match =>
        "=" + common.Last(boundary => boundary <= offsets[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)]).ToString(CultureInfo.InvariantCulture));
}

// The text elements of .NET are the grapheme clusters of UAX #29 without its rule GB9c, which keeps the consonants of a conjunct together; that rule is applied to them here.
HashSet<int> GraphemeBoundaries(string text)
{
    HashSet<int> boundaries = [.. StringInfo.ParseCombiningCharacters(text)];
    bool afterConsonant = false;
    bool linked = false;
    for (int i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
    {
        switch (conjunctBreak.GetValueOrDefault(char.ConvertToUtf32(text, i)))
        {
            case "Consonant":
                if (afterConsonant && linked)
                {
                    boundaries.Remove(i);
                }

                (afterConsonant, linked) = (true, false);
                break;
            case "Linker":
                linked = true;
                break;
            case "Extend":
                break;
            default:
                afterConsonant = false;
                break;
        }
    }

    return boundaries;
}

// Indic_Conjunct_Break of the Unicode Character Database of the repository.
static Dictionary<int, string> ReadConjunctBreak(string root)
{
    Dictionary<int, string> values = [];
    foreach (string line in File.ReadLines(Path.Combine(root, "eng", "unicode", "17.0.0", "DerivedCoreProperties.txt")))
    {
        Match match = Regex.Match(line, "^([0-9A-F]+)(?:\\.\\.([0-9A-F]+))?\\s*; InCB; (\\w+)");
        if (match.Success)
        {
            int first = int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int last = match.Groups[2].Success ? int.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : first;
            for (int codePoint = first; codePoint <= last; codePoint++)
            {
                values[codePoint] = match.Groups[3].Value;
            }
        }
    }

    return values;
}

string Run(IEnumerable<string> arguments)
{
    using Process process = Process.Start(new ProcessStartInfo(shaper, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 })!;
    Task<string> errors = process.StandardError.ReadToEndAsync();
    string output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0 ? output : throw new InvalidOperationException(errors.Result.Trim());
}

static string Codes(string text)
{
    return string.Join(',', text.Split(' ').Select(static code => "U+" + code));
}

static Dictionary<string, string> FindFonts(string root)
{
    Dictionary<string, string> fonts = new(StringComparer.Ordinal);
    using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "corpus", "fonts", "manifest.json")));
    foreach (JsonElement font in manifest.RootElement.GetProperty("fonts").EnumerateArray())
    {
        string hash = font.GetProperty("sha256").GetString()!;
        string path = Path.Combine(root, "corpus", ".cache", hash[..2], hash);
        using FileStream stream = File.OpenRead(path);
        if (Convert.ToHexStringLower(SHA256.HashData(stream)) != hash)
        {
            throw new InvalidDataException($"{path} does not have the hash of the manifest.");
        }

        fonts.Add(Path.GetFileName(font.GetProperty("id").GetString()!), path);
    }

    return fonts;
}

static int Usage()
{
    Console.Error.WriteLine("usage: FillExpectations [--all] [--root <dir>] [--hb-shape <program>] <file.tsv>...");
    return 2;
}
