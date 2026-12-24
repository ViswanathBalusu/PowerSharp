// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Highlighting;

/// <summary>The lexer of XML: comments, the names of tags, instructions and declarations as keywords, and attribute values as strings. Text and CDATA stay plain.</summary>
internal sealed class XmlLexer : ICodeLexer
{
    /// <inheritdoc/>
    public IReadOnlyList<CodeToken> Read(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var tokens = new List<CodeToken>();
        int position = 0;
        while (code.IndexOf('<', position) is >= 0 and int start)
        {
            ReadOnlySpan<char> rest = code.AsSpan(start);
            if (rest.StartsWith("<!--", StringComparison.Ordinal))
            {
                int length = LengthTo(rest, "-->", 4);
                tokens.Add(new CodeToken(TokenClass.Comment, start, length));
                position = start + length;
            }
            else if (rest.StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                position = start + LengthTo(rest, "]]>", 9);
            }
            else
            {
                position = ReadTag(code, start, tokens);
            }
        }

        return tokens;
    }

    private static int LengthTo(ReadOnlySpan<char> rest, string end, int from)
    {
        int index = rest[from..].IndexOf(end, StringComparison.Ordinal);
        return index < 0 ? rest.Length : from + index + end.Length;
    }

    // Returns the position after the tag. A "<" that starts no tag is text.
    private static int ReadTag(string code, int start, List<CodeToken> tokens)
    {
        int i = start + 1;
        if (i < code.Length && code[i] is '/' or '?' or '!')
        {
            i++;
        }

        int name = i;
        while (i < code.Length && (char.IsLetterOrDigit(code[i]) || code[i] is '_' or ':' or '-' or '.'))
        {
            i++;
        }

        if (i == name)
        {
            return i;
        }

        tokens.Add(new CodeToken(TokenClass.Keyword, name, i - name));
        while (i < code.Length && code[i] is not ('>' or '<'))
        {
            if (code[i] is not ('"' or '\''))
            {
                i++;
                continue;
            }

            int end = code.IndexOf(code[i], i + 1);
            int length = (end < 0 ? code.Length : end + 1) - i;
            tokens.Add(new CodeToken(TokenClass.String, i, length));
            i += length;
        }

        return i;
    }
}
