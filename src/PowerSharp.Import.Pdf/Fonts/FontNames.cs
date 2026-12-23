// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>What the PostScript name of a PDF font says (T31.11.01, FR-IMP-181): the family, the weight and the slant.</summary>
/// <param name="Original">The name as the font dictionary gives it.</param>
/// <param name="PostScriptName">The name without the subset tag.</param>
/// <param name="Family">The family: without the style and without the marks <c>PS</c> and <c>MT</c>.</param>
/// <param name="Weight">The weight from 100 to 900, or 0 when the name does not say it.</param>
/// <param name="IsItalic">Whether the name says italic or oblique.</param>
/// <param name="IsSubset">Whether the name has a subset tag.</param>
internal sealed record FontNames(string Original, string PostScriptName, string Family, int Weight, bool IsItalic, bool IsSubset)
{
    private const int SubsetTagLength = 6;

    // The more specific words come first; "Bold" would otherwise match inside "SemiBold".
    private static readonly (string Word, int Weight)[] s_weights =
    [
        ("extralight", 200), ("ultralight", 200), ("semilight", 350), ("extrabold", 800), ("ultrabold", 800), ("semibold", 600), ("demibold", 600),
        ("hairline", 100), ("thin", 100), ("light", 300), ("black", 900), ("heavy", 900), ("bold", 700), ("medium", 500), ("demi", 600), ("regular", 400),
        ("normal", 400), ("roman", 400), ("book", 400),
    ];

    private static readonly string[] s_slants = ["italic", "oblique", "inclined"];

    private static readonly string[] s_neutralStyleWords = ["condensed", "narrow", "extended", "cond", "psmt", "mt", "ps", "it", "bd", "std", "pro"];

    /// <summary>Gets a value that tells whether the name is that of a bold style: weight 600 or more.</summary>
    public bool IsBold => Weight >= 600;

    /// <summary>Gets the PostScript name without its style, but with every other part, for families such as <c>Gill Sans MT</c>.</summary>
    public string FullFamily { get; private init; } = Family;

    /// <summary>Reads a name.</summary>
    /// <param name="name">The value of <c>/BaseFont</c> or <c>/FontName</c>.</param>
    /// <returns>Its parts.</returns>
    public static FontNames Parse(string? name)
    {
        string original = name ?? string.Empty;
        bool isSubset = HasSubsetTag(original);
        string postScriptName = (isSubset ? original[(SubsetTagLength + 1)..] : original).Trim();
        string family = postScriptName;
        int weight = 0;
        bool isItalic = false;

        // A comma always starts a style (section 9.6.3); a hyphen or a space does when a style follows.
        int separator = postScriptName.IndexOf(',', StringComparison.Ordinal);
        if (separator > 0)
        {
            family = postScriptName[..separator];
            _ = ReadStyle(postScriptName.AsSpan(separator + 1), out weight, out isItalic);
        }
        else
        {
            for (separator = NextSeparator(postScriptName, 0); separator > 0; separator = NextSeparator(postScriptName, separator))
            {
                if (ReadStyle(postScriptName.AsSpan(separator + 1), out weight, out isItalic))
                {
                    family = postScriptName[..separator];
                    break;
                }

                weight = 0;
                isItalic = false;
            }
        }

        // The instances of multiple master fonts carry their design coordinates, as in "MyriadMM_400_600_" (section 9.6.2.3).
        int coordinates = family.IndexOf('_', StringComparison.Ordinal);
        if (coordinates > 0 && coordinates + 1 < family.Length && char.IsAsciiDigit(family[coordinates + 1]))
        {
            family = family[..coordinates];
        }

        family = family.Trim(' ', '-', ',');
        return new FontNames(original, postScriptName, StripMarks(family), weight, isItalic, isSubset) { FullFamily = family };
    }

    /// <summary>Makes the key by which family names are compared: the letters and digits only, in lower case.</summary>
    /// <param name="family">A family name.</param>
    /// <returns>The key.</returns>
    public static string MatchKey(string family)
    {
        ArgumentNullException.ThrowIfNull(family);
        var key = new StringBuilder(family.Length);
        foreach (char character in family)
        {
            if (char.IsLetterOrDigit(character))
            {
                key.Append(char.ToLowerInvariant(character));
            }
        }

        return key.ToString();
    }

    // Section 9.9.2: six capital letters and a plus sign.
    private static bool HasSubsetTag(string name)
    {
        return name.Length > SubsetTagLength && name[SubsetTagLength] == '+' && !name.AsSpan(0, SubsetTagLength).ContainsAnyExceptInRange('A', 'Z');
    }

    private static int NextSeparator(string name, int separator)
    {
        return separator + 1 < name.Length ? name.IndexOfAny(['-', ' '], separator + 1) : -1;
    }

    // Reads a style and returns whether every part of it is known, so that the hyphen of "MS-Gothic" stays in the family.
    private static bool ReadStyle(ReadOnlySpan<char> text, out int weight, out bool isItalic)
    {
        weight = 0;
        isItalic = false;
        string rest = MatchKey(text.ToString());
        if (rest.Length == 0)
        {
            return false;
        }

        // The weights of Japanese fonts: W1 to W9.
        if (rest.Length == 2 && rest[0] == 'w' && rest[1] is >= '1' and <= '9')
        {
            weight = (rest[1] - '0') * 100;
            return true;
        }

        foreach ((string word, int value) in s_weights)
        {
            if (rest.Contains(word, StringComparison.Ordinal))
            {
                weight = weight == 0 ? value : weight;
                rest = rest.Replace(word, " ", StringComparison.Ordinal);
            }
        }

        foreach (string word in s_slants)
        {
            if (rest.Contains(word, StringComparison.Ordinal))
            {
                isItalic = true;
                rest = rest.Replace(word, " ", StringComparison.Ordinal);
            }
        }

        bool found = weight != 0 || isItalic;
        foreach (string part in rest.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Array.IndexOf(s_neutralStyleWords, part) < 0)
            {
                return found;
            }

            isItalic |= part == "it";
            weight = part == "bd" && weight == 0 ? 700 : weight;
            found = true;
        }

        return found && (weight != 0 || isItalic);
    }

    private static string StripMarks(string family)
    {
        foreach (string mark in new[] { "PSMT", "MT", "PS" })
        {
            if (family.Length > mark.Length + 2 && family.EndsWith(mark, StringComparison.Ordinal) && !char.IsAsciiLetterUpper(family[^(mark.Length + 1)]))
            {
                return family[..^mark.Length].TrimEnd(' ', '-');
            }
        }

        return family;
    }
}
