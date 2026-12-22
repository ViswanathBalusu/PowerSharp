// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PowerSharp.Shapes.Geometry;

/// <summary>What an agent needs to choose a preset (FR-SHP-090).</summary>
internal sealed record PresetCatalogEntry(PresetShape Preset, string Token, string Name, string Category, IReadOnlyList<string> Keywords);

/// <summary>
/// The catalog of the preset shapes and the suggestions for a name that is none (FR-SHP-090, FR-SHP-411, FR-SHP-451). The same data ships
/// as the JSON resource <see cref="ResourceName"/> beside the operation schemas.
/// </summary>
internal static partial class PresetCatalog
{
    /// <summary>The name of the embedded JSON resource.</summary>
    public const string ResourceName = "PowerSharp.Agent.Schemas.preset-catalog.json";

    /// <summary>The most suggestions that <see cref="Suggest"/> returns.</summary>
    public const int MaxSuggestions = 5;

    private const int MaxCompared = 64;

    private static readonly Lazy<PresetCatalogEntry[]> s_entries = new(Create);

    /// <summary>Gets the entries, in the order of <see cref="PresetShape"/>.</summary>
    public static IReadOnlyList<PresetCatalogEntry> Entries => s_entries.Value;

    /// <summary>Returns the JSON resource.</summary>
    public static string ReadJson()
    {
        using var reader = new StreamReader(typeof(PresetCatalog).Assembly.GetManifestResourceStream(ResourceName)!, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Returns up to five presets for a text that is no preset token, the best first: a token that differs in case only, then a preset whose
    /// name or keyword is the text, then by the share of the words of the text that name and keywords hold, less the edit distance to the
    /// token or name. A preset that shares no word and is far from the text is not suggested.
    /// </summary>
    public static IReadOnlyList<PresetCatalogEntry> Suggest(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<string> words = Words(text.Length > MaxCompared ? text[..MaxCompared] : text);
        string compact = string.Concat(words);
        if (compact.Length == 0)
        {
            return [];
        }

        var candidates = new List<(int Rank, double Score, int Index)>();
        PresetCatalogEntry[] entries = s_entries.Value;
        for (int i = 0; i < entries.Length; i++)
        {
            PresetCatalogEntry entry = entries[i];
            var known = new HashSet<string>(Words(entry.Name), StringComparer.Ordinal);
            bool phrase = Compact(entry.Name) == compact;
            foreach (string keyword in entry.Keywords)
            {
                known.UnionWith(Words(keyword));
                phrase |= Compact(keyword) == compact;
            }

            int matched = 0;
            foreach (string word in words)
            {
                matched += known.Contains(word) ? 1 : 0;
            }

            string token = entry.Token.ToLowerInvariant();
            double distance = Math.Min(Relative(compact, token), Relative(compact, Compact(entry.Name)));
            int rank = token == compact ? 0 : phrase ? 1 : 2;
            if (rank < 2 || matched > 0 || distance <= 0.4)
            {
                candidates.Add((rank, distance - ((double)matched / words.Count), i));
            }
        }

        // Of two presets named by the same word, the plain shape comes before the callout, flowchart symbol, banner or button.
        candidates.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Rank < 2 && IsSpecialised(a.Index) != IsSpecialised(b.Index) ? IsSpecialised(a.Index).CompareTo(IsSpecialised(b.Index)) : a.Score != b.Score ? a.Score.CompareTo(b.Score) : a.Index.CompareTo(b.Index));
        var result = new List<PresetCatalogEntry>(MaxSuggestions);
        for (int i = 0; i < candidates.Count && i < MaxSuggestions; i++)
        {
            result.Add(entries[candidates[i].Index]);
        }

        return result;
    }

    private static bool IsSpecialised(int index)
    {
        return s_entries.Value[index].Category is not ("lines" or "rectangles" or "basicShapes" or "blockArrows");
    }

    private static PresetCatalogEntry[] Create()
    {
        var entries = new PresetCatalogEntry[s_rows.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            (string token, string name, string category, string keywords) = s_rows[i];
            entries[i] = new PresetCatalogEntry((PresetShape)i, token, name, category, keywords.Split(", "));
        }

        return entries;
    }

    // The lowercase words of a text; a capital after a small letter starts a word, so roundedRect has two.
    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool split = !char.IsAsciiLetterOrDigit(c) || (char.IsAsciiLetterUpper(c) && i > 0 && char.IsAsciiLetterLower(text[i - 1]));
            if (split && word.Length > 0)
            {
                words.Add(word.ToString());
                _ = word.Clear();
            }

            if (char.IsAsciiLetterOrDigit(c))
            {
                _ = word.Append(char.ToLowerInvariant(c));
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    private static string Compact(string text)
    {
        return string.Concat(Words(text));
    }

    // The edit distance as a share of the longer text.
    private static double Relative(string a, string b)
    {
        Span<int> row = stackalloc int[MaxCompared + 1];
        ReadOnlySpan<char> other = b.AsSpan(0, Math.Min(b.Length, MaxCompared));
        for (int j = 0; j <= other.Length; j++)
        {
            row[j] = j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= other.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(above, row[j - 1]) + 1, diagonal + (a[i - 1] == other[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }

        return (double)row[other.Length] / Math.Max(1, Math.Max(a.Length, other.Length));
    }
}
