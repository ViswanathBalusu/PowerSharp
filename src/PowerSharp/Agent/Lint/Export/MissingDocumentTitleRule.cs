// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;

namespace PowerSharp.AgentInterface.Lint.Export;

// PSL2707: an accessible file shows its title, and neither the request nor the deck has one. The fix takes the title of the first slide that has one.
internal sealed class MissingDocumentTitleRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2707", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        if (!string.IsNullOrWhiteSpace(ExportLintSettings.Of(context).Title) || !string.IsNullOrWhiteSpace(presentation.ExistingProperties?.Core.Title))
        {
            return;
        }

        string? title = presentation.Slides
            .Select(static slide => TitleRules.FindTitle(slide) is { } shape ? TitleRules.ComparableText(TitleRules.BodyOf(shape)) : null)
            .FirstOrDefault(static text => text is not null);
        context.Report(
            ElementRef.Deck,
            title is null ? "No slide has a title to take it from. Set the title with setProperties." : "'{title}' is the title of the first titled slide.",
            title is null ? null : [new LintValue("title", title)],
            title is null ? null : [new SetPropertiesOperation { Core = new Dictionary<string, string?> { ["title"] = title } }]);
    }
}
