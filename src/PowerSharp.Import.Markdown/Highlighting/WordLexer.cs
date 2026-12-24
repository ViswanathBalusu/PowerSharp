// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Highlighting;

/// <summary>A string literal of a language.</summary>
/// <param name="Open">What it starts with.</param>
/// <param name="Close">What it ends with.</param>
/// <param name="IsMultiline">Whether it goes on after the end of a line. Otherwise a literal without an end stops there.</param>
/// <param name="HasEscapes">Whether a backslash takes the next character with it.</param>
/// <param name="DoublesClose">Whether two closing marks stand for one.</param>
internal readonly record struct StringRule(string Open, string Close, bool IsMultiline = false, bool HasEscapes = true, bool DoublesClose = false);

/// <summary>What <see cref="WordLexer"/> has to know about a language.</summary>
internal sealed record WordLanguage
{
    /// <summary>Gets the keywords; case matters.</summary>
    public required HashSet<string> Keywords { get; init; }

    /// <summary>Gets the strings; the first one that fits counts, so longer marks come first.</summary>
    public required IReadOnlyList<StringRule> Strings { get; init; }

    /// <summary>Gets what starts a comment to the end of the line, or <see langword="null"/>.</summary>
    public string? LineComment { get; init; }

    /// <summary>Gets a value indicating whether a line comment starts only at the start of a word, as in a shell, where <c>$#</c> is no comment.</summary>
    public bool CommentNeedsSpace { get; init; }

    /// <summary>Gets a value indicating whether <c>/* … */</c> is a comment.</summary>
    public bool HasBlockComments { get; init; }

    /// <summary>Gets a value indicating whether a slash where a value is expected starts a regular expression.</summary>
    public bool HasRegularExpressions { get; init; }

    /// <summary>Gets a value indicating whether three or more quotes start a string that as many quotes end.</summary>
    public bool HasRawStrings { get; init; }

    /// <summary>Gets a value indicating whether a hyphen belongs to a word, as in the names of shell commands.</summary>
    public bool WordsHaveHyphens { get; init; }

    /// <summary>Gets a value indicating whether a line that starts with <c>#</c> begins with a keyword, as the directives of C# do.</summary>
    public bool HasDirectives { get; init; }
}

/// <summary>The lexer of the languages that are made of words, strings, comments and numbers: C#, JSON, Python, JavaScript and shell.</summary>
internal sealed class WordLexer(WordLanguage language) : ICodeLexer
{
    // Bounds on looking ahead for something that may not be there, so that the time stays linear.
    private const int MaxRegexLength = 1_000;
    private const int MaxDollars = 8;

    /// <inheritdoc/>
    public IReadOnlyList<CodeToken> Read(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var tokens = new List<CodeToken>();
        int position = 0;

        // The last character that is no white space, and whether it ended a value: a slash after a value divides.
        bool afterValue = false;
        while (position < code.Length)
        {
            char c = code[position];
            if (char.IsWhiteSpace(c))
            {
                position++;
                continue;
            }

            int start = position;
            if (IsComment(code, position, out int length))
            {
                Add(TokenClass.Comment, length);
            }
            else if (StringLength(code, position) is > 0 and int text)
            {
                Add(TokenClass.String, text);
                afterValue = true;
            }
            else if (language.HasRegularExpressions && c == '/' && !afterValue && RegexLength(code, position) is > 0 and int regex)
            {
                Add(TokenClass.String, regex);
                afterValue = true;
            }
            else if (char.IsAsciiDigit(c) || (c == '.' && position + 1 < code.Length && char.IsAsciiDigit(code[position + 1])))
            {
                Add(TokenClass.Number, NumberLength(code, position));
                afterValue = true;
            }
            else if (IsWordStart(c))
            {
                int end = WordEnd(code, position);
                bool isKeyword = language.Keywords.Contains(code[position..end]) && !(position > 0 && code[position - 1] is '.' or '$' or '@');
                if (isKeyword)
                {
                    Add(TokenClass.Keyword, end - position);
                }

                position = end;
                afterValue = !isKeyword;
            }
            else if (language.HasDirectives && c == '#' && IsFirstOfLine(code, position))
            {
                int end = position + 1;
                while (end < code.Length && char.IsAsciiLetter(code[end]))
                {
                    end++;
                }

                Add(TokenClass.Keyword, end - position);
            }
            else
            {
                position++;
                afterValue = c is ')' or ']' or '}';
            }

            void Add(TokenClass kind, int count)
            {
                tokens.Add(new CodeToken(kind, start, count));
                position = start + count;
            }
        }

        return tokens;
    }

    private bool IsComment(string code, int position, out int length)
    {
        ReadOnlySpan<char> rest = code.AsSpan(position);
        if (language.LineComment is { } mark && rest.StartsWith(mark, StringComparison.Ordinal)
            && (!language.CommentNeedsSpace || position == 0 || char.IsWhiteSpace(code[position - 1]) || code[position - 1] is ';' or '(' or ')'))
        {
            int end = rest.IndexOf('\n');
            length = end < 0 ? rest.Length : end;
            return true;
        }

        if (language.HasBlockComments && rest.StartsWith("/*", StringComparison.Ordinal))
        {
            int end = rest[2..].IndexOf("*/", StringComparison.Ordinal);
            length = end < 0 ? rest.Length : end + 4;
            return true;
        }

        length = 0;
        return false;
    }

    private int StringLength(string code, int position)
    {
        ReadOnlySpan<char> rest = code.AsSpan(position);
        if (language.HasRawStrings && RawStringLength(rest) is > 0 and int raw)
        {
            return raw;
        }

        foreach (StringRule rule in language.Strings)
        {
            if (!rest.StartsWith(rule.Open, StringComparison.Ordinal))
            {
                continue;
            }

            int i = rule.Open.Length;
            while (i < rest.Length)
            {
                if (rule.HasEscapes && rest[i] == '\\')
                {
                    i += 2;
                }
                else if (rest[i] == '\n' && !rule.IsMultiline)
                {
                    return i;
                }
                else if (rest[i..].StartsWith(rule.Close, StringComparison.Ordinal))
                {
                    i += rule.Close.Length;
                    if (!rule.DoublesClose || !rest[i..].StartsWith(rule.Close, StringComparison.Ordinal))
                    {
                        return i;
                    }

                    i += rule.Close.Length;
                }
                else
                {
                    i++;
                }
            }

            return rest.Length;
        }

        return 0;
    }

    // Dollar signs, three or more quotes, and everything up to as many quotes.
    private static int RawStringLength(ReadOnlySpan<char> rest)
    {
        int dollars = rest[..Math.Min(rest.Length, MaxDollars + 1)].IndexOfAnyExcept('$');
        if (dollars < 0)
        {
            return 0;
        }

        int quotes = rest[dollars..].IndexOfAnyExcept('"');
        quotes = quotes < 0 ? rest.Length - dollars : quotes;
        if (quotes < 3)
        {
            return 0;
        }

        int start = dollars + quotes;
        int end = rest[start..].IndexOf(rest.Slice(dollars, quotes), StringComparison.Ordinal);
        return end < 0 ? rest.Length : start + end + quotes;
    }

    private static int RegexLength(string code, int position)
    {
        bool inClass = false;
        for (int i = position + 1; i < code.Length && i - position < MaxRegexLength && code[i] != '\n'; i++)
        {
            switch (code[i])
            {
                case '\\':
                    i++;
                    break;
                case '[':
                    inClass = true;
                    break;
                case ']':
                    inClass = false;
                    break;
                case '/' when !inClass && i > position + 1:
                    i++;
                    while (i < code.Length && char.IsAsciiLetter(code[i]))
                    {
                        i++;
                    }

                    return i - position;
                default:
                    break;
            }
        }

        return 0;
    }

    private static int NumberLength(string code, int position)
    {
        int i = position;
        bool isHex = code[i] == '0' && i + 1 < code.Length && code[i + 1] is 'x' or 'X';
        while (i < code.Length)
        {
            char c = code[i];
            bool isPart = char.IsAsciiLetterOrDigit(c) || c == '_'
                || (c == '.' && i + 1 < code.Length && char.IsAsciiDigit(code[i + 1]))
                || (c is '+' or '-' && !isHex && i > position && code[i - 1] is 'e' or 'E');
            if (!isPart)
            {
                break;
            }

            i++;
        }

        return i - position;
    }

    private static bool IsWordStart(char c)
    {
        return char.IsLetter(c) || c == '_';
    }

    private int WordEnd(string code, int position)
    {
        int i = position + 1;
        while (i < code.Length && (char.IsLetterOrDigit(code[i]) || code[i] == '_' || (language.WordsHaveHyphens && code[i] == '-')))
        {
            i++;
        }

        return i;
    }

    private static bool IsFirstOfLine(string code, int position)
    {
        int i = position - 1;
        while (i >= 0 && code[i] is ' ' or '\t')
        {
            i--;
        }

        return i < 0 || code[i] == '\n';
    }
}
