// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Net;
using System.Text;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// Leaves the namespace declarations out of kept XML that say what is in scope already. A reader gives the text of an element the declarations that it inherits, and gives them at the first use; without this, the text would
/// have more of them after each load and save.
/// </summary>
internal static class InheritedDeclarations
{
    private const string Declaration = "xmlns";

    /// <summary>Gets the text without those declarations. Everything else stays as it is, to the character.</summary>
    /// <param name="text">Well-formed elements, as an XML reader or writer gave them.</param>
    /// <param name="lookupNamespace">Gives the namespace that a prefix has where the text is written, or <see langword="null"/>.</param>
    /// <returns>The text.</returns>
    public static string Remove(string text, Func<string, string?> lookupNamespace)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(lookupNamespace);
        if (!text.Contains(Declaration, StringComparison.Ordinal))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        List<(string Prefix, string NamespaceUri)> scope = [];
        var elements = new Stack<int>();
        int copied = 0;
        int position = 0;
        while ((position = text.IndexOf('<', position)) >= 0)
        {
            ReadOnlySpan<char> rest = text.AsSpan(position);
            if (rest.StartsWith("<!--"))
            {
                position = After(text, "-->", position);
            }
            else if (rest.StartsWith("<![CDATA["))
            {
                position = After(text, "]]>", position);
            }
            else if (rest.StartsWith("<?"))
            {
                position = After(text, "?>", position);
            }
            else if (rest.StartsWith("</"))
            {
                position = After(text, ">", position);
                if (elements.TryPop(out int count))
                {
                    scope.RemoveRange(count, scope.Count - count);
                }
            }
            else
            {
                ReadStartTag();
            }
        }

        return copied == 0 ? text : result.Append(text, copied, text.Length - copied).ToString();

        void ReadStartTag()
        {
            int outer = scope.Count;
            while (position < text.Length && !IsSpace(text[position]) && text[position] is not ('/' or '>'))
            {
                position++;
            }

            while (position < text.Length)
            {
                int start = position;
                while (position < text.Length && IsSpace(text[position]))
                {
                    position++;
                }

                if (position >= text.Length || text[position] is '/' or '>')
                {
                    break;
                }

                int equals = text.IndexOf('=', position);
                int open = equals < 0 ? -1 : text.AsSpan(equals).IndexOfAny('"', '\'');
                int close = open < 0 ? -1 : text.IndexOf(text[equals + open], equals + open + 1);
                if (close < 0)
                {
                    position = text.Length;
                    return;
                }

                ReadOnlySpan<char> name = text.AsSpan(position, equals - position).TrimEnd();
                position = close + 1;
                if (!name.StartsWith(Declaration) || (name.Length > Declaration.Length && name[Declaration.Length] != ':'))
                {
                    continue;
                }

                string prefix = name.Length > Declaration.Length ? name[(Declaration.Length + 1)..].ToString() : string.Empty;
                string namespaceUri = WebUtility.HtmlDecode(text[(equals + open + 1)..close]);
                if (Find(prefix, outer) == namespaceUri)
                {
                    _ = result.Append(text, copied, start - copied);
                    copied = position;
                }
                else
                {
                    scope.Add((prefix, namespaceUri));
                }
            }

            if (position < text.Length && text[position] == '/')
            {
                scope.RemoveRange(outer, scope.Count - outer);
            }
            else
            {
                elements.Push(outer);
            }

            position = After(text, ">", position);
        }

        // Only what the elements around the tag declare is inherited.
        string Find(string prefix, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                if (scope[i].Prefix == prefix)
                {
                    return scope[i].NamespaceUri;
                }
            }

            return lookupNamespace(prefix) ?? string.Empty;
        }
    }

    private static bool IsSpace(char character)
    {
        return character is ' ' or '\t' or '\r' or '\n';
    }

    private static int After(string text, string end, int position)
    {
        int found = text.IndexOf(end, Math.Min(position, text.Length), StringComparison.Ordinal);
        return found < 0 ? text.Length : found + end.Length;
    }
}
