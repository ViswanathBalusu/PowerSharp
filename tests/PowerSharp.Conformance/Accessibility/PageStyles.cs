// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Conformance.Web;

namespace PowerSharp.Conformance.Accessibility;

/// <summary>The colors that the style sheets of a page give its elements on a screen: enough of the cascade for the sheets of the export, and no more.</summary>
internal sealed class PageStyles
{
    private static readonly string[] s_properties = ["color", "background-color"];

    private readonly List<Rule> _rules = [];
    private readonly bool _isDark;

    /// <summary>Reads the sheets.</summary>
    /// <param name="sheets">The text of the sheets, in the order of the page.</param>
    /// <param name="isDark">Whether the viewer asked for dark colors.</param>
    public PageStyles(IEnumerable<string> sheets, bool isDark)
    {
        _isDark = isDark;
        foreach (string sheet in sheets)
        {
            Read(RemoveComments(sheet));
        }
    }

    /// <summary>Gets the contrast of the words in an element with what is behind them, or <see langword="null"/> when a color is not known.</summary>
    public double? GetContrast(HtmlNode node)
    {
        if (GetColor(node) is not { } front || GetBackground(node) is not { } back)
        {
            return null;
        }

        double light = Math.Max(Luminance(front), Luminance(back));
        double dark = Math.Min(Luminance(front), Luminance(back));
        return (light + 0.05) / (dark + 0.05);
    }

    private (int Red, int Green, int Blue)? GetColor(HtmlNode node)
    {
        for (HtmlNode? at = node; at is not null; at = at.Parent)
        {
            string? value = Find(at, "color") ?? (at.Name == "a" && at["href"] is not null ? (_isDark ? "#9e9eff" : "#0000ee") : null);
            if (value is not null and not ("inherit" or "currentcolor"))
            {
                return ReadColor(value);
            }
        }

        return _isDark ? (255, 255, 255) : (0, 0, 0);
    }

    private (int Red, int Green, int Blue)? GetBackground(HtmlNode node)
    {
        for (HtmlNode? at = node; at is not null; at = at.Parent)
        {
            string? value = Find(at, "background-color");
            if (value is not null and not ("none" or "transparent"))
            {
                return ReadColor(value);
            }
        }

        return _isDark ? (18, 18, 18) : (255, 255, 255);
    }

    // The value that wins: that of the style attribute, else that of the rule with the highest rank, of those the last.
    private string? Find(HtmlNode node, string property)
    {
        string? found = null;
        (int, int, int) rank = default;
        foreach (Rule rule in _rules)
        {
            if (rule.Values.TryGetValue(property, out string? value) && rule.Selector.GetRank(node) is { } own && own.CompareTo(rank) >= 0)
            {
                (found, rank) = (value, own);
            }
        }

        if (node["style"] is { } style && ReadDeclarations(style).TryGetValue(property, out string? inline))
        {
            found = inline;
        }

        for (int depth = 0; found is not null && depth < 8 && found.StartsWith("var(", StringComparison.Ordinal); depth++)
        {
            string[] parts = found[4..^1].Split(',', 2);
            HtmlNode root = node.Ancestors().LastOrDefault(static outer => outer.Name != "#document") ?? node;
            found = Find(root, parts[0].Trim()) ?? (parts.Length > 1 ? parts[1].Trim() : null);
        }

        return found;
    }

    private void Read(string sheet)
    {
        int at = 0;
        while (sheet.IndexOf('{', at) is var open and >= 0)
        {
            string head = sheet[at..open].Trim();
            int end = open + 1;
            for (int depth = 1; end < sheet.Length && depth > 0; end++)
            {
                depth += sheet[end] switch { '{' => 1, '}' => -1, _ => 0 };
            }

            string body = sheet[(open + 1)..(end - 1)];
            at = end;
            if (head.StartsWith('@'))
            {
                if (head.StartsWith("@media", StringComparison.Ordinal) && Applies(head[6..]))
                {
                    Read(body);
                }

                continue;
            }

            Dictionary<string, string> values = ReadDeclarations(body);
            if (values.Keys.Any(static name => s_properties.Contains(name) || name.StartsWith("--", StringComparison.Ordinal)))
            {
                _rules.AddRange(SplitOutside(head, ',').Select(selector => new Rule(new Selector(selector.Trim()), values)));
            }
        }
    }

    private bool Applies(string query)
    {
        string text = query.Replace(" ", string.Empty, StringComparison.Ordinal);
        return !text.Contains("print", StringComparison.Ordinal)
            && !text.Contains("forced-colors", StringComparison.Ordinal)
            && (!text.Contains("prefers-color-scheme:dark", StringComparison.Ordinal) || _isDark);
    }

    private static Dictionary<string, string> ReadDeclarations(string body)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string declaration in SplitOutside(body, ';'))
        {
            string[] parts = declaration.Split(':', 2);
            if (parts.Length != 2)
            {
                continue;
            }

            string name = parts[0].Trim();
            string value = parts[1].Replace("!important", string.Empty, StringComparison.Ordinal).Trim();
            if (name == "background")
            {
                // The export writes a color or none there.
                name = "background-color";
            }

            values[name] = name.StartsWith("--", StringComparison.Ordinal) ? value : value.ToLowerInvariant();
        }

        return values;
    }

    private static IEnumerable<string> SplitOutside(string text, char separator)
    {
        int start = 0;
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            depth += text[i] switch { '(' or '[' => 1, ')' or ']' => -1, _ => 0 };
            if (text[i] == separator && depth == 0)
            {
                yield return text[start..i];
                start = i + 1;
            }
        }

        yield return text[start..];
    }

    private static string RemoveComments(string sheet)
    {
        for (int start = sheet.IndexOf("/*", StringComparison.Ordinal); start >= 0; start = sheet.IndexOf("/*", StringComparison.Ordinal))
        {
            int end = sheet.IndexOf("*/", start + 2, StringComparison.Ordinal);
            sheet = sheet.Remove(start, (end < 0 ? sheet.Length : end + 2) - start);
        }

        return sheet;
    }

    private static (int Red, int Green, int Blue)? ReadColor(string value)
    {
        string digits = value switch
        {
            "white" => "ffffff",
            "black" => "000000",
            _ => value.TrimStart('#'),
        };
        if (digits.Length == 3)
        {
            digits = string.Concat(digits.Select(static digit => new string(digit, 2)));
        }

        return digits.Length == 6 && int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int color) ? (color >> 16, (color >> 8) & 255, color & 255) : null;
    }

    // WCAG 2.2, relative luminance.
    private static double Luminance((int Red, int Green, int Blue) color)
    {
        return (0.2126 * Channel(color.Red)) + (0.7152 * Channel(color.Green)) + (0.0722 * Channel(color.Blue));

        static double Channel(int value)
        {
            double part = value / 255.0;
            return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }
    }

    private sealed record Rule(Selector Selector, Dictionary<string, string> Values);

    // Types, classes, IDs and attributes, joined by spaces and >. What depends on the pointer, the focus or the address does not hold.
    private sealed class Selector
    {
        private readonly List<(char Join, string[] Parts)> _steps = [];

        public Selector(string text)
        {
            char join = ' ';
            foreach (string word in SplitOutside(text.Replace(">", " > ", StringComparison.Ordinal), ' ').Where(static word => word.Length > 0))
            {
                if (word == ">")
                {
                    join = '>';
                    continue;
                }

                _steps.Add((join, [.. SplitCompound(word)]));
                join = ' ';
            }
        }

        // The rank of the selector when it holds for the element.
        public (int Ids, int Classes, int Types)? GetRank(HtmlNode node)
        {
            return _steps.Count == 0 || !Holds(node, _steps.Count - 1)
                ? null
                : (Count('#'), Count('.') + Count('[') + Count(':'), _steps.Sum(static step => step.Parts.Count(static part => char.IsAsciiLetter(part[0]))));
        }

        private int Count(char kind)
        {
            return _steps.Sum(step => step.Parts.Count(part => part[0] == kind));
        }

        private bool Holds(HtmlNode node, int step)
        {
            if (node.Name == "#document" || !_steps[step].Parts.All(part => HoldsPart(node, part)))
            {
                return false;
            }

            return step == 0 || (_steps[step].Join == '>' ? node.Parent is { } parent && Holds(parent, step - 1) : node.Ancestors().Any(outer => Holds(outer, step - 1)));
        }

        private static bool HoldsPart(HtmlNode node, string part)
        {
            switch (part[0])
            {
                case '*':
                    return true;
                case '.':
                    return node.Words("class").Contains(part[1..]);
                case '#':
                    return node["id"] == part[1..];
                case '[':
                    string[] pair = part[1..^1].Split('=', 2);
                    return node[pair[0]] is { } value && (pair.Length == 1 || value == pair[1].Trim('"', '\''));
                case ':':
                    return part == ":root" ? node.Name == "html" : part.StartsWith(":not(", StringComparison.Ordinal) && !new Selector(part[5..^1]).Holds(node, 0);
                default:
                    return node.Name == part;
            }
        }

        private static IEnumerable<string> SplitCompound(string word)
        {
            int start = 0;
            int depth = 0;
            for (int i = 1; i < word.Length; i++)
            {
                depth += word[i - 1] switch { '(' or '[' => 1, ')' or ']' => -1, _ => 0 };
                if (depth == 0 && word[i] is '.' or '#' or '[' or ':')
                {
                    yield return word[start..i];
                    start = i;
                }
            }

            yield return word[start..];
        }
    }
}
