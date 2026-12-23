// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations.Deck;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0704: the core property title is empty. The fix takes the title of the first slide that has one.
internal sealed class DeckTitleRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0704", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        if (!string.IsNullOrWhiteSpace(presentation.ExistingProperties?.Core.Title))
        {
            return;
        }

        foreach (Slide slide in presentation.Slides)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (TitleRules.FindTitle(slide) is { } shape && TitleRules.ComparableText(TitleRules.BodyOf(shape)) is { } title)
            {
                context.Report(
                    ElementRef.Deck,
                    "The deck has no title; '{title}' is the title of its first titled slide.",
                    [new LintValue("title", title)],
                    [new SetPropertiesOperation { Core = new Dictionary<string, string?> { ["title"] = title } }]);
                return;
            }
        }

        context.Report(ElementRef.Deck, "The deck has no title, and no slide has one to take it from. Set the title with setProperties.");
    }
}
