// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Native;

/// <summary>Reads the committed files of the <c>native</c> workspace with line-level helpers; there is no TOML library in the tool chain.</summary>
internal static class NativeFiles
{
    public static string Root => RepoPaths.Combine("native");

    public static string Read(params string[] relativePath)
    {
        return File.ReadAllText(Path.Combine([Root, .. relativePath]));
    }

    /// <summary>The non-comment, non-blank lines of the table <c>[name]</c> (no sub-tables), or an empty list.</summary>
    public static List<string> Section(string toml, string name)
    {
        List<string> lines = [];
        bool inside = false;
        foreach (string raw in toml.Split('\n'))
        {
            string line = raw.TrimEnd('\r').Trim();
            if (line.StartsWith('['))
            {
                inside = string.Equals(line, "[" + name + "]", StringComparison.Ordinal);
                continue;
            }

            if (inside && line.Length > 0 && !line.StartsWith('#'))
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>The value text of <c>key = value</c> in <paramref name="lines"/>, or <see langword="null"/>.</summary>
    public static string? Value(IEnumerable<string> lines, string key)
    {
        foreach (string line in lines)
        {
            Match match = Regex.Match(line, "^" + Regex.Escape(key) + @"\s*=\s*(.+?)\s*$");
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }

        return null;
    }

    /// <summary>The quoted strings of an array value that may span lines, from <c>key = [</c> to the closing bracket, comments removed.</summary>
    public static List<string> StringArray(string toml, string key, string? section = null)
    {
        string text = section is null ? toml : SectionText(toml, section);
        Match start = Regex.Match(text, @"(?m)^" + Regex.Escape(key) + @"\s*=\s*\[");
        if (!start.Success)
        {
            return [];
        }

        int depth = 0;
        int index = start.Index + start.Length - 1;
        int end = index;
        for (; end < text.Length; end++)
        {
            if (text[end] == '[')
            {
                depth++;
            }
            else if (text[end] == ']' && --depth == 0)
            {
                break;
            }
        }

        string body = Regex.Replace(text[index..end], "(?m)#.*$", string.Empty);
        return [.. Regex.Matches(body, "\"([^\"]*)\"").Select(static match => match.Groups[1].Value)];
    }

    /// <summary>The raw text of the table <c>[name]</c> up to the next table header, or an empty string.</summary>
    public static string SectionText(string toml, string name)
    {
        Match header = Regex.Match(toml, @"(?m)^\[" + Regex.Escape(name) + @"\][ \t]*\r?$");
        if (!header.Success)
        {
            return string.Empty;
        }

        int bodyStart = header.Index + header.Length;
        Match next = Regex.Match(toml[bodyStart..], @"(?m)^\[");
        return next.Success ? toml[bodyStart..(bodyStart + next.Index)] : toml[bodyStart..];
    }

    /// <summary>The manifests of the crates of the workspace: every <c>crates/*/Cargo.toml</c> and <c>xtask/Cargo.toml</c>, keyed by folder name.</summary>
    public static SortedDictionary<string, string> CrateManifests()
    {
        SortedDictionary<string, string> manifests = new(StringComparer.Ordinal);
        foreach (string folder in Directory.EnumerateDirectories(Path.Combine(Root, "crates")))
        {
            string manifest = Path.Combine(folder, "Cargo.toml");
            if (File.Exists(manifest))
            {
                manifests[Path.GetFileName(folder)] = File.ReadAllText(manifest);
            }
        }

        manifests["xtask"] = File.ReadAllText(Path.Combine(Root, "xtask", "Cargo.toml"));
        return manifests;
    }

    /// <summary>The workspace crates that a manifest depends on (<c>name.workspace = true</c> under <c>[dependencies]</c>).</summary>
    public static List<string> WorkspaceDependencies(string manifest)
    {
        return [.. Section(manifest, "dependencies").Select(static line => Regex.Match(line, @"^([A-Za-z0-9_-]+)\.workspace\s*=\s*true$")).Where(static match => match.Success).Select(static match => match.Groups[1].Value)];
    }
}
