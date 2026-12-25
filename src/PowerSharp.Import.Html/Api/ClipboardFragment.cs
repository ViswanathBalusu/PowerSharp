// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;

namespace PowerSharp.Import.Html;

/// <summary>
/// The part of an HTML text from the clipboard that was copied (spec 31 FR-IMP-349): the text between the fragment offsets of the header of the Windows clipboard format
/// (<c>CF_HTML</c>), or between the comments <c>&lt;!--StartFragment--&gt;</c> and <c>&lt;!--EndFragment--&gt;</c>.
/// </summary>
/// <remarks>
/// <para>
/// The whole document is parsed and stays in <see cref="Document"/>, because the style sheets in its head and the elements around the fragment give the fragment its styles:
/// the cascade runs over the document, and only <see cref="Nodes"/> are imported. The elements that hold the whole fragment are not nodes of it; what the fragment takes
/// from them is what it inherits.
/// </para>
/// <para>
/// The header is lines of <c>name:value</c> before the HTML text. Its offsets count bytes of the UTF-8 text from the start of the header. Real programs write wrong offsets,
/// so each pair is used only when it lies inside the text in the right order: without a usable pair of fragment offsets the comments decide, and without those the whole
/// document is the fragment. An offset inside a character moves to the next one. <c>StartHTML:-1</c> means that there is no document around the fragment.
/// </para>
/// </remarks>
internal sealed class ClipboardFragment
{
    private const string StartName = "StartFragment";
    private const string EndName = "EndFragment";
    private const string StartComment = "<!--StartFragment-->";
    private const string EndComment = "<!--EndFragment-->";

    /// <summary>The most bytes that are read as a header; a real one has about 200 and an address.</summary>
    private const int MaxHeaderBytes = 16 * 1024;

    private readonly HashSet<HtmlNode>? _included;

    private ClipboardFragment(HtmlDocument document, string? sourceUrl, IReadOnlyList<HtmlNode> nodes, HashSet<HtmlNode>? included)
    {
        Document = document;
        SourceUrl = sourceUrl;
        Nodes = nodes;
        _included = included;
    }

    /// <summary>Gets the whole document, for the cascade.</summary>
    public HtmlDocument Document { get; }

    /// <summary>Gets the address of the page the text was copied from (<c>SourceURL</c> of the header), or <see langword="null"/>. It is data of the document: nothing is loaded from it.</summary>
    public string? SourceUrl { get; }

    /// <summary>Gets the nodes to import, in document order, siblings of each other. A node at an edge may be there in part: <see cref="Contains"/> tells which of its descendants belong to the fragment.</summary>
    public IReadOnlyList<HtmlNode> Nodes { get; }

    /// <summary>Tells whether HTML text is from the clipboard: it has the header, or both fragment comments.</summary>
    /// <param name="html">The text.</param>
    /// <returns><see langword="true"/> when <see cref="Read"/> finds a fragment by them.</returns>
    public static bool IsClipboardHtml(ReadOnlySpan<char> html)
    {
        if (html.TrimStart('\uFEFF').StartsWith("Version:", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        int start = html.IndexOf(StartComment, StringComparison.OrdinalIgnoreCase);
        return start >= 0 && html[start..].Contains(EndComment, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads the HTML text of the clipboard.</summary>
    /// <param name="html">The text with its header, decoded. The offsets of the header are those of its UTF-8 form.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <param name="guard">The guard that checks them.</param>
    /// <param name="diagnostics">The aggregator of the import, or <see langword="null"/>.</param>
    /// <returns>The document and the nodes of the fragment.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The text has more characters than <c>MaxInputChars</c>.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public static ClipboardFragment Read(ReadOnlySpan<char> html, HtmlImportLimits limits, LimitGuard guard, ImportDiagnosticAggregator? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        string? marked = null;
        string? sourceUrl = null;

        // A text over the limit is not converted: the tree builder refuses it.
        if (html.Length <= limits.MaxInputChars && html.TrimStart('\uFEFF').StartsWith("Version:", StringComparison.OrdinalIgnoreCase))
        {
            marked = MarkFragment(html.TrimStart('\uFEFF'), out sourceUrl);
        }

        HtmlDocument document = HtmlTreeBuilder.Build(marked is null ? html : marked, limits, guard, diagnostics);
        return Select(document, sourceUrl);
    }

    /// <summary>Gets a value indicating whether the fragment is marked in the document; otherwise it is the whole body.</summary>
    public bool IsPartial => _included is not null;

    /// <summary>Tells whether a node of the document belongs to the fragment, wholly or, for an element, with some of its descendants.</summary>
    /// <param name="node">A node of <see cref="Document"/>.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool Contains(HtmlNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (_included is not null)
        {
            return _included.Contains(node);
        }

        for (HtmlNode? ancestor = node; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor, Document.Body))
            {
                return !ReferenceEquals(node, Document.Body);
            }
        }

        return false;
    }

    /// <summary>Takes the header off and puts the fragment comments where its offsets say.</summary>
    private static string MarkFragment(ReadOnlySpan<char> text, out string? sourceUrl)
    {
        byte[] bytes = new byte[Encoding.UTF8.GetByteCount(text)];
        _ = Encoding.UTF8.GetBytes(text, bytes);
        int htmlStart = ReadHeader(bytes, out Dictionary<string, string> header);
        sourceUrl = header.TryGetValue("SourceURL", out string? url) && url.Length > 0 ? url : null;

        (int documentStart, int documentEnd) = Range(header, "StartHTML", "EndHTML", htmlStart, bytes.Length) ?? (htmlStart, bytes.Length);
        if (Range(header, StartName, EndName, htmlStart, bytes.Length) is not { } fragment)
        {
            return Decode(bytes, documentStart, documentEnd);
        }

        // Without a usable document around it, the fragment is all there is.
        if (fragment.Start < documentStart || fragment.End > documentEnd || header.GetValueOrDefault("StartHTML") == "-1")
        {
            (documentStart, documentEnd) = fragment;
        }

        return new StringBuilder()
            .Append(WithoutComments(Decode(bytes, documentStart, fragment.Start)))
            .Append(StartComment)
            .Append(WithoutComments(Decode(bytes, fragment.Start, fragment.End)))
            .Append(EndComment)
            .Append(WithoutComments(Decode(bytes, fragment.End, documentEnd)))
            .ToString();
    }

    /// <summary>Reads the lines before the HTML text.</summary>
    /// <returns>The offset of the first line that is not <c>name:value</c>.</returns>
    private static int ReadHeader(ReadOnlySpan<byte> bytes, out Dictionary<string, string> header)
    {
        header = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int position = 0;
        while (position < Math.Min(bytes.Length, MaxHeaderBytes))
        {
            ReadOnlySpan<byte> rest = bytes[position..];
            int end = rest.IndexOfAny((byte)'\r', (byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];
            int colon = line.IndexOf((byte)':');
            if (colon <= 0 || line.TrimStart((byte)' ').StartsWith("<"u8) || line[..colon].Contains((byte)'<'))
            {
                break;
            }

            header.TryAdd(Encoding.UTF8.GetString(line[..colon]).Trim(), Encoding.UTF8.GetString(line[(colon + 1)..]).Trim());
            position += line.Length;
            while (position < bytes.Length && bytes[position] is (byte)'\r' or (byte)'\n')
            {
                position++;
            }
        }

        return position;
    }

    private static (int Start, int End)? Range(Dictionary<string, string> header, string startName, string endName, int minimum, int maximum)
    {
        return header.TryGetValue(startName, out string? first) && header.TryGetValue(endName, out string? last)
            && int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out int start) && int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out int end)
            && start >= minimum && start <= end && end <= maximum
            ? (start, end)
            : null;
    }

    private static string Decode(byte[] bytes, int start, int end)
    {
        return Encoding.UTF8.GetString(bytes, Boundary(bytes, start), Math.Max(0, Boundary(bytes, end) - Boundary(bytes, start)));
    }

    /// <summary>Moves an offset inside a UTF-8 sequence behind it.</summary>
    private static int Boundary(byte[] bytes, int offset)
    {
        while (offset < bytes.Length && (bytes[offset] & 0xC0) == 0x80)
        {
            offset++;
        }

        return offset;
    }

    private static string WithoutComments(string html)
    {
        return html.Replace(StartComment, string.Empty, StringComparison.OrdinalIgnoreCase).Replace(EndComment, string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private static ClipboardFragment Select(HtmlDocument document, string? sourceUrl)
    {
        HtmlNode? start = null;
        HtmlNode? end = null;
        foreach (HtmlNode node in document.Root.Descendants())
        {
            if (node.Kind != HtmlNodeKind.Comment)
            {
                continue;
            }

            ReadOnlySpan<char> data = node.Text.AsSpan().Trim();
            if (start is null && data.Equals(StartName, StringComparison.OrdinalIgnoreCase))
            {
                start = node;
            }
            else if (start is not null && data.Equals(EndName, StringComparison.OrdinalIgnoreCase))
            {
                end = node;
            }
        }

        if (start is null || end is null)
        {
            return new ClipboardFragment(document, sourceUrl, document.Body.Children, null);
        }

        // Everything after the first comment and before the last one, and the elements around such a node.
        var included = new HashSet<HtmlNode>(ReferenceEqualityComparer.Instance);
        bool inside = false;
        foreach (HtmlNode node in document.Root.Descendants())
        {
            if (ReferenceEquals(node, end))
            {
                break;
            }

            if (inside)
            {
                for (HtmlNode? ancestor = node; ancestor is not null && included.Add(ancestor); ancestor = ancestor.Parent)
                {
                }
            }

            inside |= ReferenceEquals(node, start);
        }

        // The deepest element that holds both comments. Comments around the body, or around the whole document, stand for the body.
        HtmlNode container = CommonAncestor(start, end);
        if (!container.IsElement("body") && !IsBelow(container, document.Body))
        {
            container = document.Body;
        }

        var nodes = new List<HtmlNode>();
        foreach (HtmlNode child in container.Children)
        {
            if (included.Contains(child))
            {
                nodes.Add(child);
            }
        }

        for (HtmlNode? ancestor = container; ancestor is not null; ancestor = ancestor.Parent)
        {
            _ = included.Remove(ancestor);
        }

        return new ClipboardFragment(document, sourceUrl, nodes, included);
    }

    private static HtmlNode CommonAncestor(HtmlNode first, HtmlNode second)
    {
        var ancestors = new HashSet<HtmlNode>(ReferenceEqualityComparer.Instance);
        for (HtmlNode? node = first.Parent; node is not null; node = node.Parent)
        {
            _ = ancestors.Add(node);
        }

        HtmlNode common = second.Parent!;
        while (!ancestors.Contains(common))
        {
            common = common.Parent!;
        }

        return common;
    }

    private static bool IsBelow(HtmlNode node, HtmlNode ancestor)
    {
        HtmlNode? current = node;
        while (current is not null && !ReferenceEquals(current, ancestor))
        {
            current = current.Parent;
        }

        return current is not null;
    }
}
