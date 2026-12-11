// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>A parsed <c>.editorconfig</c>: the keys before the first section and the keys of each section in file order.</summary>
internal sealed class EditorConfigFile
{
    private EditorConfigFile(Dictionary<string, string> preamble, List<KeyValuePair<string, Dictionary<string, string>>> sections)
    {
        Preamble = preamble;
        Sections = sections;
    }

    /// <summary>Keys outside any section (<c>root = true</c>).</summary>
    public IReadOnlyDictionary<string, string> Preamble { get; }

    /// <summary>The sections with their glob and keys; the same glob may appear more than once.</summary>
    public IReadOnlyList<KeyValuePair<string, Dictionary<string, string>>> Sections { get; }

    /// <summary>Parses the file. Keys are lower-cased as the specification demands; values keep their case.</summary>
    public static EditorConfigFile Load(string path)
    {
        Dictionary<string, string> preamble = [];
        List<KeyValuePair<string, Dictionary<string, string>>> sections = [];
        Dictionary<string, string> current = preamble;

        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                current = [];
                sections.Add(new KeyValuePair<string, Dictionary<string, string>>(line[1..^1], current));
                continue;
            }

            int equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0)
            {
                current[line[..equals].Trim().ToLowerInvariant()] = line[(equals + 1)..].Trim();
            }
        }

        return new EditorConfigFile(preamble, sections);
    }

    /// <summary>The keys of the section with exactly this glob; fails when it does not exist.</summary>
    public IReadOnlyDictionary<string, string> Section(string glob)
    {
        foreach (KeyValuePair<string, Dictionary<string, string>> section in Sections)
        {
            if (section.Key == glob)
            {
                return section.Value;
            }
        }

        throw new AssertFailedException($"The .editorconfig has no section [{glob}]");
    }

    /// <summary>The value of a key in any section, or null; the last definition wins as in the editorconfig specification.</summary>
    public string? FindValue(string key)
    {
        string? value = null;
        foreach (KeyValuePair<string, Dictionary<string, string>> section in Sections)
        {
            if (section.Value.TryGetValue(key, out string? found))
            {
                value = found;
            }
        }

        return value;
    }
}
