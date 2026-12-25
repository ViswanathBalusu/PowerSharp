// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Export;

// PSL2706: an accessible file needs a language, and neither the request nor the deck has one that an exporter would take (spec 27 SR-PDF-006).
internal sealed class MissingLanguageRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2706", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        var settings = ExportLintSettings.Of(context);
        if (IsUsable(settings.Language) || GetLanguage(presentation) is not null)
        {
            return;
        }

        string? main = MainLanguage(context);
        context.Report(
            ElementRef.Deck,
            main is null ? "No text of the deck says its language. Set the language with setProperties." : "Most of the text is in {language}.",
            main is null ? null : [new LintValue("language", main)],
            main is null ? null : [new SetPropertiesOperation { Core = new Dictionary<string, string?> { ["language"] = main } }]);
    }

    /// <summary>Gets the language that an exporter gives a file of the presentation, or <see langword="null"/>: that of the default text, of the properties or of the first text.</summary>
    internal static string? GetLanguage(Presentation presentation)
    {
        string?[] languages = [presentation.DefaultTextStyle.GetLevel(1)?.DefaultRunProperties.Language, presentation.ExistingProperties?.Core.Language, FirstLanguage(presentation)];
        return Array.Find(languages, IsUsable)?.Trim();
    }

    // The two placeholders say that the language is not known.
    private static bool IsUsable(string? language)
    {
        string? tag = language?.Trim();
        return !string.IsNullOrEmpty(tag) && LanguageTag.IsWellFormed(tag) && !tag.Equals("und", StringComparison.OrdinalIgnoreCase) && !tag.Equals("x-none", StringComparison.OrdinalIgnoreCase);
    }

    private static string? FirstLanguage(Presentation presentation)
    {
        return presentation.Slides
            .SelectMany(static slide => slide.Shapes.Descendants().OfType<AutoShape>())
            .SelectMany(static shape => shape.TextBody?.Paragraphs.SelectMany(static paragraph => paragraph.Runs) ?? [])
            .Select(static run => run.Properties.Language)
            .FirstOrDefault(static language => !string.IsNullOrEmpty(language));
    }

    // The language with the most characters; the first one of the alphabet when two have the same number.
    private static string? MainLanguage(LintContext context)
    {
        var lengths = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (Slide slide in context.Presentation.Slides)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            foreach (Run run in ContentRules.Shapes(slide).SelectMany(ContentRules.Bodies).SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Runs))
            {
                if (run.Properties.Language is { } language && IsUsable(language))
                {
                    lengths[language.Trim()] = lengths.GetValueOrDefault(language.Trim()) + run.Text.Length;
                }
            }
        }

        return lengths.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key, StringComparer.OrdinalIgnoreCase).Select(static pair => pair.Key).FirstOrDefault();
    }
}
