// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>
/// Blanks out the parts of C# source text in which an identifier is not code: comments and the contents of string and character
/// literals (regular, verbatim, interpolated and raw). The result has the same length and the same line breaks as the input, so an
/// offset or a line number found in the masked text is valid in the original. The source scans of the security architecture tests
/// (<see cref="SourceScans"/>) look for identifiers in it, without a Roslyn dependency (spec 02 section 2.2).
/// </summary>
internal static class CodeMasker
{
    /// <summary>Masks comments and literal contents with spaces; line breaks stay.</summary>
    /// <param name="text">The source text.</param>
    /// <returns>The masked text, as long as <paramref name="text"/>.</returns>
    public static string Mask(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        char[] result = text.ToCharArray();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            char next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                i = Blank(result, i, LineEnd(text, i));
            }
            else if (c == '/' && next == '*')
            {
                int close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = Blank(result, i, close < 0 ? text.Length : close + 2);
            }
            else if (c == '"')
            {
                i = MaskString(text, result, i);
            }
            else if (c == '\'')
            {
                i = MaskCharacter(text, result, i);
            }
            else
            {
                i++;
            }
        }

        return new string(result);
    }

    /// <summary>Gets the 1-based line number of an offset.</summary>
    /// <param name="text">The text.</param>
    /// <param name="offset">The offset into <paramref name="text"/>.</param>
    /// <returns>The line number.</returns>
    public static int LineOf(string text, int offset)
    {
        int line = 1;
        for (int i = 0; i < offset && i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                line++;
            }
        }

        return line;
    }

    private static int LineEnd(string text, int start)
    {
        int end = text.IndexOf('\n', start);
        return end < 0 ? text.Length : end;
    }

    // Blanks [start, end) except line breaks and returns end.
    private static int Blank(char[] result, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            if (result[i] is not ('\n' or '\r'))
            {
                result[i] = ' ';
            }
        }

        return end;
    }

    private static int MaskString(string text, char[] result, int quote)
    {
        // Prefix characters that decide the kind: @ (verbatim) and $ (interpolated) directly before the quote.
        bool verbatim = false;
        for (int k = quote - 1; k >= 0 && text[k] is '@' or '$'; k--)
        {
            verbatim |= text[k] == '@';
        }

        int quoteCount = 1;
        while (quote + quoteCount < text.Length && text[quote + quoteCount] == '"')
        {
            quoteCount++;
        }

        if (quoteCount >= 3)
        {
            // Raw string: ends at a run of at least as many quotes as it started with.
            int search = quote + quoteCount;
            while (search < text.Length)
            {
                int found = text.IndexOf('"', search);
                if (found < 0)
                {
                    return Blank(result, quote + quoteCount, text.Length);
                }

                int run = 0;
                while (found + run < text.Length && text[found + run] == '"')
                {
                    run++;
                }

                if (run >= quoteCount)
                {
                    Blank(result, quote + quoteCount, found);
                    return found + quoteCount;
                }

                search = found + run;
            }

            return text.Length;
        }

        if (quoteCount == 2)
        {
            // An empty string literal.
            return quote + 2;
        }

        int position = quote + 1;
        while (position < text.Length)
        {
            char c = text[position];
            if (verbatim)
            {
                if (c == '"')
                {
                    if (position + 1 < text.Length && text[position + 1] == '"')
                    {
                        result[position] = ' ';
                        result[position + 1] = ' ';
                        position += 2;
                        continue;
                    }

                    return position + 1;
                }
            }
            else
            {
                if (c == '\\' && position + 1 < text.Length)
                {
                    result[position] = ' ';
                    if (text[position + 1] is not ('\n' or '\r'))
                    {
                        result[position + 1] = ' ';
                    }

                    position += 2;
                    continue;
                }

                if (c == '"' || c == '\n')
                {
                    return position + 1;
                }
            }

            if (c is not ('\n' or '\r'))
            {
                result[position] = ' ';
            }

            position++;
        }

        return position;
    }

    private static int MaskCharacter(string text, char[] result, int quote)
    {
        int position = quote + 1;
        while (position < text.Length && text[position] != '\n')
        {
            char c = text[position];
            if (c == '\\' && position + 1 < text.Length)
            {
                result[position] = ' ';
                result[position + 1] = ' ';
                position += 2;
                continue;
            }

            if (c == '\'')
            {
                return position + 1;
            }

            result[position] = ' ';
            position++;
        }

        return position;
    }
}
