// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>
/// The scope of the operations that work on every paragraph below some refs: the deck (the default), pages, shapes, cells, SmartArt nodes, texts
/// and paragraphs.
/// </summary>
internal static class TextScopes
{
    private const string Expected = "a paragraph, text, cell, shape, slide or deck ref";

    /// <summary>Resolves the refs, reports those that hold no text and checks the text locks of the shapes.</summary>
    public static List<TextScopeParagraph>? Validate(
        ValidationContext context, string? target, IReadOnlyList<string>? targets, TextSearchOptions options, bool overrideLocks)
    {
        if (target is null && targets is null)
        {
            return Collect([context.Presentation], options);
        }

        if (TextTargets.List(context, target, targets) is not { } list)
        {
            return null;
        }

        var nodes = new List<object>(list.Count);
        bool failed = false;
        foreach ((string reference, string pointer) in list)
        {
            if (!TextTargets.RefuseRange(context, reference, pointer) || !context.TryResolveTarget(reference, pointer, out object? node))
            {
                failed = true;
                continue;
            }

            if (node is not (PowerSharp.Presentation or SlideBase or Shape or TableCell or SmartArtNode or TextBody or Paragraph))
            {
                TextTargets.ReportNoText(context, node, pointer, Expected);
                failed = true;
                continue;
            }

            nodes.Add(node);
        }

        return failed ? null : Collect(nodes, options);
    }

    /// <summary>Checks the text locks of the shapes of the paragraphs that an operation is going to change.</summary>
    public static void CheckLocks(ValidationContext context, IEnumerable<TextBody> bodies, bool overrideLocks)
    {
        foreach (TextBody body in bodies)
        {
            if (!TextTargets.CheckLock(context, body, overrideLocks, "/target"))
            {
                return;
            }
        }
    }

    public static List<TextScopeParagraph> Resolve(ApplyContext context, string? target, IReadOnlyList<string>? targets, TextSearchOptions options)
    {
        var nodes = new List<object>();
        if (target is null && targets is null)
        {
            nodes.Add(context.Presentation);
        }
        else
        {
            foreach (string reference in TextTargets.List(target, targets))
            {
                nodes.Add(context.ResolveReference<object>(reference));
            }
        }

        return Collect(nodes, options);
    }

    // Each paragraph once, in the order of the refs; the paragraphs of one body follow each other.
    internal static List<TextScopeParagraph> Collect(List<object> nodes, TextSearchOptions options)
    {
        var found = new List<TextScopeParagraph>();
        var seen = new HashSet<Paragraph>(ReferenceEqualityComparer.Instance);
        foreach (object node in nodes)
        {
            foreach (TextScopeParagraph entry in Of(node, options))
            {
                if (seen.Add(entry.Paragraph))
                {
                    found.Add(entry);
                }
            }
        }

        return found;
    }

    private static IEnumerable<TextScopeParagraph> Of(object node, TextSearchOptions options)
    {
        switch (node)
        {
            case PowerSharp.Presentation deck:
                return TextScopeWalker.Walk(deck, options);
            case SlideBase page:
                var bodies = new List<TextBody>(TextScopeWalker.Bodies(page.Shapes.Shapes, options.IncludeTables, options.IncludeSmartArt));
                if ((options.Scopes & TextSearchScopes.Notes) != 0 && page is Slide { Notes: { } notes })
                {
                    bodies.AddRange(TextScopeWalker.Bodies(notes.Shapes.Shapes, options.IncludeTables, options.IncludeSmartArt));
                }

                return Of(bodies);
            case Shape shape:
                return Of(TextScopeWalker.Bodies([shape], options.IncludeTables, options.IncludeSmartArt));
            case TableCell { TextBody: { } cell }:
                return Of([cell]);
            case SmartArtNode { Point.TextBody: { } text }:
                return Of([text]);
            case TextBody body:
                return Of([body]);
            case Paragraph { Body: { } owner } paragraph:
                return [new TextScopeParagraph(null!, owner, paragraph, owner.IndexOf(paragraph))];
            default:
                return [];
        }
    }

    private static IEnumerable<TextScopeParagraph> Of(IEnumerable<TextBody> bodies)
    {
        foreach (TextBody body in bodies)
        {
            IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
            for (int i = 0; i < paragraphs.Count; i++)
            {
                yield return new TextScopeParagraph(null!, body, paragraphs[i], i);
            }
        }
    }
}
