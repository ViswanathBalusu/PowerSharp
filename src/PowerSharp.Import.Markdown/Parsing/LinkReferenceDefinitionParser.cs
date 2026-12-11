// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>A link reference definition read from the start of a paragraph.</summary>
/// <param name="Label">The label as written, without the brackets.</param>
/// <param name="Destination">The destination with escapes and references resolved.</param>
/// <param name="Title">The title with escapes and references resolved, or <see langword="null"/> when there is none.</param>
/// <param name="DefinitionEnd">The offset after the last character of the definition (its destination or title).</param>
/// <param name="NextStart">The offset where the text after the definition starts: after the line ending that ends it.</param>
internal readonly record struct ParsedLinkReferenceDefinition(string Label, string Destination, string? Title, int DefinitionEnd, int NextStart);

/// <summary>
/// Reads one link reference definition (CommonMark 0.31.2, section 4.7) from the start of the raw text of a
/// paragraph. The lines of the text are separated by <c>\n</c> and have no indentation.
/// </summary>
/// <remarks>Reading is linear in the length of the definition and of a failed title attempt; no step looks back.</remarks>
internal static class LinkReferenceDefinitionParser
{
    private const int MaxLabelLength = 999;

    /// <summary>Tries to read a definition.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The offset of the <c>[</c>.</param>
    /// <param name="result">The definition.</param>
    /// <returns><see langword="true"/> when a definition starts at <paramref name="start"/>.</returns>
    public static bool TryParse(string text, int start, out ParsedLinkReferenceDefinition result)
    {
        result = default;
        int length = text.Length;
        if (start >= length || text[start] != '[')
        {
            return false;
        }

        // Label.
        int i = start + 1;
        int count = 0;
        bool hasContent = false;
        while (true)
        {
            if (i >= length || count > MaxLabelLength)
            {
                return false;
            }

            char c = text[i];
            if (c == '\\' && i + 1 < length && CharacterReferences.IsEscapable(text[i + 1]))
            {
                hasContent = true;
                i += 2;
                count += 2;
            }
            else if (c == '[')
            {
                return false;
            }
            else if (c == ']')
            {
                break;
            }
            else
            {
                hasContent |= c is not (' ' or '\t' or '\n' or '\r');
                i++;
                count++;
            }
        }

        if (!hasContent || count > MaxLabelLength)
        {
            return false;
        }

        string label = text.Substring(start + 1, i - start - 1);
        i++;
        if (i >= length || text[i] != ':')
        {
            return false;
        }

        i++;

        // Destination.
        i = SkipSpacesAndOneLineEnding(text, i);
        if (!TryReadDestination(text, i, out string? destinationRaw, out int destinationEnd))
        {
            return false;
        }

        // Title, which needs white space before it and may start on the next line.
        int afterDestination = destinationEnd;
        int titleStart = SkipSpacesAndOneLineEnding(text, afterDestination);
        string? title = null;
        if (titleStart != afterDestination && TryReadTitle(text, titleStart, out string? titleRaw, out int titleEnd))
        {
            int afterTitle = SkipSpacesAndTabs(text, titleEnd);
            if (afterTitle >= length || text[afterTitle] == '\n')
            {
                result = new ParsedLinkReferenceDefinition(
                    label,
                    CharacterReferences.Resolve(destinationRaw!),
                    CharacterReferences.Resolve(titleRaw!),
                    titleEnd,
                    afterTitle < length ? afterTitle + 1 : length);
                return true;
            }
        }

        // No title, or one that is not alone on its line: the definition may still end after the destination.
        int afterSpaces = SkipSpacesAndTabs(text, afterDestination);
        if (afterSpaces < length && text[afterSpaces] != '\n')
        {
            return false;
        }

        result = new ParsedLinkReferenceDefinition(
            label,
            CharacterReferences.Resolve(destinationRaw!),
            title,
            afterDestination,
            afterSpaces < length ? afterSpaces + 1 : length);
        return true;
    }

    private static int SkipSpacesAndTabs(string text, int i)
    {
        while (i < text.Length && text[i] is ' ' or '\t')
        {
            i++;
        }

        return i;
    }

    private static int SkipSpacesAndOneLineEnding(string text, int i)
    {
        i = SkipSpacesAndTabs(text, i);
        if (i < text.Length && text[i] == '\n')
        {
            i = SkipSpacesAndTabs(text, i + 1);
        }

        return i;
    }

    private static bool TryReadDestination(string text, int start, out string? raw, out int end)
    {
        raw = null;
        end = start;
        int length = text.Length;
        if (start >= length)
        {
            return false;
        }

        if (text[start] == '<')
        {
            int j = start + 1;
            while (j < length)
            {
                char c = text[j];
                if (c == '\\' && j + 1 < length && CharacterReferences.IsEscapable(text[j + 1]))
                {
                    j += 2;
                }
                else if (c is '<' or '\n')
                {
                    return false;
                }
                else if (c == '>')
                {
                    raw = text.Substring(start + 1, j - start - 1);
                    end = j + 1;
                    return true;
                }
                else
                {
                    j++;
                }
            }

            return false;
        }

        int k = start;
        int depth = 0;
        while (k < length)
        {
            char c = text[k];
            if (c == '\\' && k + 1 < length && CharacterReferences.IsEscapable(text[k + 1]))
            {
                k += 2;
            }
            else if (c <= ' ' || c == '\u007F')
            {
                break;
            }
            else if (c == '(')
            {
                depth++;
                k++;
            }
            else if (c == ')')
            {
                if (depth == 0)
                {
                    break;
                }

                depth--;
                k++;
            }
            else
            {
                k++;
            }
        }

        if (k == start || depth != 0)
        {
            return false;
        }

        raw = text.Substring(start, k - start);
        end = k;
        return true;
    }

    private static bool TryReadTitle(string text, int start, out string? raw, out int end)
    {
        raw = null;
        end = start;
        if (start >= text.Length)
        {
            return false;
        }

        char open = text[start];
        char close = open switch
        {
            '"' => '"',
            '\'' => '\'',
            '(' => ')',
            _ => '\0',
        };
        if (close == '\0')
        {
            return false;
        }

        int j = start + 1;
        while (j < text.Length)
        {
            char c = text[j];
            if (c == '\\' && j + 1 < text.Length && CharacterReferences.IsEscapable(text[j + 1]))
            {
                j += 2;
            }
            else if (c == close)
            {
                raw = text.Substring(start + 1, j - start - 1);
                end = j + 1;
                return true;
            }
            else if (open == '(' && c == '(')
            {
                return false;
            }
            else
            {
                j++;
            }
        }

        return false;
    }
}
