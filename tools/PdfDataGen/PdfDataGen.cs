#!/usr/bin/env dotnet
// PdfDataGen: generates the font data of the PDF import (spec 31 FR-IMP-184, FR-IMP-185, FR-IMP-194, FR-IMP-198; T31.11.02, T31.12.03).
//
//   dotnet run tools/PdfDataGen/PdfDataGen.cs -- <command> [options]
//
// Commands:
//   fetch     Download the files named in eng/adobe/versions.json into eng/adobe/ and check them against the SHA-256 values
//             of the manifest. Files that are present and match are not downloaded again; a download that does not match is rejected.
//   verify    Check the SHA-256 of every file against the manifest.
//   generate  Verify, then write
//               src/PowerSharp.Import.Pdf/Fonts/GlyphList.g.cs            the Adobe Glyph List and the list for ZapfDingbats
//               src/PowerSharp.Import.Pdf/Fonts/EncodingTables.g.cs       the encodings of ISO 32000-1 Annex D (eng/adobe/encodings.txt)
//               src/PowerSharp.Import.Pdf/Resources/CMaps/cmaps.bin       the predefined CMaps and the CID-to-Unicode CMaps
//             Files whose content is unchanged are not rewritten. --check writes nothing and exits 1 when a file differs.
//   help      This text.
//
// Options:
//   --root <dir>   repository root (default: the nearest ancestor of the current directory or of this file that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 hash mismatch, failed download or a file that differs, 2 usage or input error. This is a repository
// tool, not library code: only the fetch command uses the network, and only to https://raw.githubusercontent.com/adobe-type-tools/,
// the repositories of Adobe. The files are licensed BSD-3-Clause; the notice is in THIRD-PARTY-NOTICES.md.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include CMapCompiler.cs
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

return await PdfDataGenTool.RunAsync(args, Console.Out, Console.Error, PdfDataGenTool.ScriptPath()).ConfigureAwait(false);

/// <summary>One file of the manifest.</summary>
internal sealed record AdobeFile(string Name, string Url, string Sha256);

/// <summary>The command line tool.</summary>
internal static class PdfDataGenTool
{
    private const string AllowedUrlPrefix = "https://raw.githubusercontent.com/adobe-type-tools/";
    private const string OutputDirectory = "src/PowerSharp.Import.Pdf/";

    public static string ScriptPath([CallerFilePath] string path = "")
    {
        return path;
    }

    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error, string scriptPath)
    {
        string command = args.Length > 0 ? args[0] : "help";
        string? root = null;
        bool check = false;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = Path.GetFullPath(args[++i]);
                    break;
                default:
                    error.WriteLine("PdfDataGen: unknown option " + args[i]);
                    return 2;
            }
        }

        if (command is not ("fetch" or "verify" or "generate"))
        {
            output.WriteLine("Usage: dotnet run tools/PdfDataGen/PdfDataGen.cs -- <fetch|verify|generate|help> [--check] [--root <dir>]");
            return command is "help" or "--help" or "-h" ? 0 : 2;
        }

        root ??= FindRoot(Directory.GetCurrentDirectory()) ?? FindRoot(Path.GetDirectoryName(scriptPath) ?? ".");
        if (root is null || !File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            error.WriteLine("PdfDataGen: repository root not found (use --root)");
            return 2;
        }

        string directory = Path.Combine(root, "eng", "adobe");
        try
        {
            List<AdobeFile> files = ReadManifest(Path.Combine(directory, "versions.json"));
            if (command == "fetch" && !await FetchAsync(files, directory, output, error).ConfigureAwait(false))
            {
                return 1;
            }

            string[] problems = [.. files.Where(f => !Matches(directory, f)).Select(f => f.Name)];
            if (problems.Length > 0)
            {
                error.WriteLine("PdfDataGen: missing or not the pinned file: " + string.Join(", ", problems));
                return 1;
            }

            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{files.Count} files match eng/adobe/versions.json"));
            return command == "generate" ? Generate(files, directory, root, check, output, error) : 0;
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or HttpRequestException)
        {
            error.WriteLine("PdfDataGen: " + ex.Message);
            return 2;
        }
    }

    private static int Generate(List<AdobeFile> files, string directory, string root, bool check, TextWriter output, TextWriter error)
    {
        IEnumerable<CMapSource> maps = files
            .Where(f => (f.Name.StartsWith("cmaps/", StringComparison.Ordinal) || f.Name.StartsWith("ucs2/", StringComparison.Ordinal)) && !f.Name.Contains("LICENSE", StringComparison.Ordinal))
            .Select(f => CMapCompiler.Read(Path.GetFileName(f.Name), File.ReadAllText(Path.Combine(directory, f.Name), Encoding.Latin1)));
        (string Path, byte[] Content)[] results =
        [
            ("Fonts/GlyphList.g.cs", Encoding.UTF8.GetBytes(GlyphList(directory))),
            ("Fonts/EncodingTables.g.cs", Encoding.UTF8.GetBytes(EncodingTables(directory))),
            ("Resources/CMaps/cmaps.bin", CMapCompiler.Write(maps)),
        ];
        int changed = 0;
        foreach ((string relative, byte[] content) in results)
        {
            string path = Path.Combine(root, OutputDirectory + relative);
            bool same = File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(content);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{(same ? "same   " : check ? "differs" : "written"),-7} {content.Length,8} bytes  {OutputDirectory}{relative}"));
            if (same)
            {
                continue;
            }

            changed++;
            if (!check)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, content);
            }
        }

        if (check && changed > 0)
        {
            error.WriteLine("PdfDataGen: run dotnet run tools/PdfDataGen/PdfDataGen.cs -- generate");
            return 1;
        }

        return 0;
    }

    private static string GlyphList(string directory)
    {
        var text = new StringBuilder(Header("the Adobe Glyph List 2.0 and the glyph list for ITC Zapf Dingbats 2.0 (Copyright Adobe, BSD-3-Clause; see THIRD-PARTY-NOTICES.md)"));
        text.Append("/// <summary>The Adobe Glyph List and the list of the glyph names of ZapfDingbats: per line a name, a semicolon and its code points in hexadecimal.</summary>\n");
        text.Append("internal static class GlyphList\n{\n");
        Property(text, "Adobe", "the Adobe Glyph List", Lines("glyphlist.txt"));
        text.Append('\n');
        Property(text, "ZapfDingbats", "the glyph names of ZapfDingbats", Lines("zapfdingbats.txt"));
        return text.Append("}\n").ToString();

        string[] Lines(string name)
        {
            string[] lines = [.. File.ReadAllLines(Path.Combine(directory, "agl", name)).Where(l => l.Length > 0 && l[0] != '#')];
            if (lines.Any(l => l.Count(c => c == ';') != 1 || !l.All(c => char.IsAsciiLetterOrDigit(c) || c is ';' or ' ')))
            {
                throw new InvalidDataException(name + " has a line that is not a name with code points");
            }

            return lines;
        }
    }

    private static string EncodingTables(string directory)
    {
        var tables = new List<(string Name, string Summary, string?[] Names)>
        {
            ("Standard", "StandardEncoding", new string?[256]),
            ("MacRoman", "MacRomanEncoding", new string?[256]),
            ("WinAnsi", "WinAnsiEncoding", new string?[256]),
            ("PdfDoc", "PDFDocEncoding", new string?[256]),
            ("MacExpert", "MacExpertEncoding", new string?[256]),
            ("Symbol", "the built-in encoding of Symbol", new string?[256]),
            ("ZapfDingbats", "the built-in encoding of ZapfDingbats", new string?[256]),
        };
        string section = string.Empty;
        foreach (string line in File.ReadAllLines(Path.Combine(directory, "encodings.txt")).Where(l => l.Length > 0 && l[0] != '#'))
        {
            if (line[0] == '[')
            {
                section = line.Trim('[', ']');
                continue;
            }

            string[] fields = line.Split(' ');
            int first = section == "Latin" ? 0 : tables.FindIndex(t => t.Name == section);
            for (int i = 1; i < fields.Length; i++)
            {
                foreach (string code in fields[i].Split(',').Where(c => c != "-"))
                {
                    ref string? slot = ref tables[first + i - 1].Names[Convert.ToInt32(code, 8)];
                    slot = slot is null ? fields[0] : throw new InvalidDataException("encodings.txt gives the code " + code + " twice in " + section);
                }
            }
        }

        var text = new StringBuilder(Header("the encodings of ISO 32000-1:2008 Annex D (eng/adobe/encodings.txt)"));
        text.Append("/// <summary>The character encodings of ISO 32000-2 Annex D: per code from 0 to 255 a character name, or nothing, each followed by a space.</summary>\n");
        text.Append("internal static class EncodingTables\n{\n");
        for (int i = 0; i < tables.Count; i++)
        {
            text.Append(i == 0 ? string.Empty : "\n");
            Property(text, tables[i].Name, tables[i].Summary, [.. tables[i].Names.Chunk(16).Select(row => string.Concat(row.Select(n => n + " ")))], newLines: false);
        }

        return text.Append("}\n").ToString();
    }

    private static void Property(StringBuilder text, string name, string summary, string[] lines, bool newLines = true)
    {
        text.Append(CultureInfo.InvariantCulture, $"    /// <summary>Gets {summary}.</summary>\n    public static ReadOnlySpan<byte> {name} =>\n");
        string end = newLines ? "\\n" : string.Empty;
        string[] rows = newLines ? [.. lines.Chunk(8).Select(chunk => string.Join(end, chunk) + end)] : lines;
        for (int i = 0; i < rows.Length; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"        {(i == 0 ? string.Empty : "+ ")}\"{rows[i]}\"u8{(i == rows.Length - 1 ? ";" : string.Empty)}\n");
        }
    }

    private static string Header(string source)
    {
        return "// <auto-generated/>\n// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n// Generated by tools/PdfDataGen from " + source
            + ".\n// Do not edit: run `dotnet run tools/PdfDataGen/PdfDataGen.cs -- generate`.\n#nullable enable\n\nusing System;\n\nnamespace PowerSharp.Import.Pdf.Fonts;\n\n";
    }

    private static async Task<bool> FetchAsync(List<AdobeFile> files, string directory, TextWriter output, TextWriter error)
    {
        using var client = new HttpClient();
        foreach (AdobeFile file in files.Where(f => !Matches(directory, f)))
        {
            byte[] data = await client.GetByteArrayAsync(new Uri(file.Url)).ConfigureAwait(false);
            if (Convert.ToHexStringLower(SHA256.HashData(data)) != file.Sha256)
            {
                error.WriteLine("PdfDataGen: the download of " + file.Name + " does not match its pinned SHA-256; the file on disk is left alone");
                return false;
            }

            string path = Path.Combine(directory, file.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, data).ConfigureAwait(false);
            output.WriteLine("fetched  " + file.Name);
        }

        return true;
    }

    private static bool Matches(string directory, AdobeFile file)
    {
        string path = Path.Combine(directory, file.Name);
        return File.Exists(path) && Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) == file.Sha256;
    }

    private static List<AdobeFile> ReadManifest(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
        List<AdobeFile> files = [];
        foreach (JsonElement element in document.RootElement.GetProperty("files").EnumerateArray())
        {
            string name = element.GetProperty("name").GetString() ?? string.Empty;
            string url = element.GetProperty("url").GetString() ?? string.Empty;
            if (!url.StartsWith(AllowedUrlPrefix, StringComparison.Ordinal) || name.Length == 0 || name.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(name))
            {
                throw new InvalidDataException("versions.json: '" + name + "' is not a relative path with a URL under " + AllowedUrlPrefix);
            }

            files.Add(new AdobeFile(name, url, element.GetProperty("sha256").GetString() ?? string.Empty));
        }

        return files;
    }

    private static string? FindRoot(string start)
    {
        for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}
