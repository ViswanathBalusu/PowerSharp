// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba.Risk;

/// <summary>Where a pattern matched in a <see cref="MacroLogicalLine"/>.</summary>
/// <param name="Start">The offset of the match in the line text.</param>
/// <param name="Length">The length of the match.</param>
/// <param name="Detail">What the pattern extracted from the match, or <see langword="null"/>.</param>
internal readonly record struct MacroMatch(int Start, int Length, string? Detail);

/// <summary>
/// Applies the patterns of the rule table to one logical line. It looks at characters only: it never evaluates, compiles or resolves
/// anything (FR-VBA-170), and every loop is bounded by the length of the line.
/// </summary>
internal static class MacroPatternMatcher
{
    /// <summary>Finds the first match of <paramref name="pattern"/> in <paramref name="line"/>.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="line">The prepared line.</param>
    /// <param name="match">The match, when there is one.</param>
    /// <returns><see langword="true"/> when the pattern matches.</returns>
    internal static bool TryMatch(MacroPattern pattern, MacroLogicalLine line, out MacroMatch match)
    {
        return pattern.Kind switch
        {
            MacroPatternKind.Identifier => TryIdentifier(pattern, line, out match),
            MacroPatternKind.ProgId => TryProgId(pattern, line, out match),
            MacroPatternKind.Sequence => TrySequence(pattern, line, out match),
            MacroPatternKind.Count => TryCount(pattern, line, out match),
            MacroPatternKind.Base64Literal => TryBase64(pattern, line, out match),
            MacroPatternKind.Procedure => TryProcedure(pattern, line, out match),
            MacroPatternKind.Declare => TryDeclare(pattern, line, out match),
            _ => NoMatch(out match),
        };
    }

    private static bool NoMatch(out MacroMatch match)
    {
        match = default;
        return false;
    }

    // ---- identifier

    private static bool TryIdentifier(MacroPattern pattern, MacroLogicalLine line, out MacroMatch match)
    {
        ReadOnlySpan<char> masked = line.Masked;
        string text = pattern.Texts[0];
        int from = 0;
        while (TryFindWord(masked, text, from, out int start))
        {
            int end = start + text.Length;
            if (!pattern.ArgumentMustBeComputed || HasComputedArgument(line, end))
            {
                match = new MacroMatch(start, text.Length, null);
                return true;
            }

            from = end;
        }

        return NoMatch(out match);
    }

    // A call has a computed argument when its first argument is something other than a string literal on its own. An empty argument
    // list has none.
    private static bool HasComputedArgument(MacroLogicalLine line, int end)
    {
        ReadOnlySpan<char> masked = line.Masked;
        int i = SkipBlanks(masked, end);
        if (i < masked.Length && masked[i] == '(')
        {
            i = SkipBlanks(masked, i + 1);
        }

        if (i >= masked.Length || masked[i] == ')')
        {
            return false;
        }

        if (masked[i] == '"' && line.TryGetLiteralAt(i, out MacroLiteral literal))
        {
            int after = SkipBlanks(masked, i + literal.Length);
            return !(after >= masked.Length || masked[after] is ',' or ')');
        }

        return true;
    }

    // ---- ProgID

    private static bool TryProgId(MacroPattern pattern, MacroLogicalLine line, out MacroMatch match)
    {
        ReadOnlySpan<char> masked = line.Masked;
        foreach (MacroLiteral literal in line.Literals)
        {
            if (!MatchesAny(pattern.Texts, line.ContentOf(literal)))
            {
                continue;
            }

            int i = literal.Start;
            while (i > 0 && masked[i - 1] is ' ' or '\t')
            {
                i--;
            }

            if (i == 0 || masked[i - 1] != '(')
            {
                continue;
            }

            i--;
            while (i > 0 && masked[i - 1] is ' ' or '\t')
            {
                i--;
            }

            int start = StartOfCreatorName(masked, i);
            if (start >= 0)
            {
                match = new MacroMatch(start, literal.Start + literal.Length - start, null);
                return true;
            }
        }

        return NoMatch(out match);
    }

    private static int StartOfCreatorName(ReadOnlySpan<char> masked, int end)
    {
        ReadOnlySpan<string> names = ["CreateObject", "GetObject"];
        foreach (string name in names)
        {
            int start = end - name.Length;
            if (start >= 0
                && masked.Slice(start, name.Length).Equals(name, StringComparison.OrdinalIgnoreCase)
                && (start == 0 || !MacroText.IsIdentifierChar(masked[start - 1])))
            {
                return start;
            }
        }

        return -1;
    }

    private static bool MatchesAny(string[] progIds, ReadOnlySpan<char> content)
    {
        foreach (string progId in progIds)
        {
            if (progId[^1] == '*')
            {
                if (content.StartsWith(progId.AsSpan(0, progId.Length - 1), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            else if (content.Equals(progId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // ---- sequence

    private static bool TrySequence(MacroPattern pattern, MacroLogicalLine line, out MacroMatch match)
    {
        ReadOnlySpan<char> masked = line.Masked;
        MacroSequenceElement[] elements = pattern.Elements;
        int searchFrom = 0;
        while (TryFindAnyWord(masked, elements[0].Alternatives, searchFrom, out int start, out int end))
        {
            int cursor = end;
            bool complete = true;
            for (int k = 1; k < elements.Length && complete; k++)
            {
                if (elements[k].GapBefore)
                {
                    complete = TryFindAnyWord(masked, elements[k].Alternatives, cursor, out _, out cursor);
                }
                else
                {
                    complete = TryMatchWordAt(masked, elements[k].Alternatives, SkipBlanks(masked, cursor), out cursor);
                }
            }

            if (complete)
            {
                match = new MacroMatch(start, cursor - start, null);
                return true;
            }

            searchFrom = start + 1;
        }

        return NoMatch(out match);
    }

    // ---- count

    private static bool TryCount(MacroPattern pattern, MacroLogicalLine line, out MacroMatch match)
    {
        ReadOnlySpan<char> masked = line.Masked;
        int total = 0;
        int first = int.MaxValue;
        int last = 0;
        foreach (string function in pattern.Texts)
        {
            int from = 0;
            while (TryFindWord(masked, function, from, out int start))
            {
                int end = start + function.Length;
                int i = end;
                if (i < masked.Length && masked[i] == '$')
                {
                    i++;
                }

                i = SkipBlanks(masked, i);
                if (i < masked.Length && masked[i] == '(')
                {
                    total++;
                    first = Math.Min(first, start);
                    last = Math.Max(last, end);
                }

                from = end;
            }
        }

        if (total >= pattern.Threshold)
        {
            match = new MacroMatch(first, last - first, null);
            return true;
        }

        return NoMatch(out match);
    }

    // ---- base64 literal

    private static bool TryBase64(MacroPattern pattern, MacroLogicalLine line, out MacroMatch match)
    {
        foreach (MacroLiteral literal in line.Literals)
        {
            if (literal.Terminated && LooksLikeBase64(line.ContentOf(literal), pattern.Threshold))
            {
                match = new MacroMatch(literal.Start, literal.Length, null);
                return true;
            }
        }

        return NoMatch(out match);
    }

    // Base64 text: only the 64 alphabet characters with up to two '=' of padding at the end, long enough, and with letters of both
    // cases and a digit in it, which keeps long ordinary words, identifiers and hexadecimal strings out.
    private static bool LooksLikeBase64(ReadOnlySpan<char> content, int minimumLength)
    {
        if (content.Length < minimumLength)
        {
            return false;
        }

        int padding = 0;
        while (padding < 2 && padding < content.Length && content[content.Length - 1 - padding] == '=')
        {
            padding++;
        }

        bool lower = false;
        bool upper = false;
        bool digit = false;
        for (int i = 0; i < content.Length - padding; i++)
        {
            char c = content[i];
            if (c is >= 'a' and <= 'z')
            {
                lower = true;
            }
            else if (c is >= 'A' and <= 'Z')
            {
                upper = true;
            }
            else if (c is >= '0' and <= '9')
            {
                digit = true;
            }
            else if (c is not ('+' or '/'))
            {
                return false;
            }
        }

        return lower && upper && digit;
    }

    // ---- procedure definitions

    private static bool TryProcedure(MacroPattern pattern, MacroLogicalLine line, out MacroMatch match)
    {
        ReadOnlySpan<char> text = line.Text;
        int start = SkipBlanks(text, 0);
        int i = start;
        i = SkipWords(text, i, ["Public", "Private", "Friend", "Static"]);
        if (!TryReadWord(text, i, out int keywordEnd, out ReadOnlySpan<char> keyword)
            || !(keyword.Equals("Sub", StringComparison.OrdinalIgnoreCase) || keyword.Equals("Function", StringComparison.OrdinalIgnoreCase)))
        {
            return NoMatch(out match);
        }

        int nameStart = SkipBlanks(text, keywordEnd);
        if (!TryReadWord(text, nameStart, out int nameEnd, out ReadOnlySpan<char> name))
        {
            return NoMatch(out match);
        }

        foreach (string candidate in pattern.Texts)
        {
            if (NameMatches(candidate, name))
            {
                match = new MacroMatch(start, nameEnd - start, null);
                return true;
            }
        }

        return NoMatch(out match);
    }

    private static bool NameMatches(string pattern, ReadOnlySpan<char> name)
    {
        if (pattern[0] == '*')
        {
            return name.Length > pattern.Length - 1 && name.EndsWith(pattern.AsSpan(1), StringComparison.OrdinalIgnoreCase);
        }

        if (pattern[^1] == '*')
        {
            return name.Length > pattern.Length - 1 && name.StartsWith(pattern.AsSpan(0, pattern.Length - 1), StringComparison.OrdinalIgnoreCase);
        }

        return name.Equals(pattern, StringComparison.OrdinalIgnoreCase);
    }

    // ---- declare statements

    private static bool TryDeclare(MacroPattern pattern, MacroLogicalLine line, out MacroMatch match)
    {
        ReadOnlySpan<char> text = line.Text;
        ReadOnlySpan<char> masked = line.Masked;
        int start = SkipBlanks(text, 0);
        int i = SkipWords(text, start, ["Public", "Private", "Global", "Friend"]);
        if (!TryReadWord(text, i, out i, out ReadOnlySpan<char> declare) || !declare.Equals("Declare", StringComparison.OrdinalIgnoreCase))
        {
            return NoMatch(out match);
        }

        i = SkipWords(text, SkipBlanks(text, i), ["PtrSafe"]);
        if (!TryReadWord(text, i, out i, out ReadOnlySpan<char> kind)
            || !(kind.Equals("Sub", StringComparison.OrdinalIgnoreCase) || kind.Equals("Function", StringComparison.OrdinalIgnoreCase)))
        {
            return NoMatch(out match);
        }

        if (!TryReadWord(text, SkipBlanks(text, i), out int nameEnd, out ReadOnlySpan<char> name))
        {
            return NoMatch(out match);
        }

        int end = nameEnd;
        string? library = null;
        string? alias = null;
        if (TryFindWord(masked, "Lib", nameEnd, out int libStart) && TryLiteralAfter(line, libStart + 3, out MacroLiteral libLiteral))
        {
            library = NormalizeLibrary(line.ContentOf(libLiteral));
            end = Math.Max(end, libLiteral.Start + libLiteral.Length);
            if (TryFindWord(masked, "Alias", libLiteral.Start + libLiteral.Length, out int aliasStart)
                && TryLiteralAfter(line, aliasStart + 5, out MacroLiteral aliasLiteral))
            {
                alias = line.ContentOf(aliasLiteral).ToString();
                end = Math.Max(end, aliasLiteral.Start + aliasLiteral.Length);
            }
        }

        if (pattern.Texts.Length > 0 && (library is null || !IsOneOf(pattern.Texts, library)))
        {
            return NoMatch(out match);
        }

        string function = alias is { Length: > 0 } ? alias : name.ToString();
        match = new MacroMatch(start, end - start, (library ?? "?") + "!" + function);
        return true;
    }

    private static bool TryLiteralAfter(MacroLogicalLine line, int offset, out MacroLiteral literal)
    {
        int i = SkipBlanks(line.Masked, offset);
        if (i < line.Masked.Length && line.Masked[i] == '"')
        {
            return line.TryGetLiteralAt(i, out literal);
        }

        literal = default;
        return false;
    }

    // The library without its directory and a .dll extension, so that "C:\Windows\System32\urlmon.dll" and "URLMON" compare equal.
    private static string NormalizeLibrary(ReadOnlySpan<char> content)
    {
        int separator = content.LastIndexOfAny('\\', '/');
        ReadOnlySpan<char> file = separator >= 0 ? content[(separator + 1)..] : content;
        if (file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            file = file[..^4];
        }

        return file.Trim().ToString();
    }

    private static bool IsOneOf(string[] libraries, string library)
    {
        foreach (string candidate in libraries)
        {
            if (string.Equals(candidate, library, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // ---- shared scanning helpers

    private static int SkipBlanks(ReadOnlySpan<char> text, int index)
    {
        while (index < text.Length && text[index] is ' ' or '\t')
        {
            index++;
        }

        return index;
    }

    private static bool TryReadWord(ReadOnlySpan<char> text, int index, out int end, out ReadOnlySpan<char> word)
    {
        end = index;
        while (end < text.Length && MacroText.IsIdentifierChar(text[end]))
        {
            end++;
        }

        word = text[index..end];
        return end > index;
    }

    // Steps over leading words from the list (modifiers) and returns the offset of the first word that is not one of them.
    private static int SkipWords(ReadOnlySpan<char> text, int index, ReadOnlySpan<string> words)
    {
        while (true)
        {
            int start = SkipBlanks(text, index);
            if (!TryReadWord(text, start, out int end, out ReadOnlySpan<char> word))
            {
                return start;
            }

            bool found = false;
            foreach (string candidate in words)
            {
                if (word.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return start;
            }

            index = end;
        }
    }

    // Finds the next occurrence of the word, compared without regard to case. A text that starts with an identifier character must not
    // follow one, and the end of the match must not be followed by one; a text that starts with a dot (a member access) can follow
    // anything.
    private static bool TryFindWord(ReadOnlySpan<char> masked, string word, int from, out int start)
    {
        while (from <= masked.Length - word.Length)
        {
            int index = masked[from..].IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                break;
            }

            int candidate = from + index;
            int end = candidate + word.Length;
            bool beforeOk = !MacroText.IsIdentifierChar(word[0]) || candidate == 0 || !MacroText.IsIdentifierChar(masked[candidate - 1]);
            bool afterOk = end == masked.Length || !MacroText.IsIdentifierChar(masked[end]);
            if (beforeOk && afterOk)
            {
                start = candidate;
                return true;
            }

            from = candidate + 1;
        }

        start = -1;
        return false;
    }

    private static bool TryFindAnyWord(ReadOnlySpan<char> masked, string[] words, int from, out int start, out int end)
    {
        start = int.MaxValue;
        end = 0;
        foreach (string word in words)
        {
            if (TryFindWord(masked, word, from, out int found) && found < start)
            {
                start = found;
                end = found + word.Length;
            }
        }

        return start != int.MaxValue;
    }

    private static bool TryMatchWordAt(ReadOnlySpan<char> masked, string[] words, int index, out int end)
    {
        foreach (string word in words)
        {
            end = index + word.Length;
            if (end <= masked.Length
                && masked.Slice(index, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase)
                && (end == masked.Length || !MacroText.IsIdentifierChar(masked[end])))
            {
                return true;
            }
        }

        end = index;
        return false;
    }
}
