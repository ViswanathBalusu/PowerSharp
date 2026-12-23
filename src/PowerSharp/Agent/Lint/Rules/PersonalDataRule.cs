// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations.Deck;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0711: who made the deck and who commented on it travels with the file. The finding counts the identities and does not repeat them.
internal sealed class PersonalDataRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0711", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        if (presentation.Settings.EffectiveRemovePersonalInfoOnSave)
        {
            return;
        }

        int creator = string.IsNullOrWhiteSpace(presentation.ExistingProperties?.Core.Creator) ? 0 : 1;
        int editor = string.IsNullOrWhiteSpace(presentation.ExistingProperties?.Core.LastModifiedBy) ? 0 : 1;
        int authors = (presentation.CommentAuthorsOrNull ?? Enumerable.Empty<CommentAuthor>()).Count(static author => !string.IsNullOrWhiteSpace(author.Name) || !string.IsNullOrEmpty(author.UserId));
        if (creator + editor + authors == 0)
        {
            return;
        }

        context.Report(
            ElementRef.Deck,
            "The file names {creators} creator, {editors} last editor and {authors} comment authors.",
            [new LintValue("creators", creator), new LintValue("editors", editor), new LintValue("authors", authors)],
            [new SetPresentationSettingsOperation { RemovePersonalInfoOnSave = true }]);
    }
}
