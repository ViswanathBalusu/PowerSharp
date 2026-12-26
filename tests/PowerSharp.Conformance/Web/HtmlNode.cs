// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.Conformance.Web;

/// <summary>An element of a page, or a text in one, for the checks of the web exports. It shares no code with the exporter.</summary>
internal sealed class HtmlNode
{
    private static readonly HashSet<string> s_void = ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"];
    private static readonly HashSet<string> s_raw = ["script", "style"];
    private static readonly HashSet<string> s_text = ["title", "textarea"];

    private HtmlNode(string name, HtmlNode? parent, int line)
    {
        Name = name;
        Parent = parent;
        Line = line;
        IsForeign = name is "svg" or "math" || (parent is { IsForeign: true } && parent.Name is not ("foreignObject" or "annotation-xml"));
    }

    /// <summary>Gets the name; that of a text is <c>#text</c> and that of the page <c>#document</c>.</summary>
    public string Name { get; }

    public HtmlNode? Parent { get; }

    public int Line { get; }

    /// <summary>Gets whether the element is one of SVG or MathML.</summary>
    public bool IsForeign { get; }

    public bool IsText => Name == "#text";

    /// <summary>Gets the characters of a text, with the references read.</summary>
    public string Value { get; private set; } = string.Empty;

    public Dictionary<string, string> Attributes { get; } = new(StringComparer.Ordinal);

    public List<HtmlNode> Children { get; } = [];

    public IEnumerable<HtmlNode> Elements => Children.Where(static child => !child.IsText);

    public string? this[string attribute] => Attributes.GetValueOrDefault(attribute);

    /// <summary>Reads a page as the HTML standard writes one: with a doctype, an end tag for each element that is not void, and quoted values. What browsers repair is an error.</summary>
    /// <param name="page">The markup.</param>
    /// <param name="errors">Gets what is wrong, with its line.</param>
    /// <returns>The document.</returns>
    public static HtmlNode Parse(string page, List<string> errors)
    {
        var reader = new Reader(page, errors);
        return reader.Read();
    }

    /// <summary>Gets the elements in this one, in the order of the page.</summary>
    public IEnumerable<HtmlNode> Descendants()
    {
        var pending = new Stack<HtmlNode>(Elements.Reverse());
        while (pending.TryPop(out HtmlNode? node))
        {
            yield return node;
            foreach (HtmlNode child in node.Elements.Reverse())
            {
                pending.Push(child);
            }
        }
    }

    public IEnumerable<HtmlNode> Ancestors()
    {
        for (HtmlNode? node = Parent; node is not null; node = node.Parent)
        {
            yield return node;
        }
    }

    /// <summary>Gets the characters of all texts in this element, without scripts and styles.</summary>
    public string Text()
    {
        if (IsText)
        {
            return Value;
        }

        return Name is "script" or "style" ? string.Empty : string.Concat(Children.Select(static child => child.Text()));
    }

    /// <summary>Gets the words of an attribute that is a list.</summary>
    public string[] Words(string attribute)
    {
        return this[attribute]?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
    }

    public override string ToString()
    {
        return IsText ? Value : "<" + Name + (this["id"] is { } id ? " id=\"" + id + "\"" : string.Empty) + "> in line " + Line.ToString(CultureInfo.InvariantCulture);
    }

    private sealed class Reader(string page, List<string> errors)
    {
        private int _at;
        private int _line = 1;
        private int _counted;

        public HtmlNode Read()
        {
            var document = new HtmlNode("#document", null, 1);
            const string Doctype = "<!DOCTYPE html>";
            if (page.StartsWith(Doctype, StringComparison.OrdinalIgnoreCase))
            {
                _at = Doctype.Length;
            }
            else
            {
                Fail("The page does not start with <!DOCTYPE html>.");
            }

            HtmlNode parent = document;
            while (_at < page.Length)
            {
                if (page[_at] != '<')
                {
                    int next = page.IndexOf('<', _at);
                    AddText(parent, page[_at..(next < 0 ? page.Length : next)], hasReferences: true);
                    _at = next < 0 ? page.Length : next;
                }
                else if (Is("<!--"))
                {
                    int end = page.IndexOf("-->", _at + 4, StringComparison.Ordinal);
                    if (end < 0)
                    {
                        Fail("A comment has no end.");
                        break;
                    }

                    string comment = page[(_at + 4)..end];
                    if (comment.StartsWith('>') || comment.StartsWith("->", StringComparison.Ordinal) || comment.Contains("<!--", StringComparison.Ordinal) || comment.Contains("--!>", StringComparison.Ordinal))
                    {
                        Fail("A comment has characters that end or begin one.");
                    }

                    _at = end + 3;
                }
                else if (Is("</"))
                {
                    parent = ReadEnd(parent);
                }
                else if (_at + 1 < page.Length && char.IsAsciiLetter(page[_at + 1]))
                {
                    parent = ReadStart(parent);
                }
                else
                {
                    Fail("A < is not written as a reference.");
                    AddText(parent, "<", hasReferences: false);
                    _at++;
                }
            }

            if (parent != document)
            {
                Fail(parent + " has no end tag.");
            }

            return document;
        }

        private HtmlNode ReadEnd(HtmlNode parent)
        {
            int end = page.IndexOf('>', _at);
            if (end < 0)
            {
                Fail("A tag has no end.");
                _at = page.Length;
                return parent;
            }

            string name = page[(_at + 2)..end];
            HtmlNode? open = parent;
            while (open is not null && open.Name != name)
            {
                open = open.Parent;
            }

            if (open != parent)
            {
                Fail(open is null ? "</" + name + "> ends nothing." : "</" + name + "> ends " + parent + " too.");
            }

            _at = end + 1;
            return open?.Parent ?? parent;
        }

        private HtmlNode ReadStart(HtmlNode parent)
        {
            Count();
            int start = ++_at;
            while (_at < page.Length && !IsSpace(page[_at]) && page[_at] is not ('>' or '/'))
            {
                _at++;
            }

            var node = new HtmlNode(page[start.._at], parent, _line);
            parent.Children.Add(node);
            while (true)
            {
                int before = _at;
                SkipSpace();
                if (_at >= page.Length)
                {
                    Fail(node + " has no end.");
                    return parent;
                }

                if (page[_at] == '>')
                {
                    _at++;
                    break;
                }

                if (Is("/>"))
                {
                    _at += 2;
                    if (node.IsForeign || s_void.Contains(node.Name))
                    {
                        return parent;
                    }

                    Fail(node + " is closed as in XML.");
                    break;
                }

                if (_at == before)
                {
                    Fail(node + " has no space before an attribute.");
                }

                ReadAttribute(node);
            }

            if (s_void.Contains(node.Name) && !node.IsForeign)
            {
                return parent;
            }

            if (!node.IsForeign && (s_raw.Contains(node.Name) || s_text.Contains(node.Name)))
            {
                int end = page.IndexOf("</" + node.Name, _at, StringComparison.OrdinalIgnoreCase);
                if (end < 0)
                {
                    Fail(node + " has no end tag.");
                    end = page.Length;
                }

                AddText(node, page[_at..end], hasReferences: s_text.Contains(node.Name));
                _at = end;
            }

            return node;
        }

        private void ReadAttribute(HtmlNode node)
        {
            int start = _at;
            while (_at < page.Length && !IsSpace(page[_at]) && page[_at] is not ('>' or '/' or '='))
            {
                if (page[_at] is '"' or '\'' or '<')
                {
                    Fail(node + " has a name of an attribute with " + page[_at] + ".");
                }

                _at++;
            }

            string name = page[start.._at];
            string value = string.Empty;
            if (name.Length == 0)
            {
                Fail(node + " has an attribute without a name.");
                _at++;
                return;
            }

            if (_at < page.Length && page[_at] == '=')
            {
                _at++;
                char quote = _at < page.Length ? page[_at] : ' ';
                int end = quote is '"' or '\'' ? page.IndexOf(quote, _at + 1) : -1;
                if (end < 0)
                {
                    Fail(node + " has the attribute " + name + " without quotes.");
                    return;
                }

                value = Decode(page[(_at + 1)..end]);
                _at = end + 1;
            }

            if (!node.Attributes.TryAdd(name, value))
            {
                Fail(node + " has the attribute " + name + " twice.");
            }
        }

        private void AddText(HtmlNode parent, string text, bool hasReferences)
        {
            Count();
            string value = hasReferences ? Decode(text) : text;
            if (value.Any(static c => c is '\0' or '\uFFFE' or '\uFFFF' || (char.IsControl(c) && c is not ('\t' or '\n' or '\r' or '\f'))))
            {
                Fail("A text in " + parent + " has a control character.");
            }

            if (parent.Name is "#document" or "html" && !string.IsNullOrWhiteSpace(value))
            {
                Fail("There is text outside the body.");
            }

            if (value.Length > 0)
            {
                parent.Children.Add(new HtmlNode("#text", parent, _line) { Value = value });
            }
        }

        // The references that the export writes. Any other & would be read by a browser as something else than it is.
        private string Decode(string text)
        {
            int at = text.IndexOf('&', StringComparison.Ordinal);
            if (at < 0)
            {
                return text;
            }

            var result = new StringBuilder(text.Length);
            int from = 0;
            for (; at >= 0; at = text.IndexOf('&', from))
            {
                _ = result.Append(text, from, at - from);
                int end = text.IndexOf(';', at);
                string name = end < 0 || end - at > 10 ? string.Empty : text[(at + 1)..end];
                string? value = name switch
                {
                    "amp" => "&",
                    "lt" => "<",
                    "gt" => ">",
                    "quot" => "\"",
                    "apos" => "'",
                    "nbsp" => "\u00A0",
                    _ => ReadNumber(name),
                };
                if (value is null)
                {
                    Fail("An & is not a reference: " + text[at..Math.Min(text.Length, at + 20)]);
                }

                _ = result.Append(value ?? "&");
                from = value is null ? at + 1 : end + 1;
            }

            return result.Append(text, from, text.Length - from).ToString();
        }

        private static string? ReadNumber(string name)
        {
            if (!name.StartsWith('#'))
            {
                return null;
            }

            bool isHex = name.Length > 1 && name[1] is 'x' or 'X';
            return int.TryParse(name.AsSpan(isHex ? 2 : 1), isHex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int code) && Rune.IsValid(code) && code != 0
                ? new Rune(code).ToString()
                : null;
        }

        private bool Is(string text)
        {
            return string.CompareOrdinal(page, _at, text, 0, text.Length) == 0;
        }

        private void SkipSpace()
        {
            while (_at < page.Length && IsSpace(page[_at]))
            {
                _at++;
            }
        }

        private static bool IsSpace(char c)
        {
            return c is ' ' or '\t' or '\n' or '\r' or '\f';
        }

        private void Count()
        {
            int to = Math.Min(_at, page.Length);
            _line += page.AsSpan(_counted, to - _counted).Count('\n');
            _counted = to;
        }

        private void Fail(string message)
        {
            Count();
            errors.Add("line " + _line.ToString(CultureInfo.InvariantCulture) + ": " + message);
        }
    }
}
