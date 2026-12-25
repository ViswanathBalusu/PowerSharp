// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace PowerSharp.Generators.Emit;

/// <summary>Makes C# identifiers from the names in a template (T40.29.03).</summary>
internal static class IdentifierSanitizer
{
    /// <summary>
    /// Makes an identifier: each word begins with a capital letter, and what cannot be in an identifier is left out. A name that begins with a digit gets an underscore, a keyword an <c>@</c>.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="fallback">The identifier for a name of which nothing is left.</param>
    /// <param name="keepsCase">Whether the letters stay as they are.</param>
    public static string ToIdentifier(string name, string fallback, bool keepsCase = false)
    {
        var result = new StringBuilder(name.Length);
        bool starts = !keepsCase;

        // Accents stay as they are stored: whether the framework composes them depends on the globalization mode of the process that compiles.
        foreach (char c in name)
        {
            if (!SyntaxFacts.IsIdentifierPartCharacter(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format)
            {
                starts = !keepsCase;
                continue;
            }

            _ = result.Append(starts ? char.ToUpperInvariant(c) : c);
            starts = false;
        }

        if (result.Length == 0)
        {
            return fallback;
        }

        if (!SyntaxFacts.IsIdentifierStartCharacter(result[0]))
        {
            _ = result.Insert(0, '_');
        }

        string identifier = result.ToString();
        return SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None ? "@" + identifier : identifier;
    }

    /// <summary>Makes an identifier different from those used, with the first free number from 2, and adds it to them.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="used">The identifiers that are taken.</param>
    public static string MakeUnique(string identifier, HashSet<string> used)
    {
        string result = identifier;
        for (int number = 2; !used.Add(result); number++)
        {
            result = identifier + "_" + number.ToString(CultureInfo.InvariantCulture);
        }

        return result;
    }
}
