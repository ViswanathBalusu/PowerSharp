// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Media;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.RichText;

/// <summary>A paragraph that a search covers, with its page and its place in its text body.</summary>
internal readonly record struct TextScopeParagraph(SlideBase Page, TextBody Body, Paragraph Paragraph, int ParagraphIndex);

/// <summary>
/// Visits the paragraphs that the scopes of a search select, in the document order of spec 11 section 6.8.1 (FR-TXT-296): the slides
/// in presentation order, each followed by its notes slide, then the layouts, the masters, the notes master and the handout master;
/// on a page the shapes in z-order, depth-first through groups, with table cells row by row and SmartArt nodes in data-model order.
/// Reading creates nothing: a shape, cell or node without text is passed over. The model has no chart text yet.
/// </summary>
internal static class TextScopeWalker
{
    internal static IEnumerable<TextScopeParagraph> Walk(Presentation presentation, TextSearchOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        HashSet<ModelNode>? within = ResolveWithin(presentation, options.Within);
        return Visit(presentation, options, within);
    }

    private static IEnumerable<TextScopeParagraph> Visit(Presentation presentation, TextSearchOptions options, HashSet<ModelNode>? within)
    {
        foreach (SlideBase page in Pages(presentation, options))
        {
            foreach (TextBody body in Bodies(page.Shapes.Shapes, options.IncludeTables, options.IncludeSmartArt))
            {
                IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
                for (int i = 0; i < paragraphs.Count; i++)
                {
                    if (within is null || IsWithin(paragraphs[i], within))
                    {
                        yield return new TextScopeParagraph(page, body, paragraphs[i], i);
                    }
                }
            }
        }
    }

    /// <summary>The videos of the pages that the options name, for their captions.</summary>
    internal static IEnumerable<(SlideBase Page, VideoFrame Video)> Videos(Presentation presentation, TextSearchOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        HashSet<ModelNode>? within = ResolveWithin(presentation, options.Within);
        foreach (SlideBase page in Pages(presentation, options))
        {
            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape is VideoFrame video && (within is null || IsWithin(video, within)))
                {
                    yield return (page, video);
                }
            }
        }
    }

    private static IEnumerable<SlideBase> Pages(Presentation presentation, TextSearchOptions options)
    {
        TextSearchScopes scopes = options.Scopes;
        if ((scopes & (TextSearchScopes.Slides | TextSearchScopes.Notes)) != 0)
        {
            foreach (Slide slide in presentation.Slides)
            {
                if (slide.Hidden && !options.IncludeHiddenSlides)
                {
                    continue;
                }

                if ((scopes & TextSearchScopes.Slides) != 0)
                {
                    yield return slide;
                }

                if ((scopes & TextSearchScopes.Notes) != 0 && slide.Notes is { } notes)
                {
                    yield return notes;
                }
            }
        }

        if ((scopes & TextSearchScopes.Layouts) != 0)
        {
            foreach (SlideLayout layout in presentation.Layouts)
            {
                yield return layout;
            }
        }

        if ((scopes & TextSearchScopes.Masters) != 0)
        {
            foreach (SlideMaster master in presentation.Masters)
            {
                yield return master;
            }
        }

        if ((scopes & TextSearchScopes.NotesMaster) != 0 && presentation.NotesMaster is { } notesMaster)
        {
            yield return notesMaster;
        }

        if ((scopes & TextSearchScopes.HandoutMaster) != 0 && presentation.HandoutMaster is { } handoutMaster)
        {
            yield return handoutMaster;
        }
    }

    /// <summary>The text bodies of shapes and of what they hold, in z-order and depth-first; reading creates nothing.</summary>
    internal static IEnumerable<TextBody> Bodies(IReadOnlyList<Shape> shapes, bool includeTables = true, bool includeSmartArt = true)
    {
        // An explicit stack: the depth of nested groups is the file's choice.
        var pending = new Stack<Shape>();
        Push(pending, shapes);
        while (pending.TryPop(out Shape? shape))
        {
            switch (shape)
            {
                case GroupShape group:
                    Push(pending, group.Shapes);
                    break;
                case Table table when includeTables:
                    foreach (TableRow row in table.Rows)
                    {
                        foreach (TableCell cell in row.Cells)
                        {
                            if (cell.TextBody is { } cellText)
                            {
                                yield return cellText;
                            }
                        }
                    }

                    break;
                case SmartArtFrame frame when includeSmartArt:
                    foreach (SmartArtNode node in frame.Diagram.GetAllNodes())
                    {
                        // Not SmartArtNode.Text, which hands out a stand-in body for a node without one.
                        if (node.Point.TextBody is { } nodeText)
                        {
                            yield return nodeText;
                        }
                    }

                    break;
                case ITextBodyOwner { TextBody: { } text }:
                    yield return text;
                    break;
                default:
                    break;
            }
        }

        static void Push(Stack<Shape> stack, IReadOnlyList<Shape> shapes)
        {
            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                stack.Push(shapes[i]);
            }
        }
    }

    private static HashSet<ModelNode>? ResolveWithin(Presentation presentation, IReadOnlyList<ElementRef>? refs)
    {
        if (refs is null)
        {
            return null;
        }

        var roots = new HashSet<ModelNode>(ReferenceEqualityComparer.Instance);
        foreach (ElementRef reference in refs)
        {
            if (reference.Scope == RefScope.Deck && reference.Steps.Count == 0)
            {
                // The whole deck restricts nothing.
                return null;
            }

            if (!RefResolver.Default.TryResolve(presentation, reference, out object? target, out RefError? error))
            {
                throw new ArgumentException("The ref " + reference + " of Within does not resolve: " + error, nameof(refs));
            }

            roots.Add(target switch
            {
                SmartArtNode node => node.Point,
                InlineItem => throw new ArgumentException("The ref " + reference + " of Within names an inline item, not a subtree.", nameof(refs)),
                ModelNode node => node,
                _ => throw new ArgumentException("The ref " + reference + " of Within names no part of the text.", nameof(refs)),
            });
        }

        return roots;
    }

    private static bool IsWithin(ModelNode node, HashSet<ModelNode> roots)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (roots.Contains(current))
            {
                return true;
            }
        }

        return false;
    }
}
