// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Export.Web.Html5;

/// <summary>
/// Leaves the comments and the white space out of our own scripts (D-078). It changes no name and no statement. It knows the JavaScript that the player is written in and is not for other scripts: every statement ends with a semicolon or a brace, a
/// function that is a value has a semicolon after it, and a regular expression comes after one of <c>( , = : [ ! &amp; | ? { } ;</c>.
/// </summary>
internal static class ScriptMinifier
{
    /// <summary>Makes a script smaller.</summary>
    /// <param name="script">The script.</param>
    /// <returns>The same script without what only people read.</returns>
    public static string Minify(string script)
    {
        var result = new StringBuilder(script.Length);
        bool hasSpace = false;
        for (int i = 0; i < script.Length; i++)
        {
            char c = script[i];
            char next = i + 1 < script.Length ? script[i + 1] : '\0';
            if (char.IsWhiteSpace(c))
            {
                hasSpace = true;
            }
            else if (c == '/' && next == '/')
            {
                i = Find(script, "\n", i) - 1;
                hasSpace = true;
            }
            else if (c == '/' && next == '*')
            {
                i = Find(script, "*/", i + 2) + 1;
                hasSpace = true;
            }
            else
            {
                char last = result.Length == 0 ? ';' : result[^1];
                if (hasSpace && ((IsWord(last) && IsWord(c)) || (last is '+' or '-' && c == last)))
                {
                    _ = result.Append(' ');
                }

                hasSpace = false;
                bool isText = c is '"' or '\'' or '`' || (c == '/' && "(,=:[!&|?{};".Contains(last, StringComparison.Ordinal));
                int end = isText ? FindEnd(script, i, c) : i;
                _ = result.Append(script, i, end - i + 1);
                i = end;
            }
        }

        return result.Append('\n').ToString();
    }

    private static bool IsWord(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '_' or '$';
    }

    private static int Find(string script, string text, int from)
    {
        int at = script.IndexOf(text, from, StringComparison.Ordinal);
        return at < 0 ? script.Length : at;
    }

    // The end of a text or a regular expression. The templates of the player have no template inside.
    private static int FindEnd(string script, int start, char quote)
    {
        bool isClass = false;
        for (int i = start + 1; i < script.Length; i++)
        {
            char c = script[i];
            if (c == '\\')
            {
                i++;
            }
            else if (quote == '/' && c is '[' or ']')
            {
                isClass = c == '[';
            }
            else if (c == quote && !isClass)
            {
                return i;
            }
        }

        throw new InvalidOperationException("A text of the script has no end.");
    }
}
