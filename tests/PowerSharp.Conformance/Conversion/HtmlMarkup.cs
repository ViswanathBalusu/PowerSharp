// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Conformance.Conversion;

/// <summary>
/// The rules of the HTML Living Standard (section 13.1, writing HTML documents) that a page can break without a browser showing it: the document type, tags that close what is open, elements without
/// content that have no end tag, attributes that are quoted and there once, IDs that are unique, and an ampersand that begins a character reference. It is no parser of any page: what the exporters
/// never write, such as an end tag that is left out, is a fault here.
/// </summary>
internal static class HtmlMarkup
{
    private static readonly HashSet<string> s_void = new(StringComparer.Ordinal) { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr" };

    /// <summary>Checks a page.</summary>
    /// <param name="page">The text of the page.</param>
    /// <returns>The faults, each with its position; at most twenty.</returns>
    public static IReadOnlyList<string> Validate(string page)
    {
        const int MaxFaults = 20;
        var faults = new List<string>();
        var open = new Stack<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!page.StartsWith("<!DOCTYPE html>", StringComparison.OrdinalIgnoreCase))
        {
            faults.Add("The page does not begin with its document type.");
            return faults;
        }

        int at = "<!DOCTYPE html>".Length;
        while (at < page.Length && faults.Count < MaxFaults)
        {
            int tag = page.IndexOf('<', at);
            CheckReferences(page[at..(tag < 0 ? page.Length : tag)], at, faults);
            if (tag < 0)
            {
                break;
            }

            if (page.AsSpan(tag).StartsWith("<!--"))
            {
                int end = page.IndexOf("-->", tag + 4, StringComparison.Ordinal);
                at = end < 0 ? page.Length : end + 3;
                if (end < 0)
                {
                    faults.Add(Fault("a comment without an end", tag));
                }
            }
            else if (page.AsSpan(tag).StartsWith("</"))
            {
                int end = page.IndexOf('>', tag);
                string name = end < 0 ? string.Empty : page[(tag + 2)..end].TrimEnd();
                if (end < 0 || open.Count == 0 || open.Peek() != name)
                {
                    faults.Add(Fault("</" + name + "> where " + (open.Count == 0 ? "nothing" : "<" + open.Peek() + ">") + " is open", tag));
                    return faults;
                }

                _ = open.Pop();
                at = end + 1;
            }
            else
            {
                at = StartTag(page, tag, open, ids, faults);
            }
        }

        if (open.Count > 0 && faults.Count == 0)
        {
            faults.Add("These elements are not closed: " + string.Join(' ', open));
        }

        return faults;
    }

    private static int StartTag(string page, int tag, Stack<string> open, HashSet<string> ids, List<string> faults)
    {
        int at = tag + 1;
        string name = ReadName(page, ref at);
        if (name.Length == 0)
        {
            faults.Add(Fault("'<' that begins no tag", tag));
            return at;
        }

        var attributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            int before = at;
            while (at < page.Length && char.IsWhiteSpace(page[at]))
            {
                at++;
            }

            if (at >= page.Length)
            {
                faults.Add(Fault("a tag without an end", tag));
                return at;
            }

            if (page[at] == '>')
            {
                at++;
                return s_void.Contains(name) ? at : Enter(page, name, at, open, faults);
            }

            if (page.AsSpan(at).StartsWith("/>"))
            {
                // Only elements of SVG and MathML, and those without content, may end like this.
                if (!s_void.Contains(name) && !open.Contains("svg") && !open.Contains("math"))
                {
                    faults.Add(Fault("<" + name + "/> is not closed by its slash", tag));
                }

                return at + 2;
            }

            int start = at;
            string attribute = ReadName(page, ref at);
            if (attribute.Length == 0 || before == start)
            {
                faults.Add(Fault("a character that is not allowed in <" + name + ">", start));
                return page.Length;
            }

            if (!attributes.Add(attribute))
            {
                faults.Add(Fault("the attribute " + attribute + " twice in <" + name + ">", start));
            }

            if (at < page.Length && page[at] == '=')
            {
                char quote = at + 1 < page.Length ? page[at + 1] : ' ';
                int end = quote is '"' or '\'' ? page.IndexOf(quote, at + 2) : -1;
                if (end < 0)
                {
                    faults.Add(Fault("the value of " + attribute + " has no quotes", start));
                    return page.Length;
                }

                string value = page[(at + 2)..end];
                CheckReferences(value, at + 2, faults);
                if (attribute == "id" && !ids.Add(value))
                {
                    faults.Add(Fault("the ID " + value + " twice", start));
                }

                at = end + 1;
            }
        }
    }

    // The content of a script and of a style is no markup.
    private static int Enter(string page, string name, int at, Stack<string> open, List<string> faults)
    {
        if (name is not ("script" or "style"))
        {
            open.Push(name);
            return at;
        }

        string endTag = "</" + name + ">";
        int end = page.IndexOf(endTag, at, StringComparison.OrdinalIgnoreCase);
        if (end < 0)
        {
            faults.Add(Fault("<" + name + "> without an end", at));
            return page.Length;
        }

        return end + endTag.Length;
    }

    private static string ReadName(string page, ref int at)
    {
        int start = at;
        while (at < page.Length && (char.IsAsciiLetterOrDigit(page[at]) || page[at] is '-' or '_' or ':' or '.'))
        {
            at++;
        }

        return page[start..at];
    }

    private static void CheckReferences(string text, int at, List<string> faults)
    {
        for (int i = text.IndexOf('&', StringComparison.Ordinal); i >= 0; i = text.IndexOf('&', i + 1))
        {
            int end = text.IndexOf(';', i);
            string reference = end < 0 ? string.Empty : text[(i + 1)..end];
            bool isValid = reference.StartsWith("#x", StringComparison.Ordinal) ? reference.Length > 2 && reference[2..].All(char.IsAsciiHexDigit)
                : reference.StartsWith('#') ? reference.Length > 1 && reference[1..].All(char.IsAsciiDigit)
                : reference.Length > 0 && reference.All(char.IsAsciiLetterOrDigit);
            if (!isValid)
            {
                faults.Add(Fault("'&' that begins no character reference", at + i));
            }
        }
    }

    private static string Fault(string text, int at)
    {
        return FormattableString.Invariant($"{text} at {at}");
    }
}
