// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Binding.Expressions;
using PowerSharp.RichText;

namespace PowerSharp.Binding;

/// <summary>
/// Binds a text: its tags, and the blocks <c>#each</c> and <c>#if</c> (FR-ENH-040, FR-ENH-042, FR-ENH-043).
/// </summary>
/// <remarks>
/// <para>
/// A block that starts and ends in one paragraph repeats or selects the runs between its tags. A block over several paragraphs repeats or selects whole paragraphs; its tags stand at the
/// edge of a paragraph, and a paragraph that has nothing but such tags goes away.
/// </para>
/// <para>Paragraphs outside of loops are changed in place. A loop inserts copies of its paragraphs, which are bound before they get into the text.</para>
/// </remarks>
internal sealed class ParagraphBlockExpander
{
    private readonly BindingSession _session;
    private readonly Paragraph[] _paragraphs;
    private readonly ParagraphScan?[] _scans;
    private readonly Paragraph?[] _pristine;
    private readonly bool[] _isUsed;

    // The blocks by the place of their open tag, and the blocks over several paragraphs by the place of any of their tags.
    private readonly Dictionary<TagPlace, Block> _blocks = [];
    private readonly HashSet<TagPlace> _wide = [];
    private readonly List<Part> _parts = [];
    private readonly Dictionary<TagPlace, int> _partOf = [];
    private readonly List<Paragraph> _outputs = [];

    private ParagraphBlockExpander(BindingSession session, TextBody body)
    {
        _session = session;
        _paragraphs = [.. body.Paragraphs];
        _scans = new ParagraphScan?[_paragraphs.Length];
        _pristine = new Paragraph?[_paragraphs.Length];
        _isUsed = new bool[_paragraphs.Length];
    }

    /// <summary>Binds a text.</summary>
    /// <param name="body">The text.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="session">The binding.</param>
    /// <param name="depth">The number of blocks around the text: the repeated slide and the repeated row.</param>
    /// <returns>Whether the text had anything to bind.</returns>
    public static bool Bind(TextBody body, BindingScope scope, BindingSession session, int depth)
    {
        var expander = new ParagraphBlockExpander(session, body);
        bool hasTags = false;
        for (int i = 0; i < expander._paragraphs.Length; i++)
        {
            try
            {
                expander._scans[i] = ParagraphTokenScanner.Scan(expander._paragraphs[i]);
            }
            catch (BindingSyntaxException exception)
            {
                session.Fail(exception);
                return false;
            }

            hasTags |= expander._scans[i] is not null;
        }

        if (!hasTags || !expander.MatchBlocks(depth) || !expander.SplitIntoParts())
        {
            return false;
        }

        expander.Walk(0, expander._parts.Count, scope, isInLoop: false);
        expander.Store(body);
        return true;
    }

    /// <summary>Matches the tags of blocks.</summary>
    /// <returns>Whether every block is closed.</returns>
    private bool MatchBlocks(int depth)
    {
        var open = new Stack<Block>();
        for (int p = 0; p < _scans.Length; p++)
        {
            if (_scans[p] is not { } scan)
            {
                continue;
            }

            for (int n = 0; n < scan.Nodes.Count; n++)
            {
                var place = new TagPlace(p, n);
                switch (scan.Nodes[n])
                {
                    case BindingBlockOpenNode node:
                        var block = new Block(node, place);
                        open.Push(block);
                        _session.Limits.RequireDepth(depth + open.Count);
                        _blocks.Add(place, block);
                        break;
                    case BindingElseNode:
                        if (!open.TryPeek(out Block? current) || current.Tag.Block != BindingBlockKind.If || current.Else is not null)
                        {
                            _session.Fail("'{{else}}' is not inside of an '{{#if}}' block, or is the second one of it.", ["an open '{{#if}}' block"], "'{{else}}'");
                            return false;
                        }

                        current.Else = place;
                        break;
                    case BindingCloseNode close:
                        if (!open.TryPop(out Block? closed) || closed.Tag.Block != close.Block)
                        {
                            _session.Fail("The tag '" + close + "' closes a block that is not open.", ["the close tag of the block that was opened last"], "'" + close + "'");
                            return false;
                        }

                        closed.Close = place;
                        break;
                    default:
                        break;
                }
            }
        }

        if (open.TryPeek(out Block? unclosed))
        {
            _session.Fail(
                "The block '" + unclosed.Tag + "' is not closed in its text.",
                ["'{{/" + BindingNode.KeywordOf(unclosed.Tag.Block) + "}}'"],
                "the end of the text");
            return false;
        }

        return true;
    }

    /// <summary>Splits the text into the tags of the blocks over several paragraphs and the content between them.</summary>
    private bool SplitIntoParts()
    {
        foreach (Block block in _blocks.Values)
        {
            if (block.Open.Paragraph != block.Close.Paragraph)
            {
                _ = _wide.Add(block.Open);
                _ = _wide.Add(block.Close);
                if (block.Else is { } other)
                {
                    _ = _wide.Add(other);
                }
            }
        }

        for (int p = 0; p < _paragraphs.Length; p++)
        {
            if (_scans[p] is not { } scan)
            {
                _parts.Add(new Part(p, 0, 0, IsTag: false));
                continue;
            }

            int first = 0;
            int last = scan.Nodes.Count;
            int contentStart = 0;
            for (int n = 0; n < last && IsWideOrBlank(scan, p, n); n++)
            {
                if (_wide.Contains(new TagPlace(p, n)))
                {
                    contentStart = n + 1;
                    AddTag(p, n);
                }
            }

            int contentEnd = last;
            if (contentStart < last)
            {
                for (int n = last - 1; n >= contentStart && IsWideOrBlank(scan, p, n); n--)
                {
                    if (_wide.Contains(new TagPlace(p, n)))
                    {
                        contentEnd = n;
                    }
                }
            }

            for (int n = contentStart; n < contentEnd; n++)
            {
                if (_wide.Contains(new TagPlace(p, n)))
                {
                    _session.Fail(
                        "The tag '" + scan.Nodes[n] + "' belongs to a block over several paragraphs and stands in the middle of a paragraph.",
                        ["the tag at the start or the end of a paragraph, or in a paragraph of its own"],
                        "text on both sides of the tag");
                    return false;
                }
            }

            bool hasTags = contentStart > first || contentEnd < last;
            if (!hasTags || (contentStart < contentEnd && !scan.IsBlank(scan.Nodes[contentStart].Offset, scan.Nodes[contentEnd - 1].End)))
            {
                _parts.Add(new Part(p, contentStart, contentEnd, IsTag: false));
            }

            for (int n = contentEnd; n < last; n++)
            {
                if (_wide.Contains(new TagPlace(p, n)))
                {
                    AddTag(p, n);
                }
            }
        }

        return true;
    }

    private bool IsWideOrBlank(ParagraphScan scan, int paragraph, int node)
    {
        BindingNode item = scan.Nodes[node];
        return item.Kind == BindingNodeKind.Text ? scan.IsBlank(item.Offset, item.End) : _wide.Contains(new TagPlace(paragraph, node));
    }

    private void AddTag(int paragraph, int node)
    {
        _partOf.Add(new TagPlace(paragraph, node), _parts.Count);
        _parts.Add(new Part(paragraph, node, node + 1, IsTag: true));
    }

    /// <summary>Makes the paragraphs of a range of parts.</summary>
    private void Walk(int from, int to, BindingScope scope, bool isInLoop)
    {
        for (int i = from; i < to; i++)
        {
            Part part = _parts[i];
            if (!part.IsTag)
            {
                Paragraph target = Take(part.Paragraph, isInLoop);
                if (_scans[part.Paragraph] is { } scan)
                {
                    var pieces = new List<TextPiece>();
                    Render(part.Paragraph, scan, part.FirstNode, part.EndNode, scope, pieces);
                    TokenReplacer.Replace(target, scan, pieces);
                }

                _outputs.Add(target);
                continue;
            }

            // The other tags of a block are passed with their open tag.
            Block block = _blocks[new TagPlace(part.Paragraph, part.FirstNode)];
            int close = _partOf[block.Close];
            if (block.Tag.Block == BindingBlockKind.If)
            {
                int middle = block.Else is { } other ? _partOf[other] : close;
                if (_session.IsTrue(block.Tag.Path, scope))
                {
                    Walk(i + 1, middle, scope, isInLoop);
                }
                else if (middle < close)
                {
                    Walk(middle + 1, close, scope, isInLoop);
                }
            }
            else
            {
                BindingOutcome outcome = _session.GetItems(block.Tag.Path, scope, null, out IEnumerable<BindingScope> items);
                if (outcome == BindingOutcome.Kept)
                {
                    Keep(block, isInLoop);
                }

                foreach (BindingScope item in items)
                {
                    _session.ThrowIfCancelled();
                    long before = _session.Limits.Paragraphs;
                    Walk(i + 1, close, item, isInLoop: true);
                    if (_session.Limits.Paragraphs == before)
                    {
                        _session.Limits.AddParagraphs(1);
                    }
                }
            }

            i = close;
        }
    }

    /// <summary>Makes the text of a range of nodes of one paragraph.</summary>
    private void Render(int paragraph, ParagraphScan scan, int from, int to, BindingScope scope, List<TextPiece> pieces)
    {
        for (int i = from; i < to; i++)
        {
            BindingNode node = scan.Nodes[i];
            switch (node)
            {
                case BindingTextNode:
                    AddText(scan.Text, node.Offset, node.End, pieces);
                    break;
                case BindingValueNode tag:
                    BindingOutcome outcome = _session.Evaluate(tag, scope, out string text);
                    if (outcome == BindingOutcome.Kept)
                    {
                        pieces.Add(new TextPiece(node.Offset, node.End, null));
                    }
                    else if (text.Length > 0)
                    {
                        pieces.Add(new TextPiece(node.Offset, node.End, text));
                    }

                    break;
                case BindingBlockOpenNode:
                    Block block = _blocks[new TagPlace(paragraph, i)];
                    RenderBlock(paragraph, scan, block, scope, pieces);
                    i = block.Close.Node;
                    break;
                default:
                    break;
            }
        }
    }

    private void RenderBlock(int paragraph, ParagraphScan scan, Block block, BindingScope scope, List<TextPiece> pieces)
    {
        int first = block.Open.Node + 1;
        int close = block.Close.Node;
        if (block.Tag.Block == BindingBlockKind.If)
        {
            int middle = block.Else?.Node ?? close;
            (int from, int to) = _session.IsTrue(block.Tag.Path, scope) ? (first, middle) : (Math.Min(middle + 1, close), close);
            Render(paragraph, scan, from, to, scope, pieces);
            return;
        }

        if (_session.GetItems(block.Tag.Path, scope, null, out IEnumerable<BindingScope> items) == BindingOutcome.Kept)
        {
            pieces.Add(new TextPiece(block.Tag.Offset, scan.Nodes[close].End, null));
        }

        foreach (BindingScope item in items)
        {
            _session.ThrowIfCancelled();

            // A repetition inside of a paragraph is counted like a paragraph: it is as much work, and nothing else bounds it.
            _session.Limits.AddParagraphs(1);
            Render(paragraph, scan, first, close, item, pieces);
        }
    }

    private void Keep(Block block, bool isInLoop)
    {
        for (int p = block.Open.Paragraph; p <= block.Close.Paragraph; p++)
        {
            Paragraph target = Take(p, isInLoop);
            if (_scans[p] is { } scan)
            {
                int start = p == block.Open.Paragraph ? block.Tag.Offset : 0;
                int end = p == block.Close.Paragraph ? scan.Nodes[block.Close.Node].End : scan.Text.Length;
                TokenReplacer.Replace(target, scan, [new TextPiece(start, end, null)]);
            }

            _outputs.Add(target);
        }
    }

    /// <summary>Gets a paragraph to write to: the one of the template, or a copy of it in a loop.</summary>
    private Paragraph Take(int index, bool isInLoop)
    {
        if (!isInLoop && !_isUsed[index])
        {
            _isUsed[index] = true;

            // Only a paragraph with tags of wide blocks can be needed again.
            if (_scans[index] is { } scan && HasWideTag(scan, index))
            {
                _pristine[index] = _paragraphs[index].Clone();
            }

            return _paragraphs[index];
        }

        _session.Limits.AddParagraphs(1);
        return (_pristine[index] ?? _paragraphs[index]).Clone();
    }

    private bool HasWideTag(ParagraphScan scan, int paragraph)
    {
        for (int n = 0; n < scan.Nodes.Count; n++)
        {
            if (_wide.Contains(new TagPlace(paragraph, n)))
            {
                return true;
            }
        }

        return false;
    }

    private void Store(TextBody body)
    {
        var kept = new HashSet<Paragraph>(_paragraphs);
        int position = 0;
        foreach (Paragraph output in _outputs)
        {
            if (kept.Contains(output))
            {
                while (!ReferenceEquals(body.Paragraphs[position], output))
                {
                    body.RemoveParagraphAt(position);
                }
            }
            else
            {
                _ = body.InsertParagraph(position, output);
            }

            position++;
        }

        if (position == 0)
        {
            // A text has at least one paragraph; removing the last one leaves an empty one with its formatting.
            while (body.Paragraphs.Count > 1)
            {
                body.RemoveParagraphAt(body.Paragraphs.Count - 1);
            }

            body.RemoveParagraphAt(0);
            return;
        }

        while (body.Paragraphs.Count > position)
        {
            body.RemoveParagraphAt(body.Paragraphs.Count - 1);
        }
    }

    private static void AddText(string text, int start, int end, List<TextPiece> pieces)
    {
        // "\{{" stands for "{{".
        const string Escape = "\\{{";
        while (start < end)
        {
            int escape = text.IndexOf(Escape, start, end - start, StringComparison.Ordinal);
            if (escape < 0)
            {
                pieces.Add(new TextPiece(start, end, null));
                return;
            }

            if (escape > start)
            {
                pieces.Add(new TextPiece(start, escape, null));
            }

            pieces.Add(new TextPiece(escape + 1, escape + Escape.Length, null));
            start = escape + Escape.Length;
        }
    }

    private readonly record struct TagPlace(int Paragraph, int Node);

    /// <summary>A tag of a wide block, or content between such tags.</summary>
    private readonly record struct Part(int Paragraph, int FirstNode, int EndNode, bool IsTag);

    private sealed class Block(BindingBlockOpenNode tag, TagPlace open)
    {
        public BindingBlockOpenNode Tag => tag;

        public TagPlace Open => open;

        public TagPlace? Else { get; set; }

        public TagPlace Close { get; set; }
    }
}
