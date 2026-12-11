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

    /// <summary>A <c>[[package]]</c> entry of <c>Cargo.lock</c>: <see cref="Source"/> is <see langword="null"/> for a crate of the workspace.</summary>
    public sealed record LockPackage(string Name, string Version, string? Source, List<string> Dependencies);

    /// <summary>The packages of <c>native/Cargo.lock</c> (format version 4: dependencies are bare names unless two versions of a crate exist).</summary>
    public static List<LockPackage> LockPackages()
    {
        List<LockPackage> packages = [];
        foreach (string block in Regex.Split(Read("Cargo.lock").Replace("\r\n", "\n", StringComparison.Ordinal), @"(?m)^\[\[package\]\]\n").Skip(1))
        {
            string name = Regex.Match(block, @"(?m)^name = ""([^""]+)""").Groups[1].Value;
            string version = Regex.Match(block, @"(?m)^version = ""([^""]+)""").Groups[1].Value;
            Match source = Regex.Match(block, @"(?m)^source = ""([^""]+)""");
            List<string> dependencies = [.. StringArray(block, "dependencies").Select(static dependency => dependency.Split(' ')[0])];
            packages.Add(new LockPackage(name, version, source.Success ? source.Groups[1].Value : null, dependencies));
        }

        return packages;
    }

    /// <summary>The names of <paramref name="root"/> and of everything it depends on, directly or not, according to <c>Cargo.lock</c>.</summary>
    public static HashSet<string> LockClosure(string root)
    {
        var byName = LockPackages().ToDictionary(static package => package.Name, StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal);
        Stack<string> pending = new([root]);
        while (pending.Count > 0)
        {
            string name = pending.Pop();
            if (seen.Add(name))
            {
                foreach (string dependency in byName[name].Dependencies)
                {
                    pending.Push(dependency);
                }
            }
        }

        return seen;
    }

    /// <summary>The workspace crates that a manifest depends on (<c>name.workspace = true</c> under <c>[dependencies]</c>).</summary>
    public static List<string> WorkspaceDependencies(string manifest)
    {
        return [.. Section(manifest, "dependencies").Select(static line => Regex.Match(line, @"^([A-Za-z0-9_-]+)\.workspace\s*=\s*true$")).Where(static match => match.Success).Select(static match => match.Groups[1].Value)];
    }
}
