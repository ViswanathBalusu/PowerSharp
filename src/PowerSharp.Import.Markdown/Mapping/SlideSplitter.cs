// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Mapping;

/// <summary>The role of the blocks of one slide.</summary>
internal enum SlideChunkKind
{
    /// <summary>An ordinary slide.</summary>
    Content,

    /// <summary>What stands before the first boundary.</summary>
    Title,

    /// <summary>A level-1 heading that starts a section.</summary>
    Section,
}

/// <summary>The blocks of one slide.</summary>
internal sealed record SlideChunk(SlideChunkKind Kind, IReadOnlyList<BlockNode> Blocks);

/// <summary>
/// Cuts the top-level blocks of a document into slides (spec 40 FR-ENH-061). Link definitions are no content, and no chunk is empty. A level-1 heading that
/// opens the document is the title slide, not a section. Comments that are no directive are left out, and directives before the first boundary belong to the
/// first slide.
/// </summary>
internal static class SlideSplitter
{
    public static IReadOnlyList<SlideChunk> Split(DocumentNode document, MarkdownSplitOn splitOn)
    {
        BlockNode[] blocks = [.. document.Children.OfType<BlockNode>().Where(static block => block is not LinkReferenceDefinitionNode && !DirectiveMapper.IsIgnored(block))];
        bool auto = splitOn == MarkdownSplitOn.Auto;
        if (auto && blocks.Any(static block => block is ThematicBreakNode))
        {
            auto = false;
            splitOn = MarkdownSplitOn.ThematicBreak;
        }

        var result = new List<SlideChunk>();
        var current = new List<BlockNode>();
        SlideChunkKind kind = SlideChunkKind.Title;
        bool hasContent = false;
        foreach (BlockNode block in blocks)
        {
            SlideChunkKind? next = block switch
            {
                ThematicBreakNode when splitOn == MarkdownSplitOn.ThematicBreak => SlideChunkKind.Content,
                HeadingNode { Level: 1 } when splitOn == MarkdownSplitOn.Heading1 => SlideChunkKind.Content,
                HeadingNode { Level: 2 } when auto || splitOn == MarkdownSplitOn.Heading2 => SlideChunkKind.Content,
                HeadingNode { Level: 1 } when auto && (result.Count > 0 || hasContent) => SlideChunkKind.Section,
                _ => null,
            };
            if (next is { } following)
            {
                // Directives alone before the first boundary wait for the slide that follows.
                if (hasContent || result.Count > 0)
                {
                    Close();
                }

                kind = following;
            }

            if (block is not ThematicBreakNode)
            {
                current.Add(block);
                hasContent |= !DirectiveMapper.IsDirective(block);
            }
        }

        Close();
        return result;

        void Close()
        {
            if (current.Count > 0)
            {
                result.Add(new SlideChunk(kind, [.. current]));
                current.Clear();
                hasContent = false;
            }
        }
    }
}
