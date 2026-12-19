// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Formats.InkML;

/// <summary>What an element found by <see cref="InkMarkup"/> is.</summary>
internal enum InkTagKind
{
    /// <summary>An element that edits never touch, with everything in it.</summary>
    Other = 0,

    /// <summary>The <c>ink</c> root.</summary>
    Root,

    /// <summary>A <c>definitions</c> child of the root.</summary>
    Definitions,

    /// <summary>A <c>trace</c> that is drawn: a child of the root or of a drawn group.</summary>
    Trace,

    /// <summary>A <c>traceGroup</c> that is drawn.</summary>
    Group,

    /// <summary>A <c>traceView</c> of the root or of a drawn group.</summary>
    View,
}

/// <summary>An attribute in the text of a part.</summary>
/// <param name="Start">The index of the white space before the name.</param>
/// <param name="End">The index after the closing quote.</param>
/// <param name="Name">The name as written.</param>
/// <param name="Value">The value, with character and predefined entity references resolved.</param>
internal sealed record InkTagAttribute(int Start, int End, string Name, string Value);

/// <summary>An element in the text of a part, with the positions that a splice needs.</summary>
internal sealed class InkTag
{
    /// <summary>Gets what the element is.</summary>
    public required InkTagKind Kind { get; init; }

    /// <summary>Gets the enclosing element, or <see langword="null"/> for the root.</summary>
    public required InkTag? Parent { get; init; }

    /// <summary>Gets the index of the <c>&lt;</c> of the start tag.</summary>
    public required int Start { get; init; }

    /// <summary>Gets the index of the qualified name.</summary>
    public required int NameStart { get; init; }

    /// <summary>Gets the index after the qualified name.</summary>
    public required int NameEnd { get; init; }

    /// <summary>Gets the prefix with its colon, or an empty string.</summary>
    public required string Prefix { get; init; }

    /// <summary>Gets the attributes in order.</summary>
    public required IReadOnlyList<InkTagAttribute> Attributes { get; init; }

    /// <summary>Gets a value indicating whether the element is written as an empty-element tag.</summary>
    public required bool IsEmpty { get; init; }

    /// <summary>Gets the index after the start tag.</summary>
    public required int ContentStart { get; init; }

    /// <summary>Gets or sets the index of the end tag; for an empty-element tag, <see cref="ContentStart"/>.</summary>
    public int ContentEnd { get; set; }

    /// <summary>Gets or sets the index after the element.</summary>
    public int End { get; set; }

    /// <summary>Gets or sets the number of traces, groups and views directly in the element.</summary>
    public int Items { get; set; }

    /// <summary>Gets or sets the number of <see cref="Items"/> that are removed.</summary>
    public int RemovedItems { get; set; }

    /// <summary>Gets or sets a value indicating whether the element is to be removed.</summary>
    public bool IsRemoved { get; set; }

    /// <summary>Gets or sets a value indicating whether the removal of the element has been counted in its parent.</summary>
    public bool IsCounted { get; set; }

    /// <summary>Gets a value indicating whether the element had items and all of them are removed.</summary>
    public bool HasLostEverything => Items > 0 && RemovedItems == Items;

    /// <summary>Gets a value indicating whether an enclosing element is removed.</summary>
    public bool HasRemovedAncestor
    {
        get
        {
            for (InkTag? tag = Parent; tag is not null; tag = tag.Parent)
            {
                if (tag.IsRemoved)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Finds an attribute by its name as written.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The attribute, or <see langword="null"/>.</returns>
    public InkTagAttribute? Find(string name)
    {
        foreach (InkTagAttribute attribute in Attributes)
        {
            if (string.Equals(attribute.Name, name, StringComparison.Ordinal))
            {
                return attribute;
            }
        }

        return null;
    }
}

/// <summary>
/// The positions of the traces, trace groups, trace views and definitions in the text of an InkML part, so that <see cref="InkMLWriter"/> can replace
/// pieces of it and copy the rest (SR-MED-073). An XML reader gives no such positions.
/// </summary>
/// <remarks>
/// The text is one that <see cref="InkMLReader"/> has read with the safe XML reader: it is well formed, within the XML limits and has no document type
/// declaration, so the scan only has to tell tags from comments, processing instructions, CDATA sections and text. It checks every index all the same,
/// and throws when the text ends early. An element counts as drawn by the rule of the reader, so that the traces found here are
/// <see cref="InkDocument.Traces"/>, one for one.
/// </remarks>
internal sealed class InkMarkup
{
    private const string Mismatch = "The ink part is not the one its document was read from: its markup is not well-formed.";

    private InkMarkup(InkTag root, InkTag? definitions, List<InkTag> drawn, List<InkTag> traces, HashSet<string> identifiers)
    {
        Root = root;
        Definitions = definitions;
        Drawn = drawn;
        Traces = traces;
        Identifiers = identifiers;
    }

    /// <summary>Gets the root element.</summary>
    public InkTag Root { get; }

    /// <summary>Gets the first <c>definitions</c> child of the root, or <see langword="null"/>.</summary>
    public InkTag? Definitions { get; }

    /// <summary>Gets the drawn traces, groups and views in document order.</summary>
    public IReadOnlyList<InkTag> Drawn { get; }

    /// <summary>Gets the drawn traces in document order.</summary>
    public IReadOnlyList<InkTag> Traces { get; }

    /// <summary>Gets every <c>xml:id</c> of the part, those of unknown elements included.</summary>
    public HashSet<string> Identifiers { get; }

    /// <summary>Scans the text of a part.</summary>
    /// <param name="text">The text, one character per code unit.</param>
    /// <returns>The positions.</returns>
    /// <exception cref="InvalidOperationException">The text is not well-formed markup.</exception>
    internal static InkMarkup Scan(string text)
    {
        InkTag? root = null;
        InkTag? definitions = null;
        var drawn = new List<InkTag>();
        var traces = new List<InkTag>();
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        var open = new Stack<Frame>();
        int position = 0;
        while ((position = text.IndexOf('<', position)) >= 0)
        {
            if (StartsWith(text, position, "<!--"))
            {
                position = After(text, position + 4, "-->");
            }
            else if (StartsWith(text, position, "<![CDATA["))
            {
                position = After(text, position + 9, "]]>");
            }
            else if (StartsWith(text, position, "<?"))
            {
                position = After(text, position + 2, "?>");
            }
            else if (StartsWith(text, position, "</"))
            {
                int end = After(text, position, ">");
                if (!open.TryPop(out Frame? closed))
                {
                    throw new InvalidOperationException(Mismatch);
                }

                closed.Tag.ContentEnd = position;
                closed.Tag.End = end;
                position = end;
            }
            else
            {
                if (!open.TryPeek(out Frame? parent) && root is not null)
                {
                    throw new InvalidOperationException(Mismatch);
                }

                Frame frame = ReadTag(text, position, parent);
                InkTag tag = frame.Tag;
                root ??= tag;
                if (tag.Find("xml:id") is { } id)
                {
                    _ = identifiers.Add(id.Value);
                }

                if (tag.Kind == InkTagKind.Definitions)
                {
                    definitions ??= tag;
                }
                else if (tag.Kind is InkTagKind.Trace or InkTagKind.Group or InkTagKind.View)
                {
                    drawn.Add(tag);
                    tag.Parent!.Items++;
                    if (tag.Kind == InkTagKind.Trace)
                    {
                        traces.Add(tag);
                    }
                }

                if (!tag.IsEmpty)
                {
                    open.Push(frame);
                }

                position = tag.ContentStart;
            }
        }

        return root is not null && open.Count == 0
            ? new InkMarkup(root, definitions, drawn, traces, identifiers)
            : throw new InvalidOperationException(Mismatch);
    }

    private static Frame ReadTag(string text, int start, Frame? parent)
    {
        int nameStart = start + 1;
        int i = nameStart;
        while (!IsSpace(At(text, i)) && text[i] is not ('/' or '>'))
        {
            i++;
        }

        int nameEnd = i;
        List<InkTagAttribute>? attributes = null;
        Namespaces? namespaces = parent?.Namespaces;
        bool empty = false;
        while (true)
        {
            int spaceStart = i;
            i = SkipSpace(text, i);
            if (text[i] == '>')
            {
                i++;
                break;
            }

            if (text[i] == '/')
            {
                empty = true;
                i++;
                continue;
            }

            int attributeStart = i;
            while (!IsSpace(At(text, i)) && text[i] != '=')
            {
                i++;
            }

            string name = text[attributeStart..i];
            i = SkipSpace(text, i);
            i = SkipSpace(text, i + 1);
            char quote = text[i];
            int valueEnd = text.IndexOf(quote, i + 1);
            if (valueEnd < 0 || quote is not ('"' or '\''))
            {
                throw new InvalidOperationException(Mismatch);
            }

            string value = Unescape(text.AsSpan(i + 1, valueEnd - i - 1));
            i = valueEnd + 1;
            (attributes ??= []).Add(new InkTagAttribute(spaceStart, i, name, value));
            if (string.Equals(name, "xmlns", StringComparison.Ordinal))
            {
                namespaces = new Namespaces(string.Empty, value, namespaces);
            }
            else if (name.StartsWith("xmlns:", StringComparison.Ordinal))
            {
                namespaces = new Namespaces(name["xmlns:".Length..], value, namespaces);
            }
        }

        int colon = text.IndexOf(':', nameStart, nameEnd - nameStart);
        string prefix = colon < 0 ? string.Empty : text[nameStart..colon];
        string localName = text[(colon < 0 ? nameStart : colon + 1)..nameEnd];
        InkTagKind kind = string.Equals(Namespaces.Find(namespaces, prefix), InkMLReader.Namespace, StringComparison.Ordinal)
            ? Classify(localName, parent?.Tag.Kind)
            : InkTagKind.Other;
        var tag = new InkTag
        {
            Kind = kind,
            Parent = parent?.Tag,
            Start = start,
            NameStart = nameStart,
            NameEnd = nameEnd,
            Prefix = colon < 0 ? string.Empty : prefix + ":",
            Attributes = attributes ?? [],
            IsEmpty = empty,
            ContentStart = i,
            ContentEnd = i,
            End = i,
        };
        return new Frame(tag, namespaces);
    }

    // The rule of InkMLReader: what is drawn is a trace, group or view directly in the root or in a drawn group.
    private static InkTagKind Classify(string localName, InkTagKind? parent)
    {
        return (localName, parent) switch
        {
            ("ink", null) => InkTagKind.Root,
            ("definitions", InkTagKind.Root) => InkTagKind.Definitions,
            ("trace", InkTagKind.Root or InkTagKind.Group) => InkTagKind.Trace,
            ("traceGroup", InkTagKind.Root or InkTagKind.Group) => InkTagKind.Group,
            ("traceView", InkTagKind.Root or InkTagKind.Group) => InkTagKind.View,
            _ => InkTagKind.Other,
        };
    }

    private static char At(string text, int index)
    {
        return index < text.Length ? text[index] : throw new InvalidOperationException(Mismatch);
    }

    private static int SkipSpace(string text, int index)
    {
        while (IsSpace(At(text, index)))
        {
            index++;
        }

        return index;
    }

    private static bool IsSpace(char c)
    {
        return c is ' ' or '\t' or '\r' or '\n';
    }

    private static bool StartsWith(string text, int position, string token)
    {
        return text.AsSpan(position).StartsWith(token, StringComparison.Ordinal);
    }

    private static int After(string text, int position, string token)
    {
        int index = position <= text.Length ? text.IndexOf(token, position, StringComparison.Ordinal) : -1;
        return index < 0 ? throw new InvalidOperationException(Mismatch) : index + token.Length;
    }

    private static string Unescape(ReadOnlySpan<char> value)
    {
        if (value.IndexOf('&') < 0)
        {
            return value.ToString();
        }

        var output = new StringBuilder(value.Length);
        while (value.Length > 0)
        {
            int end = value[0] == '&' ? value.IndexOf(';') : -1;
            if (end < 0)
            {
                _ = output.Append(value[0]);
                value = value[1..];
                continue;
            }

            _ = output.Append(Resolve(value[1..end]));
            value = value[(end + 1)..];
        }

        return output.ToString();
    }

    private static string Resolve(ReadOnlySpan<char> reference)
    {
        switch (reference)
        {
            case "amp":
                return "&";
            case "lt":
                return "<";
            case "gt":
                return ">";
            case "quot":
                return "\"";
            case "apos":
                return "'";
            default:
                break;
        }

        int code = -1;
        if (reference.StartsWith("#x", StringComparison.Ordinal))
        {
            code = int.TryParse(reference[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int hex) ? hex : -1;
        }
        else if (reference.StartsWith("#", StringComparison.Ordinal))
        {
            code = int.TryParse(reference[1..], NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1;
        }

        return Rune.IsValid(code) ? new Rune(code).ToString() : "\uFFFD";
    }

    private sealed record Frame(InkTag Tag, Namespaces? Namespaces);

    // The namespace declarations in scope, innermost first.
    private sealed record Namespaces(string Prefix, string Uri, Namespaces? Outer)
    {
        public static string? Find(Namespaces? scope, string prefix)
        {
            for (Namespaces? item = scope; item is not null; item = item.Outer)
            {
                if (string.Equals(item.Prefix, prefix, StringComparison.Ordinal))
                {
                    return item.Uri;
                }
            }

            return null;
        }
    }
}
