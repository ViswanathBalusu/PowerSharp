// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Sets the language of text, which spelling, fonts and screen readers use (spec 11 section 12.3, FR-TXT-211, FR-TXT-432).</summary>
public sealed record SetLanguageOperation() : DeckOperation("setLanguage")
{
    /// <summary>Gets the ref of a range, run, paragraph, text, shape, group, table, cell or slide, or <c>deck</c> for all slides and their notes.</summary>
    public string? Target { get; init; }

    /// <summary>Gets several refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the language, a BCP 47 tag such as <c>de-DE</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the language of the other script of the text, a BCP 47 tag.</summary>
    public string? AlternateLanguage { get; init; }

    /// <summary>Gets whether spelling and grammar checks skip the text.</summary>
    public bool? NoProof { get; init; }

    /// <summary>Gets the text that <see cref="Target"/> is expected to hold, or its beginning, for a target that is text.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether shapes whose text is locked are changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class SetLanguageOperations
{
    public static void Validate(SetLanguageOperation operation, ValidationContext context)
    {
        if (operation.Language is null && (operation.NoProof is null || operation.AlternateLanguage is not null))
        {
            context.Report(
                PsaCodes.SchemaViolation, "/language", operation.AlternateLanguage is null ? "setLanguage needs language or noProof." : "alternateLanguage goes with language.", null,
                ["language", "noProof"], "neither", "Give language as a BCP 47 tag such as en-US.");
        }

        _ = TextOperationErrors.CheckLanguage(context, operation.Language, "/language");
        _ = TextOperationErrors.CheckLanguage(context, operation.AlternateLanguage, "/alternateLanguage");
        foreach ((string target, string pointer) in TextTargets.List(context, operation.Target, operation.Targets, operation.ExpectText) ?? [])
        {
            // The range is checked by TryText, which reports PSA1102 and PSA1103, so the node is resolved without it.
            bool isRange = TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, target) is { Range: not null };
            object? node = null;
            if (!isRange && !context.TryResolveTarget(target, pointer, out node))
            {
                continue;
            }

            if (isRange || node is TextBody or Paragraph or InlineItem)
            {
                if (TextTargets.TryText(context, target, pointer, out TextRefTarget? text))
                {
                    _ = TextTargets.CheckLock(context, text.Body, operation.OverrideLocks, pointer);
                    _ = TextTargets.CheckExpectText(context, operation.ExpectText, text, target);
                }

                continue;
            }

            if (operation.ExpectText is not null)
            {
                context.Report(PsaCodes.SchemaViolation, "/expectText", "expectText guards a text, a paragraph or a range.", null, ["a text ref"], "another target", "Leave expectText out, or address the text.");
            }

            if (BodiesOf(node!) is not { } bodies)
            {
                TextTargets.ReportNoText(context, node!, pointer, "a range, paragraph, text, shape, slide or the deck");
                continue;
            }

            foreach (TextBody body in bodies)
            {
                if (!TextTargets.CheckLock(context, body, operation.OverrideLocks, pointer))
                {
                    break;
                }
            }
        }
    }

    public static void Apply(SetLanguageOperation operation, ApplyContext context)
    {
        foreach (string target in TextTargets.List(operation.Target, operation.Targets))
        {
            ElementRef reference = TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, target)!;
            object? node = reference.Range is null ? context.ResolveReference<object>(target) : null;
            if (node is null or TextBody or Paragraph or InlineItem)
            {
                TextRefTarget text = TextTargets.Text(context, target);
                Set(operation, TextTargets.RangeOf(text));
                context.ReportChanged(text.Range.ToRef());
                continue;
            }

            foreach (TextBody body in BodiesOf(node)!)
            {
                TextTargets.Changing(context, body);
                Set(operation, body.GetRange(0, AgentText.GetLength(body)));
                context.ReportChanged(TextTargets.RefOf(body));
            }
        }
    }

    private static void Set(SetLanguageOperation operation, RichText.TextRange range)
    {
        range.ChangeRunFormat(properties =>
        {
            properties.Language = operation.Language ?? properties.Language;
            properties.AlternateLanguage = operation.AlternateLanguage ?? properties.AlternateLanguage;
            properties.NoProof = operation.NoProof ?? properties.NoProof;
        });
    }

    private static IEnumerable<TextBody>? BodiesOf(object node)
    {
        return node switch
        {
            PowerSharp.Presentation deck => DeckBodies(deck),
            SlideBase page => TextScopeWalker.Bodies(page.Shapes.Shapes),
            Shape shape and (GroupShape or Table or PowerSharp.SmartArt.SmartArtFrame or ITextBodyOwner) => TextScopeWalker.Bodies([shape]),
            TableCell cell => cell.TextBody is { } text ? [text] : [],
            _ => null,
        };
    }

    private static IEnumerable<TextBody> DeckBodies(PowerSharp.Presentation deck)
    {
        foreach (Slide slide in deck.Slides)
        {
            foreach (TextBody body in TextScopeWalker.Bodies(slide.Shapes.Shapes))
            {
                yield return body;
            }

            foreach (TextBody body in slide.Notes is { } notes ? TextScopeWalker.Bodies(notes.Shapes.Shapes) : [])
            {
                yield return body;
            }
        }
    }
}
